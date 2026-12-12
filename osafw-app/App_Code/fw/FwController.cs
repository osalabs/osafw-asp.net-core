// Fw Controller base class

// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2021 Oleg Savchuk www.osalabs.com

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;

namespace osafw;

public abstract partial class FwController
{
    public static int access_level = Users.ACL_VISITOR; // 0 (public access), 1(min logged level), 100(max admin level)

    public static string route_default_action = ""; // supported values - "" (use Default Parser for unknown actions), Index (use IndexAction for unknown actions), Show (assume action is id and use ShowAction)
    public string route_onerror = ""; //route redirect action name in case ApplicationException occurs in current route, if empty - 500 error page returned

    public string base_url = string.Empty;               // base url for the controller
    public string base_url_suffix = string.Empty;        // additional base url suffix
    public string template_basedir = "";  // templates base dir for the controller, if not set - [/route_prefix]/route_controller used

    public FwDict form_new_defaults = [];   // optional, defaults for the fields in new form, overridden by item passed from request
    public string required_fields = string.Empty;        // optional, default required fields, space-separated
    public string save_fields = string.Empty;            // required, fields to save from the form to db, space-separated
    public string save_fields_checkboxes = string.Empty; // optional, checkboxes fields to save from the form to db, qw string: "field|def_value field2|def_value2"

    protected FW fw = null!;
    protected DB db = null!;
    protected FwModel model0 = null!;
    protected FwDict config = [];                  // controller config, loaded from template dir/config.json
    protected FwDict access_actions_to_permissions = []; // optional, controller-level custom actions to permissions mapping for role-based access checks, e.g. "UIMain" => Permissions.PERMISSION_VIEW . Can also be used to override default actions to permissions

    protected string list_view = string.Empty;                  // table/view to use in list sql, if empty model0.table_name used
    protected string list_fields = "*";          // comma-separated and quoted list of fields to select in list sql
    protected string list_orderby = string.Empty;               // orderby for the list screen
    protected FwDict list_filter = [];             // filter values for the list screen
    protected FwDict list_filter_search = [];      // filter for the search columns from reqh("search")
    protected FwDict list_where_params = [];       // any sql params for the list_where
    protected string list_where = " 1=1 ";       // where to use in list sql, default is non-deleted records (see setListSearch() )
    protected long list_count;                    // count of list rows returned from db
    protected FwList list_rows = [];               // Rows for the list view.
    protected FwList list_headers = [];            // list headers with misc meta info per column
    protected FwList list_pager = [];              // pager for the list from FormUtils.getPager
    protected int list_pagesize_export = 10000;  // max pagesize for export (to avoid memory issues on large exports), override in controller if needed
    protected string list_sortdef = string.Empty;               // required for Index, default list sorting: name asc|desc
    protected FwDict list_sortmap = [];            // required for Index, sortmap fields
    protected FwDict? list_user_view;          // optional, user view settings for the list screen from UserViews model
    protected string search_fields = string.Empty;              // optional, search fields, space-separated
                                                                // fields to search via $s=list_filter["s"), ] - means exact match, not "like"

    // editable list support
    protected bool is_dynamic_index_edit = false;
    protected bool is_list_edit = false;         // true if requested list edit mode and it's allowed by is_dynamic_index_edit

    public string export_format = "";            // empty or "csv" or "xls" (set from query string "export") - export format for IndexAction
    protected string export_filename = "export"; // default filename for export, without extension

    // support of customizable view list
    // map of fileld names to screen names
    protected bool is_dynamic_index = false;     // true if controller has dynamic IndexAction, then define below:
    protected string view_list_defaults = "";    // qw list of default columns
    protected FwDict view_list_map = [];           // list of all available columns fieldname|visiblename
    protected string view_list_custom = "";      // qw list of custom-formatted fields for the list_table
    protected string view_list_custom_trusted = ""; // qw list of custom fields allowed to render trusted raw HTML
    protected FwDict list_calculated_fields = []; // calculated field => source fields required to calculate it
    protected FwDict list_calculated_dependency_fields_added = []; // source fields added only for the current list projection

    protected bool is_dynamic_show = false;      // true if controller has dynamic ShowAction, requires "show_fields" to be defined in config.json
    protected bool is_dynamic_showform = false;  // true if controller has dynamic ShowFormAction, requires "showform_fields" to be defined in config.json
    protected string form_tab = "";              // current tab in the form

    protected bool is_userlists = false;         // true if controller should support UserLists
    protected bool is_activity_logs = false;     // true if controller should support ActivityLogs

    protected bool is_readonly = false;          // true if user is readonly, no actions modifying data allowed

    protected string route_return = FW.ACTION_SHOW_FORM; // FW.ACTION_SHOW or _INDEX to return (usually after SaveAction, default ACTION_SHOW_FORM)
    protected string return_url = string.Empty;          // url to return after SaveAction successfully completed, passed via request
    protected string return_title = string.Empty;        // title for the return_url origin, passed via request
    protected string related_id = string.Empty;          // related id, passed via request. Controller should limit view to items related to this id
    protected string related_field_name = string.Empty;  // if set (in Controller) and $related_id passed - list will be filtered on this field

    protected FwDict rbac = [];               // RBAC for the current user, read in init()

    private const string ControllerConfigCacheKeyPrefix = "fw:controller-config:";

    protected FwController(FW? fw = null)
    {
        if (fw != null)
        {
            this.fw = fw;
            this.db = fw.db;
        }
    }

    public virtual void init(FW fw)
    {
        this.fw = fw;
        this.db = fw.db;

        is_readonly = fw.model<Users>().isReadOnly();

        var requested_return_url = reqs("return_url");
        return_url = Utils.isAppUrl(requested_return_url, fw.config("ROOT_DOMAIN").toStr()) ? requested_return_url : string.Empty;
        return_title = return_url.Length > 0 ? reqs("return_title") : string.Empty;
        related_id = reqs("related_id");
        form_tab = reqs("tab");
        export_format = reqs("export");

        rbac = fw.model<Users>().getRBAC();
    }

    // load controller config (usually from config.json) with caching based on file last write time
    public virtual FwDict getControllerConfigCached(string full_path)
    {
        var lastWriteTimeUtc = System.IO.File.GetLastWriteTimeUtc(full_path);

        var cacheKey = ControllerConfigCacheKeyPrefix + full_path.ToLowerInvariant();
        if (FwCache.getValue(cacheKey) is FwDict cached &&
            cached["lastWriteTimeUtc"] is DateTime cachedWriteTime &&
            cachedWriteTime == lastWriteTimeUtc &&
            cached["template"] is FwDict cachedTemplate
            )
        {
            return Utils.cloneHashDeep(cachedTemplate) ?? []; // CACHE HIT - return a clone of the cached template
        }

        // CACHE MISS - load from file
        var parsedObj = Utils.jsonDecodeOrThrow(Utils.getFileContent(full_path));
        if (parsedObj is not FwDict parsed)
            throw new ApplicationException("Controller Config is invalid, check json in templates: " + full_path);

        // store a pristine copy so subsequent loads can reuse the parsed structure without re-reading JSON
        var cacheEntry = new FwDict
        {
            ["lastWriteTimeUtc"] = lastWriteTimeUtc,
            ["template"] = parsed,
        };
        FwCache.setValue(cacheKey, cacheEntry, 3600);

        return Utils.cloneHashDeep(parsed) ?? [];
    }

    // load controller config from json in template dir (based on base_url)
    public virtual void loadControllerConfig(string config_filename = "config.json")
    {
        if (string.IsNullOrEmpty(base_url))
        {
            // silent fail as it could happen for virtual controllers
            logger(LogLevel.TRACE, "no base_url set, cannot load config");
            return;
        }

        var conf_file0 = base_url.ToLower() + "/" + config_filename;
        logger(LogLevel.TRACE, "loading config from:", conf_file0);

        var conf_file = fw.config("template") + "/" + conf_file0;
        if (!System.IO.File.Exists(conf_file))
            throw new ApplicationException("Controller Config file not found in templates: " + conf_file0);

        var config = getControllerConfigCached(conf_file) ?? throw new ApplicationException("Controller Config is invalid, check json in templates: " + conf_file0);
        loadControllerConfig(config);
    }

