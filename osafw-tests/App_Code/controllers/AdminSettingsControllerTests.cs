using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
#if isSQLite
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Primitives;
using System.Text.Json;
#endif

namespace osafw.Tests;

[TestClass]
public class AdminSettingsControllerTests
{
    private class StubSettings : Settings
    {
        public Dictionary<int, FwDict> Rows { get; } = [];
        public int UpdateCalls { get; private set; }
        public int LastUpdateId { get; private set; }
        public FwDict LastUpdate { get; private set; } = [];

        public override DBRow one(int id)
        {
            return Rows.TryGetValue(id, out FwDict? row) ? new DBRow(row) : [];
        }

        public override DBRow oneByIcode(string icode)
        {
            foreach (var row in Rows.Values)
                if (row["icode"].toStr() == icode)
                    return new DBRow(row);
            return [];
        }

        public override bool update(int id, FwDict item)
        {
            UpdateCalls++;
            LastUpdateId = id;
            LastUpdate = new FwDict(item);

            if (!Rows.ContainsKey(id))
                Rows[id] = [];

            foreach (var entry in item)
                Rows[id][entry.Key] = entry.Value;

            return true;
        }
    }

    private sealed class StubUsers : Users
    {
        public override bool isReadOnly(int id = -1) => false;

        public override FwDict getRBAC(int? users_id = null, string? resource_icode = null)
        {
            return DB.h(
                Permissions.PERMISSION_LIST, true,
                Permissions.PERMISSION_VIEW, true,
                Permissions.PERMISSION_ADD, true,
                Permissions.PERMISSION_EDIT, true,
                Permissions.PERMISSION_DELETE, true);
        }
    }

    private sealed class TestAdminSettingsController : AdminSettingsController
    {
        public bool IsValidateCalled { get; private set; }

        public override void Validate(int id, FwDict item)
        {
            IsValidateCalled = true;
            base.Validate(id, item);
        }

        public void MakeReadOnly()
        {
            is_readonly = true;
        }
    }

    private static (FW fw, StubSettings model, TestAdminSettingsController controller) BuildController(
        FwDict setting,
        FwDict item,
        FwDict? extraForm = null,
        int accessLevel = Users.ACL_SITEADMIN)
    {
        var fw = TestHelpers.CreateFw();
        fw.request.Headers.Accept = "application/json";
        fw.route.method = "POST";
        fw.request.Method = "POST";
        fw.Session("access_level", accessLevel.ToString());
        fw.Session("XSS", "token");

        var model = new StubSettings();
        model.Rows[1] = setting;
        model.init(fw);
        TestHelpers.RegisterModel(fw, (Settings)model);
        var users = new StubUsers();
        users.init(fw);
        TestHelpers.RegisterModel(fw, (Users)users);

        var controller = new TestAdminSettingsController();
        controller.init(fw);

        fw.FORM = new FwDict
        {
            ["item"] = item,
            ["XSS"] = "token",
        };

        if (extraForm != null)
        {
            foreach (var entry in extraForm)
                fw.FORM[entry.Key] = entry.Value;
        }

        return (fw, model, controller);
    }

    private static FwDict Setting(
        int input,
        string value = "",
        string allowedValues = "",
        int accessLevel = Users.ACL_ADMIN,
        int mask = Settings.MASK_NONE,
        int basis = Settings.BASIS_VALUE,
        bool isUserEdit = true,
        string code = "test_setting")
    {
        return new FwDict
        {
            ["id"] = "1",
            ["icode"] = code,
            ["input"] = input.toStr(),
            ["ivalue"] = value,
            ["allowed_values"] = allowedValues,
            ["access_level"] = accessLevel,
            ["mask"] = input == Settings.INPUT_CREDENTIAL && mask == Settings.MASK_NONE ? Settings.MASK_HIDDEN : mask,
            ["basis"] = basis,
            ["is_user_edit"] = isUserEdit,
        };
    }

    private static void AssertValidationFailure(Action action)
    {
        try
        {
            action();
            Assert.Fail("Expected ValidationException");
        }
        catch (ValidationException)
        {
        }
    }

