using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace osafw.Tests;

[TestClass]
public class DevEntityBuilderTests
{
    [TestMethod]
    public void ListModelsIncludesConcreteSettingsButExcludesFrameworkBases()
    {
        var models = DevEntityBuilder.listModels();

        CollectionAssert.Contains(models, nameof(Settings));
        CollectionAssert.Contains(models, nameof(Users));
        CollectionAssert.DoesNotContain(models, nameof(FwSettings));
        CollectionAssert.DoesNotContain(models, typeof(FwModel<>).Name);
    }

    [TestMethod]
    public void ConfigJsonConverter_DoesNotDuplicateModelKeys()
    {
        var config = new FwDict
        {
            ["model"] = "GeneratedWidgets",
            ["show_fields"] = new FwList
            {
                new FwDict
                {
                    ["field"] = "roles_link",
                    ["type"] = "multi",
                    ["label"] = "Roles",
                    ["model"] = "UsersRoles"
                }
            }
        };
        JsonSerializerOptions options = new()
        {
            WriteIndented = true
        };
        ConfigJsonConverter converter = new();
        converter.setOrderedKeys(converter.ordered_keys_controller);
        options.Converters.Add(converter);

        var json = JsonSerializer.Serialize(config, config.GetType(), options);

        Assert.AreEqual(1, Regex.Matches(json, "\"model\": \"GeneratedWidgets\"").Count);
        Assert.AreEqual(1, Regex.Matches(json, "\"model\": \"UsersRoles\"").Count);
    }

    [TestMethod]
    public void ParseField_DefaultsForeignKeyWithoutTypeToInt()
    {
        var field = InvokeParseField("fieldname2 FK(parent_table.id)", "");

        Assert.AreEqual("fieldname2", field["name"]);
        Assert.AreEqual("int", field["fw_type"]);
        Assert.AreEqual("int", field["fw_subtype"]);
        Assert.AreEqual(10, field["maxlen"]);
        Assert.AreEqual(0, field["default"]);
        var foreignKey = (Dictionary<string, string>)field["foreign_key"]!;
        Assert.AreEqual("fieldname2", foreignKey["column"]);
        Assert.AreEqual("parent_table", foreignKey["pk_table"]);
        Assert.AreEqual("id", foreignKey["pk_column"]);
    }

    [TestMethod]
    public void IsFwTableName_ExcludesCurrentFrameworkPersistenceTables()
    {
        foreach (var table in new[]
        {
            "users_cookies", "fwreports", "kb_articles", "rag_sources", "rag_chunks",
            "assistant_threads", "assistant_messages", "assistant_runs", "assistant_runs_events",
            "assistant_memories", "assistant_feedback", "resources", "permissions", "roles",
            "roles_resources_permissions", "users_roles"
        })
            Assert.IsTrue(DevEntityBuilder.isFwTableName(table), table);

        Assert.IsFalse(DevEntityBuilder.isFwTableName("customer_orders"));
    }

    [TestMethod]
    [DataRow("customer_name varchar(30) UI:label(Primary NULL or Unique)", "Primary NULL or Unique", 0, false, false, "")]
    [DataRow("customer_name varchar(30) NULL UNIQUE PRIMARY UI:label(Customer)", "Customer", 1, true, true, null)]
    [DataRow("contact_date date NOT NULL UI:label(Unique primary date)", "Unique primary date", 0, false, false, null)]
    [DataRow("details varchar(30) DEFAULT('Think UI: later') UNIQUE UI:label(Primary contact)", "Primary contact", 0, true, false, "'Think UI: later'")]
    [DataRow("customer_name varchar(30)UI:label(Customer)", "Customer", 0, false, false, "")]
    public void ParseField_UiLabelsDoNotChangeSchemaAttributes(string declaration, string label, int nullable, bool isUnique, bool isPrimary, string? defaultValue)
    {
        var field = InvokeParseField(declaration, "");

        Assert.AreEqual(nullable, field["is_nullable"]);
        Assert.AreEqual(isUnique, field["unique"]);
        Assert.AreEqual(isPrimary, field["is_primary"]);
        Assert.AreEqual(defaultValue, field.GetValueOrDefault("default"));
        var ui = (Dictionary<string, object?>)field["ui"]!;
        Assert.AreEqual(label, ui["label"]);
    }

    [TestMethod]
    public void ParseEntities_KeepsSchemaAndUiSeparateWhenDefaultsAreQuoted()
    {
        const string DECLARATIONS = """
            Customers nostd
            details varchar(30) DEFAULT('Think ''twice'' ( UI: later') UI:label(Primary NULL or Unique)
            reference varchar(30) DEFAULT(N'Think ) INDEX (outside) UI: later') UNIQUE UI:label(Reference)
            nested varchar(30) DEFAULT(CONCAT('a',N')) UI: later')) UNIQUE UI:label(Combined)
            owner varchar(30) DEFAULT(Bob's) UI:label(Unique owner)
            combined varchar(30) DEFAULT('a'+') UI: inner') UNIQUE UI:label(Concatenated)
            unicode varchar(30) DEFAULT(N'a'+N') UI: inner') UNIQUE UI:label(Unicode)
            key_field int NOT NULL
            PRIMARY (key_field)
            """;
        using var fw = TestHelpers.CreateFw();
        var parse = typeof(DevEntityBuilder).GetMethod("ParseEntities", BindingFlags.Static | BindingFlags.NonPublic)!;
        var entity = ((FwList)parse.Invoke(null, [DECLARATIONS, fw])!)[0];

        var fields = (List<Dictionary<string, object?>>)entity["fields"]!;
        Assert.HasCount(7, fields);
        Assert.AreEqual(0, fields[0]["is_nullable"]);
        var details = (Dictionary<string, object?>)fields[0]["ui"]!;
        var reference = (Dictionary<string, object?>)fields[1]["ui"]!;
        var nested = (Dictionary<string, object?>)fields[2]["ui"]!;
        var owner = (Dictionary<string, object?>)fields[3]["ui"]!;
        Assert.AreEqual("Primary NULL or Unique", details["label"]);
        Assert.AreEqual("Reference", reference["label"]);
        Assert.AreEqual("Combined", nested["label"]);
        Assert.AreEqual("Unique owner", owner["label"]);
        Assert.AreEqual("Bob's", fields[3]["default"]);
        var combined = (Dictionary<string, object?>)fields[4]["ui"]!;
        var unicode = (Dictionary<string, object?>)fields[5]["ui"]!;
        Assert.AreEqual("Concatenated", combined["label"]);
        Assert.AreEqual("Unicode", unicode["label"]);

        var indexes = (Dictionary<string, string>)entity["indexes"]!;
        CollectionAssert.AreEquivalent(new[] { "reference", "nested", "combined", "unicode", "key_field" }, indexes.Values.ToArray());
        Assert.AreEqual("key_field", indexes["PK"]);
    }

    private static Dictionary<string, object?> InvokeParseField(string line, string comment)
    {
        return DevEntityBuilder.ParseField(line, comment)
            ?? throw new InvalidOperationException("DevEntityBuilder.ParseField returned null.");
    }
}