    public virtual void loadControllerConfig(FwDict config)
    {
        this.config = config;
        // logger("loaded config:")
        // logger(config)

        if (config["is_readonly"].toBool())
            is_readonly = true;

        var model_name = config["model"].toStr();
        if (!string.IsNullOrEmpty(model_name))
            model0 = fw.model(model_name);

        // check/conv to str
        required_fields = config["required_fields"].toStr();
        is_userlists = config["is_userlists"].toBool();

        // save_fields could be defined as qw string - check and convert
        var save_fields_raw = config["save_fields"];
        if (save_fields_raw is IList list)
            save_fields = Utils.qwRevert(list); // not optimal, but simplest for now
        else
            save_fields = save_fields_raw.toStr();

        form_new_defaults = config["form_new_defaults"] as FwDict ?? [];

        // save_fields_checkboxes could be defined as qw string - check and convert
        var save_fields_checkboxes_raw = config["save_fields_checkboxes"];
        if (save_fields_checkboxes_raw is IDictionary dictionary)
            save_fields_checkboxes = Utils.qhRevert(dictionary); // not optimal, but simplest for now
        else
            save_fields_checkboxes = save_fields_checkboxes_raw.toStr();

        search_fields = config["search_fields"].toStr();
        list_sortdef = config["list_sortdef"].toStr();

        var list_sortmap_raw = config["list_sortmap"];
        if (list_sortmap_raw is IDictionary)
            list_sortmap = (FwDict)list_sortmap_raw;
        else
            list_sortmap = Utils.qh(config["list_sortmap"].toStr());

        related_field_name = config["related_field_name"].toStr();

        list_view = config["list_view"].toStr();

        is_dynamic_index = config["is_dynamic_index"].toBool();
        if (is_dynamic_index)
        {
            // Whoah! list view is dynamic
            view_list_defaults = config["view_list_defaults"].toStr();

            // Accept either a field map or a space-separated field list.
            var raw_view_list_map = config["view_list_map"];
            if (raw_view_list_map is IDictionary)
                view_list_map = (FwDict)raw_view_list_map;
            else
                view_list_map = Utils.qh(raw_view_list_map.toStr());

            view_list_custom = config["view_list_custom"].toStr();
            view_list_custom_trusted = config["view_list_custom_trusted"].toStr();
        }

        is_dynamic_index_edit = config["is_dynamic_index_edit"].toBool();
        if (is_dynamic_index_edit)
        {
            //combine with request param
            if (Utils.isEmpty(req("is_list_edit")))
                is_list_edit = is_dynamic_index_edit;
            else
                is_list_edit = reqb("is_list_edit") && is_dynamic_index_edit;

            if (is_list_edit)
            {
                //list edit is on - override view used for list
                var list_edit = config["list_edit"].toStr();
                if (!Utils.isEmpty(list_edit))
                    list_view = list_edit;

                //override list defaults if set
                if (!Utils.isEmpty(config["edit_list_defaults"]))
                    view_list_defaults = config["edit_list_defaults"].toStr();

                //override list map if set
                if (!Utils.isEmpty(config["edit_list_map"]))
                {
                    var raw_edit_list_map = config["edit_list_map"];
                    if (raw_edit_list_map is IDictionary)
                        view_list_map = (FwDict)raw_edit_list_map;
                    else
                        view_list_map = Utils.qh(raw_edit_list_map.toStr());
                }
            }
        }

        list_calculated_fields = [];

        //common for both dynamic index and index_edit
        if (is_dynamic_index || is_dynamic_index_edit && is_list_edit)
        {
            object? calculated = config["list_calculated_fields"];
            if (!config.ContainsKey("list_calculated_fields") && config["store"] is FwDict store)
            {
                // Only the old client-store dictionary uses source => calculated names.
                calculated = store["list_calculated_fields"];
                if (calculated is IDictionary legacy)
                {
                    FwDict adapted = [];
                    foreach (DictionaryEntry entry in legacy)
                    {
                        var field = entry.Value.toStr();
                        if (!adapted.ContainsKey(field)) adapted[field] = new StrList();
                        ((StrList)adapted[field]!).Add(entry.Key.toStr());
                    }
                    calculated = adapted;
                }
            }
            list_calculated_fields = normalizeListCalculatedFields(calculated);
            if (list_sortmap.Count == 0)
                list_sortmap = getViewListSortmap(); // just add all fields from view_list_map if no list_sortmap in config
            if (search_fields == "")
                search_fields = getViewListUserFields(); // just search in all visible fields if no specific fields defined
        }

        is_dynamic_show = config["is_dynamic_show"].toBool();
        is_dynamic_showform = config["is_dynamic_showform"].toBool();

        route_return = config["route_return"].toStr();
    }

    /// <summary>
    /// Block mutating controller actions when the current controller instance is read-only.
    /// </summary>
    /// <exception cref="AuthException">Thrown when the user or controller config marks the controller read-only.</exception>
    public virtual void checkReadOnly()
    {
        if (is_readonly)
            throw new AuthException();
    }

    public bool isGet()
    {
        return (fw.route.method == "GET");
    }

    public bool isPatch()
    {
        return (fw.route.method == "PATCH");
    }

    // set of helper functions to return string, integer, date values from request (fw.FORM)

    /// <summary>
    /// Reads a raw request form value, returning the supplied default when missing.
    /// </summary>
    public object? req(string iname, object? def = null)
    {
        return fw.FORM[iname] ?? def;
    }

    /// <summary>
    /// Reads a request form value as <see cref="FwDict"/>, returning an empty dictionary when absent or wrong-shaped.
    /// </summary>
    public FwDict reqh(string iname)
    {
        if (fw.FORM[iname] is FwDict hf)
            return hf;
        else
            return [];
    }

    /// <summary>
    /// Reads a request form value as a string with default fallback.
    /// </summary>
    public string reqs(string iname, string def = "")
    {
        return fw.FORM[iname].toStr(def);
    }

    /// <summary>
    /// Reads a request form value as an integer with default fallback.
    /// </summary>
    public int reqi(string iname, int def = 0)
    {
        return fw.FORM[iname].toInt(def);
    }

    /// <summary>
    /// Reads a request form value as a nullable date with default fallback.
    /// </summary>
    public DateTime? reqd(string iname, DateTime? def = null)
    {
        return fw.FORM[iname].toDateOrNull() ?? def;
    }

    /// <summary>
    /// Reads a request form value as a boolean with default fallback.
    /// </summary>
    public bool reqb(string iname, bool def = false)
    {
        return fw.FORM.TryGetValue(iname, out object? value) ? value.toBool() : def;
    }

    public void rw(string str)
    {
        fw.rw(str);
    }

    // methods from fw - just for a covenience, so no need to use "fw.", as they are used quite frequently
    public void logger(params object?[] args)
    {
        fw.logger(args);
    }
    public void logger(LogLevel level, params object?[] args)
    {
        fw.logger(level, args);
    }

    public virtual void checkXSS()
    {
        if (fw.Session("XSS") != reqs("XSS"))
            throw new AuthException("XSS Error. Reload the page or try to re-login");
    }

    /// <summary>
    /// Enforces the POST method and validates the current XSS token for custom mutating actions.
    /// </summary>
    /// <remarks>
    /// Custom action routes can otherwise be reached with GET, so callers should use this before performing side effects.
    /// </remarks>
    /// <exception cref="AuthException">Thrown when the request method is not POST or the XSS token is invalid.</exception>
    public virtual void enforcePost() => enforceMethod("POST");