    [TestMethod]
    public void ShowForm_CredentialNeverReturnsRawValue()
    {
        var (fw, _, controller) = BuildController(
            Setting(Settings.INPUT_CREDENTIAL, "submitted-secret", code: "OPENAI_API_KEY"),
            new FwDict { ["ivalue"] = "submitted-secret" });
        fw.route.method = "POST";
        fw.request.Method = "POST";

        var ps = controller.ShowFormAction(1);
        var item = (FwDict)ps["i"]!;

        Assert.AreEqual("", item["ivalue"]);
        Assert.IsFalse(item.Values.Any(value => value.toStr().Contains("submitted-secret", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ShowForm_MaskedOrdinaryValueUsesProtectedEditorProjection()
    {
        var (fw, _, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "private-value", mask: Settings.MASK_SUFFIX),
            []);
        fw.route.method = "GET";
        fw.request.Method = "GET";

        var ps = controller.ShowFormAction(1);
        var item = (FwDict)ps["i"]!;

        Assert.AreEqual("", item["ivalue"]);
        Assert.AreEqual(Settings.INPUT_CREDENTIAL, ps["editor_input"].toInt());
        Assert.AreEqual("***alue", item["ivalue_display"]);
    }

    [TestMethod]
    [DataRow(Settings.INPUT_CREDENTIAL, false)]
    [DataRow(Settings.INPUT_TEXT, true)]
    public void ShowForm_RendersDefaultSelectionOnlyForOrdinarySettings(int input, bool hasDefaultSelection)
    {
        var (fw, _, controller) = BuildController(
            Setting(input, "", basis: Settings.BASIS_INHERIT), []);
        fw.route.method = "GET";
        fw.request.Method = "GET";
        fw.config()["template"] = TestHelpers.TemplateRoot();

        var ps = controller.ShowFormAction(1);
        string html = fw.parsePage("/admin/settings/showform", "form.html", ps);

        Assert.AreEqual(hasDefaultSelection, html.Contains("id=\"basis_inherit\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public void FailedValidationPreservesSavedSourceAndCorrection()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "", basis: Settings.BASIS_INHERIT, allowedValues: "local_url|1"),
            new FwDict { ["basis"] = Settings.BASIS_VALUE, ["ivalue"] = "https://outside.invalid" });
        Assert.ThrowsExactly<ValidationException>(() => controller.SaveAction(1));
        var ps = controller.ShowFormAction(1);
        Assert.IsTrue(ps["is_basis_value"].toBool());
        // The form must project the correction state into the selected radio on retry.
        fw.config()["template"] = TestHelpers.TemplateRoot();
        string html = fw.parsePage("/admin/settings/showform", "form.html", ps);
        StringAssert.Matches(html, new System.Text.RegularExpressions.Regex("id=\"basis_value\"[^>]*checked"));

        fw.FormIssues.Clear();
        ((FwDict)fw.FORM["item"]!)["ivalue"] = "/Home/About";
        controller.SaveAction(1);
        Assert.AreEqual(Settings.BASIS_VALUE, model.LastUpdate["basis"].toInt());
        Assert.AreEqual("/Home/About", model.LastUpdate["ivalue"]);
    }

    [TestMethod]
    public void InheritedDefaultPreviewMasksValuesAndDoesNotExposeThemInEditor()
    {
        var (fw, _, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "", basis: Settings.BASIS_INHERIT, mask: Settings.MASK_SUFFIX), []);
        fw.config()["test_setting"] = "private-default-1234";
        fw.route.method = "GET";
        fw.request.Method = "GET";
        var ps = controller.ShowFormAction(1);
        Assert.AreEqual("***1234", ps["default_display"]);
        Assert.AreEqual("", ((FwDict)ps["i"]!)["ivalue"]);
    }

    [TestMethod]
    public void Credential_BlankSubmissionKeepsExistingValue()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_CREDENTIAL, "ABCDEF-secret-XYZ123"),
            new FwDict { ["ivalue"] = "" });

        controller.SaveAction(1);

        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("ABCDEF-secret-XYZ123", model.Rows[1]["ivalue"]);
    }

