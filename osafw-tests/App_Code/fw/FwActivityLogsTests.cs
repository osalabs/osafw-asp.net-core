using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections;
using System.Data;
using System.Linq;

namespace osafw.Tests;

[TestClass]
public class FwActivityLogsTests
{
    private class StubLogTypes : FwLogTypes
    {
        public override DBRow oneByIcode(string icode) => new DBRow(new FwDict { ["id"] = "2", ["itype"] = FwLogTypes.ITYPE_SYSTEM });
        public override DBRow one(int id) => new DBRow(new FwDict { ["id"] = id.toStr(), ["itype"] = FwLogTypes.ITYPE_SYSTEM });
    }

    private class StubEntities : FwEntities
    {
        public override int idByIcodeOrAdd(string entity_icode) => 11;
    }

    private class StubUsers : Users
    {
        public override void checkReadOnly(int id = -1) { }
        public override bool isReadOnly(int id = -1) => false;
        public override bool isAccessLevel(int min_acl) => true;
        public override FwDict getRBAC(int? users_id = null, string? resource_icode = null) => [];
        public override DBRow one(int id) => new DBRow(new FwDict { ["id"] = id.toStr(), ["att_id"] = "0", ["iname"] = $"User{id}" });
        public override string iname(object? id) => $"User{id}";
    }

    private class TestActivityLogs : FwActivityLogs
    {
        public FwDict? LastAddFields;
        public DBList StubRows { get; set; } = [];

        public override int add(FwDict item)
        {
            LastAddFields = item;
            return 77;
        }

        public override DBList listByEntity(string entity_icode, int id, IList? log_types_icodes = null)
        {
            return StubRows;
        }
    }

    private sealed class AuditUpdateDb(bool? storedBit) : RejectingDb
    {
        public int SchemaLoads { get; private set; }
        public FwDict? WrittenFields { get; private set; }

        public override FwList loadTableSchemaFull(string table)
        {
            Assert.AreEqual("audit_test", table);
            SchemaLoads++;
            return
            [
                new FwDict { ["name"] = "is_enabled", ["fw_type"] = "int", ["fw_subtype"] = "bit", ["is_nullable"] = 1 },
                new FwDict { ["name"] = "iname", ["fw_type"] = "varchar", ["fw_subtype"] = "nvarchar" }
            ];
        }

        public override DBRow row(string table, FwDict where, string order_by = "")
        {
            Assert.AreEqual("audit_test", table);
            Assert.AreEqual(7, where["id"]);

            using var data = new DataTable();
            data.Columns.Add("id", typeof(int));
            data.Columns.Add("is_enabled", typeof(bool));
            data.Columns.Add("iname", typeof(string));
            data.Rows.Add(7, (object?)storedBit ?? DBNull.Value, "True");

            using var reader = data.CreateDataReader();
            Assert.IsTrue(reader.Read());
            return readRow(reader);
        }

        public override int update(string table, FwDict fields, FwDict where)
        {
            Assert.AreEqual("audit_test", table);
            Assert.AreEqual(7, where["id"]);
            Assert.IsNull(WrittenFields, "Expected exactly one write.");
            WrittenFields = new FwDict(fields);
            return 1;
        }
    }

    private sealed class AuditModel(FW fw) : FwModel(fw);

    private sealed class AuditUpdateController : FwController
    {
        public AuditUpdateController(FW fw, FwModel model) : base(fw)
        {
            model0 = model;
        }
    }

    private static TestActivityLogs BuildLogs(FW fw)
    {
        var logs = new TestActivityLogs();
        logs.init(fw);
        return logs;
    }

    private sealed class FailingActivityLogs : FwActivityLogs
    {
        public bool WasCalled { get; private set; }

        public override int add(FwDict item)
        {
            WasCalled = true;
            throw new InvalidOperationException("Unavailable activity store");
        }
    }

    [TestMethod]
    public void LogActivity_DoesNotFailCallerWhenActivityStoreFails()
    {
        using var fw = TestHelpers.CreateFw();
        fw.is_log_events = true;
        TestHelpers.RegisterModel(fw, (FwLogTypes)new StubLogTypes());
        TestHelpers.RegisterModel(fw, (FwEntities)new StubEntities());
        var logs = new FailingActivityLogs();
        logs.init(fw);
        TestHelpers.RegisterModel(fw, (FwActivityLogs)logs);
        fw.logActivity(FwLogTypes.ICODE_ADDED, "demo", 10);
        Assert.IsTrue(logs.WasCalled);
    }