    /// <summary>Enforces an allowed route method and validates the XSS token for write methods.</summary>
    /// <remarks>POST forms may override their method to PUT, PATCH or DELETE. Safe HTTP requests cannot use a write override.</remarks>
    public virtual void enforceMethod(params string[] methods)
    {
        var method = fw.route.method.ToUpperInvariant();
        var transport = fw.request.Method.ToUpperInvariant();
        var is_allowed = methods.Any(value => string.Equals(value, method, StringComparison.OrdinalIgnoreCase));
        var is_write = method is "POST" or "PUT" or "PATCH" or "DELETE";
        var is_override = transport == "POST" && (method == "PUT" || method == "PATCH" || method == "DELETE");
        if (!is_allowed || (transport != method && !is_override))
            throw new AuthException();

        if (is_write)
            checkXSS();
    }

    /// <summary>
    /// Resolves request and saved filters, applies paging defaults and stores the result for this session.
    /// An explicit dofilter request skips the usual merge with the previous filter.
    /// Paging defaults to page zero and <see cref="FormUtils.MAX_PAGE_ITEMS"/> rows.
    /// </summary>
    /// <example><c>var filters = initFilter(); int page = filters["pagenum"].toInt();</c></example>
    public virtual FwDict initFilter(string? session_key = null)
    {
        FwDict f = reqh("f");

        session_key ??= "_filter_" + fw.G["controller.action"];

        FwDict sfilter = fw.SessionDict(session_key) ?? [];
        FwDict? saved_filter_search = null;
        void clearUserFilter()
        {
            f.Remove("userfilters_id");
            f.Remove("userfilter");
        }

        // if not forced filter - merge form filters to session filters
        bool is_dofilter = fw.FORM.ContainsKey("dofilter");
        if (!is_dofilter)
        {
            Utils.mergeHash(sfilter, f);
            f = sfilter;
            if (f["userfilter"] is FwDict uf)
            {
                if (uf["is_system"].toBool() || uf["add_users_id"].toInt() != fw.userId)
                    clearUserFilter();
            }
            else if (f["userfilters_id"].toInt() > 0)
            {
                clearUserFilter();
            }
        }
        else
        {
            // check if we need to load user filer
            var userfilters_id = reqi("userfilters_id");
            if (userfilters_id > 0)
            {
                var uf = fw.model<UserFilters>().oneAvail(userfilters_id);
                if (uf.Count > 0)
                {
                    if (Utils.jsonDecode(uf["idesc"]) is FwDict f1)
                    {
                        if (f1["f"] is FwDict fSplit && f1["search"] is FwDict searchSplit)
                        {
                            f = fSplit;
                            saved_filter_search = searchSplit;
                        }
                        else
                        {
                            f = f1;
                        }
                    }
                    if (!uf["is_system"].toBool())
                    {
                        f["userfilters_id"] = userfilters_id; // set filter id (for edit/delete) only if not system
                        f["userfilter"] = uf;
                    }
                    else
                    {
                        clearUserFilter();
                    }
                }
                else
                {
                    clearUserFilter();
                }
            }
            else
            {
                // check if we have some filter loaded
                userfilters_id = f["userfilters_id"].toInt();
                if (userfilters_id > 0)
                {
                    // just ned info on this filter
                    var uf = fw.model<UserFilters>().oneAvail(userfilters_id);
                    if (uf.Count > 0)
                        f["userfilter"] = uf;
                    else
                        clearUserFilter();
                }
            }
        }

        // paging
        f["pagenum"] = f["pagenum"].toInt(); //sets default to 0 if no value or non-numeric
        f["pagesize"] = f["pagesize"].toInt(FormUtils.MAX_PAGE_ITEMS);

        // save in session for later use
        fw.SessionDict(session_key, f);

        this.list_filter = f;

        // advanced search
        string session_key_search = "_filtersearch_" + fw.G["controller.action"];
        list_filter_search = reqh("search");
        if (saved_filter_search != null)
        {
            list_filter_search = saved_filter_search;
            fw.SessionDict(session_key_search, list_filter_search);
        }
        else if (list_filter_search.Count == 0 && !is_dofilter)
        {
            //read from session
            list_filter_search = fw.SessionDict(session_key_search) ?? [];
        }
        else
        {
            //remember in session
            fw.SessionDict(session_key_search, list_filter_search);
        }

        return f;
    }

    /// <summary>
    /// clears list_filter and related session key
    /// </summary>
    public virtual void clearFilter(string? session_key = null)
    {
        FwDict f = [];
        session_key ??= "_filter_" + fw.G["controller.action"];
        fw.SessionDict(session_key, f);
        fw.SessionDict("_filtersearch_" + fw.G["controller.action"], []);
        this.list_filter = f;
        this.list_filter_search = [];
    }

    /// <summary>
    /// Adds request-owned structured form feedback. An empty field represents a form-wide issue, and at least one
    /// of code or message is required. A later issue with the same severity, field, and row replaces the earlier
    /// entry. Plain controllers must call <see cref="validateCheckResult"/> before writing. Explicit attempted
    /// values must be safe to return to the client; Dynamic/Vue controllers additionally require field-level opt-in
    /// and exclude sensitive control types.
    /// </summary>
    protected virtual void addFormIssue(
        string severity,
        string field,
        string? code = null,
        string? message = null,
        string? tab = null,
        string? row_id = null,
        object? attempted_value = null)
    {
        if (severity != FW.ISSUE_ERROR && severity != FW.ISSUE_WARNING)
            throw new ArgumentException($"Unsupported form issue severity: {severity}", nameof(severity));

        code = string.IsNullOrWhiteSpace(code) ? null : code;
        message = string.IsNullOrWhiteSpace(message) ? null : message;
        if (code == null && message == null)
            throw new ArgumentException("A form issue requires a code or message.", nameof(code));

        message ??= formIssueMessage(code!);

        var existingIndex = fw.FormIssues.FindIndex(existing =>
            existing["severity"].toStr() == severity
            && existing["field"].toStr() == field
            && existing["row_id"].toStr() == row_id.toStr());

        var issue = new FwDict
        {
            ["severity"] = severity,
            ["field"] = field,
            ["message"] = message,
        };
        if (code != null)
            issue["code"] = code;
        if (!string.IsNullOrEmpty(tab))
            issue["tab"] = tab;
        if (!string.IsNullOrEmpty(row_id))
            issue["row_id"] = row_id;
        if (attempted_value != null)
            issue["value"] = attempted_value;

        if (existingIndex >= 0)
            fw.FormIssues[existingIndex] = issue;
        else
            fw.FormIssues.Add(issue);
    }

    protected void addFormError(string field, string? code = null, string? message = null,
        string? tab = null, string? row_id = null, object? attempted_value = null)
    {
        addFormIssue(FW.ISSUE_ERROR, field, code, message, tab, row_id, attempted_value);
    }

    protected void addFormWarning(string field, string? code = null, string? message = null,
        string? tab = null, string? row_id = null, object? attempted_value = null)
    {
        addFormIssue(FW.ISSUE_WARNING, field, code, message, tab, row_id, attempted_value);
    }

    protected string formIssueMessage(string code)
    {
        var message = FormUtils.selectTplName("/common/form/validation-messages.sel", code);
        return message.Length > 0 ? fw.parsePageInstance().langMap(message) : code;
    }

