using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace osafw.Tests;

[TestClass]
public class FwReportsTests
{
    [TestMethod]
    public void ScheduledHardcodedReport_AuthorizesTheValidatedFiltersOnCaptureAndReplay()
    {
        using var scope = new FwTestScope(_ => new RejectingDb());
        var report = new ScopedHardcodedReport();
        report.init(scope.Fw, "ScopedReport", []);

        var captured = report.captureScheduledFilters([], is_frozen: false);
        Assert.AreEqual("7", report.CheckedDepartment);
        Assert.AreEqual("7", captured[0]["value"]);

        var payload = new FwDict { ["params"] = captured };
        report.applyScheduledFilters(payload);
        Assert.AreEqual("7", report.CheckedDepartment);

        var forbidden = new FwDict { ["department_id"] = "9" };
        Assert.ThrowsExactly<AuthException>(() => report.captureScheduledFilters(forbidden, is_frozen: false));
        Assert.AreEqual("9", report.CheckedDepartment);
        Assert.ThrowsExactly<AuthException>(() => report.captureScheduledFilters(forbidden, is_frozen: true));

        captured[0]["value"] = "9";
        Assert.ThrowsExactly<AuthException>(() => report.applyScheduledFilters(payload));
        Assert.AreEqual("9", report.CheckedDepartment);
    }

