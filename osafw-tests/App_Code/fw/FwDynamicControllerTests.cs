using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Globalization;

namespace osafw.Tests;

[TestClass]
public class FwDynamicControllerTests
{
    private class TestModel : FwModel
    {
        public TestModel()
        {
            table_name = "test_records";
        }
    }

    private class TestDynamicController : FwDynamicController
    {
        private readonly StrList ids;

        public TestDynamicController(StrList ids)
        {
            this.ids = ids;
            base_url = "/dynamic";
        }

        public override void init(FW fw)
        {
            base.init(fw);
            model0 = new TestModel();
            model0.init(fw);
            fw.route.method = "GET";
            list_sortmap = Utils.qh("id|id");
            list_sortdef = "id asc";
        }

        public FwDict? StoredItem { get; set; }

        public override FwDict modelOne(int id)
        {
            return StoredItem == null ? base.modelOne(id) : new FwDict(StoredItem);
        }

        public override FwDict initFilter(string? session_key = null)
        {
            list_filter = [];
            return list_filter;
        }

        public override void setListSorting() { }
        public override void setListSearch() { }
        public override void setListSearchStatus() { }

        public override StrList getListIds(string list_view = "")
        {
            return ids;
        }
    }

    private static FwDict RunNext(StrList ids, int id, bool isPrev = false, bool isEdit = false)
    {
        var fw = TestHelpers.CreateFw();
        var controller = new TestDynamicController(ids);
        controller.init(fw);
        fw.FORM["prev"] = isPrev ? "1" : "0";
        fw.FORM["edit"] = isEdit ? "1" : "0";
        return controller.NextAction(id.toStr());
    }

    [TestMethod]
    public void NextAction_ReturnsNextId()
    {
        var result = RunNext(new StrList { "1", "2", "3" }, 1);

        Assert.AreEqual(2, result["id"]);
        Assert.AreEqual("/dynamic/2", result["_redirect"]);
    }

    [TestMethod]
    public void NextAction_WrapsAroundAndKeepsMode()
    {
        var result = RunNext(new StrList { "5", "6" }, 6, isPrev: true, isEdit: true);

        Assert.AreEqual(5, result["id"]);
        Assert.AreEqual("/dynamic/5/edit", result["_redirect"]);
    }

