#if isSQLite
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace osafw.Tests;

[TestClass]
public class AdminDemosControllerTests
{
    [TestMethod]
    public void ShowFormRefreshFiltersParentOptionsAndKeepsTheCurrentSelection()
    {
        using var sqlite = new SqliteFile();
        var context = TestHelpers.CreateHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.ContentType = "application/x-www-form-urlencoded";
        context.Request.Form = new FormCollection(new Dictionary<string, StringValues>
        {
            ["refresh"] = "parent_demo_dicts_id",
            ["item[parent_demo_dicts_id]"] = "100",
            ["item[parent_id]"] = "102"
        });
        using var fw = new FW(context, sqlite.Configuration(), sqlite.CreateDb);

        var sql_root = Path.Combine(TestHelpers.RepoRoot(), "osafw-app", "App_Data", "sql", "sqlite");
        foreach (var script in new[] { "fwdatabase.sql", "demo.sql" })
        {
            fw.db.execMultipleSQL(File.ReadAllText(Path.Combine(sql_root, script)));
        }

        fw.db.insert("demo_dicts", DB.h("id", 100, "iname", "Matching category"));
        fw.db.insert("demo_dicts", DB.h("id", 200, "iname", "Other category"));
        fw.db.insert("demos", DB.h("id", 101, "iname", "Match", "demo_dicts_id", 100, "email", "match@example.test"));
        fw.db.insert("demos", DB.h("id", 102, "iname", "Selected", "demo_dicts_id", 200, "email", "selected@example.test"));
        fw.db.insert("demos", DB.h("id", 103, "iname", "Other", "demo_dicts_id", 200, "email", "other@example.test"));

        var controller = new AdminDemosController();
        controller.init(fw);
        var page = controller.ShowFormAction()!;
        var options = ((FwList)page["select_options_parent_id"]!).Cast<FwDict>();
        var selected_ids = options.Select(option => option["id"].toInt()).ToArray();

        CollectionAssert.AreEquivalent(new[] { 101, 102 }, selected_ids);
        Assert.AreEqual(102, ((FwDict)page["i"]!)["parent_id"].toInt());

        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        string html = parser.parse_page("/admin/demos/showform", "form_left.html", page);
        StringAssert.Contains(html, "name=\"item[parent_demo_dicts_id]\" class=\"form-select on-refresh\"");
        StringAssert.Contains(html, ">Selected</option>");
    }
}
#endif