    [TestMethod]
    public void SaveAction_ReadOnlyAdminCannotUpdateSetting()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "old"),
            new FwDict { ["ivalue"] = "new" });
        controller.MakeReadOnly();

        Assert.ThrowsExactly<AuthException>(() => controller.SaveAction(1));

        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("old", model.Rows[1]["ivalue"]);
    }

    [TestMethod]
    public void SaveAction_RejectsGetBeforeUpdating()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "old"),
            new FwDict { ["ivalue"] = "new" });
        fw.route.method = "GET";
        fw.request.Method = "GET";

        Assert.ThrowsExactly<AuthException>(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
    }

    [TestMethod]
    public void SaveAction_RejectsWrongXssTokenBeforeUpdating()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "old"),
            new FwDict { ["ivalue"] = "new" });
        fw.FORM["XSS"] = "wrong";

        Assert.ThrowsExactly<AuthException>(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
    }

    [TestMethod]
    public void SaveAction_AdminCannotEditSiteAdminRow()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "old", accessLevel: Users.ACL_SITEADMIN),
            new FwDict { ["ivalue"] = "new" },
            accessLevel: Users.ACL_ADMIN);

        Assert.ThrowsExactly<AuthException>(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
    }

    [TestMethod]
    public void SaveAction_CredentialAlwaysRequiresSiteAdmin()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_CREDENTIAL, "old", accessLevel: Users.ACL_ADMIN, code: "OPENAI_API_KEY"),
            new FwDict { ["ivalue"] = "new" },
            accessLevel: Users.ACL_ADMIN);

        Assert.ThrowsExactly<AuthException>(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
    }

    [TestMethod]
    public void SaveAction_RejectsNonEditableRow()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "old", isUserEdit: false),
            new FwDict { ["ivalue"] = "new" });

        Assert.ThrowsExactly<AuthException>(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
    }

    [TestMethod]
    public void Credential_NewSubmissionReplacesExistingValue()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_CREDENTIAL, "old-secret"),
            new FwDict { ["ivalue"] = "new-secret" });

        controller.SaveAction(1);

        Assert.AreEqual(1, model.UpdateCalls);
        Assert.AreEqual("new-secret", model.LastUpdate["ivalue"]);
    }

    [TestMethod]
    public void Credential_ClearIsExplicitEmptyValue()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_CREDENTIAL, "old-secret"),
            new FwDict { ["ivalue"] = "", ["clear"] = "1", ["basis"] = Settings.BASIS_VALUE });

        controller.SaveAction(1);

        Assert.AreEqual(1, model.UpdateCalls);
        Assert.AreEqual(Settings.BASIS_VALUE, model.LastUpdate["basis"].toInt());
        Assert.AreEqual("", model.LastUpdate["ivalue"]);
    }

    [TestMethod]
    public void Credential_SubmittedInheritanceCannotRestoreConfigurationFallback()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_CREDENTIAL, "old-secret"),
            new FwDict { ["ivalue"] = "new-secret", ["basis"] = Settings.BASIS_INHERIT });

        controller.SaveAction(1);

        Assert.AreEqual(1, model.UpdateCalls);
        Assert.AreEqual(Settings.BASIS_VALUE, model.LastUpdate["basis"].toInt());
        Assert.AreEqual("new-secret", model.LastUpdate["ivalue"]);
    }

    [TestMethod]
    public void Credential_UnconfiguredBlankSubmissionKeepsItUnconfigured()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_CREDENTIAL, "", basis: Settings.BASIS_INHERIT),
            new FwDict { ["ivalue"] = "" });

        controller.SaveAction(1);
        Assert.AreEqual(0, model.UpdateCalls);
    }

    [TestMethod]
    public void RevealAction_RejectsHiddenPolicy()
    {
        var (_, _, controller) = BuildController(
            Setting(Settings.INPUT_CREDENTIAL, "old-secret", mask: Settings.MASK_HIDDEN),
            []);

        Assert.ThrowsExactly<AuthException>(() => controller.RevealAction(1));
    }

    [TestMethod]
    public void ExportAction_RequiresSiteAdmin()
    {
        var (_, _, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "value"),
            [],
            accessLevel: Users.ACL_ADMIN);

        Assert.ThrowsExactly<AuthException>(() => controller.ExportAction());
    }

    [TestMethod]
    public void ExportAction_RejectsWrongXssToken()
    {
        var (fw, _, controller) = BuildController(Setting(Settings.INPUT_TEXT, "value"), []);
        fw.FORM["XSS"] = "wrong";

        Assert.ThrowsExactly<AuthException>(() => controller.ExportAction());
    }

    [TestMethod]
    public void ImportAction_RequiresPostBeforeReadingUpload()
    {
        var (fw, _, controller) = BuildController(Setting(Settings.INPUT_TEXT), []);
        fw.route.method = "GET";
        fw.request.Method = "GET";

        Assert.ThrowsExactly<AuthException>(() => controller.ImportAction());
    }

    [TestMethod]
    public void ImportAction_RequiresSiteAdminBeforeReadingUpload()
    {
        var (_, _, controller) = BuildController(
            Setting(Settings.INPUT_TEXT),
            [],
            accessLevel: Users.ACL_ADMIN);

        Assert.ThrowsExactly<AuthException>(() => controller.ImportAction());
    }

    [TestMethod]
    public void SettingsIndexTemplate_UsesActionRowAndEmailCategoryOnly()
    {
        var session = new TestHelpers.FakeSession();
        session.Set("XSS", System.Text.Encoding.UTF8.GetBytes("token"));
        var parser = new ParsePage(new ParsePageOptions
        {
            TemplatesRoot = TestHelpers.TemplateRoot(),
            Session = session,
        });
        var state = new FwDict
        {
            ["is_site_admin"] = true,
            ["is_readonly"] = false,
            ["settings_categories"] = new FwList(),
            ["list_rows"] = new FwList(),
        };

        string siteAdminHtml = parser.parse_page("/admin/settings/index", "main.html", state);
        Assert.DoesNotContain("/(SaveEmail)", siteAdminHtml);
        Assert.DoesNotContain("/(SaveAWS)", siteAdminHtml);
        Assert.DoesNotContain("/(TestEmail)", siteAdminHtml);
        state["is_email_category"] = true;
        StringAssert.Contains(parser.parse_page("/admin/settings/index", "main.html", state), "/(TestEmail)");
        StringAssert.Contains(siteAdminHtml, "/(Export)");
        StringAssert.Contains(siteAdminHtml, "name=\"settings_file\"");

        state["is_site_admin"] = false;
        string adminHtml = parser.parse_page("/admin/settings/index", "main.html", state);
        Assert.DoesNotContain("/(SaveEmail)", adminHtml);
        Assert.DoesNotContain("/(SaveAWS)", adminHtml);
        Assert.DoesNotContain("/(Export)", adminHtml);
        Assert.DoesNotContain("name=\"settings_file\"", adminHtml);

        var revealState = new FwDict
        {
            ["can_reveal"] = true,
            ["id"] = 7,
            ["i"] = new FwDict { ["ivalue_display"] = "***" },
        };
        string revealControl = parser.parse_page("/admin/settings/showform", "input_credential.html", revealState);
        string revealScript = parser.parse_page("/admin/settings/showform", "load_script.html", revealState);
        StringAssert.Contains(revealControl, "id=\"setting_reveal\"");
        StringAssert.Contains(revealScript, "method: 'POST'");
        StringAssert.Contains(revealScript, "XSS: 'token'");

        revealState["can_reveal"] = false;
        string hiddenControl = parser.parse_page("/admin/settings/showform", "input_credential.html", revealState);
        string hiddenScript = parser.parse_page("/admin/settings/showform", "load_script.html", revealState);
        Assert.DoesNotContain("id=\"setting_reveal\"", hiddenControl);
        Assert.DoesNotContain("method: 'POST'", hiddenScript);
    }

