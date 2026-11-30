// Fw Model base class

// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2021 Oleg Savchuk www.osalabs.com

using Microsoft.AspNetCore.Http;
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace osafw;

public abstract class FwModel : IDisposable
{
    public const int STATUS_ACTIVE = 0;
    public const int STATUS_UNDER_UPDATE = 1;
    public const int STATUS_INACTIVE = 10;
    public const int STATUS_DELETED = 127;
    public const string LOOKUP_INACTIVE_SUFFIX = " (inactive)";

    protected FW fw = null!;
    protected DB db = null!;
    protected string db_config = ""; // if empty(default) - fw.db used, otherwise - fw.getDB(db_config) supplies an FW-owned wrapper

    public string table_name = ""; // must be assigned in child class
    protected FwDict? table_schema; // table schema cache (fields, types, etc) - filled on demand
    public string csv_export_fields = ""; // all or Utils.qw format
    public string csv_export_headers = ""; // comma-separated format

    public string field_id = "id"; // default primary key name
    public string field_iname = "iname";
    public string field_icode = "icode";

    // default field names. If you override it and make empty - automatic processing disabled
    public string field_status = "status";
    public string field_add_users_id = "add_users_id";
    public string field_upd_users_id = "upd_users_id";
    public string field_add_time = "add_time";
    public string field_upd_time = "upd_time";
    public string field_prio = "";
    public bool is_normalize_names = false; // if true - Utils.name2fw() will be called for all fetched rows to normalize names (no spaces or special chars)

    // default list of sensitive fields to filter out from json output
    public string json_fields_exclude = "pwd password pwd_reset mfa_secret mfa_recovery";

    public bool is_log_changes = true; // if true - event_log record added on add/update/delete
    public bool is_log_fields_changed = true; // if true - event_log.fields filled with changes
    public bool is_under_bulk_update = false; // true when perform bulk updates like modelAddOrUpdateSubtableDynamic (disables log changes for status)

    // for junction models like UsersCompanies that link 2 tables via junction table, ex users_companies
    public FwModel? junction_model_main;   // main model (first entity), initialize in init(), ex fw.model<Users>()
    public string junction_field_main_id = string.Empty; // id field name for main, ex users_id
    public FwModel? junction_model_linked;   // linked model (second entity), initialize in init()
    public string junction_field_linked_id = string.Empty; // id field name for linked, ex companies_id
    public string junction_field_status = string.Empty; // custom junction status field name, using this.field_status if not set

    protected string cache_prefix = "fwmodel.one."; // default cache prefix for caching items
    protected string cache_prefix_byicode = "fwmodel.onebyicode."; // default cache prefix for caching items by icode

    protected FwModel(FW? fw = null)
    {
        if (fw != null)
        {
            this.fw = fw;
            this.db = fw.db;
        }

        cache_prefix = cache_prefix + this.GetType().Name + "*"; // setup cache prefix for this model only
    }

    public virtual void init(FW fw)
    {
        this.fw = fw;
        if (!string.IsNullOrEmpty(this.db_config))
        {
            this.db = fw.getDB(this.db_config);
        }
        else
            this.db = fw.db;
    }

    public virtual DB getDB()
    {
        return db;
    }

    /// <summary>
    /// Returns this model's table name as a quoted SQL identifier.
    /// </summary>
    public virtual string qTable()
    {
        return db.qid(this.table_name);
    }

    /// <summary>
    /// Default record-level authorization hook; models with object access rules should override it.
    /// </summary>
    /// <param name="action">Optional action code such as <c>view</c> or <c>edit</c>.</param>
    public virtual bool isAccess(int id = 0, string action = "")
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// Throws when the record-level authorization hook denies access.
    /// </summary>
    public virtual void checkAccess(int id = 0, string action = "")
    {
        if (!isAccess(id, action))
        {
            throw new AuthException();
        }
    }

    #region basic CRUD one, list, multi, add, update, delete and related helpers
    /// <summary>
    /// Loads one row by positive id while treating nonpositive ids as absent records.
    /// </summary>
    /// <param name="id">Positive row id to load from this model's table.</param>
    /// <returns>Matching row data, or an empty <see cref="DBRow"/> when the id is nonpositive or no row exists.</returns>
    public virtual DBRow one(int id)
    {
        if (id <= 0)
            return [];

        var cache_key = this.cache_prefix + id;
        var itemObj = fw.cache.getRequestValue(cache_key);
        DBRow? item = itemObj is FwDict ht ? (DBRow)ht : null;
        if (item == null)
        {
            FwDict where = [];
            where[this.field_id] = id;
            item = db.row(table_name, where);
            normalizeNames(item);
            fw.cache.setRequestValue(cache_key, item);
        }
        return item ?? [];
    }

    //overload of one() to accept id of any type, so no need to explicitly convert by caller
    public virtual DBRow one(object? id)
    {
        var iid = id.toInt();
        if (iid > 0)
            return one(iid);
        else
            return [];
    }

    // return one specific field for the row, uncached
    public virtual object? oneField(int id, string field_name)
    {
        FwDict where = [];
        where[this.field_id] = id;
        return db.value(table_name, where, field_name);
    }

    public virtual DBList multi(ICollection ids)
    {
        if (ids.Count == 0)
            return [];

        object[] arr = new object[ids.Count - 1 + 1];
        ids.CopyTo(arr, 0);
        return db.array(table_name, new FwDict() { { "id", db.opIN(arr) } });
    }

    // Return the previous or next ID from the ordered ID list, wrapping to the end/start if needed.
    public virtual int getAdjacentId(StrList ids, int current_id, bool is_prev)
    {
        if (ids.Count == 0)
            return 0;

        var current_id_str = current_id.ToString();
        int go_id;

        if (is_prev)
        {
            // Scan backwards to find the current id and return the previous item in the list.
            var index_prev = -1;
            for (var index = ids.Count - 1; index >= 0; index += -1)
            {
                if (ids[index] == current_id_str)
                {
                    index_prev = index - 1;
                    break;
                }
            }

            if (index_prev > -1 && index_prev <= ids.Count - 1)
                go_id = ids[index_prev].toInt();
            else
                go_id = ids[ids.Count - 1].toInt();
        }
        else
        {
            // Scan forwards to find the current id and return the next item in the list.
            var index_next = -1;
            for (var index = 0; index <= ids.Count - 1; index++)
            {
                if (ids[index] == current_id_str)
                {
                    index_next = index + 1;
                    break;
                }
            }

            if (index_next > -1 && index_next <= ids.Count - 1)
                go_id = ids[index_next].toInt();
            else
                go_id = ids[0].toInt();
        }

        return go_id;
    }

    // add renamed fields For template engine - spaces and special chars replaced With "_" and other normalizations
    public void normalizeNames(FwDict row)
    {
        if (!is_normalize_names || row.Count == 0)
            return;

        foreach (string key in new StrList(row.Keys)) // static copy of row keys to avoid loop issues
            row[Utils.name2fw(key)] = row[key];

        if (!string.IsNullOrEmpty(field_id) && row[field_id] != null && !row.ContainsKey("id"))
            row["id"] = row[field_id];
    }

    public void normalizeNames(FwList rows)
    {
        if (!is_normalize_names)
            return;

        foreach (DBRow row in rows)
            normalizeNames(row);
    }