    /// <summary>
    /// Validates that required fields are non-empty.
    /// </summary>
    /// <param name="id">id of the record, 0 if new record to add (for existing records - do not require fields not present in item)</param>
    /// <param name="item">fields/values to validate</param>
    /// <param name="fields">field names required to be non-empty (trim used)</param>
    /// <param name="form_errors">optional - form errors to fill</param>
    /// <returns>true if all required field names non-empty</returns>
    /// <remarks>A supplied dictionary remains local. Otherwise request-owned REQUIRED form issues are added.</remarks>
    public virtual bool validateRequired(int id, FwDict item, IList fields, FwDict? form_errors = null)
    {
        bool result = true;

        if (fields.Count > 0)
        {
            item ??= []; // if item is null - make it empty hash
            var is_new = (id == 0);
            foreach (string fld in fields)
            {
                var is_fld_exists = item.ContainsKey(fld);
                if (!is_new && !is_fld_exists)
                    continue; // for existing records - do not require fields not present in item (so we can update only some fields)

                var fldValue = item[fld].toStr();
                if (!string.IsNullOrEmpty(fld) && (!is_fld_exists || string.IsNullOrEmpty(fldValue.Trim())))
                {
                    result = false;
                    if (form_errors != null)
                        form_errors[fld] = true;
                    else
                        addFormError(fld, "REQUIRED");
                }
            }
        }
        //else - no required fields defined - valid

        return result;
    }
    // same as above but fields param passed as a qw string
    public virtual bool validateRequired(int id, FwDict item, string fields)
    {
        return validateRequired(id, item, Utils.qw(fields));
    }

    /// <summary>
    /// Throws when collected error issues or an external validation failure block persistence.
    /// </summary>
    /// <param name="result">External validation result to combine with collected form errors.</param>
    public virtual void validateCheckResult(bool result = true)
    {
        var isErrorPresent = fw.FormIssues.Any(issue => issue["severity"].toStr() == FW.ISSUE_ERROR);
        if (!result && !isErrorPresent)
            addFormError(string.Empty, "INVALID");

        if (!result || isErrorPresent)
        {
            logger(LogLevel.DEBUG, "Validation failed:", fw.getFormErrors());
            throw new ValidationException();
        }

    }

    /// <summary>
    /// Resolves list sort field/direction from request filters, sort map, and default sort.
    /// </summary>
    public virtual void setListSorting()
    {
        if (this.list_sortdef.Length == 0)
            throw new Exception("No default sort order defined, define in list_sortdef");
        if (this.list_sortmap.Count == 0)
            throw new Exception("No sort order mapping defined, define in list_sortmap");

        string sortby = this.list_filter["sortby"].toStr();
        string sortdir = this.list_filter["sortdir"].toStr();

        string sortdef_field = string.Empty;
        string sortdef_dir = string.Empty;
        Utils.split2(" ", this.list_sortdef, ref sortdef_field, ref sortdef_dir);

        // validation/mapping
        if (string.IsNullOrEmpty(sortby))
            sortby = sortdef_field;
        if (sortdir != "desc" && sortdir != "asc")
            sortdir = sortdef_dir;

        string orderby = this.list_sortmap[sortby].toStr().Trim();
        if (string.IsNullOrEmpty(orderby))
            throw new Exception("No orderby defined for [" + sortby + "], define in list_sortmap");

        this.list_filter["sortby"] = sortby;
        this.list_filter["sortdir"] = sortdir;

        this.list_orderby = FormUtils.sqlOrderBy(db, sortby, sortdir, list_sortmap);
    }

    /// <summary>
    /// Adds keyword search predicates to <c>list_where</c> using the configured OR/AND search-field groups.
    /// </summary>
    /// <remarks>Example: <c>field1 field2,!field3 field4</c> means field1 contains the term, or field2 contains it while field3 equals it, or field4 contains it.</remarks>
    public virtual void setListSearch()
    {
        string s = this.list_filter["s"].toStr().Trim();
        if (!string.IsNullOrEmpty(s) && !string.IsNullOrEmpty(this.search_fields))
        {
            var is_subquery = false;
            string list_table_name = list_view;
            if (string.IsNullOrEmpty(list_table_name))
                list_table_name = model0.table_name;
            else
                // list_table_name could contain subquery as "(...) t" - detect it (contains whitespace)
                is_subquery = Regex.IsMatch(list_table_name, @"\s");

            string like_s = "%" + s + "%";

            string[] afields = Utils.qw(this.search_fields); // OR fields delimited by space
            StrList searchGroups = [];
            for (int i = 0; i <= afields.Length - 1; i++)
            {
                string[] afieldsand = afields[i].Split(","); // AND fields delimited by comma
                StrList searchFieldsAnd = [];

                for (int j = 0; j <= afieldsand.Length - 1; j++)
                {
                    string fand = afieldsand[j];
                    var fieldname = fand.TrimStart('!');
                    if (fieldname.Length == 0 || isListCalculatedField(fieldname))
                        continue;

                    string param_name = "list_search_" + i + "_" + j;
                    if (fand.StartsWith('!'))
                    {
                        // exact match
                        fand = fand.Substring(1);
                        if (is_subquery)
                        {
                            // for subqueries - just use string quoting, but convert to number (so only numeric search supported in this case)
                            list_where_params[param_name] = s.toLong();
                        }
                        else
                        {
                            var ft = db.schemaFieldType(list_table_name, fand);
                            if (ft == "int")
                                list_where_params[param_name] = s.toLong();
                            else if (ft == "float")
                                list_where_params[param_name] = s.toFloat();
                            else if (ft == "decimal")
                                list_where_params[param_name] = s.toDecimal();
                            else
                                list_where_params[param_name] = s;
                        }
                        searchFieldsAnd.Add(db.qid(fand) + " = @" + param_name);
                    }
                    else
                    {
                        // like match
                        searchFieldsAnd.Add(db.qid(fand) + " LIKE @" + param_name);
                        list_where_params[param_name] = like_s;
                    }
                }
                if (searchFieldsAnd.Count > 0)
                    searchGroups.Add(string.Join(" and ", searchFieldsAnd));
            }
            if (searchGroups.Count > 0)
                list_where += " and (" + string.Join(" or ", searchGroups) + ")";
        }

        setListSearchUserList();

        if (!string.IsNullOrEmpty(related_id) && !string.IsNullOrEmpty(related_field_name))
        {
            list_where += " and " + db.qid(related_field_name) + "=@related_field_name";
            list_where_params["related_field_name"] = related_id;
        }

        setListSearchAdvanced();
    }

    public virtual void setListSearchUserList()
    {
        if (!Utils.isEmpty(list_filter["userlist"]))
        {
            list_where += " and id IN (select ti.item_id from " + db.qid(fw.model<UserLists>().table_items) + " ti where ti.user_lists_id=@user_lists_id and ti.add_users_id=@userId) ";
            list_where_params["user_lists_id"] = db.qi(list_filter["userlist"]);
            list_where_params["userId"] = fw.userId;
        }
    }


    /// <summary>
    /// Adds advanced per-column search predicates, including exact/empty, inequality, contains, numeric, and date comparisons.
    /// </summary>
    public virtual void setListSearchAdvanced()
    {
        // advanced search
        FwDict hsearch = list_filter_search;
        foreach (string fieldname in hsearch.Keys)
        {
            string value = hsearch[fieldname].toStr();
            if (string.IsNullOrEmpty(value) || isListCalculatedField(fieldname) || (is_dynamic_index && !view_list_map.ContainsKey(fieldname)))
                continue;

            appendListSearchAdvancedField(fieldname, value);
        }
    }

    /// <summary>
    /// Appends the legacy string-syntax predicate for one submitted list search field.
    /// </summary>
    protected virtual void appendListSearchAdvancedField(string fieldname, string value)
    {
        var qfieldname = db.qid(fieldname);
        var fieldname_sql = db.sqlTextExpr(qfieldname);
        var fieldname_sql_num = db.sqlNumberExpr(qfieldname);
        var fieldname_sql_date = db.sqlDateExpr(qfieldname); //for date search

        string op = value[..1];
        string op2 = value.Length >= 2 ? value[..2] : string.Empty;

        string v = value[1..];
        if (op2 == "!=" || op2 == "<=" || op2 == ">=")
            v = value[2..];

        var qv = db.q(v); // quoted value
        if (DateUtils.isDateStr(v))
        {
            //if input looks like a date - compare as date
            fieldname_sql = fieldname_sql_date;
            qv = db.q(DateUtils.Str2SQL(v, fw.userDateFormat));
        }
        else
        {
            if (op2 == "<=" || op == "<" || op2 == ">=" || op == ">")
            {
                //numerical comparison
                fieldname_sql = fieldname_sql_num;
                qv = db.qdec(v).toStr();
            }
        }

        string op_value = op2 switch
        {
            // first - check for 2-char operators
            "!=" => $" <> {qv}",
            "<=" => $" <= {qv}",
            ">=" => $" >= {qv}",
            _ => op switch
            {
                "=" => $" = {qv}",
                "<" => $" < {qv}",
                ">" => $" > {qv}",
                "!" => $" NOT LIKE {db.q($"%{v}%")}",
                "^" => $" LIKE {db.q($"{v}%")}",
                "$" => $" LIKE {db.q($"%{v}")}",
                _ => $" LIKE {db.q($"%{value}%")}",//default is just LIKE/contains
            },// then check for 1-char operators
        };
        list_where += $" AND {fieldname_sql} {op_value}";
    }

