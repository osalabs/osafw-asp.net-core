#if isExcelDataReader
using ExcelDataReader;
#endif

using Microsoft.AspNetCore.Http;
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;

namespace osafw;

public class Utils
{
    public const string TMP_PREFIX = "osafw"; // prefix for temp directory where framework stores temporary files

    public const string MIME_MAP = "doc|application/msword docx|application/msword xls|application/vnd.ms-excel xlsx|application/vnd.ms-excel ppt|application/vnd.ms-powerpoint pptx|application/vnd.ms-powerpoint csv|text/csv pdf|application/pdf html|text/html zip|application/x-zip-compressed jpg|image/jpeg jpeg|image/jpeg gif|image/gif png|image/png wmv|video/x-ms-wmv avi|video/x-msvideo mp4|video/mp4";

    // pre-initialize for performance
    private static readonly JsonSerializerOptions jsonSerializerOptions = new() { WriteIndented = false };
    private static readonly JsonSerializerOptions jsonSerializerOptionsPretty = new() { WriteIndented = true };

    // convert "space" delimited string to an array
    // WARN! replaces all "&nbsp;" to spaces (after convert)
    public static string[] qw(string str)
    {
        if (String.IsNullOrEmpty(str)) return [];

        string[] arr = str.Trim().Split(" ");

        for (int i = 0; i < arr.Length; i++)
        {
            if (arr[i] == null) arr[i] = "";
            arr[i] = arr[i].Replace("&nbsp;", " ");
        }

        return arr;
    }

    // convert from array (IList) back to qw-string
    // spaces converted to "&nbsp;"
    public static string qwRevert(IList slist)
    {
        StringBuilder result = new();
        foreach (string el in slist)
        {
            result.Append(el.Replace(" ", "&nbsp;") + " ");
        }

        return result.ToString();
    }

    /*
    * convert string like "AAA|1 BBB|2 CCC|3 DDD" to hash
    * AAA => 1
    * BBB => 2
    * CCC => 3
    * DDD => 1 (default value 1)
    * or "AAA BBB CCC DDD" => AAA=1, BBB=1, CCC=1, DDD=1
    * WARN! replaces all "&nbsp;" to spaces (after convert)
    */
    public static FwDict qh(string str, object? default_value = null)
    {
        FwDict result = [];
        if (!string.IsNullOrEmpty(str))
        {
            string defaultStr = default_value.toStr("1");
            string[] arr = Regex.Split(str, @"\s+");
            foreach (string value in arr)
            {
                string v = value.Replace("&nbsp;", " ");
                string[] avoid = v.Split("|", 2);
                string val = defaultStr;
                if (avoid.Length > 1)
                    val = avoid[1];
                result.Add(avoid[0], val);
            }
        }
        return result;
    }

    public static string qhRevert(IDictionary sh)
    {
        StrList result = [];
        foreach (string key in sh.Keys)
        {
            result.Add(key.Replace(" ", "&nbsp;") + "|" + sh[key]);
        }
        return string.Join(" ", result);
    }

    public static bool tryGetValueIgnoreCase(IDictionary<string, object?> values, string key, out object? value)
    {
        if (values.TryGetValue(key, out value))
            return true;

        foreach (var kv in values)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = kv.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    // remove elements from dictionary, leave only those which keys passed
    public static void hashFilter(FwDict hash, string[] keys)
    {
        FwDict all_keys = [];
        foreach (string key in keys)
        {
            all_keys[key] = true;
        }

        StrList to_remove = [];
        foreach (string key in hash.Keys)
        {
            if (!all_keys.ContainsKey(key))
            {
                to_remove.Add(key);
            }
        }
        // remove keys
        foreach (string key in to_remove)
        {
            hash.Remove(key);
        }
    }

    /// <summary>
    /// Keeps only route-safe characters for prefixes, controller/action names, and route ids.
    /// </summary>
    public static string routeFixChars(string str)
    {
        return Regex.Replace(str, "[^A-Za-z0-9_-]+", "");
    }

    /// <summary>
    /// Splits a string into exactly two output strings using a regular expression delimiter.
    /// </summary>
    public static void split2(string re, string source, ref string dest1, ref string dest2)
    {
        dest1 = "";
        dest2 = "";
        string[] arr = Regex.Split(source, re);
        if (arr.Length > 0)
        {
            dest1 = arr[0];
        }
        if (arr.Length > 1)
        {
            dest2 = arr[1];
        }
    }

    // IN: email addresses delimited with ,; space or newline
    // OUT: arraylist of email addresses
    public static StrList splitEmails(string emails)
    {
        StrList result = [];
        string[] arr = Regex.Split(emails, @"[,; \n\r]+");
        foreach (string email in arr)
        {
            string _email = email.Trim();
            if (_email == "") continue;
            result.Add(_email);
        }
        return result;
    }

    public static string htmlescape(string str)
    {
        str = HttpUtility.HtmlEncode(str);
        // str = Regex.Replace(str, "\&", "&amp;");
        // str = Regex.Replace(str, "\$", "&#36;");
        return str;
    }

    public static string str2url(string str)
    {
        if (!Regex.IsMatch(str, @"^\w+://"))
        {
            str = "http://" + str;
        }
        return str;
    }

    /// <summary>
    /// Checks whether a return URL points back into this application.
    /// </summary>
    /// <param name="url">Return URL supplied by the request.</param>
    /// <param name="rootDomain">Application root domain from configuration, for example <c>https://localhost:44315</c>.</param>
    /// <returns><c>true</c> for root-relative app paths or absolute URLs under <paramref name="rootDomain"/>; otherwise <c>false</c>.</returns>
    public static bool isAppUrl(string url, string rootDomain)
    {
        // Browsers discard raw tabs/newlines in URLs; never validate a different destination.
        if (string.IsNullOrWhiteSpace(url) || url.Any(char.IsControl))
            return false;

        var raw = url.Trim();
        var localPath = @"/(?!/)[^\\\r\n]*";
        if (string.IsNullOrWhiteSpace(rootDomain))
            return Regex.IsMatch(raw, $"^{localPath}$", RegexOptions.IgnoreCase);

        var appRoot = Regex.Escape(rootDomain.TrimEnd('/'));
        return Regex.IsMatch(raw, $"^(?:{localPath}|{appRoot}(?:[/?#].*)?)$", RegexOptions.IgnoreCase);
    }

    /// <summary>
    /// Adds one URL-encoded query parameter to a URL while preserving existing query strings.
    /// </summary>
    /// <param name="url">Base URL that may already contain query parameters.</param>
    /// <param name="name">Query parameter name.</param>
    /// <param name="value">Query parameter value. Empty values are ignored.</param>
    /// <returns>The URL with the parameter appended, or the original URL when the value is empty or the parameter already exists.</returns>
    public static string addUrlQueryParam(string url, string name, string value)
    {
        if (string.IsNullOrEmpty(value) || string.IsNullOrEmpty(name))
            return url;

        var hashIndex = url.IndexOf('#');
        var fragment = hashIndex >= 0 ? url[hashIndex..] : string.Empty;
        var baseUrl = hashIndex >= 0 ? url[..hashIndex] : url;

        if (Regex.IsMatch(baseUrl, $@"(?:\?|&){Regex.Escape(name)}=", RegexOptions.IgnoreCase))
            return url;

        var sep = baseUrl.Contains('?') ? (baseUrl.EndsWith('?') || baseUrl.EndsWith('&') ? "" : "&") : "?";
        return baseUrl + sep + name + "=" + urlescape(value) + fragment;
    }

    /// <summary>
    /// Adds return navigation query parameters to a URL.
    /// </summary>
    /// <param name="url">Destination URL that should preserve return metadata.</param>
    /// <param name="returnUrl">Return destination URL.</param>
    /// <param name="returnTitle">Human-readable title for the return destination.</param>
    /// <returns>The destination URL with `return_url` and optional `return_title` query parameters.</returns>
    public static string addReturnUrlQuery(string url, string returnUrl, string returnTitle)
    {
        url = addUrlQueryParam(url, "return_url", returnUrl);
        return addUrlQueryParam(url, "return_title", returnTitle);
    }

    /// <summary>
    /// Builds URL-encoded return navigation query parameters for callers that are assembling a query string separately.
    /// </summary>
    /// <param name="returnUrl">Return destination URL.</param>
    /// <param name="returnTitle">Human-readable title for the return destination.</param>
    /// <param name="prefix">Prefix to place before the first parameter, usually <c>&amp;</c> or <c>?</c>.</param>
    /// <returns>An encoded query fragment, or an empty string when no return URL is present.</returns>
    public static string buildReturnUrlQuery(string returnUrl, string returnTitle, string prefix = "&")
    {
        if (string.IsNullOrEmpty(returnUrl))
            return string.Empty;

        var result = prefix + "return_url=" + urlescape(returnUrl);
        if (!string.IsNullOrEmpty(returnTitle))
            result += "&return_title=" + urlescape(returnTitle);
        return result;
    }

    public static string getIP(HttpContext? context)
    {
        return context?.Connection?.RemoteIpAddress?.ToString() ?? string.Empty;
    }

    public static string base64encode(string str)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(str);
        return Convert.ToBase64String(bytes);
    }

