// Reports model and scheduled report delivery
//
// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net

using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace osafw;

public class FwReports : FwModel<FwReports.Row>
{
    public const int DEFAULT_ROW_LIMIT = 1000;
    public const int DEFAULT_PREVIEW_LIMIT = 50;
    public const int DEFAULT_LOOKUP_LIMIT = 500;
    public const int DEFAULT_TIMEOUT_SECONDS = 30;
    public const string REPORT_PREFIX = "report_";

    private const int REPORT_SUFFIX_LENGTH = 10;
    private const int REPORT_CODE_MAX_LENGTH = 128;
    private const int MAX_PAYLOAD_BYTES = 32768;
    private const string SOURCE_CUSTOM = "custom";
    private const string SOURCE_HARDCODED = "hardcoded";

    private static readonly Regex ReportTaskCodeRegex = new(@$"\A(?i:{REPORT_PREFIX})[A-Za-z0-9_-]+:[A-Za-z0-9_-]{{{REPORT_SUFFIX_LENGTH}}}\z");
    private static readonly Regex ParamRegex = new(@"(?<!@)@([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);
    private static readonly Regex ForbiddenSqlRegex = new(@"\b(insert|update|delete|merge|drop|alter|create|truncate|exec|execute|grant|revoke|backup|restore|into)\b|\b(?:sp_|xp_)\w*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public class Row
    {
        public int id { get; set; }
        public string icode { get; set; } = string.Empty;
        public string iname { get; set; } = string.Empty;
        public string idesc { get; set; } = string.Empty;
        public string icon { get; set; } = string.Empty;
        public int access_level { get; set; }
        public string sql_template { get; set; } = string.Empty;
        public string params_json { get; set; } = string.Empty;
        public string render_options_json { get; set; } = string.Empty;
        public int status { get; set; }
        public DateTime add_time { get; set; }
        public int add_users_id { get; set; }
        public DateTime? upd_time { get; set; }
        public int upd_users_id { get; set; }
    }

    public FwReports() : base()
    {
        db_config = "";
        table_name = "fwreports";
        field_iname = "iname";
        field_icode = "icode";
    }

    /// <summary>
    /// Cleans a Bootstrap Icons suffix before it is rendered into a CSS class.
    /// </summary>
    /// <param name="icon">Submitted icon name, optionally with a bi prefix.</param>
    /// <returns>Safe Bootstrap Icons suffix, such as currency-dollar.</returns>
    public static string cleanupIcon(string icon)
    {
        var result = Regex.Replace((icon ?? string.Empty).Trim().ToLowerInvariant().Replace('_', '-'), @"\s+", "-");
        while (result.StartsWith("bi-", StringComparison.OrdinalIgnoreCase))
            result = result[3..];

        result = Regex.Replace(result, @"[^a-z0-9-]+", "");
        return result.Length > 64 ? result[..64] : result;
    }

    /// <summary>
    /// Returns parameter placeholders from a stored SQL template so save, preview, and runtime binding agree.
    /// </summary>
    /// <param name="sql">Report SQL template.</param>
    /// <returns>Unique parameter names without the leading at sign, in first-use order.</returns>
    public static StrList extractParamNames(string sql)
    {
        var result = new StrList();
        var stripped = stripSqlLiteralsAndComments(sql ?? string.Empty);
        foreach (Match match in ParamRegex.Matches(stripped))
        {
            var name = match.Groups[1].Value;
            if (!result.Contains(name))
                result.Add(name);
        }
        return result;
    }

    /// <summary>
    /// Validates that admin-authored report SQL stays in the read-only custom-report subset.
    /// </summary>
    /// <param name="sql">Report SQL template submitted by a Site Admin.</param>
    /// <exception cref="UserException">Thrown when SQL is empty, not SELECT/CTE-shaped, or contains forbidden statements.</exception>
    public static void validateSqlTemplate(string sql)
    {
        var trimmed = (sql ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new UserException("Report SQL is required");

        var stripped = stripSqlLiteralsAndComments(trimmed);
        if (stripped.Contains(';'))
            throw new UserException("Report SQL must contain one statement without semicolons");

        if (!Regex.IsMatch(stripped, @"^\s*(select|with)\b", RegexOptions.IgnoreCase))
            throw new UserException("Report SQL must start with SELECT or WITH");

        if (ForbiddenSqlRegex.IsMatch(stripped))
            throw new UserException("Report SQL can only read data");
    }

    /// <summary>
    /// Parses and normalizes parameter metadata, adding default text params for placeholders with no metadata.
    /// </summary>
    /// <param name="sql">Report SQL template containing at-prefixed placeholders.</param>
    /// <param name="paramsJson">Metadata JSON submitted for those placeholders.</param>
    /// <returns>Normalized parameter rows with name, label, type, required, default, source, and options fields.</returns>
    /// <exception cref="UserException">Thrown when the JSON shape is invalid or references unknown placeholders.</exception>
    public static FwList parseParamDefinitions(string sql, string paramsJson)
    {
        var names = extractParamNames(sql);
        var result = new FwList();
        var byName = new FwDict(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(paramsJson))
        {
            object? decoded;
            try
            {
                decoded = Utils.jsonDecodeOrThrow(paramsJson);
            }
            catch (Exception ex)
            {
                throw new UserException("Parameter JSON is invalid: " + ex.Message);
            }

            if (decoded is FwDict dict)
            {
                foreach (var key in dict.Keys)
                {
                    var meta = dict[key] is FwDict row ? new FwDict(row) : [];
                    meta["name"] = key;
                    addParamDefinition(byName, meta);
                }
            }
            else if (decoded is IList list)
            {
                foreach (var item in list)
                {
                    if (item is not FwDict row)
                        throw new UserException("Parameter JSON array items must be objects");
                    addParamDefinition(byName, new FwDict(row));
                }
            }
            else
            {
                throw new UserException("Parameter JSON must be an object or array");
            }
        }

        foreach (string name in names)
        {
            FwDict meta;
            if (byName[name] is FwDict existing)
            {
                meta = existing;
            }
            else
            {
                meta = new FwDict
                {
                    ["name"] = name,
                    ["label"] = Utils.name2human(name),
                    ["type"] = inferParamType(name),
                    ["required"] = false,
                    ["default"] = ""
                };
            }

            normalizeParamDefinition(meta);
            result.Add(meta);
        }

        foreach (string key in byName.Keys)
            if (!names.Any(name => string.Equals(name, key, StringComparison.OrdinalIgnoreCase)))
                throw new UserException("Parameter JSON defines @" + key + " but SQL does not use it");

        return result;
    }

    /// <summary>
    /// Serializes normalized parameter metadata so saved reports have explicit, stable parameter definitions.
    /// </summary>
    /// <param name="sql">Report SQL template.</param>
    /// <param name="paramsJson">Submitted metadata JSON.</param>
    /// <returns>Pretty JSON array of normalized metadata rows, or an empty string when no params exist.</returns>
    public static string normalizeParamsJson(string sql, string paramsJson)
    {
        var defs = parseParamDefinitions(sql, paramsJson);
        return defs.Count == 0 ? string.Empty : Utils.jsonEncode(defs, true);
    }

    /// <summary>
    /// Checks whether a normalized parameter type renders as a select control with option metadata.
    /// </summary>
    /// <param name="type">Normalized parameter type from params_json.</param>
    /// <returns>True for lookup and lookup source variants.</returns>
    public static bool isLookupParamType(string type)
    {
        return Utils.qw("lookup lookup_table lookup_model lookup_sql lookup_tpl").Contains((type ?? string.Empty).Trim().ToLowerInvariant());
    }

    /// <summary>
    /// Parses report render options without letting malformed JSON break report listing.
    /// </summary>
    /// <param name="renderOptionsJson">Stored render options JSON.</param>
    /// <returns>Options dictionary; empty when no options are configured.</returns>
    /// <exception cref="UserException">Thrown when non-empty JSON is malformed or not an object.</exception>
    public static FwDict parseRenderOptions(string renderOptionsJson)
    {
        if (string.IsNullOrWhiteSpace(renderOptionsJson))
            return [];

        object? decoded;
        try
        {
            decoded = Utils.jsonDecodeOrThrow(renderOptionsJson);
        }
        catch (Exception ex)
        {
            throw new UserException("Render options JSON is invalid: " + ex.Message);
        }

        if (decoded is not FwDict options)
            throw new UserException("Render options JSON must be an object");

        return options;
    }

    /// <summary>
    /// Suggests the next `repN` code for the new custom report form.
    /// </summary>
    /// <returns>First unused code using the rep prefix and a positive integer suffix.</returns>
    public string suggestNextIcode()
    {
        var codes = db.col(table_name, [], "icode");
        var maxNumber = 0;
        foreach (var code in codes)
        {
            var match = Regex.Match(code, @"^rep(\d+)$", RegexOptions.IgnoreCase);
            if (match.Success)
                maxNumber = Math.Max(maxNumber, match.Groups[1].Value.toInt());
        }

        return "rep" + (maxNumber + 1);
    }

    /// <summary>
    /// Lists active custom reports the current user can run so the reports index only shows useful links.
    /// </summary>
    /// <returns>Rows from fwreports filtered by status, access level, and report-specific RBAC when enabled.</returns>
    public DBList listAccessible()
    {
        var rows = db.array(table_name, new FwDict
        {
            ["status"] = STATUS_ACTIVE,
            ["access_level"] = db.opLE(fw.userAccessLevel)
        }, "iname");

        if (fw.model<Users>().isSiteAdmin())
            return withIndexDisplayState(rows);

        var result = new DBList();
        foreach (var row in rows)
            if (isAccessible(row.toFwDict(), FW.ACTION_SHOW))
                result.Add(row);

        return withIndexDisplayState(result);
    }

    /// <summary>
    /// Loads one active custom report by route code for runtime execution.
    /// </summary>
    /// <param name="icode">Route-safe report code.</param>
    /// <returns>Report row or an empty row when no active report exists.</returns>
    public DBRow oneActiveByIcode(string icode)
    {
        return db.row(table_name, new FwDict
        {
            ["icode"] = FwReportsBase.cleanupRepcode((icode ?? string.Empty).Trim()),
            ["status"] = STATUS_ACTIVE
        });
    }

    /// <summary>
    /// Loads one non-deleted custom report by route code for Site Admin edit/delete screens.
    /// </summary>
    /// <param name="icode">Route-safe report code.</param>
    /// <returns>Report row or an empty row when not found.</returns>
    public DBRow oneManageableByIcode(string icode)
    {
        return db.row(table_name, new FwDict
        {
            ["icode"] = FwReportsBase.cleanupRepcode((icode ?? string.Empty).Trim()),
            ["status"] = db.opNOT(STATUS_DELETED)
        });
    }

    /// <summary>
    /// Checks whether a loaded custom report can be used by the current user for the requested action.
    /// </summary>
    /// <param name="report">Loaded fwreports row.</param>
    /// <param name="resourceAction">Framework route action being checked.</param>
    /// <param name="resourceActionMore">Optional route action qualifier.</param>
    /// <returns>True when access_level and RBAC allow the action.</returns>
    public bool isAccessible(FwDict report, string resourceAction, string resourceActionMore = "")
    {
        if (report.Count == 0 || report["status"].toInt() != STATUS_ACTIVE)
            return false;

        if (fw.userAccessLevel < report["access_level"].toInt())
            return false;

        var currentUserLevel = fw.userAccessLevel;
        if (currentUserLevel > Users.ACL_VISITOR && currentUserLevel < Users.ACL_SITEADMIN)
        {
            var resourceCode = reportResourceIcode(report["icode"].toStr());
            if (!fw.model<Users>().isAccessByRolesResourceAction(fw.userId, resourceCode, resourceAction, resourceActionMore))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Throws the standard authorization exception when the current user cannot use a report.
    /// </summary>
    /// <param name="report">Loaded fwreports row.</param>
    /// <param name="resourceAction">Framework route action being checked.</param>
    /// <param name="resourceActionMore">Optional route action qualifier.</param>
    public void checkReportAccess(FwDict report, string resourceAction, string resourceActionMore = "")
    {
        if (!isAccessible(report, resourceAction, resourceActionMore))
            throw new AuthException("Bad access - Not authorized to view the Report");
    }

    /// <summary>
    /// Normalizes and validates submitted report fields before the controller saves them.
    /// </summary>
    /// <param name="item">Mutable submitted item dictionary.</param>
    public void normalizeForSave(FwDict item)
    {
        item["icode"] = FwReportsBase.cleanupRepcode(item["icode"].toStr().Trim());
        item["iname"] = item["iname"].toStr().Trim();
        item["icon"] = cleanupIcon(item["icon"].toStr());
        item["sql_template"] = item["sql_template"].toStr().Trim();
        item["params_json"] = normalizeParamsJson(item["sql_template"].toStr(), item["params_json"].toStr());

        var options = parseRenderOptions(item["render_options_json"].toStr());
        item["render_options_json"] = options.Count == 0 ? string.Empty : Utils.jsonEncode(options, true);

        validateSqlTemplate(item["sql_template"].toStr());
    }

    /// <summary>
    /// Creates or updates the optional RBAC resource tied to a custom report.
    /// </summary>
    /// <param name="report">Saved fwreports row.</param>
    public void saveReportResource(FwDict report)
    {
        if (!fw.model<Users>().isRoles())
            return;

        var resourceCode = reportResourceIcode(report["icode"].toStr());
        var resources = fw.model<Resources>();
        var existing = resources.oneByIcode(resourceCode);
        var fields = new FwDict
        {
            ["icode"] = resourceCode,
            ["iname"] = report["iname"].toStr(),
            ["idesc"] = "Custom report",
            ["status"] = STATUS_ACTIVE
        };

        if (existing.Count > 0)
            resources.update(existing["id"].toInt(), fields);
        else
            resources.add(fields);
    }

    /// <summary>
    /// Marks the optional RBAC resource inactive when a report is deleted or its code changes.
    /// </summary>
    /// <param name="icode">Report code whose resource should no longer be active.</param>
    public void retireReportResource(string icode)
    {
        if (!fw.model<Users>().isRoles())
            return;

        var resourceCode = reportResourceIcode(icode);
        var resources = fw.model<Resources>();
        var existing = resources.oneByIcode(resourceCode);
        if (existing.Count > 0)
            resources.update(existing["id"].toInt(), new FwDict { ["status"] = STATUS_DELETED });
    }

    /// <summary>
    /// Builds the report-specific RBAC resource code used by the existing report access checks.
    /// </summary>
    /// <param name="icode">Report code.</param>
    /// <returns>Resource code stored in resources.icode.</returns>
    public static string reportResourceIcode(string icode)
    {
        return FwReportsBase.cleanupRepcode((icode ?? string.Empty).Trim()) + "Report";
    }

    /// <summary>
    /// Builds SQL parameters from filter input according to normalized parameter metadata.
    /// </summary>
    /// <param name="defs">Normalized parameter metadata rows.</param>
    /// <param name="f">Current report filter values.</param>
    /// <param name="userDateFormat">Date format used by the logged-in user.</param>
    /// <param name="userTimeFormat">Time format used by the logged-in user.</param>
    /// <returns>Dictionary suitable for DB.arrayp.</returns>
    /// <exception cref="UserException">Thrown when a required or typed value is invalid.</exception>
    public FwDict buildSqlParams(FwList defs, FwDict f, int userDateFormat, int userTimeFormat = DateUtils.TIME_FORMAT_24)
    {
        return buildSqlParams(defs, f, userDateFormat, userTimeFormat, false);
    }

    /// <summary>Frozen snapshots treat empty values as explicit input even if a default now exists.</summary>
    internal FwDict buildSqlParams(FwList defs, FwDict f, int userDateFormat, int userTimeFormat, bool is_frozen)
    {
        var result = new FwDict();
        foreach (var def in defs)
        {
            var name = def["name"].toStr();
            var value = f[name].toStr();
            if (!is_frozen && shouldApplyParamDefault(def, f))
                value = resolveParamDefault(def, userDateFormat);

            if (string.IsNullOrEmpty(value))
            {
                if (def["required"].toBool())
                    throw new UserException("Report parameter is required: " + def["label"].toStr());
                result["@" + name] = DBNull.Value;
                continue;
            }

            result["@" + name] = convertParamValue(name, def, value, userDateFormat, userTimeFormat);
            f[name] = value;
        }
        return result;
    }

    /// <summary>
    /// Loads dynamic lookup options declared in parameter metadata for generic custom-report filters.
    /// </summary>
    /// <param name="def">One normalized parameter definition.</param>
    /// <param name="sourceDb">Optional DB used for SQL/table-backed lookup sources.</param>
    /// <returns>Select options with id and iname fields.</returns>
    public FwList listParamOptions(FwDict def, DB? sourceDb = null)
    {
        var lookupDb = sourceDb ?? db;

        if (def["options"] is IList options)
            return normalizeOptions(options);

        if (def["options"] is FwDict optionsDict)
            return normalizeOptionDict(optionsDict);

        var type = def["type"].toStr();
        var source = def["source"].toStr().Trim();
        if (string.IsNullOrEmpty(source))
            return [];

        if (type == "lookup_table")
            return listTableParamOptions(source, lookupDb);
        if (type == "lookup_model")
            return listModelParamOptions(source);
        if (type == "lookup_sql")
            return listSqlParamOptions(source, lookupDb);
        if (type == "lookup_tpl")
            return listTemplateParamOptions(source);

        if (source.Equals("users", StringComparison.OrdinalIgnoreCase))
            return fw.model<Users>().listSelectOptions();
        if (source.Equals("fwentities", StringComparison.OrdinalIgnoreCase))
            return fw.model<FwEntities>().listSelectOptions();
        if (source.Equals("log_types", StringComparison.OrdinalIgnoreCase))
            return fw.model<FwLogTypes>().listSelectOptions();

        if (source.StartsWith("model:", StringComparison.OrdinalIgnoreCase))
        {
            var modelName = source[6..].Trim();
            if (!Regex.IsMatch(modelName, @"^[A-Za-z][A-Za-z0-9_]*$"))
                throw new UserException("Unsupported lookup source: " + source);

            return fw.model(modelName).listSelectOptions();
        }

        if (source.StartsWith("sql:", StringComparison.OrdinalIgnoreCase))
        {
            var sql = source[4..].Trim();
            validateSqlTemplate(sql);
            if (Regex.IsMatch(sql, @"^\s*select\b", RegexOptions.IgnoreCase))
                sql = lookupDb.limit(sql, DEFAULT_LOOKUP_LIMIT);

            return normalizeOptions(lookupDb.arrayp(sql, null, DEFAULT_LOOKUP_LIMIT));
        }

        throw new UserException("Unsupported lookup source: " + source);
    }

    /// <summary>
    /// Loads lookup rows from a table that exposes `id` and `iname` columns.
    /// </summary>
    /// <param name="source">Table name, optionally schema-qualified.</param>
    /// <param name="lookupDb">DB used to quote and execute the lookup query.</param>
    /// <returns>Select options with id and iname fields.</returns>
    private FwList listTableParamOptions(string source, DB lookupDb)
    {
        validateLookupIdentifier(source);
        var sql = $@"
SELECT {lookupDb.qid("id")} AS id,
       {lookupDb.qid("iname")} AS iname
FROM {lookupDb.qid(source)}
ORDER BY {lookupDb.qid("iname")}";
        sql = lookupDb.limit(sql, DEFAULT_LOOKUP_LIMIT);
        return normalizeOptions(lookupDb.arrayp(sql, null, DEFAULT_LOOKUP_LIMIT));
    }

    /// <summary>
    /// Loads lookup rows from an existing framework model by using its standard select-options method.
    /// </summary>
    /// <param name="source">Model class name without namespace.</param>
    /// <returns>Select options with id and iname fields.</returns>
    private FwList listModelParamOptions(string source)
    {
        if (!Regex.IsMatch(source, @"^[A-Za-z][A-Za-z0-9_]*$"))
            throw new UserException("Unsupported lookup source: " + source);

        return fw.model(source).listSelectOptions();
    }

    /// <summary>
    /// Loads lookup rows from an admin-authored read-only SQL statement returning id and iname.
    /// </summary>
    /// <param name="source">Read-only SQL statement.</param>
    /// <param name="lookupDb">DB used to limit and execute the lookup query.</param>
    /// <returns>Select options with id and iname fields.</returns>
    private FwList listSqlParamOptions(string source, DB lookupDb)
    {
        var sql = source.Trim();
        validateSqlTemplate(sql);
        if (Regex.IsMatch(sql, @"^\s*select\b", RegexOptions.IgnoreCase))
            sql = lookupDb.limit(sql, DEFAULT_LOOKUP_LIMIT);

        return normalizeOptions(lookupDb.arrayp(sql, null, DEFAULT_LOOKUP_LIMIT));
    }

    /// <summary>
    /// Loads lookup rows from a ParsePage `.sel` template so existing static option files can be reused.
    /// </summary>
    /// <param name="source">Template path such as `/common/sel/yn.sel`.</param>
    /// <returns>Select options with id and iname fields.</returns>
    private FwList listTemplateParamOptions(string source)
    {
        var normalizedSource = source.Trim().Replace('\\', '/').TrimStart('/');
        if (!normalizedSource.EndsWith(".sel", StringComparison.OrdinalIgnoreCase) || normalizedSource.Contains(".."))
            throw new UserException("Unsupported lookup source: " + source);

        var templateRoot = Path.GetFullPath(fw.config("template").toStr());
        if (!templateRoot.EndsWith(Path.DirectorySeparatorChar))
            templateRoot += Path.DirectorySeparatorChar;

        var fullPath = Path.GetFullPath(Path.Combine(templateRoot, normalizedSource.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullPath.StartsWith(templateRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
            throw new UserException("Unsupported lookup source: " + source);

        var result = new FwList();
        foreach (var line in File.ReadAllLines(fullPath))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                continue;

            var separatorIndex = trimmed.IndexOf('|');
            if (separatorIndex < 0)
                continue;

            result.Add(new FwDict
            {
                ["id"] = trimmed[..separatorIndex],
                ["iname"] = cleanupSelLabel(trimmed[(separatorIndex + 1)..])
            });
        }

        return result;
    }

    /// <summary>
    /// Adds list-screen-only flags used by report index templates without changing the persisted report fields.
    /// </summary>
    /// <param name="rows">Accessible custom report rows.</param>
    /// <returns>The same row list with derived display flags attached.</returns>
    internal DBList withIndexDisplayState(DBList rows)
    {
        foreach (var row in rows)
        {
            try
            {
                var defs = parseParamDefinitions(row["sql_template"], row["params_json"]);
                row["is_autorun"] = defs.Count == 0 ? "1" : "";
            }
            catch
            {
                row["is_autorun"] = "";
            }
        }

        return rows;
    }

    /// <summary>
    /// Adds one metadata row to the case-insensitive definition map after normalizing its placeholder name.
    /// </summary>
    /// <param name="byName">Mutable parameter definition map keyed by placeholder name.</param>
    /// <param name="meta">Submitted metadata row.</param>
    private static void addParamDefinition(FwDict byName, FwDict meta)
    {
        var name = cleanupParamName(meta["name"].toStr());
        if (string.IsNullOrEmpty(name))
            throw new UserException("Parameter JSON item is missing name");

        meta["name"] = name;
        if (byName[name] != null)
            throw new UserException("Parameter JSON defines @" + name + " more than once");

        byName[name] = meta;
    }

    /// <summary>
    /// Normalizes parameter metadata so the renderer and SQL binder can use one stable shape.
    /// </summary>
    /// <param name="meta">Mutable parameter metadata row.</param>
    internal static void normalizeParamDefinition(FwDict meta)
    {
        var name = meta["name"].toStr();
        if (string.IsNullOrEmpty(meta["label"].toStr()))
            meta["label"] = Utils.name2human(name);

        var type = meta["type"].toStr().Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(type))
            type = inferParamType(name);
        if (!Utils.qw("text int number date datetime lookup lookup_table lookup_model lookup_sql lookup_tpl").Contains(type))
            throw new UserException("Unsupported parameter type for @" + name);

        meta["type"] = type;
        meta["required"] = meta["required"].toBool();
        meta["default"] = meta["default"].toStr();
        meta["source"] = meta["source"].toStr();
    }

    /// <summary>
    /// Cleans a placeholder name without the leading at sign and strips route/SQL-unsafe characters.
    /// </summary>
    /// <param name="name">Submitted parameter name.</param>
    /// <returns>Safe placeholder name.</returns>
    private static string cleanupParamName(string name)
    {
        return Regex.Replace(name ?? string.Empty, @"^@|[^A-Za-z0-9_]+", "");
    }

    /// <summary>
    /// Infers a conservative filter type from common placeholder naming conventions.
    /// </summary>
    /// <param name="name">Clean placeholder name.</param>
    /// <returns>Default parameter type.</returns>
    private static string inferParamType(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.EndsWith("_datetime") || lower.Contains("datetime"))
            return "datetime";
        if (lower.EndsWith("_date") || lower.Contains("date"))
            return "date";
        if (lower.EndsWith("_id") || lower == "id")
            return "int";
        return "text";
    }

    /// <summary>
    /// Removes SQL literals and comments before validation so blocked keywords inside data values do not fail safe queries.
    /// </summary>
    /// <param name="sql">Original SQL template.</param>
    /// <returns>SQL with string literals and comments replaced or removed.</returns>
    private static string stripSqlLiteralsAndComments(string sql)
    {
        var result = Regex.Replace(sql, @"'([^']|'')*'", "''");
        result = Regex.Replace(result, @"""([^""]|"""")*""", "\"\"");
        result = Regex.Replace(result, @"--.*?$", "", RegexOptions.Multiline);
        result = Regex.Replace(result, @"/\*.*?\*/", "", RegexOptions.Singleline);
        return result;
    }

    /// <summary>
    /// Converts submitted filter text into typed values before parameter binding.
    /// </summary>
    /// <param name="name">Placeholder name used in error messages.</param>
    /// <param name="type">Normalized parameter type.</param>
    /// <param name="value">Submitted filter value.</param>
    /// <param name="userDateFormat">Current user's date format.</param>
    /// <param name="userTimeFormat">Current user's time format.</param>
    /// <returns>Typed value for a DB parameter.</returns>
    private static object convertParamValue(string name, FwDict def, string value, int userDateFormat, int userTimeFormat)
    {
        var type = def["type"].toStr();
        switch (type)
        {
            case "int":
            case "lookup_table":
            case "lookup_model":
            case "lookup_sql":
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intValue))
                    throw new UserException("Invalid number for @" + name);
                return intValue;
            case "lookup":
                if (!string.IsNullOrEmpty(def["source"].toStr()) && def["options"] is not IList && def["options"] is not FwDict)
                {
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lookupValue))
                        throw new UserException("Invalid number for @" + name);
                    return lookupValue;
                }
                return value;
            case "lookup_tpl":
                return value;
            case "number":
                // Native number inputs can send exponents without group separators.
                if (!decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var decimalValue)
                    && !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimalValue)
                    && !decimal.TryParse(value, NumberStyles.Number, CultureInfo.CurrentCulture, out decimalValue))
                    throw new UserException("Invalid decimal number for @" + name);
                return decimalValue;
            case "date":
            case "datetime":
                var sqlDate = DateUtils.Str2SQL(value, userDateFormat, userTimeFormat, type == "datetime");
                if (type == "datetime" && string.IsNullOrEmpty(sqlDate))
                {
                    var dateOnly = DateUtils.Str2SQL(value, userDateFormat);
                    if (!string.IsNullOrEmpty(dateOnly))
                        sqlDate = dateOnly + " 00:00:00";
                }
                if (DateUtils.SQL2Date(sqlDate) is not DateTime dateValue)
                    throw new UserException("Invalid date for @" + name);
                return dateValue;
            default:
                return value;
        }
    }

    /// <summary>Preserves an explicit All selection on an optional lookup.</summary>
    internal static bool shouldApplyParamDefault(FwDict def, FwDict filters)
    {
        var name = def["name"].toStr();
        return string.IsNullOrEmpty(filters[name].toStr())
            && (!filters.ContainsKey(name) || def["required"].toBool() || !isLookupParamType(def["type"].toStr()));
    }

    /// <summary>
    /// Resolves configured default values, including relative date defaults, before required checks run.
    /// </summary>
    /// <param name="def">Normalized parameter metadata row.</param>
    /// <param name="userDateFormat">Current user's date format.</param>
    /// <returns>Resolved default value or an empty string when none is configured.</returns>
    public static string resolveParamDefault(FwDict def, int userDateFormat)
    {
        var defaultValue = def["default"].toStr();
        if (string.IsNullOrEmpty(defaultValue))
            return string.Empty;

        var type = def["type"].toStr();
        if (type != "date" && type != "datetime")
            return defaultValue;

        var lower = defaultValue.ToLowerInvariant();
        if (lower == "today")
            return DateUtils.Date2Str(DateTime.Now, userDateFormat);

        var match = Regex.Match(lower, @"^([+-]?\d+)d$");
        if (match.Success)
            return DateUtils.Date2Str(DateTime.Now.AddDays(match.Groups[1].Value.toInt()), userDateFormat);

        return defaultValue;
    }

    /// <summary>
    /// Converts lookup rows from SQL or JSON arrays into the select-option shape used by ParsePage templates.
    /// </summary>
    /// <param name="options">Lookup rows or option objects.</param>
    /// <returns>Options with id and iname fields.</returns>
    private static FwList normalizeOptions(IList options)
    {
        var result = new FwList();
        foreach (var option in options)
        {
            if (option is IDictionary dict)
            {
                var row = new FwDict(dict);
                result.Add(new FwDict
                {
                    ["id"] = firstValue(row, "id", "value", "icode"),
                    ["iname"] = firstValue(row, "iname", "label", "name")
                });
            }
        }
        return result;
    }

    /// <summary>
    /// Converts simple JSON object lookup definitions into the select-option shape used by ParsePage templates.
    /// </summary>
    /// <param name="options">Dictionary of value to display label.</param>
    /// <returns>Options with id and iname fields.</returns>
    private static FwList normalizeOptionDict(FwDict options)
    {
        var result = new FwList();
        foreach (var key in options.Keys)
            result.Add(new FwDict
            {
                ["id"] = key,
                ["iname"] = options[key].toStr()
            });
        return result;
    }

    /// <summary>
    /// Finds the first populated value across accepted lookup field aliases.
    /// </summary>
    /// <param name="row">Lookup row.</param>
    /// <param name="keys">Candidate field names in priority order.</param>
    /// <returns>First non-empty value or an empty string.</returns>
    private static string firstValue(FwDict row, params string[] keys)
    {
        foreach (var key in keys)
        {
            var value = row[key].toStr();
            if (!string.IsNullOrEmpty(value))
                return value;
        }
        return string.Empty;
    }

    /// <summary>
    /// Validates a schema/table identifier before it is quoted and embedded in lookup SQL.
    /// </summary>
    /// <param name="source">Table name, optionally schema-qualified.</param>
    private static void validateLookupIdentifier(string source)
    {
        if (!Regex.IsMatch(source, @"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)?$"))
            throw new UserException("Unsupported lookup source: " + source);
    }

    /// <summary>
    /// Removes ParsePage language markers from static select labels before rendering them as runtime options.
    /// </summary>
    /// <param name="label">Raw `.sel` label text.</param>
    /// <returns>Display label without surrounding language backticks.</returns>
    private static string cleanupSelLabel(string label)
    {
        var result = label.Trim();
        if (result.Length >= 2 && result.StartsWith('`') && result.EndsWith('`'))
            result = result[1..^1];

        return result;
    }

    /// <summary>Identifies a complete generated report task code.</summary>
    internal static bool isReportTaskCode(string icode) =>
        icode.Length <= REPORT_CODE_MAX_LENGTH && ReportTaskCodeRegex.IsMatch(icode);

    /// <summary>Gets the exact report code from a generated task code, or an empty string for an invalid identity.</summary>
    public static string reportCode(string icode) =>
        isReportTaskCode(icode) ? icode[REPORT_PREFIX.Length..icode.IndexOf(':')] : string.Empty;

    /// <summary>Creates a task with a generated report identity. The caller supplies the validated definition.</summary>
    public int addSchedule(string report_code, FwDict fields)
    {
        var icode = $"{REPORT_PREFIX}{report_code}:{Utils.nanoid(REPORT_SUFFIX_LENGTH)}";
        if (!isReportTaskCode(icode))
            throw new ArgumentException("Invalid report code for a scheduled task.", nameof(report_code));

        var item = new FwDict(fields)
        {
            ["icode"] = icode
        };
        return fw.model<FwCron>().add(item);
    }

    /// <summary>Reads and validates persisted report delivery and input metadata.</summary>
    public FwDict parseSchedulePayload(string icode, string json)
    {
        if (!isReportTaskCode(icode) || Encoding.UTF8.GetByteCount(json) > MAX_PAYLOAD_BYTES)
            throw new UserException("REPORT_SCHEDULE_INVALID");

        FwDict? value;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            value = Utils.jsonDecodeOrThrow(document.RootElement.GetRawText()) as FwDict;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or OverflowException)
        {
            throw new UserException("REPORT_SCHEDULE_INVALID");
        }

        if (value == null
            || value["source"] is not string source
            || source is not (SOURCE_CUSTOM or SOURCE_HARDCODED)
            || (source == SOURCE_CUSTOM ? !isUserOrReportId(value["fwreports_id"]) : value.ContainsKey("fwreports_id"))
            || !isUserOrReportId(value["run_as_users_id"])
            || value["recipients"] is not string recipients
            || value["format"] is not string format
            || value["params"] is not IList rawParams
            || value["input_context"] is not FwDict context
            || value.Keys.Any(key => key is not ("source" or "fwreports_id" or "run_as_users_id" or "recipients" or "format" or "params" or "input_context" or "sortby" or "sortdir"))
            || (value.ContainsKey("sortby") && value["sortby"] is not string)
            || (value.ContainsKey("sortdir") && value["sortdir"] is not string))
        {
            throw new UserException("REPORT_SCHEDULE_INVALID");
        }

        if (context.Count != 3
            || context["date_format"] is not long date_format
            || date_format is not (DateUtils.DATE_FORMAT_MDY or DateUtils.DATE_FORMAT_DMY)
            || context["time_format"] is not long time_format
            || time_format is not (DateUtils.TIME_FORMAT_12 or DateUtils.TIME_FORMAT_24)
            || context["lang"] is not string language || !isValidLanguage(language))
        {
            throw new UserException("REPORT_SCHEDULE_INVALID");
        }

        var parameters = new FwList();
        foreach (var entry in rawParams)
        {
            if (entry is not FwDict row || row.Count != 3
                || row["name"] is not string name || name.Length == 0
                || row["type"] is not string type || type.Length == 0
                || row["value"] is not string)
            {
                throw new UserException("REPORT_SCHEDULE_INVALID");
            }

            parameters.Add(row);
        }

        value["params"] = parameters;
        setDeliveryFields(value, recipients, format);
        return value;
    }

    /// <summary>Updates delivery options without changing saved filters. Encode with encodeSchedulePayload before persistence to enforce the payload size limit.</summary>
    public FwDict validateScheduleDelivery(FwDict payload, string recipients, string format, int run_as_users_id)
    {
        if (!isActiveSiteAdmin(fw.model<Users>().one(run_as_users_id)))
            throw new UserException("REPORT_RUN_AS");

        var result = new FwDict(payload);
        setDeliveryFields(result, recipients, format);
        result["run_as_users_id"] = run_as_users_id;
        return result;
    }

    private static void setDeliveryFields(FwDict fields, string recipients, string format)
    {
        if (format is not ("pdf" or "html"))
            throw new UserException("REPORT_FORMAT");

        var normalized = FwReportsBase.normalizeRecipients(recipients, true);
        if (normalized.Length == 0)
            throw new UserException("REPORT_RECIPIENTS");

        fields["recipients"] = normalized;
        fields["format"] = format;
    }

    private static bool isUserOrReportId(object? value) => value is long id && id > 0 && id <= int.MaxValue;

    private static bool isActiveSiteAdmin(DBRow user)
    {
        return user.Count > 0 && user["status"].toInt() == STATUS_ACTIVE && user["access_level"].toInt() >= Users.ACL_SITEADMIN;
    }

    internal static string encodeSchedulePayload(FwDict payload)
    {
        var json = Utils.jsonEncode(payload);
        if (Encoding.UTF8.GetByteCount(json) > MAX_PAYLOAD_BYTES)
            throw new UserException("REPORT_SCHEDULE_SIZE");

        return json;
    }

    private static bool isValidLanguage(string language)
    {
        // ParsePage uses this key to locate its language file.
        return language.Length <= 32 && Regex.IsMatch(language, @"\A[A-Za-z0-9_-]+\z");
    }

    internal FwDict captureSchedulePayload(FwReportsBase report, FwDict filters, FwDict item)
    {
        var language = fw.G["lang"].toStr("en");
        if (!isValidLanguage(language))
            throw new UserException("REPORT_SCHEDULE_INVALID");

        var result = new FwDict
        {
            ["source"] = SOURCE_HARDCODED,
            ["params"] = report.captureScheduledFilters(filters, false),
            ["input_context"] = new FwDict
            {
                ["date_format"] = fw.userDateFormat,
                ["time_format"] = fw.userTimeFormat,
                ["lang"] = language
            }
        };

        if (report is FwCustomReport custom)
        {
            result["source"] = SOURCE_CUSTOM;
            result["fwreports_id"] = custom.schedulingRecordId;
        }

        report.saveScheduledSort(result);
        return validateScheduleDelivery(result, item["recipients"].toStr(), item["format"].toStr(), fw.userId);
    }

    internal void applyScheduleInputContext(FwDict payload)
    {
        var context = (FwDict)payload["input_context"]!;
        foreach (var key in context.Keys)
            fw.G[key] = context[key];
    }

    /// <summary>Prevents a custom report replacement or hardcoded shadow from inheriting an existing delivery schedule.</summary>
    internal static void checkScheduleTarget(FwReportsBase report, string code, FwDict payload)
    {
        if (!report.isSchedulingSupported || report.schedulingCode != code)
            throw new UserException("REPORT_SCHEDULE_UNAVAILABLE");

        if (report is FwCustomReport custom)
        {
            if (payload["source"].toStr() != SOURCE_CUSTOM || custom.schedulingRecordId != payload["fwreports_id"].toInt())
                throw new UserException("REPORT_SCHEDULE_UNAVAILABLE");
        }
        else if (payload["source"].toStr() != SOURCE_HARDCODED)
        {
            throw new UserException("REPORT_SCHEDULE_UNAVAILABLE");
        }
    }

    /// <summary>Runs one claimed report job in its own fresh offline FW context.</summary>
    internal FwDict runScheduledReport(FwCron.Row job)
    {
        if (!fw.isOffline)
            throw new FwCronPauseException("REPORT_OFFLINE_REQUIRED");

        FwReportsBase report;
        FwDict saved;
        try
        {
            saved = parseSchedulePayload(job.icode, job.payload.toStr());
            var users = fw.model<Users>();
            var run_as_users_id = saved["run_as_users_id"].toInt();
            if (!isActiveSiteAdmin(users.one(run_as_users_id)))
                throw new FwCronPauseException("REPORT_RUN_AS");

            users.reloadSession(run_as_users_id);
            if (!users.isSiteAdmin())
                throw new FwCronPauseException("REPORT_RUN_AS");

            applyScheduleInputContext(saved);
            fw.G["timezone"] = job.timezone;
            var code = reportCode(job.icode);
            fw.setRoute(new FwRoute
            {
                controller = "AdminReports",
                controller_path = "/Admin/Reports",
                method = "GET",
                action = FW.ACTION_SHOW,
                id = code
            });

            var format = saved["format"].toStr();
            var filters = new FwDict { ["format"] = format };
            var is_hardcoded = saved["source"].toStr() == SOURCE_HARDCODED;
            if (!is_hardcoded && FwReportsBase.isHardcodedReport(code))
                throw new UserException("REPORT_SCHEDULE_UNAVAILABLE");

            report = FwReportsBase.createScheduledInstance(fw, code, filters, is_hardcoded);
            checkScheduleTarget(report, code, saved);
            report.applyScheduledFilters(saved, job.last_started_utc);
        }
        catch (AuthException)
        {
            throw new FwCronPauseException("REPORT_UNAUTHORIZED");
        }
        catch (UserException)
        {
            // User exceptions may include underlying SQL, submitted values, or paths.
            throw new FwCronPauseException("REPORT_SCHEDULE_INVALID");
        }

        report.ps["is_scheduled_report"] = true;
        report.getData();

        var recipients = saved["recipients"].toStr();
        var email_format = saved["format"].toStr();
        if (!report.sendReportEmail(recipients, email_format, true))
        {
            if (fw.is_email_send_attempted)
                throw new FwCronUncertainException("REPORT_DELIVERY_UNCERTAIN");

            throw new FwCronPauseException("REPORT_SEND_FAILED");
        }

        return new FwDict
        {
            ["message"] = "REPORT_SENT",
            ["data"] = new FwDict
            {
                ["row_count"] = report.list_count,
                ["recipient_count"] = recipients.Split(';').Length,
                ["format"] = email_format
            }
        };
    }
}