    /// <summary>
    /// Applies status filtering, hiding deleted rows by default and limiting trash views to site admins.
    /// </summary>
    public virtual void setListSearchStatus()
    {
        if (!string.IsNullOrEmpty(model0.field_status))
        {
            if (!Utils.isEmpty(this.list_filter["status"]))
            {
                var status = this.list_filter["status"].toInt();
                // if want to see trashed and not admin - just show active
                if (status == FwModel.STATUS_DELETED & !fw.model<Users>().isAccessLevel(Users.ACL_SITEADMIN))
                    status = 0;
                this.list_where += " and " + db.qid(model0.field_status) + "=@status";
                this.list_where_params["status"] = status;
            }
            else
            {
                this.list_where += " and " + db.qid(model0.field_status) + "<>@status";
                this.list_where_params["status"] = FwModel.STATUS_DELETED;// by default - show all non-deleted
            }
        }
    }

    // get count of rows from db
    public virtual void getListCount(string lv = "")
    {
        string list_view_name = (!string.IsNullOrEmpty(lv) ? lv : this.list_view);
        var qlist_view_name = list_view_name.StartsWith('(') ? list_view_name : db.qid(list_view_name); // don't quote if list_view is a subquery (starting with parentheses)

        this.list_count = db.valuep($"select count(*) from {qlist_view_name} where {list_where}", list_where_params).toLong();
    }

    // get list of rows from db
    public virtual DBList getListRowsQuery(int offset = 0, int limit = -1)
    {
        var qlist_view_name = list_view.StartsWith('(') ? list_view : db.qid(list_view); // don't quote if list_view is a subquery (starting with parentheses)

        return db.selectRaw(list_fields, qlist_view_name, list_where, list_where_params, list_orderby, offset, limit);
    }

    public virtual StrList getListIds(string list_view = "")
    {
        var sql = $"SELECT {model0.field_id} FROM {list_view} WHERE {list_where} ORDER BY {list_orderby}";
        return db.colp(sql, list_where_params);
    }

    protected virtual void initListForPrevNext()
    {
        initFilter("_filter_" + fw.G["controller"] + ".Index");

        setListSorting();
        setListSearch();
        setListSearchStatus();
    }

    protected virtual string buildPrevNextUrl(int id, bool is_edit)
    {
        var url = base_url + "/" + id;
        if (is_edit)
            url += "/edit";
        if (related_id.Length > 0)
            url = Utils.addUrlQueryParam(url, "related_id", related_id);

        return Utils.addReturnUrlQuery(url, return_url, return_title);
    }

    protected virtual FwDict buildPrevNextRedirect(string form_id)
    {
        var id = form_id.toInt();
        if (id == 0)
            return new FwDict { { "_redirect", base_url } };

        var is_prev = (reqi("prev") == 1);
        var is_edit = (reqi("edit") == 1);

        initListForPrevNext();

        var list_view_name = string.IsNullOrEmpty(list_view) ? model0.table_name : list_view;
        var ids = getListIds(list_view_name);
        if (ids.Count == 0)
            return new FwDict { { "_redirect", base_url } };

        var go_id = model0.getAdjacentId(ids, id, is_prev);
        if (go_id == 0)
            return new FwDict { { "_redirect", base_url } };

        var url = buildPrevNextUrl(go_id, is_edit);

        return new FwDict
        {
            { "_redirect", url },
            { "id", go_id }
        };
    }

    /// <summary>
    /// Sets the DB select list from user-visible list headers plus the record id field.
    /// </summary>
    protected virtual void setListFields()
    {
        // default is "*", override in controller
    }

    /// <summary>
    /// Builds a lean list projection from visible database fields, dependencies of selected calculated fields, and the row id.
    /// </summary>
    protected virtual string buildListFields(IEnumerable<string> selectedFields)
    {
        var selected = selectedFields.Where(field => !string.IsNullOrWhiteSpace(field)).Distinct().ToList();
        var projectedFields = selected.Where(field => !isListCalculatedField(field)).ToList();
        list_calculated_dependency_fields_added = [];

        foreach (var calculatedField in selected.Where(isListCalculatedField))
        {
            if (list_calculated_fields[calculatedField] is not StrList dependencies)
                continue;

            foreach (var dependency in dependencies)
            {
                if (projectedFields.Contains(dependency) || isListCalculatedField(dependency))
                    continue;

                projectedFields.Add(dependency);
                if (dependency != model0.field_id)
                    list_calculated_dependency_fields_added[dependency] = true;
            }
        }

        if (!Utils.isEmpty(model0.field_id) && !projectedFields.Contains(model0.field_id))
            projectedFields.Add(model0.field_id);

        return string.Join(",", projectedFields.Select(field => db.qid(field)));
    }

    /// <summary>
    /// Returns true when a configured list field is calculated after the database query.
    /// </summary>
    protected bool isListCalculatedField(string fieldname) => list_calculated_fields.ContainsKey(fieldname);

    /// <summary>
    /// Returns calculated field names without exposing their server-side source dependencies.
    /// </summary>
    protected StrList getListCalculatedFieldNames() => new(list_calculated_fields.Keys);

    private FwDict normalizeListCalculatedFields(object? raw)
    {
        FwDict result = [];
        if (raw is not IDictionary dictionary)
            return result;

        foreach (DictionaryEntry entry in dictionary)
        {
            var field = entry.Key.toStr().Trim();
            if (!isSafeListFieldName(field) || !view_list_map.ContainsKey(field))
                continue;

            StrList dependencies = [];
            if (entry.Value is IList list)
            {
                foreach (var dependency in list)
                    addListCalculatedDependency(dependencies, dependency);
            }
            else if (entry.Value is string names)
            {
                foreach (var dependency in Utils.qw(names))
                    addListCalculatedDependency(dependencies, dependency);
            }
            else
            {
                continue;
            }
            result[field] = dependencies;
        }
        return result;
    }

    private static void addListCalculatedDependency(StrList dependencies, object? raw)
    {
        var field = raw.toStr().Trim();
        if (isSafeListFieldName(field) && !dependencies.Contains(field))
            dependencies.Add(field);
    }

    private static bool isSafeListFieldName(string fieldname) => Regex.IsMatch(fieldname, @"^[A-Za-z_][A-Za-z0-9_]*$");

    /// <summary>
    /// Loads list count, rows, and pager state for the current filters, with export-specific page sizing.
    /// Uses the last available page when a regular request is past the current count.
    /// </summary>
    public virtual void getListRows()
    {
        var is_export = false;
        int pagenum = list_filter["pagenum"].toInt();
        int pagesize = list_filter["pagesize"].toInt();
        // if export requested - start with first page and have a high limit (still better to have a limit just for the case)
        if (export_format.Length > 0)
        {
            is_export = true;
            pagenum = 0;
            pagesize = list_pagesize_export;
        }

        if (string.IsNullOrEmpty(list_view))
            list_view = model0.table_name;

        this.getListCount();

        if (!is_export && pagesize > 0)
        {
            long last_page = this.list_count > 0 ? (this.list_count - 1) / pagesize : 0;
            if (pagenum > last_page)
            {
                pagenum = (int)last_page;
                list_filter["pagenum"] = pagenum;
            }
        }

        if (this.list_count > 0)
        {
            int offset = pagenum * pagesize;
            int limit = pagesize;

            this.list_rows = getListRowsQuery(offset, limit);

            model0.normalizeNames(this.list_rows);

            if (!is_export)
                this.list_pager = FormUtils.getPager(this.list_count, pagenum, pagesize);
        }
        else
        {
            this.list_rows = [];
            this.list_pager = [];
        }

        if (related_id.Length > 0)
            Utils.arrayInject(list_rows, new FwDict() { { "related_id", related_id } });
    }