    public static string base64decode(string str64)
    {
        byte[] bytes = Convert.FromBase64String(str64);
        return Encoding.UTF8.GetString(bytes);
    }


    public static string streamToBase64(Stream fs)
    {
        BinaryReader BinRead = new(fs);
        byte[] BinBytes = BinRead.ReadBytes((int)fs.Length);
        return Convert.ToBase64String(BinBytes);
        // Convert.ToBase64CharArray();
    }

    #region toBool, toInt, toStr... isDate, isEmpty functions

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toBool(object)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toBool' extension method instead.")]
    public static bool toBool(object o) => o.toBool();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toBool(object)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toBool' extension method instead.")]
    public static bool f2bool(object o) => o.toBool();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toDate(object, string)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toDate' extension method instead.")]
    public static DateTime toDate(object o, string exact_format = "") => o.toDate(exact_format);

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toDateOrNull(object, string)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toDateOrNull' extension method instead.")]
    public static DateTime? toDateOrNull(object o, string exact_format = "") => o.toDateOrNull(exact_format);

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toDateOrNull(object, string)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toDateOrNull' extension method instead.")]
    public static DateTime? f2date(object field) => field.toDateOrNull();

    /// <summary>
    /// Returns whether a value converts to a real date; <see cref="DateTime.MinValue"/> is treated as empty.
    /// </summary>
    public static bool isDate(object? o)
    {
        var dt = o.toDateOrNull();
        return dt != null && ((DateTime)dt) != DateTime.MinValue;
    }

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toStr(object)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toStr' extension method instead.")]
    public static string toStr(object o) => o.toStr();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toStr(object)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toStr' extension method instead.")]
    public static string f2str(object field) => field.toStr();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toInt(object, int)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toInt' extension method instead.")]
    public static int toInt(object o) => o.toInt();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toInt(object, int)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toInt' extension method instead.")]
    public static int f2int(object AField) => AField.toInt();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toLong(object, long)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toLong' extension method instead.")]
    public static long toLong(object o) => o.toLong();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toLong(object, long)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toLong' extension method instead.")]
    public static long f2long(object AField) => AField.toLong();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toDecimal(object, decimal)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toDecimal' extension method instead.")]
    public static decimal toDecimal(object o) => o.toDecimal();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toDecimal(object, decimal)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toDecimal' extension method instead.")]
    public static decimal f2decimal(object AField) => AField.toDecimal();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toFloat(object, float)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toFloat' extension method instead.")]
    public static Single toSingle(object o) => o.toFloat();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toFloat(object, float)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toFloat' extension method instead.")]
    public static Single f2single(object AField) => AField.toFloat();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toDouble(object, double)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toDouble' extension method instead.")]
    public static double toFloat(object o) => o.toDouble();

    /// <summary>
    /// This method is obsolete. Use <see cref="FwExtensions.toDouble(object, double)"/> instead.
    /// </summary>
    [Obsolete("This method is obsolete. Please use the 'toDouble' extension method instead.")]
    public static double f2float(object AField, bool is_error = false)
    {
        if (AField == null && !is_error) return 0.0;
        if (AField is double d) return d;
        if ((AField == null || !double.TryParse(AField.ToString(), out double result) && is_error))
            throw new FormatException();
        else
            return result;
    }

    /// <summary>
    /// just return false if input cannot be converted to float
    /// </summary>
    public static bool isFloat(object? o)
    {
        return o != null && double.TryParse(o.ToString(), out double _);
    }

    /// <summary>
    /// just return false if input cannot be converted to int
    /// </summary>
    public static bool isInt(object? o)
    {
        return o != null && int.TryParse(o.ToString(), out int _);
    }

    /// <summary>
    /// just return false if input cannot be converted to long
    /// </summary>
    public static bool isLong(object? o)
    {
        return o != null && long.TryParse(o.ToString(), out long _);
    }

    /// <summary>
    /// check that object is empty:
    /// - null object
    /// - or for strings it's trimmed zero-length string
    /// - or for numbers it's zero
    /// - or for bool it's false
    /// - or for collections - no elements
    /// Example:
    /// instead of `string.IsNullOrEmpty(itemdb["iname"].toStr())`
    /// use `isEmpty(itemdb["iname"])`
    /// </summary>
    public static bool isEmpty(object? o)
    {
        if (o == null) return true;
        if (o is string s) return s.Trim() == "";
        if (o is int i) return i == 0;
        if (o is long l) return l == 0;
        if (o is double d) return d == 0;
        if (o is bool b) return !b;
        if (o is ICollection col) return col.Count == 0;
        return false;
    }