#if isSQLite
    [TestMethod]
    public void ExportAction_SiteAdminWritesPlaintextPortableJsonAttachment()
    {
        using var fixture = new TransferFixture();
        int secretId = fixture.Seed("OPENAI_API_KEY", Settings.INPUT_CREDENTIAL);
        fixture.Model.update(secretId, DB.h("ivalue", "portable-secret", "basis", Settings.BASIS_VALUE));

        fixture.Controller.ExportAction();

        fixture.Fw.response.Body.Position = 0;
        using var reader = new StreamReader(fixture.Fw.response.Body, leaveOpen: true);
        string json = reader.ReadToEnd();
        StringAssert.Contains(json, "portable-secret");
        Assert.AreEqual("application/json; charset=utf-8", fixture.Fw.response.ContentType);
        StringAssert.Contains(fixture.Fw.response.Headers.ContentDisposition.ToString(), "settings-export.json");
        Assert.AreEqual("no-store", fixture.Fw.response.Headers.CacheControl.ToString());
    }

    [TestMethod]
    public void ImportAction_SiteAdminAcceptsJsonFileAndEncryptsCredential()
    {
        using var fixture = new TransferFixture();
        int secretId = fixture.Seed("OPENAI_API_KEY", Settings.INPUT_CREDENTIAL);
        const string json = """
            {"version":1,"settings":[
              {"icode":"OPENAI_API_KEY","basis":1,"ivalue":"imported-secret"}
            ]}
            """;
        fixture.SetUpload(json);

        Assert.ThrowsExactly<RedirectException>(() => fixture.Controller.ImportAction());

        string stored = fixture.Db.value("settings", DB.h("id", secretId), "ivalue").toStr();
        Assert.StartsWith(Settings.PROTECTED_PREFIX, stored);
        Assert.DoesNotContain("imported-secret", stored);
        Assert.AreEqual("imported-secret", fixture.Model.readSecret("OPENAI_API_KEY"));
    }

    [TestMethod]
    public void RevealAction_ThroughFrameworkDispatchReturnsValueAndFinalNoStoreHeader()
    {
        using var fixture = new TransferFixture();
        int secretId = fixture.Seed("OPENAI_API_KEY", Settings.INPUT_CREDENTIAL, mask: Settings.MASK_REVEAL);
        fixture.Model.update(secretId, DB.h("ivalue", "revealed-secret", "basis", Settings.BASIS_VALUE));
        fixture.Fw.route.controller = "AdminSettings";
        fixture.Fw.route.action = "Reveal";
        fixture.Fw.route.method = "POST";
        fixture.Fw.request.Method = "POST";
        fixture.Fw.route.id = secretId.ToString();
        fixture.Fw.request.Headers.Accept = "application/json";
        var action = typeof(AdminSettingsController).GetMethod(nameof(AdminSettingsController.RevealAction))!;

        fixture.Fw.callController(fixture.Controller, action, [secretId]);

        fixture.Fw.response.Body.Position = 0;
        using var document = JsonDocument.Parse(fixture.Fw.response.Body);
        Assert.AreEqual("revealed-secret", document.RootElement.GetProperty("value").GetString());
        Assert.AreEqual("no-store", fixture.Fw.response.Headers.CacheControl.ToString());
        Assert.AreEqual("no-cache", fixture.Fw.response.Headers.Pragma.ToString());
    }