    public virtual void setFormError(Exception ex)
    {
        //if Validation exception - don't set general error message - specific validation message set in templates
        if (ex is not ValidationException)
            fw.setGlobalError(ex.Message);
    }

    /// <summary>
    /// Adds or updates the controller model and sets the standard flash message.
    /// </summary>
    /// <param name="fields">Submitted field values to persist.</param>
    /// <returns>New id for inserts, or the existing id for updates.</returns>
    public virtual int modelAddOrUpdate(int id, FwDict fields)
    {
        // make conversions
        // - for date/time fields - convert from user format to UTC/SQL format
        model0.convertUserInput(fields);

        if (id > 0)
        {
            model0.update(id, fields);
            fw.flash("record_updated", 1);
        }
        else
        {
            id = model0.add(fields);
            fw.flash("record_added", 1);
        }
        return id;
    }

    protected FwModel<TRow> ensureTypedModel<TRow>() where TRow : class, new()
    {
        if (model0 is FwModel<TRow> typedModel)
            return typedModel;

        var modelName = model0?.GetType().Name ?? "<null>";
        throw new InvalidOperationException($"Model {modelName} is not typed as {typeof(TRow).FullName}.");
    }

    public virtual int modelAddOrUpdate<TRow>(int id, TRow dto) where TRow : class, new()
    {
        ArgumentNullException.ThrowIfNull(dto);
        var typedModel = ensureTypedModel<TRow>();

        typedModel.convertUserInput(dto);

        if (id > 0)
        {
            typedModel.update(id, dto);
            fw.flash("record_updated", 1);
        }
        else
        {
            id = typedModel.add(dto);
            fw.flash("record_added", 1);
        }

        return id;
    }

    /// <summary>
    /// Loads one controller model row or throws so child controllers can override the lookup contract.
    /// </summary>
    public virtual FwDict modelOneOrFail(int id)
    {
        var item = modelOne(id);
        if (item.Count == 0)
            throw new NotFoundException();

        return item;
    }

    public virtual TRow? modelOneT<TRow>(int id) where TRow : class, new()
    {
        return ensureTypedModel<TRow>().oneT(id);
    }

    public virtual TRow modelOneOrFailT<TRow>(int id) where TRow : class, new()
    {
        return ensureTypedModel<TRow>().oneTOrFail(id);
    }

    // for simpler overriding in child controllers
    public virtual FwDict modelOne(int id)
    {
        return model0.one(id);
    }

    /// <summary>
    /// Indicates a refresh-only form post that should reload ShowForm without persisting submitted values.
    /// </summary>
    protected bool isRefreshOnlyRequest()
    {
        return reqb("refresh") && !reqb("refresh_save");
    }

    /// <summary>
    /// Indicates a refresh-save form post that should persist normally and then reload ShowForm.
    /// </summary>
    protected bool isRefreshSaveRequest()
    {
        return reqb("refresh") && reqb("refresh_save");
    }

    /// <summary>
    /// Routes successful refresh-save submissions back to ShowForm instead of the normal save return target.
    /// </summary>
    /// <returns>true when the request was handled and the caller should return null.</returns>
    protected bool routeRefreshSaveToShowForm(int id)
    {
        if (!isRefreshSaveRequest())
            return false;

        fw.routeRedirect(FW.ACTION_SHOW_FORM, [id]);
        return true;
    }

    /// <summary>
    /// return url for afterSave based on:
    /// if return_url set (and no add new form requested) - go to return_url
    /// id:
    ///   - if empty - base_url
    ///   - if >0 - base_url + index/view/new/edit depending on return_to var/param
    ///  also appends:
    ///   - base_url_suffix
    ///   - related_id
    ///   - copy_id
    /// </summary>
    public virtual string afterSaveLocation(string id = "")
    {
        string url;
        string url_q = (!string.IsNullOrEmpty(related_id) ? "&related_id=" + related_id : "");
        var is_add_new = false;

        if (!string.IsNullOrEmpty(id))
        {
            var request_route_return = reqs("route_return");
            var to = (string.IsNullOrEmpty(request_route_return) ? this.route_return : request_route_return);
            if (to == FW.ACTION_SHOW)
                // or return to view screen
                url = this.base_url + "/" + id;
            else if (to == FW.ACTION_INDEX)
                // or return to list screen
                url = this.base_url + "/";
            else if (to == FW.ACTION_SHOW_FORM_NEW)
            {
                // or return to add new form
                url = this.base_url + "/new";
                url_q += "&copy_id=" + id;
                is_add_new = true;
            }
            else
                // default is return to edit screen
                url = this.base_url + "/" + id + "/edit";
        }
        else
            url = this.base_url;

        //preserve return url if present
        url_q += Utils.buildReturnUrlQuery(return_url, return_title);

        //add base_url_suffix if any
        if (!string.IsNullOrEmpty(base_url_suffix))
            url_q += "&" + base_url_suffix;

        //add tab if any, so after save we can return to the same tab
        if (!string.IsNullOrEmpty(form_tab))
            url_q += "&tab=" + form_tab;

        //add query
        if (!string.IsNullOrEmpty(url_q))
        {
            url_q = Regex.Replace(url_q, @"^\&", ""); // make url clean
            url_q = "?" + url_q;
        }

        string result;
        if (is_add_new || string.IsNullOrEmpty(return_url))
        {
            //if has add new or no specific return_url - just
            result = url + url_q;
        }
        else
        {
            //if has return url - go to it
            if (fw.isJsonExpected())
                // if json - it's usually autosave - don't redirect back to return url yet
                result = Utils.addReturnUrlQuery(url + url_q, return_url, return_title);
            else
                result = return_url;
        }

        return result;
    }

    /// <summary>
    /// Called from SaveAction/DeleteAction/DeleteMulti or similar.
    /// Return json or route redirect back to ShowForm
    /// or redirect to proper location
    /// </summary>
    /// <param name="success">operation successful or not</param>
    /// <param name="id">item id</param>
    /// <param name="is_new">true if it's newly added item</param>
    /// <param name="action">route redirect to this method if error</param>
    /// <param name="location">redirect to this location if success</param>
    /// <param name="more_json">added to json response</param>
    public virtual FwDict? afterSave(bool success, object? id = null, bool is_new = false, string action = "ShowForm", string location = "", FwDict? more_json = null)
    {
        if (string.IsNullOrEmpty(location))
            location = this.afterSaveLocation(id.toStr());

        if (fw.isJsonExpected())
        {
            var ps = new FwDict();
            var _json = new FwDict()
            {
                {"id",id},
                {"is_new",is_new},
                {"location",location},
                {"success",success}, //legacy TODO DEPRECATE
            };
            if (!success)
            {
                // set error message if any
                _json["err_msg"] = fw.G["err_msg"]; // legacy TODO DEPRECATE
                _json["error"] = new FwDict() { { "message", fw.G["err_msg"] } };
            }

            if (more_json != null)
                Utils.mergeHash(_json, more_json);

            var formErrors = fw.getFormErrors();
            if (formErrors.Count > 0)
            {
                var error = _json["error"] as FwDict ?? [];
                if (!error.ContainsKey("details"))
                    error["details"] = formErrors;
                _json["error"] = error;
            }

            if (fw.FormIssues.Count > 0)
                _json["form_issues"] = new FwList(fw.FormIssues);

            ps["_json"] = _json;
            return ps;
        }
        else
        {
            if (success)
            {
                var warnings = fw.FormIssues.Where(issue => issue["severity"].toStr() == FW.ISSUE_WARNING).Select(issue => issue["message"].toStr());
                if (warnings.Any())
                    fw.flash("warning", string.Join("\n", warnings));
                fw.redirect(location);
            }
            else
                fw.routeRedirect(action, [id.toStr()]);
        }
        return null;
    }

