using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
// Code generation for Developers
//
// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2024  Oleg Savchuk www.osalabs.com

namespace osafw;

class DevCodeGen
{
    public const string DB_SQL_PATH = "/App_Data/sql/database.sql"; // relative to site_root
    public const string DB_JSON_PATH = "/dev/db.json";
    public const string ENTITIES_PATH = "/dev/entities.txt";
    public const string SYS_FIELDS = "id status add_time add_users_id upd_time upd_users_id"; // system fields
    private const int FORM_COL_PRIMARY = 0;
    private const int FORM_COL_SECONDARY = 1;
    private const int FORM_COL_META = FORM_COL_SECONDARY;
    private const int FORM_COL_COUNT = 2;
    private const int FORM_BALANCE_FIELD_COUNT = 8;

    private readonly FW fw;
    private readonly DB db;

    //constructor - accept fw
    public DevCodeGen(FW fw, DB? db = null)
    {
        this.fw = fw;
        if (db == null)
            // if db not passed - use default db
            this.db = fw.db;
        else
            this.db = db;
    }

    public static DevCodeGen init(FW fw, DB? db = null)
    {
        return new DevCodeGen(fw, db);
    }

    public static void replaceInFile(string filepath, FwDict strings)
    {
        var content = Utils.getFileContent(filepath);
        if (content.Length == 0)
            return;

        foreach (string str in strings.Keys)
            content = content.Replace(str, strings[str].toStr());

        Utils.setFileContent(filepath, ref content);
    }

    // replaces strings in all files under defined dir
    // RECURSIVE!
    private static void replaceInFiles(string dir, FwDict strings)
    {
        foreach (string filename in Directory.GetFiles(dir))
            replaceInFile(filename, strings);

        // dive into dirs
        foreach (string foldername in Directory.GetDirectories(dir))
            replaceInFiles(foldername, strings);
    }

    private string entityFieldToSQLType(FwDict entity)
    {
        string result;

        var fw_subtype = entity["fw_subtype"].toStr();
        if (db.dbtype == DB.DBTYPE_SQLITE)
        {
            return entity["fw_type"].toStr() switch
            {
                "int" => "INTEGER",
                "float" => fw_subtype == "decimal" || fw_subtype == "currency" ? "NUMERIC" : "REAL",
                "date" => "DATE",
                "datetime" => fw_subtype == "datetimeoffset" ? "DATETIMEOFFSET" : "DATETIME",
                "datetimeoffset" => "DATETIMEOFFSET",
                _ => "TEXT",
            };
        }

        switch (entity["fw_type"])
        {
            case "int":
                {
                    if (fw_subtype == "boolean" || fw_subtype == "bit")
                        result = "BIT";
                    else if (entity["numeric_precision"].toInt() == 3 || fw_subtype == "tinyint")
                        result = "TINYINT";
                    else if (entity["numeric_precision"].toInt() == 5 || fw_subtype == "smallint")
                        result = "SMALLINT";
                    else
                        result = "INT";
                    break;
                }

            case "float":
                {
                    if (fw_subtype == "currency")
                        result = "DECIMAL(18,2)";
                    else if (fw_subtype == "decimal")
                        result = "DECIMAL(" + entity["numeric_precision"].toInt() + "," + entity["numeric_scale"].toInt() + ")";
                    else
                        result = "FLOAT";
                    break;
                }

            case "date":
                {
                    result = "DATE";
                    break;
                }

            case "datetime":
                {
                    result = fw_subtype == "datetimeoffset" ? "DATETIMEOFFSET" : "DATETIME2";
                    break;
                }
            case "datetimeoffset":
                {
                    result = "DATETIMEOFFSET";
                    break;
                }

            default:
                {
                    result = "NVARCHAR";
                    var maxlen = entity["maxlen"].toInt();
                    if (maxlen > 0 & maxlen < 256)
                        result += "(" + entity["maxlen"] + ")";
                    else
                        result += "(MAX)";
                    break;
                }
        }

        return result;
    }

    private string entityFieldToSQLDefault(FwDict entity)
    {
        var result = "";
        if (entity["default"] == null)
            return result;

        string def = entity["default"].toStr();
        result += " DEFAULT ";
        // remove outer parentheses if any
        def = Regex.Replace(def, @"^\((.+)\)$", "$1");
        def = Regex.Replace(def, @"^\((.+)\)$", "$1"); // and again because of ((0)) but don't touch (getdate())

        if (Regex.IsMatch(def, @"^\d+$"))
            // only digits
            result += def;
        else if (def.ToLower().StartsWith("getdate") || Regex.IsMatch(def, @"^\=?now\(?\)?$", RegexOptions.IgnoreCase))
            // access now() => provider current timestamp
            result += db.dbtype == DB.DBTYPE_SQLITE ? "CURRENT_TIMESTAMP" : "GETDATE()";
        else
        {
            // any other text - quote
            def = Regex.Replace(def, "^'(.*)'$", "$1"); // remove outer quotes if any

            if (entity["fw_type"].toStr() == "int")
                // if field type int - convert to int
                result += "(" + db.qi(def) + ")";
            else
                result += "(" + db.q(def) + ")";
        }

        return result;
    }

    // For demos.demo_dicts_id, SQLite emits REFERENCES demo_dicts(id).
    // SQL Server adds CONSTRAINT FK_demos_demo_dicts FOREIGN KEY before REFERENCES.
    private string entityFieldToSQLForeignKey(FwDict field, FwDict entity)
    {
        var result = "";

        if (!entity.TryGetValue("foreign_keys", out object? value))
            return result;

        foreach (FwDict fk in value as FwList ?? [])
        {
            fw.logger("CHECK FK:", fk["column"].toStr(), "=", field["name"].toStr());
            if (fk["column"].toStr() == field["name"].toStr())
            {
                //build FK name as FK_TABLE_FIELDWITHOUTID
                var fk_name = fk["column"].toStr();
                fk_name = Regex.Replace(fk_name, "_id$", "", RegexOptions.IgnoreCase);
                if (db.dbtype == DB.DBTYPE_SQLITE)
                    result = " REFERENCES " + db.qid(fk["pk_table"].toStr(), false) + "(" + db.qid(fk["pk_column"].toStr(), false) + ")";
                else
                    result = " CONSTRAINT FK_" + entity["fw_name"].toStr() + "_" + Utils.name2fw(fk_name) + " FOREIGN KEY REFERENCES " + db.qid(fk["pk_table"].toStr(), false) + "(" + db.qid(fk["pk_column"].toStr(), false) + ")";
                break;
            }
        }
        fw.logger("FK result: ", result);

        return result;
    }

    // convert db.json entity to SQL CREATE TABLE
    private string entity2SQL(FwDict entity)
    {
        var table_name = entity["table"].toStr();
        var is_sqlite = db.dbtype == DB.DBTYPE_SQLITE;
        var result = "CREATE TABLE " + db.qid(table_name, false) + " (" + Environment.NewLine;

        var indexes = entity["indexes"] as FwDict;
        var i = 1;
        var fields = entity["fields"] as FwList ?? [];
        var has_sqlite_inline_pk = is_sqlite && fields.Any(field => (field as FwDict)?["is_identity"].toBool() == true);
        foreach (FwDict field in fields)
        {
            var fsql = "";
            var field_name = field["name"].toStr();
            if (field_name == "status")
                fsql += Environment.NewLine; // add empty line before system fields starting with "status"

            fsql += "  " + db.qid(field_name, false).PadRight(21, ' ') + " " + entityFieldToSQLType(field);
            if (field["is_identity"].toBool())
            {
                if (is_sqlite)
                {
                    fsql += " PRIMARY KEY AUTOINCREMENT";
                }
                else
                {
                    fsql += " IDENTITY(1, 1)";
                    if (indexes == null || !indexes.ContainsKey("PK"))
                        fsql += " PRIMARY KEY CLUSTERED";
                }
            }

            if (!field["is_identity"].toBool() || !is_sqlite)
            {
                fsql += field["is_nullable"].toBool() ? "" : " NOT NULL";
                fsql += entityFieldToSQLDefault(field);
                fsql += entityFieldToSQLForeignKey(field, entity);
            }
            fsql += (i < fields.Count ? "," : "");
            if (field.TryGetValue("comments", out object? value))
                fsql = fsql.PadRight(64, ' ') + "-- " + value.toStr();

            result += fsql + Environment.NewLine;
            i += 1;
        }

        StrList sqlite_indexes = [];
        if (indexes != null)
        {
            //sort indexes keys this way: PK (always first), then by number in suffix - UX1, IX2, UX3, IX4, IX5, IX6, ...
            var keys = new StrList(indexes.Keys);
            keys.Sort((a, b) =>
            {
                var a2 = a.Substring(2);
                var b2 = b.Substring(2);
                if (a2 == "PK")
                    return -1;
                if (b2 == "PK")
                    return 1;
                return a2.CompareTo(b2);
            });

            foreach (string index_prefix in keys)
            {
                var isql = ", ";
                var prefix2 = index_prefix.Substring(0, 2);
                if (prefix2 == "PK")
                {
                    if (has_sqlite_inline_pk)
                        continue;

                    //PRIMARY KEY CLUSTERED (field, field,...)
                    isql += is_sqlite ? "PRIMARY KEY " : "PRIMARY KEY CLUSTERED ";
                }
                else
                {
                    if (is_sqlite)
                    {
                        var unique = prefix2 == "UX" ? "UNIQUE " : "";
                        sqlite_indexes.Add("CREATE " + unique + "INDEX " + db.qid(index_prefix + "_" + table_name, false) + " ON " + db.qid(table_name, false) + " (" + indexes[index_prefix] + ")");
                        continue;
                    }

                    //INDEX [UI]X123_tablename [UNIQUE] (field, field,...)
                    isql += "INDEX " + index_prefix + "_" + table_name;
                    isql += (prefix2 == "UX" ? " UNIQUE " : " ");
                }

                isql += "(" + indexes[index_prefix] + ")";
                result += isql + Environment.NewLine;
            }
        }

        result += ")";
        if (sqlite_indexes.Count > 0)
            result += ";" + Environment.NewLine + string.Join(";" + Environment.NewLine, sqlite_indexes);

        return result;
    }

