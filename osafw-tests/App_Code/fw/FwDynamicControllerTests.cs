using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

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
}
