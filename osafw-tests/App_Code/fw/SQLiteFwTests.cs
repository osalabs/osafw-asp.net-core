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

    private sealed class NotesListController : FwAdminController
    {
        public NotesListController(FW fw)
        {
            init(fw);
            model0 = fw.model<SqliteNotes>();
            list_sortdef = "id asc";
            list_sortmap = new FwDict { ["id"] = "id" };
        }
    }

    [TestMethod]
    public void IndexAction_ReturnsTheLastAvailablePageAfterRowsAreDeleted()
    {
        using var file = new SqliteFile();
        using var scope = new FwTestScope(file.CreateDb, context: TestHelpers.CreateHttpContext());
        var fw = scope.Fw;
        fw.G["controller.action"] = "Notes.Index";
        fw.Session("access_level", Users.ACL_SITEADMIN.ToString());
        fw.FORM["f"] = new FwDict { ["pagenum"] = 2, ["pagesize"] = 2 };
        var db = fw.db;
        db.exec("CREATE TABLE notes (id INTEGER PRIMARY KEY, iname TEXT NOT NULL, status INTEGER NOT NULL DEFAULT 0)");
        db.exec("INSERT INTO notes (id, iname) VALUES (1, 'One'), (2, 'Two'), (3, 'Three'), (4, 'Four'), (5, 'Five')");

        var before = new NotesListController(fw).IndexAction()!;
        CollectionAssert.AreEqual(new[] { 5 }, ((FwList)before["list_rows"]!).Select(row => row["id"].toInt()).ToArray());
        Assert.AreEqual(2, ((FwDict)before["f"]!)["pagenum"]);

        db.exec("DELETE FROM notes WHERE id = @id", DB.h("id", 5));
        fw.FORM = [];
        var recovered = new NotesListController(fw).IndexAction()!;

        CollectionAssert.AreEqual(new[] { 3, 4 }, ((FwList)recovered["list_rows"]!).Select(row => row["id"].toInt()).ToArray());
        Assert.AreEqual(1, ((FwDict)recovered["f"]!)["pagenum"]);
        Assert.AreEqual(1, ((FwList)recovered["pager"]!)[1]["is_cur_page"]);
        Assert.AreEqual(3, recovered["count_from"]);
        Assert.AreEqual(4, recovered["count_to"]);

        db.exec("DELETE FROM notes");
        var empty = new NotesListController(fw).IndexAction()!;

        Assert.IsEmpty((FwList)empty["list_rows"]!);
        Assert.IsEmpty((FwList)empty["pager"]!);
        Assert.AreEqual(0, ((FwDict)empty["f"]!)["pagenum"]);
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

    private sealed class NumericNotesController : FwAdminController
    {
        public override void init(FW fw)
        {
            base.init(fw);
            model0 = fw.model<SqliteNotes>();
            base_url = "/Admin/Notes";
            save_fields = "optional_weight optional_amount required_weight required_amount";
        }
    }

    [TestMethod]
    [DataRow("", true, 0)]
    [DataRow("0", false, 0)]
    [DataRow("   ", false, 0)]
    [DataRow("7", false, 7)]
    public void ClassicSave_PreservesBlankNullableNumbersAndExplicitValues(string value, bool isNull, int expectedNumber)
    {
        using var file = new SqliteFile();
        using var database = file.CreateDb("archive");
        var context = TestHelpers.CreateHttpContext();
        context.Request.Headers.Accept = "application/json";
        using var scope = new FwTestScope(name => name is "main" or "archive" ? database : new RejectingDb(name), context: context);
        var fw = scope.Fw;
        database.exec("""
            CREATE TABLE notes (
                id INTEGER PRIMARY KEY,
                iname TEXT NOT NULL,
                optional_weight REAL,
                optional_amount DECIMAL(10,2),
                required_weight REAL NOT NULL,
                required_amount DECIMAL(10,2) NOT NULL,
                upd_users_id INTEGER
            )
            """);
        database.exec("""
            INSERT INTO notes (id, iname, optional_weight, optional_amount, required_weight, required_amount)
            VALUES (7, 'Fixture note', 5, 5, 5, 5)
            """);
        database.exec("CREATE TABLE users (id INTEGER PRIMARY KEY, iname TEXT NOT NULL, is_readonly INTEGER NOT NULL)");
        database.insert("users", DB.h("id", 1, "iname", "Fixture editor", "is_readonly", 0));
        fw.Session("user_id", "1");
        fw.route.method = "POST";
        FwDict fields = new()
        {
            ["optional_weight"] = value,
            ["optional_amount"] = value,
            ["required_weight"] = value,
            ["required_amount"] = value
        };
        fw.FORM["item"] = fields;
        var controller = new NumericNotesController();
        controller.init(fw);

        var result = controller.SaveAction(7)!;

        Assert.IsTrue(((FwDict)result["_json"]!)["success"].toBool());
        var row = database.rowp("""
            SELECT optional_weight, optional_amount, required_weight, required_amount,
                   optional_weight IS NULL AS weight_is_null, optional_amount IS NULL AS amount_is_null
            FROM notes
            WHERE id = 7
            """);
        Assert.AreEqual((isNull, isNull), (row["weight_is_null"].toBool(), row["amount_is_null"].toBool()));
        if (!isNull)
        {
            Assert.AreEqual((decimal)expectedNumber, row["optional_weight"].toDecimal());
            Assert.AreEqual((decimal)expectedNumber, row["optional_amount"].toDecimal());
        }
        Assert.AreEqual((decimal)expectedNumber, row["required_weight"].toDecimal());
        Assert.AreEqual((decimal)expectedNumber, row["required_amount"].toDecimal());

        var converted = new FwDict(fields);
        fw.model<SqliteNotes>().convertUserInput(converted);
        Assert.AreEqual(value, converted["required_weight"]);
        Assert.AreEqual(value, converted["required_amount"]);
        if (!isNull)
        {
            Assert.AreEqual(value, converted["optional_weight"]);
            Assert.AreEqual(value, converted["optional_amount"]);
        }
        Assert.AreEqual(0f, database.field2typed("float", ""));
        Assert.AreEqual(0m, database.field2typed("decimal", ""));
    }

}
#endif
