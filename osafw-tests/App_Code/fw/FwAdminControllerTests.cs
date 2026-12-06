using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace osafw.Tests;

[TestClass]
public class FwAdminControllerTests
{
    private class StubUsers : Users
    {
        public override void checkReadOnly(int id = -1) { }
        public override bool isReadOnly(int id = -1) => false;
        public override bool isAccessLevel(int min_acl) => true;
        public override FwDict getRBAC(int? users_id = null, string? resource_icode = null) => [];
    }

    private class StubModel : FwModel
    {
        public int Added { get; private set; }
        public int Updated { get; private set; }
        public int? MissingId { get; init; }

        public StubModel() : base() => table_name = "stub";

        public override int add(FwDict item)
        {
            Added++;
            return 42;
        }

        public override void convertUserInput(FwDict item)
        {
            // no-op for tests
        }

        public override bool update(int id, FwDict item)
        {
            Updated++;
            return true;
        }

        public override DBRow one(int id) => id == MissingId ? [] : new DBRow(new FwDict { ["id"] = id.toStr(), ["iname"] = "existing" });
    }

    private class TestAdminController : FwAdminController
    {
        public TestAdminController(FW fw, StubModel model)
        {
            init(fw);
            this.model0 = model;
            this.db = fw.db;
            base_url = "/admin/items";
            save_fields = "iname";
        }
    }

    private class TestDynamicGoController : FwDynamicController
    {
        public TestDynamicGoController(FW fw, StubModel model)
        {
            init(fw);
            model0 = model;
            base_url = "/admin/items";
        }
    }

    private static (FW fw, StubModel model, TestAdminController controller) BuildController(bool expectJson = false)
    {
        var fw = TestHelpers.CreateFw();
        fw.route.method = "GET";
        if (expectJson)
            fw.request.Headers.Accept = "application/json";

        var model = new StubModel();
        TestHelpers.RegisterModel(fw, (Users)new StubUsers());
        var controller = new TestAdminController(fw, model);
        return (fw, model, controller);
    }

    [TestMethod]
    [DataRow("Office ::: 17 ::: 42", true, 0, 42)]
    [DataRow("Office ::: 17 ::: 42", false, 0, 17)]
    [DataRow("Office ::: 17 ::: 42", true, 42, 0)]
    [DataRow("Office ::: 17 ::: 2147483647", true, 0, int.MaxValue)]
    [DataRow("Office ::: 17 ::: 2147483648", true, 0, 17)]
    [DataRow("Office ::: 17 ::: 42X", true, 0, 17)]
    [DataRow("Office ::: 17 ::: 042", true, 0, 17)]
    [DataRow("Warehouse ::: 68", true, 0, 68)]
    public void ClassicQuickSearchGoUsesFinalCanonicalIdForSelectionOnly(string s, bool is_selected, int missingId, int expectedId)
    {
        foreach (var is_dynamic in new[] { false, true })
        {
            using var fw = TestHelpers.CreateFw();
            fw.route.method = "GET";
            TestHelpers.RegisterModel(fw, (Users)new StubUsers());
            fw.FORM["s"] = s;
            fw.FORM["is_edit"] = "1";
            fw.FORM["related_id"] = "8";
            fw.FORM["return_url"] = "/admin/parent";
            fw.FORM["return_title"] = "Parent";
            if (is_selected)
                fw.FORM["is_quick_search_selection"] = "1";
            var model = new StubModel { MissingId = missingId };

            var result = is_dynamic
                ? new TestDynamicGoController(fw, model).GoAction()
                : new TestAdminController(fw, model).GoAction();

            if (expectedId > 0)
            {
                Assert.AreEqual(expectedId, result["id"]);
                StringAssert.StartsWith(result["_redirect"].toStr(), $"/admin/items/{expectedId}/edit?");
            }
            else
            {
                Assert.IsNull(result["id"]);
                StringAssert.StartsWith(result["_redirect"].toStr(), "/admin/items/?dofilter=1&f[s]=" + Utils.urlescape(s));
            }

            StringAssert.Contains(result["_redirect"].toStr(), "related_id=8");
            StringAssert.Contains(result["_redirect"].toStr(), "return_url=" + Utils.urlescape("/admin/parent"));
            StringAssert.Contains(result["_redirect"].toStr(), "return_title=Parent");
        }
    }

    [TestMethod]
    public void ShowFormAction_BuildsDefaultsForNewItem()
    {
        var (fw, _, controller) = BuildController();
        controller.form_new_defaults = new FwDict { ["iname"] = "from-defaults" };

        var ps = controller.ShowFormAction(0)!;

        var item = ps["i"] as FwDict ?? [];
        Assert.AreEqual("from-defaults", item["iname"]);
        Assert.AreEqual(0, ps["id"]);
    }

    [TestMethod]
    public void SaveAction_AddsNewRecord()
    {
        var (fw, model, controller) = BuildController(expectJson: true);
        fw.FORM["item"] = new FwDict { ["iname"] = "new-item" };

        var ps = controller.SaveAction(0)!;

        Assert.AreEqual(1, model.Added);
        var json = ps["_json"] as FwDict ?? [];
        Assert.AreEqual(42, json["id"]);
        Assert.IsTrue(json["success"].toBool());
    }

    [TestMethod]
    public void SaveAction_UpdatesExistingRecord()
    {
        var (fw, model, controller) = BuildController(expectJson: true);
        fw.FORM["item"] = new FwDict { ["iname"] = "updated" };

        controller.SaveAction(7);

        Assert.AreEqual(1, model.Updated);
    }

    [TestMethod]
    public void SaveAction_BlocksWhenConfigReadonly()
    {
        var (fw, model, controller) = BuildController(expectJson: true);
        controller.loadControllerConfig(new FwDict
        {
            ["is_readonly"] = true,
            ["save_fields"] = "iname"
        });
        fw.FORM["item"] = new FwDict { ["iname"] = "new-item" };

        try
        {
            controller.SaveAction(0);
            Assert.Fail("Expected AuthException");
        }
        catch (AuthException)
        {
        }
        Assert.AreEqual(0, model.Added);
    }
}