    public virtual FwDict? afterSave(bool success, FwDict more_json)
    {
        return afterSave(success, "", false, "no_action", "", more_json);
    }

    // called before each controller action (init() already called), check access to current fw.route
    // throw exception if no access
    public virtual void checkAccess()
    {
        //var id = fw.route.id;

        // if user is logged and not SiteAdmin(can access everything)
        // and user's access level is enough for the controller - check access by roles (if enabled)
        int current_user_level = fw.userAccessLevel;
        if (current_user_level >= Users.ACL_VISITOR && current_user_level < Users.ACL_SITEADMIN)
        {
            var action_more = fw.route.action_more;
            if ((fw.route.action == FW.ACTION_SAVE || fw.route.action == FW.ACTION_SHOW_FORM) && Utils.isEmpty(fw.route.id))
            {
                //if save/showform and no id - it's add new - check for Add permission
                action_more = FW.ACTION_MORE_NEW;
            }

            if (!fw.model<Users>().isAccessByRolesResourceAction(fw.userId, fw.route.controller, fw.route.action, action_more, access_actions_to_permissions))
                throw new AuthException("Bad access - Not authorized (3)");
        }
    }

    //called when unhandled error happens in action
    public virtual FwDict? actionError(Exception? ex, object[] args)
    {
        if (fw.isJsonExpected() && ex is ValidationException
            && fw.FormIssues.Any(issue => issue["severity"].toStr() == FW.ISSUE_ERROR))
        {
            fw.G["err_msg"] = ex.Message;
            if (!fw.response.HasStarted)
                fw.response.StatusCode = 400;
            return afterSave(false, args.Length > 0 ? args[0] : null);
        }

        var edi = ExceptionDispatchInfo.Capture(ex ?? new Exception("Unknown error"));

        FwDict? ps = null;
        if (fw.isJsonExpected())
        {
            edi.Throw(); //exception will be handled in fw.dispatch() and fw.errMsg() called
        }
        else
        {
            //if not json - redirect to route route_onerror if it's defined
            setFormError(ex ?? new Exception("Unknown error"));

            if (string.IsNullOrEmpty(route_onerror))
                edi.Throw(); //re-throw exception
            else
                fw.routeRedirect(route_onerror, args);
        }
        return ps;
    }

    /// <summary>
    /// Compatibility wrapper for controllers that still override the old list page-state hook.
    /// </summary>
    [Obsolete("Use setListPS() instead.")]
    public virtual FwDict setPS(FwDict? ps = null)
    {
        return setListPS(ps);
    }

    /// <summary>
    /// Builds standard ParsePage state for list screens.
    /// </summary>
    public virtual FwDict setListPS(FwDict? ps = null)
    {
        ps ??= [];

        ps["list_user_view"] = this.list_user_view;
        ps["list_headers"] = this.list_headers;
        ps["list_rows"] = this.list_rows;
        ps["view_list_custom_trusted"] = Utils.qh(this.view_list_custom_trusted, "1");
        ps["count"] = this.list_count;
        ps["pager"] = this.list_pager;
        ps["f"] = this.list_filter;
        ps["related_id"] = this.related_id;
        ps["base_url"] = this.base_url;
        ps["is_userlists"] = this.is_userlists;
        ps["is_readonly"] = is_readonly;
        ps["is_list_edit"] = is_list_edit;
        ps["controller_config"] = this.config;

        //for RBAC
        ps["rbac"] = rbac;

        ps["list_filter_search_placeholder_fields"] = buildListFilterSearchPlaceholderFields();

        //implement "Showing FROM to TO of TOTAL records"
        if (this.list_rows != null && this.list_rows.Count > 0)
        {
            int pagenum = list_filter["pagenum"].toInt();
            int pagesize = list_filter["pagesize"].toInt();
            ps["count_from"] = pagenum * pagesize + 1;
            ps["count_to"] = pagenum * pagesize + this.list_rows.Count;
        }

        setPSReturnContext(ps);

        return ps;
    }

    /// <summary>
    /// Builds default list search placeholder field labels from configured searchable fields.
    /// </summary>
    protected virtual string buildListFilterSearchPlaceholderFields()
    {
        if (string.IsNullOrWhiteSpace(this.search_fields))
            return string.Empty;

        StrList fieldNames = [];
        FwDict fieldsSeen = [];

        foreach (var search_group in Utils.qw(this.search_fields))
        {
            foreach (var search_field in search_group.Split(','))
            {
                var field = search_field.Trim().TrimStart('!');
                if (field.Length == 0 || isListCalculatedField(field) || fieldsSeen.ContainsKey(field))
                    continue;

                fieldsSeen[field] = true;
                var fieldName = view_list_map[field].toStr();
                fieldNames.Add(fieldName.Length > 0 ? fieldName : $"[{field}]");
            }
        }

        if (fieldNames.Count == 0)
            return string.Empty;

        return string.Join(", ", fieldNames);
    }

    /// <summary>
    /// Adds optional origin navigation metadata to page state so shared templates can show a return breadcrumb only when the caller supplied one.
    /// </summary>
    /// <param name="ps">Parse-string dictionary populated for the current controller action.</param>
    /// <returns>The same parse-string dictionary after adding `return_url` and optional `return_title`.</returns>
    protected virtual FwDict setPSReturnContext(FwDict ps)
    {
        if (!string.IsNullOrEmpty(this.return_url))
            ps["return_url"] = this.return_url; // if not passed - don't override return_url.html
        if (!string.IsNullOrEmpty(this.return_title))
            ps["return_title"] = this.return_title;
        return ps;
    }

    public virtual bool setUserLists(FwDict ps, int id = 0)
    {
        // userlists support
        if (id == 0)
            // select only for list screens
            ps["select_userlists"] = fw.model<UserLists>().listSelectByEntity(base_url);
        ps["my_userlists"] = fw.model<UserLists>().listForItem(base_url, id);
        return true;
    }

    // export to csv or html/xls
    public virtual void exportList()
    {
        list_rows ??= [];

        var fields = getViewListUserFields();
        // header names
        StrList headers = [];
        foreach (var fld in Utils.qw(fields))
            headers.Add(view_list_map[fld].toStr());

        if (export_format == "xls")
        {
            Utils.writeXLSExportWithHeaders(fw, export_filename + ".xls", headers, fields, list_rows);
        }
        else
        {
            string csv_export_headers = string.Join(",", headers.Select(Utils.escapeCSVCell));
            Utils.writeCSVExport(fw.response, export_filename + ".csv", csv_export_headers, fields, list_rows);
        }
    }

    public virtual void setAddUpdUser(FwDict ps, FwDict item)
    {
        if (!string.IsNullOrEmpty(model0.field_add_users_id) && item.TryGetValue(model0.field_add_users_id, out object? add_id))
        {
            ps["add_users_id_name"] = fw.model<Users>().iname(add_id.toInt());
        }
        if (!string.IsNullOrEmpty(model0.field_upd_users_id) && item.TryGetValue(model0.field_upd_users_id, out object? upd_id))
        {
            ps["upd_users_id_name"] = fw.model<Users>().iname(upd_id.toInt());
        }
    }