    public void normalizeNames(DBRow row)
    {
        if (!is_normalize_names || row.Count == 0)
            return;

        foreach (string key in new StrList(row.Keys)) // static copy of row keys to avoid loop issues
            row[Utils.name2fw(key)] = row[key];

        if (!string.IsNullOrEmpty(field_id) && row[field_id] != null && !row.ContainsKey("id"))
            row["id"] = row[field_id];
    }

    public void normalizeNames(DBList rows)
    {
        if (!is_normalize_names)
            return;

        foreach (var row in rows)
            normalizeNames(row);
    }

    public virtual string iname(int id)
    {
        if (field_iname == "")
            return "";

        var row = one(id);
        return row[field_iname];
    }
    public virtual string iname(object? id)
    {
        var result = "";
        var iid = id.toInt();
        if (iid > 0)
            result = iname(iid);
        return result;
    }

    //find record by iname, if not exists - add, return id (existing or newly added)
    public virtual int idByInameOrAdd(string iname)
    {
        var row = oneByIname(iname);
        var id = row[field_id].toInt();
        if (id == 0)
            id = add(DB.h(field_iname, iname));
        return id;
    }

    public virtual int findOrAddByIname(string iname, out bool is_added)
    {
        is_added = false;
        iname = iname.Trim();
        if (iname.Length == 0)
            return 0;
        int result;
        FwDict item = this.oneByIname(iname);
        if (item.TryGetValue(this.field_id, out object? value))
            // exists
            result = value.toInt();
        else
        {
            // not exists - add new
            item = [];
            item[field_iname] = iname;
            result = this.add(item);
            is_added = true;
        }
        return result;
    }

    //default order is iname asc
    //or if prio column exists - prio asc, iname asc
    protected virtual string getOrderBy()
    {
        var result = field_iname;
        if (!string.IsNullOrEmpty(field_prio))
            result = db.qid(field_prio) + ", " + db.qid(field_iname);
        return result;
    }

    // return standard list of id,iname for all non-deleted OR wtih specified statuses order by by getOrderBy
    public virtual DBList list(IList? statuses = null)
    {
        FwDict where = [];
        if (!string.IsNullOrEmpty(field_status))
        {
            if (statuses != null && statuses.Count > 0)
                where[field_status] = db.opIN(statuses);
            else
                where[field_status] = db.opNOT(STATUS_DELETED);
        }
        return db.array(table_name, where, getOrderBy());
    }

    /// <summary>
    /// Returns records for a where condition with optional provider-aware paging.
    /// </summary>
    /// <param name="where">Where conditions for the helper-built query.</param>
    /// <param name="offset">Number of ordered rows to skip before returning results.</param>
    /// <param name="limit">Maximum number of rows to return, or -1 for no limit.</param>
    /// <param name="orderby">Optional ORDER BY clause body; defaults to the model order when empty.</param>
    /// <returns>Rows matching the where conditions and paging constraints.</returns>
    public virtual DBList listByWhere(FwDict? where = null, int offset = 0, int limit = -1, string orderby = "")
    {
        where ??= [];
        var order = orderby != "" ? orderby : getOrderBy();
        return db.array(table_name, where, order, offset: offset, limit: limit);
    }

    // return count of all non-deleted or with specified statuses
    public virtual long getCount(IList? statuses = null, int? since_days = null, int userId = 0, string userField = "")
    {
        FwDict where = [];
        if (!string.IsNullOrEmpty(field_status))
        {
            if (statuses != null && statuses.Count > 0)
                where[field_status] = db.opIN(statuses);
            else
                where[field_status] = db.opNOT(STATUS_DELETED);
        }
        if (!string.IsNullOrEmpty(field_add_time) && since_days != null)
        {
            where[field_add_time] = db.opGT(DateTime.Now.AddDays((int)since_days));
        }
        if (userId != 0)
        {
            var field = string.IsNullOrEmpty(userField) ? field_add_users_id : userField;
            if (!string.IsNullOrEmpty(field))
                where[field] = userId;
        }
        return db.value(table_name, where, "count(*)").toLong();
    }

    // just return first row by iname field (you may want to make it unique)
    public virtual DBRow oneByIname(string iname)
    {
        if (field_iname == "")
            return [];

        FwDict where = [];
        where[field_iname] = iname;
        var item = db.row(table_name, where);
        normalizeNames(item);
        return item;
    }

    public virtual DBRow oneByIcode(string icode)
    {
        if (field_icode == "")
            return [];

        var cache_key = this.cache_prefix_byicode + icode;
        var itemObj = fw.cache.getRequestValue(cache_key);
        DBRow? item = itemObj is FwDict ht ? (DBRow)ht : null;
        if (item == null)
        {
            FwDict where = [];
            where[field_icode] = icode;
            item = db.row(table_name, where);
            normalizeNames(item);
            fw.cache.setRequestValue(cache_key, item);

            // if found by icode - cache by id too
            if (!string.IsNullOrEmpty(field_id) && item.Count > 0)
                fw.cache.setRequestValue(this.cache_prefix + item[field_id], item);
        }
        return item;
    }

    /// <summary>
    /// Returns an item's numeric id by icode without creating a missing record.
    /// </summary>
    public virtual int idByIcode(string icode)
    {
        return oneByIcode(icode)[field_id].toInt();
    }

    public virtual DBRow oneByIcodeOrFail(string icode)
    {
        var item = oneByIcode(icode);
        if (item.Count == 0)
            throw new NotFoundException();
        return item;
    }

    // check if item exists for a given field
    public virtual bool isExistsByField(object uniq_key, int not_id, string field)
    {
        FwDict where = [];
        where[field] = uniq_key;
        if (!string.IsNullOrEmpty(field_id))
            where[field_id] = db.opNOT(not_id);
        return db.value(table_name, where, "1").toBool();
    }

    // check if item exists for a given fields and their values, commonly used in junction tables
    public bool isExistsByFields(FwDict fields, int not_id)
    {
        FwDict where = [];
        foreach(var kv in fields)
            where[kv.Key] = kv.Value;

        if (!string.IsNullOrEmpty(field_id))
            where[field_id] = db.opNOT(not_id);
        return db.value(table_name, where, "1").toBool();
    }

    // check if item exists for a given iname
    public virtual bool isExists(object uniq_key, int not_id)
    {
        return isExistsByField(uniq_key, not_id, field_iname);
    }