    public void createDatabaseFromDBJson()
    {
        if (!fw.config("IS_DEV").toBool() || fw.userAccessLevel < Users.ACL_SITEADMIN)
            throw new AuthException("Recreating tables requires Development mode and Site Admin access.");

        var config_file = fw.config("template") + DB_JSON_PATH;
        var entities = DevEntityBuilder.loadJson<FwList>(config_file);

        if (db.dbtype == DB.DBTYPE_SQLITE)
            db.exec("PRAGMA foreign_keys=OFF");
        else
        {
            // drop all FKs we created before, so we'll be able to drop tables later
            DBList fks = db.arrayp(@"SELECT fk.name, o.name as table_name
                        FROM sys.foreign_keys fk, sys.objects o
                        where fk.is_system_named=0
                          and o.object_id=fk.parent_object_id", DB.h());
            foreach (var fk in fks)
                db.exec("ALTER TABLE " + db.qid(fk["table_name"], false) + " DROP CONSTRAINT " + db.qid(fk["name"], false));
        }

        foreach (FwDict entity in entities)
        {
            var sql = entity2SQL(entity);
            // create db tables directly in db

            try
            {
                db.exec("DROP TABLE IF EXISTS " + db.qid(entity["table"].toStr(), false));
            }
            catch (Exception ex)
            {
                fw.logger(ex.Message);
            }

            db.execMultipleSQL(sql);
        }

        if (db.dbtype == DB.DBTYPE_SQLITE)
            db.exec("PRAGMA foreign_keys=ON");
    }

    public void createDBSQLFromDBJson()
    {
        var config_file = fw.config("template") + DB_JSON_PATH;
        var entities = DevEntityBuilder.loadJson<FwList>(config_file);

        var database_sql = "";
        foreach (FwDict entity in entities)
        {
            var sql = entity2SQL(entity);
            // only create App_Data/database.sql
            // add drop
            if (entity.TryGetValue("comments", out object? value))
            {
                //comments can contain new lines - comment each line separately
                var commentsRaw = value.toStr();
                var comments = Regex.Split(commentsRaw, "[\r\n]+");
                foreach (string comment in comments)
                    database_sql += "-- " + comment + Environment.NewLine;
            }

            database_sql += "DROP TABLE IF EXISTS " + db.qid(entity["table"].toStr(), false) + ";" + Environment.NewLine;
            database_sql += sql.TrimEnd(';') + ";" + Environment.NewLine + Environment.NewLine;
        }

        var sql_root = fw.model<FwUpdates>().sqlScriptRoot();
        Directory.CreateDirectory(sql_root);

        var sql_file = Path.Combine(sql_root, "database.sql");
        Utils.setFileContent(sql_file, ref database_sql);
    }

    public void createModelsAndControllersFromDBJson()
    {
        var config_file = fw.config("template") + DB_JSON_PATH;
        var entities = DevEntityBuilder.loadJson<FwList>(config_file);

        foreach (FwDict entity in entities)
        {
            this.createModel(entity);
            this.createController(entity, entities);
        }
    }

    public void createModel(FwDict entity)
    {
        string table_name = entity["table"].toStr();
        string model_name = entity["model_name"].toStr();
        bool is_junction = entity["is_junction"].toBool();

        if (model_name == "")
            model_name = Utils.nameCamelCase(table_name);
        if (table_name == "" || model_name == "")
            throw new UserException("No table name or no model name");

        var path = fw.config("site_root") + @"\App_Code\models";
        // Optional check for a create-only generator. Run before writing the model.
        // if (File.Exists(Path.Combine(path, model_name + ".cs")))
        //     throw new UserException("Model file already exists");

        string mdemo;
        if (is_junction)
        {
            //for junction tables - use DemosDemoDicts.cs as a template
            mdemo = Utils.getFileContent(path + @"\DemosDemoDicts.cs");
            if (mdemo == "")
                throw new ApplicationException("Can't open DemosDemoDicts.cs");

            // replace: DemosDemoDicts => ModelName, demos_demo_dicts => table_name
            mdemo = mdemo.Replace("DemosDemoDicts", model_name);
            mdemo = mdemo.Replace("demos_demo_dicts", table_name);
            mdemo = mdemo.Replace("db_config = \"\"", "db_config = \"" + entity["db_config"].toStr() + "\"");

            // setup junction_* fields from foreign_keys (first is main, second is linked)
            var model_main = "";
            var field_main_id = "";
            var model_linked = "";
            var field_linked_id = "";
            foreach (FwDict fk in (entity["foreign_keys"] as FwList ?? []))
            {
                if (field_main_id == "")
                {
                    model_main = DevEntityBuilder.tablenameToModel(Utils.name2fw(fk["pk_table"].toStr()));
                    field_main_id = fk["column"].toStr();
                }
                else
                {
                    model_linked = DevEntityBuilder.tablenameToModel(Utils.name2fw(fk["pk_table"].toStr()));
                    field_linked_id = fk["column"].toStr();
                }

            }

            mdemo = mdemo.Replace("<Demos>", $"<{model_main}>");
            mdemo = mdemo.Replace("\"demos_id\"", $"\"{field_main_id}\"");

            mdemo = mdemo.Replace("<DemoDicts>", $"<{model_linked}>");
            mdemo = mdemo.Replace("\"demo_dicts_id\"", $"\"{field_linked_id}\"");
        }
        else
        {
            //for regular tables - use DemoDicts.cs as a template

            // copy DemoDicts.cs to model_name.cs
            mdemo = Utils.getFileContent(path + @"\DemoDicts.cs");
            if (mdemo == "")
                throw new ApplicationException("Can't open DemoDicts.cs");

            // replace: DemoDicts => ModelName, demo_dicts => table_name
            mdemo = mdemo.Replace("DemoDicts", model_name);
            mdemo = mdemo.Replace("demo_dicts", table_name);
            mdemo = mdemo.Replace("db_config = \"\"", "db_config = \"" + entity["db_config"] + "\"");

            // generate code for the model's constructor:
            // set field_*
            var codegen = "";
            if (entity.TryGetValue("fields", out object? value))
            {
                var entity_fields = value as FwList ?? [];
                var fields = Utils.array2hashtable(entity_fields, "name");

                // detect id and iname fields
                var i = 1;
                FwDict? fld_int = null;
                FwDict? fld_identity = null;
                FwDict? fld_iname = null;
                var is_normalize_names = false;
                foreach (FwDict fld in entity_fields)
                {
                    // find identity
                    if (fld_identity == null && fld["is_identity"].toBool())
                        fld_identity = fld;

                    // first int field
                    if (fld_int == null && fld["fw_type"].toStr() == "int")
                        fld_int = fld;

                    // for iname - just use 2nd to 4th field which not end with ID, varchar type and has some maxlen
                    if (fld_iname == null && i >= 2 && i <= 4 && fld["fw_type"].toStr() == "varchar" && fld["maxlen"].toInt() > 0 && Utils.Right(fld["name"].toStr(), 2).ToLower() != "id")
                        fld_iname = fld;

                    if (Regex.IsMatch(fld["name"].toStr(), @"[^\w_]", RegexOptions.IgnoreCase))
                        // normalize names only if at least one field contains non-alphanumeric chars
                        is_normalize_names = true;

                    i += 1;
                }

                if (fld_identity == null && fld_int != null && fields.Count == 2)
                    // this is looks like lookup table (id/name fields only) without identity - just set id field as first int field
                    fld_identity = fld_int;

                if (fld_iname == null && fld_identity != null)
                    // if no iname field found - just use ID field
                    fld_iname = fld_identity;

                if (fld_identity != null && fld_identity["name"].toStr() != "id")
                    codegen += "        field_id = \"" + fld_identity["name"] + "\";" + Environment.NewLine;
                if (fld_iname != null && fld_iname["name"].toStr() != "iname")
                    codegen += "        field_iname = \"" + fld_iname["name"] + "\";" + Environment.NewLine;

                // also reset fw fields if such not exists
                if (!fields.ContainsKey("icode"))
                    codegen += "        field_icode = \"\";" + Environment.NewLine;
                if (!fields.ContainsKey("status"))
                    codegen += "        field_status = \"\";" + Environment.NewLine;
                if (!fields.ContainsKey("add_users_id"))
                    codegen += "        field_add_users_id = \"\";" + Environment.NewLine;
                if (!fields.ContainsKey("upd_users_id"))
                    codegen += "        field_upd_users_id = \"\";" + Environment.NewLine;
                if (!fields.ContainsKey("upd_time"))
                    codegen += "        field_upd_time = \"\";" + Environment.NewLine;
                if (fields.ContainsKey("prio"))
                    codegen += "        field_prio = \"prio\";" + Environment.NewLine;

                if (is_normalize_names || !entity["is_fw"].toBool())
                    codegen += "        is_normalize_names = true;" + Environment.NewLine;
            }

            mdemo = mdemo.Replace("//###CODEGEN", codegen);
        }

        mdemo = replaceRowClass(mdemo, buildRowClass(entity));

        // copy demo model to model_name.cs
        Utils.setFileContent(path + @"\" + model_name + ".cs", ref mdemo);
    }

    private void createLookup(FwDict entity)
    {
        string model_name = entity["model_name"].toStr();
        var controller_options = entity["controller"] as FwDict ?? [];
        string controller_url = controller_options["url"].toStr();
        string controller_title = controller_options["title"].toStr();

        var icode = controller_url.Replace("/", ""); // /Admin/LogTypes => AdminLogTypes

        var item = new FwDict
        {
            { "igroup", "User" },
            { "icode", icode },
            { "url", controller_url },
            { "iname", controller_title },
            { "model", model_name },
            { "access_level", Users.ACL_MANAGER },
            { "is_lookup", 1 }
        };

        //make/append to provider update file in App_Data/sql[/provider]/updates/updYYYY-MM-DD.sql with insert
        var updates_root = fw.model<FwUpdates>().sqlUpdatesRoot();
        Directory.CreateDirectory(updates_root);
        var upd_file = Path.Combine(updates_root, "upd" + DateTime.Now.ToString("yyyy-MM-dd") + ".sql");
        var upd_sql = "";

        var lookup = fw.model<FwControllers>().oneByIcode(icode);
        if (lookup.Count > 0)
        {
            fw.model<FwControllers>().update(lookup["id"].toInt(), item);
            var terminator = db.dbtype == DB.DBTYPE_SQLITE ? ";" : "";
            upd_sql = Environment.NewLine + $@"UPDATE fwcontrollers SET
                            igroup={db.q(item["igroup"])},
                            url={db.q(item["url"])},
                            iname={db.q(item["iname"])},
                            model={db.q(item["model"])},
                            access_level={db.qi(item["access_level"])},
                            is_lookup=1
                        WHERE icode={db.q(item["icode"])}{terminator}" + Environment.NewLine;
        }
        else
        {
            fw.model<FwControllers>().add(item);
            upd_sql = buildLookupInsertSql(item);
        }
        Utils.setFileContent(upd_file, ref upd_sql, true);
    }

    /// <summary>
    /// Build an idempotent lookup-controller insert for update scripts so repeat application does not fail on duplicate rows.
    /// </summary>
    /// <param name="item">Lookup controller values keyed by `fwcontrollers` column name.</param>
    /// <returns>A SQL Server or SQLite update script that inserts the lookup row only when its `icode` is absent.</returns>
    internal string buildLookupInsertSql(FwDict item)
    {
        var insert = $@"INSERT INTO fwcontrollers (igroup, icode, url, iname, model, access_level, is_lookup) VALUES (
        {db.q(item["igroup"])},
        {db.q(item["icode"])},
        {db.q(item["url"])},
        {db.q(item["iname"])},
        {db.q(item["model"])},
        {db.qi(item["access_level"])},
        1
    )";

        if (db.dbtype == DB.DBTYPE_SQLITE)
            return Environment.NewLine + insert + " ON CONFLICT(icode) DO NOTHING;" + Environment.NewLine;

        return Environment.NewLine + $@"IF NOT EXISTS (SELECT 1 FROM fwcontrollers WHERE icode={db.q(item["icode"])})
BEGIN
    {insert}
END" + Environment.NewLine;
    }

    public bool createController(FwDict entity, FwList entities)
    {
        string model_name = entity["model_name"].toStr();
        var controller_options = entity["controller"] as FwDict ?? [];
        string controller_url = controller_options["url"].toStr();
        string controller_title = controller_options["title"].toStr();
        string controller_type = controller_options["type"].toStr();

        if (controller_url == "")
        {
            //if controller url explicitly empty - do not create controller
            return false;
        }
        //if controller url is not defined - default to admin model
        controller_url ??= "/Admin/" + model_name;

        controller_type = controller_type.Trim().ToLowerInvariant();
        if (controller_type == "dynamic")
            controller_type = "";
        if (controller_type == "api")
        {
            // TODO: Implement API-specific controller and template generation.
            throw new UserException("API controller scaffolding is not yet available; the option is reserved for future support.");
        }
        if (controller_type is not ("" or "vue" or "lookup"))
            throw new UserException($"Controller type '{controller_type}' is not supported by scaffolding.");
        controller_options["type"] = controller_type;

        var controller_name = controller_url.toStr().Replace("/", "");
        if (controller_title == "")
            controller_title = Utils.name2human(model_name);

        if (model_name == "")
            throw new ApplicationException("No model or no controller name or no title");

        // save back to entity as it can be used by caller
        controller_options["url"] = controller_url;
        controller_options["title"] = controller_title;
        entity["controller"] = controller_options;

        if (controller_options["is_lookup"].toBool() || controller_type == "lookup")
        {
            // if requested controller as a lookup table - just add/update lookup tables, no actual controller creation
            this.createLookup(entity);
            return false;
        }

        // Optional create-only check. Do it before copying or replacing templates.
        // if (File.Exists(Path.Combine(fw.config("site_root").toStr(), "App_Code", "controllers", controller_name + ".cs")))
        //     throw new UserException("Controller file already exists");

        // determine controller type used as a template
        var controller_from_class = "AdminDemosDynamic";
        var controller_from_url = "/Admin/DemosDynamic";
        var controller_from_title = "Demo Dynamic";
        if (controller_options["type"].toStr() == "vue")
        {
            controller_from_class = "AdminDemosVue";
            controller_from_url = "/Admin/DemosVue";
            controller_from_title = "Demo Vue";
        }
        ;

        entity["controller"] = controller_options; //write back

        // copy templates from /admin/demosdynamic to /controller/url
        var tpl_from = Path.GetFullPath(fw.config("template") + controller_from_url.ToLower());
        var tpl_to = Path.GetFullPath(fw.config("template") + controller_url.ToLower());

        // Include the directory boundary so similarly named sibling destinations remain valid.
        var from_prefix = Path.EndsInDirectorySeparator(tpl_from) ? tpl_from : tpl_from + Path.DirectorySeparatorChar;
        var to_prefix = Path.EndsInDirectorySeparator(tpl_to) ? tpl_to : tpl_to + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (from_prefix.StartsWith(to_prefix, comparison) || to_prefix.StartsWith(from_prefix, comparison))
        {
            throw new UserException("The controller template destination cannot overlap the source demo template directory.");
        }

        if (controller_options["rwtpl"].toBool() && Directory.Exists(tpl_to))
        {
            //remove directory if exists
            Directory.Delete(tpl_to, true);
        }
        Utils.CopyDirectory(tpl_from, tpl_to, true);

        // replace in templates: DemoDynamic to Title
        // replace in url.html /Admin/DemosDynamic to controller_url
        FwDict replacements = new()
        {
            { controller_from_url, controller_url },
            { controller_from_title, controller_title }
        };
        replaceInFiles(tpl_to, replacements);

        // update config.json:
        updateControllerConfigJson(entity, tpl_to, entities);

        // this should be last as under VS auto-rebuild can lock template files
        // copy DemosController .cs to controller .cs
        var path = fw.config("site_root") + @"\App_Code\controllers";
        var mdemo = Utils.getFileContent(path + @$"\{controller_from_class}.cs");
        if (mdemo == "")
            throw new ApplicationException($"Can't open {controller_from_class}.cs");

        // Keep runnable demo examples out of generated application controllers.
        mdemo = Regex.Replace(mdemo, @"(?ms)^\s*#region DemoOnly\r?\n.*?^\s*#endregion[^\r\n]*\r?\n", "\r\n");

        // Replace markers from the original controller template in one pass.
        var source_replacements = new Dictionary<string, string>
        {
            [controller_from_class] = controller_name,
            [controller_from_url] = controller_url,
            ["DemoDicts"] = model_name,
            ["Demos"] = model_name
        };
        var source_pattern = string.Join("|", source_replacements.Keys.Select(Regex.Escape));
        mdemo = Regex.Replace(mdemo, source_pattern, match => source_replacements[match.Value]);

        Utils.setFileContent(path + @"\" + controller_name + ".cs", ref mdemo);

        // add controller to sidebar menu
        updateMenuItem(controller_url, controller_title.toStr());

        return true;
    }

    public void updateControllerConfigJson(FwDict entity, string tpl_to, FwList entities)
    {
        // save_fields - all fields from model table (except id and sytem add_time/user fields)
        // save_fields_checkboxes - empty (TODO based on bit field?)
        // list_view - model.table_name OR (select t.*, fk.iname... from model.table_name LEFT OUTER JOIN fk...) t in case there are foreign keys and we need names
        // view_list_defaults - iname add_time status
        // view_list_map
        // view_list_custom - just status
        // show_fields - all
        // show_form_fields - all, analyse if:
        // field NOT NULL and no default - required
        // field has foreign key - add that table as dropdown
        var config_file = tpl_to + "/config.json";
        var config = DevEntityBuilder.loadJson<FwDict>(config_file);

        updateControllerConfig(entity, config, entities);

        // Utils.jsonEncode(config) - can't use as it produces unformatted json string
        DevEntityBuilder.saveJsonController(config, config_file);
    }

    /// <summary>
    /// Rebuild controller config from entity metadata after a demo controller template is copied.
    /// </summary>
    /// <param name="entity">Entity definition with model, table, controller options, fields, and foreign key metadata.</param>
    /// <param name="config">Mutable controller config loaded from the copied template and rewritten for the target controller.</param>
    /// <param name="entities">Optional full entity list used to detect related junction tables when generating form controls.</param>
    public void updateControllerConfig(FwDict entity, FwDict config, FwList? entities = null)
    {
        string model_name = entity["model_name"].toStr();
        string table_name = entity["table"].toStr();
        if (string.IsNullOrEmpty(table_name))
            table_name = Utils.name2fw(model_name);

        // During app creation the model .cs may have just been generated and not yet available
        // to the running AppDomain. Prefer entity/schema data and only fall back to fw.model()
        // when absolutely required.
        FwModel? model = null;
        try
        {
            model = fw.model(model_name);
            if (!string.IsNullOrEmpty(model.table_name))
                table_name = model.table_name;
        }
        catch
        {
            // ignore - generation should continue using entity/table/schema info
        }

        var controller_options = entity["controller"] as FwDict ?? [];
        string controller_title = controller_options["title"].toStr();
        if (controller_title.Length == 0)
            controller_title = Utils.name2human(model_name);

        string controller_type = controller_options["type"].toStr();
        fw.logger($"updating config for controller({controller_type})=", controller_options["url"].toStr());

        var sys_fields = Utils.qh(SYS_FIELDS);

        FwDict tables = []; // hindex by table name to entities
        FwList fields = entity["fields"] as FwList ?? [];
        if (fields.Count == 0)
        {
            // TODO deprecate reading from db, always use entity info
            DB db;
            var dbConfig = entity["db_config"].toStr();
            db = dbConfig.Length > 0 ? fw.getDB(dbConfig) : fw.db;
            fields = db.loadTableSchemaFull(table_name);
            entity["foreign_keys"] = db.listForeignKeys(table_name).toFwList();

            if (!entity.ContainsKey("is_fw"))
                entity["is_fw"] = true; // TODO actually detect if there any fields to be normalized
            var atables = db.tables();
            foreach (string tbl in atables)
                tables[tbl] = new FwDict();
        }
        else
        {
            entities ??= [];
            foreach (FwDict tentity in entities)
            {
                if (tentity == null)
                    continue;
                var tname = tentity?["table"].toStr();
                if (!string.IsNullOrEmpty(tname))
                    tables[tname] = tentity;
            }
        }

        var is_fw = entity["is_fw"].toBool();

        //build index by field name
        FwDict hfields = []; // name => fld index
        foreach (FwDict fld in fields)
        {
            var fname = fld["name"].toStr();
            if (fname.Length > 0)
                hfields[fname] = fld;
        }

        var foreign_keys = entity["foreign_keys"] as FwList ?? [];
        //add system user fields to fake foreign keys, so it can generate list query with user names
        var hforeign_keys = Utils.array2hashtable(foreign_keys, "column"); // column -> fk info
        if (hfields.ContainsKey("add_users_id") && !hforeign_keys.ContainsKey("add_users_id"))
        {
            FwDict fk = new()
            {
                ["pk_column"] = "id",
                ["pk_table"] = "users",
                ["column"] = "add_users_id"
            };
            foreign_keys.Add(fk);
        }
        if (hfields.ContainsKey("upd_users_id") && !hforeign_keys.ContainsKey("add_users_id"))
        {
            FwDict fk = new()
            {
                ["pk_column"] = "id",
                ["pk_table"] = "users",
                ["column"] = "upd_users_id"
            };
            foreign_keys.Add(fk);
        }
        hforeign_keys = Utils.array2hashtable(foreign_keys, "column"); // refresh in case new foreign keys added above

        StrList saveFields = [];
        FwDict hFieldsMap = [];   // name => iname - map for the view_list_map
        FwDict hFieldsMapEdit = []; // for Vue editable list
        FwDict hFieldsMapFW = []; // fw_name => name

        List<FwDict> formTabs = [
            //default
            new FwDict
            {
                ["tab"] = "",
                ["label"] = "Main"
            }
        ]; // show form tabs

        // tab => fields
        Dictionary<string, List<List<FwDict>>> showFieldsTabs = [];  // show fields tabs/columns
        Dictionary<string, List<List<FwDict>>> showFormFieldsTabs = []; // show form fields tabs/columns

        foreach (FwDict fld in fields)
        {
            var ui = fld["ui"] as FwDict ?? []; // ui options for the field
            if (ui.ContainsKey("skip"))
                continue; //skip unnecessary fields

            string fld_name = fld["name"].toStr();
            var is_computed = fld["is_computed"].toBool();
            //fw.logger("field name=", fld_name, fld);

            if (fld["fw_name"].toStr() == "")
                fld["fw_name"] = Utils.name2fw(fld_name); // system name using fw standards
            if (fld["iname"].toStr() == "")
                fld["iname"] = Utils.name2human(fld_name); // human name using fw standards

            var is_field_fk = hforeign_keys.ContainsKey(fld_name);
            hFieldsMapEdit[fld_name] = fld["iname"]; //use regular field for Vue editable list
            if (is_field_fk && hforeign_keys[fld_name] is FwDict fkInfo)
            {
                var fk_field_name = fkInfo["column"].toStr();
                if (fk_field_name.Length > 0)
                    hFieldsMap[fk_field_name + "_iname"] = fld["iname"]; //if FK field - add as column_id_iname
            }
            else
                hFieldsMap[fld_name] = fld["iname"]; //regular field

            if (!is_fw)
            {
                var fwName = fld["fw_name"].toStr();
                if (fwName.Length > 0)
                {
                    hFieldsMap[fwName] = fld["iname"];
                    hFieldsMapFW[fwName] = fld_name;
                }
            }

            FwDict sf = [];  // show fields
            FwDict sff = []; // showform fields

            sf["field"] = fld_name;
            sf["label"] = fld["iname"];
            sf["type"] = "plaintext";

            sff["field"] = fld_name;
            sff["label"] = fld["iname"];

            if (!fld["is_nullable"].toBool() && fld["default"] == null)
                sff["required"] = true;// if not nullable and no default - required

            var maxlen = fld["maxlen"].toInt();
            if (maxlen > 0)
                sff["maxlength"] = maxlen;
            if (fld["fw_type"].toStr() == "varchar")
            {
                if (maxlen <= 0 || fld_name == "idesc")
                {
                    var isJsonField = fld_name.EndsWith("_json", StringComparison.OrdinalIgnoreCase);
                    sf["type"] = isJsonField ? "plaintext_json" : "markdown";
                    sff["type"] = "textarea";
                    sff["rows"] = isJsonField ? 8 : 5;
                    sff["class_control"] = isJsonField ? "font-monospace autoresize" : "markdown autoresize"; // or fw-html-editor or fw-html-editor-short
                }
                else
                {
                    // normal text input
                    sff["type"] = "input";
                    if (maxlen < 255)
                    {
                        int col = (int)Math.Round(maxlen / (double)255 * 9 * 4);
                        if (col <= 9)
                        {
                            //if more than 9 - just use whole width
                            if (col < 2)
                                col = 2; // minimum - 2
                            sff["class_contents"] = "col-md-" + col;
                        }
                    }
                }
            }
            else if (fld["fw_type"].toStr() == "int")
            {
                // int fields could be: foreign keys, yes/no, just a number input
                var is_boolean = fld["fw_subtype"].toStr() == "boolean" || fld["fw_subtype"].toStr() == "bit";

                // check foreign keys - and make type=select
                var is_fk = false;
                foreach (FwDict fkinfo in foreign_keys)
                {
                    if (fkinfo["column"].toStr() == fld_name)
                    {
                        is_fk = true;
                        var mname = DevEntityBuilder.tablenameToModel(Utils.name2fw(fkinfo["pk_table"].toStr()));

                        sf["lookup_model"] = mname;
                        // sf["lookup_field"] = "iname"
                        sf["type"] = "plaintext_link";

                        sff["type"] = "select";
                        sff["lookup_model"] = mname;
                        if (Regex.Replace(fld["default"] + "", @"\D+", "") == "0")
                            // if default is 0 - allow 0 option
                            sff["is_option0"] = true;
                        else
                            sff["is_option_empty"] = true;
                        sff["option0_title"] = "- select -";

                        //sff["class_contents"] = "col-md-4";
                        break;
                    }
                }

                if (!is_fk)
                {
                    if (fld_name == "parent_id")
                    {
                        // special case - parent_id
                        var mname = model_name;

                        sf["lookup_model"] = mname;
                        // sf["lookup_field"] = "iname"
                        sf["type"] = "plaintext_link";

                        sff["type"] = "select";
                        sff["lookup_model"] = mname;
                        sff["is_option0"] = true;
                        //sff["class_contents"] = "col-md-4";
                    }
                    else if (is_boolean || fld_name.StartsWith("is_") || Regex.IsMatch(fld_name, @"^Is[A-Z]"))
                    {
                        if (is_boolean && !fld["is_nullable"].toBool())
                            sf["type"] = "plaintext_yesno";

                        // make it as yes/no radio
                        sff["type"] = "yesno";
                        sff["is_inline"] = true;
                        sff["class_contents"] = "col d-flex align-items-center";
                    }
                    else
                    {
                        sff["type"] = "number";
                        sff["class_contents"] = "col-md-4";
                        if (!(sys_fields.ContainsKey(fld_name) || fld_name.EndsWith("_id")))
                        {
                            bool is_int32 = fld["fw_subtype"].toStr() == "int";
                            sff["min"] = is_int32 ? int.MinValue : 0;
                            sff["max"] = is_int32 ? int.MaxValue : 999999;
                        }
                    }
                }
            }
            else if (fld["fw_type"].toStr() == "float")
            {
                sff["type"] = "number";
                // Entity Builder also uses the float meta type for fixed-point values.
                var is_fixed_point = fld["fw_subtype"].toStr().ToLowerInvariant() is
                    "decimal" or "currency" or "money" or "smallmoney" or "numeric" or "varnumeric";
                sff["step"] = is_fixed_point ? 0.1 : "any";
                sff["class_contents"] = "col-md-4";
            }
            else if (fld["fw_type"].toStr() == "date")
            {
                sf["type"] = "date";
                sff["type"] = "date_popup";
                sff["class_contents"] = "col-md-5";
            }
            else if (fld["fw_type"].toStr() == "datetime" || fld["fw_type"].toStr() == "datetimeoffset")
            {
                sf["type"] = "date_long";
                sff["type"] = "datetime_popup";
                sff["class_contents"] = "col-md-5";
            }
            else
                // everything else - just input
                sff["type"] = "input";

            if (fld["is_identity"].toBool())
            {
                sff["type"] = "id";
                sff.Remove("class_contents");
                sff.Remove("required");
            }


            if (overrideSpecialFields(fld, sf, sff))
                continue; //skip field

            overrideUIOptions(fld, sf, sff, model_name); // override ui options (if any)

            if (is_computed)
            {
                sff["type"] = "plaintext";
                sff.Remove("required");
                sff.Remove("validate");
            }

            // layout
            addToFormColumns(fld, sf, sff, showFieldsTabs, showFormFieldsTabs, sys_fields, fields);

            var is_sys = false;
            if (fld["is_identity"].toBool() || sys_fields.ContainsKey(fld_name))
                is_sys = true;
            if (!is_computed && (!is_sys || fld_name == "status"))
                // add to save fields only if not system (except status)
                saveFields.Add(fld_name);
        } // end of foreach field

        // special case - "Lookup via Link Table" - could be multiple tables
        var rx_table_link = "^" + Regex.Escape(table_name) + "_(.+?)$";
        foreach (string table in tables.Keys)
        {
            var m = Regex.Match(table, rx_table_link);
            if (m.Success)
            {
                //table could be a junction table name then
                var tentity = tables[table] as FwDict ?? [];
                var is_junction = tentity["is_junction"].toBool();
                var junction_model = tentity["model_name"].toStr();
                string table_name_linked = m.Groups[1].Value;
                if (!string.IsNullOrEmpty(table_name_linked) && tables.ContainsKey(table_name_linked))
                {
                    // if tables "TBL2" and "MODELTBL_TBL2" exists - add control for linked table
                    FwDict sflink = new()
                    {
                        { "field", table_name_linked + "_link" },
                        { "label", Utils.name2human(table_name_linked) },
                        { "type", "multi" },
                        //{ "lookup_model", DevEntityBuilder.tablenameToModel(table_name_linked) },
                        //{ "table_link", table_name_link },
                        //{ "table_link_id_name", table_name + "_id" },
                        //{ "table_link_linked_id_name", table_name_linked + "_id" }
                    };
                    if (is_junction)
                        sflink["model"] = junction_model;
                    else
                        sflink["lookup_model"] = DevEntityBuilder.tablenameToModel(table_name_linked);

                    FwDict sfflink = new()
                    {
                        { "field", table_name_linked + "_link" },
                        { "label", Utils.name2human(table_name_linked) },
                        { "type", "multicb" },
                        //{ "lookup_model", DevEntityBuilder.tablenameToModel(table_name_linked) },
                        //{ "table_link", table_name_link },
                        //{ "table_link_id_name", table_name + "_id" },
                        //{ "table_link_linked_id_name", table_name_linked + "_id" }
                    };
                    if (is_junction)
                        sfflink["model"] = junction_model;
                    else
                        sfflink["lookup_model"] = DevEntityBuilder.tablenameToModel(table_name_linked);

                    //add to default tab, left column
                    addToTabColumn(showFieldsTabs, "", 0, sflink);
                    addToTabColumn(showFormFieldsTabs, "", 0, sfflink);
                }
            }
        }
        // end special case for link table

        config["model"] = model_name;
        config["is_dynamic_index"] = true;
        config["save_fields"] = saveFields; // save all non-system
        config["save_fields_checkboxes"] = "";
        config["search_fields"] = "id" + (hfields.ContainsKey("iname") ? " iname" : ""); // id iname

        // either deault sort by iname or id
        config["list_sortdef"] = "id desc";
        if (hfields.ContainsKey("iname"))
            config["list_sortdef"] = "iname asc";
        else if (fields.Count > 0)
        {
            var firstField = fields[0] as FwDict;
            var fwname = firstField?["fw_name"].toStr();
            if (!string.IsNullOrEmpty(fwname))
                config["list_sortdef"] = fwname;
        }

        config.Remove("list_sortmap"); // N/A in dynamic controller
        config.Remove("required_fields"); // not necessary in dynamic controller as controlled by showform_fields required attribute
        config["related_field_name"] = ""; // TODO?

        // list_view
        if (foreign_keys.Count > 0)
        {
            //we have foreign keys, so for the list screen we need to read FK entites names - build subquery

            var fk_inames = new StrList();
            var fk_joins = new StrList();
            for (int i = 0; i < foreign_keys.Count; i++)
            {
                var fk = foreign_keys[i] as FwDict ?? [];
                var alias = $"fk{i}";
                var tcolumn = fk["column"].toStr();
                var pk_table = fk["pk_table"].toStr();
                var pk_column = fk["pk_column"].toStr();

                var field = hfields[tcolumn] as FwDict ?? [];
                string sql_join;
                if (field["is_nullable"].toBool())
                {
                    //if FK field can be NULL - use LEFT OUTER JOIN
                    sql_join = $"LEFT OUTER JOIN {db.qid(pk_table, false)} {alias} ON ({alias}.{pk_column}=t.{tcolumn})";
                }
                else
                {
                    sql_join = $"INNER JOIN {db.qid(pk_table, false)} {alias} ON ({alias}.{pk_column}=t.{tcolumn})";
                }
                fk_joins.Add(sql_join);
                fk_inames.Add($"{alias}.iname as " + db.qid(tcolumn + "_iname", false)); //TODO detect non-iname for non-fw tables?
            }
            var inames = string.Join(", ", fk_inames);
            var joins = string.Join(" ", fk_joins);
            config["list_view"] = $"(SELECT t.*, {inames} FROM {db.qid(table_name, false)} t {joins}) tt";
        }
        else
        {
            config["list_view"] = table_name; //if no foreign keys - just read from main table
        }

        // default fields for list view
        var list_defaults = getListDefaults(fields, hforeign_keys, sys_fields, is_fw);
        config["view_list_defaults"] = list_defaults.view;
        // Optional compact first view for generated lists that expose a name column.
        // if (is_fw && hFieldsMap.ContainsKey("iname"))
        //     config["view_list_defaults"] = "iname";

        if (!is_fw)
        {
            // for non-fw - list_sortmap separately
            config["list_sortmap"] = hFieldsMapFW;
        }
        config["view_list_map"] = hFieldsMap; // fields to names
        config["view_list_custom"] = "status";

        if (controller_type == "vue")
        {
            config["is_dynamic_index_edit"] = controller_options["is_dynamic_index_edit"] ?? false; // by default disable list editing
            config["list_edit"] = table_name;
            config["edit_list_defaults"] = list_defaults.edit;
            config["edit_list_map"] = hFieldsMapEdit;
        }

        removeCopiedTabFieldConfig(config);
        config["form_tabs"] = formTabs;

        //view form
        var is_dynamic_show = controller_options.TryGetValue("is_dynamic_show", out object? isds) ? isds.toBool() : true;
        config["is_dynamic_show"] = is_dynamic_show;
        if (is_dynamic_show)
            configAddTabs(config, "show_fields", showFieldsTabs);

        //edit form
        var is_dynamic_showform = controller_options.TryGetValue("is_dynamic_showform", out object? isdsf) ? isdsf.toBool() : true;
        config["is_dynamic_showform"] = is_dynamic_showform;
        if (is_dynamic_showform)
            configAddTabs(config, "showform_fields", showFormFieldsTabs);

        //titles
        config["list_title"] = controller_title;
        config["view_title"] = $"View {controller_title} Record";
        config["edit_title"] = $"Edit {controller_title} Record";
        config["add_new_title"] = $"Add New {controller_title} Record";

        // remove all commented items - name start with "#"
        foreach (var key in config.Keys.ToArray())
        {
            if (key.StartsWith('#'))
                config.Remove(key);
        }
    }

    /// <summary>
    /// Adds a generated field definition to one of the standard form layout buckets for a tab.
    /// </summary>
    /// <param name="showFieldsTabs">Tab-to-column map that receives the generated field definition.</param>
    /// <param name="tab">Tab code; an empty string represents the default tab.</param>
    /// <param name="col">Zero-based generated column index; values beyond primary are treated as secondary/right-side.</param>
    /// <param name="sf">Field definition to append to the selected column.</param>
    public static void addToTabColumn(Dictionary<string, List<List<FwDict>>> showFieldsTabs, string tab, int col, FwDict sf)
    {
        if (!showFieldsTabs.ContainsKey(tab))
        {
            showFieldsTabs[tab] = [];
            for (var i = 0; i < FORM_COL_COUNT; i++)
                showFieldsTabs[tab].Add([]);
        }
        var showFieldsCols = showFieldsTabs[tab];
        var targetCol = col == FORM_COL_PRIMARY ? FORM_COL_PRIMARY : FORM_COL_SECONDARY;
        showFieldsCols[targetCol].Add(sf);
    }

    /// <summary>
    /// Remove tab-specific field layouts copied from demo config before generated layouts are written.
    /// </summary>
    /// <param name="config">Controller config loaded from the copied demo template; stale tab-specific field keys are removed in place.</param>
    private static void removeCopiedTabFieldConfig(FwDict config)
    {
        foreach (var key in config.Keys.ToArray())
        {
            if (key.StartsWith("show_fields_", StringComparison.Ordinal)
                || key.StartsWith("showform_fields_", StringComparison.Ordinal))
                config.Remove(key);
        }
    }

    //add tabs to config[key] and config[key_tab] based on showFieldsTabs and update config["form_tabs"]
    public static void configAddTabs(FwDict config, string key, Dictionary<string, List<List<FwDict>>> showFieldsTabs)
    {
        var formTabs = config["form_tabs"] as List<FwDict> ?? [];
        config["form_tabs"] = formTabs;

        foreach (var tab in showFieldsTabs.Keys)
        {
            var showFieldsCols = showFieldsTabs[tab];
            if (showFieldsCols.Count == 0)
                continue;

            var tabFields = makeLayoutForFields(showFieldsCols);

            var config_key = key + (tab.Length > 0 ? "_" + tab : ""); // show_fields (default) or show_fields_tab
            config[config_key] = tabFields;

            //add tab to formTabs if not exists
            if (!formTabs.Any(x => x != null && x["tab"].toStr() == tab))
            {
                formTabs.Add(new FwDict
                {
                    ["tab"] = tab,
                    ["label"] = Utils.name2human(tab)
                });
            }
        }
    }

    /// <summary>
    /// Converts generated field buckets into dynamic-controller row/column structure.
    /// </summary>
    /// <param name="fieldsCols">Generated field buckets in primary and secondary order; legacy extra buckets are merged into secondary.</param>
    /// <returns>Field definitions wrapped with row/column structure for `config.json`.</returns>
    public static FwList makeLayoutForFields(List<List<FwDict>> fieldsCols)
    {
        var normalizedCols = new List<List<FwDict>>();
        for (var i = 0; i < FORM_COL_COUNT; i++)
            normalizedCols.Add([]);

        for (var i = 0; i < fieldsCols.Count; i++)
        {
            var targetCol = i == FORM_COL_PRIMARY ? FORM_COL_PRIMARY : FORM_COL_SECONDARY;
            normalizedCols[targetCol].AddRange(fieldsCols[i]);
        }

        var fieldsColsFinal = normalizedCols
            .Select((fields, index) => new FwDict
            {
                ["index"] = index,
                ["fields"] = fields
            })
            .Where(x => (x["fields"] as List<FwDict>)?.Count > 0)
            .ToList();

        var configFields = new FwList
        {
            Utils.qh("type|row"),
        };
        foreach (var col in fieldsColsFinal)
        {
            var colIndex = col["index"].toInt();
            var colFields = orderGeneratedColumnFields(colIndex, col["fields"] as List<FwDict> ?? []);
            configFields.Add(new FwDict
            {
                ["type"] = "col",
                ["class"] = getGeneratedColumnClass(fieldsColsFinal, colIndex),
            });
            configFields.AddRange(colFields);
            configFields.Add(Utils.qh("type|col_end"));
        }
        configFields.Add(Utils.qh("type|row_end"));
        return configFields;
    }

    /// <summary>
    /// Chooses Bootstrap column classes for generated layouts while keeping primary content wider than metadata.
    /// </summary>
    /// <param name="fieldsColsFinal">Non-empty generated columns with original column indexes and field lists.</param>
    /// <param name="colIndex">Original generated column index being rendered.</param>
    /// <returns>Bootstrap column class string for the rendered generated column.</returns>
    private static string getGeneratedColumnClass(List<FwDict> fieldsColsFinal, int colIndex)
    {
        var colCount = fieldsColsFinal.Count;
        if (colCount <= 1)
            return "col-12";

        var primaryFields = fieldsColsFinal
            .Where(x => x["index"].toInt() == FORM_COL_PRIMARY)
            .SelectMany(x => x["fields"] as List<FwDict> ?? [])
            .ToList();
        var secondaryFields = fieldsColsFinal
            .Where(x => x["index"].toInt() == FORM_COL_SECONDARY)
            .SelectMany(x => x["fields"] as List<FwDict> ?? [])
            .ToList();

        if (primaryFields.Any(isGeneratedWideDefinition) || secondaryFields.Any(isGeneratedSideDefinition))
            return colIndex == FORM_COL_PRIMARY ? "col-12 col-lg-8" : "col-12 col-lg-4";

        return "col-12 col-lg-6";
    }

    /// <summary>
    /// Orders generated fields inside a column so right-side support fields do not sink below metadata.
    /// </summary>
    /// <param name="colIndex">Generated column index being rendered.</param>
    /// <param name="fields">Generated field definitions in discovery order.</param>
    /// <returns>Generated field definitions in render order for the selected column.</returns>
    private static List<FwDict> orderGeneratedColumnFields(int colIndex, List<FwDict> fields)
    {
        if (colIndex != FORM_COL_SECONDARY)
            return fields;

        var idFields = fields.Where(isGeneratedIdDefinition).ToList();
        var bottomFields = fields
            .Where(x => !isGeneratedIdDefinition(x) && isGeneratedBottomSideDefinition(x))
            .ToList();
        var supportFields = fields
            .Where(x => !isGeneratedIdDefinition(x) && !isGeneratedBottomSideDefinition(x))
            .ToList();

        return idFields
            .Concat(supportFields)
            .Concat(bottomFields)
            .ToList();
    }

    /// <summary>
    /// Returns whether a generated field definition needs primary-column space because it usually contains long content.
    /// </summary>
    /// <param name="def">Generated field definition from `show_fields` or `showform_fields`.</param>
    /// <returns><c>true</c> for large text, raw HTML, markdown, and subtable-like controls; otherwise <c>false</c>.</returns>
    private static bool isGeneratedWideDefinition(FwDict def)
    {
        var type = def["type"].toStr();
        return type == "textarea"
            || type == "markdown"
            || type == "noescape"
            || type == "subtable"
            || type == "subtable_edit";
    }

    /// <summary>
    /// Returns whether a generated field definition is the record identifier display.
    /// </summary>
    /// <param name="def">Generated field definition from `show_fields` or `showform_fields`.</param>
    /// <returns><c>true</c> for the standard ID field; otherwise <c>false</c>.</returns>
    private static bool isGeneratedIdDefinition(FwDict def)
    {
        return def["field"].toStr() == "id"
            || def["type"].toStr() == "id";
    }

    /// <summary>
    /// Returns whether a generated field definition is the primary identifying field for lookup-style rows.
    /// </summary>
    /// <param name="def">Generated field definition from `show_fields` or `showform_fields`.</param>
    /// <returns><c>true</c> for standard name/code fields that should remain in the primary content column; otherwise <c>false</c>.</returns>
    private static bool isGeneratedMajorDefinition(FwDict def)
    {
        var field = def["field"].toStr();
        return field == "iname"
            || field == "icode";
    }

    /// <summary>
    /// Returns whether a generated right-side field should stay at the bottom of its column.
    /// </summary>
    /// <param name="def">Generated field definition from `show_fields` or `showform_fields`.</param>
    /// <returns><c>true</c> for status, priority, and lifecycle metadata; otherwise <c>false</c>.</returns>
    private static bool isGeneratedBottomSideDefinition(FwDict def)
    {
        var field = def["field"].toStr();
        var type = def["type"].toStr();
        return field == "status"
            || field == "prio"
            || field == "add_time"
            || field == "upd_time"
            || field == "applied_time"
            || type == "added"
            || type == "updated";
    }

    /// <summary>
    /// Returns whether a generated field definition belongs in the right-side metadata/support column.
    /// </summary>
    /// <param name="def">Generated field definition from `show_fields` or `showform_fields`.</param>
    /// <returns><c>true</c> for framework metadata, ordering, and attachment-heavy controls; otherwise <c>false</c>.</returns>
    private static bool isGeneratedSideDefinition(FwDict def)
    {
        var field = def["field"].toStr();
        var type = def["type"].toStr();
        return isGeneratedIdDefinition(def)
            || isGeneratedBottomSideDefinition(def)
            || type == "att"
            || type == "att_edit"
            || type == "att_links"
            || type == "att_links_edit"
            || type == "att_files"
            || type == "att_files_edit";
    }

    /// <summary>
    /// Estimates how much vertical space a generated field uses so compact fields can be balanced across content columns.
    /// </summary>
    /// <param name="def">Generated field definition from `showform_fields`.</param>
    /// <returns>Relative weight used only for generated layout balancing.</returns>
    private static int getGeneratedFieldWeight(FwDict def)
    {
        var type = def["type"].toStr();
        if (isGeneratedWideDefinition(def))
            return 4;
        if (type == "att" || type == "att_edit" || type == "att_links" || type == "att_links_edit" || type == "att_files" || type == "att_files_edit")
            return 3;
        if (type == "id" || type == "added" || type == "updated" || type == "checkbox" || type == "cb" || type == "yesno")
            return 1;
        return 2;
    }

    /// <summary>
    /// Totals generated field weights for a tab column before adding the next field.
    /// </summary>
    /// <param name="showFormFieldsTabs">Generated showform fields grouped by tab and column.</param>
    /// <param name="tab">Tab code whose column weight is being calculated.</param>
    /// <param name="col">Generated column index to inspect.</param>
    /// <returns>Relative total field weight for the selected tab column.</returns>
    private static int getGeneratedColumnWeight(Dictionary<string, List<List<FwDict>>> showFormFieldsTabs, string tab, int col)
    {
        if (!showFormFieldsTabs.TryGetValue(tab, out var cols) || cols.Count <= col)
            return 0;

        return cols[col].Sum(getGeneratedFieldWeight);
    }

    /// <summary>
    /// Chooses a content column for compact generated fields while keeping the right column visually lighter.
    /// </summary>
    /// <param name="showFormFieldsTabs">Generated showform fields grouped by tab and column.</param>
    /// <param name="tab">Tab code being generated.</param>
    /// <param name="candidate">Generated field definition being placed.</param>
    /// <returns>Primary or secondary generated content column index.</returns>
    private static int chooseGeneratedContentColumn(Dictionary<string, List<List<FwDict>>> showFormFieldsTabs, string tab, FwDict candidate)
    {
        var primaryWeight = getGeneratedColumnWeight(showFormFieldsTabs, tab, FORM_COL_PRIMARY);
        var secondaryWeight = getGeneratedColumnWeight(showFormFieldsTabs, tab, FORM_COL_SECONDARY);
        var candidateWeight = getGeneratedFieldWeight(candidate);
        return secondaryWeight + candidateWeight < primaryWeight ? FORM_COL_SECONDARY : FORM_COL_PRIMARY;
    }

    /// <summary>
    /// Places generated show/showform field definitions into primary or secondary/right-side columns.
    /// </summary>
    /// <param name="fld">Database/entity field metadata used to classify generated layout.</param>
    /// <param name="sf">Read-only view field definition generated for `show_fields`.</param>
    /// <param name="sff">Edit/view form field definition generated for `showform_fields`.</param>
    /// <param name="showFieldsTabs">Generated view field columns grouped by tab.</param>
    /// <param name="showFormFieldsTabs">Generated edit field columns grouped by tab.</param>
    /// <param name="sys_fields">Lookup of framework system field names that belong in the metadata column.</param>
    /// <param name="fields">All entity fields for the controller being generated.</param>
    /// <returns>The generated column index selected for the field.</returns>
    public static int addToFormColumns(FwDict fld, FwDict sf, FwDict sff,
        Dictionary<string, List<List<FwDict>>> showFieldsTabs,
        Dictionary<string, List<List<FwDict>>> showFormFieldsTabs,
        FwDict sys_fields, FwList fields)
    {
        var ui = fld["ui"] as FwDict ?? []; // ui options for the field
        var formtab = ui["formtab"].toStr();
        var col = FORM_COL_PRIMARY;

        if (fld["is_identity"].toBool() || sys_fields.ContainsKey(fld["name"].toStr()))
        {
            // add to system fields - to the right
            col = FORM_COL_META;
        }
        else
        {
            //non-system fields
            if (sf["type"].toStr() == "att"
                || sf["type"].toStr() == "att_links"
                || sf["type"].toStr() == "att_files"
                || sff["type"].toStr() == "att_edit"
                || sff["type"].toStr() == "att_links_edit"
                || sff["type"].toStr() == "att_files_edit")
            {
                // add attachment-heavy controls to the metadata/side column
                col = FORM_COL_META;
            }
            else if (isGeneratedSideDefinition(sff) || isGeneratedSideDefinition(sf))
            {
                // lifecycle/status/priority fields read better in the right-side metadata column
                col = FORM_COL_META;
            }
            else if (isGeneratedMajorDefinition(sff) || isGeneratedMajorDefinition(sf))
            {
                // standard lookup name/code fields anchor the primary content column
                col = FORM_COL_PRIMARY;
            }
            else if (isGeneratedWideDefinition(sff) || isGeneratedWideDefinition(sf))
            {
                // large content needs the primary column, not the narrow metadata column
                col = FORM_COL_PRIMARY;
            }
            else if (fields.Count >= FORM_BALANCE_FIELD_COUNT)
            {
                col = chooseGeneratedContentColumn(showFormFieldsTabs, formtab, sff);
            }
        }

        //check if specific column required
        var formcol = ui["formcol"].toStr();
        if (formcol == "left")
            col = FORM_COL_PRIMARY;
        else if (formcol == "mid")
            col = FORM_COL_SECONDARY;
        else if (formcol == "right")
            col = FORM_COL_META;

        addToTabColumn(showFieldsTabs, formtab, col, sf);
        addToTabColumn(showFormFieldsTabs, formtab, col, sff);

        return col;
    }

    // Skip identity, unbounded text and system fields except status. Prefer required fields
    // without defaults and include status even after the first six fields.
    // Editing needs the original field names. The view can use display aliases.
    public static (string view, string edit) getListDefaults(FwList fields, FwDict hforeign_keys, FwDict sys_fields, bool is_fw)
    {
        string view_list_defaults = "";
        string edit_list_defaults = "";

        int defaults_ctr = 0;
        var rfields = fields
            .Where(fld =>
            {
                var fname = fld["name"].toStr();
                if (fname.Length == 0)
                    return false;

                var isLongText = fld["fw_type"].toStr() == "varchar" && fld["maxlen"].toInt() <= 0;
                var isSystemNonStatus = sys_fields.ContainsKey(fname) && fname != "status";

                return !fld["is_identity"].toBool() && !isLongText && !isSystemNonStatus;
            })
            .OrderByDescending(fld => !fld["is_nullable"].toBool() && fld["default"] == null);
        foreach (FwDict field in rfields)
        {
            var fname = field["name"].toStr();
            if (defaults_ctr > 5 && fname != "status")
                continue;

            edit_list_defaults += (defaults_ctr == 0 ? "" : " ") + fname; //for edit list we need real field names only

            if (hforeign_keys.TryGetValue(fname, out object? value))
                fname = (value as FwDict)?["column"].toStr() + "_iname";

            if (!is_fw)
                fname = field["fw_name"].toStr();

            view_list_defaults += (defaults_ctr == 0 ? "" : " ") + fname;
            defaults_ctr++;
        }


        return (view_list_defaults, edit_list_defaults);
    }

    //return true if skip this field
    public static bool overrideSpecialFields(FwDict fld, FwDict sf, FwDict sff)
    {
        var is_skip = false;
        var field_name = fld["name"].toStr();
        // special fields
        switch (field_name)
        {
            case "iname":
                {
                    sff["validate"] = "exists"; // unique field
                    break;
                }

            case "att_id": // Single attachment field - TODO better detect on foreign key to "att" table
                {
                    sf["type"] = "att";
                    sf["label"] = "Attachment";
                    //sf["class_contents"] = "col-md-4";
                    sff.Remove("lookup_model");

                    sff["type"] = "att_edit";
                    sff["label"] = "Attachment";
                    //sff["class_contents"] = "col-md-4";
                    sff["att_category"] = AttCategories.CAT_GENERAL;
                    sff.Remove("class_contents");
                    sff.Remove("lookup_model");
                    sff.Remove("is_option0");
                    break;
                }

            case "status":
                {
                    sf["label"] = "Status";
                    sf["lookup_tpl"] = "/common/sel/status.sel";

                    sff["label"] = "Status";
                    sff["type"] = "select";
                    sff["lookup_tpl"] = "/common/sel/status.sel";
                    sff["class_contents"] = "col-md-4";
                    sff.Remove("min");//remove min/max because status detected above as numeric field
                    sff.Remove("max");
                    break;
                }

            case "add_time":
                {
                    sf["label"] = "Added on";
                    sf["type"] = "added";

                    sff["label"] = "Added on";
                    sff["type"] = "added";
                    sff.Remove("class_contents");
                    break;
                }

            case "upd_time":
                {
                    sf["label"] = "Updated on";
                    sf["type"] = "updated";

                    sff["label"] = "Updated on";
                    sff["type"] = "updated";
                    sff.Remove("class_contents");
                    break;
                }

            case "add_users_id":
            case "upd_users_id":
                {
                    is_skip = true;
                    break;
                }

            default:
                {
                    var iname = fld["iname"].toStr();
                    if (Regex.IsMatch(iname, @"\bState$"))
                    {
                        // if human name ends with State - make it State select
                        sf["lookup_tpl"] = "/common/sel/state.sel";

                        sff["type"] = "select";
                        sff["lookup_tpl"] = "/common/sel/state.sel";
                        sff["is_option_empty"] = true;
                        sff["option0_title"] = "- select -";
                        sff["class_contents"] = "col-md-4";
                    }
                    else
                    {
                    }

                    break;
                }
        }

        return is_skip;
    }

    public static void overrideUIOptions(FwDict fld, FwDict sf, FwDict sff, string model_name)
    {
        var ui = fld["ui"] as FwDict ?? []; // ui options for the field

        // override ui options
        if (ui.TryGetValue("required", out object? req))
            sff["required"] = req.toBool();

        //input types
        if (ui.ContainsKey("plaintext"))
            sff["type"] = "plaintext";
        if (ui.ContainsKey("checkbox"))
            sff["type"] = "cb";
        if (ui.ContainsKey("number"))
            sff["type"] = "number";
        if (ui.ContainsKey("password"))
            sff["type"] = "password";
        if (ui.ContainsKey("select"))
            sff["type"] = "select";
        if (ui.ContainsKey("radio"))
            sff["type"] = "radio";
        if (ui.ContainsKey("time"))
        {
            sf["type"] = "plaintext";
            sf["conv"] = "time_from_seconds";
            sff["type"] = "time";
            sff["conv"] = "time_from_seconds";
            sff.Remove("min");
            sff.Remove("max");
            sff.Remove("maxlength");
        }

        //direct attributes for show form
        foreach (string attr in "validate maxlength rows placeholder step min max".Split())
        {
            if (ui.TryGetValue(attr, out object? value))
                sff[attr] = value;
        }

        //control attributes
        foreach (string attr in "pattern multiple".Split())
        {
            if (ui.TryGetValue(attr, out object? ac))
                sff["attrs_control"] = (sff["attrs_control"] ?? "") + " " + attr + "=\"" + ac + "\"";
        }
        //data-* attributes
        foreach (string ui_key in ui.Keys)
        {
            if (ui_key.StartsWith("data-"))
                sff["attrs_control"] = (sff["attrs_control"] ?? "") + " " + ui_key + "=\"" + ui[ui_key] + "\"";
        }

        //label and class overrides for both form and show form
        foreach (string attr in "label class class_label class_contents class_control".Split())
        {
            if (ui.ContainsKey(attr))
            {
                //if value is explicitly "false" string - set to false (used to disable row class)
                //otherwise - set to value
                var v = ui[attr].toStr() == "false" ? false : ui[attr];
                sf[attr] = v;
                sff[attr] = v;
            }
        }

        // options(value1|Display1 value2|Display2)
        // options(/common/sel/status.sel)
        // options(status.sel) -- relative to controller template folder
        if (ui.TryGetValue("options", out object? ov))
        {
            var options = ov.toStr();
            if (options.Contains('|'))
                // if contains | - it's a list of options
                sff["options"] = Utils.qh(options);
            else
                // otherwise - it's a template
                sff["lookup_tpl"] = options;
        }

        // help text under control
        if (ui.TryGetValue("help", out object? help_text))
        {
            sff["help_text"] = help_text;
        }

        // autocomplete
        if (ui.ContainsKey("autocomplete"))
        {
            sf["type"] = "plaintext_autocomplete";
            sff["type"] = "autocomplete";
            // url /controller/(Autocomplete)?model=ModelName&q=
            sff["autocomplete_url"] = $"/Admin/{model_name}/(Autocomplete)?model=" + sff["lookup_model"] + "&q=";
        }
    }

    /// <summary>
    /// Converts dynamic field definitions to ParsePage tags for extracted static templates.
    /// </summary>
    /// <param name="fields">Field definitions prepared from dynamic config; each item is updated with generated value tags and related display attributes.</param>
    public static void makeValueTags(FwList fields)
    {
        foreach (FwDict def in fields)
        {
            var tag = "<~i[" + def["field"] + "]";
            switch (def["type"])
            {
                case "date":
                    {
                        def["value"] = tag + " date>";
                        break;
                    }

                case "date_long":
                    {
                        def["value"] = tag + " date=\"long\">";
                        break;
                    }

                case "float":
                    {
                        def["value"] = tag + " number_format=\"2\">";
                        break;
                    }

                case "markdown":
                    {
                        string markdownAttr = def["trusted"].toBool() ? " markdown=\"trusted\"" : " markdown";
                        def["value"] = tag + markdownAttr + ">";
                        break;
                    }

                case "noescape":
                    {
                        def["value"] = tag + " noescape>";
                        break;
                    }

                case "select":
                    {
                        def["value"] = tag + ">";
                        def["select_options_path"] = "";
                        string lookup_tpl = def["lookup_tpl"].toStr();
                        string field = def["field"].toStr();

                        // Only prepare paths for ordinary file-backed selectors. Model/table
                        // lookups retain precedence and the existing manual-extraction placeholder.
                        if (!def.ContainsKey("lookup_table") && !def.ContainsKey("lookup_model")
                            && Regex.IsMatch(lookup_tpl, @"\A(?:/|\./)?[A-Za-z0-9_-]+(?:[./][A-Za-z0-9_-]+)*\.sel\z")
                            && Regex.IsMatch(field, @"\A[A-Za-z_][A-Za-z0-9_]*\z"))
                        {
                            // Config-relative selectors belong to the controller root; the extracted
                            // form is one directory below it in showform. Never accept input traversal.
                            def["select_options_path"] = lookup_tpl.StartsWith('/')
                                ? lookup_tpl
                                : "./../" + (lookup_tpl.StartsWith("./") ? lookup_tpl[2..] : lookup_tpl);
                        }

                        break;
                    }

                case "checkbox":
                case "switch":
                    {
                        def["value"] = tag + ">";
                        def["checked_attr"] = "<~/common/attr/checked if=\"i[" + def["field"].toStr() + "]\">";
                        break;
                    }

                default:
                    {
                        def["value"] = tag + ">";
                        break;
                    }
            }
        }
    }

    public void createReport(string repcode)
    {
        repcode = FwReportsBase.cleanupRepcode(repcode);
        if (string.IsNullOrEmpty(repcode))
            throw new UserException("No report code");

        var report_class = FwReportsBase.repcodeToClass(repcode);
        var reports_path = fw.config("site_root") + @"\App_Code\models\Reports";
        var src_file = reports_path + @"\Sample.cs";
        var dest_file = reports_path + @"\" + report_class.Replace("Report", "") + ".cs";

        if (File.Exists(dest_file))
            throw new UserException("Such report already exists");

        var content = Utils.getFileContent(src_file);
        if (content == "")
            throw new ApplicationException("Can't open Sample.cs");

        content = content.Replace("SampleReport", report_class);
        content = content.Replace("Sample report", Utils.capitalize(repcode) + " Report");

        Utils.setFileContent(dest_file, ref content);

        // copy templates
        var tpl_from = fw.config("template") + "/admin/reports/sample";
        var tpl_to = fw.config("template") + "/admin/reports/" + repcode.ToLower();
        Utils.CopyDirectory(tpl_from, tpl_to, true);

        // Add link to /Admin/Reports screen (main.html)
        var reports_index_file = fw.config("template") + "/admin/reports/index/main.html";
        var html = Utils.getFileContent(reports_index_file);
        if (!string.IsNullOrEmpty(html))
        {
            // Find the hidden template div (use escaped quotes for normal string)
            // <~tplcodegen if="0" inline><a href="<~../url>/<~tpl-code>" class="list-group-item"><~tpl-title></a></~tplcodegen>
            var pattern = "(<~tplcodegen.+?>(.+?)</~tplcodegen>)";
            var match = Regex.Match(html, pattern, RegexOptions.Singleline);
            if (match.Success)
            {
                var wholeDiv = match.Groups[1].Value;
                var hiddenDiv = match.Groups[2].Value;
                // Replace placeholders
                var newDiv = hiddenDiv
                    .Replace("<~tpl-code>", repcode)
                    .Replace("<~tpl-title>", Utils.capitalize(repcode) + " Report");
                // Insert before the hidden div
                html = html.Replace(wholeDiv, newDiv + "\n" + wholeDiv);
                Utils.setFileContent(reports_index_file, ref html);
            }
        }
    }
    // update by url
    private void updateMenuItem(string controller_url, string controller_title)
    {
        var fields = new FwDict()
        {
            {"url",controller_url},
            {"iname",controller_title},
            {"controller",controller_url.Replace("/", "")}
        };

        var mitem = db.row("menu_items", DB.h("url", controller_url));
        if (mitem.Count > 0)
            db.update("menu_items", fields, DB.h("id", mitem["id"]));
        else // add to menu_items
            db.insert("menu_items", fields);
    }

    internal static string buildRowClass(IDictionary entity)
    {
        if (entity == null || !entity.Contains("fields"))
            return string.Empty;

        if (entity["fields"] is not IList fields || fields.Count == 0)
            return string.Empty;

        StringBuilder sb = new();
        sb.AppendLine("    public class Row");
        sb.AppendLine("    {");
        HashSet<string> propertyNames = new(StringComparer.Ordinal);

        foreach (var field in fields)
        {
            if (field is not IDictionary dict)
                continue;

            var columnName = dict["name"].toStr();
            if (columnName.Length == 0)
                continue;

            var propertyName = dict["fw_name"].toStr();
            if (propertyName.Length == 0)
                propertyName = Utils.name2fw(columnName);
            propertyName = buildRowPropertyName(propertyName, propertyNames);

            var csType = buildRowPropertyType(dict);
            if (string.IsNullOrEmpty(csType))
                continue;

            appendRowPropertyComments(sb, dict["comments"].toStr());

            var runtimePropertyName = propertyName.StartsWith('@') ? propertyName[1..] : propertyName;
            if (!string.Equals(runtimePropertyName, columnName, StringComparison.OrdinalIgnoreCase))
                sb.AppendLine($"        [DBName(\"{escapeCSharpString(columnName)}\")]");

            var initializer = buildRowPropertyInitializer(dict, csType);
            if (initializer.Length > 0)
                sb.AppendLine($"        public {csType} {propertyName} {{ get; set; }} = {initializer};");
            else
                sb.AppendLine($"        public {csType} {propertyName} {{ get; set; }}");
        }

        sb.AppendLine("    }");
        sb.AppendLine();

        return sb.ToString();
    }

    private static string replaceRowClass(string template, string rowClassBlock)
    {
        if (string.IsNullOrEmpty(rowClassBlock))
            return template;

        var regex = new Regex(@"^\s*public class Row\s*\{.*?^\s*\}\s*", RegexOptions.Singleline | RegexOptions.Multiline);
        return regex.Replace(template, rowClassBlock, 1);
    }

    private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue",
        "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally", "fixed",
        "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock", "long", "namespace",
        "new", "null", "object", "operator", "out", "override", "params", "private", "protected", "public", "readonly", "ref", "return",
        "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try",
        "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while", "add", "alias",
        "allows", "and", "ascending", "async", "await", "by", "descending", "dynamic", "equals", "extension", "field", "file", "from", "get", "global", "group", "init",
        "into", "join", "let", "managed", "nameof", "nint", "not", "notnull", "nuint", "on", "or", "orderby", "partial", "record",
        "remove", "required", "scoped", "select", "set", "unmanaged", "value", "var", "when", "where", "with", "yield"
    };

    private static string buildRowPropertyName(string sourceName, HashSet<string> usedNames)
    {
        var normalized = Regex.Replace(sourceName, @"[^\p{L}\p{Nd}_]", "_");
        if (normalized.Length == 0)
            normalized = "field";
        if (!Regex.IsMatch(normalized, @"^[\p{L}_]"))
            normalized = "_" + normalized;

        var uniqueName = normalized;
        var suffix = 2;
        while (!usedNames.Add(uniqueName))
            uniqueName = normalized + "_" + suffix++;

        return CSharpKeywords.Contains(uniqueName) ? "@" + uniqueName : uniqueName;
    }

    private static void appendRowPropertyComments(StringBuilder sb, string comments)
    {
        if (string.IsNullOrWhiteSpace(comments))
            return;

        sb.AppendLine("        /// <summary>");
        foreach (var line in Regex.Split(comments, "\r\n|\n|\r|\u0085|\u2028|\u2029"))
        {
            var xmlLine = new string(line.Where(ch => ch == '\t' || ch >= ' ').ToArray())
                .Replace("&", "&amp;", StringComparison.Ordinal)
                .Replace("<", "&lt;", StringComparison.Ordinal)
                .Replace(">", "&gt;", StringComparison.Ordinal);
            sb.AppendLine("        /// " + xmlLine);
        }
        sb.AppendLine("        /// </summary>");
    }

    private static string escapeCSharpString(string value)
    {
        StringBuilder sb = new(value.Length);
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\r': sb.Append("\\r"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (char.IsControl(ch) || char.IsSurrogate(ch) || ch is '\u2028' or '\u2029')
                        sb.Append("\\u").Append(((int)ch).ToString("X4"));
                    else
                        sb.Append(ch);
                    break;
            }
        }
        return sb.ToString();
    }

    internal static string buildRowPropertyType(IDictionary field)
    {
        var fwType = field["fw_type"].toStr().ToLowerInvariant();
        var fwSubtype = field["fw_subtype"].toStr().ToLowerInvariant();
        bool isNullable = field["is_nullable"].toBool();

        string baseType = fwType switch
        {
            "int" => fwSubtype is "bit" or "boolean" ? "bool" : fwSubtype == "unsignedbigint" ? "ulong" : fwSubtype == "bigint" ? "long" : "int",
            "decimal" => "decimal",
            "float" => fwSubtype is "decimal" or "currency" or "money" or "smallmoney" or "numeric" or "varnumeric" ? "decimal" : "double",
            "date" => "DateTime",
            "datetime" => fwSubtype == "datetimeoffset" ? "DateTimeOffset" : "DateTime",
            "datetimeoffset" => "DateTimeOffset",
            _ => "string",
        };

        if (isNullable)
            return baseType + "?";

        return baseType;
    }

    private static string buildRowPropertyInitializer(IDictionary field, string csType)
    {
        bool isNullable = field["is_nullable"].toBool();

        if (csType == "string" && !isNullable)
            return "string.Empty";

        return string.Empty;
    }
}
