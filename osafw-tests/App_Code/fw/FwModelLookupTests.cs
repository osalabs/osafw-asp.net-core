using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using System.Linq;

namespace osafw.Tests;

[TestClass]
public class FwModelLookupTests
{
    private class FakeDb : DB
    {
        public readonly List<string> SqlCalls = [];
        public readonly List<FwDict> ParamCalls = [];
        public readonly Queue<DBList> Results = [];
        public readonly List<FwDict> UpdateFields = [];
        public readonly List<FwDict> UpdateWhere = [];
        public int UpdateResult { get; set; } = 1;

        public FakeDb() : base("", DB.DBTYPE_SQLSRV) { }

        public override DBList arrayp(string sql, FwDict? @params = null)
        {
            SqlCalls.Add(sql);
            ParamCalls.Add(@params == null ? [] : new FwDict(@params));
            return Results.Count > 0 ? Results.Dequeue() : [];
        }

        public override int update(string table, FwDict fields, FwDict where)
        {
            UpdateFields.Add(new FwDict(fields));
            UpdateWhere.Add(new FwDict(where));
            return UpdateResult;
        }
    }

    private class LookupModel : FwModel
    {
        public LookupModel(FW fw)
            : base(fw)
        {
            table_name = "lookup_rows";
        }
    }

    private class UpdateModel : FwModel
    {
        public UpdateModel(FW fw)
            : base(fw)
        {
            table_name = "update_rows";
            is_log_changes = false;
        }
    }

    private class NoStatusLookupModel : FwModel
    {
        public NoStatusLookupModel(FW fw)
            : base(fw)
        {
            table_name = "lookup_rows";
            field_status = "";
        }
    }

    private class CustomIdLookupModel : FwModel
    {
        private readonly FwList rows;

        public CustomIdLookupModel(FW fw, FwList rows)
            : base(fw)
        {
            table_name = "custom_lookup_rows";
            field_id = "lookup_key";
            this.rows = rows;
        }

        public override FwList listSelectOptions(FwDict? def = null, object? selected_id = null, bool valueFromIname = false, FwDict? baseWhere = null, string? inameSql = null) => rows;
    }

    private class JunctionModel : FwModel
    {
        private readonly DBList links;

        public JunctionModel(FW fw, FwModel linkedModel, DBList links)
            : base(fw)
        {
            table_name = "main_lookup_rows";
            junction_model_linked = linkedModel;
            junction_field_main_id = "main_id";
            junction_field_linked_id = "lookup_key";
            this.links = links;
        }

        public override DBList listByMainId(int main_id, FwDict? def = null) => links;
    }

    private static LookupModel BuildModel(FakeDb db)
    {
        var fw = TestHelpers.CreateFw();
        fw.db = db;
        return new LookupModel(fw);
    }

    private static UpdateModel BuildUpdateModel(FakeDb db)
    {
        var fw = TestHelpers.CreateFw();
        fw.db = db;
        return new UpdateModel(fw);
    }

    [TestMethod]
    public void Update_ReturnsWhetherDatabaseAffectedRows()
    {
        var updatedDb = new FakeDb { UpdateResult = 1 };
        var updatedModel = BuildUpdateModel(updatedDb);

        Assert.IsTrue(updatedModel.update(5, DB.h("iname", "Updated")));
        Assert.HasCount(1, updatedDb.UpdateWhere);
        Assert.AreEqual(5, updatedDb.UpdateWhere[0]["id"]);

        var missedDb = new FakeDb { UpdateResult = 0 };
        var missedModel = BuildUpdateModel(missedDb);

        Assert.IsFalse(missedModel.update(6, DB.h("iname", "Missing")));
        Assert.HasCount(1, missedDb.UpdateWhere);
        Assert.AreEqual(6, missedDb.UpdateWhere[0]["id"]);
    }

#if isSQLite
    [TestMethod]
    [DataRow("id")]
    [DataRow("widget_key")]
    public void Multi_UsesTheConfiguredIdentityColumn(string identity)
    {
        using var file = new SqliteFile();
        using var scope = new FwTestScope(file.CreateDb);
        var model = new LookupModel(scope.Fw) { field_id = identity };
        var db = scope.Fw.db;

        // The table does not exist yet, so an empty input must avoid a database query.
        Assert.HasCount(0, model.multi(System.Array.Empty<int>()));

        var keyColumn = db.qid(identity);
        db.exec($"CREATE TABLE lookup_rows ({keyColumn} INTEGER PRIMARY KEY, iname TEXT NOT NULL)");
        db.exec($"INSERT INTO lookup_rows ({keyColumn}, iname) VALUES (7, 'North'), (8, 'South'), (9, 'Unselected')");

        var rows = model.multi(new[] { 8, 7 });

        CollectionAssert.AreEquivalent(new[] { 7, 8 }, rows.Select(row => row[identity].toInt()).ToArray());
    }
#endif

