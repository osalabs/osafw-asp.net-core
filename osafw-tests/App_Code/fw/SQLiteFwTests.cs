#if isSQLite
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace osafw.Tests;

[TestClass]
public class SQLiteFwTests
{
    public class NoteRow
    {
        public int id { get; set; }
        [DBName("iname")]
        public string Title { get; set; } = "";
        public int? quantity { get; set; }
    }

    public class SqliteNotes : FwModel<NoteRow>
    {
        public SqliteNotes()
        {
            table_name = "notes";
            db_config = "archive";
            is_log_changes = false;
            field_upd_time = "";
        }
    }

    private sealed class DynamicTimeController : FwDynamicController
    {
        public override void init(FW fw)
        {
            base.init(fw);
            model0 = fw.model<SqliteNotes>();
            base_url = "/Admin/Notes";
        }
    }

    [TestMethod]
    [DataRow("demo", 45296, "12:34:56", null, 45296)]
    [DataRow("any", 45296, "12:34:56", null, 45296)]
    [DataRow("30", 45270, "12:34:30", null, 45270)]
    [DataRow("", 45240, "12:34", null, 45240)]
    [DataRow("300", 45000, "12:30", "12:35", 45300)]
    [DataRow("1", 45240, "12:34", "12:34:57", 45297)]
    [DataRow("any", 45240, "12:34", "12:34:57.123", 45297)]
    [DataRow("", 45240, "12:34", 45297, 45297)]
    public void ClassicDynamicNativeTime_RendersAndSavesAtTheConfiguredPrecision(
        string step, int storedSeconds, string renderedTime, object? editedTime, int expectedSeconds)
    {
        using var file = new SqliteFile();
        using var database = file.CreateDb("archive");
        var context = TestHelpers.CreateHttpContext();
        context.Request.Headers.Accept = "application/json";
        using var scope = new FwTestScope(name => name is "main" or "archive" ? database : new RejectingDb(name), context: context);
        var fw = scope.Fw;
        database.exec("CREATE TABLE notes (id INTEGER PRIMARY KEY, iname TEXT NOT NULL, ftime INTEGER NOT NULL, upd_users_id INTEGER)");
        database.insert("notes", DB.h("id", 7, "iname", "Original", "ftime", storedSeconds));
        database.exec("CREATE TABLE users (id INTEGER PRIMARY KEY, iname TEXT NOT NULL, is_readonly INTEGER NOT NULL)");
        database.insert("users", DB.h("id", 1, "iname", "Fixture editor", "is_readonly", 0));
        fw.Session("user_id", "1");

        var demoPath = Path.Combine(TestHelpers.TemplateRoot(), "admin/demosdynamic/config.json");
        var demoConfig = (FwDict)Utils.jsonDecodeOrThrow(File.ReadAllText(demoPath))!;
        var timeDef = ((List<object?>)demoConfig["showform_fields_details"]!).OfType<FwDict>().Single(def => def["field"].toStr() == "ftime");
        if (step != "demo")
        {
            timeDef.Remove("step");
            if (step.Length > 0)
                timeDef["step"] = step;
        }

        fw.FORM["tab"] = "details";
        var controller = new DynamicTimeController();
        controller.init(fw);
        controller.loadControllerConfig(new FwDict
        {
            ["is_dynamic_showform"] = true,
            ["save_fields"] = "iname ftime",
            ["showform_fields_details"] = new FwList { timeDef }
        });

        fw.route.method = "GET";
        var page = controller.ShowFormAction(7)!;
        var def = (FwDict)((FwList)page["fields"]!)[0];
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        string html = parser.parse_page("", "common/form/showform/one_fieldsel.html", def);
        string timeInput = Regex.Match(html, "<input type=\"time\"[^>]*>").Value;
        StringAssert.Contains(timeInput, "name=\"item[ftime]\"");
        string inputValue = Regex.Match(timeInput, "value=\"([^\"]*)\"").Groups[1].Value;

        fw.route.method = "POST";
        var submitted = editedTime ?? inputValue;
        fw.FORM["item"] = new FwDict { ["iname"] = "Revised", ["ftime"] = submitted };
        if (submitted is string timeText)
        {
            var refreshed = controller.ShowFormAction(7)!;
            var refreshedDef = (FwDict)((FwList)refreshed["fields"]!)[0];
            string refreshedHtml = parser.parse_page("", "common/form/showform/one_fieldsel.html", refreshedDef);
            StringAssert.Contains(refreshedHtml, $"value=\"{timeText}\"");
        }

        var saved = controller.SaveAction(7);
        Assert.AreEqual(true, ((FwDict)saved!["_json"]!)["success"]);
        var row = database.row("notes", DB.h("id", 7));
        Assert.AreEqual("Revised", row["iname"]);
        Assert.AreEqual(expectedSeconds, row["ftime"].toInt());
        Assert.AreEqual(renderedTime, inputValue);

        if (step.Length == 0)
            Assert.IsFalse(timeInput.Contains(" step="));
        else
            StringAssert.Contains(timeInput, $"step=\"{(step == "demo" ? "1" : step)}\"");
    }