#endif

    [TestMethod]
    public void ShowAction_AdminCannotReadSiteAdminRowById()
    {
        var (_, _, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "sensitive", accessLevel: Users.ACL_SITEADMIN),
            [],
            accessLevel: Users.ACL_ADMIN);

        Assert.ThrowsExactly<AuthException>(() => controller.ShowAction(1));
    }

    [TestMethod]
    [DataRow("QuickSearch")]
    [DataRow("SaveMulti")]
    [DataRow("ShowDelete")]
    [DataRow("Delete")]
    [DataRow("RestoreDeleted")]
    [DataRow("Next")]
    [DataRow("Go")]
    public void InheritedActions_AreDeniedBeforeGenericHandling(string action)
    {
        var (_, model, controller) = BuildController(Setting(Settings.INPUT_TEXT), []);
        FwAdminController admin = controller;
        Action invoke = action switch
        {
            "QuickSearch" => () => admin.QuickSearchAction(),
            "SaveMulti" => () => admin.SaveMultiAction(),
            "ShowDelete" => () => admin.ShowDeleteAction(1),
            "Delete" => () => admin.DeleteAction(1),
            "RestoreDeleted" => () => admin.RestoreDeletedAction(1),
            "Next" => () => admin.NextAction("1"),
            "Go" => () => admin.GoAction(),
            _ => throw new InvalidOperationException("Unknown test action"),
        };

        Assert.ThrowsExactly<AuthException>(invoke);
        Assert.AreEqual(0, model.UpdateCalls);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(FW.ACTION_INDEX)]
    [DataRow(FW.ACTION_SHOW)]
    [DataRow(FW.ACTION_SHOW_FORM)]
    [DataRow(FW.ACTION_SAVE)]
    [DataRow("Reveal")]
    public void CheckAccess_AllowsSupportedActions(string action)
    {
        var (fw, _, controller) = BuildController(Setting(Settings.INPUT_TEXT), []);
        fw.route.action = action;

        controller.checkAccess();
    }

    [TestMethod]
    [DataRow("csv")]
    [DataRow("xls")]
    public void ExportList_BlocksGenericExport(string format)
    {
        var (fw, _, controller) = BuildController(Setting(Settings.INPUT_TEXT), []);
        fw.route.action = FW.ACTION_INDEX;
        controller.export_format = format;

        Assert.ThrowsExactly<AuthException>(() => ((FwController)controller).exportList());
    }

    [TestMethod]
    public void SaveAction_UsesTheOverridableValidationHook()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "old"),
            new FwDict { ["ivalue"] = "new" });

        controller.SaveAction(1);

        Assert.IsTrue(controller.IsValidateCalled);
        Assert.AreEqual(1, model.UpdateCalls);
        Assert.AreEqual("new", model.LastUpdate["ivalue"]);
    }



    [TestMethod]
    public void TextSetting_BlankSubmissionClearsExistingValue()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_TEXT, "configured@example.test", code: "feedback_email"),
            new FwDict { ["ivalue"] = "" });

        controller.SaveAction(1);

        Assert.AreEqual(1, model.UpdateCalls);
        Assert.AreEqual("", model.LastUpdate["ivalue"]);
    }

    [TestMethod]
    public void Switch_UncheckedSavesZero()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_SWITCH, "1"),
            []);

        controller.SaveAction(1);

        Assert.AreEqual("0", model.LastUpdate["ivalue"]);
    }

    [TestMethod]
    public void Switch_CheckedSavesOne()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_SWITCH, "0"),
            new FwDict { ["ivalue"] = "1" });

        controller.SaveAction(1);

        Assert.AreEqual("1", model.LastUpdate["ivalue"]);
    }

    [TestMethod]
    public void Number_InvalidValueFailsValidation()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_NUMBER, "5", "min|1 step|1"),
            new FwDict { ["ivalue"] = "not-number" });

        AssertValidationFailure(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("NUMBER", fw.getFormErrors()["ivalue"]);
    }

    [TestMethod]
    public void Number_BlankExplicitValueFailsValidation()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_NUMBER, "5"),
            new FwDict { ["ivalue"] = "" });

        AssertValidationFailure(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("NUMBER", fw.getFormErrors()["ivalue"]);
    }

    [TestMethod]
    public void Number_ProtectedBlankSubmissionKeepsExistingValue()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_NUMBER, "5", mask: Settings.MASK_HIDDEN),
            new FwDict { ["ivalue"] = "" });

        controller.SaveAction(1);

        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("5", model.Rows[1]["ivalue"]);
    }

    [TestMethod]
    public void Number_EnforcesStepMetadata()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_NUMBER, "5", "min|1 step|1"),
            new FwDict { ["ivalue"] = "2.5" });

        AssertValidationFailure(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("STEP", fw.getFormErrors()["ivalue"]);
    }

    [TestMethod]
    public void Range_EnforcesMinimum()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_RANGE, "3", "min|1 max|5 step|1"),
            new FwDict { ["ivalue"] = "0" });

        AssertValidationFailure(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("MIN", fw.getFormErrors()["ivalue"]);
    }

    [TestMethod]
    public void Range_EnforcesMaximum()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_RANGE, "3", "min|1 max|5 step|1"),
            new FwDict { ["ivalue"] = "6" });

        AssertValidationFailure(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("MAX", fw.getFormErrors()["ivalue"]);
    }

    [TestMethod]
    public void Range_EnforcesStep()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_RANGE, "3", "min|1 max|5 step|2"),
            new FwDict { ["ivalue"] = "4" });

        AssertValidationFailure(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("STEP", fw.getFormErrors()["ivalue"]);
    }

    [TestMethod]
    public void Select_RejectsValuesOutsideAllowedValues()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_SELECT, "auto", "auto|Auto json|JSON native|Native"),
            new FwDict { ["ivalue"] = "xml" });

        AssertValidationFailure(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("INVALID", fw.getFormErrors()["ivalue"]);
    }

    [TestMethod]
    public void Radio_RejectsValuesOutsideAllowedValues()
    {
        var (fw, model, controller) = BuildController(
            Setting(Settings.INPUT_RADIO, "yes", "yes|Yes no|No"),
            new FwDict { ["ivalue"] = "maybe" });

        AssertValidationFailure(() => controller.SaveAction(1));
        Assert.AreEqual(0, model.UpdateCalls);
        Assert.AreEqual("INVALID", fw.getFormErrors()["ivalue"]);
    }

    [TestMethod]
    public void Checkbox_SavesSelectedOptionsAsStableCommaSeparatedValue()
    {
        var (_, model, controller) = BuildController(
            Setting(Settings.INPUT_CHECKBOX, "", "a|Alpha b|Beta c|Gamma"),
            [],
            new FwDict
            {
                ["ivalue_multi"] = new FwDict
                {
                    ["b"] = "1",
                    ["a"] = "1",
                },
            });

        controller.SaveAction(1);

        Assert.AreEqual("a,b", model.LastUpdate["ivalue"]);
    }

