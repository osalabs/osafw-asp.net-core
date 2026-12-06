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
            ["select_options_path"] = "/unvalidated_template.sel"
        };

        string extracted = extractSelectForm(field);

        Assert.AreEqual("", field["select_options_path"]);
        StringAssert.Contains(extracted, "<~select_TODO select=\"i[TODO]\">");
        Assert.IsFalse(extracted.Contains("unvalidated_template", StringComparison.Ordinal));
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

    [TestMethod]
    [DataRow("show", "checkbox")]
    [DataRow("showform", "checkbox")]
    [DataRow("show", "switch")]
    public void ExtractedReadOnlyCheckboxTracksTheConfiguredField(string screen, string type)
    {
        var field = new FwDict { ["field"] = "is_approved", ["type"] = type };
        DevCodeGen.makeValueTags(new FwList { field });

        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        string extracted = parser.parse_page("", $"common/form/{screen}/extract/one_fieldsel.html", field);

        foreach (bool is_approved in new[] { false, true })
        {
            string rendered = parser.parse_string(extracted, new FwDict
            {
                ["i"] = new FwDict { ["is_approved"] = is_approved, ["TODO"] = !is_approved }
            });

            StringAssert.Contains(rendered, "disabled");
            Assert.AreEqual(is_approved, rendered.Contains("checked=\"checked\"", StringComparison.Ordinal));
        }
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
    [DataRow("dynamic", "AdminDemosDynamic", "demosdynamic", "FwDynamicController", "GeneratedWidgets", false)]
    [DataRow("vue", "AdminDemosVue", "demosvue", "FwVueController", "GeneratedWidgets", true)]
    [DataRow("dynamic", "AdminDemosDynamic", "demosdynamic", "FwDynamicController", "ProductDemos", false)]
    [DataRow("vue", "AdminDemosVue", "demosvue", "FwVueController", "ProductDemos", true)]
    public void CreateController_PreservesTargetNamesAndExcludesDemoValidation(string type, string sourceClass, string sourceFolder, string baseClass, string modelName, bool rewriteTemplates)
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
            var targetDir = Path.Combine(templateDir, "admin", modelName.ToLowerInvariant());
            var oldTemplate = Path.Combine(targetDir, "old-template.html");
            if (rewriteTemplates)
            {
                var targetRelative = Path.GetRelativePath(templateDir, Path.GetFullPath(targetDir));
                Assert.AreEqual(Path.Combine("admin", modelName.ToLowerInvariant()), targetRelative);
                Directory.CreateDirectory(targetDir);
                File.WriteAllText(oldTemplate, "Replace me.");
            }
            var fw = TestHelpers.CreateFw(new Dictionary<string, string?>
            {
                ["appSettings:site_root"] = tempRoot,
                ["appSettings:template"] = templateDir,
                ["appSettings:log"] = Path.Combine(tempRoot, "main.log")
            });
            var bitField = Field("approved", "int", 1, isNullable: false);
            bitField["fw_subtype"] = "bit";
            var booleanField = Field("reviewed", "int", 1, isNullable: false);
            booleanField["fw_subtype"] = "boolean";
            var nullableBitField = Field("maybe_approved", "int", 1, isNullable: true);
            nullableBitField["fw_subtype"] = "bit";
            var nullableBooleanField = Field("maybe_reviewed", "int", 1, isNullable: true);
            nullableBooleanField["fw_subtype"] = "boolean";
            var readonlyBitField = Field("confirmed", "int", 1, isNullable: false);
            readonlyBitField["fw_subtype"] = "bit";
            readonlyBitField["ui"] = new FwDict { ["plaintext"] = true };
            var entity = new FwDict
            {
                ["model_name"] = modelName, ["table"] = "generated_widgets", ["is_fw"] = true,
                ["controller"] = new FwDict { ["url"] = $"/Admin/{modelName}", ["title"] = "Widgets", ["type"] = type, ["rwtpl"] = rewriteTemplates },
                ["fields"] = new FwList
                {
                    Field("id", "int", 0, isNullable: false, isIdentity: true),
                    Field("iname", "varchar", 80, isNullable: false),
                    Field("status", "int", 0, isNullable: false, defaultValue: "0"),
                    bitField,
                    booleanField,
                    readonlyBitField,
                    nullableBitField,
                    nullableBooleanField,
                    Field("quantity", "int", 0, isNullable: false),
                    Field("is_legacy", "int", 0, isNullable: false),
                    Field("IsLegacy", "int", 0, isNullable: false),
                    Field("is_caption", "varchar", 80, isNullable: false),
                    Field("category_id", "int", 0, isNullable: false)
                },
                ["foreign_keys"] = new FwList
                {
                    new FwDict { ["column"] = "category_id", ["pk_table"] = "categories", ["pk_column"] = "id" }
                }
            };
            var db = new MenuDb();
            Assert.IsTrue(new DevCodeGen(fw, db).createController(entity, []));
            var source = File.ReadAllText(Path.Combine(controllerDir, $"Admin{modelName}.cs"));
            StringAssert.Contains(source, $"Admin{modelName}Controller : {baseClass}");
            StringAssert.Contains(source, $"base_url = \"/Admin/{modelName}\";");
            StringAssert.Contains(source, $"fw.model<{modelName}>()");
            StringAssert.Contains(source, "public override void init(FW fw)");
            Assert.IsFalse(source.Contains("Validate(") || source.Contains("validation-") || source.Contains("DemoOnly"));
            Assert.IsTrue(db.IsMenuWritten);
            Assert.IsFalse(File.Exists(oldTemplate));
            var config = File.ReadAllText(Path.Combine(targetDir, "config.json"));
            Assert.IsFalse(config.Contains("Validation demo:") || config.Contains("validation-both"));

            var generatedConfig = DevEntityBuilder.loadJson<FwDict>(Path.Combine(targetDir, "config.json"));
            var showFields = (FwList)generatedConfig["show_fields"]!;
            var editFields = (FwList)generatedConfig["showform_fields"]!;
            var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
            foreach (var fieldName in new[] { "approved", "reviewed", "confirmed" })
            {
                var showField = FindField(showFields, fieldName);
                Assert.AreEqual("plaintext_yesno", showField["type"], fieldName);
                Assert.AreEqual(fieldName == "confirmed" ? "plaintext" : "yesno", FindField(editFields, fieldName)["type"], fieldName);
                foreach (var (value, expected) in new (object?, string)[]
                {
                    (true, "Yes"), (false, "No"), (1, "Yes"), (0, "No"),
                    ("1", "Yes"), ("0", "No"), ("True", "Yes"), ("False", "No"), (null, "No")
                })
                {
                    showField["value"] = value;
                    var html = parser.parse_page("", "common/form/show/one_fieldsel.html", showField);
                    StringAssert.Contains(html, ">" + expected + "</p>", fieldName + ": " + value);
                }
            }

            foreach (var fieldName in new[] { "maybe_approved", "maybe_reviewed" })
            {
                var showField = FindField(showFields, fieldName);
                Assert.AreEqual("plaintext", showField["type"], fieldName);
                Assert.AreEqual("yesno", FindField(editFields, fieldName)["type"], fieldName);
                showField["value"] = null;
                var html = parser.parse_page("", "common/form/show/one_fieldsel.html", showField);
                StringAssert.Contains(html, "></p>");
                Assert.IsFalse(html.Contains(">Yes<") || html.Contains(">No<"), fieldName);
            }

            foreach (var fieldName in new[] { "quantity", "is_legacy", "IsLegacy", "is_caption", "status" })
                Assert.AreEqual("plaintext", FindField(showFields, fieldName)["type"], fieldName);
            Assert.AreEqual("number", FindField(editFields, "quantity")["type"]);
            Assert.AreEqual("yesno", FindField(editFields, "is_legacy")["type"]);
            Assert.AreEqual("yesno", FindField(editFields, "IsLegacy")["type"]);
            Assert.AreEqual("input", FindField(editFields, "is_caption")["type"]);
            Assert.AreEqual("select", FindField(editFields, "status")["type"]);
            Assert.AreEqual("/common/sel/status.sel", FindField(showFields, "status")["lookup_tpl"]);
            Assert.AreEqual("plaintext_link", FindField(showFields, "category_id")["type"]);
            Assert.AreEqual("select", FindField(editFields, "category_id")["type"]);
            Assert.AreEqual("status", generatedConfig["view_list_custom"]);

            var extractedFields = new FwList
            {
                new FwDict(FindField(showFields, "approved")),
                new FwDict(FindField(showFields, "maybe_approved")),
                new FwDict(FindField(showFields, "quantity"))
            };
            DevCodeGen.makeValueTags(extractedFields);
            var extractedTemplate = parser.parse_page("", "common/form/show/extract/form.html", new FwDict { ["fields"] = extractedFields });
            foreach (var (value, expected) in new[] { (true, "Yes"), (false, "No") })
            {
                var html = parser.parse_string(extractedTemplate, new FwDict
                {
                    ["i"] = new FwDict { ["approved"] = value, ["maybe_approved"] = null, ["quantity"] = 17 }
                });
                StringAssert.Contains(html, ">" + expected + "</p>");
                StringAssert.Contains(html, ">17</p>");
                StringAssert.Contains(html, "<p class=\"form-control-plaintext\"></p>");
            }
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [TestMethod]
    [DataRow("dynamic", "/Admin/DemosDynamic", false)]
    [DataRow("vue", "/Admin/DemosVue/", true)]
    [DataRow("dynamic", "/Admin", true)]
    [DataRow("vue", "/Admin/DemosVue/Generated", false)]
    public void CreateController_RejectsOverlappingDemoTemplateDestination(string type, string url, bool rewriteTemplates)
    {
        var sourceClass = type == "vue" ? "AdminDemosVue" : "AdminDemosDynamic";
        var sourceFolder = sourceClass["Admin".Length..].ToLowerInvariant();
        var repoRoot = TestHelpers.RepoRoot();
        var tempRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "osafw-controller-" + Guid.NewGuid().ToString("N")));
        var controllerDir = Path.Combine(tempRoot, "App_Code", "controllers");
        var templateDir = Path.Combine(tempRoot, "App_Data", "template");
        var sourceDir = Path.Combine(templateDir, "admin", sourceFolder);
        var targetDir = Path.GetFullPath(templateDir + url.ToLowerInvariant());
        var targetRelative = Path.GetRelativePath(templateDir, targetDir);
        Assert.IsTrue(targetRelative == "admin" || targetRelative.StartsWith("admin" + Path.DirectorySeparatorChar, StringComparison.Ordinal));

        Directory.CreateDirectory(controllerDir);
        try
        {
            var sourcePath = Path.Combine(controllerDir, sourceClass + ".cs");
            File.Copy(Path.Combine(repoRoot, "osafw-app", "App_Code", "controllers", sourceClass + ".cs"), sourcePath);
            Utils.CopyDirectory(Path.Combine(repoRoot, "osafw-app", "App_Data", "template", "admin", sourceFolder), sourceDir, true);
            var sourceFile = File.ReadAllText(sourcePath);
            var sourceConfigPath = Path.Combine(sourceDir, "config.json");
            var sourceConfig = File.ReadAllText(sourceConfigPath);
            var sentinelPath = Path.Combine(sourceDir, "source-sentinel.html");
            var sentinel = "Source template: " + url;
            File.WriteAllText(sentinelPath, sentinel);

            var fw = TestHelpers.CreateFw(new Dictionary<string, string?>
            {
                ["appSettings:site_root"] = tempRoot,
                ["appSettings:template"] = templateDir,
                ["appSettings:log"] = Path.Combine(tempRoot, "main.log")
            });
            var entity = new FwDict
            {
                ["model_name"] = "GeneratedWidgets", ["table"] = "generated_widgets", ["is_fw"] = true,
                ["controller"] = new FwDict { ["url"] = url, ["title"] = "Widgets", ["type"] = type, ["rwtpl"] = rewriteTemplates },
                ["fields"] = new FwList
                {
                    Field("id", "int", 0, isNullable: false, isIdentity: true),
                    Field("iname", "varchar", 80, isNullable: false)
                }
            };
            var db = new MenuDb();
            var ex = Assert.ThrowsExactly<UserException>(() => new DevCodeGen(fw, db).createController(entity, []));
            StringAssert.Contains(ex.Message, "source demo template");
            Assert.AreEqual(sourceFile, File.ReadAllText(sourcePath));
            Assert.AreEqual(sourceConfig, File.ReadAllText(sourceConfigPath));
            Assert.AreEqual(sentinel, File.ReadAllText(sentinelPath));
            Assert.IsFalse(db.IsMenuWritten);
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
    public void UpdateControllerConfig_UsesSignedInt32BoundsForOrdinaryIntFields()
    {
        var fw = TestHelpers.CreateFw();
        var bounded = Field("bounded_change", "int", 0, isNullable: false);
        bounded["ui"] = new FwDict { ["min"] = -10, ["max"] = 20 };
        var wide = Field("wide_count", "int", 0, isNullable: false);
        wide["fw_subtype"] = "bigint";
        var config = new FwDict();
        var entity = new FwDict
        {
            ["model_name"] = "GeneratedCounts",
            ["table"] = "generated_counts",
            ["is_fw"] = true,
            ["controller"] = new FwDict
            {
                ["url"] = "/Admin/GeneratedCounts",
                ["title"] = "Generated Counts",
                ["type"] = "dynamic"
            },
            ["fields"] = new FwList
            {
                Field("id", "int", 0, isNullable: false, isIdentity: true),
                Field("net_change", "int", 0, isNullable: false),
                bounded,
                wide
            },
            ["foreign_keys"] = new FwList()
        };

        InvokeUpdateControllerConfig(fw, entity, config);

        var fields = (FwList)config["showform_fields"]!;
        var signedField = FindField(fields, "net_change");
        Assert.AreEqual("number", signedField["type"]);
        Assert.AreEqual(int.MinValue, signedField["min"]);
        Assert.AreEqual(int.MaxValue, signedField["max"]);

        var explicitField = FindField(fields, "bounded_change");
        Assert.AreEqual(-10, explicitField["min"]);
        Assert.AreEqual(20, explicitField["max"]);

        var wideField = FindField(fields, "wide_count");
        Assert.AreEqual(0, wideField["min"]);
        Assert.AreEqual(999999, wideField["max"]);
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

#if isSQLite
    [TestMethod]
    [DataRow("dynamic")]
    [DataRow("vue")]
    public void UpdateControllerConfig_AllowsFractionalReadingsFromRealColumns(string controllerType)
    {
        using var fixture = new SqliteFile();
        using var database = fixture.CreateDb("main");
        using var scope = new FwTestScope(name => name == "main" ? database : new RejectingDb(name));
        database.exec("""
            CREATE TABLE measurements (
                id INTEGER PRIMARY KEY,
                reading REAL NOT NULL,
                calibrated_reading REAL NOT NULL,
                count INTEGER NOT NULL,
                amount DECIMAL(10, 2) NOT NULL
            )
            """);

        var entity = DevEntityBuilder.table2entity(database, "measurements")!;
        entity["controller"] = new FwDict { ["type"] = controllerType };
        var entityFields = (FwList)entity["fields"]!;
        entityFields.Add(new FwDict(DevEntityBuilder.ParseField("estimated_amount decimal(10,2)", "")!));
        entityFields.Add(new FwDict(DevEntityBuilder.ParseField("quoted_price currency", "")!));
        foreach (FwDict field in entityFields)
        {
            if (field["name"].toStr() == "calibrated_reading")
                field["ui"] = new FwDict { ["step"] = 0.25 };
        }

        var config = new FwDict();
        InvokeUpdateControllerConfig(scope.Fw, entity, config);

        var formFields = (FwList)config["showform_fields"]!;
        var reading = FindField(formFields, "reading");
        Assert.AreEqual("number", reading["type"]);
        Assert.AreEqual("any", reading["step"]);
        Assert.AreEqual(0.25, FindField(formFields, "calibrated_reading")["step"]);
        Assert.IsFalse(FindField(formFields, "count").ContainsKey("step"));
        Assert.AreEqual("input", FindField(formFields, "amount")["type"]);
        Assert.AreEqual(0.1, FindField(formFields, "estimated_amount")["step"]);
        Assert.AreEqual(0.1, FindField(formFields, "quoted_price")["step"]);

        var parser = new ParsePage(new ParsePageOptions
        {
            TemplatesRoot = TestHelpers.TemplateRoot(),
            IsLangUpdate = false
        });
        string html = parser.parse_page("", "common/form/showform/one_fieldsel.html", reading);
        StringAssert.Contains(html, "type=\"number\"");
        StringAssert.Contains(html, "name=\"item[reading]\"");
        StringAssert.Contains(html, "step=\"any\"");
    }
#endif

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
    [DataRow(true, " pattern=\"[A-Z]+\" data-noautosave=\"1\" data-testid=\"reference\"")]
    [DataRow(false, " data-noautosave=\"1\" data-testid=\"reference\"")]
    public void UpdateControllerConfig_PreservesAllControlAttributes(bool includePattern, string expected)
    {
        using var fw = TestHelpers.CreateFw();
        var reference = Field("reference", "varchar", 30, isNullable: true);
        var ui = new FwDict { ["data-noautosave"] = "1", ["data-testid"] = "reference" };
        if (includePattern)
            ui["pattern"] = "[A-Z]+";
        reference["ui"] = ui;
        var config = new FwDict();
        var entity = new FwDict
        {
            ["model_name"] = "GeneratedReferences",
            ["table"] = "generated_references",
            ["is_fw"] = true,
            ["controller"] = new FwDict
            {
                ["url"] = "/Admin/GeneratedReferences",
                ["title"] = "Generated References",
                ["type"] = "dynamic"
            },
            ["fields"] = new FwList
            {
                Field("id", "int", 0, isNullable: false, isIdentity: true),
                reference
            },
            ["foreign_keys"] = new FwList()
        };

        InvokeUpdateControllerConfig(fw, entity, config);

        var field = FindField((FwList)config["showform_fields"]!, "reference");
        Assert.AreEqual(expected, field["attrs_control"]);

        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var html = parser.parse_page("", "common/form/showform/one_fieldsel.html", field);
        StringAssert.Contains(html, "name=\"item[reference]\"");
        StringAssert.Contains(html, expected);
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

#if isSQLite
    [TestMethod]
    public void CreateLookup_SqliteWritesReplayableUpdateForNewAndExistingLookups()
    {
        var site = Directory.CreateTempSubdirectory("osafw-lookup-scaffold-");
        try
        {
            using var source = new SqliteFile();
            using var target = new SqliteFile();
            using var scope = new FwTestScope(source.CreateDb, new Dictionary<string, string?>
            {
                ["appSettings:site_root"] = site.FullName,
            }, TestHelpers.CreateHttpContext());
            using var targetDb = target.CreateDb("main");
            var fw = scope.Fw;
            var sourceDb = fw.db;
            var schema = File.ReadAllText(Path.Combine(TestHelpers.RepoRoot(), "osafw-app", "App_Data", "sql", "sqlite", "fwdatabase.sql"));
            sourceDb.execMultipleSQL(schema);
            targetDb.execMultipleSQL(schema);
            fw.model<FwControllers>().is_log_changes = false;

            var suffix = Guid.NewGuid().ToString("N");
            var existingCode = "AdminExistingLookup" + suffix;
            var newCode = "AdminNewLookup" + suffix;
            var existingUrl = "/Admin/ExistingLookup" + suffix;
            var newUrl = "/Admin/NewLookup" + suffix;
            var existing = DB.h("icode", existingCode, "url", existingUrl, "iname", "Original lookup");
            sourceDb.insert("fwcontrollers", existing);
            targetDb.insert("fwcontrollers", existing);

            FwDict Lookup(string url, string title) => new()
            {
                ["model_name"] = "DemoDicts",
                ["controller"] = new FwDict
                {
                    ["url"] = url,
                    ["title"] = title,
                    ["type"] = "lookup",
                },
            };

            const string existingTitle = "Members' priorities";
            const string newTitle = "Women's; accessories";
            var generator = new DevCodeGen(fw, sourceDb);
            generator.createController(Lookup(existingUrl, existingTitle), []);
            generator.createController(Lookup(newUrl, newTitle), []);

            void AssertLookupRows(DB db, string expectedNewTitle = newTitle)
            {
                var rows = db.array("fwcontrollers", [], "icode");
                Assert.HasCount(2, rows);
                Assert.AreEqual(existingCode, rows[0]["icode"]);
                Assert.AreEqual(existingTitle, rows[0]["iname"]);
                Assert.AreEqual(newCode, rows[1]["icode"]);
                Assert.AreEqual(expectedNewTitle, rows[1]["iname"]);
                Assert.AreEqual(1, rows[0]["is_lookup"].toInt());
                Assert.AreEqual(1, rows[1]["is_lookup"].toInt());
            }

            AssertLookupRows(sourceDb);

            var updates = Path.Combine(site.FullName, "App_Data", "sql", "sqlite", "updates");
            var updateFiles = Directory.GetFiles(updates, "upd*.sql");
            Assert.IsNotEmpty(updateFiles);
            Array.Sort(updateFiles, StringComparer.Ordinal);
            var update = string.Concat(Array.ConvertAll(updateFiles, File.ReadAllText));

            targetDb.execMultipleSQL(update);
            AssertLookupRows(targetDb);

            const string editedTitle = "Accessories";
            targetDb.update("fwcontrollers", DB.h("iname", editedTitle), DB.h("icode", newCode));
            targetDb.execMultipleSQL(update);
            AssertLookupRows(targetDb, editedTitle);
        }
        finally
        {
            site.Delete(recursive: true);
        }
    }
#endif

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
    [DataRow("dynamic")]
    [DataRow("vue")]
    public void UpdateControllerConfig_GeneratedTemporalFieldsUseStockShowRenderers(string controllerType)
    {
        var fw = TestHelpers.CreateFw();
        var timestamp = Field("starts_at", "datetime", 0, isNullable: true);
        timestamp["fw_subtype"] = "datetime2";
        var entity = new FwDict
        {
            ["model_name"] = "GeneratedEvents",
            ["table"] = "generated_events",
            ["is_fw"] = true,
            ["controller"] = new FwDict { ["url"] = "/Admin/GeneratedEvents", ["type"] = controllerType },
            ["fields"] = new FwList
            {
                Field("id", "int", 0, isNullable: false, isIdentity: true),
                Field("iname", "varchar", 80, isNullable: false),
                timestamp,
                Field("posted_at", "datetimeoffset", 0, isNullable: true),
                Field("scheduled_on", "date", 0, isNullable: true),
            },
        };
        var config = new FwDict();
        InvokeUpdateControllerConfig(fw, entity, config);

        var showFields = (FwList)config["show_fields"]!;
        var showFormFields = (FwList)config["showform_fields"]!;
        var parser = new ParsePage(new ParsePageOptions
        {
            TemplatesRoot = TestHelpers.TemplateRoot(),
            DateFormat = "yyyy-MM-dd",
            DateFormatLong = "yyyy-MM-dd HH:mm:ss",
            InputTimezone = DateUtils.TZ_UTC,
            OutputTimezone = DateUtils.TZ_UTC,
        });
        foreach (var (name, value, displayType, editType) in new[]
        {
            ("starts_at", "2026-04-05 13:14:15", "date_long", "datetime_popup"),
            ("posted_at", "2026-04-05 16:17:18", "date_long", "datetime_popup"),
            ("scheduled_on", "2026-04-05", "date", "date_popup"),
        })
        {
            var showField = FindField(showFields, name);
            showField["value"] = value;
            var showHtml = parser.parse_page("", "common/form/show/one_fieldsel.html", showField);
            StringAssert.Contains(showHtml, value, $"Generated Show field '{name}' must render its value.");
            Assert.AreEqual(displayType, showField["type"]);
            Assert.AreEqual(editType, FindField(showFormFields, name)["type"]);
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