    [TestMethod]
    [DataRow("""[{"name":"department_id","type":" INT "}]""", "int")]
    [DataRow("""[{"name":"department_id"}]""", "int")]
    [DataRow("""[{"name":"department_id","type":"unsupported"}]""", null)]
    [DataRow("""[{"name":"department_id","type":true}]""", null)]
    [DataRow("""[{"name":" ","type":"int"}]""", null)]
    [DataRow("""[{"name":"department_id"},{"name":"DEPARTMENT_ID"}]""", null)]
    public void ScheduledHardcodedReport_ValidatesTemplateMetadataDuringCapture(string metadata, string? expectedType)
    {
        var directory = Directory.CreateTempSubdirectory("osafw-schedule-metadata-");
        try
        {
            using var scope = new FwTestScope(_ => new RejectingDb());
            var fw = scope.Fw;
            fw.config()["template"] = directory.FullName;
            fw.Session("access_level", Users.ACL_SITEADMIN.ToString());
            var reportDirectory = Directory.CreateDirectory(Path.Combine(directory.FullName, "admin", "reports", "test"));
            File.WriteAllText(Path.Combine(reportDirectory.FullName, "schedule.json"), metadata);

            var report = new FwReportsBase();
            var filters = new FwDict { ["department_id"] = "7" };
            report.init(fw, "Test", filters);
            if (expectedType == null)
            {
                var error = Assert.ThrowsExactly<UserException>(() => report.captureScheduledFilters(filters, is_frozen: false));
                Assert.AreEqual("REPORT_FILTER_INVALID", error.Message);
                return;
            }

            var captured = report.captureScheduledFilters(filters, is_frozen: false);
            Assert.HasCount(1, captured);
            Assert.AreEqual(expectedType, captured[0]["type"]);
            Assert.AreEqual("7", captured[0]["value"]);

            // Replay loads the definition again as a fresh worker instance would.
            var replay = new FwReportsBase();
            replay.init(fw, "Test", []);
            replay.applyScheduledFilters(new FwDict { ["params"] = captured });
            Assert.AreEqual("7", replay.f["department_id"]);

            captured[0]["type"] = " INT "; // Previously saved metadata can contain noncanonical type spelling.
            replay.applyScheduledFilters(new FwDict { ["params"] = captured });
            Assert.AreEqual("7", replay.f["department_id"]);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [TestMethod]
    [DataRow("REPORT_Month-End_2:a0Z9_-kQ7m", "Month-End_2")]
    [DataRow("report_weekly", "")]
    [DataRow("report_weekly:a0Z9_-kQ7", "")]
    [DataRow("report_weekly:a0Z9_-kQ7!", "")]
    [DataRow("report_weekly:a0Z9_-kQ7m\n", "")]
    [DataRow("report_:a0Z9_-kQ7m", "")]
    [DataRow("report_month.end:a0Z9_-kQ7m", "")]
    public void ReportCode_RecognizesOnlyCompleteGeneratedTaskCodes(string icode, string expectedCode)
    {
        Assert.AreEqual(expectedCode, FwReports.reportCode(icode));
    }

    [TestMethod]
    public void ReportCode_EnforcesTheFullTaskCodeLengthLimit()
    {
        var reportCode = new string('a', 110);
        Assert.AreEqual(reportCode, FwReports.reportCode($"report_{reportCode}:a0Z9_-kQ7m"));
        Assert.AreEqual("", FwReports.reportCode($"report_{reportCode}a:a0Z9_-kQ7m"));
    }

    private sealed class ScopedHardcodedReport : FwReportsBase
    {
        public override bool isSchedulingSupported => true;
        public string CheckedDepartment { get; private set; } = string.Empty;

        protected override FwList schedulingParameters() =>
        [
            DB.h("name", "department_id", "type", "int", "required", true)
        ];

        public override void setFilters()
        {
            if (!is_scheduled_snapshot && !f.ContainsKey("department_id"))
                f["department_id"] = "7";
        }

        public override void checkAccess()
        {
            CheckedDepartment = f["department_id"].toStr();
            if (CheckedDepartment != "7")
                throw new AuthException("This department is outside the report's scope.");
        }
    }

    [TestMethod]
    public void CleanupRepcode_StripsUnsafeCharacters()
    {
        var cleaned = FwReportsBase.cleanupRepcode("Sales Report#1/2025");

        Assert.AreEqual("SalesReport12025", cleaned);
    }

    [TestMethod]
    public void FilterSessionKey_UsesControllerAction()
    {
        var fw = TestHelpers.CreateFw();
        fw.G["controller.action"] = "AdminReports.Index";

        var sessionKey = FwReportsBase.filterSessionKey(fw, "sales");

        Assert.AreEqual("_filter_AdminReports.Index.sales", sessionKey);
    }

    [TestMethod]
    public void Format2Ext_ReturnsJsonExtension()
    {
        Assert.AreEqual(".json", FwReportsBase.format2ext("json"));
        Assert.AreEqual(".json", FwReportsBase.format2ext("JSON"));
        Assert.AreEqual(".html", FwReportsBase.format2ext(null!));
    }

    [TestMethod]
    public void ValidateSqlTemplate_AllowsSelectAndCte()
    {
        FwReports.validateSqlTemplate("select id, iname from users where id=@users_id");
        FwReports.validateSqlTemplate("with active_users as (select id from users) select * from active_users");
    }

    [TestMethod]
    [DataRow("update users set iname='x'")]
    [DataRow("select * into report_tmp from users")]
    [DataRow("select * from users; select * from settings")]
    [DataRow("select * from xp_cmdshell")]
    [DataRow("exec dbo.ReportProc")]
    [DataRow("drop table users")]
    public void ValidateSqlTemplate_RejectsUnsafeSql(string sql)
    {
        Assert.ThrowsExactly<UserException>(() => FwReports.validateSqlTemplate(sql));
    }

    [TestMethod]
    [DataRow("update users set iname='x'")]
    [DataRow("select * into report_tmp from users")]
    [DataRow("select * from users; select * from settings")]
    public void CustomReportRuntime_RejectsUnsafeSqlBeforeExecution(string sql)
    {
        var fw = TestHelpers.CreateFw();
        fw.Session("access_level", Users.ACL_SITEADMIN.ToString());
        var report = new FwCustomReport(new FwDict
        {
            ["icode"] = "unsafe",
            ["iname"] = "Unsafe",
            ["access_level"] = Users.ACL_SITEADMIN,
            ["sql_template"] = sql,
            ["params_json"] = "",
            ["render_options_json"] = ""
        });
        report.init(fw, "unsafe", new FwDict { ["is_preview"] = true });

        var ex = Assert.ThrowsExactly<UserException>(() => report.getData());

        StringAssert.Contains(ex.Message, "Report SQL");
    }

    [TestMethod]
    public void ParseParamDefinitions_AddsDefaultsForMissingMetadata()
    {
        var defs = FwReports.parseParamDefinitions(
            "select * from users where add_time>=@from_date and id=@users_id and email like @s",
            """
            {
              "from_date": {"label":"From","type":"date","default":"-30d"}
            }
            """);

        Assert.AreEqual(3, defs.Count);
        Assert.AreEqual("from_date", defs[0]["name"]);
        Assert.AreEqual("date", defs[0]["type"]);
        Assert.AreEqual("users_id", defs[1]["name"]);
        Assert.AreEqual("int", defs[1]["type"]);
        Assert.AreEqual("s", defs[2]["name"]);
        Assert.AreEqual("text", defs[2]["type"]);
    }

    [TestMethod]
    public void ParseParamDefinitions_RejectsUnknownMetadataParam()
    {
        Assert.ThrowsExactly<UserException>(() => FwReports.parseParamDefinitions(
            "select * from users where id=@users_id",
            """{"missing":{"type":"text"}}"""));
    }

    [TestMethod]
    public void ParseParamDefinitions_PreservesModelLookupSource()
    {
        var defs = FwReports.parseParamDefinitions(
            "select * from users where id=@users_id",
            """[{"name":"users_id","label":"User","type":"lookup","source":"model:Users"}]""");

        Assert.AreEqual(1, defs.Count);
        Assert.AreEqual("lookup", defs[0]["type"]);
        Assert.AreEqual("model:Users", defs[0]["source"]);
    }

    [TestMethod]
    public void ParseParamDefinitions_InfersDatetimeBeforeDate()
    {
        var defs = FwReports.parseParamDefinitions(
            "select * from users where add_time <= @to_datetime",
            "");

        Assert.AreEqual(1, defs.Count);
        Assert.AreEqual("datetime", defs[0]["type"]);
    }

    [TestMethod]
    public void ParseParamDefinitions_AllowsSplitLookupTypes()
    {
        var defs = FwReports.parseParamDefinitions(
            "select * from users where demo_dicts_id=@demo_dicts_id and id=@users_id and status=@status and is_active=@is_active",
            """
            [
              {"name":"demo_dicts_id","type":"lookup_table","source":"demo_dicts"},
              {"name":"users_id","type":"lookup_model","source":"Users"},
              {"name":"status","type":"lookup_sql","source":"SELECT id, iname FROM statuses"},
              {"name":"is_active","type":"lookup_tpl","source":"/common/sel/yn.sel"}
            ]
            """);

        Assert.AreEqual("lookup_table", defs[0]["type"]);
        Assert.AreEqual("lookup_model", defs[1]["type"]);
        Assert.AreEqual("lookup_sql", defs[2]["type"]);
        Assert.AreEqual("lookup_tpl", defs[3]["type"]);
        Assert.IsTrue(FwReports.isLookupParamType(defs[3]["type"].toStr()));
    }

    [TestMethod]
    public void ListIndexState_MarksNoParamReportsForAutorun()
    {
        var model = new FwReports();
        var rows = new DBList
        {
            new()
            {
                ["sql_template"] = "select 1 as score",
                ["params_json"] = ""
            },
            new()
            {
                ["sql_template"] = "select * from users where email like @s",
                ["params_json"] = """[{"name":"s","type":"text"}]"""
            }
        };

        model.withIndexDisplayState(rows);

        Assert.AreEqual("1", rows[0]["is_autorun"]);
        Assert.AreEqual("", rows[1]["is_autorun"]);
    }

    [TestMethod]
    public void CleanupIcon_RemovesBootstrapPrefixAndUnsafeCharacters()
    {
        Assert.AreEqual("currency-dollar", FwReports.cleanupIcon("bi bi-currency-dollar"));
        Assert.AreEqual("graph-up", FwReports.cleanupIcon("Graph Up!"));
    }

    [TestMethod]
    public void CreateInstance_UsesHardcodedReportBeforeCustomLookup()
    {
        var fw = TestHelpers.CreateFw();
        fw.Session("access_level", Users.ACL_SITEADMIN.ToString());

        var report = FwReportsBase.createInstance(fw, "Sample", []);

        Assert.IsInstanceOfType(report, typeof(SampleReport));
    }

    [TestMethod]
    public void CustomReportAccess_RequiresConfiguredAccessLevel()
    {
        var fw = TestHelpers.CreateFw();
        fw.Session("access_level", Users.ACL_MEMBER.ToString());
        var model = new FwReports();
        model.init(fw);
        var report = new FwDict
        {
            ["icode"] = "sales",
            ["status"] = FwModel.STATUS_ACTIVE,
            ["access_level"] = Users.ACL_MANAGER
        };

        Assert.IsFalse(model.isAccessible(report, FW.ACTION_SHOW));

        fw.Session("access_level", Users.ACL_MANAGER.ToString());

        Assert.IsTrue(model.isAccessible(report, FW.ACTION_SHOW));
    }

    [TestMethod]
    public void CustomReportResultTable_RightAlignsNumericColumnsAndTotalsMetrics()
    {
        var report = new FwCustomReport([]);
        report.list_rows =
        [
            new FwDict { ["id"] = "1", ["amount"] = "10.50", ["status"] = "0", ["name"] = "Alpha" },
            new FwDict { ["id"] = "2", ["amount"] = "2", ["status"] = "0", ["name"] = "Beta" }
        ];

        report.buildResultTable();

        var headers = report.ps["result_headers"] as FwList ?? throw new AssertFailedException("Missing result headers");
        var totals = report.ps["result_totals"] as FwList ?? throw new AssertFailedException("Missing result totals");

        Assert.AreEqual("text-end", headers[0]["align_class"]);
        Assert.AreEqual("text-end", headers[1]["align_class"]);
        Assert.AreEqual("", headers[3]["align_class"]);
        Assert.IsTrue(totals[0]["is_first_cell"].toBool());
        Assert.AreEqual("", totals[0]["display_value"]);
        Assert.AreEqual("", totals[0]["align_class"]);
        Assert.AreEqual("12.5", totals[1]["display_value"]);
        Assert.AreEqual("", totals[2]["display_value"]);
        Assert.IsTrue(report.ps["has_result_totals"].toBool());
        Assert.IsTrue(report.ps["is_result_sortable"].toBool());
    }

#if isSQLite
    [TestMethod]
    public void CustomReportResultTable_KeepsNullableMetricsNumeric()
    {
        using var file = new SqliteFile();
        using var scope = new FwTestScope(file.CreateDb);
        var report = new FwCustomReport(DB.h("icode", "nullable_metrics", "sql_template", """
            SELECT 1 AS id, 12 AS amount, NULL AS blank_metric, 'manual' AS mixed_metric
            UNION ALL SELECT 2, NULL, NULL, '30'
            UNION ALL SELECT 3, 3, NULL, NULL
            ORDER BY id
            """));
        report.init(scope.Fw, "nullable_metrics", []);
        report.setFilters();

        report.getData();

        Assert.AreEqual("", report.list_rows[1]["amount"]);
        var headers = (FwList)report.ps["result_headers"]!;
        var totals = (FwList)report.ps["result_totals"]!;
        Assert.AreEqual("", headers[2]["align_class"]);
        Assert.AreEqual("", headers[3]["align_class"]);
        Assert.IsFalse(totals[2]["has_total"].toBool());
        Assert.IsFalse(totals[3]["has_total"].toBool());
        Assert.AreEqual("text-end", headers[1]["align_class"]);
        Assert.AreEqual("15", totals[1]["display_value"]);
        Assert.IsTrue(report.ps["has_result_totals"].toBool());
    }
#endif

    [TestMethod]
    [DataRow("Pacific Standard Time", DateUtils.DATE_FORMAT_DMY, "8/3/2026", "8/3/2026", "2026-03-08T08:00:00Z", "2026-03-09T07:00:00Z")]
    [DataRow("UTC", DateUtils.DATE_FORMAT_MDY, "3/8/2026", null, "2026-03-08T00:00:00Z", null)]
    [DataRow("Pacific Standard Time", DateUtils.DATE_FORMAT_MDY, null, "3/8/2026", null, "2026-03-09T07:00:00Z")]
    public void SampleReport_DateRangeUsesUserLocalDays(string timezone, int dateFormat, string? from, string? to, string? expectedFrom, string? expectedTo)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");

            var database = new SampleReportQueryDb();
            using var scope = new FwTestScope(_ => database);
            scope.Fw.G["timezone"] = timezone;
            scope.Fw.G["date_format"] = dateFormat;
            var filters = new FwDict { ["events_id"] = "7" };
            if (from != null)
                filters["from_date"] = from;
            if (to != null)
                filters["to_date"] = to;

            var report = new SampleReport();
            report.init(scope.Fw, "sample", filters);
            report.getData();

            var parameters = database.Parameters ?? throw new AssertFailedException("The report did not query activity logs.");
            foreach (var (field, comparison, entered, expectedUtc) in new[]
            {
                ("from_date", ">=", from, expectedFrom),
                ("to_date", "<", to, expectedTo),
            })
            {
                var key = "@" + field;
                var predicate = $"al.add_time{comparison}{key}";
                if (expectedUtc == null)
                {
                    Assert.IsFalse(report.f.ContainsKey(field));
                    Assert.IsFalse(parameters.ContainsKey(key));
                    Assert.IsFalse(database.Sql.Contains(predicate, StringComparison.Ordinal));
                    continue;
                }

                var expected = DateTime.Parse(expectedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                var actual = (DateTime)parameters[key]!;
                Assert.AreEqual(expected, actual);
                Assert.AreEqual(DateTimeKind.Utc, actual.Kind);
                StringAssert.Contains(database.Sql, predicate);
                Assert.AreEqual(entered, report.f[field]);
            }

            Assert.AreEqual("7", parameters["@events_id"]);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    private sealed class SampleReportQueryDb : RejectingDb
    {
        public string Sql { get; private set; } = string.Empty;
        public FwDict? Parameters { get; private set; }

        public override DBList arrayp(string sql, FwDict? parameters = null)
        {
            if (Parameters != null || !sql.Contains("from activity_logs al", StringComparison.Ordinal) || parameters == null)
                throw Unexpected("activity log report query");

            Sql = sql;
            Parameters = parameters;
            return [];
        }
    }

    [TestMethod]
    public void CustomReportSqlParams_AcceptsDateOnlyValueForDatetime()
    {
        var model = new FwReports();
        var defs = FwReports.parseParamDefinitions(
            "select * from users where add_time <= @to_datetime",
            """[{"name":"to_datetime","type":"datetime"}]""");

        var values = model.buildSqlParams(
            defs,
            new FwDict { ["to_datetime"] = "06/17/2026" },
            DateUtils.DATE_FORMAT_MDY,
            DateUtils.TIME_FORMAT_12);

        Assert.AreEqual(new DateTime(2026, 6, 17, 0, 0, 0), values["@to_datetime"]);
    }

    [TestMethod]
    public void CustomReportSqlParams_AcceptsScientificNotationForNumber()
    {
        var model = new FwReports();
        var defs = FwReports.parseParamDefinitions(
            "select @amount",
            """[{"name":"amount","type":"number"}]""");
        var previousCulture = CultureInfo.CurrentCulture;
        var culture = CultureInfo.GetCultureInfo("fr-FR");
        try
        {
            CultureInfo.CurrentCulture = culture;

            object? Bind(string value) => model.buildSqlParams(
                defs, new FwDict { ["amount"] = value }, DateUtils.DATE_FORMAT_MDY)["@amount"];

            Assert.AreEqual(1.25m, Bind("1.25"));
            Assert.AreEqual(1234.5m, Bind("1,234.50"));
            Assert.AreEqual(1234.5m, Bind(1234.5m.ToString("N2", culture)));
            Assert.ThrowsExactly<UserException>(() => Bind("1e99"));
            Assert.ThrowsExactly<UserException>(() => Bind("1e"));
            Assert.ThrowsExactly<UserException>(() => Bind("1,25e2"));

            Assert.AreEqual(0.01m, Bind("1e-2"));
            Assert.AreEqual(125m, Bind("1.25E+2"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [TestMethod]
    public void CustomReportResultRows_SortsByRequestedResultColumn()
    {
        var report = new FwCustomReport([]);
        report.f = new FwDict { ["sortby"] = "amount", ["sortdir"] = "desc" };
        report.list_rows =
        [
            new FwDict { ["name"] = "Alpha", ["amount"] = "10.50" },
            new FwDict { ["name"] = "Beta", ["amount"] = "20" },
            new FwDict { ["name"] = "Gamma", ["amount"] = "2" }
        ];

        report.sortResultRows();

        Assert.AreEqual("Beta", report.list_rows[0]["name"]);
        Assert.AreEqual("Alpha", report.list_rows[1]["name"]);
        Assert.AreEqual("Gamma", report.list_rows[2]["name"]);
        Assert.AreEqual("amount", report.f["sortby"]);
        Assert.AreEqual("desc", report.f["sortdir"]);
    }

    [TestMethod]
    public void CustomReportExecutionError_ShowsDetailOnlyWhenAllowed()
    {
        var fw = TestHelpers.CreateFw();
        var report = new FwCustomReport(new FwDict { ["icode"] = "bad", ["iname"] = "Bad Report" });
        report.init(fw, "bad", []);

        report.setExecutionError(new ApplicationException("Invalid object name 'missing_table'."), true);

        Assert.IsTrue(report.ps["has_report_error"].toBool());
        Assert.IsFalse(report.ps["is_report_results_visible"].toBool());
        Assert.IsTrue(report.ps["has_run_context"].toBool());
        Assert.AreEqual("Row limit: 1000", report.ps["row_limit_context"]);
        Assert.AreEqual("Invalid object name 'missing_table'.", report.ps["report_error_message"]);
        Assert.AreEqual("Bad Report", report.ps["title"]);

        report.setExecutionError(new ApplicationException("Sensitive database details"), false);

        Assert.IsTrue(report.ps["has_report_error"].toBool());
        Assert.IsFalse(report.ps["is_report_results_visible"].toBool());
        Assert.AreEqual("Report doesn't work. Contact Site Administrator.", report.ps["report_error_message"]);
    }

    [TestMethod]
    public void AdminReportsController_AllowsLoggedUsersForCustomReportGate()
    {
        Assert.AreEqual(Users.ACL_MEMBER, AdminReportsController.access_level);
    }

    [TestMethod]
    public void AdminReportsController_RejectsCustomCodeThatMatchesHardcodedReport()
    {
        var fw = TestHelpers.CreateFw();
        var controller = new AdminReportsController();
        controller.init(fw);
        var item = new FwDict
        {
            ["icode"] = "Sample",
            ["iname"] = "Sample Custom",
            ["sql_template"] = "select 1 as id"
        };
        Assert.ThrowsExactly<ValidationException>(() => controller.validateCustomReport(0, item));
        Assert.AreEqual("HARDCODED", fw.getFormErrors()["icode"]);
    }

    [TestMethod]
    [DataRow(null, "north")]
    [DataRow("", "")]
    [DataRow("south", "south")]
    public void CustomReport_OptionalLookupUsesDefaultOnlyWhenOmitted(string? submitted, string expected)
    {
        var db = new TrackingDb("main");
        using var scope = new FwTestScope(_ => db);
        var report = new FwCustomReport(DB.h(
            "icode", "regional_report",
            "sql_template", "select @region, @required_region, @search",
            "params_json", """
                {
                    "region": {"type":"lookup","default":"north","options":{"north":"North","south":"South"}},
                    "required_region": {"type":"lookup","required":true,"default":"north","options":{"north":"North"}},
                    "search": {"type":"text","default":"initial search"}
                }
                """));
        var filters = DB.h("required_region", "", "search", "");
        if (submitted != null)
            filters["region"] = submitted;

        report.init(scope.Fw, "regional_report", filters);
        report.setFilters();
        report.getData();

        Assert.AreEqual(1, db.ArraypLimitCalls);
        Assert.AreEqual(expected == "" ? DBNull.Value : (object)expected, db.LastBindings["@region"]);
        Assert.AreEqual("north", db.LastBindings["@required_region"]);
        Assert.AreEqual("initial search", db.LastBindings["@search"]);

        var fields = (FwList)report.ps["custom_params"]!;
        var region = fields.Find(field => field["name"].toStr() == "region");
        Assert.IsNotNull(region);
        Assert.AreEqual(expected, region["value"]);
    }

    [TestMethod]
    public void CustomReportJsonContainsPresentationMetadataWithoutStoredDefinition()
    {
        var fw = TestHelpers.CreateFw();
        fw.response.Body = new MemoryStream();
        var users = new ReportUsers();
        users.init(fw);
        TestHelpers.RegisterModel(fw, (Users)users);
        var report = new FwCustomReport(DB.h("icode", "safe", "iname", "Visible report", "icon", "table",
            "sql_template", "select @choice as public_result", "params_json",
            """{"choice":{"type":"lookup_sql","label":"Choice","source":"select private_lookup from private_table","private_note":"hidden-param-marker","options":[{"id":"1","iname":"Visible choice"}]}}""", "render_options_json", "{\"row_limit\":10}",
            "future_private_field", "private-marker"));
        report.init(fw, "safe", DB.h("format", "json", "choice", "1"));
        report.setFilters();
        report.render();
        fw.response.Body.Position = 0;
        var body = new StreamReader(fw.response.Body).ReadToEnd();
        var payload = (FwDict)Utils.jsonDecode(body)!;
        var metadata = (FwDict)payload["custom_report"]!;
        Assert.AreEqual("Visible report", metadata["iname"]);
        Assert.AreEqual("table", metadata["icon"]);
        Assert.IsFalse(body.Contains("sql_template", StringComparison.Ordinal));
        Assert.IsFalse(body.Contains("render_options_json", StringComparison.Ordinal));
        Assert.IsFalse(body.Contains("private-marker", StringComparison.Ordinal));
        Assert.IsTrue(payload.ContainsKey("list_rows"));
        Assert.IsFalse(body.Contains("private_lookup", StringComparison.Ordinal));
        Assert.IsFalse(body.Contains("hidden-param-marker", StringComparison.Ordinal));
        StringAssert.Contains(body, "Visible choice");
        var fields = (ObjList)payload["custom_params"]!;
        Assert.AreEqual("1", ((FwDict)fields[0]!)["value"]);
    }

    private sealed class ReportUsers : Users
    {
        public override bool isAccessLevel(int min_acl) => false;
    }

    [TestMethod]
    public void Render_Json_WritesReportPayloadToResponse()
    {
        var fw = TestHelpers.CreateFw();
        fw.response.Body = new MemoryStream();

        var report = new JsonReportForTest();
        report.init(fw, "sample", new FwDict { ["format"] = "json" });
        report.setFilters();
        report.getData();

        report.render();

        fw.response.Body.Position = 0;
        var body = new StreamReader(fw.response.Body).ReadToEnd();
        var decoded = Utils.jsonDecode(body) as FwDict;
        var rows = decoded?["list_rows"] as ObjList;
        var firstRow = rows?[0] as FwDict;
        var filter = decoded?["filter"] as FwDict;

        Assert.AreEqual("application/json; charset=utf-8", fw.response.ContentType);
        Assert.IsNotNull(decoded);
        Assert.AreEqual("sample", decoded["report_code"]);
        Assert.AreEqual(1, decoded["count"].toInt());
        Assert.AreEqual(1, decoded["total"].toInt());
        Assert.IsNotNull(rows);
        Assert.AreEqual(1, rows.Count);
        Assert.IsNotNull(firstRow);
        Assert.AreEqual("alpha", firstRow["name"]);
        Assert.IsNotNull(filter);
        Assert.AreEqual("ready", filter["status"]);
    }

    [TestMethod]
    public void CreateFile_Xlsx_WritesWorkbookWithoutSendingItToTheResponse()
    {
        var directory = Directory.CreateTempSubdirectory("fw-report-xlsx-");
        var previous = new[] { "TMP", "TEMP", "TMPDIR" }.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        try
        {
            foreach (var name in previous.Keys)
                Environment.SetEnvironmentVariable(name, directory.FullName);

            Assert.AreEqual(directory.FullName, Path.TrimEndingDirectorySeparator(Path.GetTempPath()));

            var context = TestHelpers.CreateHttpContext();
            using var body = new MemoryStream();
            context.Response.Body = body;
            using var scope = new FwTestScope(_ => new XlsxReportDb(), context: context);
            scope.Fw.Session("access_level", Users.ACL_SITEADMIN.ToString());

            var path = FwReportsBase.createFile(scope.Fw, "xlsx_test", "xlsx");

            Assert.AreEqual(0L, body.Length, "File creation must leave the response body empty.");
            Assert.IsFalse(context.Response.Headers.ContainsKey("Content-Disposition"));
            Assert.AreEqual(".xlsx", Path.GetExtension(path));
            Assert.IsTrue(File.Exists(path));

            using (var workbook = SpreadsheetDocument.Open(path, false))
            {
                var sheet = workbook.WorkbookPart?.WorksheetParts.Single().Worksheet;
                Assert.IsNotNull(sheet);
                var cells = sheet.Descendants<Cell>().Select(cell => cell.CellValue!.Text).ToArray();
                CollectionAssert.AreEqual(new[] { "result", "Report marker" }, cells);
            }

            var download = FwReportsBase.createInstance(scope.Fw, "xlsx_test", new FwDict { ["format"] = "xlsx" });
            download.setFilters();
            download.getData();
            download.render();

            Assert.IsGreaterThan(0L, body.Length);
            Assert.AreEqual("attachment; filename=\"Report download.xlsx\"", context.Response.Headers["Content-Disposition"].ToString());
        }
        finally
        {
            foreach (var (name, value) in previous)
                Environment.SetEnvironmentVariable(name, value);

            directory.Delete(recursive: true);
        }
    }

    private sealed class XlsxReportDb : RejectingDb
    {
        public override DBRow row(string table, FwDict where, string order_by = "")
        {
            Assert.AreEqual("fwreports", table);
            Assert.AreEqual("xlsx_test", where["icode"]);
            return new DBRow(DB.h("id", 42, "status", FwModel.STATUS_ACTIVE, "icode", "xlsx_test",
                "iname", "XLSX test", "access_level", Users.ACL_SITEADMIN,
                "sql_template", "select 'Report marker' as result",
                "render_options_json", """{"xls_filename":"Report download"}"""));
        }

        public override DBList arrayp(string sql, FwDict? @params, int limit)
        {
            StringAssert.Contains(sql, "'Report marker' as result");
            return [new DBRow(DB.h("result", "Report marker"))];
        }
    }

    [TestMethod]
    public void Init_DefaultReportUsesFrameworkDb()
    {
        var fw = TestHelpers.CreateFw();
        var report = new DbExposedReportForTest();

        report.init(fw, "sample", []);

        Assert.AreSame(fw.db, report.RuntimeDb);
    }

    [TestMethod]
    public void Init_ConfiguredReportUsesNamedDb()
    {
        using var fw = new FW(TestHelpers.CreateHttpContext(), new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        addReadonlyDbConfig(fw);
        var report = new DbExposedReportForTest("readonly");

        report.init(fw, "sample", []);

        Assert.AreNotSame(fw.db, report.RuntimeDb);
        Assert.AreEqual("readonly", report.RuntimeDb.db_name);
        Assert.AreEqual(DB.DBTYPE_SQLITE, report.RuntimeDb.dbtype);
    }

    [TestMethod]
    public void CustomReport_ConfiguredDbKeepsMetadataOnFrameworkDb()
    {
        using var fw = new FW(TestHelpers.CreateHttpContext(), new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        addReadonlyDbConfig(fw);
        var report = new DbConfiguredCustomReportForTest(new FwDict
        {
            ["icode"] = "custom",
            ["iname"] = "Custom",
            ["access_level"] = Users.ACL_SITEADMIN,
            ["sql_template"] = "select 1 as id",
            ["params_json"] = "",
            ["render_options_json"] = ""
        });

        report.init(fw, "custom", []);

        Assert.AreEqual("readonly", report.RuntimeDb.db_name);
        Assert.AreEqual(DB.DBTYPE_SQLITE, report.RuntimeDb.dbtype);
        Assert.AreSame(fw.db, report.MetadataModel.getDB());
    }

    [TestMethod]
    public void ListParamOptions_UsesProvidedDbForSqlLookup()
    {
        var fw = TestHelpers.CreateFw();
        var model = new FwReports();
        model.init(fw);
        var lookupDb = new TrackingDb("reportdb");
        var def = new FwDict
        {
            ["type"] = "lookup_sql",
            ["source"] = "select id, iname from report_values"
        };

        var options = model.listParamOptions(def, lookupDb);

        Assert.AreEqual(1, lookupDb.ArraypLimitCalls);
        StringAssert.Contains(lookupDb.LastSql, "report_values");
        Assert.AreEqual("reportdb", lookupDb.db_name);
        Assert.AreEqual(1, options.Count);
        Assert.AreEqual("Report Value", options[0]["iname"]);
        Assert.AreSame(fw.db, model.getDB());
    }

    private static void addReadonlyDbConfig(FW fw)
    {
        var dbConfig = fw.config("db") as FwDict ?? [];
        dbConfig["readonly"] = new FwDict
        {
            ["type"] = DB.DBTYPE_SQLITE,
            ["connection_string"] = "Data Source=:memory:"
        };
        fw.config()["db"] = dbConfig;
    }

    private sealed class DbExposedReportForTest : FwReportsBase
    {
        public DbExposedReportForTest(string dbConfig = "")
        {
            db_config = dbConfig;
        }

        public DB RuntimeDb => db;
    }

    private sealed class DbConfiguredCustomReportForTest : FwCustomReport
    {
        public DbConfiguredCustomReportForTest(FwDict report) : base(report)
        {
            db_config = "readonly";
        }

        public DB RuntimeDb => db;

        public FwReports MetadataModel
        {
            get
            {
                return ReportModel;
            }
        }
    }

    private sealed class TrackingDb(string dbName) : DB("", DB.DBTYPE_SQLSRV, dbName)
    {
        public int ArraypLimitCalls { get; private set; }
        public string LastSql { get; private set; } = string.Empty;
        public FwDict LastBindings { get; private set; } = [];

        public override DBList arrayp(string sql, FwDict? @params, int limit)
        {
            ArraypLimitCalls++;
            LastSql = sql;
            LastBindings = @params ?? [];
            return
            [
                new DBRow
                {
                    ["id"] = "1",
                    ["iname"] = "Report Value"
                }
            ];
        }
    }

    private sealed class JsonReportForTest : FwReportsBase
    {
        public override void setFilters()
        {
            base.setFilters();

            f_data["status"] = "ready";
        }

        public override void getData()
        {
            base.getData();

            list_rows =
            [
                new FwDict { ["id"] = 1, ["name"] = "alpha" }
            ];
            list_count = list_rows.Count;
            ps["total"] = list_count;
        }
    }
}