#if isSQLite
    [TestMethod]
    public void DefaultsMatchRuntimeAndInlineEditorsDoNotExposeProtectedValues()
    {
        using var fixture = new TransferFixture();
        int port = fixture.Seed("mail.port", Settings.INPUT_NUMBER);
        fixture.Model.update(port, DB.h("basis", Settings.BASIS_INHERIT));
        int secret = fixture.Seed("secret", Settings.INPUT_CREDENTIAL);
        fixture.Model.update(secret, DB.h("ivalue", "never-in-inline-html"));
        fixture.Fw.route.method = "GET";
        fixture.Fw.request.Method = "GET";

        var ps = fixture.Controller.IndexAction()!;
        var rows = (FwList)ps["list_rows"]!;
        var portRow = rows.Single(row => row["id"].toInt() == port);
        var secretRow = rows.Single(row => row["id"].toInt() == secret);
        Assert.IsFalse(portRow["can_inline"].toBool());
        Assert.IsFalse(portRow.ContainsKey("inline_value"));
        Assert.AreEqual("587", portRow["ivalue_display"]);
        fixture.Fw.config()["template"] = TestHelpers.TemplateRoot();
        string html = fixture.Fw.parsePage("/admin/settings/index", "list_table.html", ps);
        Assert.IsFalse(html.Contains("data-autosave", StringComparison.Ordinal));
        Assert.IsFalse(html.Contains("Edit to override", StringComparison.Ordinal));
        StringAssert.Contains(html, "587");
        Assert.AreEqual(587, fixture.Model.readInt("mail.port"));
        Assert.IsFalse(secretRow["can_inline"].toBool());
        Assert.IsFalse(secretRow.ContainsKey("inline_value"));
        Assert.IsFalse(secretRow.ContainsKey("ivalue"));

        fixture.Model.update(port, DB.h("basis", Settings.BASIS_VALUE, "ivalue", "2526"));
        ps = fixture.Controller.IndexAction()!;
        portRow = ((FwList)ps["list_rows"]!).Single(row => row["id"].toInt() == port);
        Assert.IsTrue(portRow["can_inline"].toBool());
        Assert.AreEqual("2526", portRow["inline_value"]);
        html = fixture.Fw.parsePage("/admin/settings/index", "list_table.html", ps);
        StringAssert.Contains(html, "data-autosave");
        StringAssert.Contains(html, "value=\"2526\"");

        fixture.Model.update(port, DB.h("basis", Settings.BASIS_INHERIT));
        ps = fixture.Controller.IndexAction()!;
        portRow = ((FwList)ps["list_rows"]!).Single(row => row["id"].toInt() == port);
        Assert.IsFalse(portRow["can_inline"].toBool());
        Assert.AreEqual("587", portRow["ivalue_display"]);

        fixture.Fw.config()["mail"] = new FwDict { ["port"] = 2525 };
        Assert.AreEqual("2525", fixture.Model.getDefault("mail.port"));
        Assert.AreEqual(2525, fixture.Model.readInt("mail.port"));
        Assert.AreEqual("1", fixture.Model.getDefault("mail.is_ssl"));
        Assert.AreEqual("sdk", fixture.Model.getDefault("AWS_CREDENTIAL_SOURCE"));
        Assert.AreEqual(LLM.MODEL_GPT5_MINI, fixture.Model.read("ASSISTANT_MODEL"));
        Assert.AreEqual(AssistantRuns.DEFAULT_RUN_TIMEOUT_SECONDS, fixture.Model.readInt("ASSISTANT_RUN_TIMEOUT_SECONDS"));
        Assert.AreEqual(DocumentEmbeddingService.DEFAULT_MAX_INDEXED_FILE_BYTES, fixture.Model.readLong("ASSISTANT_MAX_INDEXED_FILE_BYTES"));
    }

    [TestMethod]
    public void TestEmailFailureUsesIndexErrorRoute()
    {
        using var fixture = new TransferFixture();
        fixture.Seed("mail.host", Settings.INPUT_TEXT, "");
        Assert.ThrowsExactly<UserException>(() => fixture.Controller.TestEmailAction());
        Assert.AreEqual(FW.ACTION_INDEX, fixture.Controller.route_onerror);
    }

    [TestMethod]
    [DataRow(Users.ACL_ADMIN, 1, false)]
    [DataRow(Users.ACL_SITEADMIN, 11, true)]
    public void IndexAction_FiltersRowsCountsAndCategoriesBeforeProjection(int accessLevel, int expectedCount, bool isSiteAdmin)
    {
        using var fixture = new TransferFixture();
        string[] groupedCodes = ["mail.host", "mail.port", "mail.is_ssl", "mail.username", "mail.password", "AWS_CREDENTIAL_SOURCE", "AWSAccessKey", "AWSSecretKey"];
        foreach (string code in groupedCodes)
            fixture.Seed(code, Settings.INPUT_TEXT, category: "setup");

        fixture.Seed("ordinary", Settings.INPUT_TEXT, "visible", accessLevel: Users.ACL_ADMIN, category: "public");
        fixture.Seed("restricted", Settings.INPUT_TEXT, "restricted", category: "restricted");
        fixture.Seed("credential", Settings.INPUT_CREDENTIAL, accessLevel: Users.ACL_ADMIN, category: "credentials");
        fixture.Fw.Session("access_level", accessLevel.ToString());
        fixture.Fw.route.controller = "AdminSettings";
        fixture.Fw.route.action = FW.ACTION_INDEX;
        fixture.Fw.route.method = "GET";
        fixture.Fw.request.Method = "GET";

        var pageState = fixture.Controller.IndexAction()!;

        Assert.AreEqual(expectedCount, pageState["count"].toInt());
        Assert.AreEqual(isSiteAdmin, pageState["is_site_admin"].toBool());
        var rows = (FwList)pageState["list_rows"]!;
        Assert.AreEqual(expectedCount, rows.Count);
        Assert.IsTrue(rows.All(row => !row.ContainsKey("ivalue")));
        string[] expectedCodes = isSiteAdmin ? ["ordinary", "restricted", "credential", .. groupedCodes] : ["ordinary"];
        CollectionAssert.AreEquivalent(expectedCodes, rows.Select(row => row["icode"].toStr()).ToArray());
        var categories = (FwList)pageState["settings_categories"]!;
        string[] expectedCategories = isSiteAdmin ? ["public", "restricted", "credentials", "setup"] : ["public"];
        CollectionAssert.AreEquivalent(expectedCategories, categories.Select(row => row["icat"].toStr()).ToArray());
    }

    [TestMethod]
    public void SaveUserViews_EnforcesPostAndTokenAndReloadsOnlyCurrentUserDensity()
    {
        using var fixture = new TransferFixture();
        fixture.Fw.request.Headers.Accept = "application/json";
        fixture.Db.insert("user_views", DB.h("icode", "/Admin/Settings", "add_users_id", 2, "density", "table-normal"));
        fixture.Fw.FORM["density"] = "table-dense";
        fixture.Fw.route.method = "GET";
        fixture.Fw.request.Method = "GET";
        Assert.ThrowsExactly<AuthException>(() => fixture.Controller.SaveUserViewsAction());
        fixture.Fw.route.method = "POST";
        fixture.Fw.request.Method = "POST";
        fixture.Fw.FORM["XSS"] = "wrong";
        Assert.ThrowsExactly<AuthException>(() => fixture.Controller.SaveUserViewsAction());
        fixture.Fw.FORM.Remove("XSS");
        Assert.ThrowsExactly<AuthException>(() => fixture.Controller.SaveUserViewsAction());
        fixture.Fw.FORM["XSS"] = "token";
        foreach (string density in new[] { "", "table", "table-sm table-dense" })
        {
            fixture.Fw.FORM["density"] = density;
            Assert.ThrowsExactly<UserException>(() => fixture.Controller.SaveUserViewsAction());
        }
        Assert.AreEqual(1, fixture.Db.value("user_views", DB.h(), "count(*)").toInt());

        foreach (string density in new[] { "table-dense", "table-normal", "table-sm" })
        {
            fixture.Fw.FORM["density"] = density;
            var response = fixture.Controller.SaveUserViewsAction();
            Assert.IsTrue(((FwDict)response!["_json"]!)["success"].toBool());
            Assert.AreEqual(density, fixture.Db.value("user_views", DB.h("icode", "/Admin/Settings", "add_users_id", 1), "density").toStr());
            Assert.AreEqual("table-normal", fixture.Db.value("user_views", DB.h("add_users_id", 2), "density").toStr());

            var reloaded = new AdminSettingsController();
            reloaded.init(fixture.Fw);
            var state = reloaded.IndexAction()!;
            Assert.AreEqual(density, ((FwDict)state["list_user_view"]!)["density"].toStr());
        }
        Assert.AreEqual(2, fixture.Db.value("user_views", DB.h(), "count(*)").toInt());
    }

    private sealed class TransferFixture : IDisposable
    {
        private readonly string path;
        private readonly FwTestScope scope;

        public DB Db { get; }
        public FW Fw => scope.Fw;
        public Settings Model { get; }
        public AdminSettingsController Controller { get; }

        public TransferFixture()
        {
            path = Path.Combine(Path.GetTempPath(), "osafw-settings-controller-" + Guid.NewGuid().ToString("N") + ".sqlite");
            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Pooling = false,
                ForeignKeys = true,
                Mode = SqliteOpenMode.ReadWriteCreate
            }.ToString();
            Db = new DB(DB.h(
                "type", DB.DBTYPE_SQLITE,
                "connection_string", connectionString,
                "timezone", "UTC"), "main");
            Db.exec("""
                CREATE TABLE settings (
                  id INTEGER PRIMARY KEY AUTOINCREMENT,
                  icat TEXT NOT NULL DEFAULT '',
                  icode TEXT NOT NULL DEFAULT '',
                  ivalue TEXT NOT NULL DEFAULT '',
                  iname TEXT NOT NULL DEFAULT '',
                  idesc TEXT,
                  input INTEGER NOT NULL DEFAULT 0,
                  allowed_values TEXT,
                  is_user_edit INTEGER DEFAULT 0,
                  access_level INTEGER NOT NULL DEFAULT 100,
                  mask INTEGER NOT NULL DEFAULT 0,
                  basis INTEGER NOT NULL DEFAULT 0,
                  add_time DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                  add_users_id INTEGER DEFAULT 0,
                  upd_time DATETIME,
                  upd_users_id INTEGER DEFAULT 0
                );
                CREATE UNIQUE INDEX UX_settings_icode ON settings (icode);
                """);
            Db.exec("""
                CREATE TABLE user_views (
                  id INTEGER PRIMARY KEY AUTOINCREMENT,
                  icode TEXT NOT NULL,
                  iname TEXT NOT NULL DEFAULT '',
                  fields TEXT NOT NULL DEFAULT '',
                  is_system INTEGER NOT NULL DEFAULT 0,
                  is_shared INTEGER NOT NULL DEFAULT 0,
                  density TEXT NOT NULL DEFAULT '',
                  widths TEXT NOT NULL DEFAULT '{}',
                  status INTEGER NOT NULL DEFAULT 0,
                  add_time DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                  add_users_id INTEGER NOT NULL DEFAULT 0,
                  upd_time DATETIME,
                  upd_users_id INTEGER
                )
                """);
            Db.exec("CREATE TABLE fwkeys (id INTEGER PRIMARY KEY AUTOINCREMENT, itype INTEGER NOT NULL, iname TEXT NOT NULL, XmlValue TEXT NOT NULL, upd_time DATETIME)");
            var context = TestHelpers.CreateHttpContext("settings-controller-tests");
            context.Response.Body = new MemoryStream();
            scope = new FwTestScope(
                name => name == "main" ? Db : throw new InvalidOperationException("Unknown DB name."),
                new Dictionary<string, string?>
                {
                    ["appSettings:db:main:type"] = DB.DBTYPE_SQLITE,
                    ["appSettings:db:main:connection_string"] = connectionString,
                    ["appSettings:db:main:timezone"] = "UTC",
                    ["appSettings:ROOT_DOMAIN"] = "https://example.test",
                    ["appSettings:DATA_PROTECTION_APPLICATION_NAME"] = "settings-controller-tests"
                },
                context);
            Fw.route.method = "POST";
            Fw.request.Method = "POST";
            Fw.Session("user_id", "1");
            Fw.Session("access_level", Users.ACL_SITEADMIN.ToString());
            Fw.Session("XSS", "token");
            Fw.FORM = new FwDict { ["XSS"] = "token" };

            var users = new StubUsers();
            users.init(Fw);
            TestHelpers.RegisterModel(Fw, (Users)users);
            Model = Fw.settings;
            Model.is_log_changes = false;
            Controller = new AdminSettingsController();
            Controller.init(Fw);
        }

        public int Seed(string code, int input, string value = "", int? mask = null, int accessLevel = Users.ACL_SITEADMIN, string category = "")
        {
            return Db.insert("settings", DB.h(
                "icode", code,
                "ivalue", value,
                "iname", code,
                "icat", category,
                "input", input,
                "is_user_edit", 1,
                "access_level", accessLevel,
                "mask", mask ?? (input == Settings.INPUT_CREDENTIAL ? Settings.MASK_HIDDEN : Settings.MASK_NONE),
                "basis", Settings.BASIS_VALUE));
        }

        public void SetUpload(string json)
        {
            var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
            var file = new FormFile(stream, 0, stream.Length, "settings_file", "settings.json")
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/json"
            };
            var files = new FormFileCollection { file };
            Fw.request.Form = new FormCollection(
                new Dictionary<string, StringValues> { ["XSS"] = "token" },
                files);
        }

        public void Dispose()
        {
            scope.Dispose();
            Db.disconnect();
            foreach (string suffix in new[] { "", "-wal", "-shm", "-journal" })
                File.Delete(path + suffix);
        }
    }
#endif
}
