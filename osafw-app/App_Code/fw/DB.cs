// DB for ASP.NET - framework convenient database wrapper
//
// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2023 Oleg Savchuk www.osalabs.com

/*
 * to use with MySQL:
 * - enable isMySQL in osafw-app.csproj
 * - in appsettings.json set :
 *   - db/main/connection_string to "Server=127.0.0.1;User ID=XXX;Password=YYY;Database=ZZZ;Allow User Variables=true;"
 *   - db/main/type to "MySQL"
 * - use App_Data/sql/mysql database initialization files
 *
 * to use with SQLite:
 * - enable isSQLite in osafw-app.csproj
 * - set db/main/type to "SQLite"
 * - use App_Data/sql/sqlite database initialization files
 */
#if isMySQL
using MySqlConnector;
#endif
#if isSQLite
using Microsoft.Data.Sqlite;
#endif

using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Data.Odbc;
using System.Data.OleDb;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;

namespace osafw;

public class DBNameAttribute(string description) : Attribute
{
    public string Description { get; set; } = description;
}

public class DBRow : Dictionary<string, string>
{

    public DBRow() { }
    public DBRow(int capacity) : base(capacity) { }
    public DBRow(FwDict h)
    {
        if (h != null)
        {
            foreach (string k in h.Keys)
            {
                this[k] = h[k].toStr();
            }
        }
    }

    public new string this[string key]
    {
        get
        {
            return base.ContainsKey(key) ? base[key] : "";
        }
        set
        {
            base[key] = value;
        }
    }
    public static implicit operator FwDict(DBRow row)
    {
        FwDict result = new(row.Count);
        foreach (string k in row.Keys)
        {
            result[k] = row[k];
        }
        return result;
    }
    public static explicit operator DBRow(FwDict row)
    {
        return new DBRow(row ?? []);
    }
    public FwDict toFwDict()
    {
        return this;
    }

    [Obsolete("Use toFwDict() instead")]
    public FwDict toHashtable()
    {
        return this;
    }

}
public class DBList : List<DBRow>
{
    public const int DEFAULT_CAPACITY = 25; // default capacity for readArray - for optimal performance should matches default number of rows on list screens

    public DBList() : base() { }
    public DBList(int capacity) : base(capacity) { }
    /// <summary>
    /// Creates a database row list from existing typed rows while preserving the <see cref="DBList"/> return contract.
    /// </summary>
    /// <param name="collection">Typed database rows to copy into this list.</param>
    public DBList(IEnumerable<DBRow> collection) : base(collection) { }

    public static implicit operator FwList(DBList rows)
    {
        FwList result = new(rows.Count);
        foreach (var r in rows)
        {
            result.Add((FwDict)r);
        }
        return result;
    }

    public FwList toFwList()
    {
        return this;
    }

    [Obsolete("Use toFwList() instead")]
    public FwList toArrayList()
    {
        return this;
    }

}

public enum DBOps : int
{
    EQ,            // =
    NOT,           // <>

    LE,            // <=
    LT,            // <
    GE,            // >=
    GT,            // >

    ISNULL,        // IS NULL
    ISNOTNULL,     // IS NOT NULL
    IN,            // IN
    NOTIN,         // NOT IN
    LIKE,          // LIKE
    NOTLIKE,       // NOT LIKE
    BETWEEN        // BETWEEN
}
// describes DB operation
public class DBOperation
{
    public DBOps op;
    public string opstr = ""; // string value for op
    public bool is_value = true; // if false - operation is unary (no value)
    public object? value; // can be array for IN, NOT IN, OR
    public string sql = ""; // raw value to be used in sql query string if !is_value

    public DBOperation(DBOps op, object? value = null)
    {
        this.op = op;
        setOpStr();
        this.value = value;
    }
    public void setOpStr()
    {
        switch (op)
        {
            case DBOps.ISNULL:
                opstr = "IS NULL";
                is_value = false;
                break;
            case DBOps.ISNOTNULL:
                opstr = "IS NOT NULL";
                is_value = false;
                break;
            case DBOps.EQ:
                opstr = "=";
                break;
            case DBOps.NOT:
                opstr = "<>";
                break;
            case DBOps.LE:
                opstr = "<=";
                break;
            case DBOps.LT:
                opstr = "<";
                break;
            case DBOps.GE:
                opstr = ">=";
                break;
            case DBOps.GT:
                opstr = ">";
                break;
            case DBOps.IN:
                opstr = "IN";
                break;
            case DBOps.NOTIN:
                opstr = "NOT IN";
                break;
            case DBOps.BETWEEN:
                opstr = "BETWEEN";
                break;
            case DBOps.LIKE:
                opstr = "LIKE";
                break;
            case DBOps.NOTLIKE:
                opstr = "NOT LIKE";
                break;
            default:
                break;
        }
    }
}

public struct DBQueryAndParams
{
    public StrList fields; // list of parametrized fields in order
    public string sql; // sql with parameter names, ex: field=@field
    public FwDict @params; // paremeter name => value, ex: field => 123
}

public class DB : IDisposable
{
    public const string DBTYPE_SQLSRV = "SQL";
    public const string DBTYPE_OLE = "OLE";
    public const string DBTYPE_ODBC = "ODBC";
    public const string DBTYPE_MYSQL = "MySQL";
    public const string DBTYPE_SQLITE = "SQLite";

    //special value for current db time in queries (GETDATE() or NOW()) can be used as a value like this:
    // db.insert("table", DB.h("idatetime", DB.NOW)); - insert a row with current datetime
    // db.array("demos", DB.h("upd_time", db.opGT(DB.NOW))); - get all rows with upd_time > current datetime
    public static readonly object NOW = new();

    // caches - lifetime = app lifetime
    protected static ConcurrentDictionary<string, ConcurrentDictionary<string, FwList>> schemafull_cache = new(); // full schema, connstr => table => [field => full schema]
    protected static ConcurrentDictionary<string, ConcurrentDictionary<string, FwDict>> schema_cache = new(); // schema, connstr => table => [field => type]
    protected static ConcurrentDictionary<string, ConcurrentDictionary<string, FwDict>> schema_fk_cache = new(); // foreign keys, connstr => table => [field => referenced table]
    protected static ConcurrentDictionary<string, string> timezone_cache = new(); // resolved db timezones per connection string
    protected static ConcurrentDictionary<string, bool> timezone_detection_cache = new(); // whether timezone was configured or detected, not fallback

    public static string last_sql = ""; // last executed sql
    public static int SQL_QUERY_CTR = 0; // counter for SQL queries during request

    private DbCommand? lastQueryCommand;
    private DbDataReader? lastQueryReader;

    // optional external logger delegate
    public delegate void LoggerDelegate(LogLevel level, params object?[] args);
    protected LoggerDelegate? ext_logger;

    // context for request level cache for multi-db connections
    protected HttpContext? context;

    public string db_name = "";
    public string dbtype = DBTYPE_SQLSRV; // SQL=SQL Server, OLE=OleDB, MySQL=MySQL, SQLite=SQLite
    public bool is_log_pii = false; // log parameter values only when explicitly enabled for local debugging
    public int sql_command_timeout = 30; // default command timeout, override in model for long queries (in reports or export, for example)
    protected readonly FwDict conf = [];  // config contains: connection_string, type
    protected readonly string connstr = "";
    private readonly string anonymousCacheIdentity = Guid.NewGuid().ToString("N");