    #endregion

    public static string sTrim(string str, int size)
    {
        if (str.Length > size) str = string.Concat(str.AsSpan(0, size), "...");
        return str;
    }

    public static string getRandStr(int size)
    {
        StringBuilder result = new();
        string[] chars = qw("A B C D E F a b c d e f 0 1 2 3 4 5 6 7 8 9");

        using (var rng = RandomNumberGenerator.Create())
        {
            byte[] data = new byte[size];
            rng.GetBytes(data);
            for (int i = 0; i < size; i++)
            {
                result.Append(chars[data[i] % chars.Length]);
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// Resolves a MIME type by extension, defaulting to <c>application/octet-stream</c>.
    /// </summary>
    public static string ext2mime(string? ext)
    {
        FwDict mime_map = qh(MIME_MAP);
        ext = ext.toStr().ToLower(); //to lower
                                    //remove first dot if any
        if (ext.StartsWith('.'))
            ext = ext[1..];

        return (mime_map[ext] ?? "application/octet-stream").toStr();
    }

    /// <summary>
    /// Stream rows from an Excel/CSV file and invoke a callback for each row.
    /// </summary>
    /// <param name="filePath">Path to .xlsx, .xls, or .csv file.</param>
    /// <param name="rowCallback">
    ///     Your delegate that receives <c>(sheetName, rowFields)</c>.
    ///     Return <c>false</c> to stop the import.
    /// </param>
    /// <param name="isHeaderRow">
    ///     If <c>true</c>, the first row supplies column names and null values use positional names.
    ///     Use <c>false</c> to read every row by position with names <c>F0</c>, <c>F1</c>, and so on.
    /// </param>
    /// <exception cref="FormatException">
    ///     Resolved header names repeat in a sheet. Validation occurs before callbacks for that sheet.
    ///     Callbacks for earlier sheets may already have run.
    /// </exception>
    public static void ImportSpreadsheet(string filePath, Func<string, FwDict, bool> rowCallback, bool isHeaderRow = true)
    {
#if isExcelDataReader
        // ExcelDataReader needs this once per process for legacy encodings
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        using var stream = File.OpenRead(filePath);
        using IExcelDataReader reader = Path.GetExtension(filePath).Equals(".csv", StringComparison.OrdinalIgnoreCase)
            ? ExcelReaderFactory.CreateCsvReader(stream)   // low‑memory CSV reader
            : ExcelReaderFactory.CreateReader(stream);     // .xlsx / .xls

        do
        {
            string sheetName = reader.Name ?? "Sheet1";
            StrList? headers = null;      // lazily initialised so no per‑row realloc

            while (reader.Read())
            {
                // build headers once
                if (isHeaderRow && headers == null)
                {
                    headers = new StrList(reader.FieldCount);
                    var seenHeaders = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        string header = reader.GetValue(i)?.ToString() ?? $"F{i}";
                        if (!seenHeaders.Add(header))
                            throw new FormatException($"Sheet '{sheetName}' repeats a column header at column {i + 1}.");

                        headers.Add(header);
                    }

                    continue;
                }

                var row = new FwDict(reader.FieldCount);
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    string colName = headers != null && i < headers.Count ? headers[i] : $"F{i}";
                    row[colName] = reader.GetValue(i);     // keep native types where possible
                }

                // let caller process the row; stop if they ask
                if (!rowCallback(sheetName, row))
                    return;
            }
        }
        while (reader.NextResult());           // advance to next worksheet
#else
        throw new NotSupportedException("ExcelDataReader is not available. Enable isExcelDataReader in osafw-app.csproj.");
#endif
    }

    public static string toCSVRow(FwDict row, Array fields)
    {
        StringBuilder result = new();
        bool is_first = true;
        foreach (string fld in fields)
        {
            if (!is_first) result.Append(',');

            string str = row[fld].toStr(); // non-null guard

            // escape double quotes + quote if value has line breaks, double quotes, commas
            // https://www.ietf.org/rfc/rfc4180.txt
            if (str.Contains('"'))
            {
                str = "\"" + str.Replace("\"", "\"\"") + "\"";
            }
            else if (str.IndexOfAny([',', '\r', '\n']) != -1)
            {
                str = "\"" + str + "\"";
            }

            result.Append(str);
            is_first = false;
        }
        return result.ToString();
    }

    /// <summary>
    /// Builds CSV content from row dictionaries using explicit headers/fields or the first row's keys.
    /// </summary>
    /// <param name="csv_export_headers">Comma-separated CSV header row.</param>
    /// <param name="csv_export_fields">Empty, <c>*</c>, or whitespace-delimited field names.</param>
    /// <param name="rows">Rows to export.</param>
    public static StringBuilder getCSVExport(string csv_export_headers, string csv_export_fields, FwList rows)
    {
        string headers_str = csv_export_headers;
        StringBuilder csv = new();
        string[] fields = [];
        if (csv_export_fields == "" || csv_export_fields == "*")
        {
            // just read field names from first row
            if (rows.Count > 0)
            {
                if (rows[0] is FwDict firstRow)
                {
                    fields = firstRow.Keys.ToArray();
                    headers_str = string.Join(",", fields);
                }
            }
        }
        else
        {
            fields = Utils.qw(csv_export_fields);
        }

        csv.Append(headers_str + "\r\n");
        foreach (FwDict row in rows)
        {
            csv.Append(Utils.toCSVRow(row, fields) + "\r\n");
        }
        return csv;
    }

    public static void writeCSVExport(HttpResponse response, string filename, string csv_export_headers, string csv_export_fields, FwList rows)
    {
        filename = filename.Replace("\"", "'"); // quote doublequotes

        response.Headers.ContentType = "text/csv";
        response.Headers.ContentDisposition = $"attachment; filename=\"{filename}\"";

        HttpResponseWritingExtensions.WriteAsync(response, Utils.getCSVExport(csv_export_headers, csv_export_fields, rows).ToString()).Wait();
    }

    /// <summary>
    /// export to XLS based on /common/list/export templates
    /// </summary>
    /// <param name="csv_export_headers">comma-separated names for headers in specific order</param>
    /// <param name="csv_export_fields">qw-string(space separated) list of fields to match headers</param>
    /// <param name="rows">db array of rows</param>
    /// <param name="tpl_dir">template directory</param>
    public static void writeXLSExport(FW fw, string filename, string csv_export_headers, string csv_export_fields, FwList rows, string tpl_dir = "/common/list/export")
    {
        FwDict ps = [];

        FwList headers = [];
        foreach (string str in csv_export_headers.Split(","))
        {
            FwDict h = [];
            h["iname"] = str;
            headers.Add(h);
        }
        ps["headers"] = headers;

        filename = filename.Replace("\"", "_");

        fw.response.Headers.ContentType = "application/vnd.ms-excel";
        fw.response.Headers.ContentDisposition = $"attachment; filename=\"{filename}\"";

        //output headers
        var filedata = fw.parsePage(tpl_dir, "xls_head.html", ps);
        fw.responseWrite(filedata);

        //output rows in chunks to save memory and keep connection alive
        string[] fields = Utils.qw(csv_export_fields);
        //ps["rows"] = rows;
        var buffer = new FwList();
        var psbuffer = new FwDict() { { "rows", buffer } };
        foreach (FwDict row in rows)
        {
            var rowcopy = new FwDict();
            Utils.mergeHash(rowcopy, row);

            FwList cell = [];
            foreach (string f in fields)
            {
                FwDict h = [];
                h["value"] = rowcopy[f];
                cell.Add(h);
            }
            rowcopy["cell"] = cell;
            buffer.Add(rowcopy);

            //write to output every 10000 rows
            if (buffer.Count >= 10000)
            {
                filedata = fw.parsePage(tpl_dir, "xls_rows.html", psbuffer);
                fw.responseWrite(filedata);
                buffer.Clear();
            }
        }

        //output if something left
        if (buffer.Count > 0)
        {
            filedata = fw.parsePage(tpl_dir, "xls_rows.html", psbuffer);
            fw.responseWrite(filedata);
        }

        //output footer
        filedata = fw.parsePage(tpl_dir, "xls_foot.html", ps);
        fw.responseWrite(filedata);

        //simpler but uses more memory and for large results browser might give up waiting results from connection
        //ParsePage parser = new(fw);
        //string tpl_dir = "/common/list/export";
        //string page = fw.parsePage(tpl_dir, "xls.html", ps);
        //await HttpResponseWritingExtensions.WriteAsync(fw.response, page);
    }

    /// <summary>
    /// Returns file size, or zero when the path is missing or inaccessible.
    /// </summary>
    public static long fileSize(string filepath)
    {
        long result = 0;
        try
        {
            FileInfo fi = new(filepath);
            result = fi.Length;
        }
        catch (Exception)
        {
            //ignore errors
        }
        return result;
    }

    // extract just file name (with ext) from file path
    public static string fileName(string filepath)
    {
        return System.IO.Path.GetFileName(filepath);
    }


    /// <summary>
    /// Copies all key-values from the second dictionary into the first, overwriting existing keys.
    /// </summary>
    public static void mergeHash(FwDict hash1, FwDict hash2)
    {
        if (hash2 != null)
        {
            // make static copy of hash2.keys, so even if hash2.keys changing (ex: hash1 is same as hash2) it will not affect the loop
            foreach (string key in hash2.Keys)
            {
                hash1[key] = hash2[key];
            }
        }
    }

    public static void mergeHash(DBRow hash1, FwDict hash2)
    {
        if (hash2 != null)
        {
            // make static copy of hash2.keys, so even if hash2.keys changing (ex: hash1 is same as hash2) it will not affect the loop
            foreach (string key in hash2.Keys)
            {
                hash1[key] = hash2[key].toStr();
            }
        }
    }
    public static void mergeHash(DBRow hash1, DBRow hash2)
    {
        if (hash2 != null && hash2.Count > 0)
        {
            // make static copy of hash2.keys, so even if hash2.keys changing (ex: hash1 is same as hash2) it will not affect the loop
            foreach (string key in hash2.Keys)
            {
                hash1[key] = hash2[key].toStr();
            }
        }
    }

    // deep hash merge, i.e. if hash2 contains values that is hash value - go in it and copy such values to hash2 at same place accordingly
    // recursive
    public static void mergeHashDeep(FwDict hash1, FwDict hash2)
    {
        if (hash2 != null)
        {
            StrList keys = new(hash2.Keys);
            foreach (string key in keys)
            {
                if (hash2[key] is FwDict ht)
                {
                    if (hash1[key] is not FwDict)
                        hash1[key] = new FwDict();
                    FwDict _hash1 = (FwDict)hash1[key]!;
                    FwDict _hash2 = ht;
                    mergeHashDeep(_hash1, _hash2);
                }
                else
                    hash1[key] = hash2[key];
            }
        }
    }

    /// <summary>
    /// Recursively deep-clones a <see cref="FwDict"/>, including any child
    /// FwDict and FwList instances it contains.
    /// Primitive CLR types, strings and immutable value types are copied by
    /// reference because they are already thread-safe and stateless.
    /// </summary>
    /// <remarks>
    /// * Cycles are not expected
    /// * Collections other than <see cref="FwDict"/> or <see cref="FwList"/>
    ///   are cloned shallowly (reference copy) to avoid surprises
    /// </remarks>
    public static FwDict? cloneHashDeep(FwDict? source)
    {
        if (source == null) return null;

        FwDict clone = new(source.Count);
        foreach (var entry in source)
            clone[entry.Key] = cloneObject(entry.Value);

        return clone;
    }

    //clone deep any dictionary-like object
    public static IDictionary? cloneDictDeep(IDictionary? source)
    {
        if (source == null) return null;
        IDictionary clone = (IDictionary)Activator.CreateInstance(source.GetType())!;
        foreach (DictionaryEntry entry in source)
            clone[entry.Key] = cloneObject(entry.Value);
        return clone;
    }

    // helpers
    private static object? cloneObject(object? value)
    {
        return value switch
        {
            null => null,
            FwDict ht => cloneHashDeep(ht),
            FwList list => cloneListDeep(list),
            IList list => cloneListDeep(list),
            // most BCL value types & strings are immutable – safe to copy ref
            string or ValueType => value,
            // let user-defined classes decide how to clone themselves
            ICloneable cloneable => cloneable.Clone(),
            _ => value,// fallback: shallow copy (reference) – adjust if need more
        };
    }

    /// <summary>
    /// Deep clone list-like collections by cloning each element.
    /// </summary>
    public static ObjList cloneListDeep(IList list)
    {
        ObjList clone = new(list.Count);
        foreach (var item in list)
            clone.Add(cloneObject(item));

        return clone;
    }
    // ****** cloneHashDeep end

    /// <summary>
    /// Deep clone DBRow (FwDict) preserving value types and nested dictionaries/lists.
    /// </summary>
    public static DBRow cloneDBRow(DBRow row)
    {
        return (DBRow)(cloneHashDeep(row) ?? []);
    }

    /// <summary>
    /// Deep clone <see cref="FwList"/> preserving nested contents.
    /// </summary>
    public static FwList cloneFwList(FwList rows)
    {
        FwList cloned = [];
        foreach (FwDict row in rows)
            cloned.Add(cloneHashDeep(row) ?? []);
        return cloned;
    }

    public static string bytes2str(long b)
    {
        string result = b.ToString();

        if (b < 1024)
        {
            result += " B";
        }
        else if (b < 1048576)
        {
            result = (Math.Floor((double)b / 1024 * 100) / 100) + " KiB";
        }
        else if (b < 1073741824)
        {
            result = (Math.Floor((double)b / 1048576 * 100) / 100) + " MiB";
        }
        else
        {
            result = (Math.Floor((double)b / 1073741824 * 100) / 100) + " GiB";
        }
        return result;
    }

    /// <summary>
    /// Serializes arbitrary framework values such as rows, lists, dictionaries, or scalar values to JSON.
    /// </summary>
    public static string jsonEncode(object data, bool is_pretty = false)
    {
        return JsonSerializer.Serialize(data, data.GetType(), is_pretty ? jsonSerializerOptionsPretty : jsonSerializerOptions);
    }

    public static object? jsonDecode(object str)
    {
        return jsonDecode(str.toStr());
    }

    /// <summary>
    /// Converts JSON text into framework values: scalars, <see cref="FwDict"/> objects, <see cref="FwList"/> arrays, or null on failure.
    /// </summary>
    public static object? jsonDecode(string str)
    {
        try
        {
            return jsonDecodeOrThrow(str);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Converts JSON text into a framework dictionary, or null when the payload is malformed or not an object.
    /// </summary>
    public static FwDict? jsonDecodeDict(string str)
    {
        return jsonDecode(str) as FwDict;
    }

    public static FwDict? jsonDecodeDict(object str)
    {
        return jsonDecodeDict(str.toStr());
    }

    /// <summary>
    /// Converts JSON text into a framework object list, or null when the payload is malformed or not an array.
    /// </summary>
    public static ObjList? jsonDecodeList(string str)
    {
        return jsonDecode(str) as ObjList;
    }

    public static ObjList? jsonDecodeList(object str)
    {
        return jsonDecodeList(str.toStr());
    }

    /// <summary>
    /// Converts JSON text into framework values and throws when the payload is malformed.
    /// </summary>
    public static object? jsonDecodeOrThrow(string str)
    {
        if (string.IsNullOrEmpty(str))
            return null;

        ReadOnlySpan<byte> jsonUtf8 = Encoding.UTF8.GetBytes(str);
        var options = new JsonReaderOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip
        };

        var reader = new Utf8JsonReader(jsonUtf8, options);
        reader.Read(); //initial read

        return jsonDecodeRead(ref reader);
    }

    private static object? jsonDecodeRead(ref Utf8JsonReader reader)
    {
        //rw("jsonDecodeRead init: " + reader.TokenType.ToString());
        object? result;
        if (reader.TokenType == JsonTokenType.StartObject)
            result = new FwDict();
        else if (reader.TokenType == JsonTokenType.StartArray)
            result = new ObjList();
        else
            //single value
            return jsonDecodeValue(ref reader);

        while (reader.Read())
        {
            //rw("jsonDecodeRead: " + reader.TokenType.ToString());
            if (reader.TokenType == JsonTokenType.None || reader.TokenType == JsonTokenType.Comment)
                //skip no value and comments
                continue;
            else if (reader.TokenType == JsonTokenType.EndArray || reader.TokenType == JsonTokenType.EndObject)
                break; //return result

            if (result is FwDict ht)
            {
                //for Hashtble if no key name yet - expect it to appear now
                if (reader.TokenType != JsonTokenType.PropertyName)
                    throw new JsonException("PropertyName expected");

                string keyName = reader.GetString() ?? string.Empty;
                //rw("keyName=" + keyName);
                reader.Read();
                ht[keyName] = jsonDecodeValue(ref reader);
            }
            else if (result is ObjList al)
            {
                al.Add(jsonDecodeValue(ref reader));
            }

            //rw(".");
        }
        return result;
    }

    // RECURSIVE
    private static object? jsonDecodeValue(ref Utf8JsonReader reader)
    {
        //rw("jsonDecodeValue: " + reader.TokenType.ToString());
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject:
                return jsonDecodeRead(ref reader);
            case JsonTokenType.StartArray:
                return jsonDecodeRead(ref reader);
            case JsonTokenType.String:
                return reader.GetString();
            case JsonTokenType.True:
                return true;
            case JsonTokenType.False:
                return false;
            case JsonTokenType.Null:
                return null;
            case JsonTokenType.Number:
                if (reader.TryGetInt64(out var intres))
                    return intres;
                else
                    return reader.GetDecimal();
            default:
                throw new JsonException("Not supported TokenType: " + reader.TokenType);
        }
    }

    // convert all values in hierarchical FwRow/FwList json structure to strings
    // returns new object
    // RECURSIVE
    public static object jsonStringifyValues(object? json)
    {
        if (json is FwDict ht)
        {
            var result = new FwDict();
            foreach (string key in ht.Keys)
                result[key] = jsonStringifyValues(ht[key]);
            return result;
        }
        else if (json is FwList al)
        {
            var result = new FwList();
            for (int i = 0; i < al.Count; i++)
                result.Add((FwDict)jsonStringifyValues(al[i]));
            return result;
        }
        else if (json is string str)
        {
            return str;
        }
        else if (json is bool b)
        {
            return b ? "true" : "false";
        }
        else if (json is null)
        {
            return ""; // null is empty string
        }
        else
        {
            return json.ToString() ?? string.Empty;
        }
    }

    // serialize using BinaryFormatter.Serialize
    // return as base64 string
    public static string serialize(object data)
    {
        return jsonEncode(data);
    }

    // deserialize base64 string serialized with Utils.serialize
    // return object or Nothing (if error)
    public static object deserialize(string str)
    {
        return jsonDecode(str) ?? new FwDict();
    }

    // return FwRow keys as an array
    public static string[] hashKeys(FwDict h)
    {
        return h.Keys.ToArray();
    }

    // capitalize first word in string
    // if mode='all' - capitalize all words
    // EXAMPLE: mode="" : sample string => Sample string
    // mode="all" : sample STRING => Sample String
    public static string capitalize(string str, string mode = "")
    {
        if (string.IsNullOrEmpty(str))
            return str;

        if (mode == "all")
        {
            str = str.ToLower();
            str = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(str);
        }
        else
        {
            str = string.Concat(str[..1].ToUpper(), str.AsSpan(1));
        }

        return str;
    }

    // repeat string num times
    public static string strRepeat(string str, int num)
    {
        StringBuilder result = new();
        for (int i = 0; i < num; i++)
        {
            result.Append(str);
        }
        return result.ToString();
    }

    // return UUID (3.4 x 10^38 unique IDs)
    public static string uuid()
    {
        return System.Guid.NewGuid().ToString();
    }

    //return nanoID (2.1 trillion unique IDs)
    public static string nanoid(int size = 21)
    {

        using (var rng = RandomNumberGenerator.Create())
        {
            var bytes = new byte[size];
            rng.GetBytes(bytes);
            var chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz-".ToCharArray();
            var result = new char[size];
            for (int i = 0; i < size; i++)
            {
                result[i] = chars[bytes[i] % chars.Length];
            }
            return new string(result);
        }
    }

    public static string getTmpDir(string prefix = TMP_PREFIX)
    {
        var systemTmp = Path.GetTempPath();
        string appTmp = Path.Combine(systemTmp, prefix);
        if (!Directory.Exists(appTmp))
            Directory.CreateDirectory(appTmp); // create if not exists
        return appTmp;
    }

    // return path to tmp filename WITHOUT extension
    public static string getTmpFilename(string prefix = TMP_PREFIX)
    {
        return Utils.getTmpDir(prefix) + "\\" + Utils.uuid();
    }

    /// <summary>Attempts to delete a file, silently ignoring deletion errors.</summary>
    /// <remarks>Null, empty and missing paths are harmless. Use only when deletion is best-effort;
    /// callers that require successful deletion should use File.Delete directly.</remarks>
    public static void deleteFile(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return;

        try
        {
            File.Delete(path);
        }
        catch (Exception)
        {
            // Best-effort cleanup must not interrupt the caller.
        }
    }

    // scan tmp directory, find all tmp files created by website and delete older than 1 hour
    public static void cleanupTmpFiles(string prefix = TMP_PREFIX)
    {
        string[] files = Directory.GetFiles(Utils.getTmpDir(prefix), "*");
        foreach (string file in files)
        {
            FileInfo fi = new(file);
            TimeSpan ts = DateTime.Now - fi.CreationTime;
            if (ts.TotalMinutes > 60)
                deleteFile(file);
        }
    }

    // return md5 hash (hexadecimals) for a string
    public static string md5(string str)
    {
        // convert string to bytes
        UTF8Encoding ustr = new();
        byte[] bstr = ustr.GetBytes(str);
        byte[] bhash = MD5.HashData(bstr);

        // convert hash value to hex string
        StringBuilder sb = new();
        foreach (byte one_byte in bhash)
        {
            sb.Append(one_byte.ToString("x2"));
        }

        return sb.ToString().ToLower();
    }

    // return sha256 hash (hexadecimals) for a string
    public static string sha256(string str)
    {
        // convert string to bytes
        UTF8Encoding ustr = new();
        byte[] bstr = ustr.GetBytes(str);
        byte[] bhash = SHA256.HashData(bstr);

        // convert hash value to hex string
        StringBuilder sb = new();
        foreach (byte one_byte in bhash)
        {
            sb.Append(one_byte.ToString("x2"));
        }

        return sb.ToString().ToLower();
    }

    // 1 => 01
    // 10 => 10
    public static string toXX(string str)
    {
        if (str.Length < 2) str = "0" + str;
        return str;
    }

    public static string num2ordinal(int num)
    {
        if (num <= 0) return num.ToString();

        return (num % 100) switch
        {
            11 or 12 or 13 => num + "th",
            _ => (num % 10) switch
            {
                1 => num + "st",
                2 => num + "nd",
                3 => num + "rd",
                _ => num + "th",
            },
        };
    }

    // for num (within total) and total - return string "+XXX%" or "-XXX%" depends if num is bigger or smaller than previous period (num-total)
    public static string percentChange(long num, long total)
    {
        string result = "";

        long prev_num = total - num;
        if (prev_num == 0)
            return (num == 0) ? "0%" : "+100%";

        double percent = ((double)num - prev_num) / prev_num * 100;
        if (percent >= 0)
            result = "+";

        return result + Math.Round(percent, 2) + "%";
    }

    // truncate  - This truncates a variable to a character length, the default is 80.
    // trchar    - As an optional second parameter, you can specify a string of text to display at the end if the variable was truncated.
    // The characters in the string are included with the original truncation length.
    // trword    - 0/1. By default, truncate will attempt to cut off at a word boundary =1.
    // trend     - 0/1. If you want to cut off at the exact character length, pass the optional third parameter of 1.
    //<~tag truncate="80" trchar="..." trword="1" trend="1">
    public static string str2truncate(string str, FwDict hattrs)
    {
        int trlen = 80;
        string trchar = "...";
        int trword = 1;
        int trend = 1;  // if trend=0 trword - ignored

        if (hattrs["truncate"].toStr().Length > 0)
        {
            int trlen1 = hattrs["truncate"].toInt();
            if (trlen1 > 0) trlen = trlen1;
        }
        if (hattrs.TryGetValue("trchar", out object? value)) trchar = value.toStr();
        if (hattrs.TryGetValue("trend", out object? value1)) trend = value1.toInt();
        if (hattrs.TryGetValue("trword", out object? value2)) trword = value2.toInt();

        int orig_len = str.Length;
        if (orig_len < trlen) return str; // no need truncate

        if (trend == 1)
        {
            if (trword == 1)
            {
                str = Regex.Replace(str, @"^(.{" + trlen + @",}?)[\n \t\.\,\!\?]+(.*)$", "$1", RegexOptions.Singleline);
                if (str.Length < orig_len) str += trchar;
            }
            else
            {
                str = string.Concat(str.AsSpan(0, trlen), trchar);
            }
        }
        else
        {
            str = string.Concat(str.AsSpan(0, trlen / 2), trchar, str.AsSpan(trlen / 2 + 1));
        }
        return str;
    }

    // IN: orderby string for default asc sorting, ex: "id", "id desc", "prio desc, id"
    // OUT: orderby or inversed orderby (if sortdir="desc"), ex: "id desc", "id asc", "prio asc, id desc"
    public static string orderbyApplySortdir(string orderby, string sortdir)
    {
        string result = orderby;

        if (sortdir == "desc")
        {
            StrList order_fields = [];
            foreach (string fld in orderby.Split(","))
            {
                string _fld = fld;
                // if fld contains asc or desc - change to opposite
                if (_fld.Contains(" asc"))
                {
                    _fld = _fld.Replace(" asc", " desc");
                }
                else if (_fld.Contains("desc"))
                {
                    _fld = _fld.Replace(" desc", " asc");
                }
                else
                {
                    // if no asc/desc - just add desc at the end
                    _fld += " desc";
                }
                order_fields.Add(_fld.Trim());
            }
            // result = String.Join(", ", order_fields.ToArray(GetType(String))) // net 2
            result = string.Join(", ", order_fields);  // net 4
        }

        return result;
    }

    public static string html2text(string str)
    {
        str = Regex.Replace(str, @"\n+", " ");
        str = Regex.Replace(str, @"<br\s*\/?>", "\n");
        str = Regex.Replace(str, @"(?:<[^>]*>)+", " ");
        return str;
    }

    // convert List of Dictionaries to Dictionary of Dictionary using key
    // example for key="id": [ {id:1, name:"one"}, {id:2, name:"two"} ] => { 1: {id:1, name:"one"}, 2: {id:2, name:"two"} }
    public static FwDict array2hashtable(IList arr, string key)
    {
        FwDict result = [];
        foreach (IDictionary item in arr)
        {
            if (!item.Contains(key) || item[key] == null)
                continue;
            result[item[key].toStr()] = item;
        }
        return result;
    }

    // sel_ids - comma-separated ids
    // value:
    //      nothing - use id value from input
    //      "123..."  - use index (by order)
    //      "other value" - use this value
    // return hash: id => id
    public static FwDict commastr2hash(string? sel_ids, string? value = null)
    {
        FwDict result = [];
        var ids = (sel_ids ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < ids.Length; i++)
        {
            var v = ids[i].Trim();
            if (v.Length == 0)
                continue; // skip empty values

            if (value == null)
            {
                result[v] = v;
            }
            else if (value == "123...")
            {
                result[v] = i;
            }
            else
            {
                result[v] = value;
            }
        }
        return result;
    }

    // comma-delimited str to newline-delimited str
    public static string commastr2nlstr(string str)
    {
        return (str ?? "").Replace(",", "\r\n");
    }

    // newline-delimited str to comma-delimited str
    public static string nlstr2commastr(string str)
    {
        return Regex.Replace(str ?? "", @"[\n\r]+", ",");
    }

    /// <summary>
    /// Adds the provided key-values to every row in a framework list in place.
    /// </summary>
    public static void arrayInject(FwList rows, FwDict fields)
    {
        foreach (FwDict row in rows)
        {
            // array merge
            foreach (var key in fields.Keys)
            {
                row[key] = fields[key];
            }
        }
    }

    public static string urlescape(string? str)
    {
        return HttpUtility.UrlEncode(str, Encoding.UTF8) ?? "";
    }

    public static string urlunescape(string str)
    {
        return HttpUtility.UrlDecode(str);
    }

    /// <summary>
    /// Loads URL content with optional POST parameters and headers, returning empty string on errors.
    /// </summary>
    /// <param name="parameters">When provided, values are sent as form POST data instead of GET.</param>
    /// <param name="headers">Optional request headers to add.</param>
    public static string loadUrl(string url, FwDict? parameters = null, FwDict? headers = null)
    {
        string content;
        using (HttpClient client = new())
        {
            if (headers != null)
                foreach (string hkey in headers.Keys)
                {
                    var hval = headers[hkey].toStr();
                    if (hval.Length > 0)
                        client.DefaultRequestHeaders.Add(hkey, hval);
                }


            if (parameters != null)
            {
                //POST
                var nv = new Dictionary<string, string>();
                foreach (string key in parameters.Keys)
                    nv[key] = parameters[key].toStr();

                using (HttpContent form = new FormUrlEncodedContent(nv))
                {
                    using (HttpResponseMessage response = client.PostAsync(url, form).Result)
                    {
                        //response.EnsureSuccessStatusCode(); //uncomment if exception wanted in case remote request unsuccessful
                        content = response.Content.ReadAsStringAsync().Result;
                    }
                }
            }
            else
            {
                //GET
                using (HttpResponseMessage response = client.GetAsync(url).Result)
                {
                    //response.EnsureSuccessStatusCode(); //uncomment if exception wanted in case remote request unsuccessful
                    content = response.Content.ReadAsStringAsync().Result;
                }
            }
        }

        return content;
    }

    /// <summary>
    /// sent multipart/form-data POST request to remote URL with files and formFields
    /// </summary>
    /// <param name="files">key=fieldname, value=filepath</param>
    /// <param name="formFields">optional, key=fieldname, value=value</param>
    /// <param name="cert">optional, certificate</param>
    /// TODO - combine this method with loadUrl() ?
    public static string sendFileToUrl(
        string url,
        FwDict files,
        System.Collections.Specialized.NameValueCollection? formFields = null,
        string? cert_path = null)
    {
        string result = "";
        HttpClient client;

        //add certificate if requested
        if (!string.IsNullOrEmpty(cert_path))
        {
            var handler = new HttpClientHandler
            {
                SslProtocols = SslProtocols.Tls12
            };
            var certificate = X509CertificateLoader.LoadPkcs12FromFile(cert_path, password: null);
            handler.ClientCertificates.Add(certificate);

            client = new(handler);
        }
        else
        {
            client = new();
        }

        using (var form = new MultipartFormDataContent())
        {
            //add form fields
            if (formFields != null)
            {
                foreach (string name in formFields.Keys)
                {
                    var fvalue = formFields[name].toStr();
                    form.Add(new StringContent(fvalue), name);
                }
            }

            //add files
            foreach (string fileField in files.Keys)
            {
                var filepath = files[fileField].toStr();
                if (string.IsNullOrEmpty(filepath))
                    continue;

                //TODO use some mime mapping class
                string mimeType = "application/octet-stream";
                if (Path.GetExtension(filepath) == ".xml") mimeType = "text/xml";

                var fs = new FileStream(filepath, FileMode.Open, FileAccess.Read, FileShare.Read);
                var part = new StreamContent(fs);
                part.Headers.ContentType = MediaTypeHeaderValue.Parse(mimeType);
                form.Add(part, "file", Path.GetFileName(filepath));
            }

            HttpResponseMessage response = client.PostAsync(url, form).Result;
            result = response.Content.ReadAsStringAsync().Result;
        }

        return result;
    }

    public static FwDict getPostedJson(FW fw)
    {
        var result = new FwDict();
        if (fw.request.Body == null)
            return result;
        try
        {
            // read json from request body asynchronously to avoid sync IO under IIS/Kestrel restrictions
            if (fw.request.Body.CanSeek)
                fw.request.Body.Seek(0, SeekOrigin.Begin);

            using StreamReader reader = new(fw.request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);

            // use async read to prevent InvalidOperationException: Synchronous operations are disallowed
            string json = reader.ReadToEndAsync().GetAwaiter().GetResult();

            if (fw.request.Body.CanSeek)
                fw.request.Body.Seek(0, SeekOrigin.Begin);

            if (!string.IsNullOrEmpty(json))
            {
                result = Utils.jsonDecode(json) as FwDict ?? [];
                fw.logger(LogLevel.TRACE, "REQUESTED JSON:", fw.config("log_pii").toBool() ? result : new StrList(result.Keys));
            }
        }
        catch (Exception ex)
        {
            fw.logger(LogLevel.WARN, "Request JSON parse error", ex.ToString());
        }

        return result;
    }


    // convert/normalize external table/field name to fw standard name
    // "SomeCrazy/Name" => "some_crazy_name"
    public static string name2fw(string? str)
    {
        string result = str ?? string.Empty;
        result = Regex.Replace(result, @"^tbl|dbo", "", RegexOptions.IgnoreCase); // remove tbl,dbo prefixes if any
        result = Regex.Replace(result, @"([A-Z]+)", "_$1"); // split CamelCase to underscore, but keep abbrs together ZIP/Code -> zip_code

        result = Regex.Replace(result, @"\W+", "_"); // replace all non-alphanum to underscore
        result = Regex.Replace(result, @"_+", "_"); // deduplicate underscore
        result = Regex.Replace(result, @"^_+|_+$", ""); // remove first and last _ if any
        result = result.ToLower(); // and finally to lowercase
        result = result.Trim();
        return result;
    }


    // convert some system name to human-friendly name'
    // "system_name_id" => "System Name ID"
    public static string name2human(string str)
    {
        string str_lc = str.ToLowerInvariant();
        if (str_lc == "icode") return "Code";
        if (str_lc == "iname") return "Name";
        if (str_lc == "idesc") return "Description";
        if (str_lc == "idate") return "Date";
        if (str_lc == "itype") return "Type";
        if (str_lc == "iyear") return "Year";
        if (str_lc == "id") return "ID";
        if (str_lc == "fname") return "First Name";
        if (str_lc == "lname") return "Last Name";
        if (str_lc == "midname") return "Middle Name";

        string result = str ?? string.Empty;
        result = Regex.Replace(result, @"^tbl|dbo", "", RegexOptions.IgnoreCase); // remove tbl prefix if any
        result = Regex.Replace(result, @"_+", " "); // underscores to spaces
        result = Regex.Replace(result, @"([a-z ])([A-Z]+)", "$1 $2"); // split CamelCase words
        result = Regex.Replace(result, @" +", " "); // deduplicate spaces
        result = Utils.capitalize(result, "all"); // Title Case
        result = result.Trim();

        if (Regex.IsMatch(result, @"\bid\b", RegexOptions.IgnoreCase))
        {
            // if contains id/ID - remove it and make singular
            result = Regex.Replace(result, @"\s*\bid\b", "", RegexOptions.IgnoreCase);
            // singularize TODO use external lib to handle all cases
            result = Regex.Replace(result, @"(\S)(?:ies)\s*$", "$1y", RegexOptions.IgnoreCase); // -ies -> -y
            result = Regex.Replace(result, @"(\S)(?:es)\s*$", "$1e", RegexOptions.IgnoreCase); // -es -> -e
            result = Regex.Replace(result, @"(\S)(?:s)\s*$", "$1", RegexOptions.IgnoreCase); // remove -s at the end
        }

        result = result.Trim();
        return result;
    }

    // convert c/snake style name to CamelCase
    // system_name => SystemName
    // system_name_123 => SystemName123
    public static string nameCamelCase(string str)
    {
        return Regex.Replace(str, @"(?:^|_)([a-z0-9])", m => m.Groups[1].Value.ToUpper());
    }

    public static string Right(string str, int len)
    {
        if (string.IsNullOrEmpty(str)) return "";
        if (str.Length <= len)
            return str;
        else
            return str[^len..];
    }

    //from https://docs.microsoft.com/en-us/dotnet/standard/io/how-to-copy-directories
    public static void CopyDirectory(string sourceDirName, string destDirName, bool isCopyRecursive)
    {
        // Get the subdirectories for the specified directory.
        DirectoryInfo dir = new(sourceDirName);

        if (!dir.Exists)
        {
            throw new DirectoryNotFoundException(
                "Source directory does not exist or could not be found: "
                + sourceDirName);
        }

        // If the destination directory doesn't exist, create it.
        Directory.CreateDirectory(destDirName);

        // Get the files in the directory and copy them to the new location.
        foreach (FileInfo file in dir.GetFiles())
        {
            string tempPath = Path.Combine(destDirName, file.Name);
            // Copy only not existing files to prevent overwriting and prevent exception by copying config,json which is already generated
            if (!File.Exists(tempPath))
                file.CopyTo(tempPath, false);
        }

        // If copying subdirectories, copy them and their contents to new location.
        if (isCopyRecursive)
        {
            foreach (DirectoryInfo subdir in dir.GetDirectories())
            {
                string tempPath = Path.Combine(destDirName, subdir.Name);
                CopyDirectory(subdir.FullName, tempPath, isCopyRecursive);
            }
        }
    }

    /// work with Cookies
    public static void createCookie(FW fw, string name, string value, long exp_sec)
    {
        var options = new CookieOptions()
        {
            Path = "/",
            Expires = new DateTimeOffset(DateTime.Now.AddSeconds(exp_sec))
        };
        fw.response.Cookies.Append(name, value, options);
    }

    public static string getCookie(FW fw, string name)
    {
        return fw.request.Cookies.TryGetValue(name, out var cookie) ? cookie.toStr() : string.Empty;
    }

    public static void deleteCookie(FW fw, string name)
    {
        fw.response.Cookies.Delete(name);
    }

    public static void prepareRowsHeaders(FwList rows, FwList headers)
    {
        if (rows.Count > 0)
        {
            if (headers.Count == 0 && rows[0] is FwDict firstRow)
            {
                var keys = firstRow.Keys
                    .Where(k => k.Length > 0)
                    .ToArray();
                foreach (var key in keys)
                    headers.Add(new FwDict() { { "field_name", key } });
            }

            foreach (FwDict row in rows)
            {
                FwList cols = [];
                foreach (FwDict hf in headers)
                {
                    var fieldname = hf["field_name"].toStr();
                    cols.Add(new FwDict()
                    {
                        {"row",row},
                        {"field_name",fieldname},
                        {"data", row.TryGetValue(fieldname, out object? value) ? value : null}
                    });
                }
                row["cols"] = cols;
            }
        }
    }

    /// <summary>
    /// Reads file content, returning empty string when the file is missing or unreadable.
    /// </summary>
    public static string getFileContent(string filename)
    {
        return getFileContent(filename, out _);
    }

    /// <summary>
    /// Reads file content and exposes read failures through the output exception.
    /// </summary>
    public static string getFileContent(string filename, out Exception? error)
    {
        error = null;
        string result = "";

        //For Windows - replace Unix-style separators / to \
        if (FwConfig.path_separator == '\\')
            filename = filename.Replace('/', FwConfig.path_separator);

        if (!File.Exists(filename))
            return result;

        try
        {
            result = File.ReadAllText(filename);
        }
        catch (Exception ex)
        {
            error = ex;
        }
        return result;
    }

    /// <summary>
    /// Reads file lines, returning an empty array when the file is missing or unreadable.
    /// </summary>
    public static string[] getFileLines(string filename)
    {
        return getFileLines(filename, out _);
    }

    /// <summary>
    /// Reads file lines and exposes read failures through the output exception.
    /// </summary>
    public static string[] getFileLines(string filename, out Exception? error)
    {
        error = null;
        string[] result = [];
        try
        {
            result = File.ReadAllLines(filename);
        }
        catch (Exception ex)
        {
            error = ex;
        }
        return result;
    }

    /// <summary>
    /// replace or append file content
    /// </summary>
    /// <param name="isAppend">False by default </param>
    public static void setFileContent(string filename, ref string fileData, bool isAppend = false)
    {
        //For Windows - replace Unix-style separators / to \
        if (FwConfig.path_separator == '\\')
            filename = filename.Replace('/', FwConfig.path_separator);

        using (StreamWriter sw = new(filename, isAppend))
        {
            sw.Write(fileData);
        }
    }

}