    [TestMethod]
    public void ReadonlyOnEdit_RendersPlainValueAndHelpOnlyForExistingRows()
    {
        var fw = TestHelpers.CreateFw();
        var controller = new TestDynamicController(new StrList());
        controller.init(fw);
        const string help = "Set when creating the record; read-only when editing.";
        controller.loadControllerConfig(new FwDict
        {
            ["showform_fields"] = new FwList
            {
                new FwDict { ["field"] = "icode", ["type"] = "input", ["is_edit_readonly"] = true, ["help_text"] = help },
                new FwDict { ["field"] = "title", ["type"] = "input" },
                new FwDict { ["field"] = "secret", ["type"] = "password", ["is_edit_readonly"] = true }
            }
        });
        var root = TestHelpers.RepoRoot();
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = System.IO.Path.Combine(root, "osafw-app/App_Data/template") });

        foreach (var id in new[] { 7, 0 })
        {
            var fields = controller.prepareShowFormFields(new FwDict { ["id"] = id, ["icode"] = "<Code>", ["title"] = "Editable", ["secret"] = "hidden-secret" }, []);
            var codeHtml = parser.parse_page("", "common/form/showform/one_fieldsel.html", (FwDict)fields[0]);
            var titleHtml = parser.parse_page("", "common/form/showform/one_fieldsel.html", (FwDict)fields[1]);
            var passwordHtml = parser.parse_page("", "common/form/showform/one_fieldsel.html", (FwDict)fields[2]);
            StringAssert.Contains(codeHtml, help);
            StringAssert.Contains(codeHtml, "&lt;Code&gt;");
            StringAssert.Contains(titleHtml, "name=\"item[title]\"");
            Assert.AreEqual(id == 0, codeHtml.Contains("name=\"item[icode]\""));
            if (id > 0)
            {
                StringAssert.Contains(codeHtml, "fw-edit-readonly");
                StringAssert.Contains(passwordHtml, "••••••");
                Assert.IsFalse(passwordHtml.Contains("hidden-secret"));
                Assert.IsFalse(passwordHtml.Contains("<input"));
            }
        }
    }

    [TestMethod]
    [DataRow("GET", null, null, null, "29", "2", "2024")]
    [DataRow("POST", "17", "", null, "17", "", "")]
    [DataRow("POST", "", "", "", "", "", "")]
    public void ShowForm_DateCombosPreserveSavedAndSubmittedSelections(
        string method, string? day, string? month, string? year, string selectedDay, string selectedMonth, string selectedYear)
    {
        var fw = TestHelpers.CreateFw();
        var controller = new TestDynamicController([])
        {
            StoredItem = new FwDict
            {
                ["id"] = 7,
                ["start_on"] = new System.DateOnly(2024, 2, 29),
                ["end_on"] = "2025-11-05",
                ["select_day"] = 8,
                ["select_mon"] = 6,
                ["select_year"] = 2025
            }
        };
        controller.init(fw);
        controller.loadControllerConfig(new FwDict
        {
            ["is_dynamic_showform"] = true,
            ["showform_fields"] = new FwList
            {
                new FwDict { ["field"] = "start_on", ["type"] = "date_combo" },
                new FwDict { ["field"] = "end_on", ["type"] = "date_combo" }
            }
        });
        fw.route.method = method;
        if (method == "POST")
        {
            var posted = new FwDict();
            if (day != null)
                posted["start_on_day"] = day;
            if (month != null)
                posted["start_on_mon"] = month;
            if (year != null)
                posted["start_on_year"] = year;
            fw.FORM["item"] = posted;
        }

        var state = controller.ShowFormAction(7)!;
        var fields = (FwList)state["fields"]!;
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        string startHtml = parser.parse_page("", "common/form/showform/one_fieldsel.html", (FwDict)fields[0]);
        string endHtml = parser.parse_page("", "common/form/showform/one_fieldsel.html", (FwDict)fields[1]);

        AssertDateCombo(startHtml, "start_on", [selectedDay, selectedMonth, selectedYear]);
        AssertDateCombo(endHtml, "end_on", ["5", "11", "2025"]);

        var item = (FwDict)state["i"]!;
        Assert.AreEqual(8, item["select_day"]);
        Assert.AreEqual(6, item["select_mon"]);
        Assert.AreEqual(2025, item["select_year"]);
    }

    [TestMethod]
    [DataRow("ar-SA")]
    [DataRow("th-TH")]
    public void ShowForm_DateCombosRenderStoredSqlDatesAsGregorian(string cultureName)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            using var fw = TestHelpers.CreateFw();
            var controller = new TestDynamicController([])
            {
                StoredItem = new FwDict
                {
                    ["id"] = 7,
                    ["start_on"] = "2023-07-25",
                    ["legacy_on"] = new System.DateTime(2025, 11, 5).ToString("d"),
                    ["invalid_on"] = "2023-02-29"
                }
            };
            controller.init(fw);
            controller.loadControllerConfig(new FwDict
            {
                ["is_dynamic_showform"] = true,
                ["showform_fields"] = new FwList
                {
                    new FwDict { ["field"] = "start_on", ["type"] = "date_combo" },
                    new FwDict { ["field"] = "legacy_on", ["type"] = "date_combo" },
                    new FwDict { ["field"] = "invalid_on", ["type"] = "date_combo" }
                }
            });

            var state = controller.ShowFormAction(7)!;
            var fields = (FwList)state["fields"]!;
            var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
            AssertDateCombo(parser.parse_page("", "common/form/showform/one_fieldsel.html", fields[0]), "start_on", ["25", "7", "2023"]);
            AssertDateCombo(parser.parse_page("", "common/form/showform/one_fieldsel.html", fields[1]), "legacy_on", ["5", "11", "2025"]);
            AssertDateCombo(parser.parse_page("", "common/form/showform/one_fieldsel.html", fields[2]), "invalid_on", ["", "", ""]);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [TestMethod]
    public void DateComboTemplate_AcceptsCallerSelectionsFromItem()
    {
        var state = new FwDict
        {
            ["field"] = "start_on",
            ["i"] = new FwDict { ["select_day"] = 8, ["select_mon"] = 6, ["select_year"] = 2025 }
        };
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });

        string html = parser.parse_page("", "common/form/showform/date_combo.html", state);

        AssertDateCombo(html, "start_on", ["8", "6", "2025"]);
    }

    private static void AssertDateCombo(string html, string field, string[] expected)
    {
        var suffixes = new[] { "day", "mon", "year" };
        for (int i = 0; i < suffixes.Length; i++)
        {
            var name = $"item[{field}_{suffixes[i]}]";
            var control = System.Text.RegularExpressions.Regex.Match(html,
                $"""(?s)<select\b[^>]+name="{System.Text.RegularExpressions.Regex.Escape(name)}"[^>]*>(.*?)</select>""");
            Assert.IsTrue(control.Success, $"Missing {name} select.");
            var option = System.Text.RegularExpressions.Regex.Match(control.Groups[1].Value, """<option value="([^"]*)" selected>""");
            Assert.AreEqual(expected[i], option.Groups[1].Value, name);
        }
    }

    [TestMethod]
    public void PrepareFields_PrettyPrintsPlaintextJsonAndKeepsInvalidText()
    {
        var fw = TestHelpers.CreateFw();
        var controller = new TestDynamicController(new StrList());
        controller.init(fw);
        controller.loadControllerConfig(new FwDict
        {
            ["show_fields"] = new FwList
            {
                new FwDict { ["field"] = "metadata_json", ["type"] = "plaintext_json" },
                new FwDict { ["field"] = "bad_json", ["type"] = "plaintext_json" }
            },
            ["showform_fields"] = new FwList
            {
                new FwDict { ["field"] = "metadata_json", ["type"] = "plaintext_json" },
                new FwDict { ["field"] = "bad_json", ["type"] = "plaintext_json" }
            }
        });
        var item = new FwDict
        {
            ["id"] = 1,
            ["metadata_json"] = "{\"b\":2,\"a\":[1]}",
            ["bad_json"] = "{bad"
        };

        var showFields = controller.prepareShowFields(item, []);
        var showFormFields = controller.prepareShowFormFields(item, []);

        StringAssert.Contains(((FwDict)showFields[0])["value"].toStr(), "\n");
        StringAssert.Contains(((FwDict)showFields[0])["value"].toStr(), "\"b\": 2");
        StringAssert.Contains(((FwDict)showFields[0])["value"].toStr(), "\"a\": [");
        Assert.AreEqual("{bad", ((FwDict)showFields[1])["value"]);
        StringAssert.Contains(((FwDict)showFormFields[0])["value"].toStr(), "\"b\": 2");
        Assert.AreEqual("{bad", ((FwDict)showFormFields[1])["value"]);
    }
}