    [TestMethod]
    public void ListSelectOptions_ReturnsActiveRowsByDefault()
    {
        var db = new FakeDb();
        db.Results.Enqueue(new DBList
        {
            new DBRow(new FwDict { ["id"] = "1", ["iname"] = "Active", ["status"] = "0" }),
        });
        var model = BuildModel(db);

        var rows = model.listSelectOptions();

        Assert.HasCount(1, rows);
        Assert.HasCount(1, db.SqlCalls);
        StringAssert.Contains(db.SqlCalls[0], "[status] = @status_active");
        StringAssert.Contains(db.SqlCalls[0], "[status] AS status");
        Assert.AreEqual(0, db.ParamCalls[0]["status_active"]);
    }

    [TestMethod]
    public void ListSelectOptions_ReturnsActiveStatusAliasWhenModelHasNoStatusField()
    {
        var db = new FakeDb();
        db.Results.Enqueue(new DBList
        {
            new DBRow(new FwDict { ["id"] = "1", ["iname"] = "Active" }),
        });
        var fw = TestHelpers.CreateFw();
        fw.db = db;
        var model = new NoStatusLookupModel(fw);

        var rows = model.listSelectOptions();

        Assert.HasCount(1, rows);
        Assert.HasCount(1, db.SqlCalls);
        StringAssert.Contains(db.SqlCalls[0], "0 AS status");
        Assert.IsFalse(db.SqlCalls[0].Contains("[status] = @status_active"));
        Assert.IsFalse(db.ParamCalls[0].ContainsKey("status_active"));
    }

    [TestMethod]
    public void ListSelectOptions_IncludesOnlySelectedInactiveOnEdit()
    {
        var db = new FakeDb();
        db.Results.Enqueue(new DBList
        {
            new DBRow(new FwDict { ["id"] = "1", ["iname"] = "Active", ["status"] = "0" }),
            new DBRow(new FwDict { ["id"] = "2", ["iname"] = "Inactive", ["status"] = "10" }),
        });
        var model = BuildModel(db);
        var def = new FwDict
        {
            ["record_id"] = 10,
            ["field"] = "lookup_id",
            ["i"] = new FwDict { ["id"] = 10, ["lookup_id"] = 2 },
        };

        var rows = model.listSelectOptions(def);

        Assert.HasCount(2, rows);
        Assert.AreEqual("Inactive" + FwModel.LOOKUP_INACTIVE_SUFFIX, rows[1]["iname"]);
        Assert.AreEqual("text-muted", rows[1]["class"]);
        Assert.HasCount(1, db.SqlCalls);
        StringAssert.Contains(db.SqlCalls[0], "[status] <> @status_deleted");
        StringAssert.Contains(db.SqlCalls[0], "[id] = @selected_id");
        Assert.AreEqual(2, db.ParamCalls[0]["selected_id"]);
    }

    [TestMethod]
    public void ListSelectOptions_SelectedIdRespectsLookupFiltersByDefault()
    {
        var db = new FakeDb();
        db.Results.Enqueue([]);
        var model = BuildModel(db);
        var def = new FwDict
        {
            ["record_id"] = 10,
            ["field"] = "lookup_id",
            ["i"] = new FwDict { ["id"] = 10, ["lookup_id"] = 2 },
        };

        model.listSelectOptions(def, baseWhere: DB.h("parent_id", 0));

        Assert.HasCount(1, db.SqlCalls);
        StringAssert.Contains(db.SqlCalls[0], "[parent_id] = @lookup_filter_0");
        StringAssert.Contains(db.SqlCalls[0], "[status] <> @status_deleted");
        StringAssert.Contains(db.SqlCalls[0], "([status] = @status_active OR [id] = @selected_id)");
        Assert.IsFalse(db.SqlCalls[0].Contains("OR ([status] <> @status_deleted AND [id] = @selected_id)"));
        Assert.AreEqual(0, db.ParamCalls[0]["lookup_filter_0"]);
        Assert.AreEqual(2, db.ParamCalls[0]["selected_id"]);
    }