    // ********************************** dynamic controller support
    /// <summary>Lists selected columns in the requested order with their labels and sort flags.</summary>
    /// <param name="fields">Space-separated field names to mark as checked.</param>
    /// <param name="is_all">Append the remaining columns in label order.</param>
    /// <returns>Rows contain <c>field_name</c>, <c>field_name_visible</c> and <c>is_sortable</c>.
    /// Explicitly selected rows also have <c>is_checked</c> set to true.</returns>
    public virtual FwList getViewListArr(string fields = "", bool is_all = false)
    {
        FwList result = [];

        // if fields defined - first show these fields, then the rest
        FwDict fields_added = [];
        if (!string.IsNullOrEmpty(fields))
        {
            foreach (var fieldname in Utils.qw(fields))
            {
                result.Add(new FwDict()
                {
                    {"field_name",fieldname},
                    {"field_name_visible",view_list_map[fieldname]},
                    {"is_checked",true},
                    {"is_sortable", list_sortmap.ContainsKey(fieldname)}
                });
                fields_added[fieldname] = true;
            }
        }

        if (is_all)
        {
            // rest/all fields
            // sorted by values (visible field name)
            var keys = view_list_map.Keys.ToArray();
            var values = view_list_map.Values.Select(value => value.toStr()).ToArray();
            Array.Sort(values, keys);

            foreach (string k in keys)
            {
                // var v = k.Replace("&nbsp;", " ");
                // var parts = v.Split('|', 2);
                // if (parts.Length < 2) throw new ApplicationException("Wrong Format for view_list_map");
                if (fields_added.ContainsKey(k))
                    continue;

                result.Add(new FwDict()
                {
                    {"field_name",k},
                    {"field_name_visible",view_list_map[k]},
                    {"is_sortable",list_sortmap.ContainsKey(k)}
                });
            }
        }
        return result;
    }

    public virtual FwDict getViewListSortmap()
    {
        FwDict result = [];
        foreach (var fieldname in view_list_map.Keys)
            if (!isListCalculatedField(fieldname))
                result[fieldname] = fieldname;
        return result;
    }

    public virtual string getViewListUserFields()
    {
        var listUserView = getListUserView();
        var fields = listUserView["fields"].toStr();
        return (fields.Length > 0 ? fields : view_list_defaults);
    }

    /// <summary>
    /// Called from setViewList to get conversions for fields.
    /// Currently supports only "date" conversion - i.e. date only fields will be formatted as date only (without time)
    /// Override to add more custom conversions
    /// </summary>
    public virtual FwDict getViewListConversions(string[] afields)
    {
        // load schema info to perform specific conversions
        var result = new FwDict();
        //use table_name or list_view if it's not subquery
        var list_view_name = model0.table_name;
        if (!string.IsNullOrEmpty(list_view) && !list_view.StartsWith('('))
            list_view_name = list_view;

        var table_schema = db.tableSchemaFull(list_view_name);
        foreach (var fieldname in afields)
        {
            var fieldname_lc = fieldname.ToLower();
            if (!table_schema.ContainsKey(fieldname_lc)) continue;

            var field_schema = (FwDict)table_schema[fieldname_lc]!;
            var fw_type = field_schema["fw_type"].toStr();

            if (fw_type == "date")
            {
                //if field is exactly DATE - show only date part without time and format per user settings
                result[fieldname] = "date";
            }
            else if (fw_type == "datetime" || fw_type == "datetimeoffset")
            {
                // if fields is date and time - we'll format it as date and time per user settings
                result[fieldname] = "datetime";
            }
            // ADD OTHER CONVERSIONS HERE if necessary
        }

        return result;
    }

    /// <summary>
    /// Returns cached list user view for the current controller and mode (list/edit).
    /// </summary>
    protected virtual FwDict getListUserView()
    {
        list_user_view ??= fw.model<UserViews>().oneByIcode(UserViews.icodeByUrl(base_url, is_list_edit)); // base_url is screen identifier
        return list_user_view!;
    }

    /// <summary>
    /// Apply conversions to data for a single view list field
    /// Override to add custom conversions.
    /// </summary>
    /// <param name="fieldname">field name to apply conversion to</param>
    /// <param name="row">data row from db</param>
    /// <param name="hconversions">standard conversion rules from getViewListConversions</param>
    public virtual string applyViewListConversions(string fieldname, FwDict row, FwDict hconversions)
    {
        var data = row[fieldname].toStr();
        var conversion = hconversions[fieldname].toStr();
        if (conversion == "date")
        {
            data = DateUtils.Str2DateOnly(data, fw.userDateFormat);
        }
        else if (conversion == "datetime")
        {
            data = fw.formatUserDateTime(row[fieldname]);
        }
        return data;
    }

    /// <summary>
    /// Builds list headers from the active user view and submitted column search values.
    /// </summary>
    /// <param name="is_cols">When true, also inject rendered column metadata into <c>list_rows</c>; use false for JSON responses.</param>
    /// <param name="is_column_filters">When false, skip typed column filter UI metadata while still building field headers for data queries.</param>
    public virtual void setViewList(bool is_cols = true, bool is_column_filters = true)
    {
        list_user_view = getListUserView();

        var fields = getViewListUserFields();

        list_headers = getViewListArr(fields);
        // add search from user's submit
        foreach (FwDict header in list_headers)
        {
            var fieldName = header["field_name"].toStr();
            header["search_value"] = list_filter_search?[fieldName];
        }
        if (is_cols)
        {
            var hcustom = Utils.qh(view_list_custom);
            var hcustomTrusted = Utils.qh(view_list_custom_trusted);

            // dynamic cols
            var afields = Utils.qw(fields);

            var hconversions = getViewListConversions(afields);

            foreach (FwDict row in list_rows)
            {
                FwList cols = [];
                foreach (var fieldname in afields)
                {
                    var data = applyViewListConversions(fieldname, row, hconversions);

                    cols.Add(new FwDict()
                    {
                        {"row",row},
                        {"field_name",fieldname},
                        {"data",data},
                        {"is_custom",hcustom.ContainsKey(fieldname)},
                        {"is_custom_trusted",hcustomTrusted.ContainsKey(fieldname)}
                    });
                }
                row["cols"] = cols;
            }
        }
    }

    /// <summary>Preserves model-specific delete behavior and removes My List links when the record is physically removed.</summary>
    protected void modelDelete(int id)
    {
        model0.deleteWithPermanentCheck(id);
        cleanupDeletedUserListItem(id);
    }

    /// <summary>Removes links for a deleted record under this controller's My Lists entity key.</summary>
    protected void cleanupDeletedUserListItem(int id)
    {
        // The uncached primary key distinguishes a physical delete from a soft delete or a guarded no-op.
        if (is_userlists && !string.IsNullOrEmpty(base_url) && id > 0 && model0.oneField(id, model0.field_id) == null)
            fw.model<UserLists>().deleteLinksForEntityItem(base_url, id);
    }

    protected virtual int saveMultiRows(ICollection keys, bool is_delete, int user_lists_id, int remove_user_lists_id)
    {
        int ctr = 0;
        if (keys == null || keys.Count == 0 || !(is_delete || user_lists_id > 0 || remove_user_lists_id > 0))
            return ctr;

        foreach (string id1 in keys)
        {
            var id = id1.toInt();
            if (is_delete)
            {
                modelDelete(id);
                ctr += 1;
            }
            else if (user_lists_id > 0)
            {
                fw.model<UserLists>().addItemList(user_lists_id, id);
                ctr += 1;
            }
            else if (remove_user_lists_id > 0)
            {
                fw.model<UserLists>().delItemList(remove_user_lists_id, id);
                ctr += 1;
            }
        }

        return ctr;
    }

    protected virtual void saveMultiResult(int ctr, bool is_delete, int user_lists_id, int remove_user_lists_id)
    {
        if (is_delete)
            fw.flash("multidelete", ctr);
        if (user_lists_id > 0)
            fw.flash("success", ctr + " records added to the list");
        if (remove_user_lists_id > 0)
            fw.flash("success", ctr + " records removed from the list");
    }

    // Copy into a controller derived directly from FwController. Its index/main.html can use <~title>.
    // public FwDict IndexAction()
    // {
    //     return new FwDict { ["title"] = "Overview" };
    // }
}