    /// <summary>
    /// Converts user-facing form values to database-ready values before add/update.
    /// </summary>
    /// <param name="item">Mutable field dictionary keyed by database field name.</param>
    public virtual void convertUserInput(FwDict item)
    {
        var tschema = getTableSchema();
        var keys = item.Keys.ToArray();
        foreach (string fieldname in keys)
        {
            var fieldname_lc = fieldname.ToLower();
            if (!tschema.ContainsKey(fieldname_lc)) continue;

            var field_schema = tschema[fieldname_lc] as FwDict ?? [];
            var fw_type = field_schema["fw_type"].toStr();
            //var fw_subtype = field_schema["fw_subtype"].toStr();

            if (fw_type == "int"
                && field_schema["is_nullable"].toBool()
                && item[fieldname] is string intValue
                && intValue.Length == 0)
            {
                item[fieldname] = DBNull.Value;
            }
            else if (fw_type == "date")
            {
                // skip if value is DB.NOW object or DateTime object
                if (item[fieldname] is DateTime || item[fieldname] == DB.NOW)
                    continue;

                //if field is exactly DATE - convert only date part without time - in YYYY-MM-DD format
                item[fieldname] = DateUtils.Str2SQL(item[fieldname].toStr(), fw.userDateFormat);
            }
            else if (fw_type == "datetime" || fw_type == "datetimeoffset")
            {
                if (item[fieldname] is DateTime dt)
                {
                    // normalize DateTime inputs from UI or other sources to UTC
                    if (dt.Kind == DateTimeKind.Unspecified)
                    {
                        var utc = DateUtils.convertTimezone(dt, fw.userTimezone, DateUtils.TZ_UTC);
                        item[fieldname] = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
                    }
                    else if (dt.Kind == DateTimeKind.Local)
                        item[fieldname] = dt.ToUniversalTime();
                    else
                        item[fieldname] = dt.Kind == DateTimeKind.Utc ? dt : DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                }
                else if (item[fieldname] is DateTimeOffset dto)
                {
                    item[fieldname] = dto.ToUniversalTime();
                }
                else if (item[fieldname] == DB.NOW)
                {
                    // leave NOW untouched, DB will set current timestamp
                }
                else if (string.IsNullOrEmpty(item[fieldname].toStr()))
                {
                    // empty strings become NULL
                    item[fieldname] = DBNull.Value;
                }
                else
                {
                    // parse strings and convert from user's timezone to UTC
                    var str = item[fieldname].toStr();
                    DateTime? parsed = null;
                    if (DateUtils.isDateTimeLocalStr(str))
                    {
                        parsed = DateUtils.DateTimeLocal2Date(str);
                        if (parsed != null)
                            parsed = DateUtils.convertTimezone((DateTime)parsed, fw.userTimezone, DateUtils.TZ_UTC);
                    }
                    else if (DateUtils.isDateTimeOffsetStr(str) && DateTimeOffset.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind | DateTimeStyles.AssumeUniversal, out var parsedOffset))
                    {
                        parsed = parsedOffset.UtcDateTime;
                    }
                    else if (DateUtils.isDateSQL(str))
                    {
                        parsed = DateUtils.SQL2Date(str);
                    }
                    else
                    {
                        var format = DateUtils.mapDateFormat(fw.userDateFormat) + " " + DateUtils.mapTimeFormat(fw.userTimeFormat);
                        parsed = str.toDateOrNull(format);
                        if (parsed != null)
                            parsed = DateUtils.convertTimezone((DateTime)parsed, fw.userTimezone, DateUtils.TZ_UTC);
                    }

                    if (parsed == null)
                    {
                        item[fieldname] = DBNull.Value;
                    }
                    else
                    {
                        var utc = DateTime.SpecifyKind((DateTime)parsed, DateTimeKind.Utc);
                        if (fw_type == "datetimeoffset")
                            item[fieldname] = new DateTimeOffset(utc);
                        else
                            item[fieldname] = utc;
                    }
                }
            }

            // ADD OTHER CONVERSIONS HERE if necessary
        }
    }


    // add new record and return new record id
    public virtual int add(FwDict item)
    {
        // item("add_time") = Now() 'not necessary because add_time field in db should have default value now() or getdate()
        if (!string.IsNullOrEmpty(field_add_users_id) && !item.ContainsKey(field_add_users_id) && fw.isLogged)
            item[field_add_users_id] = fw.userId;
        int id = db.insert(table_name, item);

        if (is_log_changes)
        {
            if (is_log_fields_changed)
                fw.logActivity(FwLogTypes.ICODE_ADDED, table_name, id, "", item);
            else
                fw.logActivity(FwLogTypes.ICODE_ADDED, table_name, id);
        }

        this.removeCache(id);

        if (!string.IsNullOrEmpty(field_prio) && !item.ContainsKey(field_prio))
        {
            //if priority field defined - update it with newly added id to allow proper re/ordering
            db.update(table_name, DB.h(field_prio, id), DB.h(field_id, id));
        }

        return id;
    }

    // update existing record
    public virtual bool update(int id, FwDict item) => update(id, item, []);

    /// <summary>Updates one record only when the additional conditions still match, retaining normal audit and cache handling.</summary>
    /// <remarks>The ID always limits the update. Returns false without logging or invalidating caches when no row matches; database errors propagate.</remarks>
    protected virtual bool update(int id, FwDict item, FwDict conditions)
    {
        FwDict item_changes = [];
        if (is_log_changes)
        {
            var item_old = this.one(id);
            FwDict item_compare = item;
            if (is_under_bulk_update)
            {
                // when under bulk update - as existing items updated from status=1 to 0
                // so we only need to check if other fields changed, not status
                item_compare = new(item);
                item_compare.Remove(field_status);
            }
            item_changes = FormUtils.changesOnly(item_compare, item_old);

            // Standard controller saves already loaded the exact column types in convertUserInput.
            if (item_changes.Count > 0 && db.dbtype == DB.DBTYPE_SQLSRV && table_schema != null)
            {
                foreach (var (field, submitted) in item_compare)
                {
                    var is_equivalent_bit = (submitted is "1" && item_old[field] == "True")
                        || (submitted is "0" && item_old[field] == "False");
                    if (is_equivalent_bit && table_schema[field.ToLowerInvariant()] is FwDict column_schema
                        && column_schema["fw_subtype"] is "bit")
                    {
                        item_changes.Remove(field);
                    }
                }
            }
        }

        if (!string.IsNullOrEmpty(field_upd_time))
            item[field_upd_time] = DB.NOW;
        if (!string.IsNullOrEmpty(field_upd_users_id) && !item.ContainsKey(field_upd_users_id) && fw.isLogged)
            item[field_upd_users_id] = fw.userId;

        var where = new FwDict(conditions);
        where[field_id] = id;
        int affected = db.update(table_name, item, where);
        if (affected <= 0)
            return false;

        this.removeCache(id); // cleanup cache, so next one read will read new value

        if (is_log_changes && item_changes.Count > 0)
        {
            if (is_log_fields_changed)
                fw.logActivity(FwLogTypes.ICODE_UPDATED, table_name, id, "", item_changes);
            else
                fw.logActivity(FwLogTypes.ICODE_UPDATED, table_name, id);
        }

        return true;
    }

    // mark record as deleted (status=127) OR actually delete from db (if is_perm or status field not defined for this model table)
    public virtual void delete(int id, bool is_perm = false)
    {
        FwDict where = [];
        where[this.field_id] = id;

        if (is_perm || string.IsNullOrEmpty(field_status))
        {
            // place here code that remove related data
            db.del(table_name, where);
            this.removeCache(id);
        }
        else
        {
            FwDict vars = [];
            vars[field_status] = STATUS_DELETED;
            if (!string.IsNullOrEmpty(field_upd_time))
                vars[field_upd_time] = DB.NOW;
            if (!string.IsNullOrEmpty(field_upd_users_id) && fw.isLogged)
                vars[field_upd_users_id] = fw.userId;

            db.update(table_name, vars, where);
            this.removeCache(id);
        }
        if (is_log_changes)
            fw.logActivity(FwLogTypes.ICODE_DELETED, table_name, id);
    }

    public virtual void deleteWithPermanentCheck(int id)
    {
        // if record already deleted and we are admin - perform permanent delete
        if (fw.model<Users>().isAccessLevel(Users.ACL_ADMIN)
            && !string.IsNullOrEmpty(field_status)
            && one(id)[field_status].toInt() == FwModel.STATUS_DELETED)
            delete(id, true);
        else
            delete(id);
    }
    #endregion

    #region cache
    public virtual void removeCache(int id)
    {
        var cache_key = this.cache_prefix + id;
        fw.cache.requestRemove(cache_key);
        //also remove all by icode caches as they may contain this id
        fw.cache.requestRemoveWithPrefix(this.cache_prefix_byicode);
    }

    public virtual void removeCacheAll()
    {
        fw.cache.requestRemoveWithPrefix(this.cache_prefix);
        fw.cache.requestRemoveWithPrefix(this.cache_prefix_byicode);
    }

    public FwDict getTableSchema()
    {
        table_schema ??= db.tableSchemaFull(table_name);
        return table_schema;
    }
    #endregion

    #region upload utils
    public virtual bool uploadFile(int id, out string filepath, string input_name = "file1", bool is_skip_check = false)
    {
        return UploadUtils.uploadFile(fw, table_name, id, out filepath, input_name, is_skip_check);
    }
    public virtual bool uploadFile(int id, out string filepath, int file_index = 0, bool is_skip_check = false)
    {
        return UploadUtils.uploadFile(fw, table_name, id, out filepath, file_index, is_skip_check);
    }
    public virtual bool uploadFile(int id, out string filepath, IFormFile file, bool is_skip_check = false)
    {
        return UploadUtils.uploadFile(fw, table_name, id, out filepath, file, is_skip_check);
    }

    // return upload dir for the module name and id related to FW.config("site_root")/upload
    // id splitted to 1000
    public virtual string getUploadDir(long id)
    {
        return UploadUtils.getUploadDir(fw, table_name, id);
    }

    public virtual string getUploadUrl(long id, string ext, string size = "")
    {
        return UploadUtils.getUploadUrl(fw, table_name, id, ext, size);
    }

    // removes all type of image files uploaded with thumbnails
    public virtual bool removeUpload(long id, string ext)
    {
        string dir = getUploadDir(id);

        if (UploadUtils.isUploadImgExtAllowed(ext))
        {
            // if this is image - remove possibly created thumbs
            File.Delete(dir + "/" + id + "_l" + ext);
            File.Delete(dir + "/" + id + "_m" + ext);
            File.Delete(dir + "/" + id + "_s" + ext);
        }

        // delete main file
        File.Delete(dir + "/" + id + ext);
        return true;
    }

    public virtual string getUploadImgPath(long id, string size, string ext = "")
    {
        return UploadUtils.getUploadImgPath(fw, table_name, id, size, ext);
    }
    #endregion

    #region logger
    // methods from fw - just for a covenience, so no need to use "fw.", as they are used quite frequently
    public void logger(params object[] args)
    {
        fw.logger(args);
    }
    public void logger(LogLevel level, params object[] args)
    {
        fw.logger(level, args);
    }
    #endregion

    #region select options and autocomplete
    /// <summary>
    /// Builds id/name rows for select controls: active rows by default, plus the saved inactive row on edit.
    /// </summary>
    /// <param name="def">Dynamic field definition, including optional current item and filtering metadata.</param>
    /// <param name="selected_id">Explicit selected id or ids for hand-written forms and multi-value helpers.</param>
    /// <param name="valueFromIname">When true, option values and selected values use <see cref="field_iname"/>.</param>
    /// <param name="baseWhere">Required equality predicates for specialized lookups.</param>
    /// <param name="inameSql">Trusted SQL expression for the option label; defaults to <see cref="field_iname"/>.</param>
    /// <returns>Option rows with `id`, `iname`, `status`, and optional CSS class for selected inactive rows.</returns>
    public virtual FwList listSelectOptions(FwDict? def = null, object? selected_id = null, bool valueFromIname = false, FwDict? baseWhere = null, string? inameSql = null)
    {
        FwDict filters = baseWhere != null ? new FwDict(baseWhere) : [];
        if (def != null && def.TryGetValue("filter_by", out object? fby) && def.TryGetValue("filter_field", out object? ff))
        {
            var item = def["i"] as FwDict ?? [];
            var filter_by = fby.toStr();
            var filter_field = ff.toStr();
            if (item.TryGetValue(filter_by, out object? value))
                filters[filter_field] = value;
        }

        FwDict whereParams = [];
        StrList where = [];
        var filterIndex = 0;
        foreach (var filter in filters)
        {
            var paramName = "lookup_filter_" + filterIndex;
            where.Add($"{db.qid(filter.Key)} = @{paramName}");
            whereParams[paramName] = filter.Value;
            filterIndex++;
        }

        var hasStatus = !string.IsNullOrEmpty(field_status);
        IntList selectedIds = valueFromIname ? [] : listSelectedLookupIds(def, selected_id);
        StrList selectedValues = valueFromIname ? listSelectedLookupValues(def, selected_id) : [];
        var selectedSource = lookupSelectedSource(def, selected_id);
        var selectedIsEnumerable = selectedSource is IEnumerable && selectedSource is not string;

        if (hasStatus)
        {
            whereParams["status_active"] = STATUS_ACTIVE;
            if (selectedIds.Count > 0 || selectedValues.Count > 0)
            {
                whereParams["status_deleted"] = STATUS_DELETED;
                var selectedSql = valueFromIname
                    ? lookupSelectedValuesSql(field_iname, selectedValues, whereParams, selectedIsEnumerable)
                    : lookupSelectedIdsSql(field_id, selectedIds, whereParams, selectedIsEnumerable);

                if (isSelectedLookupFilterBypassAllowed(def, filters))
                {
                    var filterSql = where.Count > 0 ? $"({string.Join(" AND ", where)})" : "";
                    var activeSql = filterSql.Length > 0
                        ? $"({filterSql} AND {db.qid(field_status)} = @status_active)"
                        : $"{db.qid(field_status)} = @status_active";
                    var selectedVisibleSql = $"({db.qid(field_status)} <> @status_deleted AND {selectedSql})";
                    where = [$"({activeSql} OR {selectedVisibleSql})"];
                }
                else
                {
                    where.Add($"{db.qid(field_status)} <> @status_deleted");
                    where.Add($"({db.qid(field_status)} = @status_active OR {selectedSql})");
                }
            }
            else
                where.Add($"{db.qid(field_status)} = @status_active");
        }

        var inameSelectSql = string.IsNullOrEmpty(inameSql) ? db.qid(field_iname) : inameSql;
        var statusSelectSql = hasStatus ? db.qid(field_status) : STATUS_ACTIVE.toStr();
        var sql = $@"
SELECT {db.qid(valueFromIname ? field_iname : field_id)} AS id,
       {inameSelectSql} AS iname,
       {statusSelectSql} AS status
FROM {db.qid(table_name)}
WHERE {(where.Count > 0 ? string.Join(" AND ", where) : "1=1")}
ORDER BY {getOrderBy()}";
        return labelInactiveLookupOptions(db.arrayp(sql, whereParams));
    }

    /// <summary>
    /// Allows a model-specific presentation lookup to show a saved selected row that no longer matches option filters.
    /// </summary>
    protected virtual bool isSelectedLookupFilterBypassAllowed(FwDict? def, FwDict filters)
    {
        return false;
    }

    /// <summary>
    /// Builds name-valued option rows for legacy controls that store display names instead of ids.
    /// </summary>
    /// <param name="def">Dynamic field definition or lookup parameters.</param>
    /// <param name="selected_id">Explicit selected name or names for hand-written forms.</param>
    /// <returns>Option rows whose `id` and `iname` are both based on <see cref="field_iname"/>.</returns>
    public virtual FwList listSelectOptionsName(FwDict? def = null, object? selected_id = null)
    {
        return listSelectOptions(def, selected_id, valueFromIname: true);
    }

    /// <summary>
    /// Builds active autocomplete option rows for lookup search results.
    /// </summary>
    /// <param name="q">User-entered search prefix or numeric id.</param>
    /// <param name="def">Dynamic field definition or lookup parameters.</param>
    /// <param name="limit">Maximum number of rows to return; values less than one disable limiting.</param>
    /// <param name="selected_id">Unused compatibility parameter for callers that share lookup signatures.</param>
    /// <returns>Active autocomplete rows with `id` and `iname`.</returns>
    public virtual FwList listSelectOptionsAutocomplete(string q, FwDict? def = null, int limit = 5, object? selected_id = null)
    {
        var table = db.qid(table_name);
        var qfield_id = db.qid(field_id);
        var qfield_iname = db.qid(field_iname);
        var where = $"({qfield_iname} LIKE @iname OR {qfield_id} = @id)";
        FwDict where_params = new()
        {
            { "iname", q + "%" },
            { "id", q.toInt() },
        };

        if (!string.IsNullOrEmpty(field_status))
        {
            where += $" AND {db.qid(field_status)} = @status";
            where_params["status"] = STATUS_ACTIVE;
        }

        where += $" AND ({autocompleteWhere(where_params)})";
        var sql = $"SELECT {qfield_id} AS id, {qfield_iname} AS iname FROM {table} WHERE {where} ORDER BY {getOrderBy()}";
        if (limit > 0)
            sql = db.limit(sql, limit);
        return db.arrayp(sql, where_params);
    }

    /// <summary>
    /// Adds model-owned visibility to autocomplete queries before sorting and limiting.
    /// Overrides add SQL parameters to the supplied dictionary and return a predicate.
    /// </summary>
    protected virtual string autocompleteWhere(FwDict parameters)
    {
        return "1=1";
    }

    /// <summary>
    /// Returns selected lookup ids from an explicit argument, dynamic `selected_id`, or the current
    /// record field value. The ids are used only when the caller has edit context.
    /// </summary>
    /// <param name="def">Dynamic field definition that may contain `i`, `field`, `record_id`, or `selected_id`.</param>
    /// <param name="selected_id">Explicit id or id collection supplied by the caller.</param>
    /// <returns>Distinct positive integer ids to preserve as inactive edit-form exceptions.</returns>
    public virtual IntList listSelectedLookupIds(FwDict? def = null, object? selected_id = null)
    {
        IntList result = [];
        foreach (var value in listSelectedLookupValues(def, selected_id))
        {
            var id = value.toInt();
            if (id > 0 && !result.Contains(id))
                result.Add(id);
        }
        return result;
    }

    /// <summary>
    /// Returns selected lookup values from an explicit argument, dynamic `selected_id`, or the current record field.
    /// </summary>
    /// <param name="def">Dynamic field definition that may contain `i`, `field`, `record_id`, or `selected_id`.</param>
    /// <param name="selected_id">Explicit selected value or value collection.</param>
    /// <returns>Distinct non-empty selected values.</returns>
    protected virtual StrList listSelectedLookupValues(FwDict? def = null, object? selected_id = null)
    {
        if (def != null)
        {
            if (def.TryGetValue("record_id", out object? recordId))
            {
                if (recordId.toInt() <= 0)
                    return [];
            }
            else if (def["i"] is FwDict item && item["id"].toInt() <= 0)
                return [];
        }
        else if (selected_id == null)
            return [];

        object? source = lookupSelectedSource(def, selected_id);

        StrList result = [];

        void addValue(object? value)
        {
            var text = value.toStr().Trim();
            if (text.Length > 0 && !result.Contains(text))
                result.Add(text);
        }

        if (source is string)
            addValue(source);
        else if (source is IEnumerable enumerable)
        {
            foreach (var value in enumerable)
                addValue(value);
        }
        else
            addValue(source);

        return result;
    }

    /// <summary>
    /// Resolves the selected lookup value source from explicit arguments or dynamic edit context.
    /// </summary>
    /// <param name="def">Dynamic field definition that may contain selected state.</param>
    /// <param name="selected_id">Explicit selected value or values.</param>
    /// <returns>The selected value source, or null when none is available.</returns>
    protected virtual object? lookupSelectedSource(FwDict? def = null, object? selected_id = null)
    {
        if (selected_id != null || def == null)
            return selected_id;

        if (def.TryGetValue("selected_id", out object? defSelected))
            return defSelected;

        if (def["i"] is FwDict item)
        {
            var field = def["field"].toStr();
            if (!string.IsNullOrEmpty(field))
                return item[field];
        }

        return null;
    }

    /// <summary>
    /// Builds an id selected-value predicate for a lookup query.
    /// </summary>
    /// <param name="fieldName">Id field name.</param>
    /// <param name="selectedIds">Selected ids.</param>
    /// <param name="whereParams">Parameter bag for scalar selected id.</param>
    /// <param name="forceIn">When true, use an `IN` predicate even for one selected id.</param>
    /// <returns>SQL predicate matching selected ids.</returns>
    protected virtual string lookupSelectedIdsSql(string fieldName, IntList selectedIds, FwDict whereParams, bool forceIn = false)
    {
        if (selectedIds.Count == 1 && !forceIn)
        {
            whereParams["selected_id"] = selectedIds[0];
            return $"{db.qid(fieldName)} = @selected_id";
        }
        return $"{db.qid(fieldName)}{db.insqli(selectedIds)}";
    }

    /// <summary>
    /// Builds a name selected-value predicate for a lookup query.
    /// </summary>
    /// <param name="fieldName">Name field name.</param>
    /// <param name="selectedValues">Selected display values.</param>
    /// <param name="whereParams">Parameter bag for scalar selected value.</param>
    /// <param name="forceIn">When true, use an `IN` predicate even for one selected value.</param>
    /// <returns>SQL predicate matching selected values.</returns>
    protected virtual string lookupSelectedValuesSql(string fieldName, StrList selectedValues, FwDict whereParams, bool forceIn = false)
    {
        if (selectedValues.Count == 1 && !forceIn)
        {
            whereParams["selected_value"] = selectedValues[0];
            return $"{db.qid(fieldName)} = @selected_value";
        }
        return $"{db.qid(fieldName)}{db.insql(selectedValues)}";
    }

    /// <summary>
    /// Adds the inactive suffix and muted CSS class to inactive selected option rows.
    /// </summary>
    /// <param name="rows">Selected option rows to mutate.</param>
    /// <returns>The same row list for fluent use.</returns>
    protected virtual FwList labelInactiveLookupOptions(FwList rows)
    {
        foreach (FwDict row in rows)
        {
            var status = row["status"].toInt();
            if (status == STATUS_ACTIVE || status == STATUS_DELETED)
                continue;

            var name = row["iname"].toStr();
            if (!name.EndsWith(LOOKUP_INACTIVE_SUFFIX, StringComparison.Ordinal))
                row["iname"] = name + LOOKUP_INACTIVE_SUFFIX;
            row["class"] = "text-muted";
        }
        return rows;
    }

    [ObsoleteAttribute("This method is deprecated. Use listSelectOptions instead.", true)]
    public virtual string getSelectOptions(string sel_id)
    {
        return FormUtils.selectOptions(this.listSelectOptions(null, sel_id), sel_id);
    }

    /// <summary>
    /// Returns active autocomplete labels for free-text lookup widgets.
    /// </summary>
    /// <param name="q">Search text matched against <see cref="field_iname"/>.</param>
    /// <param name="limit">Maximum number of labels to return.</param>
    /// <returns>Matching active labels.</returns>
    public virtual StrList listAutocomplete(string q, int limit = 5)
    {
        FwDict where = [];
        where[field_iname] = db.opLIKE("%" + q + "%");
        if (!string.IsNullOrEmpty(field_status))
            where[field_status] = STATUS_ACTIVE;
        return db.col(table_name, where, field_iname, field_iname, limit);
    }

    [ObsoleteAttribute("This method is deprecated. Use listAutocomplete instead.", true)]
    public virtual StrList getAutocompleteList(string q)
    {
        return listAutocomplete(q, 5);
    }

    #endregion

    #region support for junction models/tables
    // override in your specific models when necessary

    /// <summary>
    /// Lists junction rows for a main record id using this model's configured main-id field.
    /// </summary>
    public virtual DBList listByMainId(int main_id, FwDict? def = null)
    {
        if (string.IsNullOrEmpty(junction_field_main_id))
            throw new NotImplementedException();
        return db.array(table_name, DB.h(junction_field_main_id, main_id));
    }

    //similar to listByMainId but by linked_id
    public virtual DBList listByLinkedId(int linked_id, FwDict? def = null)
    {
        if (string.IsNullOrEmpty(junction_field_linked_id))
            throw new NotImplementedException();
        return db.array(table_name, DB.h(junction_field_linked_id, linked_id));
    }

    /// <summary>
    /// sort lookup rows so checked values will be at the top (is_checked desc)
    ///   AND then by [_link]prio field (if junction table has any) - using LINQ
    /// </summary>
    public virtual FwList sortByCheckedPrio(FwList lookup_rows)
    {
        FwList result = [];
        if (!string.IsNullOrEmpty(field_prio))
            result.AddRange((from FwDict h in lookup_rows
                             orderby (h?["_link"] as FwDict)?[field_prio] ?? "", h["is_checked"] descending
                             select h).ToList());
        else
            result.AddRange((from FwDict h in lookup_rows
                             orderby h["is_checked"] descending
                             select h).ToList());
        return result;
    }

    /// <summary>
    /// Lists linked-model lookup rows for a main id and marks selected junction rows with <c>is_checked</c>.
    /// </summary>
    /// <param name="def">Dynamic field definition and lookup parameters passed through to the linked lookup.</param>
    public virtual FwList listLinkedByMainId(int main_id, FwDict? def = null)
    {
        if (junction_model_linked == null)
            throw new ApplicationException("junction_model_linked not defined in model " + this.GetType().Name);

        var linked_rows = listByMainId(main_id, def);
        var selectedIds = new StrList();
        foreach (var lrow in linked_rows)
            selectedIds.Add(lrow[junction_field_linked_id].toStr());

        FwList lookup_rows = junction_model_linked.listSelectOptions(def, selectedIds);
        if (linked_rows != null)
        {
            foreach (FwDict row in lookup_rows)
            {
                // check if linked_rows contain main id
                row["is_checked"] = false;
                row["_link"] = new FwDict();
                foreach (var lrow in linked_rows)
                {
                    // compare LINKED ids
                    var rowId = row["id"].toStr(row[junction_model_linked.field_id].toStr());
                    if (rowId == lrow[junction_field_linked_id].toStr())
                    {
                        row["is_checked"] = true;
                        row["_link"] = lrow;
                        break;
                    }
                }
            }

            lookup_rows = filterAndSortChecked(lookup_rows, def);
        }
        return lookup_rows;
    }

    /// <summary>
    /// Lists main-model lookup rows for a linked id and marks selected junction rows with <c>is_checked</c>.
    /// </summary>
    /// <param name="def">Dynamic field definition and lookup parameters passed through to the main lookup.</param>
    public virtual FwList listMainByLinkedId(int linked_id, FwDict? def = null)
    {
        if (junction_model_main == null)
            throw new ApplicationException("junction_model_main not defined in model " + this.GetType().Name);

        var linked_rows = listByLinkedId(linked_id, def);
        var selectedIds = new StrList();
        foreach (var lrow in linked_rows)
            selectedIds.Add(lrow[junction_field_main_id].toStr());

        FwList lookup_rows = junction_model_main.listSelectOptions(def, selectedIds);
        if (linked_rows != null)
        {
            foreach (FwDict row in lookup_rows)
            {
                // check if linked_rows contain main id
                row["is_checked"] = false;
                row["_link"] = new FwDict();
                foreach (var lrow in linked_rows)
                {
                    // compare MAIN ids
                    var rowId = row["id"].toStr(row[junction_model_main.field_id].toStr());
                    if (rowId == lrow[junction_field_main_id].toStr())
                    {
                        row["is_checked"] = true;
                        row["_link"] = lrow;
                        break;
                    }
                }
            }

            lookup_rows = filterAndSortChecked(lookup_rows, def);
        }
        return lookup_rows;
    }

    protected FwList setMultiListChecked(FwList rows, IList<string>? ids, FwDict? def = null)
    {
        var result = rows;

        var is_checked_only = def?["lookup_checked_only"].toBool() ?? false;

        if (ids != null && ids.Count > 0)
        {
            foreach (FwDict row in rows)
                row["is_checked"] = ids.Contains(row["id"].toStr(row[this.field_id].toStr()));

            // now sort so checked values will be at the top - using LINQ
            result = filterAndSortChecked(rows, def);
        }
        else if (is_checked_only)
            // return no items if no checked
            result = [];
        return result;
    }

    protected FwList filterAndSortChecked(FwList rows, FwDict? def = null)
    {
        var is_checked_only = def?["lookup_checked_only"].toBool() ?? false;
        if (is_checked_only)
        {
            var result = new FwList();
            result.AddRange((from FwDict h in rows
                             where h["is_checked"].toBool()
                             select h).ToList());
            return result;
        }
        else
            return sortByCheckedPrio(rows);

    }

    /// <summary>
    /// Lists lookup rows, marks selected ids with <c>is_checked</c>, and sorts checked rows first.
    /// </summary>
    /// <param name="ids">Selected lookup ids.</param>
    /// <param name="def">Dynamic field definition and lookup parameters.</param>
    public virtual FwList listWithChecked(StrList? ids, FwDict? def = null)
    {
        var rows = setMultiListChecked(this.listSelectOptions(def, ids), ids, def);
        return rows;
    }

    /// <summary>
    /// Lists lookup rows for comma-separated selected ids, marks them checked, and sorts checked rows first.
    /// </summary>
    /// <param name="def">Dynamic field definition and lookup parameters.</param>
    public virtual FwList listWithChecked(string sel_ids, FwDict? def = null)
    {
        StrList ids = Utils.isEmpty(sel_ids) ? [] : new(sel_ids.Split(","));
        return this.listWithChecked(ids, def);
    }

    /// <summary>
    /// Returns linked ids for a main id from this junction table.
    /// </summary>
    public virtual StrList colLinkedIdsByMainId(int main_id)
    {
        return db.col(table_name, DB.h(junction_field_main_id, main_id), db.qid(junction_field_linked_id));
    }
    /// <summary>
    /// Returns main ids for a linked id from this junction table.
    /// </summary>
    public virtual StrList colMainIdsByLinkedId(int linked_id)
    {
        return db.col(table_name, DB.h(junction_field_linked_id, linked_id), db.qid(junction_field_main_id));
    }

    public virtual string getJunctionFieldStatus()
    {
        return !string.IsNullOrEmpty(junction_field_status) ? junction_field_status : field_status;
    }

    public virtual void setUnderUpdateByMainId(int main_id)
    {
        var junction_field_status = getJunctionFieldStatus();

        if (string.IsNullOrEmpty(junction_field_status) || string.IsNullOrEmpty(junction_field_main_id)) return; //if no status or linked field - do nothing

        is_under_bulk_update = true;

        db.update(table_name, DB.h(junction_field_status, STATUS_UNDER_UPDATE), DB.h(junction_field_main_id, main_id));
    }

    public virtual void deleteUnderUpdateByMainId(int main_id)
    {
        var junction_field_status = getJunctionFieldStatus();

        if (string.IsNullOrEmpty(junction_field_status) || string.IsNullOrEmpty(junction_field_main_id)) return; //if no status or linked field - do nothing

        var where = new FwDict()
        {
            {junction_field_main_id, main_id},
            {junction_field_status, STATUS_UNDER_UPDATE},
        };
        db.del(table_name, where);

        is_under_bulk_update = false;
    }

    // used when the main record must be permanently deleted
    public virtual void deleteByMainId(int main_id)
    {
        if (string.IsNullOrEmpty(junction_field_main_id)) return; //if no linked field - do nothing

        var where = new FwDict() { { junction_field_main_id, main_id } };
        db.del(table_name, where);
    }

    /// <summary>
    ///  generic update (and add/del) for junction table
    /// </summary>
    /// <param name="junction_table_name">junction table name that contains id_name and link_id_name fields</param>
    /// <param name="main_id">main id</param>
    /// <param name="main_id_name">field name for main id</param>
    /// <param name="linked_id_name">field name for linked id</param>
    /// <param name="linked_keys">hashtable with keys as link id (as passed from web)</param>
    public virtual void updateJunction(string junction_table_name, int main_id, string main_id_name, string linked_id_name, FwDict linked_keys)
    {
        FwDict fields = [];
        FwDict where = [];
        var link_table_field_status = getJunctionFieldStatus();

        // set all fields as under update
        fields[link_table_field_status] = STATUS_UNDER_UPDATE;
        where[main_id_name] = main_id;
        db.update(junction_table_name, fields, where);

        if (linked_keys != null)
        {
            foreach (string linked_id in linked_keys.Keys)
            {
                if (!linked_keys[linked_id].toBool())
                    continue;

                fields = [];
                fields[main_id_name] = main_id;
                fields[linked_id_name] = linked_id;
                fields[link_table_field_status] = STATUS_ACTIVE;

                where = [];
                where[main_id_name] = main_id;
                where[linked_id_name] = linked_id;
                db.updateOrInsert(junction_table_name, fields, where);
            }
        }

        // remove those who still not updated (so removed)
        where = [];
        where[main_id_name] = main_id;
        where[link_table_field_status] = STATUS_UNDER_UPDATE;
        db.del(junction_table_name, where);
    }

    /// <summary>
    /// Hook for adding extra junction fields while syncing linked ids for a main id.
    /// </summary>
    public virtual void updateJunctionByMainIdAdditional(FwDict linked_keys, string link_id, FwDict fields)
    {
        if (!string.IsNullOrEmpty(field_prio) && linked_keys.ContainsKey(field_prio + "_" + link_id))
            fields[field_prio] = linked_keys[field_prio + "_" + link_id].toInt();// get value from prio_ID
    }

    /// <summary>
    /// Syncs junction rows for a main id from posted linked-id checkbox keys, deleting rows omitted from the submission.
    /// </summary>
    /// <param name="linked_keys">Posted values keyed by linked id, for example <c>companies[123]=1</c>.</param>
    public virtual void updateJunctionByMainId(int main_id, FwDict linked_keys)
    {
        var link_table_field_status = getJunctionFieldStatus();

        // set all rows as under update
        setUnderUpdateByMainId(main_id);

        if (linked_keys != null)
        {
            foreach (string link_id in linked_keys.Keys)
            {
                if (link_id.toInt() == 0 || !linked_keys[link_id].toBool())
                    continue; // skip non-id, ex prio_ID

                FwDict fields = [];
                fields[junction_field_main_id] = main_id;
                fields[junction_field_linked_id] = link_id;
                fields[link_table_field_status] = STATUS_ACTIVE;

                // additional fields here
                updateJunctionByMainIdAdditional(linked_keys, link_id, fields);

                FwDict where = [];
                where[junction_field_main_id] = main_id;
                where[junction_field_linked_id] = link_id;
                db.updateOrInsert(table_name, fields, where);
            }
        }

        // remove those who still not updated (so removed)
        deleteUnderUpdateByMainId(main_id);
    }

    /// <summary>
    /// Hook for adding extra junction fields while syncing main ids for a linked id.
    /// </summary>
    public virtual void updateJunctionByLinkedIdAdditional(FwDict linked_keys, string main_id, FwDict fields)
    {
        if (string.IsNullOrEmpty(field_prio) && linked_keys.ContainsKey(field_prio + "_" + main_id))
            fields[field_prio] = linked_keys[field_prio + "_" + main_id].toInt();// get value from prio_ID
    }

    /// <summary>
    /// Syncs junction rows for a linked id from posted main-id checkbox keys, deleting rows omitted from the submission.
    /// </summary>
    /// <param name="main_keys">Posted values keyed by main id, for example <c>users[123]=1</c>.</param>
    public virtual void updateJunctionByLinkedId(int linked_id, FwDict main_keys)
    {
        FwDict fields = [];
        FwDict where = [];
        var link_table_field_status = getJunctionFieldStatus();

        // set all fields as under update
        fields[link_table_field_status] = STATUS_UNDER_UPDATE;
        where[junction_field_linked_id] = linked_id;
        db.update(table_name, fields, where);

        if (main_keys != null)
        {
            foreach (string main_id in main_keys.Keys)
            {
                if (main_id.toInt() == 0 || !main_keys[main_id].toBool())
                    continue; // skip non-id, ex prio_ID

                fields = [];
                fields[junction_field_linked_id] = linked_id;
                fields[junction_field_main_id] = main_id;
                fields[link_table_field_status] = STATUS_ACTIVE;

                // additional fields here
                updateJunctionByLinkedIdAdditional(main_keys, main_id, fields);

                where = [];
                where[junction_field_linked_id] = linked_id;
                where[junction_field_main_id] = main_id;
                //logger(fields);
                db.updateOrInsert(table_name, fields, where);
            }
        }

        // remove those who still not updated (so removed)
        where = [];
        where[junction_field_linked_id] = linked_id;
        where[link_table_field_status] = STATUS_UNDER_UPDATE;
        db.del(table_name, where);
    }
    #endregion

    #region dynamic subtable component
    // override in your specific models when necessary
    public virtual void prepareSubtable(FwList list_rows, int related_id, FwDict? def = null)
    {
        foreach (FwDict row in list_rows)
        {
            //if row_id starts with "new-" - set flag is_new
            row["is_new"] = row["id"].toStr().StartsWith("new-");

            // for non-Vue - add def to each row
            if (!fw.isJsonExpected())
            {
                row["def"] = def;
            }
        }
    }

    // override in your specific models when necessary, add defaults for new record
    public virtual void prepareSubtableAddNew(FwList list_rows, int related_id, FwDict? def = null)
    {
        var id = "new-" + DateTimeOffset.Now.ToUnixTimeMilliseconds(); //generate unique id based on time for sequental adding
        var item = new FwDict()
        {
            { "id", id }
        };
        list_rows.Add(item);
    }
    #endregion

    #region support for sortable records
    public int updatePrioRange(int inc_value, int from_prio, int to_prio)
    {
        var field_prioq = db.qid(field_prio);
        var p = DB.h("inc_value", inc_value, "from_prio", from_prio, "to_prio", to_prio);
        return db.exec("UPDATE " + db.qid(table_name) +
            " SET " + field_prioq + "=" + field_prioq + "+(@inc_value)" +
            " WHERE " + field_prioq + " BETWEEN @from_prio AND @to_prio", p);
    }

    public int updatePrio(int id, int prio)
    {
        return db.update(table_name, DB.h(field_prio, prio), DB.h(field_id, id));
    }

    // reorder prio column
    public bool reorderPrio(string sortdir, int id, int under_id, int above_id)
    {
        if (sortdir != "asc" && sortdir != "desc")
            throw new ApplicationException("Wrong sort directrion");

        if (string.IsNullOrEmpty(field_prio))
            return false;

        int id_prio = one(id)[field_prio].toInt();

        // detect reorder
        if (under_id > 0)
        {
            // under id present
            int under_prio = one(under_id)[field_prio].toInt();
            if (sortdir == "asc")
            {
                if (id_prio < under_prio)
                {
                    // if my prio less than under_prio - make all records between old prio and under_prio as -1
                    updatePrioRange(-1, id_prio, under_prio);
                    // and set new id prio as under_prio
                    updatePrio(id, under_prio);
                }
                else
                {
                    // if my prio more than under_prio - make all records between old prio and under_prio as +1
                    updatePrioRange(+1, (under_prio + 1), id_prio);
                    // and set new id prio as under_prio+1
                    updatePrio(id, under_prio + 1);
                }
            }
            else
                // desc
                if (id_prio < under_prio)
            {
                // if my prio less than under_prio - make all records between old prio and under_prio-1 as -1
                updatePrioRange(-1, id_prio, under_prio - 1);
                // and set new id prio as under_prio-1
                updatePrio(id, under_prio - 1);
            }
            else
            {
                // if my prio more than under_prio - make all records between under_prio and old prio as +1
                updatePrioRange(+1, under_prio, id_prio);
                // and set new id prio as under_prio
                updatePrio(id, under_prio);
            }
        }
        else if (above_id > 0)
        {
            // above id present
            int above_prio = one(above_id)[field_prio].toInt();
            if (sortdir == "asc")
            {
                if (id_prio < above_prio)
                {
                    // if my prio less than under_prio - make all records between old prio and above_prio-1 as -1
                    updatePrioRange(-1, id_prio, above_prio - 1);
                    // and set new id prio as under_prio
                    updatePrio(id, above_prio - 1);
                }
                else
                {
                    // if my prio more than under_prio - make all records between above_prio and old prio as +1
                    updatePrioRange(+1, above_prio, id_prio);
                    // and set new id prio as under_prio+1
                    updatePrio(id, above_prio);
                }
            }
            else
                // desc
                if (id_prio < above_prio)
            {
                // if my prio less than under_prio - make all records between old prio and above_prio as -1
                updatePrioRange(-1, id_prio, above_prio);
                // and set new id prio as above_prio
                updatePrio(id, above_prio);
            }
            else
            {
                // if my prio more than under_prio - make all records between above_prio+1 and old prio as +1
                updatePrioRange(+1, above_prio + 1, id_prio);
                // and set new id prio as under_prio+1
                updatePrio(id, above_prio + 1);
            }
        }
        else
            // bad reorder call - ignore
            return false;

        return true;
    }
    #endregion


    #region frontend(json) output support and export
    /// <summary>
    /// to filter item for json output - remove sensitive fields, add calculated fields, etc
    /// </summary>
    public virtual void filterForJson(FwDict item)
    {
        //first, remove sensitive fields
        foreach (string fieldname in Utils.qw(json_fields_exclude))
            if (item.ContainsKey(fieldname))
                item.Remove(fieldname);

        //then perform necessary transformations
        var table_schema = getTableSchema();
        //iterate over item.Keys, but make it static array to avoid "collection was modified" error
        var keys = item.Keys.ToArray();
        foreach (string fieldname in keys)
        {
            var fieldname_lc = fieldname.ToLower();
            if (!table_schema.ContainsKey(fieldname_lc)) continue;

            var field_schema = table_schema[fieldname_lc] as FwDict ?? [];

            var fw_type = field_schema["fw_type"].toStr();
            var fw_subtype = field_schema["fw_subtype"].toStr();

            if (fw_subtype == "bit")
            {
                //if field is exactly BIT - convert from True/False to 1/0
                item[fieldname] = item[fieldname].toBool() ? 1 : 0;
            }
            else if (fw_type == "date")
            {
                DateTime? dt = item[fieldname] switch
                {
                    DateTime d => d,
                    _ => DateUtils.SQL2Date(item[fieldname].toStr()),
                };
                item[fieldname] = dt == null ? "" : DateUtils.Date2SQL((DateTime)dt);
            }
            else if (fw_type == "datetime" || fw_type == "datetimeoffset")
            {
                item[fieldname] = fw.formatUserDateTime(item[fieldname], true); //ISO format
            }
            // ADD OTHER CONVERSIONS HERE if necessary
        }
    }

    /// <summary>
    /// filter list of items for json output
    /// </summary>
    public virtual FwList filterListForJson(IList rows)
    {
        FwList result = [];
        foreach (FwDict row in rows)
        {
            filterForJson(row);
            result.Add(row);
        }
        return result;
    }

    /// <summary>
    /// filter list of items for json output for list options, leave only keys:
    ///   id, iname, is_checked (if exists), prio (if exists)
    /// </summary>
    /// <param name="rows">list of <see cref="FwDict"/> entries</param>
    public virtual FwList filterListOptionsForJson(IList rows)
    {
        FwList result = [];
        foreach (FwDict row in rows)
        {
            FwDict item = [];
            item["id"] = row["id"] ?? row[field_id];
            item["iname"] = row["iname"] ?? row[field_iname];
            if (row.TryGetValue("is_checked", out object? ic))
                item["is_checked"] = ic;
            if (row.TryGetValue("class", out object? classValue))
                item["class"] = classValue;
            if (row.TryGetValue(field_prio, out object? fp))
                item[field_prio] = fp;
            result.Add(item);
        }
        return result;
    }

    public virtual StringBuilder getCSVExport()
    {
        FwDict where = [];
        if (!string.IsNullOrEmpty(field_status))
            where[field_status] = STATUS_ACTIVE;

        string[] aselect_fields = [];
        if (!string.IsNullOrEmpty(csv_export_fields))
            aselect_fields = Utils.qw(csv_export_fields);

        var rows = db.array(table_name, where, "", aselect_fields);
        return Utils.getCSVExport(csv_export_headers, csv_export_fields, rows);
    }
    #endregion

    public void Dispose()
    {
        fw.Dispose();
        GC.SuppressFinalize(this);
    }
}