    [TestMethod]
    [DataRow(true, "1", "True", false, false)]
    [DataRow(false, "0", "True", false, false)]
    [DataRow(false, "1", "True", true, false)]
    [DataRow(true, "1", "1", false, true)]
    [DataRow(null, "0", "True", true, false)]
    public void ModelUpdate_LogsOnlyGenuineBitAndTextChanges(bool? storedBit, string submittedBit, string submittedText,
        bool is_bit_changed, bool is_text_changed)
    {
        var db = new AuditUpdateDb(storedBit);
        using var scope = new FwTestScope(_ => db);
        var fw = scope.Fw;
        TestHelpers.RegisterModel(fw, (FwLogTypes)new StubLogTypes());
        TestHelpers.RegisterModel(fw, (FwEntities)new StubEntities());
        var logs = BuildLogs(fw);
        TestHelpers.RegisterModel(fw, (FwActivityLogs)logs);
        var model = new AuditModel(fw) { table_name = "audit_test" };
        var controller = new AuditUpdateController(fw, model);
        var fields = new FwDict { ["is_enabled"] = submittedBit, ["iname"] = submittedText };

        Assert.AreEqual(7, controller.modelAddOrUpdate(7, fields));

        var written = db.WrittenFields ?? throw new AssertFailedException("Expected a database update.");
        Assert.AreEqual(submittedBit, written["is_enabled"]);
        Assert.AreEqual(submittedText, written["iname"]);
        Assert.AreSame(DB.NOW, written["upd_time"]);
        Assert.AreEqual(1, db.SchemaLoads);

        if (!is_bit_changed && !is_text_changed)
        {
            Assert.IsNull(logs.LastAddFields, "Equivalent BIT values must not create an update event.");
            return;
        }

        var activity = logs.LastAddFields ?? throw new AssertFailedException("Expected an activity event.");
        Assert.AreEqual(7, activity["item_id"]);
        var payload = Utils.jsonDecodeDict(activity["payload"].toStr());
        var changes = payload?["fields"] as FwDict ?? throw new AssertFailedException("Expected the changed fields.");
        Assert.HasCount(1, changes);
        if (is_bit_changed)
            Assert.AreEqual(submittedBit, changes["is_enabled"]);
        if (is_text_changed)
            Assert.AreEqual(submittedText, changes["iname"]);
    }

    [TestMethod]
    public void AddSimple_PopulatesFieldsAndPayload()
    {
        var fw = TestHelpers.CreateFw();
        fw.Session("user_id", "3");
        TestHelpers.RegisterModel(fw, (FwLogTypes)new StubLogTypes());
        TestHelpers.RegisterModel(fw, (FwEntities)new StubEntities());
        var logs = BuildLogs(fw);

        var payload = new FwDict { ["fields"] = new FwDict { ["name"] = "value" } };
        var id = logs.addSimple("comment", "demo", 10, "desc", payload);

        Assert.AreEqual(77, id);
        Assert.IsNotNull(logs.LastAddFields);
        Assert.AreEqual(10, logs.LastAddFields!["item_id"]);
        Assert.AreEqual(3, logs.LastAddFields!["users_id"]);
        var storedPayloadObj = Utils.jsonDecode(logs.LastAddFields!["payload"].toStr());
        var storedPayload = storedPayloadObj as FwDict ?? [];
        Assert.AreEqual("value", ((FwDict)storedPayload["fields"]!)["name"]);
    }

    [TestMethod]
    public void ListByEntityForUI_MergesSystemUpdates()
    {
        var fw = TestHelpers.CreateFw();
        TestHelpers.RegisterModel(fw, (FwLogTypes)new StubLogTypes());
        TestHelpers.RegisterModel(fw, (FwEntities)new StubEntities());
        TestHelpers.RegisterModel(fw, (Users)new StubUsers());
        var logs = BuildLogs(fw);
        var now = DateTime.UtcNow;
        logs.StubRows = new DBList
        {
            new DBRow(new FwDict
            {
                ["log_types_id"] = "2",
                ["users_id"] = "1",
                ["add_time"] = now.ToString("o"),
                ["idate"] = now.ToString("o"),
                ["upd_time"] = now.ToString("o"),
                ["payload"] = Utils.jsonEncode(new FwDict { ["fields"] = new FwDict { ["pwd"] = "secret", ["name"] = "first" } })
            }),
            new DBRow(new FwDict
            {
                ["log_types_id"] = "2",
                ["users_id"] = "1",
                ["add_time"] = now.AddMinutes(-5).ToString("o"),
                ["idate"] = now.AddMinutes(-5).ToString("o"),
                ["upd_time"] = now.AddMinutes(-5).ToString("o"),
                ["payload"] = Utils.jsonEncode(new FwDict { ["fields"] = new FwDict { ["title"] = "second" } })
            })
        };

        var result = logs.listByEntityForUI("demo", 5);

        Assert.HasCount(1, result);
        var row = result[0] as FwDict ?? [];
        var fields = row["fields"] as FwList ?? [];
        Assert.HasCount(3, fields); // pwd masked + 2 fields
        var pwdField = fields.First(f => ((FwDict)f)["key"].toStr() == "pwd") as FwDict;
        Assert.AreEqual("********", pwdField!["value"]);
    }
}
