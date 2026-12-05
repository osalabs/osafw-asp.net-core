using Microsoft.VisualStudio.TestTools.UnitTesting;
using osafw;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;

namespace osafw.Tests;

[TestClass]
public class DevCodeGenTests
{
    [TestMethod]
    [DataRow("./choices.sel", false)]
    [DataRow("choices.sel", false)]
    [DataRow("/choices.sel", false)]
    [DataRow("./nested-v1/options_2.sel", false)]
    [DataRow("/common-v1/options_2.sel", false)]
    [DataRow("./choices.sel", true)]
    [DataRow("/choices.sel", true)]
    public void ExtractedSelectReadsItsConfiguredTemplateAndKeepsTheSelection(string lookup_tpl, bool is_multiple)
    {
        var field = new FwDict
        {
            ["field"] = "category_id",
            ["type"] = "select",
            ["lookup_tpl"] = lookup_tpl,
            ["multiple"] = is_multiple,
            ["is_option0"] = true,
            ["is_option_empty"] = true,
            ["option0_title"] = "Choose a category",
            ["class_control"] = "select2",
            ["attrs_control"] = "data-live-search=\"true\""
        };
        string extracted = extractSelectForm(field);

        Assert.IsFalse(extracted.Contains("select_TODO", StringComparison.Ordinal));
        StringAssert.Contains(extracted, "select=\"i[category_id]\"");
        Assert.AreEqual(is_multiple, extracted.Contains(" multi>", StringComparison.Ordinal));

        var root = Path.Combine(Path.GetTempPath(), "osafw-select-extract-" + Guid.NewGuid().ToString("N"));
        var controller_directory = Path.Combine(root, "admin", "items");
        var form_directory = Path.Combine(controller_directory, "showform");
        Directory.CreateDirectory(form_directory);
        try
        {
            // The selector exists only at runtime, after extraction. Relative config paths
            // belong to the controller directory, not the generated form's directory.
            var selector_root = lookup_tpl.StartsWith('/') ? root : controller_directory;
            var selector_path = Path.Combine(selector_root, lookup_tpl.TrimStart('.', '/'));
            Directory.CreateDirectory(Path.GetDirectoryName(selector_path)!);
            File.WriteAllText(selector_path, "a|Alpha\r\nb|Beta\r\nc|<em>Other & more</em>");
            File.WriteAllText(Path.Combine(form_directory, "form.html"), extracted);

            var renderer = new ParsePage(new ParsePageOptions { TemplatesRoot = root });
            var item = new FwDict { ["category_id"] = is_multiple ? "a, b" : "b" };
            string html = renderer.parse_page("/admin/items/showform", "form.html", new FwDict { ["i"] = item });

            StringAssert.Contains(html, "name=\"item[category_id]\"");
            StringAssert.Contains(html, "value=\"a\"" + (is_multiple ? " selected" : "") + ">Alpha</option>");
            StringAssert.Contains(html, "value=\"b\" selected>Beta</option>");
            StringAssert.Contains(html, "value=\"c\">&lt;em&gt;Other &amp; more&lt;/em&gt;</option>");
            StringAssert.Contains(html, "value=\"0\">Choose a category</option>");
            StringAssert.Contains(html, "value=\"\">Choose a category</option>");
            StringAssert.Contains(html, "class=\"form-select select2\"");
            StringAssert.Contains(html, "data-live-search=\"true\"");
            Assert.AreEqual(is_multiple, html.Contains(" multiple", StringComparison.Ordinal));

            item["category_id"] = "c";
            string changed = renderer.parse_page("/admin/items/showform", "form.html", new FwDict { ["i"] = item });
            StringAssert.Contains(changed, "value=\"c\" selected>");
            Assert.IsFalse(changed.Contains("value=\"b\" selected", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    [DataRow("../choices.sel", "category_id")]
    [DataRow("./../choices.sel", "category_id")]
    [DataRow("/common/../choices.sel", "category_id")]
    [DataRow("./common/./choices.sel", "category_id")]
    [DataRow("//choices.sel", "category_id")]
    [DataRow("/common//choices.sel", "category_id")]
    [DataRow("choices\\other.sel", "category_id")]
    [DataRow("C:/choices.sel", "category_id")]
    [DataRow("/choices.sel\" noescape", "category_id")]
    [DataRow("/choices<~payload>.sel", "category_id")]
    [DataRow("/choices.sel\r\n", "category_id")]
    [DataRow("/choices%2fsecret.sel", "category_id")]
    [DataRow("/choices*.sel", "category_id")]
    [DataRow("/choices.html", "category_id")]
    [DataRow("/choices.sel", "category_id] noescape")]
    [DataRow("/choices.sel", "category_id\"><~payload")]
    [DataRow("/choices.sel", "category[id]")]
    public void ExtractedSelectRejectsUnsafeDirectiveInputs(string lookup_tpl, string field_name)
    {
        var field = new FwDict
        {
            ["field"] = field_name,
            ["type"] = "select",
            ["lookup_tpl"] = lookup_tpl,
            ["select_options_tag"] = "<~unvalidated_template select=\"i[category_id]\">"
        };

        string extracted = extractSelectForm(field);

        Assert.AreEqual("", field["select_options_tag"]);
        StringAssert.Contains(extracted, "<~select_TODO select=\"i[TODO]\">");
        Assert.IsFalse(extracted.Contains("<~unvalidated_template", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("inline")]
    [DataRow("lookup_model")]
    [DataRow("lookup_table")]
    public void ExtractedSelectKeepsTheManualFallbackForOtherSources(string source)
    {
        var field = new FwDict
        {
            ["field"] = "category_id",
            ["type"] = "select"
        };
        if (source == "inline")
        {
            field["options"] = new FwDict { ["a"] = "Alpha" };
        }
        else
        {
            // The existing source precedence wins even when lookup_tpl is also present.
            field[source] = "Categories";
            field["lookup_tpl"] = "/choices.sel";
        }

        string extracted = extractSelectForm(field);

        StringAssert.Contains(extracted, "name=\"item[category_id]\"");
        StringAssert.Contains(extracted, "<~select_TODO select=\"i[TODO]\">");
    }

    private static string extractSelectForm(FwDict field)
    {
        var fields = new FwList { field };
        DevCodeGen.makeValueTags(fields);
        var extractor = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        return extractor.parse_page("/admin/items/show", "/common/form/showform/extract/form.html", new FwDict { ["fields"] = fields });
    }

    private sealed class MenuDb : DB
    {
        public bool IsMenuWritten;
        public MenuDb() : base("", DBTYPE_SQLSRV) { }
        public override DBRow row(string table, FwDict where, string order_by = "") => [];
        public override int insert(string table, FwDict fields)
        {
            Assert.AreEqual("menu_items", table);
            IsMenuWritten = true;
            return 1;
        }
    }

    [TestMethod]
    [DataRow("dynamic", "AdminDemosDynamic", "demosdynamic", "FwDynamicController")]
    [DataRow("vue", "AdminDemosVue", "demosvue", "FwVueController")]
    public void CreateController_ExcludesDemoValidation(string type, string sourceClass, string sourceFolder, string baseClass)
    {
        var repoRoot = TestHelpers.RepoRoot();
        var tempRoot = Path.Combine(Path.GetTempPath(), "osafw-controller-" + Guid.NewGuid().ToString("N"));
        var controllerDir = Path.Combine(tempRoot, "App_Code", "controllers");
        var templateDir = Path.Combine(tempRoot, "App_Data", "template");
        Directory.CreateDirectory(controllerDir);
        try
        {
            File.Copy(Path.Combine(repoRoot, "osafw-app", "App_Code", "controllers", sourceClass + ".cs"),
                Path.Combine(controllerDir, sourceClass + ".cs"));
            Utils.CopyDirectory(Path.Combine(repoRoot, "osafw-app", "App_Data", "template", "admin", sourceFolder),
                Path.Combine(templateDir, "admin", sourceFolder), true);
            var fw = TestHelpers.CreateFw(new Dictionary<string, string?>
            {
                ["appSettings:site_root"] = tempRoot,
                ["appSettings:template"] = templateDir,
                ["appSettings:log"] = Path.Combine(tempRoot, "main.log")
            });
            var entity = new FwDict
            {
                ["model_name"] = "GeneratedWidgets", ["table"] = "generated_widgets", ["is_fw"] = true,
                ["controller"] = new FwDict { ["url"] = "/Admin/GeneratedWidgets", ["title"] = "Widgets", ["type"] = type },
                ["fields"] = new FwList
                {
                    Field("id", "int", 0, isNullable: false, isIdentity: true),
                    Field("iname", "varchar", 80, isNullable: false),
                    Field("status", "int", 0, isNullable: false, defaultValue: "0")
                },
                ["foreign_keys"] = new FwList()
            };
            var db = new MenuDb();
            Assert.IsTrue(new DevCodeGen(fw, db).createController(entity, []));
            var source = File.ReadAllText(Path.Combine(controllerDir, "AdminGeneratedWidgets.cs"));
            StringAssert.Contains(source, "AdminGeneratedWidgetsController : " + baseClass);
            StringAssert.Contains(source, "public override void init(FW fw)");
            Assert.IsFalse(source.Contains("Validate(") || source.Contains("validation-") || source.Contains("DemoOnly"));
            Assert.IsTrue(db.IsMenuWritten);
            var config = File.ReadAllText(Path.Combine(templateDir, "admin", "generatedwidgets", "config.json"));
            Assert.IsFalse(config.Contains("Validation demo:") || config.Contains("validation-both"));
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [TestMethod]
    public void CreateController_RejectsReservedApiTypeBeforeGeneration()
    {
        var fw = TestHelpers.CreateFw();
        var entity = new FwDict
        {
            ["model_name"] = "DemoDicts",
            ["controller"] = new FwDict
            {
                ["url"] = "/Admin/GeneratedApi",
                ["title"] = "Generated API",
                ["type"] = "api",
            },
        };

        var ex = Assert.ThrowsExactly<UserException>(
            () => CreateCodeGen(fw).createController(entity, []));

        StringAssert.Contains(ex.Message, "not yet available");
    }

    [TestMethod]
    public void CreateModel_ClearsFieldIcodeWhenTableHasNoIcode()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "osafw-codegen-" + Guid.NewGuid().ToString("N"));
        var modelDir = Path.Combine(tempRoot, "App_Code", "models");
        Directory.CreateDirectory(modelDir);

        try
        {
            File.WriteAllText(
                Path.Combine(modelDir, "DemoDicts.cs"),
                """
                namespace osafw;

                public class DemoDicts : FwModel
                {
                    public DemoDicts() : base()
                    {
                        db_config = "";
                        table_name = "demo_dicts";
                        //###CODEGEN
                    }
                }
                """);

            var fw = TestHelpers.CreateFw(new Dictionary<string, string?>
            {
                ["appSettings:site_root"] = tempRoot,
                ["appSettings:log"] = Path.Combine(tempRoot, "main.log")
            });
            var entity = new FwDict
            {
                ["model_name"] = "GeneratedNoIcode",
                ["table"] = "generated_no_icode",
                ["is_fw"] = true,
                ["fields"] = new FwList
                {
                    Field("id", "int", 0, isNullable: false, isIdentity: true),
                    Field("iname", "varchar", 80, isNullable: false),
                    Field("status", "int", 0, isNullable: false, defaultValue: "0")
                }
            };

            InvokeCreateModel(fw, entity);

            var generated = File.ReadAllText(Path.Combine(modelDir, "GeneratedNoIcode.cs"));
            StringAssert.Contains(generated, "field_icode = \"\";");
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [TestMethod]
    public void UpdateControllerConfig_RemovesCopiedDemoTabFields()
    {
        var fw = TestHelpers.CreateFw();
        var config = new FwDict
        {
            ["form_tabs"] = new FwList
            {
                new FwDict { ["tab"] = "", ["label"] = "Main" },
                new FwDict { ["tab"] = "details", ["label"] = "Details" },
                new FwDict { ["tab"] = "relations", ["label"] = "Relations" },
                new FwDict { ["tab"] = "meta", ["label"] = "Attachments" }
            },
            ["show_fields_details"] = new FwList { new FwDict { ["field"] = "demo_details" } },
            ["show_fields_relations"] = new FwList { new FwDict { ["field"] = "demo_relations" } },
            ["showform_fields_details"] = new FwList { new FwDict { ["field"] = "demo_details" } },
            ["showform_fields_meta"] = new FwList { new FwDict { ["field"] = "demo_meta" } }
        };
        var entity = new FwDict
        {
            ["model_name"] = "GeneratedWidgets",
            ["table"] = "generated_widgets",
            ["is_fw"] = true,
            ["controller"] = new FwDict
            {
                ["url"] = "/Admin/GeneratedWidgets",
                ["title"] = "Generated Widgets",
                ["type"] = "dynamic"
            },
            ["fields"] = new FwList
            {
                Field("id", "int", 0, isNullable: false, isIdentity: true, defaultValue: null),
                Field("iname", "varchar", 80, isNullable: false),
                Field("status", "int", 0, isNullable: false, defaultValue: "0")
            },
            ["foreign_keys"] = new FwList()
        };

        InvokeUpdateControllerConfig(fw, entity, config);

        var formTabs = (IList)config["form_tabs"]!;
        Assert.AreEqual(1, formTabs.Count);
        var mainTab = (FwDict)formTabs[0]!;
        Assert.AreEqual("", mainTab["tab"]);
        Assert.AreEqual("Main", mainTab["label"]);
        Assert.IsTrue(config.ContainsKey("show_fields"));
        Assert.IsTrue(config.ContainsKey("showform_fields"));
        Assert.IsFalse(config.ContainsKey("show_fields_details"));
        Assert.IsFalse(config.ContainsKey("show_fields_relations"));
        Assert.IsFalse(config.ContainsKey("showform_fields_details"));
        Assert.IsFalse(config.ContainsKey("showform_fields_meta"));
    }

    [TestMethod]
    public void UpdateControllerConfig_UsesPlaintextJsonForLongJsonFields()
    {
        var fw = TestHelpers.CreateFw();
        var config = new FwDict
        {
            ["form_tabs"] = new FwList
            {
                new FwDict { ["tab"] = "", ["label"] = "Main" }
            }
        };
        var entity = new FwDict
        {
            ["model_name"] = "GeneratedEvents",
            ["table"] = "generated_events",
            ["is_fw"] = true,
            ["controller"] = new FwDict
            {
                ["url"] = "/Admin/GeneratedEvents",
                ["title"] = "Generated Events",
                ["type"] = "dynamic"
            },
            ["fields"] = new FwList
            {
                Field("id", "int", 0, isNullable: false, isIdentity: true, defaultValue: null),
                Field("iname", "varchar", 80, isNullable: false),
                Field("metadata_json", "varchar", 0, isNullable: true),
                Field("status", "int", 0, isNullable: false, defaultValue: "0")
            },
            ["foreign_keys"] = new FwList()
        };

        InvokeUpdateControllerConfig(fw, entity, config);

        var showField = FindField((FwList)config["show_fields"]!, "metadata_json");
        var showFormField = FindField((FwList)config["showform_fields"]!, "metadata_json");
        Assert.AreEqual("plaintext_json", showField["type"]);
        Assert.AreEqual("textarea", showFormField["type"]);
        Assert.AreEqual(8, showFormField["rows"]);
        Assert.AreEqual("font-monospace autoresize", showFormField["class_control"]);
    }

    [TestMethod]
    public void UpdateControllerConfig_MakesComputedFieldsReadonlyAndExcludesThemFromSaves()
    {
        var fw = TestHelpers.CreateFw();
        var computedName = Field("iname", "varchar", 80, isNullable: false, isComputed: true);
        computedName["ui"] = new FwDict
        {
            ["required"] = true,
            ["validate"] = "exists"
        };
        var config = new FwDict();
        var entity = new FwDict
        {
            ["model_name"] = "GeneratedPeople",
            ["table"] = "generated_people",
            ["is_fw"] = true,
            ["controller"] = new FwDict
            {
                ["url"] = "/Admin/GeneratedPeople",
                ["title"] = "Generated People",
                ["type"] = "vue",
                ["is_dynamic_index_edit"] = true
            },
            ["fields"] = new FwList
            {
                Field("id", "int", 0, isNullable: false, isIdentity: true),
                computedName,
                Field("fname", "varchar", 32, isNullable: false),
                Field("lname", "varchar", 32, isNullable: false),
                Field("status", "int", 0, isNullable: false, defaultValue: "0")
            },
            ["foreign_keys"] = new FwList()
        };

        InvokeUpdateControllerConfig(fw, entity, config);

        var showField = FindField((FwList)config["show_fields"]!, "iname");
        var showFormField = FindField((FwList)config["showform_fields"]!, "iname");
        Assert.AreEqual("plaintext", showField["type"]);
        Assert.AreEqual("plaintext", showFormField["type"]);
        Assert.IsFalse(showFormField.ContainsKey("required"));
        Assert.IsFalse(showFormField.ContainsKey("validate"));

        var saveFields = (System.Collections.ICollection)config["save_fields"]!;
        CollectionAssert.DoesNotContain(saveFields, "iname");
        CollectionAssert.Contains(saveFields, "fname");
        CollectionAssert.Contains(saveFields, "lname");
        CollectionAssert.Contains(saveFields, "status");

        Assert.IsTrue(Utils.qh(config["edit_list_defaults"].toStr()).ContainsKey("iname"));
        Assert.IsTrue(((FwDict)config["edit_list_map"]!).ContainsKey("iname"));
    }

    [TestMethod]
    public void BuildLookupInsertSql_ChecksForExistingIcode()
    {
        var fw = TestHelpers.CreateFw();
        var item = new FwDict
        {
            ["igroup"] = "User",
            ["icode"] = "AdminGeneratedLookups",
            ["url"] = "/Admin/GeneratedLookups",
            ["iname"] = "Generated Lookups",
            ["model"] = "GeneratedLookups",
            ["access_level"] = Users.ACL_MANAGER
        };

        var sql = InvokeBuildLookupInsertSql(fw, item);

        StringAssert.Contains(sql, "IF NOT EXISTS");
        StringAssert.Contains(sql, "SELECT 1 FROM fwcontrollers WHERE icode='AdminGeneratedLookups'");
        StringAssert.Contains(sql, "INSERT INTO fwcontrollers");
        StringAssert.Contains(sql, "'/Admin/GeneratedLookups'");
    }

    [TestMethod]
    public void BuildRowPropertyType_UsesDateTimeOffsetSubtype()
    {
        var field = Field("event_time", "datetime", 0, isNullable: true);
        field["fw_subtype"] = "datetimeoffset";

        var result = InvokeBuildRowPropertyType(field);

        Assert.AreEqual("DateTimeOffset?", result);
    }

    [TestMethod]
    public void BuildRowPropertyType_PreservesUnsignedBigIntRange()
    {
        var field = Field("unsigned_count", "int", 0, isNullable: true);
        field["fw_subtype"] = "unsignedbigint";
        field["numeric_precision"] = 20;

        var result = InvokeBuildRowPropertyType(field);

        Assert.AreEqual("ulong?", result);
    }

    [TestMethod]
    public void CreateModel_GeneratesTypedDocumentedAndMappedRowProperties()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "osafw-codegen-" + Guid.NewGuid().ToString("N"));
        var modelDir = Path.Combine(tempRoot, "App_Code", "models");
        Directory.CreateDirectory(modelDir);

        try
        {
            File.WriteAllText(
                Path.Combine(modelDir, "DemoDicts.cs"),
                """
                namespace osafw;

                public class DemoDicts : FwModel
                {
                    public class Row
                    {
                        public int old_field { get; set; }
                    }

                    public DemoDicts() : base()
                    {
                        db_config = "";
                        table_name = "demo_dicts";
                        //###CODEGEN
                    }
                }
                """);

            var fw = TestHelpers.CreateFw(new Dictionary<string, string?>
            {
                ["appSettings:site_root"] = tempRoot,
                ["appSettings:log"] = Path.Combine(tempRoot, "main.log")
            });
            var bigintField = Field("total_count", "int", 0, isNullable: false);
            bigintField["fw_subtype"] = "bigint";
            bigintField["comments"] = "Count <all> & active\r\nSecond line";
            var unsignedBigintField = Field("unsigned_count", "int", 0, isNullable: false);
            unsignedBigintField["fw_subtype"] = "unsignedbigint";
            unsignedBigintField["numeric_precision"] = 20;
            var numericField = Field("amount", "decimal", 0, isNullable: true);
            numericField["fw_subtype"] = "numeric";
            numericField["numeric_precision"] = 18;
            numericField["numeric_scale"] = 4;
            var keywordField = Field("class", "varchar", 80, isNullable: false);
            var leadingDigitField = Field("2fa", "varchar", 80, isNullable: true);
            var escapedNameField = Field("quote\"slash\\name", "varchar", 80, isNullable: true);
            escapedNameField["fw_name"] = "safe_name";
            var duplicateNameField = Field("safe name", "varchar", 80, isNullable: true);
            duplicateNameField["fw_name"] = "safe_name";
            var offsetField = Field("event_time", "datetimeoffset", 0, isNullable: true);
            var computedField = Field("display_name", "varchar", 80, isNullable: true, isComputed: true);
            var entity = new FwDict
            {
                ["model_name"] = "GeneratedMetadata",
                ["table"] = "generated_metadata",
                ["is_fw"] = true,
                ["fields"] = new FwList
                {
                    Field("id", "int", 0, isNullable: false, isIdentity: true),
                    bigintField,
                    unsignedBigintField,
                    numericField,
                    keywordField,
                    leadingDigitField,
                    escapedNameField,
                    duplicateNameField,
                    offsetField,
                    computedField
                }
            };

            InvokeCreateModel(fw, entity);

            var generated = File.ReadAllText(Path.Combine(modelDir, "GeneratedMetadata.cs"));
            StringAssert.Contains(generated, "/// Count &lt;all&gt; &amp; active");
            StringAssert.Contains(generated, "/// Second line");
            StringAssert.Contains(generated, "public long total_count { get; set; }");
            StringAssert.Contains(generated, "public ulong unsigned_count { get; set; }");
            StringAssert.Contains(generated, "public decimal? amount { get; set; }");
            StringAssert.Contains(generated, "public string @class { get; set; } = string.Empty;");
            StringAssert.Contains(generated, "[DBName(\"2fa\")]");
            StringAssert.Contains(generated, "public string? _2fa { get; set; }");
            StringAssert.Contains(generated, "[DBName(\"quote\\\"slash\\\\name\")]");
            StringAssert.Contains(generated, "[DBName(\"safe name\")]");
            StringAssert.Contains(generated, "public string? safe_name_2 { get; set; }");
            StringAssert.Contains(generated, "public DateTimeOffset? event_time { get; set; }");
            StringAssert.Contains(generated, "public string? display_name { get; set; }");
            Assert.IsFalse(generated.Contains("old_field", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [TestMethod]
    public void AddToFormColumns_PlacesWideTextInPrimaryColumn()
    {
        var showFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var showFormFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var allFields = TenGeneratedFields();
        var fld = Field("idesc", "varchar", 0, isNullable: true);
        var sf = new FwDict { ["field"] = "idesc", ["type"] = "markdown" };
        var sff = new FwDict { ["field"] = "idesc", ["type"] = "textarea" };

        var col = InvokeAddToFormColumns(fld, sf, sff, showFieldsTabs, showFormFieldsTabs, Utils.qh("id status add_time add_users_id upd_time upd_users_id"), allFields);

        Assert.AreEqual(0, col);
        Assert.AreSame(sf, showFieldsTabs[""][0][0]);
        Assert.AreEqual(2, showFieldsTabs[""].Count);
        Assert.AreEqual(0, showFieldsTabs[""][1].Count);
    }

    [TestMethod]
    public void AddToFormColumns_BalancesCompactFieldsOnlyWhenRightStaysLighter()
    {
        var showFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var showFormFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var allFields = TenGeneratedFields();
        var firstField = Field("short_name", "varchar", 80, isNullable: false);
        var firstShow = new FwDict { ["field"] = "short_name", ["type"] = "plaintext" };
        var firstForm = new FwDict { ["field"] = "short_name", ["type"] = "input" };
        var secondField = Field("short_code", "varchar", 80, isNullable: false);
        var secondShow = new FwDict { ["field"] = "short_code", ["type"] = "plaintext" };
        var secondForm = new FwDict { ["field"] = "short_code", ["type"] = "input" };
        var thirdField = Field("short_type", "varchar", 80, isNullable: false);
        var thirdShow = new FwDict { ["field"] = "short_type", ["type"] = "plaintext" };
        var thirdForm = new FwDict { ["field"] = "short_type", ["type"] = "input" };

        var firstCol = InvokeAddToFormColumns(firstField, firstShow, firstForm, showFieldsTabs, showFormFieldsTabs, Utils.qh("id status add_time add_users_id upd_time upd_users_id"), allFields);
        var secondCol = InvokeAddToFormColumns(secondField, secondShow, secondForm, showFieldsTabs, showFormFieldsTabs, Utils.qh("id status add_time add_users_id upd_time upd_users_id"), allFields);
        var thirdCol = InvokeAddToFormColumns(thirdField, thirdShow, thirdForm, showFieldsTabs, showFormFieldsTabs, Utils.qh("id status add_time add_users_id upd_time upd_users_id"), allFields);

        Assert.AreEqual(0, firstCol);
        Assert.AreEqual(0, secondCol);
        Assert.AreEqual(1, thirdCol);
        Assert.AreSame(firstShow, showFieldsTabs[""][0][0]);
        Assert.AreSame(secondShow, showFieldsTabs[""][0][1]);
        Assert.AreSame(thirdShow, showFieldsTabs[""][1][0]);
    }

    [TestMethod]
    public void AddToFormColumns_KeepsMajorLookupFieldsInPrimaryColumn()
    {
        var showFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var showFormFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var allFields = TenGeneratedFields();
        var firstField = Field("short_name", "varchar", 80, isNullable: false);
        var firstShow = new FwDict { ["field"] = "short_name", ["type"] = "plaintext" };
        var firstForm = new FwDict { ["field"] = "short_name", ["type"] = "input" };
        var inameField = Field("iname", "varchar", 80, isNullable: false);
        var inameShow = new FwDict { ["field"] = "iname", ["type"] = "plaintext" };
        var inameForm = new FwDict { ["field"] = "iname", ["type"] = "input" };
        var icodeField = Field("icode", "varchar", 80, isNullable: false);
        var icodeShow = new FwDict { ["field"] = "icode", ["type"] = "plaintext" };
        var icodeForm = new FwDict { ["field"] = "icode", ["type"] = "input" };

        var firstCol = InvokeAddToFormColumns(firstField, firstShow, firstForm, showFieldsTabs, showFormFieldsTabs, Utils.qh("id status add_time add_users_id upd_time upd_users_id"), allFields);
        var inameCol = InvokeAddToFormColumns(inameField, inameShow, inameForm, showFieldsTabs, showFormFieldsTabs, Utils.qh("id status add_time add_users_id upd_time upd_users_id"), allFields);
        var icodeCol = InvokeAddToFormColumns(icodeField, icodeShow, icodeForm, showFieldsTabs, showFormFieldsTabs, Utils.qh("id status add_time add_users_id upd_time upd_users_id"), allFields);

        Assert.AreEqual(0, firstCol);
        Assert.AreEqual(0, inameCol);
        Assert.AreEqual(0, icodeCol);
        Assert.AreSame(firstShow, showFieldsTabs[""][0][0]);
        Assert.AreSame(inameShow, showFieldsTabs[""][0][1]);
        Assert.AreSame(icodeShow, showFieldsTabs[""][0][2]);
        Assert.AreEqual(0, showFieldsTabs[""][1].Count);
    }

    [TestMethod]
    public void AddToFormColumns_PlacesPriorityInRightColumn()
    {
        var showFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var showFormFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var allFields = TenGeneratedFields();
        var fld = Field("prio", "int", 0, isNullable: false);
        var sf = new FwDict { ["field"] = "prio", ["type"] = "plaintext" };
        var sff = new FwDict { ["field"] = "prio", ["type"] = "number" };

        var col = InvokeAddToFormColumns(fld, sf, sff, showFieldsTabs, showFormFieldsTabs, Utils.qh("id status add_time add_users_id upd_time upd_users_id"), allFields);

        Assert.AreEqual(1, col);
        Assert.AreEqual(2, showFieldsTabs[""].Count);
        Assert.AreSame(sf, showFieldsTabs[""][1][0]);
    }

    [TestMethod]
    public void AddToFormColumns_PlacesLifecycleTimeInRightColumn()
    {
        var showFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var showFormFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var allFields = new FwList
        {
            Field("id", "int", 0, isNullable: false, isIdentity: true),
            Field("iname", "varchar", 80, isNullable: false),
            Field("idesc", "varchar", 0, isNullable: true),
            Field("applied_time", "datetime", 0, isNullable: true)
        };
        var fld = Field("applied_time", "datetime", 0, isNullable: true);
        var sf = new FwDict { ["field"] = "applied_time", ["type"] = "datetime" };
        var sff = new FwDict { ["field"] = "applied_time", ["type"] = "datetime_popup" };

        var col = InvokeAddToFormColumns(fld, sf, sff, showFieldsTabs, showFormFieldsTabs, Utils.qh("id status add_time add_users_id upd_time upd_users_id"), allFields);

        Assert.AreEqual(1, col);
        Assert.AreEqual(2, showFieldsTabs[""].Count);
        Assert.AreSame(sf, showFieldsTabs[""][1][0]);
    }

    [TestMethod]
    public void AddToFormColumns_KeepsRelationPrimaryWhenRightWouldBecomeHeavier()
    {
        var showFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var showFormFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var allFields = TenGeneratedFields();
        var sysFields = Utils.qh("id status add_time add_users_id upd_time upd_users_id");

        InvokeAddToFormColumns(Field("icode", "varchar", 80, isNullable: false), new FwDict { ["field"] = "icode", ["type"] = "plaintext" }, new FwDict { ["field"] = "icode", ["type"] = "input" }, showFieldsTabs, showFormFieldsTabs, sysFields, allFields);
        InvokeAddToFormColumns(Field("iname", "varchar", 80, isNullable: false), new FwDict { ["field"] = "iname", ["type"] = "plaintext" }, new FwDict { ["field"] = "iname", ["type"] = "input" }, showFieldsTabs, showFormFieldsTabs, sysFields, allFields);
        InvokeAddToFormColumns(Field("idesc", "varchar", 0, isNullable: true), new FwDict { ["field"] = "idesc", ["type"] = "markdown" }, new FwDict { ["field"] = "idesc", ["type"] = "textarea" }, showFieldsTabs, showFormFieldsTabs, sysFields, allFields);
        InvokeAddToFormColumns(Field("id", "int", 0, isNullable: false, isIdentity: true), new FwDict { ["field"] = "id", ["type"] = "id" }, new FwDict { ["field"] = "id", ["type"] = "id" }, showFieldsTabs, showFormFieldsTabs, sysFields, allFields);
        InvokeAddToFormColumns(Field("prio", "int", 0, isNullable: false), new FwDict { ["field"] = "prio", ["type"] = "plaintext" }, new FwDict { ["field"] = "prio", ["type"] = "number" }, showFieldsTabs, showFormFieldsTabs, sysFields, allFields);
        InvokeAddToFormColumns(Field("status", "int", 0, isNullable: false), new FwDict { ["field"] = "status", ["type"] = "plaintext" }, new FwDict { ["field"] = "status", ["type"] = "select" }, showFieldsTabs, showFormFieldsTabs, sysFields, allFields);
        InvokeAddToFormColumns(Field("add_time", "datetime", 0, isNullable: false), new FwDict { ["field"] = "add_time", ["type"] = "added" }, new FwDict { ["field"] = "add_time", ["type"] = "added" }, showFieldsTabs, showFormFieldsTabs, sysFields, allFields);
        InvokeAddToFormColumns(Field("upd_time", "datetime", 0, isNullable: true), new FwDict { ["field"] = "upd_time", ["type"] = "updated" }, new FwDict { ["field"] = "upd_time", ["type"] = "updated" }, showFieldsTabs, showFormFieldsTabs, sysFields, allFields);

        var resourceCol = InvokeAddToFormColumns(Field("resources_id", "int", 0, isNullable: true), new FwDict { ["field"] = "resources_id", ["type"] = "plaintext_link" }, new FwDict { ["field"] = "resources_id", ["type"] = "select" }, showFieldsTabs, showFormFieldsTabs, sysFields, allFields);

        Assert.AreEqual(0, resourceCol);
        Assert.AreEqual("resources_id", showFieldsTabs[""][0][showFieldsTabs[""][0].Count - 1]["field"]);
    }

    [TestMethod]
    public void MakeLayoutForFields_OrdersRightSupportFieldsBeforeBottomMetadata()
    {
        var fieldsCols = new List<List<FwDict>>
        {
            new() { new FwDict { ["field"] = "idesc", ["type"] = "markdown" } },
            new()
            {
                new FwDict { ["field"] = "id", ["type"] = "id" },
                new FwDict { ["field"] = "prio", ["type"] = "number" },
                new FwDict { ["field"] = "status", ["type"] = "select" },
                new FwDict { ["field"] = "add_time", ["type"] = "added" },
                new FwDict { ["field"] = "upd_time", ["type"] = "updated" },
                new FwDict { ["field"] = "resources_id", ["type"] = "select" }
            }
        };

        var layout = InvokeMakeLayoutForFields(fieldsCols);

        Assert.AreEqual("id", ((FwDict)layout[5]!)["field"]);
        Assert.AreEqual("resources_id", ((FwDict)layout[6]!)["field"]);
        Assert.AreEqual("prio", ((FwDict)layout[7]!)["field"]);
        Assert.AreEqual("status", ((FwDict)layout[8]!)["field"]);
        Assert.AreEqual("add_time", ((FwDict)layout[9]!)["field"]);
        Assert.AreEqual("upd_time", ((FwDict)layout[10]!)["field"]);
    }

    [TestMethod]
    public void AddToTabColumn_CollapsesLegacyMetadataColumnIntoRightColumn()
    {
        var showFieldsTabs = new Dictionary<string, List<List<FwDict>>>();
        var metadataField = new FwDict { ["field"] = "id", ["type"] = "id" };

        InvokeAddToTabColumn(showFieldsTabs, "", 2, metadataField);

        Assert.AreEqual(2, showFieldsTabs[""].Count);
        Assert.AreEqual(0, showFieldsTabs[""][0].Count);
        Assert.AreSame(metadataField, showFieldsTabs[""][1][0]);
    }

    [TestMethod]
    public void MakeLayoutForFields_CollapsesSecondaryAndMetadataIntoRightColumn()
    {
        var fieldsCols = new List<List<FwDict>>
        {
            new() { new FwDict { ["field"] = "idesc", ["type"] = "markdown" } },
            new() { new FwDict { ["field"] = "applied_time", ["type"] = "date_long" } },
            new() { new FwDict { ["field"] = "id", ["type"] = "id" } }
        };

        var layout = InvokeMakeLayoutForFields(fieldsCols);

        Assert.AreEqual("row", ((FwDict)layout[0]!)["type"]);
        Assert.AreEqual("col", ((FwDict)layout[1]!)["type"]);
        Assert.AreEqual("col-12 col-lg-8", ((FwDict)layout[1]!)["class"]);
        Assert.AreEqual("col", ((FwDict)layout[4]!)["type"]);
        Assert.AreEqual("col-12 col-lg-4", ((FwDict)layout[4]!)["class"]);
        Assert.AreEqual("id", ((FwDict)layout[5]!)["field"]);
        Assert.AreEqual("applied_time", ((FwDict)layout[6]!)["field"]);
        Assert.AreEqual("col_end", ((FwDict)layout[7]!)["type"]);
        Assert.AreEqual("row_end", ((FwDict)layout[8]!)["type"]);
    }

    private static void InvokeUpdateControllerConfig(FW fw, FwDict entity, FwDict config)
    {
        var codeGen = CreateCodeGen(fw);
        codeGen.updateControllerConfig(entity, config, new FwList());
    }

    private static void InvokeCreateModel(FW fw, FwDict entity)
    {
        var codeGen = CreateCodeGen(fw);
        codeGen.createModel(entity);
    }

    private static string InvokeBuildLookupInsertSql(FW fw, FwDict item)
    {
        var codeGen = CreateCodeGen(fw);
        return codeGen.buildLookupInsertSql(item);
    }

    private static int InvokeAddToFormColumns(
        FwDict fld,
        FwDict sf,
        FwDict sff,
        Dictionary<string, List<List<FwDict>>> showFieldsTabs,
        Dictionary<string, List<List<FwDict>>> showFormFieldsTabs,
        FwDict sysFields,
        FwList fields)
    {
        return DevCodeGen.addToFormColumns(fld, sf, sff, showFieldsTabs, showFormFieldsTabs, sysFields, fields);
    }

    private static void InvokeAddToTabColumn(Dictionary<string, List<List<FwDict>>> showFieldsTabs, string tab, int col, FwDict field)
    {
        DevCodeGen.addToTabColumn(showFieldsTabs, tab, col, field);
    }

    private static FwList InvokeMakeLayoutForFields(List<List<FwDict>> fieldsCols)
    {
        return DevCodeGen.makeLayoutForFields(fieldsCols);
    }

    private static FwDict FindField(FwList fields, string fieldName)
    {
        foreach (FwDict field in fields)
        {
            if (field["field"].toStr() == fieldName)
                return field;
        }

        throw new InvalidOperationException($"Field '{fieldName}' was not found.");
    }

    private static DevCodeGen CreateCodeGen(FW fw)
    {
        return new DevCodeGen(fw, fw.db);
    }

    private static string InvokeBuildRowPropertyType(IDictionary field)
    {
        return DevCodeGen.buildRowPropertyType(field);
    }

    private static FwList TenGeneratedFields()
    {
        var fields = new FwList();
        for (var i = 0; i < 10; i++)
            fields.Add(Field("field" + i, "varchar", 80, isNullable: true));
        return fields;
    }

    private static FwDict Field(
        string name,
        string fwType,
        int maxlen,
        bool isNullable,
        bool isIdentity = false,
        bool isComputed = false,
        object? defaultValue = null)
    {
        return new FwDict
        {
            ["name"] = name,
            ["iname"] = Utils.name2human(name),
            ["fw_name"] = name,
            ["fw_type"] = fwType,
            ["fw_subtype"] = fwType,
            ["default"] = defaultValue,
            ["maxlen"] = maxlen,
            ["is_nullable"] = isNullable,
            ["is_identity"] = isIdentity,
            ["is_computed"] = isComputed
        };
    }
}
