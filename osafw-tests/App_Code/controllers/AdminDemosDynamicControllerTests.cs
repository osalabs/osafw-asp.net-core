#if isSQLite
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace osafw.Tests;

[TestClass]
public class AdminDemosDynamicControllerTests
{
    [TestMethod]
    [DataRow("100", "101,102")]
    [DataRow("0", "102,105")]
    [DataRow("", "101,102,103,105")]
    public void ShowFormRefreshUpdatesTheParentChoicesAndKeepsTheSelectedParent(string category, string expected)
    {
        using var sqlite = new SqliteFile();
        using var configScope = FwConfig.beginScope();
        var context = TestHelpers.CreateHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.ContentType = "application/x-www-form-urlencoded";
        context.Request.Form = new FormCollection(new Dictionary<string, StringValues>
        {
            ["refresh"] = "parent_demo_dicts_id",
            ["item[parent_demo_dicts_id]"] = category,
            ["item[parent_id]"] = "102",
        });
        using var fw = new FW(context, sqlite.Configuration(), sqlite.CreateDb);
        fw.config()["template"] = TestHelpers.TemplateRoot();
        fw.route.method = HttpMethods.Post;
        fw.route.controller_path = "/Admin/DemosDynamic";

        var sqlRoot = Path.Combine(TestHelpers.RepoRoot(), "osafw-app", "App_Data", "sql", "sqlite");
        foreach (var script in new[] { "fwdatabase.sql", "demo.sql" })
            fw.db.execMultipleSQL(File.ReadAllText(Path.Combine(sqlRoot, script)));

        fw.db.insert("demo_dicts", DB.h("id", 100, "iname", "First category"));
        fw.db.insert("demo_dicts", DB.h("id", 200, "iname", "Second category"));
        fw.db.insert("demo_dicts", DB.h("id", 0, "iname", "Category zero"));
        fw.db.insert("demos", DB.h("id", 101, "iname", "Matching parent", "demo_dicts_id", 100, "email", "matching@example.test"));
        fw.db.insert("demos", DB.h("id", 102, "iname", "Selected parent", "demo_dicts_id", 200, "email", "selected@example.test"));
        fw.db.insert("demos", DB.h("id", 103, "iname", "Other parent", "demo_dicts_id", 200, "email", "other@example.test"));
        fw.db.insert("demos", DB.h("id", 104, "iname", "Nested record", "parent_id", 101, "demo_dicts_id", 100, "email", "nested@example.test"));
        fw.db.insert("demos", DB.h("id", 105, "iname", "Category zero parent", "demo_dicts_id", 0, "email", "zero@example.test"));
        fw.db.insert("demos", DB.h("id", 106, "iname", "Edited record", "parent_id", 102, "demo_dicts_id", 200, "email", "edited@example.test"));

        var controller = new AdminDemosDynamicController();
        controller.init(fw);
        var page = controller.ShowFormAction(106)!;
        var parentField = ((FwList)page["fields"]!).Single(field => field["field"].toStr() == "parent_id");
        var parentIds = ((FwList)parentField["select_options"]!)
            .Select(option => option["id"].toInt())
            .Where(id => id >= 101)
            .ToArray();

        CollectionAssert.AreEquivalent(expected.Split(',').Select(int.Parse).ToArray(), parentIds);
        Assert.AreEqual(102, parentField["value"].toInt());
    }
}
#endif
