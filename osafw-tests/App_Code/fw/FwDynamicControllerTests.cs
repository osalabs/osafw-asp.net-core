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
