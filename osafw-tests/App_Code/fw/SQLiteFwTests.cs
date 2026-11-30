#if isSQLite
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;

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

    private sealed class ClassicNumberController : FwDynamicController
    {
        public override void init(FW fw)
        {
            base.init(fw);
            model0 = fw.model<SqliteNotes>();
            base_url = "/Admin/Notes";
        }
    }

    [TestMethod]
    [DataRow("fr-FR", "1.25", "12.5e-2")]
    [DataRow("de-DE", "1.25", "12.5e-2")]
    [DataRow("de-DE", "1,25", "0,125")]
    [DataRow("fr-FR", null, null)]
    public void ClassicNativeNumber_SaveActionPreservesValues(string locale, string? reading, string? approximate)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(locale);
            using var file = new SqliteFile();
            using var database = file.CreateDb("archive");
            database.exec("CREATE TABLE notes (id INTEGER PRIMARY KEY, iname TEXT NOT NULL, reading DECIMAL NOT NULL, approximate REAL NOT NULL, upd_users_id INTEGER)");
            database.exec("INSERT INTO notes (id, iname, reading, approximate) VALUES (7, 'before', 2, 0.5)");
            database.exec("CREATE TABLE users (id INTEGER PRIMARY KEY, iname TEXT NOT NULL, is_readonly INTEGER NOT NULL)");
            database.insert("users", DB.h("id", 1, "iname", "Fixture editor", "is_readonly", 0));
            var context = TestHelpers.CreateHttpContext("");
            context.Request.Method = "POST";
            context.Request.Headers.Accept = "application/json";
            if (reading is null)
            {
                context.Request.ContentType = "application/json";
                context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""{"item":{"reading":1.25,"approximate":0.125,"iname":"001.25"}}"""));
            }
            else
            {
                context.Request.ContentType = "application/x-www-form-urlencoded";
                context.Request.Form = new FormCollection(new Dictionary<string, StringValues>
                {
                    ["item[reading]"] = reading,
                    ["item[approximate]"] = approximate,
                    ["item[iname]"] = "001.25"
                });
            }

            using var scope = new FwTestScope(name => name is "main" or "archive" ? database : new RejectingDb(name), context: context);
            var fw = scope.Fw;
            fw.Session("user_id", "1");
            fw.route.method = "POST";
            var controller = new ClassicNumberController();
            controller.init(fw);
            controller.loadControllerConfig(new FwDict
            {
                ["is_dynamic_showform"] = true,
                ["save_fields"] = "reading approximate iname",
                ["showform_fields"] = new FwList
                {
                    new FwDict { ["field"] = "reading", ["type"] = "number" },
                    new FwDict { ["field"] = "approximate", ["type"] = "number", ["validate"] = "isfloat" },
                    new FwDict { ["field"] = "iname", ["type"] = "number" }
                }
            });

            var result = controller.SaveAction(7);

            Assert.AreEqual(true, ((FwDict)result!["_json"]!)["success"]);
            using (var saved = database.query("SELECT reading, approximate, iname FROM notes WHERE id = @id", DB.h("id", 7)))
            {
                Assert.IsTrue(saved.Read());
                Assert.AreEqual(1.25d, saved.GetDouble(0));
                Assert.AreEqual(0.125d, saved.GetDouble(1));
                Assert.AreEqual("001.25", saved.GetString(2));
            }

            context.Request.Method = "GET";
            context.Request.Headers.Accept = "text/html";
            context.Request.ContentType = null;
            fw.route.method = "GET";
            var page = controller.ShowFormAction(7)!;
            var fields = (FwList)page["fields"]!;
            var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot(), IsLangUpdate = false });

            StringAssert.Contains(parser.parse_page("", "common/form/showform/one_fieldsel.html", fields[0]), "value=\"1.25\"");
            StringAssert.Contains(parser.parse_page("", "common/form/showform/one_fieldsel.html", fields[1]), "value=\"0.125\"");
            StringAssert.Contains(parser.parse_page("", "common/form/showform/one_fieldsel.html", fields[2]), "value=\"001.25\"");
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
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
