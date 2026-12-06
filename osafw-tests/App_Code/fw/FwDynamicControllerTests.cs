using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Globalization;

namespace osafw.Tests;

[TestClass]
public class FwDynamicControllerTests
{
    [TestMethod]
    [DataRow("0", "No")]
    [DataRow("1", "Yes")]
    [DataRow("False", "No")]
    [DataRow("True", "Yes")]
    public void DynamicDemoRendersItsBooleanListColumnAsALabel(string value, string expected)
    {
        var templateRoot = TestHelpers.TemplateRoot();
        var config = DevEntityBuilder.loadJson<FwDict>(
            System.IO.Path.Combine(templateRoot, "admin", "demosdynamic", "config.json"));
        CollectionAssert.Contains(Utils.qw(config["view_list_custom"].toStr()), "fyesno");

        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = templateRoot });
        string cell = parser.parse_page("/admin/demosdynamic/index", "col_custom.html",
            new FwDict { ["field_name"] = "fyesno", ["data"] = value });

        Assert.AreEqual(expected, cell.Trim());
    }

    private class TestModel : FwModel
    {
        public TestModel()
        {
            table_name = "test_records";
        }
    }

    private sealed class SharedRadioOptionsModel(FwList options) : FwModel
    {
        public override FwList listSelectOptions(FwDict? def = null, object? selected_id = null, bool valueFromIname = false, FwDict? baseWhere = null, string? inameSql = null)
        {
            return options;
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
    [DataRow("min", "max", 0)]
    [DataRow("max", "min", "0")]
    public void ClassicNumber_RendersConfiguredZeroBound(string bound, string unspecified, object zero)
    {
        var fw = TestHelpers.CreateFw();
        var controller = new TestDynamicController(new StrList());
        controller.init(fw);
        controller.loadControllerConfig(new FwDict
        {
            ["showform_fields"] = new FwList
            {
                new FwDict
                {
                    ["field"] = "amount",
                    ["type"] = "number",
                    [bound] = zero
                }
            }
        });
        var fields = controller.prepareShowFormFields(new FwDict { ["id"] = 7, ["amount"] = 0 }, []);
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });

        var html = parser.parse_page("", "common/form/showform/one_fieldsel.html", fields[0]);

        StringAssert.Contains(html, $" {bound}=\"0\"");
        Assert.IsFalse(html.Contains($" {unspecified}=\""));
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
    [DataRow("Search cities")]
    [DataRow(null)]
    public void ClassicAutocomplete_RendersOneConfiguredOrDefaultPlaceholder(string? configured)
    {
        using var fw = TestHelpers.CreateFw();
        var controller = new TestDynamicController(new StrList());
        controller.init(fw);
        var definition = new FwDict
        {
            ["field"] = "city",
            ["type"] = "autocomplete",
            ["autocomplete_url"] = "/Admin/Cities/(Autocomplete)?q="
        };
        if (configured != null)
            definition["placeholder"] = configured;
        controller.loadControllerConfig(new FwDict { ["showform_fields"] = new FwList { definition } });

        var field = controller.prepareShowFormFields([], [])[0];
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var html = parser.parse_page("", "common/form/showform/one_fieldsel.html", field);

        var placeholders = Regex.Matches(html, " placeholder=\"([^\"]*)\"");
        Assert.HasCount(1, placeholders);

        var rendered = placeholders[0].Groups[1].Value;
        Assert.IsFalse(string.IsNullOrWhiteSpace(rendered));
        if (configured != null)
            Assert.AreEqual(configured, rendered);
    }

    [TestMethod]
    [DataRow("select", "selected")]
    [DataRow("radio", "checked")]
    public void PrepareShowFormFields_RendersInlineOptionsAndKeepsTheSavedChoice(string type, string selectionAttribute)
    {
        var controller = new TestDynamicController(new StrList());
        controller.init(TestHelpers.CreateFw());
        controller.loadControllerConfig(new FwDict
        {
            ["showform_fields"] = new FwList
            {
                new FwDict
                {
                    ["field"] = "service",
                    ["type"] = type,
                    ["options"] = new FwDict { ["1"] = "Standard", ["2"] = "Research & Development" }
                }
            }
        });
        var item = new FwDict { ["id"] = 7, ["service"] = 2 };
        var fields = controller.prepareShowFormFields(item, []);
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });

        string html = parser.parse_page("", "common/form/showform/one_fieldsel.html", (FwDict)fields[0]);

        StringAssert.Contains(html, "name=\"item[service]\"");
        StringAssert.Contains(html, "Standard");
        StringAssert.Contains(html, "Research &amp; Development");
        Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(html, $"""value="2"\s+{selectionAttribute}\b"""));
        Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(html, $"""value="1"\s+{selectionAttribute}\b"""));
    }

    [TestMethod]
    public void PrepareShowFormFields_RendersModelRadioFieldsWithIndependentSelections()
    {
        var fw = TestHelpers.CreateFw();
        var controller = new TestDynamicController(new StrList());
        controller.init(fw);
        var sharedOptions = new FwList
        {
            new FwDict { ["id"] = "1", ["iname"] = "Standard" },
            new FwDict { ["id"] = "2", ["iname"] = "Express & tracked" }
        };
        TestHelpers.RegisterModel(fw, new SharedRadioOptionsModel(sharedOptions));
        controller.loadControllerConfig(new FwDict
        {
            ["showform_fields"] = new FwList
            {
                new FwDict { ["type"] = "radio", ["field"] = "delivery", ["lookup_model"] = nameof(SharedRadioOptionsModel), ["is_inline"] = true },
                new FwDict { ["type"] = "radio", ["field"] = "returns", ["lookup_model"] = nameof(SharedRadioOptionsModel) }
            }
        });
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var fields = controller.prepareShowFormFields(new FwDict { ["id"] = 7, ["delivery"] = 2, ["returns"] = 1 }, []);

        var delivery = parser.parse_page("", "common/form/showform/one_fieldsel.html", fields[0]);
        var returns = parser.parse_page("", "common/form/showform/one_fieldsel.html", fields[1]);

        StringAssert.Contains(delivery, "name=\"item[delivery]\"");
        StringAssert.Contains(returns, "name=\"item[returns]\"");
        StringAssert.Contains(delivery, "for=\"delivery$1\"");
        StringAssert.Contains(returns, "for=\"returns$0\"");
        StringAssert.Contains(delivery, "Express &amp; tracked");
        StringAssert.Contains(delivery, "form-check-inline");
        Assert.IsFalse(returns.Contains("form-check-inline"));
        StringAssert.Matches(delivery, new Regex("value=\"2\"\\s+checked=\"checked\""));
        StringAssert.Matches(returns, new Regex("value=\"1\"\\s+checked=\"checked\""));
        Assert.AreEqual(1, Regex.Matches(delivery, "checked=\"checked\"").Count);
        Assert.AreEqual(1, Regex.Matches(returns, "checked=\"checked\"").Count);
        foreach (var option in sharedOptions)
        {
            Assert.IsFalse(option.ContainsKey("field"));
            Assert.IsFalse(option.ContainsKey("value"));
            Assert.IsFalse(option.ContainsKey("is_inline"));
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

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ClassicRadioControls_RenderOnlyConfiguredInputAttributes(bool hasControlAttributes)
    {
        using var scope = FwConfig.beginScope();
        var fw = TestHelpers.CreateFw();
        string templateRoot = TestHelpers.TemplateRoot();
        FwConfig.GetCurrentSettings()["template"] = templateRoot;
        var controller = new TestDynamicController(new StrList());
        controller.init(fw);

        var field = new FwDict
        {
            ["type"] = "radio",
            ["field"] = "delivery",
            ["lookup_tpl"] = "/common/sel/yn.sel",
            ["is_inline"] = true
        };
        if (hasControlAttributes)
        {
            field["class_control"] = "me-2 delivery-option";
            field["attrs_control"] = "data-channel=\"mail\" aria-describedby=\"delivery-help\"";
        }
        controller.loadControllerConfig(new FwDict { ["showform_fields"] = new FwList { field } });
        var item = new FwDict
        {
            ["id"] = 7,
            ["delivery"] = 1,
            ["class_control"] = "record-only",
            ["attrs_control"] = "data-source=\"record\""
        };
        var fields = controller.prepareShowFormFields(item, []);
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = templateRoot });

        var html = parser.parse_page("", "common/form/showform/one_fieldsel.html", fields[0]);
        var radios = Regex.Matches(html, "<input type=\"radio\"[^>]*>");

        Assert.AreEqual(2, radios.Count);
        foreach (Match radio in radios)
        {
            StringAssert.Contains(radio.Value, "name=\"item[delivery]\"");
            StringAssert.Contains(radio.Value, "class=\"form-check-input");
            Assert.AreEqual(hasControlAttributes, radio.Value.Contains("class=\"form-check-input me-2 delivery-option\""));
            Assert.AreEqual(hasControlAttributes, radio.Value.Contains("data-channel=\"mail\""));
            Assert.AreEqual(hasControlAttributes, radio.Value.Contains("aria-describedby=\"delivery-help\""));
        }
        StringAssert.Contains(radios[0].Value, "id=\"delivery$0\"");
        StringAssert.Contains(radios[0].Value, "value=\"0\"");
        Assert.IsFalse(radios[0].Value.Contains("checked=\"checked\""));
        StringAssert.Contains(radios[1].Value, "id=\"delivery$1\"");
        StringAssert.Contains(radios[1].Value, "value=\"1\"");
        StringAssert.Contains(radios[1].Value, "checked=\"checked\"");
        StringAssert.Contains(html, "form-check-inline");
        Assert.IsFalse(html.Contains("record-only"));
        Assert.IsFalse(html.Contains("data-source="));
    }
}