    [TestMethod]
    public void ListSelectOptions_IgnoresInactiveDefaultsOnAdd()
    {
        var db = new FakeDb();
        db.Results.Enqueue(new DBList
        {
            new DBRow(new FwDict { ["id"] = "1", ["iname"] = "Active", ["status"] = "0" }),
        });
        var model = BuildModel(db);
        var def = new FwDict
        {
            ["record_id"] = 0,
            ["field"] = "lookup_id",
            ["i"] = new FwDict { ["id"] = 0, ["lookup_id"] = 2 },
        };

        var rows = model.listSelectOptions(def);

        Assert.HasCount(1, rows);
        Assert.HasCount(1, db.SqlCalls);
        Assert.IsFalse(db.ParamCalls[0].ContainsKey("selected_id"));
    }

    [TestMethod]
    public void ListSelectedLookupIds_NormalizesEnumerableAndDistinctIds()
    {
        var model = BuildModel(new FakeDb());
        var ids = model.listSelectedLookupIds(null, new object?[] { 2, "3", 2, 0, "bad" });

        CollectionAssert.AreEqual(new[] { 2, 3 }, ids);
    }

    [TestMethod]
    public void ListSelectOptions_UsesInForEnumerableSelectedIds()
    {
        var db = new FakeDb();
        db.Results.Enqueue(new DBList
        {
            new DBRow(new FwDict { ["id"] = "2", ["iname"] = "Inactive", ["status"] = "10" }),
        });
        var model = BuildModel(db);

        model.listSelectOptions(null, new[] { 2 });

        StringAssert.Contains(db.SqlCalls[0], "[id] IN (2)");
        Assert.IsFalse(db.ParamCalls[0].ContainsKey("selected_id"));
    }

    [TestMethod]
    public void ListSelectOptionsName_IncludesSelectedInactiveNameOnEdit()
    {
        var db = new FakeDb();
        db.Results.Enqueue(new DBList
        {
            new DBRow(new FwDict { ["id"] = "Active", ["iname"] = "Active", ["status"] = "0" }),
            new DBRow(new FwDict { ["id"] = "Inactive Name", ["iname"] = "Inactive Name", ["status"] = "10" }),
        });
        var model = BuildModel(db);
        var def = new FwDict
        {
            ["record_id"] = 10,
            ["field"] = "lookup_name",
            ["i"] = new FwDict { ["id"] = 10, ["lookup_name"] = "Inactive Name" },
        };

        var rows = model.listSelectOptionsName(def);

        Assert.HasCount(2, rows);
        Assert.AreEqual("Inactive Name" + FwModel.LOOKUP_INACTIVE_SUFFIX, rows[1]["iname"]);

        Assert.HasCount(1, db.SqlCalls);
        StringAssert.Contains(db.SqlCalls[0], "[iname] = @selected_value");
        Assert.AreEqual("Inactive Name", db.ParamCalls[0]["selected_value"]);
    }

    [TestMethod]
    public void UsersListSelectOptions_UsesFullNameExpressionWithBaseInactiveRule()
    {
        var db = new FakeDb();
        db.Results.Enqueue(new DBList
        {
            new DBRow(new FwDict { ["id"] = "2", ["iname"] = "Inactive User", ["status"] = "10" }),
        });
        var fw = TestHelpers.CreateFw();
        fw.db = db;
        var users = new Users();
        users.init(fw);
        var def = new FwDict
        {
            ["record_id"] = 10,
            ["field"] = "users_id",
            ["i"] = new FwDict { ["id"] = 10, ["users_id"] = 2 },
        };

        users.listSelectOptions(def);

        Assert.HasCount(1, db.SqlCalls);
        StringAssert.Contains(db.SqlCalls[0], "CONCAT(fname, ' ', lname) AS iname");
        StringAssert.Contains(db.SqlCalls[0], "[status] <> @status_deleted");
        StringAssert.Contains(db.SqlCalls[0], "[id] = @selected_id");
        Assert.AreEqual(2, db.ParamCalls[0]["selected_id"]);
    }