    [TestMethod]
    public void NamedModel_UsesDisposableSqlite_ForCrudMappingMissingRowsAndRollback()
    {
        using var file = new SqliteFile();
        var database = file.CreateDb("archive");
        using var scope = new FwTestScope(name => name switch
        {
            "main" => new RejectingDb(),
            "archive" => database,
            _ => throw new InvalidOperationException("Unknown DB name."),
        });
        var model = scope.Fw.model<SqliteNotes>();
        database.exec("CREATE TABLE notes (id INTEGER PRIMARY KEY AUTOINCREMENT, iname TEXT NOT NULL, quantity INTEGER NULL)");
        var row = new NoteRow { Title = "sample", quantity = null };
        var id = model.add(row);

        Assert.AreEqual(id, row.id);
        Assert.AreEqual("sample", model.oneT(id)!.Title);
        Assert.IsNull(model.oneT(id)!.quantity);
        Assert.AreEqual("sample", model.one(id)["iname"]);
        Assert.IsTrue(model.update(id, DB.h("iname", "revised", "quantity", 3)));
        Assert.AreEqual("revised", model.oneT(id)!.Title);
        Assert.AreEqual(3, model.oneT(id)!.quantity);
        Assert.HasCount(1, database.array<NoteRow>("notes", []));
        Assert.IsFalse(model.update(id + 100, DB.h("iname", "absent")));

        database.begin();
        database.update("notes", DB.h("iname", "rolled back"), DB.h("id", id));
        database.rollback();
        Assert.AreEqual("revised", database.row<NoteRow>("notes", DB.h("id", id))!.Title);

        model.delete(id, true);
        Assert.IsEmpty(model.one(id));
        Assert.IsNull(model.oneT(id));
        Assert.IsNull(database.row<NoteRow>("notes", DB.h("id", id)));
        Assert.IsNull(database.rowp<NoteRow>("SELECT * FROM notes WHERE id=@id", DB.h("id", id)));
        Assert.IsEmpty(database.rowp("SELECT * FROM notes WHERE id=@id", DB.h("id", id)));
        Assert.IsEmpty(database.arrayp<NoteRow>("SELECT * FROM notes"));
        Assert.ThrowsExactly<NotFoundException>(() => model.oneTOrFail(id));

        var connection = database.getConnection();
        scope.Fw.Dispose();
        Assert.AreEqual(ConnectionState.Closed, connection.State);
    }

    [TestMethod]
    public void DefaultFactory_KeepsWrappersFresh_AndExistingHttpConnectionSharing()
    {
        using var file = new SqliteFile();
        using var settings = FwConfig.beginScope();
        var configuration = file.Configuration();
        var context = TestHelpers.CreateHttpContext("");
        using var fw = new FW(context, configuration);
        var first = fw.db;
        var second = fw.getDB();
        var named = fw.getDB("archive");
        first.sql_command_timeout = 11;

        Assert.AreNotSame(first, second);
        Assert.AreNotSame(second, named);
        Assert.AreEqual(30, second.sql_command_timeout);
        Assert.AreEqual(30, named.sql_command_timeout);
        var connection = first.connect();
        Assert.AreSame(connection, second.connect());
        Assert.AreSame(connection, named.connect());
        first.exec("CREATE TABLE notes (id INTEGER PRIMARY KEY)");
        Assert.AreEqual(0, second.valuep("SELECT COUNT(*) FROM notes").toInt());

        fw.Dispose();
        Assert.AreEqual(ConnectionState.Closed, connection.State);
    }

    [TestMethod]
    public void DefaultFactory_ClosesEveryOfflineConnection_IncludingNamedAndRepeatedWrappers()
    {
        using var file = new SqliteFile();
        using var settings = FwConfig.beginScope();
        using var fw = new FW(null, file.Configuration());
        var main = fw.db.connect();
        var named = fw.getDB("archive").connect();
        var repeated = fw.getDB("archive").connect();

        Assert.AreNotSame(main, named);
        Assert.AreNotSame(named, repeated);
        fw.Dispose();
        Assert.AreEqual(ConnectionState.Closed, main.State);
        Assert.AreEqual(ConnectionState.Closed, named.State);
        Assert.AreEqual(ConnectionState.Closed, repeated.State);
    }

}
#endif