    /// <summary>Opaque process-cache identity; never contains a connection string or password.</summary>
    public string cacheIdentity => connstr.Length == 0 ? anonymousCacheIdentity
        : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(dbtype + "\0" + connstr)));
    private TimeZoneInfo? timezoneInfo;
    private bool isTimezoneInited;
    private bool isTimezoneResolving;
    private bool isTimezoneDetected;

    private string quotes = "[]"; // for SQL Server - [], for MySQL - `, for OLE - depends on provider
    private string sql_ole_identity = "SELECT @@identity"; // default OLE identity query
    private string sql_now = "GETDATE()"; // default query for current datetime
    private string limit_method = "TOP"; // for SQL Server 2005+, for MySQL - LIMIT, for OLE - depends on provider
    private string offset_method = "FETCH NEXT"; // for SQL Server 2012+, for MySQL - LIMIT, for OLE - depends on provider
    private const string UTC_FIELD_SUFFIX = "_utc";
    private const string UPDATE_SET_PARAM_SUFFIX = "_SET";
    protected Dictionary<string, FwDict> schema = []; // schema for currently connected db

    private DbConnection? conn; // actual db connection - SqlConnection or OleDbConnection
    private DbTransaction? tran; // current transaction (if any)

    protected bool is_check_ole_types = false; // if true - checks for unsupported OLE types during readRow
    protected readonly FwDict UNSUPPORTED_OLE_TYPES = Utils.qh("DBTYPE_IDISPATCH DBTYPE_IUNKNOWN"); // also? DBTYPE_ARRAY DBTYPE_VECTOR DBTYPE_BYTES

    // cache per-reader metadata to avoid repeated reflection and metadata calls while iterating rows
    private readonly ConditionalWeakTable<DbDataReader, ReaderMeta> readerMetaCache = [];
    private sealed class ReaderMeta
    {
        public required string[] Names;
        public required bool[] IsSkip;
        public required bool[] IsDateTime;
        public required bool[] IsDateTimeOffset;
        public required bool[] IsDateOnly;
        public required bool[] IsUtcField;
        public required bool[] IsString;
        public required int FieldCount;
    }

    internal sealed class DBParamValue(string fieldName, string fieldType, object? value)
    {
        public string FieldName { get; } = fieldName;
        public string FieldType { get; } = fieldType;
        public object? Value { get; } = value;

        public override string ToString()
        {
            return Value?.ToString() ?? "";
        }
    }

    private ReaderMeta getReaderMeta(DbDataReader dbread)
    {
        if (!readerMetaCache.TryGetValue(dbread, out var meta))
        {
            var fieldCount = dbread.FieldCount;
            string[] names = new string[fieldCount];
            bool[] skip = new bool[fieldCount];
            bool[] isDt = new bool[fieldCount];
            bool[] isDto = new bool[fieldCount];
            bool[] isDateOnly = new bool[fieldCount];
            bool[] isUtcField = new bool[fieldCount];
            bool[] isStr = new bool[fieldCount];

            for (int i = 0; i < fieldCount; i++)
            {
                names[i] = dbread.GetName(i);
                isUtcField[i] = isUtcFieldName(names[i]);

                var dtypeName = dbread.GetDataTypeName(i);
                if (is_check_ole_types && UNSUPPORTED_OLE_TYPES.ContainsKey(dtypeName))
                {
                    skip[i] = true;
                    continue;
                }

                var ftype = dbread.GetFieldType(i);
                isStr[i] = (ftype == typeof(string));
                var isSqliteDateType = dbtype == DBTYPE_SQLITE
                    && (dtypeName.Equals("date", StringComparison.OrdinalIgnoreCase)
                        || dtypeName.Equals("datetime", StringComparison.OrdinalIgnoreCase)
                        || dtypeName.Equals("datetime2", StringComparison.OrdinalIgnoreCase)
                        || dtypeName.Equals("timestamp", StringComparison.OrdinalIgnoreCase));
                isDt[i] = (ftype == typeof(DateTime)) || isSqliteDateType;
                isDto[i] = (ftype == typeof(DateTimeOffset)) || isDateTimeOffsetType(dtypeName);
                if (isDt[i])
                    isDateOnly[i] = dtypeName.Equals("date", StringComparison.OrdinalIgnoreCase);
            }

            meta = new ReaderMeta
            {
                Names = names,
                IsSkip = skip,
                IsDateTime = isDt,
                IsDateTimeOffset = isDto,
                IsDateOnly = isDateOnly,
                IsUtcField = isUtcField,
                IsString = isStr,
                FieldCount = fieldCount
            };
            readerMetaCache.Add(dbread, meta);
        }
        return meta;
    }

    /// <summary>
    /// Determines whether a database field name explicitly declares UTC storage.
    /// </summary>
    /// <param name="fieldName">Column or parameter-derived field name.</param>
    /// <returns><c>true</c> when the name ends in the framework UTC suffix.</returns>
    private static bool isUtcFieldName(string fieldName)
    {
        if (string.IsNullOrWhiteSpace(fieldName))
            return false;

        var normalized = fieldName.TrimStart('@');
        if (normalized.EndsWith(UPDATE_SET_PARAM_SUFFIX, StringComparison.OrdinalIgnoreCase))
            normalized = normalized[..^UPDATE_SET_PARAM_SUFFIX.Length];
        normalized = Regex.Replace(normalized, @"_\d+$", "");

        return normalized.EndsWith(UTC_FIELD_SUFFIX, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Determines whether a provider type name is SQL Server's offset-aware timestamp type.
    /// </summary>
    /// <param name="typeName">Provider data type name returned by the reader or schema metadata.</param>
    /// <returns><c>true</c> for SQL Server <c>datetimeoffset</c>.</returns>
    private static bool isDateTimeOffsetType(string typeName)
    {
        return typeName.Equals("datetimeoffset", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Converts a database datetime value into the framework's internal UTC/date-only representation.
    /// </summary>
    /// <param name="dt">Datetime value read from the provider.</param>
    /// <param name="isDateOnly">Whether the database column is a SQL <c>date</c>.</param>
    /// <param name="isUtcField">Whether the field name explicitly marks the value as already UTC.</param>
    /// <returns>A date-only unspecified value or a UTC instant.</returns>
    private DateTime normalizeReadDateTime(DateTime dt, bool isDateOnly, bool isUtcField)
    {
        if (isDateOnly)
            return DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);

        if (isUtcField)
            return asUtcDateTime(dt);

        return convertDbDateTimeToUtc(dt);
    }

    /// <summary>
    /// Reads a provider datetimeoffset value without losing its original offset.
    /// </summary>
    /// <param name="dbread">Reader positioned on the current row.</param>
    /// <param name="ordinal">Column ordinal to read.</param>
    /// <returns>The provider value as a <see cref="DateTimeOffset"/>.</returns>
    private static DateTimeOffset readDateTimeOffset(DbDataReader dbread, int ordinal)
    {
        var value = dbread.GetValue(ordinal);
        if (value is DateTimeOffset dto)
            return dto;

        if (value is DateTime dt)
            return new DateTimeOffset(asUtcDateTime(dt));

        return DateTimeOffset.Parse(value.toStr(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Normalizes an instant-like <see cref="DateTime"/> to UTC without applying database timezone rules.
    /// </summary>
    /// <param name="dt">Input date/time whose kind may be local, UTC, or unspecified.</param>
    /// <returns>A UTC <see cref="DateTime"/> value.</returns>
    private static DateTime asUtcDateTime(DateTime dt)
    {
        return dt.Kind switch
        {
            DateTimeKind.Utc => dt,
            DateTimeKind.Local => dt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc),
        };
    }

    /// <summary>
    /// Converts a framework parameter wrapper or raw value into the actual ADO.NET parameter value.
    /// </summary>
    /// <param name="paramName">SQL parameter name.</param>
    /// <param name="value">Raw parameter value or framework parameter wrapper.</param>
    /// <returns>The value to pass to the provider.</returns>
    private object? normalizeParamValue(string paramName, object? value)
    {
        var fieldName = paramName;
        var fieldType = "";
        var hasFieldMetadata = false;
        if (value is DBParamValue dbParam)
        {
            fieldName = dbParam.FieldName;
            fieldType = dbParam.FieldType;
            value = dbParam.Value;
            hasFieldMetadata = true;
        }

        if (value == NOW)
            return value;

        var isUtcField = isUtcFieldName(fieldName);
        var isOffsetField = isDateTimeOffsetType(fieldType);

        if (value is DateTimeOffset dto)
        {
            if (isOffsetField)
                return isUtcField ? dto.ToUniversalTime() : dto;

            if (!hasFieldMetadata)
                return isUtcField ? dto.ToUniversalTime() : dto;

            var utc = dto.UtcDateTime;
            return isUtcField ? utc : convertUtcToDb(utc);
        }

        if (value is DateTime dt)
        {
            if (isOffsetField)
                return new DateTimeOffset(asUtcDateTime(dt));

            if (isUtcField)
                return asUtcDateTime(dt);

            if (dt.Kind == DateTimeKind.Unspecified)
                return dt; // treat as date-only/no timezone

            var utc = asUtcDateTime(dt);
            return convertUtcToDb(utc);
        }

        return value;
    }

    private void addSqlServerParameter(SqlCommand command, string name, object? value)
    {
        var normalized = normalizeParamValue(name, value);
        if (normalized is DateTime && value is DBParamValue { FieldType: "datetime2" })
        {
            // Inferred SqlClient DateTime parameters use legacy datetime precision.
            var parameter = command.Parameters.Add(name, SqlDbType.DateTime2);
            parameter.Scale = 7;
            parameter.Value = normalized;
        }
        else
        {
            command.Parameters.AddWithValue(name, normalized);
        }
    }

    /// <summary>
    /// Wraps helper-built parameters with the source field metadata needed for UTC and type decisions.
    /// </summary>
    /// <param name="fieldName">Database field name that produced the parameter.</param>
    /// <param name="fieldType">Framework field type from loaded schema.</param>
    /// <param name="value">Parameter value after DB operation normalization.</param>
    /// <returns>A lightweight metadata wrapper consumed when provider parameters are created.</returns>
    internal static DBParamValue paramValue(string fieldName, string fieldType, object? value)
    {
        return new DBParamValue(fieldName, fieldType, value);
    }

    /// <summary>
    /// Builds an <see cref="FwDict"/> from alternating keys and values.
    /// </summary>
    /// <example><code><![CDATA[
    /// var row = db.row("users", DB.h("id", 123));
    /// // SELECT TOP 1 * FROM users WHERE id = @id  (SQL Server)
    /// ]]></code></example>
    /// <exception cref="ArgumentException">A key is missing its value.</exception>
    public static FwDict h(params object?[] args)
    {
        if (args.Length == 0) return [];
        if (args.Length % 2 != 0)
            throw new ArgumentException("h() accepts even number of arguments");

        FwDict result = new(args.Length);
        for (var i = 0; i <= args.Length - 1; i += 2)
        {
            string key = args[i].toStr();
            result[key] = args[i + 1];
        }

        return result;
    }

    /// <summary>
    /// Splits trusted SQL script text into executable statements for interactive/simple script use.
    /// </summary>
    /// <param name="sql">
    /// Trusted SQL script text with simple semicolon terminators or line-only GO separators.
    /// </param>
    /// <returns>
    /// SQL statements in execution order, with empty statements removed.
    /// </returns>
    public static string[] splitMultiSQL(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
            return [];

        sql = Regex.Replace(sql, @"^--\s.*[\r\n]*", "", RegexOptions.Multiline);
        return Regex.Split(sql, @";[\n\r]+(?:GO[\n\r]*)?|[\n\r]+GO[\n\r]+")
            .Select(item => item.Trim())
            .Where(item => item.Length > 0)
            .ToArray();
    }

    /// <summary>
    /// Splits trusted SQL Server script text into executable batches while preserving statement scope.
    /// </summary>
    /// <param name="sql">
    /// Trusted SQL Server script text that may contain variables, control-flow statements, semicolon
    /// terminators, comments, string literals, and line-only GO batch separators.
    /// </param>
    /// <returns>SQL Server batches in execution order, split only at line-only GO separators.</returns>
    public static string[] splitMultiSQLBatches(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
            return [];

        List<string> result = [];
        StringBuilder current = new();
        bool inString = false;
        bool inBracketIdentifier = false;
        bool inQuotedIdentifier = false;
        bool inBlockComment = false;

        string[] lines = sql.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            var line = lines[lineIndex];
            if (!inString
                && !inBracketIdentifier
                && !inQuotedIdentifier
                && !inBlockComment
                && Regex.IsMatch(line, @"^\s*GO(?:\s*(?:--.*)?)?$", RegexOptions.IgnoreCase))
            {
                var batch = current.ToString().Trim();
                if (batch.Length > 0)
                    result.Add(batch);
                current.Clear();
                continue;
            }

            current.AppendLine(line);
            updateSqlBatchState(line, ref inString, ref inBracketIdentifier, ref inQuotedIdentifier, ref inBlockComment);
        }

        var lastBatch = current.ToString().Trim();
        if (lastBatch.Length > 0)
            result.Add(lastBatch);
        return result.ToArray();
    }

    /// <summary>
    /// Splits trusted SQL Server script text for execution while preserving scoped T-SQL batches.
    /// </summary>
    /// <param name="sql">
    /// Trusted SQL Server script text. Line-only <c>GO</c> is the explicit batch separator; simple
    /// non-scoped batches may also use semicolon-newline separators for legacy compatibility.
    /// </param>
    /// <returns>SQL Server commands in execution order.</returns>
    public static string[] splitMultiSQLForSqlServer(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
            return [];

        List<string> result = [];
        const string moduleDdlPattern =
            @"\A(?:CREATE\s+(?:OR\s+ALTER\s+)?|ALTER\s+)(?:VIEW|PROC(?:EDURE)?|FUNCTION|TRIGGER)\b";
        const string scopedBatchPattern =
            @"(?im)^\s*(DECLARE\s+@|IF\b|ELSE\b|BEGIN\b|WHILE\b|BEGIN\s+TRY\b|BEGIN\s+CATCH\b)";

        foreach (var batch in splitMultiSQLBatches(sql))
        {
            var firstStatement = Regex.Replace(
                batch,
                @"\A(?:\s|--[^\r\n]*(?:\r?\n|\r)|/\*.*?\*/)*",
                "",
                RegexOptions.Singleline);

            var preserveBatch =
                Regex.IsMatch(firstStatement, moduleDdlPattern, RegexOptions.IgnoreCase)
                || Regex.IsMatch(batch, scopedBatchPattern);

            if (preserveBatch)
                result.Add(batch);
            else
                result.AddRange(splitMultiSQL(batch));
        }

        return result.ToArray();
    }

    /// <summary>
    /// Updates scanner state for SQL Server batch splitting without treating semicolons as batch boundaries.
    /// </summary>
    /// <param name="line">Current script line.</param>
    /// <param name="inString">Whether scanning is currently inside a single-quoted string literal.</param>
    /// <param name="inBracketIdentifier">Whether scanning is currently inside a bracket-quoted identifier.</param>
    /// <param name="inQuotedIdentifier">Whether scanning is currently inside a double-quoted identifier.</param>
    /// <param name="inBlockComment">Whether scanning is currently inside a block comment.</param>
    private static void updateSqlBatchState(
        string line,
        ref bool inString,
        ref bool inBracketIdentifier,
        ref bool inQuotedIdentifier,
        ref bool inBlockComment)
    {
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            char next = i + 1 < line.Length ? line[i + 1] : '\0';

            if (inBlockComment)
            {
                if (c == '*' && next == '/')
                {
                    inBlockComment = false;
                    i++;
                }
                continue;
            }

            char closeChar = inString ? '\'' : inBracketIdentifier ? ']' : inQuotedIdentifier ? '"' : '\0';
            if (closeChar != '\0')
            {
                if (c == closeChar)
                {
                    if (next == closeChar)
                        i++;
                    else
                        inString = inBracketIdentifier = inQuotedIdentifier = false;
                }
                continue;
            }

            switch (c)
            {
                case '-' when next == '-':
                    return;
                case '/' when next == '*':
                    inBlockComment = true;
                    i++;
                    break;
                case '\'':
                    inString = true;
                    break;
                case '[':
                    inBracketIdentifier = true;
                    break;
                case '"':
                    inQuotedIdentifier = true;
                    break;
            }
        }
    }

    /// <summary>
    /// Configures a named database wrapper. The first operation that needs a connection opens it.
    /// </summary>
    /// <param name="conf">Settings including <c>connection_string</c> and provider <c>type</c>.</param>
    /// <param name="db_name">Logical name used in diagnostics.</param>
    public DB(FwDict conf, string db_name = "main")
    {
        this.conf = conf ?? throw new ArgumentNullException(nameof(conf));

        this.dbtype = this.conf["type"].toStr();
        this.connstr = this.conf["connection_string"].toStr();

        this.db_name = db_name;

        init();
    }

    /// <summary>
    /// construct new DB object with connection string and type
    /// </summary>
    /// <param name="connstr">connection string</param>
    /// <param name="type">Provider identifier such as <see cref="DBTYPE_SQLSRV"/> or <see cref="DBTYPE_SQLITE"/>.</param>
    /// <param name="db_name"> human name of database, only used for logger</param>
    public DB(string connstr, string type, string db_name = "main")
    {
        this.conf["type"] = type;
        this.conf["connection_string"] = connstr;

        this.dbtype = this.conf["type"].toStr();
        this.connstr = this.conf["connection_string"].toStr();

        this.db_name = db_name;

        init();
    }

    private void init()
    {
        //set quotes based on dbtype and provider (for OLE)
        if (dbtype == DBTYPE_MYSQL)
        {
            quotes = "``";
            limit_method = "LIMIT";
            offset_method = "LIMIT";
            sql_now = "NOW()";
        }
        else if (dbtype == DBTYPE_SQLITE)
        {
            quotes = "\"";
            limit_method = "LIMIT";
            offset_method = "LIMIT";
            sql_now = "CURRENT_TIMESTAMP";
        }
        else if (dbtype == DBTYPE_OLE)
        {
            if (connstr.Contains("Provider=DB2OLEDB"))
            {
                quotes = "\""; // for DB2
                sql_ole_identity = "SELECT IDENTITY_VAL_LOCAL() FROM SYSIBM.SYSDUMMY1";
                limit_method = "LIMIT";
                offset_method = "LIMIT";
                sql_now = "CURRENT TIMESTAMP";
            }
            else
            {
                offset_method = "TOP";
            }
        }
        else
            quotes = "[]"; // for SQL Server, Access
    }

    /// <summary>Replaces the logger and returns the prior delegate for restoration; null suppresses logging.</summary>
    /// <remarks>Does not alter parameter redaction or the is_log_pii policy.</remarks>
    public LoggerDelegate? setLogger(LoggerDelegate? logger)
    {
        var previous = ext_logger;
        ext_logger = logger;
        return previous;
    }

    public void logger(LogLevel level, params object?[] args)
    {
        if (args.Length == 0 || ext_logger == null)
            return;
        ext_logger(level, args);
    }

    /// <summary>
    /// Supplies request-scoped storage for connection and query caches, usually <see cref="HttpContext.Items"/>.
    /// </summary>
    public void setContext(HttpContext? context)
    {
        this.context = context;
    }

    private TimeZoneInfo DbTimezoneInfo
    {
        get
        {
            initTimezoneInfo(isAllowQuery: false); // make sure timezone is inited, but don't try to query (should already be called in connect())
            return timezoneInfo ?? TimeZoneInfo.Utc;
        }
    }

    /// <summary>
    /// Returns the resolved database timezone identifier used for datetime read/write normalization.
    /// </summary>
    /// <returns>Windows timezone id for the current connection, or <c>UTC</c> when unresolved.</returns>
    public string getTimezoneId()
    {
        return DbTimezoneInfo.Id;
    }

    /// <summary>
    /// Reports whether the DB timezone came from configuration or from a successful database probe.
    /// </summary>
    /// <returns><c>true</c> when the timezone was explicitly configured or detected without falling back to UTC.</returns>
    public bool isTimezoneDetectionOk()
    {
        initTimezoneInfo(isAllowQuery: false);
        return isTimezoneDetected;
    }

    private bool isDbTimezoneUTC => DbTimezoneInfo.Id == TimeZoneInfo.Utc.Id;

    private void initTimezoneInfo(bool isAllowQuery = true)
    {
        if (isTimezoneInited || isTimezoneResolving)
            return;

        timezoneInfo ??= TimeZoneInfo.Utc;
        isTimezoneResolving = true;

        try
        {

            var tzId = conf["timezone"].toStr();
            var isDetected = !string.IsNullOrEmpty(tzId);
            var cache_key = $"{dbtype}:{connstr}";

            if (string.IsNullOrEmpty(tzId))
            {
                if (!timezone_cache.TryGetValue(cache_key, out tzId) || string.IsNullOrEmpty(tzId))
                {
                    if (isAllowQuery)
                    {
                        var detection = detectTimezoneFromDb();
                        tzId = detection.timezoneId;
                        isDetected = detection.isDetected;
                        if (isDetected)
                        {
                            timezone_cache[cache_key] = tzId;
                            timezone_detection_cache[cache_key] = true;
                        }
                        else
                        {
                            timezone_cache.TryRemove(cache_key, out _);
                            timezone_detection_cache.TryRemove(cache_key, out _);
                        }
                    }
                }
                else
                {
                    isDetected = timezone_detection_cache.TryGetValue(cache_key, out var cachedDetected) && cachedDetected;
                }
            }

            if (!string.IsNullOrEmpty(tzId))
            {
                try
                {
                    timezoneInfo = TimeZoneInfo.FindSystemTimeZoneById(tzId);
                    isTimezoneDetected = isDetected;
                }
                catch (Exception ex)
                {
                    logger(LogLevel.WARN, "DB timezone resolve failed for ", db_name, " tz=", tzId, " error=", ex.Message);
                    timezoneInfo = TimeZoneInfo.Utc;
                    isTimezoneDetected = false;
                }
                isTimezoneInited = true;
            }
        }
        finally
        {
            isTimezoneResolving = false;
        }
    }

    /// <summary>
    /// Opens or reuses the configured provider connection and initializes database timezone handling.
    /// </summary>
    public virtual DbConnection connect()
    {
        var cache_key = "DB#" + connstr;

        // first, try to get connection from request cache (so we will use only one connection per db server - TBD make configurable?)
        if (conn == null && context != null)
        {
            var db_cache = context.Items["DB"] as FwDict ?? [];
            conn = db_cache[cache_key] as DbConnection;
        }

        // if still no connection - re-make it
        if (conn == null)
        {
            schema = []; // reset schema cache
            conn = createConnection(connstr, conf["type"].toStr());
            //if cache defined - store connection in request cache
            if (context != null)
            {
                var db_cache = context.Items["DB"] as FwDict ?? [];
                if (conn != null)
                {
                    db_cache[cache_key] = conn;
                    context.Items["DB"] = db_cache;
                }
            }
        }

        // if it's disconnected - re-connect
        if (conn!.State != ConnectionState.Open)
            conn.Open();

        if (!isTimezoneInited)
            initTimezoneInfo();

        if (this.dbtype == DBTYPE_OLE)
            is_check_ole_types = true;
        else
            is_check_ole_types = false;

        return conn;
    }

    public void disconnect()
    {
        this.conn?.Close();
    }

    public DbConnection getConnection()
    {
        if (conn == null)
            connect();
        return conn!;
    }

    public virtual DbConnection createConnection(string connstr, string dbtype = "SQL")
    {
        DbConnection result;

        if (dbtype == DBTYPE_SQLSRV)
        {
            result = new SqlConnection(connstr);
        }
#if isMySQL
        else if (dbtype == DBTYPE_MYSQL)
        {
            result = new MySqlConnection(connstr);
        }
#endif
#if isSQLite
        else if (dbtype == DBTYPE_SQLITE)
        {
            ensureSqliteDirectory(connstr);
            result = new SqliteConnection(connstr);
        }
#endif
        else if (dbtype == DBTYPE_OLE && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            result = new OleDbConnection(connstr);
        }
        else if (dbtype == DBTYPE_ODBC)
        {
            result = new OdbcConnection(connstr);
        }
        else
        {
            string msg = "Unknown type [" + dbtype + "]";
            logger(LogLevel.FATAL, msg);
            throw new ApplicationException(msg);
        }

        result.Open();
#if isSQLite
        if (dbtype == DBTYPE_SQLITE)
        {
            using var pragma = result.CreateCommand();
            pragma.CommandText = "PRAGMA foreign_keys = ON";
            pragma.ExecuteNonQuery();
        }
#endif
        return result;
    }

#if isSQLite
    private static void ensureSqliteDirectory(string connstr)
    {
        if (string.IsNullOrWhiteSpace(connstr))
            return;

        var builder = new SqliteConnectionStringBuilder(connstr);
        var dataSource = builder.DataSource;
        if (string.IsNullOrWhiteSpace(dataSource) || dataSource == ":memory:")
            return;

        var dir = Path.GetDirectoryName(Path.GetFullPath(dataSource));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
    }
#endif

    private (string timezoneId, bool isDetected) detectTimezoneFromDb()
    {
        if (dbtype == DBTYPE_SQLSRV)
        {
            try
            {
                var tzId = valuep("SELECT CURRENT_TIMEZONE_ID()").toStr();
                if (!string.IsNullOrEmpty(tzId))
                    return (tzId, true);
            }
            catch (Exception ex)
            {
                logger(LogLevel.TRACE, "DB timezone SQL Server id probe failed for ", db_name, ": ", ex.Message);
            }
        }

        try
        {
            // Offset fallback is ambiguous when several zones share the same current offset.
            var offset_sql = dbtype switch
            {
                DBTYPE_SQLSRV => "SELECT DATEPART(TZOFFSET, SYSDATETIMEOFFSET())",
#if isMySQL
                DBTYPE_MYSQL => "SELECT TIMESTAMPDIFF(MINUTE, UTC_TIMESTAMP(), NOW())",
#endif
                _ => "",
            };

            if (!string.IsNullOrEmpty(offset_sql))
            {
                var offset_minutes = valuep(offset_sql).toStr();
                if (int.TryParse(offset_minutes, out var minutes))
                {
                    // match by current offset (includes DST) instead of BaseUtcOffset to avoid off-by-one-hour errors
                    var offset = TimeSpan.FromMinutes(minutes);
                    var nowUtc = DateTime.UtcNow;
                    var candidates = TimeZoneInfo.GetSystemTimeZones()
                        .Where(tzinfo => tzinfo.GetUtcOffset(nowUtc) == offset)
                        .ToList();

                    if (candidates.Count > 0)
                    {
                        var preferred = candidates.FirstOrDefault(tzinfo => tzinfo.Id.EndsWith("Standard Time", StringComparison.OrdinalIgnoreCase));
                        var found = preferred ?? candidates[0];
                        return (found.Id, true);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logger(LogLevel.WARN, "DB timezone autodetect failed for ", db_name, ": ", ex.Message);
        }

        return (DateUtils.TZ_UTC, false);
    }

    /// <summary>
    /// Convert DateTime from DB timezone to UTC. Date-only values keep unspecified kind with no conversion.
    /// </summary>
    private DateTime convertDbDateTimeToUtc(DateTime dt, bool isDateOnly = false)
    {
        if (isDateOnly)
            return DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);

        if (isDbTimezoneUTC)
            return dt.Kind == DateTimeKind.Utc ? dt : DateTime.SpecifyKind(dt, DateTimeKind.Utc);

        var unspecified = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, DbTimezoneInfo);
    }

    /// <summary>
    /// Convert UTC DateTime into DB timezone. Assumes input is UTC.
    /// </summary>
    private DateTime convertUtcToDb(DateTime dtUtc)
    {
        if (isDbTimezoneUTC)
            return dtUtc;

        return TimeZoneInfo.ConvertTimeFromUtc(dtUtc, DbTimezoneInfo);
    }

    // transactions support

    public DbTransaction begin()
    {
        connect();
        tran = conn!.BeginTransaction();
        return tran;
    }

    public void commit()
    {
        if (tran == null)
            return;

        tran.Commit();
        tran.Dispose();
        tran = null;
    }

    public void rollback()
    {
        if (tran == null)
            return;

        tran.Rollback();
        tran.Dispose();
        tran = null;

    }

    [SupportedOSPlatform("windows")]
    public void check_create_mdb(string filepath)
    {
        if (File.Exists(filepath)) return;

        string connstr = "Provider=Microsoft.Jet.OLEDB.4.0;Data Source=" + filepath;

        OleDbConnection conn = new()
        {
            ConnectionString = connstr
        };
        // Exception must be checked in method there check_create_mdb is called.
        conn.Open();
        conn.Close();
    }

    /// <summary>
    /// Runs SQL with optional parameters and returns an open reader; list values expand for <c>IN</c> clauses.
    /// </summary>
    /// <param name="sql">SQL text with placeholders for values.</param>
    /// <param name="in_params">Parameter map. Values may be lists, for example <c>id IN (@ids)</c>.</param>
    public virtual DbDataReader query(string sql, FwDict? in_params = null)
    {
        connect();

        disposeLastQuery();

        //shallow copy to avoid modifying original
        FwDict @params = new(in_params);

        expandParams(ref sql, ref @params);
        @params ??= [];

        logQueryAndParams(sql, @params);

        last_sql = sql;
        SQL_QUERY_CTR += 1;

        DbDataReader dbread;
        DbCommand dbcomm;
        if (dbtype == DBTYPE_SQLSRV)
        {
            var connection = (SqlConnection)conn!;
            var sqlCommand = new SqlCommand(sql, connection)
            {
                CommandTimeout = sql_command_timeout
            };
            foreach (string p in @params.Keys)
                addSqlServerParameter(sqlCommand, p, @params[p]);

            if (tran != null)
                sqlCommand.Transaction = (SqlTransaction)tran;

            dbcomm = sqlCommand;
        }
        else if (dbtype == DBTYPE_OLE && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var sql1 = convertNamedToPositional(sql, out List<string> paramNames);
            //logger(LogLevel.INFO, "DB:", db_name, " ", sql1);
            var oleDbCommand = new OleDbCommand(sql1, (OleDbConnection)conn!);
            foreach (string p in paramNames)
            {
                // p name is without "@", but @params may or may not contain "@" prefix
                var pvalue = @params.TryGetValue(p, out object? value) ? value : @params["@" + p];
                //logger(LogLevel.INFO, "DB:", db_name, " ", "param: ", p, " = ", pvalue);
                oleDbCommand.Parameters.AddWithValue("?", normalizeParamValue(p, pvalue));
            }

            if (tran != null)
                oleDbCommand.Transaction = (OleDbTransaction)tran;

            dbcomm = oleDbCommand;
        }
#if isMySQL
        else if (dbtype == DBTYPE_MYSQL)
        {
            var mySqlCommand = new MySqlCommand(sql, (MySqlConnection)conn!)
            {
                CommandTimeout = sql_command_timeout
            };
            foreach (string p in @params.Keys)
                mySqlCommand.Parameters.AddWithValue(p, normalizeParamValue(p, @params[p]));

            if (tran != null)
                mySqlCommand.Transaction = (MySqlTransaction)tran;

            dbcomm = mySqlCommand;
        }
#endif
#if isSQLite
        else if (dbtype == DBTYPE_SQLITE)
        {
            var sqliteCommand = new SqliteCommand(sql, (SqliteConnection)conn!)
            {
                CommandTimeout = sql_command_timeout
            };
            foreach (string p in @params.Keys)
                sqliteCommand.Parameters.AddWithValue(namedParam(p), normalizeParamValue(p, @params[p]) ?? DBNull.Value);

            if (tran != null)
                sqliteCommand.Transaction = (SqliteTransaction)tran;

            dbcomm = sqliteCommand;
        }
#endif
        else
            throw new ApplicationException("Unsupported DB Type");

        try
        {
            dbread = dbcomm.ExecuteReader();
            lastQueryCommand = dbcomm;
            lastQueryReader = dbread;
            return dbread;
        }
        catch
        {
            dbcomm.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Expands list parameters in clauses such as <c>id IN (@ids)</c> into individual placeholders.
    /// Updates both the SQL and its parameter dictionary in place. For example,
    /// <c>DB.h("ids", new[] { 1, 2 })</c> turns <c>id IN (@ids)</c> into <c>id IN (@ids_0,@ids_1)</c>.
    /// </summary>
    private static void expandParams(ref string sql, ref FwDict @params)
    {
        foreach (string p in @params.Keys.ToList())
        {
            if (@params[p] is IList arr)
            {
                var arrstr = new StringBuilder();
                var paramBase = p.TrimStart('@', '$', ':');
                for (var i = 0; i <= arr.Count - 1; i++)
                {
                    var pnew = paramBase + "_" + i.ToString();
                    @params[pnew] = arr[i];
                    if (i > 0) arrstr.Append(',');
                    arrstr.Append("@" + pnew);
                }
                sql = sql.Replace(namedParam(p), arrstr.ToString());
                @params.Remove(p);
            }
        }
    }

    private static string namedParam(string name)
    {
        return name.StartsWith('@') || name.StartsWith('$') || name.StartsWith(':') ? name : "@" + name;
    }

    private static object? logParamValue(object? value)
    {
        return value is DBParamValue dbParam ? dbParam.Value : value;
    }

    private static FwDict logParamValues(FwDict @params)
    {
        FwDict result = new(@params.Count);
        foreach (var item in @params)
            result[namedParam(item.Key)] = logParamValue(item.Value);

        return result;
    }

    internal void logQueryAndParams(string sql, FwDict @params)
    {
        if (@params.Count > 0)
        {
            if (@params.Count == 1) // one param - just include inline for easier log reading
            {
                var pname = @params.Keys.First();
                logger(LogLevel.INFO, "DB:", db_name, " ", sql, " { ", is_log_pii ? logParamValue(@params[pname]) : "[hidden]", " }");
            }
            else
            {
                logger(LogLevel.INFO, "DB:", db_name, " ", sql, " ", is_log_pii ? logParamValues(@params) : " params=" + string.Join(", ", @params.Keys.Select(namedParam)));
            }
        }
        else
        {
            logger(LogLevel.INFO, "DB:", db_name, " ", sql);
        }
    }

    public void closeQuery(DbDataReader? dbread = null)
    {
        var reader = dbread ?? lastQueryReader;
        if (reader == null)
        {
            disposeLastQuery();
            return;
        }

        try
        {
            reader.Close();
        }
        finally
        {
            if (ReferenceEquals(reader, lastQueryReader))
                disposeLastQuery();
            else
                reader.Dispose();
        }
    }

    private void disposeLastQuery()
    {
        lastQueryReader?.Dispose();
        lastQueryReader = null;

        lastQueryCommand?.Dispose();
        lastQueryCommand = null;
    }

    /// <summary>
    /// Helper method to convert named parameters to positional placeholders
    /// </summary>
    /// <param name="paramNames">ordered list (since order is important) of param names without "@"</param>
    private string convertNamedToPositional(string sql, out List<string> paramNames)
    {
        //logger(LogLevel.INFO, "SQL IN:", sql);

        // Extract all named parameters from sql query in order
        paramNames = [];
        foreach (Match match in Regex.Matches(sql, @"@(\w+)"))
        {
            paramNames.Add(match.Groups[1].Value);
        }

        // Replace named parameters with "?" in a single pass
        sql = Regex.Replace(sql, @"@(\w+)", "?");

        //logger(LogLevel.INFO, "SQL OUT:", sql);
        return sql;
    }

    // like query(), but exectute without results (so db reader will be closed), return number of rows affected.
    // if is_get_identity=true - return last inserted id
    public virtual int exec(string sql, FwDict? @params = null, bool is_get_identity = false)
    {
        connect();

        @params ??= [];
        expandParams(ref sql, ref @params);

        logQueryAndParams(sql, @params);

        last_sql = sql;
        SQL_QUERY_CTR += 1;

        int result;
        if (dbtype == DBTYPE_SQLSRV)
        {
            if (is_get_identity)
            {
                //TODO test with OLE
                sql += ";SELECT SCOPE_IDENTITY()";
            }
            using var dbcomm = new SqlCommand(sql, (SqlConnection)conn!)
            {
                CommandTimeout = sql_command_timeout
            };
            foreach (string p in @params.Keys)
                addSqlServerParameter(dbcomm, p, @params[p]);

            if (tran != null)
                dbcomm.Transaction = (SqlTransaction)tran;

            if (is_get_identity)
                result = dbcomm.ExecuteScalar().toInt();
            else
                result = dbcomm.ExecuteNonQuery();
        }
        else if (dbtype == DBTYPE_OLE && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var sql1 = convertNamedToPositional(sql, out List<string> paramNames);
            //logger(LogLevel.INFO, "DB:", db_name, " ", sql1);
            using var dbcomm = new OleDbCommand(sql1, (OleDbConnection)conn!)
            {
                CommandTimeout = sql_command_timeout
            };
            foreach (string p in paramNames)
            {
                // p name is without "@", but @params may or may not contain "@" prefix
                var pvalue = @params.TryGetValue(p, out object? value) ? value : @params["@" + p];
                //logger(LogLevel.INFO, "DB:", db_name, " ", "param: ", p, " = ", pvalue);
                dbcomm.Parameters.AddWithValue("?", normalizeParamValue(p, pvalue));
            }

            if (tran != null)
                dbcomm.Transaction = (OleDbTransaction)tran;

            result = dbcomm.ExecuteNonQuery();
        }
#if isMySQL
        else if (dbtype == DBTYPE_MYSQL)
        {
            using var dbcomm = new MySqlCommand(sql, (MySqlConnection)conn!)
            {
                CommandTimeout = sql_command_timeout
            };
            foreach (string p in @params.Keys)
                dbcomm.Parameters.AddWithValue(p, normalizeParamValue(p, @params[p]));

            if (tran != null)
                dbcomm.Transaction = (MySqlTransaction)tran;

            result = dbcomm.ExecuteNonQuery();

            if (is_get_identity)
                result = (int)dbcomm.LastInsertedId; //TODO change result type to long
        }
#endif
#if isSQLite
        else if (dbtype == DBTYPE_SQLITE)
        {
            using var dbcomm = new SqliteCommand(sql, (SqliteConnection)conn!)
            {
                CommandTimeout = sql_command_timeout
            };
            foreach (string p in @params.Keys)
                dbcomm.Parameters.AddWithValue(namedParam(p), normalizeParamValue(p, @params[p]) ?? DBNull.Value);

            if (tran != null)
                dbcomm.Transaction = (SqliteTransaction)tran;

            result = dbcomm.ExecuteNonQuery();

            if (is_get_identity)
            {
                dbcomm.Parameters.Clear();
                dbcomm.CommandText = "SELECT last_insert_rowid()";
                result = dbcomm.ExecuteScalar().toInt();
            }
        }
#endif
        else
            throw new ApplicationException("Unsupported DB Type");

        return result;
    }

    /// <summary>
    /// execute multiple sql statements from a single string (like file script)
    /// Important! Use only to execute trusted scripts
    /// </summary>
    /// <param name="is_ignore_errors">if true - if error happened, it's ignored and next statements executed anyway</param>
    /// <returns>number of successfully executed statements</returns>
    public int execMultipleSQL(string sql, bool is_ignore_errors = false)
    {
        var result = 0;

        //extract separate each sql statement
        string[] asql = dbtype == DBTYPE_SQLSRV ? DB.splitMultiSQLForSqlServer(sql) : DB.splitMultiSQL(sql);
        foreach (string sqlone1 in asql)
        {
            var sqlone = sqlone1.Trim();
            if (sqlone.Length > 0)
            {
                if (is_ignore_errors)
                {
                    try
                    {
                        exec(sqlone);
                        result += 1;
                    }
                    catch (Exception ex)
                    {
                        logger(LogLevel.WARN, ex.Message);
                    }
                }
                else
                {
                    exec(sqlone);
                    result += 1;
                }
            }
        }
        return result;
    }

    //read row values as a strings
    protected DBRow readRow(DbDataReader dbread)
    {
        if (!dbread.HasRows)
            return []; //if no rows - return empty row

        var meta = getReaderMeta(dbread);

        DBRow result = new(meta.FieldCount); //pre-allocate capacity
        for (int i = 0; i < meta.FieldCount; i++)
        {
            if (meta.IsSkip[i])
                continue;

            string value;
            if (dbread.IsDBNull(i))
                value = "";
            else if (meta.IsDateTime[i])
            {
                var dt = dbread.GetDateTime(i);
                if (meta.IsDateOnly[i])
                {
                    value = dt.ToString("yyyy-MM-dd", System.Globalization.DateTimeFormatInfo.InvariantInfo);
                }
                else
                {
                    dt = normalizeReadDateTime(dt, meta.IsDateOnly[i], meta.IsUtcField[i]);
                    value = dt.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.DateTimeFormatInfo.InvariantInfo);
                }
            }
            else if (meta.IsDateTimeOffset[i])
            {
                var dt = readDateTimeOffset(dbread, i).UtcDateTime;
                value = dt.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.DateTimeFormatInfo.InvariantInfo);
            }
            else if (meta.IsString[i])
                value = dbread.GetString(i) ?? "";
            else
                value = dbread.GetValue(i)?.ToString() ?? "";

            result.Add(meta.Names[i], value);
        }
        return result;
    }

    /// <summary>
    /// Materializes the current data-reader row into a typed DTO.
    /// </summary>
    /// <remarks>
    /// Single-row query helpers decide whether a record exists before calling this method, so this materializer
    /// only represents an actual row and does not encode the not-found state.
    /// </remarks>
    /// <typeparam name="T">DTO type with writable properties matching returned column names or <see cref="DBNameAttribute"/> aliases.</typeparam>
    /// <param name="dbread">Open data reader positioned on the row to materialize.</param>
    /// <returns>A populated DTO instance for the current data-reader row.</returns>
    protected T readRow<T>(DbDataReader dbread) where T : new()
    {
        T result = new();
        var meta = getReaderMeta(dbread);
        var props = FwExtensions.getWritableProperties<T>();
        for (int i = 0; i < meta.FieldCount; i++)
        {
            if (meta.IsSkip[i]) continue;

            object? value;
            if (dbread.IsDBNull(i))
                value = null;
            else if (meta.IsDateTime[i])
            {
                // keep DateTime value type to avoid boxing to string
                value = normalizeReadDateTime(dbread.GetDateTime(i), meta.IsDateOnly[i], meta.IsUtcField[i]);
            }
            else if (meta.IsDateTimeOffset[i])
            {
                value = readDateTimeOffset(dbread, i);
            }
            else if (meta.IsString[i])
                value = dbread.GetString(i);
            else
                value = dbread.GetValue(i);

            result.setPropertyValue(props, meta.Names[i], value);
        }
        return result;
    }

    /// <summary>
    /// Reads the first row from a helper-built table query.
    /// </summary>
    public virtual DBRow row(string table, FwDict where, string order_by = "")
    {
        var qp = buildSelect(table, where, order_by, limit: 1);
        return rowp(qp.sql, qp.@params);
    }

    /// <summary>
    /// Reads the first matching row from a table query into a typed DTO.
    /// </summary>
    /// <typeparam name="T">DTO type with writable properties matching selected column names or <see cref="DBNameAttribute"/> aliases.</typeparam>
    /// <param name="table">Database table name to query.</param>
    /// <param name="where">Column filters used to build the query.</param>
    /// <param name="order_by">Optional SQL order clause used before the first row is selected.</param>
    /// <returns>A populated DTO when a record exists; otherwise, <see langword="null"/>.</returns>
    public virtual T? row<T>(string table, FwDict where, string order_by = "") where T : class, new()
    {
        var qp = buildSelect(table, where, order_by, limit: 1);
        return rowp<T>(qp.sql, qp.@params);
    }

    /// <summary>
    /// Reads the first row from a parameterized SQL query.
    /// </summary>
    public virtual DBRow rowp(string sql, FwDict? @params = null)
    {
        DbDataReader dbread = query(sql, @params);
        var hasRow = dbread.Read();
        var result = hasRow ? readRow(dbread) : [];
        closeQuery(dbread);
        return result;
    }

    /// <summary>
    /// Reads the first row from a parameterized SQL query into a typed DTO.
    /// </summary>
    /// <typeparam name="T">DTO type with writable properties matching selected column names or <see cref="DBNameAttribute"/> aliases.</typeparam>
    /// <param name="sql">SQL query expected to return zero or more rows.</param>
    /// <param name="params">Optional query parameters keyed by parameter name.</param>
    /// <returns>A populated DTO when the query returns a record; otherwise, <see langword="null"/>.</returns>
    public virtual T? rowp<T>(string sql, FwDict? @params = null) where T : class, new()
    {
        DbDataReader dbread = query(sql, @params);
        var hasRow = dbread.Read();
        var result = hasRow ? readRow<T>(dbread) : null;
        closeQuery(dbread);
        return result;
    }

    /// <summary>
    /// Materializes rows from a data reader and optionally stops after a caller-defined maximum.
    /// </summary>
    /// <param name="dbread">Open reader positioned before the first row.</param>
    /// <param name="limit">Maximum rows to materialize; -1 means no explicit cap.</param>
    /// <returns>Database rows converted through the normal DB value conversion path.</returns>
    public DBList readArray(DbDataReader dbread, int limit = -1)
    {
        DBList result = new(DBList.DEFAULT_CAPACITY); //pre-allocate capacity

        while (dbread.Read())
        {
            result.Add(readRow(dbread));
            if (limit > -1 && result.Count >= limit)
                break;
        }

        closeQuery(dbread);
        return result;
    }

    public List<T> readArray<T>(DbDataReader dbread) where T : new()
    {
        List<T> result = new(DBList.DEFAULT_CAPACITY); //pre-allocate capacity

        while (dbread.Read())
            result.Add(readRow<T>(dbread));

        closeQuery(dbread);
        return result;
    }

    /// <summary>
    /// Reads all rows from a parameterized SQL query.
    /// </summary>
    public virtual DBList arrayp(string sql, FwDict? @params = null)
    {
        DbDataReader dbread = query(sql, @params);
        return readArray(dbread);
    }

    /// <summary>
    /// Reads rows from a parameterized query and stops materializing after a caller-defined maximum.
    /// </summary>
    /// <param name="limit">Maximum rows to materialize; -1 means no explicit cap. Use for user-authored read-only queries where SQL-level limiting is not portable.</param>
    public virtual DBList arrayp(string sql, FwDict? @params, int limit)
    {
        DbDataReader dbread = query(sql, @params);
        return readArray(dbread, limit);
    }

    /// <summary>
    /// Reads typed rows from a parameterized SQL query.
    /// </summary>
    public virtual List<T> arrayp<T>(string sql, FwDict? @params = null) where T : new()
    {
        DbDataReader dbread = query(sql, @params);
        return readArray<T>(dbread);
    }

    protected string buildSelectFields(ICollection? aselect_fields = null)
    {
        string result = "*";
        if (aselect_fields != null)
        {
            StrList quoted = new(aselect_fields.Count);
            if (aselect_fields is FwList)
            {
                // Separate rows allow one column to appear under several aliases.
                foreach (FwDict asf in aselect_fields)
                {
                    var field = asf["field"].toStr();
                    var alias = asf["alias"].toStr();
                    if (field.Length == 0)
                        continue;

                    if (alias.Length == 0)
                        alias = field;

                    quoted.Add(this.qid(field) + " as " + this.qid(alias));
                }
            }
            else if (aselect_fields is IDictionary dict)
            {
                foreach (DictionaryEntry entry in dict)
                {
                    var field = entry.Key.toStr();
                    var alias = entry.Value.toStr();
                    if (field.Length == 0)
                        continue;

                    if (alias.Length == 0)
                        alias = field;

                    quoted.Add(this.qid(field) + " as " + this.qid(alias));// field as alias
                }
            }
            else
            {
                foreach (var fieldObj in aselect_fields)
                {
                    var field = fieldObj.toStr();
                    if (field.Length == 0)
                        continue;

                    quoted.Add(this.qid(field));
                }
            }
            result = quoted.Count > 0 ? string.Join(", ", quoted.ToArray()) : "*";
        }
        return result;
    }

    /// <summary>
    /// Validates paging arguments before SQL is generated so provider-specific failures do not leak to callers.
    /// </summary>
    /// <param name="order_by">ORDER BY clause body supplied by the caller, without the `ORDER BY` keyword.</param>
    /// <param name="offset">Number of rows to skip before returning results.</param>
    /// <param name="limit">Maximum number of rows to return, or -1 for no limit.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="offset"/> or <paramref name="limit"/> is outside the supported range.</exception>
    /// <exception cref="ArgumentException">Thrown when offset paging lacks a portable limit or deterministic order.</exception>
    private static void validatePaging(string order_by, int offset, int limit)
    {
        if (offset < 0)
            throw new ArgumentOutOfRangeException(nameof(offset), "Offset must be greater than or equal to 0.");

        if (limit < -1)
            throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be -1 or greater.");

        if (offset > 0 && limit < 0)
            throw new ArgumentException("Offset paging requires a limit.", nameof(limit));

        if (offset > 0 && string.IsNullOrWhiteSpace(order_by))
            throw new ArgumentException("Offset paging requires an order_by value.", nameof(order_by));
    }

    /// <summary>
    /// Returns whether the provider needs an over-fetch plus in-memory trim to emulate offset paging.
    /// </summary>
    /// <param name="offset">Number of rows to skip before returning results.</param>
    /// <param name="limit">Maximum number of rows to return.</param>
    /// <returns><c>true</c> when the SQL should fetch <c>offset + limit</c> rows and trim locally.</returns>
    private bool isClientOffsetPaging(int offset, int limit)
    {
        return offset > 0 && limit > -1 && offset_method == "TOP";
    }

    /// <summary>
    /// Trims rows for providers that emulate offset paging by over-fetching with TOP.
    /// </summary>
    /// <param name="rows">Rows fetched from the provider.</param>
    /// <param name="offset">Number of rows to skip before returning results.</param>
    /// <param name="limit">Maximum number of rows to return.</param>
    /// <returns>A DBList containing the requested page.</returns>
    private DBList trimClientOffset(DBList rows, int offset, int limit)
    {
        if (!isClientOffsetPaging(offset, limit))
            return rows;

        if (offset >= rows.Count)
            return [];

        return new DBList(rows.GetRange(offset, Math.Min(limit, rows.Count - offset)));
    }

    /// <summary>
    /// Trims typed rows for providers that emulate offset paging by over-fetching with TOP.
    /// </summary>
    /// <typeparam name="T">Typed DTO row returned by the DB reader.</typeparam>
    /// <param name="rows">Rows fetched from the provider.</param>
    /// <param name="offset">Number of rows to skip before returning results.</param>
    /// <param name="limit">Maximum number of rows to return.</param>
    /// <returns>A typed list containing the requested page.</returns>
    private List<T> trimClientOffset<T>(List<T> rows, int offset, int limit)
    {
        if (!isClientOffsetPaging(offset, limit))
            return rows;

        if (offset >= rows.Count)
            return [];

        return rows.GetRange(offset, Math.Min(limit, rows.Count - offset));
    }

    /// <summary>
    /// Reads rows from a helper-built table query with optional field alias mapping and provider-aware paging.
    /// </summary>
    /// <param name="table">table name</param>
    /// <param name="where">where conditions</param>
    /// <param name="order_by">Trusted sort expression without ORDER BY. Quote identifiers with
    /// <see cref="qid"/> when needed. Use a stable order for paging.</param>
    /// <param name="aselect_fields">Column names, an <see cref="IDictionary"/> mapping columns to aliases,
    /// or an <see cref="FwList"/> of <c>field</c> and <c>alias</c> pairs. Omit to select all columns.</param>
    /// <param name="offset">optional number of ordered rows to skip before returning results</param>
    /// <param name="limit">optional maximum number of rows to return, or -1 for no limit</param>
    /// <example><code><![CDATA[
    /// var columns = new FwList
    /// {
    ///     DB.h("field", "iname", "alias", "label"),
    ///     DB.h("field", "iname", "alias", "title")
    /// };
    /// var users = db.array("users", DB.h("id", 123), aselect_fields: columns);
    /// // SELECT iname AS label, iname AS title FROM users WHERE id = @id
    /// ]]></code></example>
    public virtual DBList array(string table, FwDict where, string order_by = "", ICollection? aselect_fields = null, int offset = 0, int limit = -1)
    {
        validatePaging(order_by, offset, limit);
        if (limit == 0)
            return [];

        var qp = buildSelect(table, where, order_by, offset, limit, buildSelectFields(aselect_fields));
        return trimClientOffset(arrayp(qp.sql, qp.@params), offset, limit);
    }

    /// <summary>
    /// Returns typed rows from a helper-built table query with optional provider-aware paging.
    /// </summary>
    /// <typeparam name="T">DTO type with writable properties matching selected column names or <see cref="DBNameAttribute"/> aliases.</typeparam>
    /// <param name="table">table name</param>
    /// <param name="where">where conditions</param>
    /// <param name="order_by">optional order by, MUST BE QUOTED</param>
    /// <param name="aselect_fields">optional select fields array or alias map; when omitted, all fields are returned</param>
    /// <param name="offset">optional number of ordered rows to skip before returning results</param>
    /// <param name="limit">optional maximum number of rows to return, or -1 for no limit</param>
    /// <returns>Typed DTO rows matching the query and paging constraints.</returns>
    public virtual List<T> array<T>(string table, FwDict where, string order_by = "", ICollection? aselect_fields = null, int offset = 0, int limit = -1) where T : new()
    {
        validatePaging(order_by, offset, limit);
        if (limit == 0)
            return [];

        var qp = buildSelect(table, where, order_by, offset, limit, buildSelectFields(aselect_fields));
        return trimClientOffset(arrayp<T>(qp.sql, qp.@params), offset, limit);
    }

    /// <summary>
    /// Executes a caller-built SELECT statement with provider-aware paging; SQL fragments must already be quoted.
    /// </summary>
    public DBList selectRaw(string fields, string from, string where, FwDict where_params, string orderby, int offset = 0, int limit = -1)
    {
        validatePaging(orderby, offset, limit);
        if (limit == 0)
            return [];

        var sql = "SELECT " + fields + " FROM " + from + " WHERE " + where;
        if (orderby.Length > 0)
            sql += " ORDER BY " + orderby;

        if (limit > -1)
        {
            if (isClientOffsetPaging(offset, limit))
                sql = this.limit(sql, checked(offset + limit));
            else
                sql = this.limit(sql, limit, offset);
        }
        return trimClientOffset(this.arrayp(sql, where_params), offset, limit);
    }

    public List<string> readCol(DbDataReader dbread)
    {
        List<string> result = new(DBList.DEFAULT_CAPACITY);
        while (dbread.Read())
            result.Add(dbread[0]?.ToString() ?? "");

        closeQuery(dbread);
        return result;
    }

    /// <summary>
    /// Reads the first column from a parameterized query.
    /// </summary>
    public virtual List<string> colp(string sql, FwDict? @params = null)
    {
        DbDataReader dbread = query(sql, @params);
        return readCol(dbread);
    }

    /// <summary>
    /// Reads one column from a helper-built table query, defaulting to the first selected field.
    /// </summary>
    /// <param name="table">table name</param>
    /// <param name="where">where conditions</param>
    /// <param name="field_name">optional field name, if empty - first field returned</param>
    /// <param name="order_by">optional order by (MUST be quoted)</param>
    /// <param name="limit">optional limit, if -1 - no limit applied</param>
    public virtual List<string> col(string table, FwDict where, string field_name, string order_by = "", int limit = -1)
    {
        field_name ??= "";

        if (string.IsNullOrEmpty(field_name))
            field_name = "*";
        else
            field_name = qid(field_name);
        var qp = buildSelect(table, where, order_by, limit: limit, select_fields: field_name);
        return colp(qp.sql, qp.@params);
    }

    public object? readValue(DbDataReader dbread)
    {
        object? result = null;

        while (dbread.Read())
        {
            result = dbread[0]; //read first
            break; // just return first row
        }

        if (result is DateTime dt)
        {
            var isDateOnly = false;
            var isUtcField = false;
            try
            {
                var typeName = dbread.GetDataTypeName(0);
                isDateOnly = string.Equals(typeName, "date", StringComparison.OrdinalIgnoreCase);
                isUtcField = isUtcFieldName(dbread.GetName(0));
            }
            catch
            {
                // ignore metadata errors and fall back to datetime conversion
            }

            result = normalizeReadDateTime(dt, isDateOnly, isUtcField);
        }
        else if (result is DateTimeOffset dto)
        {
            result = dto.UtcDateTime;
        }

        closeQuery(dbread);
        return result;
    }

    // return just first value from column
    public virtual object? valuep(string sql, FwDict? @params = null)
    {
        DbDataReader dbread = query(sql, @params);
        return readValue(dbread);
    }

    /// <summary>
    /// Returns the first column of the first matching row, or null when there is no row.
    /// Omit the field to select all columns and read the first. Pass a trusted field or aggregate.
    /// </summary>
    /// <example><code><![CDATA[
    /// var active = DB.h("status", FwModel.STATUS_ACTIVE);
    /// var name = db.value("users", DB.h("id", 1), "iname");
    /// bool any = db.value("users", active, "1").toBool();
    /// int count = db.value("users", active, "count(*)").toInt();
    /// int lastId = db.value("users", active, "MAX(id)").toInt();
    /// ]]></code></example>
    public virtual object? value(string table, FwDict where, string field_name = "", string order_by = "")
    {
        field_name ??= "";

        if (string.IsNullOrEmpty(field_name))
            field_name = "*";
        else if (field_name.ToLower() == "count(*)" || field_name == "1")
        {
            //special case for count(*) and exists queries
        }
        else
        {
            // if special functions like MAX(id), AVG(price) - extract function and field name and quote field name
            var match = Regex.Match(field_name, @"^(\w+)\((\w+)\)$", RegexOptions.Compiled);
            if (match.Success)
                field_name = match.Groups[1].Value + "(" + qid(match.Groups[2].Value) + ")";
            else
                field_name = qid(field_name);
        }
        var qp = buildSelect(table, where, order_by, select_fields: field_name);
        return valuep(qp.sql, qp.@params);
    }

    // string will be Left(RTrim(str),length)
    public string left(string str, int length)
    {
        if (string.IsNullOrEmpty(str)) return "";
        str = str.TrimStart();
        str = str.Length > length ? str[..length] : str;
        return str;
    }

    // These helpers produce SQL text. Prefer opIN for parameterized filters.
    // db.insql("a,b")                -> IN ('a', 'b')
    // db.insql(new[] { 1, 2 })       -> IN (1, 2)
    // db.insql(Array.Empty<int>())   -> IN (NULL)
    public string insql(string parameters)
    {
        return insql(parameters.Split(","));
    }
    public string insql(IList? parameters)
    {
        if (parameters == null || parameters.Count == 0)
            return " IN (NULL)";

        bool isIntList = parameters is IList<int>;

        string[] result = new string[parameters.Count];
        for (int i = 0; i < parameters.Count; i++)
        {
            var value = parameters[i];
            result[i] = (isIntList || value is int) ? value?.ToString() ?? "0" : q(value);
        }

        StringBuilder sb = new();
        sb.Append(" IN (");
        sb.Append(string.Join(", ", result));
        sb.Append(')');

        return sb.ToString();
    }

    // Coerces each entry to an integer. db.insqli("1,2") produces IN (1, 2).
    public string insqli(string parameters)
    {
        return insqli(parameters.Split(","));
    }

    public string insqli(IList? parameters)
    {
        if (parameters == null || parameters.Count == 0)
            return " IN (NULL)";

        string[] result = new string[parameters.Count];
        for (int i = 0; i < parameters.Count; i++)
            result[i] = this.qi(parameters[i]).ToString();

        StringBuilder sb = new();
        sb.Append(" IN (");
        sb.Append(string.Join(", ", result));
        sb.Append(')');

        return sb.ToString();
    }

    /// <summary>
    /// Quote identifier method
    /// Uses this.quotes string which can be "[]", "\"", or "`"
    ///  Example usage:
    ///    table => [table], "table", `table`
    ///    schema.table => [schema].[table], "schema"."table", `schema`.`table`
    /// </summary>
    /// <param name="is_force">if false - quoting won't be applied if there are only alphanumeric chars</param>
    public string qid(string str, bool is_force = true)
    {
        str ??= "";

        //if not forced - check if quoting required
        if (!is_force && !Regex.IsMatch(str, @"\W"))
            return str;

        // Ensure quotes are set
        if (string.IsNullOrEmpty(this.quotes))
        {
            throw new InvalidOperationException("Quote characters are not set.");
        }

        string startQuote;
        string endQuote;

        // Determine start and end quote characters
        if (this.quotes.Length == 2)
        {
            startQuote = this.quotes[0].ToString();
            endQuote = this.quotes[1].ToString();
        }
        else
        {
            startQuote = endQuote = this.quotes;
        }

        // Split identifier into parts if schema is included
        string[] parts = str.Split('.');

        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];

            // Remove any existing quote characters from the part
            part = part.Replace(startQuote, "").Replace(endQuote, "");

            // Wrap the part with quote characters
            parts[i] = $"{startQuote}{part}{endQuote}";
        }

        // Join the parts back together with '.'
        return string.Join(".", parts);
    }

    /// <summary>
    /// Builds a provider-specific SQL expression that converts a value to nullable-safe text.
    /// </summary>
    /// <param name="expr">SQL expression or column reference to convert.</param>
    /// <returns>A SQL expression returning text, with database nulls converted to an empty string.</returns>
    public string sqlTextExpr(string expr)
    {
        return dbtype switch
        {
            DBTYPE_SQLITE => $"COALESCE(CAST({expr} AS TEXT), '')",
            DBTYPE_MYSQL => $"IFNULL(CAST({expr} AS CHAR), '')",
            DBTYPE_OLE => $"IIF(ISNULL({expr}), '', CSTR({expr}))",
            _ => $"ISNULL(CAST({expr} as NVARCHAR(255)), '')",
        };
    }

    /// <summary>
    /// Builds a provider-specific SQL expression that converts a value for numeric comparison.
    /// </summary>
    /// <param name="expr">SQL expression or column reference to convert.</param>
    /// <returns>A SQL expression suitable for numeric filtering in list searches.</returns>
    public string sqlNumberExpr(string expr)
    {
        var sqliteText = $"TRIM(CAST({expr} AS TEXT))";
        var sqliteDotCount = $"(LENGTH({sqliteText})-LENGTH(REPLACE({sqliteText}, '.', '')))";
        return dbtype switch
        {
            DBTYPE_SQLITE => $"CASE WHEN {sqliteText}<>'' AND {sqliteText} GLOB '*[0-9]*' AND {sqliteText} NOT GLOB '*[^0-9.+-]*' AND INSTR(SUBSTR({sqliteText}, 2), '+')=0 AND INSTR(SUBSTR({sqliteText}, 2), '-')=0 AND {sqliteDotCount}<=1 THEN CAST({expr} AS REAL) ELSE NULL END",
            DBTYPE_MYSQL => $"CAST({expr} AS DECIMAL(18,1))",
            DBTYPE_OLE => $"CDbl({expr})",
            _ => $"TRY_CONVERT(DECIMAL(18,1),CAST({expr} as NVARCHAR))",
        };
    }

    /// <summary>
    /// Builds a provider-specific SQL expression that extracts the date portion of a value.
    /// </summary>
    /// <param name="expr">SQL expression or column reference containing a date or datetime value.</param>
    /// <returns>A SQL expression that can be used for provider-neutral date filtering or grouping.</returns>
    public string sqlDateExpr(string expr)
    {
        return dbtype switch
        {
            DBTYPE_SQLITE => $"date({expr})",
            DBTYPE_MYSQL => $"DATE({expr})",
            DBTYPE_OLE => $"DateValue({expr})",
            _ => $"TRY_CONVERT(DATE, {expr})",
        };
    }

    /// <summary>
    /// Builds a provider-specific SQL expression that concatenates text expressions.
    /// </summary>
    /// <param name="expressions">SQL expressions or quoted literals to concatenate in order.</param>
    /// <returns>A SQL expression that concatenates all parts while treating nulls as empty text.</returns>
    public string sqlConcat(params string[] expressions)
    {
        if (expressions.Length == 0)
            return "''";

        if (dbtype == DBTYPE_SQLITE)
            return string.Join(" || ", expressions.Select(sqlTextExpr));

        if (dbtype == DBTYPE_OLE)
            return string.Join(" & ", expressions.Select(sqlTextExpr));

        if (dbtype == DBTYPE_MYSQL)
            return "CONCAT(" + string.Join(", ", expressions.Select(sqlTextExpr)) + ")";

        return "CONCAT(" + string.Join(", ", expressions) + ")";
    }


    [Obsolete("use qid() instead")]
    public string q_ident(string str)
    {
        str ??= "";

        str = str.Replace("[", "");
        str = str.Replace("]", "");
        return "[" + str + "]";
    }

    public string q(object? str, int length = 0)
    {
        return q(str.toStr(), length);
    }

    // if length defined - string will be Left(Trim(str),length) before quoted
    public string q(string? str, int length = 0)
    {
        str ??= "";

        if (length > 0)
            str = this.left(str, length);
        return "'" + str.Replace("'", "''") + "'";
    }

    // simple just replace quotes, don't add start/end single quote - for example, for use with LIKE
    public string qq(string? str)
    {
        str ??= "";

        return str.Replace("'", "''");
    }

    // simple quote as Integer Value
    public int qi(object? str)
    {
        return str.toInt();
    }

    // simple quote as Float Value
    public double qf(object? str)
    {
        return str.toFloat();
    }

    // simple quote as Decimal Value
    public decimal qdec(object? str)
    {
        return str.toDecimal();
    }

    // value to Date (or null if value is not a date)
    public DateTime? qd(object value)
    {
        DateTime? result = null;
        if (value != null)
            if (value is DateTime dt)
                result = dt;
            else if (value is DateTimeOffset dto)
                result = dto.UtcDateTime;
            else
                if (DateTime.TryParse(value.ToString(), out DateTime tmpdate))
                    result = tmpdate;

        return result;
    }

    /// <summary>
    /// Converts a value to <see cref="DateTimeOffset"/> for offset-aware database fields.
    /// </summary>
    /// <param name="value">Date/time value, string, or offset-aware value.</param>
    /// <returns>A parsed offset-aware value, or <c>null</c> when conversion fails.</returns>
    public DateTimeOffset? qdto(object value)
    {
        if (value is DateTimeOffset dto)
            return dto;

        if (value is DateTime dt)
            return new DateTimeOffset(asUtcDateTime(dt));

        if (DateTimeOffset.TryParse(value?.ToString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed))
            return parsed;

        return null;
    }

    /// <summary>
    /// Adds provider-specific TOP, LIMIT, or OFFSET/FETCH paging to a SELECT statement.
    /// </summary>
    /// <param name="sql">simple statement starting with SELECT; SQL Server offset paging requires an ORDER BY clause</param>
    /// <param name="limit">maximum number of rows to return</param>
    /// <param name="offset">optional number of rows to skip before returning results</param>
    public string limit(string sql, int limit, int offset = 0)
    {
        string result;

        if (limit < 0)
            throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be greater than or equal to 0.");

        if (offset < 0)
            throw new ArgumentOutOfRangeException(nameof(offset), "Offset must be greater than or equal to 0.");

        if (offset > 0)
        {
            if (offset_method == "FETCH NEXT")
            {
                if (!Regex.IsMatch(sql, @"\border\s+by\b", RegexOptions.IgnoreCase))
                    throw new ArgumentException("SQL Server offset paging requires SQL with ORDER BY.", nameof(sql));

                result = sql + " OFFSET " + offset + " ROWS FETCH NEXT " + limit + " ROWS ONLY";
            }
            else if (offset_method == "LIMIT")
                result = sql + " LIMIT " + offset + ", " + limit;
            else if (offset_method == "TOP")
                throw new NotSupportedException("Offset paging is not supported by limit() for TOP-based providers. Use array() or selectRaw() so the over-fetched rows can be trimmed.");
            else
                throw new ApplicationException("Unsupported db type");
        }
        else if (limit_method == "FETCH")
            result = sql + " FETCH FIRST " + limit + " ROWS ONLY";
        else if (limit_method == "LIMIT")
            result = sql + " LIMIT " + limit;
        else
            result = Regex.Replace(sql, @"^\s*(select)\s", @"$1 TOP " + limit + " ", RegexOptions.IgnoreCase);

        return result;
    }

    /// <summary>
    /// Returns the provider-specific SQL expression for current database time.
    /// </summary>
    public string sqlNOW()
    {
        return sql_now;
    }

    /// <summary>
    /// fetch current database time
    /// </summary>
    public DateTime Now()
    {
        var val = valuep($"SELECT {sqlNOW()}");
        if (val is DateTime dt)
            return dt;

        return DateTime.UtcNow;
    }

    /// <summary>
    /// prepare query and parameters - parameters will be converted to types appropriate for the related fields
    /// </summary>
    /// <param name="join_type">"where"(default), "update"(for SET), "insert"(for VALUES)</param>
    /// <param name="suffix">optional suffix to append to each param name</param>
    public DBQueryAndParams prepareParams(string table, IDictionary fields, string join_type = "where", string suffix = "")
    {
        connect();
        loadTableSchema(table);
        if (!schema.ContainsKey(table))
            throw new ApplicationException("table [" + table + "] does not defined in FW.config(\"schema\")");

        if (fields.Count == 0)
            return new DBQueryAndParams()
            {
                sql = "",
                @params = []
            };

        var is_for_insert = (join_type == "insert");
        var is_for_where = (join_type == "where"); // if for where "IS NULL" will be used instead "=NULL"

        var join_delimiter = is_for_where ? " AND " : ",";

        StrList fields_list = new(fields.Keys.Count);
        List<string> params_sqls = [];

        FwDict @params = new(fields.Keys.Count);
        var reW = new Regex(@"\W"); //pre-compile regex
        FwList? sql_server_schema = null;

        foreach (string fname in fields.Keys)
        {
            var fieldValue = fields[fname] ?? DBNull.Value;
            var dbop = field2Op(table, fname, fieldValue, is_for_where);
            // Keep original field metadata with generated params for _utc/datetimeoffset decisions.
            var fieldType = "";
            var fieldNameLc = fname.ToLowerInvariant();
            if (schema.TryGetValue(table, out var schemaTable) && schemaTable.TryGetValue(fieldNameLc, out object? schemaValue))
                fieldType = schemaValue.toStr();

            if (dbtype == DBTYPE_SQLSRV && fieldType == "datetime" && dbop.is_value)
            {
                sql_server_schema ??= loadTableSchemaFull(table);
                if (sql_server_schema.Any(column => column["fw_subtype"].toStr() == "datetime2"
                    && column["name"].toStr().Equals(fname, StringComparison.OrdinalIgnoreCase)))
                    fieldType = "datetime2";
            }

            var delim = $" {dbop.opstr} ";
            var param_name = reW.Replace(fname, "_") + suffix; // replace any non-alphanum in param names and add suffix

            // for insert VALUES it will be form @p1,@p2,... i.e. without field names
            // for update/where we need it in form like "field="
            string sql = is_for_insert ? "" : fname + delim;

            if (dbop.is_value)
            {
                // if we have value - add it to params
                if (dbop.op == DBOps.BETWEEN)
                {
                    // special case for between
                    if (dbop.value is IList list && list.Count >= 2)
                    {
                        @params[param_name + "_1"] = paramValue(fname, fieldType, list[0]);
                        @params[param_name + "_2"] = paramValue(fname, fieldType, list[1]);
                    }
                    else
                    {
                        @params[param_name + "_1"] = paramValue(fname, fieldType, DBNull.Value);
                        @params[param_name + "_2"] = paramValue(fname, fieldType, DBNull.Value);
                    }
                    // BETWEEN @p1 AND @p2
                    sql += $"@{param_name}_1 AND @{param_name}_2";
                }
                else if (dbop.op == DBOps.IN || dbop.op == DBOps.NOTIN)
                {
                    List<string> sql_params = [];
                    if (dbop.value is IList list)
                    {
                        var i = 1;
                        foreach (var pvalue in list)
                        {
                            @params[param_name + "_" + i] = paramValue(fname, fieldType, pvalue);
                            sql_params.Add("@" + param_name + "_" + i);
                            i += 1;
                        }
                    }
                    // [NOT] IN (@p1,@p2,@p3...)
                    sql += "(" + (sql_params.Count > 0 ? string.Join(",", sql_params) : "NULL") + ")";
                }
                else
                {
                    if (dbop.value == DB.NOW)
                    {
                        // DB.NOW uses field semantics: DB-local by default, UTC for _utc, offset-aware for SQL Server datetimeoffset.
                        var isUtcField = isUtcFieldName(fname);
                        if (isDateTimeOffsetType(fieldType) && dbtype == DBTYPE_SQLSRV)
                            sql += isUtcField ? "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')" : "SYSDATETIMEOFFSET()";
#if isMySQL
                        else if (isUtcField && dbtype == DBTYPE_MYSQL)
                            sql += "UTC_TIMESTAMP()";
#endif
                        else if (isUtcField && dbtype == DBTYPE_SQLSRV)
                            sql += "SYSUTCDATETIME()";
                        else
                            sql += sqlNOW();
                    }
                    else
                    {
                        @params[param_name] = paramValue(fname, fieldType, dbop.value);
                        sql += "@" + param_name;
                    }
                }
                fields_list.Add(fname); // only if field has a parameter - include in the list
            }
            else
            {
                sql += dbop.sql; //if no value - add operation's raw sql if any
            }
            params_sqls.Add(sql);
        }
        //logger(LogLevel.DEBUG, "fields:", fields);
        //logger(LogLevel.DEBUG, "params:", params_sqls);

        return new DBQueryAndParams()
        {
            fields = fields_list,
            sql = string.Join(join_delimiter, params_sqls),
            @params = @params
        };
    }

    public DBQueryAndParams prepareParams(string table, FwDict fields, string join_type = "where", string suffix = "")
    {
        return prepareParams(table, (IDictionary)fields, join_type, suffix);
    }

    public DBOperation field2Op(string table, string field_name, object field_value_or_op, bool is_for_where = false)
    {
        DBOperation dbop;
        if (field_value_or_op is DBOperation dbop1)
            dbop = dbop1;
        else
        {
            // if it's equal - convert to EQ db operation
            if (is_for_where)
                // for WHERE xxx=NULL should be xxx IS NULL
                dbop = opEQ(field_value_or_op);
            else
                // for update SET xxx=NULL should be as is
                dbop = new DBOperation(DBOps.EQ, field_value_or_op);
        }

        return field2Op(table, field_name, dbop, is_for_where);
    }

    // return DBOperation class with value converted to type appropriate for the db field
    public DBOperation field2Op(string table, string field_name, DBOperation dbop, bool is_for_where = false)
    {
        connect();
        loadTableSchema(table);
        field_name = field_name.ToLower();
        if (!schema.TryGetValue(table, out var schema_table_obj) || schema_table_obj is not FwDict schema_table || !schema_table.TryGetValue(field_name, out object? value))
        {
            //logger(LogLevel.DEBUG, "schema_table:", schema_table);
            throw new ApplicationException("field " + db_name + "." + table + "." + field_name + " does not defined in FW.config(\"schema\") ");
        }

        string field_type = value.toStr();
        //logger(LogLevel.DEBUG, "field2Op IN: ", table, ".", field_name, " ", field_type, " ", dbop.op, " ", dbop.value);

        // db operation
        if (dbop.op == DBOps.IN || dbop.op == DBOps.NOTIN)
        {
            if (dbop.value is not IList list || list.Count == 0)
            {
                dbop.value = new FwList();
            }
            else
            {
                List<object?> result = new(list.Count);
                foreach (var pvalue in list)
                    result.Add(field2typed(field_type, pvalue));
                dbop.value = result;
            }
        }
        else if (dbop.op == DBOps.BETWEEN)
        {
            if (dbop.value is not IList list || list.Count < 2)
            {
                dbop.value = new List<object?>() { field2typed(field_type, DBNull.Value), field2typed(field_type, DBNull.Value) };
            }
            else
            {
                list[0] = field2typed(field_type, list[0]);
                list[1] = field2typed(field_type, list[1]);
            }
        }
        else
        {
            // convert to field's type
            dbop.value = field2typed(field_type, dbop.value);
            if (is_for_where && dbop.value == DBNull.Value)
            {
                // for where if we got null value here for EQ/NOT operation - make it ISNULL/ISNOT NULL
                // (this could happen when comparing int field to empty string)
                if (dbop.op == DBOps.EQ)
                    dbop = opISNULL();
                else if (dbop.op == DBOps.NOT)
                    dbop = opISNOTNULL();
            }
        }

        return dbop;
    }

    public object field2typed(string field_type, object? field_value)
    {
        object result = DBNull.Value;

        //logger(LogLevel.DEBUG, "field2typed IN: ", field_type, " ", field_value);

        // if value set to null or DBNull - assume it's NULL in db
        if (field_value == null || field_value == DBNull.Value)
        {
            //result is DBNull
        }
        else if (field_value == NOW)
        {
            result = field_value; // special case for NOW
        }
        else
        {
            if (Regex.IsMatch(field_type, "int"))
            {
                // if field is numerical and string true/false - convert to 1/0
                if (field_value is string str)
                {
                    if (Regex.IsMatch(str, "true", RegexOptions.IgnoreCase))
                        result = 1;
                    else if (Regex.IsMatch(str, "false", RegexOptions.IgnoreCase))
                        result = 0;
                    else if (string.IsNullOrEmpty(str))
                        // if empty string for numerical field - assume NULL
                        result = DBNull.Value;
                    else
                        result = field_value.toLong();
                }
                else if (field_value is bool)
                    result = field_value.toBool() ? 1 : 0;
                else
                    result = field_value.toLong();
            }
            else if (field_type == "date")
            {
                var dt = this.qd(field_value);
                result = dt?.Date ?? (object)DBNull.Value;
            }
            else if (field_type == "datetime")
            {
                var dt = this.qd(field_value);
                result = dt ?? (object)DBNull.Value;
            }
            else if (field_type == "datetimeoffset")
            {
                var dt = this.qdto(field_value);
                result = dt ?? (object)DBNull.Value;
            }
            else if (field_type == "float")
                result = field_value.toFloat();
            else if (field_type == "decimal")
                result = field_value.toDecimal();
            else
                // string or other unknown value
                result = field_value;
        }
        //logger(LogLevel.DEBUG, "field2typed OUT: ", field_type, " ", field_value);

        return result;
    }

    // The examples below show the parameterized SQL without provider-specific identifier quoting.

    /// <summary>Matches a plain value just like <c>DB.h("status", value)</c>. Null and <see cref="DBNull.Value"/> produce IS NULL.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("status", db.opEQ(FwModel.STATUS_ACTIVE)));
    /// // SELECT * FROM users WHERE status = @status
    /// ]]></code></example>
    public DBOperation opEQ(object value)
    {
        if (value == null || value == DBNull.Value)
            return opISNULL();
        else
            return new DBOperation(DBOps.EQ, value);
    }

    /// <summary>Excludes equal values. In a WHERE clause, <c>opNOT(DBNull.Value)</c> produces IS NOT NULL.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("status", db.opNOT(FwModel.STATUS_DELETED)));
    /// // SELECT * FROM users WHERE status <> @status
    /// ]]></code></example>
    public DBOperation opNOT(object value)
    {
        return new DBOperation(DBOps.NOT, value);
    }

    /// <summary>Matches values at or below the upper bound.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("access_level", db.opLE(Users.ACL_EMPLOYEE)));
    /// // SELECT * FROM users WHERE access_level <= @access_level
    /// ]]></code></example>
    public DBOperation opLE(object value)
    {
        return new DBOperation(DBOps.LE, value);
    }

    /// <summary>Matches values below the upper bound.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("access_level", db.opLT(Users.ACL_EMPLOYEE)));
    /// // SELECT * FROM users WHERE access_level < @access_level
    /// ]]></code></example>
    public DBOperation opLT(object value)
    {
        return new DBOperation(DBOps.LT, value);
    }

    /// <summary>Matches values at or above the lower bound.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("access_level", db.opGE(Users.ACL_EMPLOYEE)));
    /// // SELECT * FROM users WHERE access_level >= @access_level
    /// ]]></code></example>
    public DBOperation opGE(object value)
    {
        return new DBOperation(DBOps.GE, value);
    }

    /// <summary>Matches values above the lower bound.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("access_level", db.opGT(Users.ACL_EMPLOYEE)));
    /// // SELECT * FROM users WHERE access_level > @access_level
    /// ]]></code></example>
    public DBOperation opGT(object value)
    {
        return new DBOperation(DBOps.GT, value);
    }

    /// <summary>Matches database nulls.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("login_time", db.opISNULL()));
    /// // SELECT * FROM users WHERE login_time IS NULL
    /// ]]></code></example>
    public DBOperation opISNULL()
    {
        return new DBOperation(DBOps.ISNULL);
    }

    /// <summary>Matches non-null values.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("login_time", db.opISNOTNULL()));
    /// // SELECT * FROM users WHERE login_time IS NOT NULL
    /// ]]></code></example>
    public DBOperation opISNOTNULL()
    {
        return new DBOperation(DBOps.ISNOTNULL);
    }

    /// <summary>Matches a LIKE pattern. Include wildcards in the supplied value.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("address1", db.opLIKE("%Orlean%")));
    /// // SELECT * FROM users WHERE address1 LIKE @address1
    /// ]]></code></example>
    public DBOperation opLIKE(object value)
    {
        return new DBOperation(DBOps.LIKE, value);
    }

    /// <summary>Excludes values matching a LIKE pattern.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("address1", db.opNOTLIKE("%Orlean%")));
    /// // SELECT * FROM users WHERE address1 NOT LIKE @address1
    /// ]]></code></example>
    public DBOperation opNOTLIKE(object value)
    {
        return new DBOperation(DBOps.NOTLIKE, value);
    }

    /// <summary>Matches any supplied value. Pass individual values or one array or list.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("id", db.opIN(1, 2)));
    /// // SELECT * FROM users WHERE id IN (@id_1, @id_2)
    /// // An array works too.
    /// var ids = new[] { 1, 2 };
    /// var sameRows = db.array("users", DB.h("id", db.opIN(ids)));
    /// ]]></code></example>
    public DBOperation opIN(params object[] args)
    {
        object values;
        if (args.Length == 1)
        {
            var candidate = args[0];
            if (candidate is string)
                values = args;
            else if (candidate is IEnumerable enumerable)
                values = enumerable;
            else
                values = args;
        }
        else
        {
            values = args;
        }
        return new DBOperation(DBOps.IN, values);
    }

    /// <summary>Excludes the supplied values. Pass individual values or one array or list.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("id", db.opNOTIN(1, 2)));
    /// // SELECT * FROM users WHERE id NOT IN (@id_1, @id_2)
    /// // An array works too.
    /// var ids = new[] { 1, 2 };
    /// var sameRows = db.array("users", DB.h("id", db.opNOTIN(ids)));
    /// ]]></code></example>
    public DBOperation opNOTIN(params object[] args)
    {
        object values;
        if (args.Length == 1)
        {
            var candidate = args[0];
            if (candidate is string)
                values = args;
            else if (candidate is IEnumerable enumerable)
                values = enumerable;
            else
                values = args;
        }
        else
        {
            values = args;
        }
        return new DBOperation(DBOps.NOTIN, values);
    }

    /// <summary>Matches values between the two bounds, inclusive.</summary>
    /// <example><code><![CDATA[
    /// var rows = db.array("users", DB.h("access_level", db.opBETWEEN(Users.ACL_MEMBER, Users.ACL_MANAGER)));
    /// // SELECT * FROM users WHERE access_level BETWEEN @access_level_1 AND @access_level_2
    /// ]]></code></example>
    public DBOperation opBETWEEN(object from_value, object to_value)
    {
        return new DBOperation(DBOps.BETWEEN, new object[] { from_value, to_value });
    }

    protected int insertQueryAndParams(DBQueryAndParams qp)
    {
        object? insert_id;

        if (dbtype == DBTYPE_SQLSRV)
            // SELECT SCOPE_IDENTITY() not always return what we need
            insert_id = exec(qp.sql, qp.@params, true);
        else if (dbtype == DBTYPE_OLE)
        {
            exec(qp.sql, qp.@params);
            insert_id = valuep(sql_ole_identity);
        }
        else if (dbtype == DBTYPE_MYSQL)
        {
            insert_id = exec(qp.sql, qp.@params, true);
        }
#if isSQLite
        else if (dbtype == DBTYPE_SQLITE)
        {
            insert_id = exec(qp.sql, qp.@params, true);
        }
#endif
        else
            throw new ApplicationException("Get last insert ID for DB type [" + dbtype + "] not implemented");

        // if table doesn't have identity insert_id would be DBNull
        if (insert_id == DBNull.Value || insert_id == null)
            insert_id = 0;

        return (int)insert_id;
    }

    /// <summary>
    /// Inserts the supplied column values and returns the generated identity, or zero if unavailable.
    /// </summary>
    public virtual int insert(string table, IDictionary fields)
    {
        if (fields.Count < 1)
            return 0;
        var qp = buildInsert(table, fields);

        return insertQueryAndParams(qp);
    }
    public virtual int insert(string table, FwDict fields)
    {
        return insert(table, (IDictionary)fields);
    }

    /// <summary>
    /// Inserts the readable members of a write DTO. Omit identity and computed columns from the DTO.
    /// </summary>
    /// <returns>The generated identity, or zero if unavailable.</returns>
    public virtual int insert<T>(string table, T data)
    {
        if (data == null)
            return 0;

        var qp = buildInsert(table, data.toKeyValue());

        return insertQueryAndParams(qp);
    }

    /// <summary>
    /// Updates records using dictionary fields and where predicates.
    /// </summary>
    /// <param name="fields">Column values keyed by field name.</param>
    /// <param name="where">Where predicates keyed by field name or operator expression.</param>
    public virtual int update(string table, IDictionary fields, IDictionary where)
    {
        var qp = buildUpdate(table, fields, where);
        return exec(qp.sql, qp.@params);
    }
    public virtual int update(string table, FwDict fields, FwDict where)
    {
        var qp = buildUpdate(table, fields, where);
        return exec(qp.sql, qp.@params);
    }

    /// <summary>
    /// Updates records using a typed object converted to column values.
    /// </summary>
    /// <param name="where">Where predicates keyed by field name or operator expression.</param>
    public virtual int update<T>(string table, T data, IDictionary where)
    {
        if (data == null)
            throw new ArgumentNullException(nameof(data));

        var qp = buildUpdate(table, data.toKeyValue(), where);
        return exec(qp.sql, qp.@params);
    }

    /// <summary>
    /// Executes a parameterized update statement through the shared SQL executor.
    /// </summary>
    public int updatep(string sql, FwDict? @params = null)
    {
        return exec(sql, @params);
    }

    /// <summary>
    /// Updates matching rows and inserts the supplied fields if the update affects no rows.
    /// The insert does not copy predicates from <c>where</c>. The two statements are separate.
    /// </summary>
    /// <returns>The update count, including zero after a fallback insert.</returns>
    public int updateOrInsert(string table, IDictionary fields, IDictionary where)
    {
        //try to update first
        var result = update(table, fields, where);
        if (result == 0)
            // if no rows updated - insert
            insert(table, fields);
        return result;
        //single query alternative, but too much params to pass: update_sql + "  IF @@ROWCOUNT = 0 " + insert_sql
    }

    /// <summary>
    /// Deletes records matching the provided predicates; an empty predicate deletes the whole table.
    /// </summary>
    /// <param name="where">Where predicates; empty means delete all records in the table.</param>
    /// <returns>Number of affected rows.</returns>
    public virtual int del(string table, FwDict? where = null)
    {
        where ??= [];
        var qp = buildDelete(table, where);
        return exec(qp.sql, qp.@params);
    }

    /// <summary>
    /// Builds SELECT SQL and parameters from trusted table, where, order, paging, and field fragments.
    /// </summary>
    /// <param name="where">Where predicates keyed by field name or operator expression.</param>
    /// <param name="order_by">Trusted ORDER BY body; SQL identifiers must already be quoted.</param>
    /// <param name="select_fields">Trusted SELECT field list; SQL identifiers must already be quoted.</param>
    protected DBQueryAndParams buildSelect(string table, IDictionary where, string order_by = "", int offset = 0, int limit = -1, string select_fields = "*")
    {
        validatePaging(order_by, offset, limit);

        DBQueryAndParams result = new()
        {
            sql = "SELECT"
        };

        result.sql += " " + select_fields + " FROM " + qid(table);
        if (where.Count > 0)
        {
            var where_params = prepareParams(table, where);
            result.sql += " WHERE " + where_params.sql;
            result.@params = where_params.@params;
        }
        if (order_by.Length > 0)
            result.sql += " ORDER BY " + order_by;

        if (limit > -1)
        {
            if (isClientOffsetPaging(offset, limit))
                result.sql = this.limit(result.sql, checked(offset + limit));
            else
                result.sql = this.limit(result.sql, limit, offset);
        }

        return result;
    }

    protected DBQueryAndParams buildUpdate(string table, IDictionary fields, IDictionary where)
    {
        DBQueryAndParams result = new()
        {
            sql = "UPDATE " + qid(table) + " " + " SET "
        };

        //logger(LogLevel.DEBUG, "buildUpdate:", table, fields);

        var set_params = prepareParams(table, fields, "update", UPDATE_SET_PARAM_SUFFIX);
        result.sql += set_params.sql;
        result.@params = set_params.@params;

        if (where.Count > 0)
        {
            var where_params = prepareParams(table, where);
            result.sql += " WHERE " + where_params.sql;
            Utils.mergeHash(result.@params, where_params.@params);
        }

        return result;
    }

    protected DBQueryAndParams buildInsert(string table, IDictionary fields)
    {
        DBQueryAndParams result = new();

        var insert_params = prepareParams(table, fields, "insert");
        var sql_fields = string.Join(",", insert_params.fields.ToArray());

        result.sql = "INSERT INTO " + qid(table) + " (" + sql_fields + ") VALUES (" + insert_params.sql + ")";
        result.@params = insert_params.@params;

        return result;
    }

    protected DBQueryAndParams buildDelete(string table, IDictionary where)
    {
        DBQueryAndParams result = new()
        {
            sql = "DELETE FROM " + qid(table) + " "
        };

        if (where.Count > 0)
        {
            var where_params = prepareParams(table, where);
            result.sql += " WHERE " + where_params.sql;
            result.@params = where_params.@params;
        }

        return result;
    }

    // return array of table names in current db
    public StrList tables()
    {
        if (dbtype == DBTYPE_SQLITE)
            return new StrList(colp("SELECT name FROM sqlite_schema WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name"));

        DbConnection conn = this.connect();
        DataTable dataTable = conn.GetSchema("Tables");
        StrList result = new(dataTable.Rows.Count);
        foreach (DataRow row in dataTable.Rows)
        {
            //fw.logger("************ TABLE"+ row["TABLE_NAME"]);
            //foreach(DataColumn cl in dataTable.Columns){
            //    fw.logger(cl.ToString() + " = " + row[cl]);
            //}

            // skip any system tables or views (VIEW, ACCESS TABLE, SYSTEM TABLE)
            var tableType = row["TABLE_TYPE"].toStr();
            if (!tableType.Equals("TABLE", StringComparison.OrdinalIgnoreCase)
                && !tableType.Equals("BASE TABLE", StringComparison.OrdinalIgnoreCase)
                && !tableType.Equals("PASS-THROUGH", StringComparison.OrdinalIgnoreCase))
                continue;
            string tblname = row["TABLE_NAME"].toStr();
            if (tblname.StartsWith("sqlite_", StringComparison.OrdinalIgnoreCase))
                continue;
            if (tblname.Length > 0)
                result.Add(tblname);
        }

        return result;
    }

    // return array of view names in current db
    public StrList views()
    {
        if (dbtype == DBTYPE_SQLITE)
            return new StrList(colp("SELECT name FROM sqlite_schema WHERE type='view' ORDER BY name"));

        DbConnection conn = this.connect();
        DataTable dataTable = conn.GetSchema("Tables");
        StrList result = new(dataTable.Rows.Count);
        foreach (DataRow row in dataTable.Rows)
        {
            // skip non-views
            if (!row["TABLE_TYPE"].toStr().Equals("VIEW", StringComparison.OrdinalIgnoreCase)) continue;

            string tblname = row["TABLE_NAME"].toStr();
            if (tblname.Length > 0)
                result.Add(tblname);
        }

        return result;
    }

    public virtual string schemaFieldType(string table, string field_name)
    {
        connect();
        loadTableSchema(table);
        field_name = field_name.ToLower();
        if (!schema.TryGetValue(table, out var tableSchema) || !tableSchema.TryGetValue(field_name, out object? value))
            return "";
        string field_type = value.toStr();
        if (field_type.Length == 0)
            return "";

        string result;
        if (Regex.IsMatch(field_type, "int"))
            result = "int";
        else if (field_type == "date")
            result = field_type;
        else if (field_type == "datetime")
            result = field_type;
        else if (field_type == "datetimeoffset")
            result = field_type;
        else if (field_type == "float")
            result = field_type;
        else if (field_type == "decimal")
            result = field_type;
        else
            result = "varchar";

        return result;
    }

    /// <summary>
    /// Returns full schema metadata for one table field, or an empty dictionary when it cannot be found.
    /// </summary>
    public FwDict schemaField(string table, string field_name)
    {
        if (string.IsNullOrEmpty(table) || string.IsNullOrEmpty(field_name))
            return [];

        try
        {
            var schema = tableSchemaFull(table);
            return schema[field_name.ToLowerInvariant()] as FwDict ?? [];
        }
        catch
        {
            return [];
        }
    }

    /// <summary>
    /// Indexes <see cref="listForeignKeys"/> rows by lowercase column name.
    /// Use the list directly to retain multiple constraints on one column.
    /// For example, <c>db.tableForeignKeys("demos")["demo_dicts_id"]</c> holds a <see cref="DBRow"/>
    /// with <c>pk_table</c> set to <c>demo_dicts</c> when the demo foreign key is installed.
    /// </summary>
    public FwDict tableForeignKeys(string table)
    {
        var cache = schema_fk_cache.GetOrAdd(connstr ?? string.Empty, _ => new ConcurrentDictionary<string, FwDict>());

        // Get or compute mapping for the table
        return cache.GetOrAdd(table, _ =>
        {
            var fields = listForeignKeys(table);
            var result = new FwDict(fields.Count);
            foreach (var row in fields)
            {
                var col = row["column"];
                if (!string.IsNullOrEmpty(col))
                    result[col.ToLowerInvariant()] = row;
            }
            return result;
        });
    }

    /// <summary>Indexes full column metadata by lowercase field name.</summary>
    /// <example><c>var column = db.tableSchemaFull("users")["iname"] as FwDict;</c></example>
    public FwDict tableSchemaFull(string table)
    {
        var result = new FwDict();
        FwList fields = loadTableSchemaFull(table);
        foreach (FwDict row in fields)
            result[row["name"].toStr().ToLowerInvariant()] = row;

        return result;
    }

    public virtual FwList loadTableSchemaFull(string table)
    {
        return loadTableSchemaFullCore(table, useCache: true);
    }

    private FwList loadTableSchemaFullCore(string table, bool useCache)
    {
        ConcurrentDictionary<string, FwList>? cache = null;
        if (useCache)
        {
            // check if full schema already there
            cache = schemafull_cache.GetOrAdd(connstr ?? string.Empty, _ => new ConcurrentDictionary<string, FwList>());
            if (cache.TryGetValue(table, out FwList? value) && value != null)
                return value;
        }

        // cache miss
        FwList result = [];
        if (dbtype == DBTYPE_SQLSRV)
        {
            string[] tableParts = table.Split('.', 2);
            string tableSchema = tableParts.Length > 1 ? tableParts[0] : "";
            string tableName = tableParts.Length > 1 ? tableParts[1] : table;

            // fw.logger("cache MISS " & current_db & "." & table)
            // get information about all columns in the table
            // default = ((0)) ('') (getdate())
            // maxlen = -1 for nvarchar(MAX)
            string sql = @"SELECT c.column_name as 'name',
                      c.data_type as 'type',
                      CASE c.is_nullable WHEN 'YES' THEN 1 ELSE 0 END AS 'is_nullable',
                      c.column_default as 'default',
                      c.character_maximum_length as 'maxlen',
                      c.numeric_precision,
                      c.numeric_scale,
                      c.character_set_name as 'charset',
                      c.collation_name as 'collation',
                      c.ORDINAL_POSITION as 'pos',
                      sc.is_identity,
                      sc.is_computed,
                      CAST(ep.value AS nvarchar(max)) as comments
                      FROM INFORMATION_SCHEMA.COLUMNS c
                      INNER JOIN INFORMATION_SCHEMA.TABLES t
                        ON t.table_catalog = c.table_catalog
                       AND t.table_schema = c.table_schema
                       AND t.table_name = c.table_name
                      LEFT JOIN sys.schemas s
                        ON s.name = c.table_schema
                      LEFT JOIN sys.objects o
                        ON o.schema_id = s.schema_id
                       AND o.name = c.table_name
                       AND o.type IN ('U', 'V')
                      LEFT JOIN sys.columns sc
                        ON sc.object_id = o.object_id
                       AND sc.name = c.column_name
                      LEFT JOIN sys.extended_properties ep
                        ON ep.class = 1
                       AND ep.major_id = sc.object_id
                       AND ep.minor_id = sc.column_id
                       AND ep.name = N'MS_Description'
                      WHERE c.table_name = @table_name
                        AND c.table_schema = COALESCE(NULLIF(@table_schema, ''),
                            ISNULL(OBJECT_SCHEMA_NAME(OBJECT_ID(QUOTENAME(@table_name))), SCHEMA_NAME()))
                      order by c.ORDINAL_POSITION";
            result = arrayp(sql, DB.h("@table_name", tableName, "@table_schema", tableSchema));
            foreach (FwDict row in result)
            {
                var subtype = row["type"].toStr();
                row["fw_type"] = mapTypeSQL2Fw(subtype); // meta type
                row["fw_subtype"] = subtype.ToLowerInvariant();
            }
        }
        else if (dbtype == DBTYPE_MYSQL)
        {
            string sql = @"SELECT c.column_name as name,
                      c.data_type as type,
                      c.column_type as column_type,
                      CASE c.is_nullable WHEN 'YES' THEN 1 ELSE 0 END AS is_nullable,
                      c.column_default as `default`,
                      c.character_maximum_length as maxlen,
                      c.numeric_precision as numeric_precision,
                      c.numeric_scale as numeric_scale,
                      c.character_set_name as charset,
                      c.collation_name as collation,
                      c.ORDINAL_POSITION as pos,
                      LOCATE('auto_increment',EXTRA)>0 as is_identity,
                      CASE WHEN COALESCE(c.GENERATION_EXPRESSION, '') <> '' THEN 1 ELSE 0 END as is_computed,
                      c.column_comment as comments
                      FROM INFORMATION_SCHEMA.TABLES t,
                           INFORMATION_SCHEMA.COLUMNS c
                      WHERE t.table_name = c.table_name
                        AND t.table_schema = c.table_schema
                        AND t.table_catalog = c.table_catalog
                        AND t.table_name = @table_name
                        AND t.table_schema = DATABASE()
                      order by c.ORDINAL_POSITION";
            result = arrayp(sql, DB.h("@table_name", table));
            foreach (FwDict row in result)
            {
                var subtype = row["type"].toStr();
                row["fw_type"] = mapTypeSQL2Fw(subtype); // meta type
                row["fw_subtype"] = subtype.Equals("bigint", StringComparison.OrdinalIgnoreCase)
                    && Regex.IsMatch(row["column_type"].toStr(), @"\bunsigned\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                    ? "unsignedbigint" : subtype.ToLowerInvariant();
            }
        }
#if isSQLite
        else if (dbtype == DBTYPE_SQLITE)
        {
            var tableName = table.Contains('.') ? table.Split('.').Last() : table;
            var rows = arrayp($"PRAGMA table_xinfo({qid(tableName)})");
            var pkRows = rows.Where(row => row["hidden"].toInt() != 1 && row["pk"].toInt() > 0).ToList();
            var identityColumn = pkRows.Count == 1 ? pkRows[0]["name"].toStr() : "";
            foreach (FwDict row in rows)
            {
                if (row["hidden"].toInt() == 1)
                    continue;

                var subtype = row["type"].toStr();
                var maxlenMatch = Regex.Match(subtype, @"\((\d+)(?:,\d+)?\)");
                var precisionScaleMatch = Regex.Match(subtype, @"\((\d+),(\d+)\)");
                row["fw_type"] = mapTypeSQLite2Fw(subtype);
                row["fw_subtype"] = subtype.ToLowerInvariant();
                row["is_nullable"] = row["notnull"].toBool() || row["pk"].toBool() ? 0 : 1;
                row["default"] = row["dflt_value"];
                row["maxlen"] = maxlenMatch.Success ? maxlenMatch.Groups[1].Value.toInt() : (row["fw_type"].toStr() == "varchar" ? -1 : 0);
                row["numeric_precision"] = precisionScaleMatch.Success ? precisionScaleMatch.Groups[1].Value.toInt() : 0;
                row["numeric_scale"] = precisionScaleMatch.Success ? precisionScaleMatch.Groups[2].Value.toInt() : 0;
                row["charset"] = "";
                row["collation"] = "";
                row["pos"] = row["cid"].toInt() + 1;
                row["is_identity"] = row["name"].toStr() == identityColumn && subtype.Equals("INTEGER", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                row["is_computed"] = row["hidden"].toInt() is 2 or 3 ? 1 : 0;
                row["comments"] = "";
                result.Add(row);
            }
        }
#endif
        else if (dbtype == DBTYPE_OLE && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // OLE DB (Access or other providers)
            string[] tableParts = table.Split('.');
            string? schemaName = tableParts.Length > 1 ? tableParts[0] : null;
            string tableName = tableParts.Length > 1 ? tableParts[1] : table;

            //restritcitons array: [TABLE_CATALOG, TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME]
            var oleConn = (OleDbConnection)connect();
            DataTable? schemaTable = oleConn.GetOleDbSchemaTable(OleDbSchemaGuid.Columns, [null, schemaName, tableName, null]);
            if (schemaTable == null)
                return result;

            List<FwDict> fieldslist = new(schemaTable.Rows.Count);
            foreach (DataRow row in schemaTable.Rows)
            {
                // unused:
                // COLUMN_HASDEFAULT True False
                // COLUMN_FLAGS   74 86 90(auto) 102 106 114 122(date) 130 226 230 234
                // CHARACTER_OCTET_LENGTH
                // DATETIME_PRECISION=0
                // DESCRIPTION
                var h = new FwDict();
                var dataType = row["DATA_TYPE"].toInt();
                h["name"] = row["COLUMN_NAME"].toStr();
                h["type"] = dataType;
                h["fw_type"] = mapTypeOLE2Fw(dataType); // meta type
                h["fw_subtype"] = (Enum.GetName(typeof(OleDbType), dataType) ?? string.Empty).ToLowerInvariant(); // exact type as string
                h["is_nullable"] = row["IS_NULLABLE"].toBool() ? 1 : 0;
                h["default"] = row["COLUMN_DEFAULT"]; // "=Now()" "0" "No"
                h["maxlen"] = row["CHARACTER_MAXIMUM_LENGTH"];
                h["numeric_precision"] = row["NUMERIC_PRECISION"];
                h["numeric_scale"] = row["NUMERIC_SCALE"];
                h["charset"] = row["CHARACTER_SET_NAME"];
                h["collation"] = row["COLLATION_NAME"];
                h["pos"] = row["ORDINAL_POSITION"].toInt();
                h["is_identity"] = 0;
                h["is_computed"] = 0;
                h["comments"] = row["DESCRIPTION"];
                h["desc"] = row["DESCRIPTION"];
                h["column_flags"] = row["COLUMN_FLAGS"].toInt();
                fieldslist.Add(h);
            }

            // order by ORDINAL_POSITION
            fieldslist = [.. fieldslist.OrderBy(h => h["pos"].toLong())];
            result.AddRange(fieldslist);

            // now detect identity (because order is important)
            foreach (FwDict h in result)
            {
                // actually this also triggers for Long Integers, so for now - only first field that match conditions will be an identity
                if (h["type"].toInt() == (int)OleDbType.Integer && h["column_flags"].toInt() == 90)
                {
                    h["is_identity"] = 1;
                    break;
                }
            }
            //logger(LogLevel.DEBUG, $"OLE DB schema for {table}", result);
        }

        // save to cache
        return useCache ? cache!.GetOrAdd(table, result) : result;
    }

    /// <summary>
    /// Reads current provider metadata without consuming or publishing a full-schema cache entry.
    /// </summary>
    internal FwList reloadTableSchemaFull(string table)
    {
        return loadTableSchemaFullCore(table, useCache: false);
    }

    /// <summary>Lists foreign keys for the referencing table. Supply the table name for SQLite.</summary>
    /// <returns>Each row contains <c>name</c> (constraint), <c>table</c> and <c>column</c> (source),
    /// <c>pk_table</c> and <c>pk_column</c> (target), plus <c>on_update</c> and <c>on_delete</c>
    /// (provider rules such as CASCADE, SET NULL or NO ACTION).</returns>
    public DBList listForeignKeys(string table = "")
    {
        DBList result = [];
        if (dbtype == DBTYPE_SQLSRV)
        {
            var where = "";
            var where_params = new FwDict();
            if (table != "")
            {
                where = " WHERE col1.TABLE_NAME=@table_name";
                where_params["@table_name"] = table;
            }

            result = this.arrayp(@"SELECT
                      col1.CONSTRAINT_NAME as [name]
                     , col1.TABLE_NAME As [table]
                     , col1.COLUMN_NAME as [column]
                     , col2.TABLE_NAME as [pk_table]
                     , col2.COLUMN_NAME as [pk_column]
                     , rc.UPDATE_RULE as [on_update]
                     , rc.DELETE_RULE as [on_delete]
                      FROM INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS rc
                      INNER JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE col1
                        ON (col1.CONSTRAINT_CATALOG = rc.CONSTRAINT_CATALOG
                            AND col1.CONSTRAINT_SCHEMA = rc.CONSTRAINT_SCHEMA
                            AND col1.CONSTRAINT_NAME = rc.CONSTRAINT_NAME)
                      INNER JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE col2
                        ON (col2.CONSTRAINT_CATALOG = rc.UNIQUE_CONSTRAINT_CATALOG
                            AND col2.CONSTRAINT_SCHEMA = rc.UNIQUE_CONSTRAINT_SCHEMA
                            AND col2.CONSTRAINT_NAME = rc.UNIQUE_CONSTRAINT_NAME
                            AND col2.ORDINAL_POSITION = col1.ORDINAL_POSITION)" +
                where, where_params);
        }
        else if (dbtype == DBTYPE_MYSQL)
        {
            var where = "";
            var where_params = new FwDict();
            if (table != "")
            {
                where = " WHERE col1.TABLE_NAME=@table_name";
                where_params["@table_name"] = table;
            }

            result = this.arrayp(@"SELECT
                      col1.CONSTRAINT_NAME as `name`
                     , col1.TABLE_NAME As `table`
                     , col1.COLUMN_NAME as `column`
                     , col2.TABLE_NAME as `pk_table`
                     , col2.COLUMN_NAME as `pk_column`
                     , rc.UPDATE_RULE as `on_update`
                     , rc.DELETE_RULE as `on_delete`
                      FROM INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS rc
                      INNER JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE col1
                        ON (col1.CONSTRAINT_CATALOG = rc.CONSTRAINT_CATALOG
                            AND col1.CONSTRAINT_SCHEMA = rc.CONSTRAINT_SCHEMA
                            AND col1.CONSTRAINT_NAME = rc.CONSTRAINT_NAME)
                      INNER JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE col2
                        ON (col2.CONSTRAINT_CATALOG = rc.UNIQUE_CONSTRAINT_CATALOG
                            AND col2.CONSTRAINT_SCHEMA = rc.UNIQUE_CONSTRAINT_SCHEMA
                            AND col2.CONSTRAINT_NAME = rc.UNIQUE_CONSTRAINT_NAME
                            AND col2.ORDINAL_POSITION = col1.ORDINAL_POSITION)" +
                where, where_params);
        }
#if isSQLite
        else if (dbtype == DBTYPE_SQLITE)
        {
            var tableName = table.Contains('.') ? table.Split('.').Last() : table;
            var rows = this.arrayp($"PRAGMA foreign_key_list({qid(tableName)})");
            foreach (FwDict row in rows)
            {
                result.Add(new DBRow()
                {
                    {"table", tableName},
                    {"column", row["from"].toStr()},
                    {"name", "FK_" + tableName + "_" + row["from"].toStr() + "_" + row["id"].toStr()},
                    {"pk_table", row["table"].toStr()},
                    {"pk_column", row["to"].toStr()},
                    {"on_update", row["on_update"].toStr()},
                    {"on_delete", row["on_delete"].toStr()}
                });
            }
        }
#endif
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // OLE DB (Access or other providers)
            string[] tableParts = table.Split('.');
            string? schemaName = tableParts.Length > 1 ? tableParts[0] : null;
            string tableName = tableParts.Length > 1 ? tableParts[1] : table;

            //restritcitons array: [TABLE_CATALOG, TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME]
            var oleConn = (OleDbConnection?)conn;
            DataTable? schemaTable = oleConn?.GetOleDbSchemaTable(OleDbSchemaGuid.Foreign_Keys, [null, schemaName, tableName, null]);
            if (schemaTable == null)
                return result;

            foreach (DataRow row in schemaTable.Rows)
            {
                result.Add(new DBRow()
                {
                    {"table", row["FK_TABLE_NAME"].toStr()},
                    {"column", row["FK_COLUMN_NAME"].toStr()},
                    {"name", row["FK_NAME"].toStr()},
                    {"pk_table", row["PK_TABLE_NAME"].toStr()},
                    {"pk_column", row["PK_COLUMN_NAME"].toStr()},
                    {"on_update", row["UPDATE_RULE"].toStr()},
                    {"on_delete", row["DELETE_RULE"].toStr()}
                });
            }
        }

        return result;
    }

    // load table schema from db
    public FwDict loadTableSchema(string table)
    {
        //logger(LogLevel.DEBUG, "loadTableSchema:" + table);
        // for unsupported schemas - use config schema
        if (dbtype != DBTYPE_SQLSRV && dbtype != DBTYPE_OLE && dbtype != DBTYPE_MYSQL && dbtype != DBTYPE_SQLITE)
        {
            if (schema.Count == 0)
                schema = (Dictionary<string, FwDict>?)conf["schema"] ?? [];
        }

        // check if schema already there
        if (schema.TryGetValue(table, out var cachedSchema))
            return cachedSchema;

        var connSchemaCache = schema_cache.GetOrAdd(connstr ?? string.Empty, _ => new ConcurrentDictionary<string, FwDict>());

        if (connSchemaCache.TryGetValue(table, out var cachedTableSchema))
        {
            schema[table] = cachedTableSchema;
            return cachedTableSchema;
        }

        FwList fields = loadTableSchemaFull(table);
        FwDict h = new(fields.Count);
        foreach (FwDict row in fields)
        {
            var fieldName = row["name"].toStr();
            if (fieldName.Length == 0)
                continue;
            h[fieldName.ToLowerInvariant()] = row["fw_type"];
        }

        schema[table] = h;
        connSchemaCache[table] = h;

        return h;
    }

    public void clearSchemaCache()
    {
        schemafull_cache.Clear();
        schema_cache.Clear();
        schema.Clear();
        FwExtensions.clearWritablePropertiesCache();
    }

    // This method for unit tests
    public bool isSchemaCacheEmpty()
    {
        return schemafull_cache.IsEmpty && schema_cache.IsEmpty && schema.Count == 0;
    }

    // map SQL Server type to FW's
    protected static string mapTypeSQL2Fw(string mstype)
    {
        string result;
        switch (mstype.ToLower())
        {
            case "tinyint":
            case "smallint":
            case "int":
            case "bigint":
            case "bit":
                {
                    result = "int";
                    break;
                }

            case "real":
            case "float":
                {
                    result = "float";
                    break;
                }

            case "decimal":
            case "numeric":
            case "money":
            case "smallmoney":
                {
                    result = "decimal";
                    break;
                }

            case "datetime":
            case "datetime2":
            case "smalldatetime":
                {
                    result = "datetime";
                    break;
                }

            case "datetimeoffset":
                {
                    result = "datetimeoffset";
                    break;
                }

            case "date":
                {
                    result = "date";
                    break;
                }
            default:
                {
                    result = "varchar";
                    break;
                }
        }

        return result;
    }

    // map SQLite declared type to FW's
    protected static string mapTypeSQLite2Fw(string dbtype)
    {
        var subtype = dbtype.toStr().ToLowerInvariant();
        if (subtype.Contains("datetimeoffset"))
            return "datetimeoffset";
        if (subtype.Contains("datetime") || subtype.Contains("timestamp"))
            return "datetime";
        if (subtype.Contains("date"))
            return "date";
        if (subtype.Contains("int") || subtype.Contains("bool"))
            return "int";
        if (subtype.Contains("real") || subtype.Contains("floa") || subtype.Contains("doub"))
            return "float";
        if (subtype.Contains("numeric") || subtype.Contains("decimal") || subtype.Contains("money"))
            return "decimal";

        return "varchar";
    }

    [SupportedOSPlatform("windows")]
    // map OLE type to FW's
    protected static string mapTypeOLE2Fw(int mstype)
    {
        string result = mstype switch
        {
            // TODO - unsupported: image, varbinary, longvarbinary, dbtime, timestamp
            // NOTE: Boolean here is: True=-1 (vbTrue), False=0 (vbFalse)
            (int)OleDbType.Boolean
            or (int)OleDbType.TinyInt
            or (int)OleDbType.UnsignedTinyInt
            or (int)OleDbType.SmallInt
            or (int)OleDbType.UnsignedSmallInt
            or (int)OleDbType.Integer
            or (int)OleDbType.UnsignedInt
            or (int)OleDbType.BigInt
            or (int)OleDbType.UnsignedBigInt => "int",

            (int)OleDbType.Double
            or (int)OleDbType.Single => "float",

            (int)OleDbType.Numeric
            or (int)OleDbType.VarNumeric
            or (int)OleDbType.Decimal
            or (int)OleDbType.Currency => "decimal",

            (int)OleDbType.Date
            or (int)OleDbType.DBDate => "date",

            (int)OleDbType.DBTimeStamp => "datetime",

            // "text", "ntext", "varchar", "longvarchar" "nvarchar", "char", "nchar", "wchar", "varwchar", "longvarwchar", "dbtime":
            _ => "varchar",
        };
        return result;
    }

    protected bool disposedValue; // To detect redundant calls

    protected virtual void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                disposeLastQuery();
                this.disconnect();
            }
        }
        disposedValue = true;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }
}