    [TestMethod]
    public void DemosParentListSelectOptions_ForwardsOptionalArguments()
    {
        var db = new FakeDb();
        db.Results.Enqueue(new DBList
        {
            new DBRow(new FwDict { ["id"] = "Inactive Demo", ["iname"] = "Inactive Demo", ["status"] = "10" }),
        });
        var fw = TestHelpers.CreateFw();
        fw.db = db;
        var demos = new Demos();
        demos.init(fw);
        var def = new FwDict
        {
            ["lookup_params"] = "parent",
            ["record_id"] = 10,
            ["field"] = "demo_name",
            ["i"] = new FwDict { ["id"] = 10, ["demo_name"] = "Inactive Demo" },
        };

        demos.listSelectOptions(def, "Inactive Demo", valueFromIname: true, baseWhere: DB.h("demo_dicts_id", 7), inameSql: "UPPER(iname)");

        Assert.HasCount(1, db.SqlCalls);
        StringAssert.Contains(db.SqlCalls[0], "UPPER(iname) AS iname");
        StringAssert.Contains(db.SqlCalls[0], "[demo_dicts_id] = @lookup_filter_0");
        StringAssert.Contains(db.SqlCalls[0], "[parent_id] = @lookup_filter_1");
        StringAssert.Contains(db.SqlCalls[0], "(([demo_dicts_id] = @lookup_filter_0 AND [parent_id] = @lookup_filter_1) AND [status] = @status_active)");
        StringAssert.Contains(db.SqlCalls[0], "OR ([status] <> @status_deleted AND [iname] = @selected_value)");
        Assert.AreEqual(7, db.ParamCalls[0]["lookup_filter_0"]);
        Assert.AreEqual(0, db.ParamCalls[0]["lookup_filter_1"]);
        Assert.AreEqual("Inactive Demo", db.ParamCalls[0]["selected_value"]);
    }

    [TestMethod]
    public void SortByCheckedPrio_HandlesNumericPrioritiesAndMissingLink()
    {
        var model = BuildModel(new FakeDb());
        model.field_prio = "prio";
        var rows = model.sortByCheckedPrio(
        [
            new() { ["id"] = 1, ["is_checked"] = true, ["_link"] = new FwDict { ["prio"] = 10 } },
            new() { ["id"] = 2, ["is_checked"] = false },
            new() { ["id"] = 3, ["is_checked"] = true, ["_link"] = new FwDict { ["prio"] = 2 } },
        ]);

        CollectionAssert.AreEqual(new[] { 3, 1, 2 }, rows.Select(row => row["id"].toInt()).ToArray());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ListLinkedByMainId_OrdersCheckedOptionsWithOptionalPriority(bool isPrioritized)
    {
        var db = new FakeDb();
        db.Results.Enqueue(
        [
            new DBRow(new FwDict { ["id"] = 1, ["iname"] = "Later priority", ["status"] = 0 }),
            new DBRow(new FwDict { ["id"] = 3, ["iname"] = "First unchecked", ["status"] = 0 }),
            new DBRow(new FwDict { ["id"] = 4, ["iname"] = "First tie", ["status"] = 0 }),
            new DBRow(new FwDict { ["id"] = 2, ["iname"] = "Second tie", ["status"] = 0 }),
            new DBRow(new FwDict { ["id"] = 5, ["iname"] = "Second unchecked", ["status"] = 0 }),
        ]);
        var fw = TestHelpers.CreateFw();
        fw.db = db;
        var junction = new JunctionModel(fw, new LookupModel(fw),
        [
            new DBRow(new FwDict { ["main_id"] = 10, ["lookup_key"] = 1, ["prio"] = 10 }),
            new DBRow(new FwDict { ["main_id"] = 10, ["lookup_key"] = 2, ["prio"] = 2 }),
            new DBRow(new FwDict { ["main_id"] = 10, ["lookup_key"] = 4, ["prio"] = 2 }),
        ])
        {
            field_prio = isPrioritized ? "prio" : "",
        };

        var rows = junction.listLinkedByMainId(10);

        var expected = isPrioritized ? new[] { 4, 2, 1, 3, 5 } : new[] { 1, 4, 2, 3, 5 };
        CollectionAssert.AreEqual(expected, rows.Select(row => row["id"].toInt()).ToArray());
    }

    [TestMethod]
    public void ListLinkedByMainId_UsesNormalizedOptionIdForCustomLookupKey()
    {
        var fw = TestHelpers.CreateFw();
        var selectedKey = new string(new[] { 'B', '2' });
        var lookup = new CustomIdLookupModel(fw,
        [
            new FwDict { ["id"] = "A1", ["iname"] = "Alpha" },
            new FwDict { ["id"] = "B2", ["iname"] = "Beta" },
        ]);
        var junction = new JunctionModel(fw, lookup,
        [
            new DBRow(new FwDict { ["main_id"] = "10", ["lookup_key"] = selectedKey }),
        ]);

        var rows = junction.listLinkedByMainId(10);

        var alpha = rows.First(row => row["id"].toStr() == "A1");
        var beta = rows.First(row => row["id"].toStr() == "B2");
        Assert.IsFalse(alpha["is_checked"].toBool());
        Assert.IsTrue(beta["is_checked"].toBool());
    }
}
