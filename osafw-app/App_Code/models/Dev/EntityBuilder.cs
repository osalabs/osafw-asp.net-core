// Entity builder for Developers
//
// Part of ASP.NET osa framework  www.osalabs.com/osafw/asp.net
// (c) 2009-2024  Oleg Savchuk www.osalabs.com

using System;
using System.Data;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace osafw;

class DevEntityBuilder
{
    private const string FIELD_UI_PREFIX = "UI:";
    const string FW_TABLES = "fwsessions fwkeys fwentities fwcron fwcontrollers fwupdates att_categories att att_links users users_cookies settings spages log_types activity_logs user_views user_lists user_lists_items menu_items fwreports kb_articles rag_sources rag_chunks assistant_threads assistant_messages assistant_runs assistant_runs_events assistant_memories assistant_feedback user_filters resources permissions roles roles_resources_permissions users_roles";

    public static void createDBJsonFromExistingDB(string dbname, FW fw)
    {
        var db = fw.getDB(dbname);

        var entities = DevEntityBuilder.dbschema2entities(db);

        // save db.json
        DevEntityBuilder.saveJsonEntity(entities, fw.config("template") + DevCodeGen.DB_JSON_PATH);

        db.disconnect();
    }

    public static void createDBJsonFromText(string entities_text, FW fw)
    {
        var entities = ParseEntities(entities_text, fw);
        saveJsonEntity(entities, fw.config("template") + DevCodeGen.DB_JSON_PATH);
    }

    private static FwList ParseEntities(string inputText, FW fw)
    {
        var entities = new List<Dictionary<string, object?>>();
        //split inputText by \r\n but leave empty lines (as empty lines delimit entities)
        var lines = Regex.Split(inputText, "\r\n|\n\r|\n|\r");
        int index = 0;
        //fw.logger("lines", lines);

        while (index < lines.Length)
        {
            //fw.logger("line: " + index, lines[index]);
            // Skip empty lines and comments
            while (index < lines.Length && (string.IsNullOrWhiteSpace(lines[index]) || lines[index].StartsWith("--")))
            {
                //fw.logger("index++");
                index++;
            }

            if (index >= lines.Length)
                break;

            // Entity-level comments
            string entityComments = "";
            int commentIndex = index - 1;
            while (commentIndex >= 0 && lines[commentIndex].StartsWith("--"))
            {
                entityComments = lines[commentIndex][2..].Trim() + "\n" + entityComments;
                commentIndex--;
            }

            // Entity name and parameters
            string entityLine = lines[index++].Trim();
            string[] entityParts = entityLine.Split(' ', 2);
            string entityName = entityParts[0];
            string entityParams = entityParts.Length > 1 ? entityParts[1] : "";

            //fw.logger($"index={index} Parsing entity: " + entityName + " with params: " + entityParams);
            string tableName = Utils.name2fw(entityName);

            var fields = new List<Dictionary<string, object?>>();
            var foreignKeys = new List<Dictionary<string, string>>();
            var indexes = new Dictionary<string, string>();
            var entity = new Dictionary<string, object?>
            {
                ["iname"] = Utils.name2human(entityName),
                ["table"] = tableName,
                ["fw_name"] = tableName,
                ["model_name"] = tablenameToModel(tableName),
                ["is_fw"] = true,
                ["db_config"] = "",
                ["fields"] = fields,
                ["foreign_keys"] = foreignKeys,
                ["indexes"] = indexes,
                ["comments"] = entityComments.Trim(),
            };
            entities.Add(entity);

            //add controller only if "noui" not specified
            if (!entityParams.Contains("noui"))
            {
                entity["controller"] = new Dictionary<string, object?>
                {
                    ["title"] = Utils.name2human(entityName),
                    ["url"] = $"/Admin/" + entity["model_name"],
                    ["is_dynamic_show"] = true,
                    ["is_dynamic_showform"] = true
                };
            }
            if (entityParams.Contains("lookup"))
            {
                if (entity["controller"] == null)
                    entity["controller"] = new Dictionary<string, object?>();
                var controller = entity["controller"] as Dictionary<string, object?> ?? new Dictionary<string, object?>();
                controller["is_lookup"] = true;
                entity["controller"] = controller;
            }

            bool includeStandardFields = !entityParams.Contains("nostd");
            if (includeStandardFields)
                AddStandardFieldsInitial(fields);

            // Parse entity fields
            while (index < lines.Length && !string.IsNullOrWhiteSpace(lines[index]))
            {
                string line = lines[index++].Trim();
                //fw.logger($"entity line{index}: ", line);

                // Skip comments
                if (line.StartsWith("--"))
                    continue;

                // Remove inline comments
                string comment = "";
                int commentPos = line.IndexOf("--");
                if (commentPos >= 0)
                {
                    comment = line[(commentPos + 2)..].Trim();
                    line = line[..commentPos].Trim();
                }

                // Handle field removal
                if (line.EndsWith("remove"))
                {
                    string fieldName = line[..^"remove".Length].Trim();
                    RemoveField(fields, fieldName);
                    continue;
                }

                // check if this line is index definition
                var match = Regex.Match(line, @"^(UNIQUE INDEX|INDEX)\s+\((.*?)\)");
                if (match.Success)
                {
                    string indexName = match.Groups[1].Value == "UNIQUE INDEX" ? "UX" : "IX";
                    string indexFields = match.Groups[2].Value;
                    indexes[indexName + (indexes.Count + 1)] = indexFields;
                    continue;
                }

                // check PRIMARY KEY definition
                match = Regex.Match(line, @"^PRIMARY\s*\((.*?)\)", RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    indexes["PK"] = match.Groups[1].Value;
                    continue;
                }

                // check junction table from line
                // entityname junction
                if (line.EndsWith("junction"))
                {
                    //fw.logger("info", "Parsing junction: " + line);
                    var junction = ParseJunction(line, entity, comment);
                    entities.Add(junction);
                    continue;
                }

                // parse field line
                var field = ParseField(line, comment);
                if (field != null)
                {
                    fields.Add(field);

                    // Handle indexes
                    if (field.TryGetValue("unique", out object? uvalue))
                    {
                    if (uvalue.toBool())
                        indexes["UX" + (indexes.Count + 1)] = field["name"].toStr();
                    field.Remove("unique");
                }

                // Handle foreign keys
                if (field.TryGetValue("foreign_key", out object? fkvalue))
                {
                    if (fkvalue is Dictionary<string, string> fkDict)
                    {
                        foreignKeys.Add(fkDict);
                        field.Remove("foreign_key");
                        //also for each foreign key add index (unless it's already added as unique or is primary key)
                        var fieldNameForIndex = field["name"].toStr();
                        bool isUnique = indexes.ContainsValue(fieldNameForIndex);
                        bool isPrimary = (indexes.ContainsKey("PK") && indexes["PK"].Split(',').Select(f => f.Trim()).Contains(fieldNameForIndex))
                            || (field["is_primary"] ?? false).toBool();
                        if (!isUnique && !isPrimary)
                            indexes["IX" + (indexes.Count + 1)] = fieldNameForIndex;
                    }
                }

                    // Handle primary key defined on a field
                    if (field.TryGetValue("is_primary", out object? pvalue))
                    {
                        if (pvalue.toBool())
                            indexes["PK"] = field["name"].toStr();
                        field.Remove("is_primary");
                    }
                }
            } //entity lines loop

            if (includeStandardFields)
                AddStandardFieldsAfter(fields);
        }// entities loop

        return new FwList(entities);
    }

    // id, iname, idesc
    private static void AddStandardFieldsInitial(List<Dictionary<string, object?>> fields)
    {
        var standardFields = new List<Dictionary<string, object?>>
            {
                CreateField("id", "ID", "int", "int", null, false, isIdentity: true),
                CreateField("iname", "Name", "varchar", "nvarchar", 255, false, defaultValue: ""),
                CreateField("idesc", "Notes", "varchar", "nvarchar", -1, false, defaultValue: ""),
            };

        fields.AddRange(standardFields);
    }

    // add fields status
    private static void AddStandardFieldsStatus(List<Dictionary<string, object?>> fields)
    {
        fields.AddRange(
            [
                CreateField("status", "Status", "int", "tinyint", null, false, defaultValue: 0)
            ]);
    }

    //create 2 fields: add_time, add_users_id
    private static void AddStandardFieldsAdded(List<Dictionary<string, object?>> fields)
    {
        fields.AddRange(
            [
                CreateField("add_time", "Added on", "datetime", "datetime2", null, false, defaultValue: "GETDATE()"),
                CreateField("add_users_id", "Added by", "int", "int", null, true)
            ]);
    }

    //create 2 fields: upd_time, upd_users_id
    private static void AddStandardFieldsUpdated(List<Dictionary<string, object?>> fields)
    {
        fields.AddRange(
            [
                CreateField("upd_time", "Updated on", "datetime", "datetime2", null, true),
                CreateField("upd_users_id", "Updated by", "int", "int", null, true)
            ]);
    }

    private static void AddStandardFieldsAfter(List<Dictionary<string, object?>> fields)
    {
        // add status, added and updated fields
        AddStandardFieldsStatus(fields);
        AddStandardFieldsAdded(fields);
        AddStandardFieldsUpdated(fields);
    }

    private static void RemoveField(List<Dictionary<string, object?>> fields, string fieldName)
    {
        fields.RemoveAll(f => f["fw_name"].toStr().Equals(fieldName, StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, object?> ParseJunction(string line, Dictionary<string, object?> entity, string comment)
    {
        var linked_tblname = Utils.name2fw(line[..^"junction".Length].Trim());
        var mainTable = entity["table"].toStr();
        var junction_tblname = mainTable + "_" + linked_tblname;
        var junction = new Dictionary<string, object?>
        {
            ["db_config"] = entity["db_config"],
            ["table"] = junction_tblname,
            ["iname"] = Utils.name2human(junction_tblname),
            ["fw_name"] = Utils.name2fw(junction_tblname),
            ["model_name"] = tablenameToModel(junction_tblname),
            ["is_fw"] = true,
            ["is_junction"] = true,
            ["comments"] = comment,
        };

        // link fields - one to main table, another - to lookup table
        var field_name1 = mainTable + "_id";
        var field_name2 = linked_tblname + "_id";
        var junction_fields = new List<Dictionary<string, object?>>
                    {
                        CreateField(field_name1, Utils.name2human(mainTable), "int", "int", null, false),
                        CreateField(field_name2, Utils.name2human(linked_tblname), "int", "int", null, false)
                    };
        AddStandardFieldsStatus(junction_fields);
        AddStandardFieldsAdded(junction_fields);
        junction["fields"] = junction_fields;

        // foreign keys - to main table and lookup table
        var junction_foreign_keys = new List<Dictionary<string, object?>>
                    {
                        new Dictionary<string, object?>
                        {
                            ["column"] = field_name1,
                            ["pk_table"] = mainTable,
                            ["pk_column"] = "id"
                        },
                        new Dictionary<string, object?>
                        {
                            ["column"] = field_name2,
                            ["pk_table"] = linked_tblname,
                            ["pk_column"] = "id"
                        }
                    };
        junction["foreign_keys"] = junction_foreign_keys;

        // indexes
        junction["indexes"] = new Dictionary<string, string>
        {
            ["PK"] = $"{field_name1}, {field_name2}",
            ["UX1"] = $"{field_name2}, {field_name1}" //have an index with reversed fields order
        };

        return junction;
    }

    // parse single field line
    // syntax:
    // FieldName [Type(Length)] [NULL|NOT NULL] [DEFAULT(Value)] [UNIQUE|PRIMARY] [UI:option,option(some other value),option,...]
    // FieldName.id [NULL] [UI:option,option(some other value),option,...] -- foreign key
    // FieldName FK(TableName.FieldName) [NULL] [UI:option,option(some other value),option,...] -- foreign key
    internal static Dictionary<string, object?>? ParseField(string line, string comment)
    {
        var field = new Dictionary<string, object?>();
        if (comment.Length > 0) field["comments"] = comment;

        var ui_start = FindFieldUiOptions(line);
        var declaration = line;
        var ui = "";
        if (ui_start >= 0)
        {
            declaration = line[..ui_start].TrimEnd();
            ui = line[(ui_start + FIELD_UI_PREFIX.Length)..];
        }

        // Split the schema declaration into parts.
        var tokens = Regex.Split(declaration, @"\s+");
        if (tokens.Length == 0 || string.IsNullOrWhiteSpace(tokens[0]))
            return null;

        int index = 0;

        // field is NOT NULL by default (except dates), but if NULL present - set to true
        bool is_nullable = false;
        bool is_notnull = false;
        bool is_null = false;
        // but if NOT NULL present - enforce it
        if (Regex.IsMatch(declaration, @"\bNOT NULL\b", RegexOptions.IgnoreCase))
        {
            is_nullable = false;
            is_notnull = true;
        }
        else if (Regex.IsMatch(declaration, @"\bNULL\b", RegexOptions.IgnoreCase))
        {
            //check if NULL present - force to true
            is_nullable = true;
            is_null = true;
        }

        field["unique"] = Regex.IsMatch(declaration, @"\bUNIQUE\b", RegexOptions.IgnoreCase);
        field["is_primary"] = Regex.IsMatch(declaration, @"\bPRIMARY\b", RegexOptions.IgnoreCase);

        // extract UI options
        if (!string.IsNullOrEmpty(ui))
        {
            var uiOptions = ParseUiOptions(ui);
            field["ui"] = uiOptions;

            // Handle 'required' UI option affecting nullability
            if (uiOptions.TryGetValue("required", out object? value) && value.toBool())
            {
                is_nullable = is_null; // if NULL was present - keep it, otherwise set to false
                field["default"] = null; // enforce no default if field is required
            }
        }
        field["is_nullable"] = is_nullable ? 1 : 0;

        // Field name is always first
        string fieldName = tokens[index++];
        if (string.IsNullOrWhiteSpace(fieldName))
            return null;
        // can be in form "table_name.id" => make "table_name_id"
        if (fieldName.EndsWith(".id"))
        {
            // this is foreign key field
            var pk_table = Utils.name2fw(Regex.Replace(fieldName, @"\.id$", ""));  // Customers.id => customers            
            fieldName = pk_table + "_id";
            field["name"] = pk_table + "_id";
            field["iname"] = Utils.name2human(fieldName);
            field["fw_name"] = Utils.name2fw(fieldName);
            field["fw_type"] = "int";
            field["fw_subtype"] = "int";
            field["foreign_key"] = new Dictionary<string, string>
            {
                ["column"] = field["name"].toStr(),
                ["pk_table"] = pk_table,
                ["pk_column"] = "id"
            };

            return field;
        }

        // Scan all tokens for FK(TableName.FieldName) syntax (not just at index)
        string fkToken = tokens.FirstOrDefault(t => t.StartsWith("FK(", StringComparison.OrdinalIgnoreCase) && t.EndsWith(")")) ?? string.Empty;
        var hasForeignKey = !string.IsNullOrEmpty(fkToken);
        if (hasForeignKey)
        {
            var fkParts = fkToken[3..^1].Split('.');
            if (fkParts.Length == 2)
            {
                field["name"] = fieldName;
                field["iname"] = Utils.name2human(fieldName);
                field["fw_name"] = Utils.name2fw(fieldName);
                field["fw_type"] = "int";
                field["fw_subtype"] = "int";
                field["foreign_key"] = new Dictionary<string, string>
                {
                    ["column"] = fieldName,
                    ["pk_table"] = Utils.name2fw(fkParts[0]),
                    ["pk_column"] = fkParts[1]
                };
            }
            else
                throw new Exception("Invalid foreign key syntax at line: " + line);
        }
        else
        {
            // normal field
            field["name"] = fieldName;
            field["iname"] = Utils.name2human(fieldName);
            field["fw_name"] = Utils.name2fw(fieldName);
        }

        // check and extract DEFAULT value
        var defaultMatch = Regex.Match(declaration, @"DEFAULT\((.*?)\)", RegexOptions.IgnoreCase);
        if (defaultMatch.Success)
        {
            //remove anything from open bracket, if any (can happen if user type "getdate()" or "now()")
            var defaultVal = defaultMatch.Groups[1].Value;
            defaultVal = Regex.Replace(defaultVal, @"\(.+", "");

            field["default"] = defaultVal.Length > 0 ? defaultVal : null;
        }

        // basiscally only left to check is data type
        // if not data type - then it's UI options
        string fieldType = (tokens.Length > index) ? tokens[index++] : "";
        if (IsDataType(fieldType))
            ParseDataType(fieldType, field, is_notnull);
        else if (hasForeignKey)
            ParseDataType("int", field, is_notnull);
        else
            //default type is varchar
            ParseDataType("varchar", field, is_notnull);

        // already processed above

        // Set default value if not specified
            if (!field.ContainsKey("default") && field["is_nullable"].toInt() == 0)
                field["default"] = GetDefaultValueForType(field["fw_type"].toStr());

        return field;
    }

    /// <summary>
    /// Finds the UI suffix outside schema parameters and their quoted values.
    /// </summary>
    private static int FindFieldUiOptions(string line)
    {
        var depth = 0;
        var is_quoted = false;
        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];

            if (is_quoted)
            {
                if (character == '\'')
                {
                    if (index + 1 < line.Length && line[index + 1] == '\'')
                        index++;
                    else
                        is_quoted = false;
                }
                continue;
            }

            if (character == '\'' && depth > 0)
            {
                var quote_start = index > 1 && (line[index - 1] is 'N' or 'n') ? index - 1 : index;
                var preceding = line[quote_start - 1];
                if ((preceding is '(' or ',') || char.IsWhiteSpace(preceding))
                {
                    is_quoted = true;
                    continue;
                }
            }

            if (character == '(')
            {
                depth++;
            }
            else if (character == ')' && depth > 0)
            {
                depth--;
            }
            else if (depth == 0 && index > 0 && (char.IsWhiteSpace(line[index - 1]) || line[index - 1] == ')')
                && line.AsSpan(index).StartsWith(FIELD_UI_PREFIX, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsDataType(string token)
    {
        //can be in form type or type(length) or type(length1,length2)
        if (string.IsNullOrEmpty(token))
            return false;

        // extract type
        if (token.Contains('('))
            token = token[..token.IndexOf('(')];

        return Utils.qh("varchar int smallint tinyint decimal date datetime datetime2 datetimeoffset bit text currency").ContainsKey(token.ToLower());
    }

    // parse data type and length:
    // text => varchar(MAX)
    // varchar(255) => fw_type=varchar, maxlen=255
    // int => fw_type=int
    // currency => decimal(18,2)
    // decimal => decimal(18,2)
    // decimal(10,2) => fw_type=float, fw_subtype=decimal, numeric_precision=2
    private static void ParseDataType(string token, Dictionary<string, object?> field, bool is_notnull)
    {
        // Handle data type and length
        var match = Regex.Match(token, @"(\w+)(?:\((.*?)\))?");
        if (!match.Success)
            throw new Exception("Invalid data type syntax: " + token);

        string dataType = match.Groups[1].Value.ToLower();
        string length = match.Groups[2].Success ? match.Groups[2].Value : string.Empty;

        switch (dataType)
        {
            case "text":
                field["fw_type"] = "varchar";
                field["fw_subtype"] = "nvarchar";
                field["maxlen"] = -1;
                break;
            case "varchar":
                field["fw_type"] = "varchar";
                field["fw_subtype"] = "nvarchar";
                field["maxlen"] = string.IsNullOrEmpty(length) ? 255 : (length.ToUpper() == "MAX" ? -1 : int.Parse(length));
                break;

            case "int":
                field["fw_type"] = "int";
                field["fw_subtype"] = "int";
                field["maxlen"] = 10;
                break;
            case "smallint":
                field["fw_type"] = "int";
                field["fw_subtype"] = "smallint";
                field["maxlen"] = 5;
                break;
            case "tinyint":
                field["fw_type"] = "int";
                field["fw_subtype"] = "tinyint";
                field["maxlen"] = 3;
                break;

            case "bit":
                field["fw_type"] = "int";
                field["fw_subtype"] = "bit";
                field["maxlen"] = 1;
                break;

            case "float":
                field["fw_type"] = "float";
                field["fw_subtype"] = "float";
                field["numeric_precision"] = 53;
                break;
            case "currency":
                field["fw_type"] = "float";
                field["fw_subtype"] = "decimal";
                field["numeric_precision"] = 18;
                field["numeric_scale"] = 2;
                break;
            case "decimal":
                field["fw_type"] = "float";
                field["fw_subtype"] = "decimal";

                // If length is not specified, use default precision and scale
                var parts = length?.Split(',');
                if (parts?.Length != 2)
                {
                    field["numeric_precision"] = 18;
                    field["numeric_scale"] = 2;
                }
                else
                {
                    field["numeric_precision"] = int.Parse(parts[0]);
                    field["numeric_scale"] = int.Parse(parts[1] ?? "0");
                }
                break;

            case "date":
                field["fw_type"] = "date";
                field["fw_subtype"] = "date";
                // Dates are nullable by default if not specified
                if (!is_notnull)
                    field["is_nullable"] = 1;
                break;
            case "datetime":
            case "datetime2":
            case "datetimeoffset":
                field["fw_type"] = "datetime";
                field["fw_subtype"] = token.ToLower();
                // Dates are nullable by default if not specified
                if (!is_notnull)
                    field["is_nullable"] = 1;
                break;
            default:
                // Handle other types as needed
                break;
        }

    }

    // parse ui options
    // option,option(some other value),option,...
    private static Dictionary<string, object?> ParseUiOptions(string uiOptions)
    {
        var result = new Dictionary<string, object?>();
        var options = uiOptions.Split(',');

        foreach (var option in options)
        {
            // keep "new[] { '(', ')' }" for compatibility with older C# versions
            var parts = option.Split(new[] { '(', ')' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 1)
            {
                result[parts[0].Trim()] = true;
            }
            else if (parts.Length == 2)
            {
                result[parts[0].Trim()] = parts[1].Trim();
            }
            else
            {
                // case when option does not have value in brackets
                var key = option.Trim();
                if (string.IsNullOrEmpty(key))
                    continue; //skip empty options

                result[key] = true;
            }
        }

        return result;
    }

    private static object? GetDefaultValueForType(string fwType)
    {
        return fwType switch
        {
            "varchar" => "",
            "int" => 0,
            "float" => 0,
            "date" => null,
            "datetime" => null,
            _ => null,
        };
    }

    private static Dictionary<string, object?> CreateField(
        string name,
        string iname,
        string fwType,
        string fwSubtype,
        int? maxlen,
        bool isNullable,
        bool isIdentity = false,
        object? defaultValue = null)
    {
        return new Dictionary<string, object?>
        {
            ["name"] = name,
            ["iname"] = iname,
            ["fw_name"] = name,
            ["fw_type"] = fwType,
            ["fw_subtype"] = fwSubtype,
            ["maxlen"] = maxlen,
            ["is_nullable"] = isNullable ? 1 : 0,
            ["is_identity"] = isIdentity ? 1 : 0,
            ["numeric_precision"] = null,
            ["default"] = defaultValue
        };
    }

    public static bool isFwTableName(string table_name)
    {
        var tables = Utils.qh(FW_TABLES);
        return tables.ContainsKey(table_name.ToLower());
    }

    // demo_dicts => DemoDicts
    // TODO actually go thru models and find model with table_name
    public static string tablenameToModel(string table_name)
    {
        string result = "";
        string[] pieces = table_name.Split('_');
        foreach (string piece in pieces)
            result += Utils.capitalize(piece);
        return result;
    }

    // load json with expected type
    public static T loadJson<T>(string filename) where T : new()
    {
        var decoded = Utils.jsonDecode(Utils.getFileContent(filename));

        // Normalize hierarchical JSON structures to expected FW container types
        // (Utils.jsonDecode returns ObjList for arrays, while most dev tools expect FwList)
        decoded = normalizeDecodedJson(decoded);

        if (decoded is T typed)
            return typed;

        return new T();
    }

    private static object? normalizeDecodedJson(object? decoded)
    {
        if (decoded is null)
            return null;

        if (decoded is FwDict dict)
        {
            var res = new FwDict();
            foreach (var key in dict.Keys)
                res[key] = normalizeDecodedJson(dict[key]);
            return res;
        }

        if (decoded is ObjList list)
        {
            var res = new FwList();
            foreach (var item in list)
            {
                var normalized = normalizeDecodedJson(item);
                if (normalized is FwDict d)
                    res.Add(d);
            }
            return res;
        }

        // already normalized
        if (decoded is FwList)
            return decoded;

        // primitive
        return decoded;
    }

    // important - pass data as FwList or FwRow to trigger custom converter
    public static void saveJsonEntity(object data, string filename)
    {
        string json_str;
        //use custom converter to output keys in specific order
        JsonSerializerOptions options = new()
        {
            WriteIndented = true
        };
        ConfigJsonConverter converter = new();
        converter.setOrderedKeys(converter.ordered_keys_entity);
        options.Converters.Add(converter);

        // Cast the data to object to ensure the custom converter handles it
        json_str = JsonSerializer.Serialize(data, data.GetType(), options);
        Utils.setFileContent(filename, ref json_str);
    }

    // important - pass data as FwList or FwRow to trigger custom converter
    public static void saveJsonController(object data, string filename)
    {
        string json_str;
        //use custom converter to output keys in specific order
        JsonSerializerOptions options = new()
        {
            WriteIndented = true
        };
        ConfigJsonConverter converter = new();
        converter.setOrderedKeys(converter.ordered_keys_controller);
        options.Converters.Add(converter);

        json_str = JsonSerializer.Serialize(data, data.GetType(), options);
        Utils.setFileContent(filename, ref json_str);
    }


    // ****************************** PRIVATE HELPERS (move to Dev model?)

    public static FwDict? table2entity(DB db, string table_name)
    {
        if (string.IsNullOrEmpty(table_name) || table_name.StartsWith("MSys", StringComparison.Ordinal))
            return null;

        var tblschema = db.loadTableSchemaFull(table_name);
        var tblfields = tableschema2fields(tblschema);

        FwDict controller_options = [];
        FwDict table_entity = new()
        {
            ["db_config"] = db.db_name,
            ["table"] = table_name,
            ["fw_name"] = Utils.name2fw(table_name),
            ["iname"] = Utils.name2human(table_name),
            ["fields"] = tblfields,
            ["foreign_keys"] = db.listForeignKeys(table_name).toFwList(),
            ["controller_options"] = controller_options,
        };

        table_entity["model_name"] = tablenameToModel(table_entity["fw_name"].toStr());
        controller_options["url"] = "/Admin/" + table_entity["model_name"];
        controller_options["title"] = Utils.name2human(table_entity["model_name"].toStr());

        var fields = Utils.array2hashtable(tblfields, "name");
        table_entity["is_fw"] = fields.ContainsKey("id") && fields.ContainsKey("status") && fields.ContainsKey("add_time") && fields.ContainsKey("add_users_id");

        return table_entity;
    }

    public static FwList dbschema2entities(DB db)
    {
        FwList result = [];
        var tables = db.tables();
        foreach (string tblname in tables)
        {
            var table_entity = table2entity(db, tblname);
            if (table_entity != null)
                result.Add(table_entity);
        }

        return result;
    }

    public static FwList tableschema2fields(FwList schema)
    {
        FwList result = new(schema);

        foreach (FwDict fldschema in schema)
        {
            fldschema["fw_name"] = Utils.name2fw(fldschema["name"].toStr());
            fldschema["iname"] = Utils.name2human(fldschema["name"].toStr());
        }
        // result("xxxx") = "yyyy"
        // attrs used to build UI
        // name => iname
        // default
        // maxlen
        // is_nullable
        // type
        // fw_type
        // is_identity

        return result;
    }

    public static StrList listModels()
    {
        var baseType = typeof(FwModel);
        var assembly = baseType.Assembly;
        return (from t in assembly.GetTypes()
                where t.IsSubclassOf(baseType) && !t.IsAbstract && !t.ContainsGenericParameters
                orderby t.Name
                select t.Name).ToList();
    }

    public static StrList listControllers()
    {
        var baseType = typeof(FwController);
        var assembly = baseType.Assembly;
        return (from t in assembly.GetTypes()
                where t.IsSubclassOf(baseType)
                orderby t.Name
                select t.Name).ToList();
    }


    private static FwList addressFields(string field_name)
    {
        var m = Regex.Match(field_name, "(.*?)(Address)$", RegexOptions.IgnoreCase);
        string prefix = m.Groups[1].Value;
        var city_name = prefix + "city";
        var state_name = prefix + "state";
        var zip_name = prefix + "zip";
        //var country_name = prefix + "country";
        if (m.Groups[2].Value == "Address")
        {
            city_name = prefix + "City";
            state_name = prefix + "State";
            zip_name = prefix + "Zip";
            //country_name = prefix + "Country";
        }

        return
        [
            new FwDict()
            {
                {"name",field_name},
                {"fw_name",Utils.name2fw(field_name)},
                {"iname",Utils.name2human(field_name)},
                {"is_identity",0},
                {"default",""},
                {"maxlen",255},
                {"numeric_precision",null},
                {"is_nullable",0},
                {"fw_type","varchar"},
                {"fw_subtype","nvarchar"}
            },
            new FwDict()
            {
                {"name",field_name + "2"},
                {"fw_name",Utils.name2fw(field_name + "2")},
                {"iname",Utils.name2human(field_name + "2")},
                {"is_identity",0},
                {"default",""},
                {"maxlen",255},
                {"numeric_precision",null},
                {"is_nullable",0},
                {"fw_type","varchar"},
                {"fw_subtype","nvarchar"}
            },
            new FwDict()
            {
                {"name",city_name},
                {"fw_name",Utils.name2fw(city_name)},
                {"iname",Utils.name2human(city_name)},
                {"is_identity",0},
                {"default",""},
                {"maxlen",64},
                {"numeric_precision",null},
                {"is_nullable",0},
                {"fw_type","varchar"},
                {"fw_subtype","nvarchar"}
            },
            new FwDict()
            {
                {"name",state_name},
                {"fw_name",Utils.name2fw(state_name)},
                {"iname",Utils.name2human(state_name)},
                {"is_identity",0},
                {"default",""},
                {"maxlen",2},
                {"numeric_precision",null},
                {"is_nullable",0},
                {"fw_type","varchar"},
                {"fw_subtype","nvarchar"}
            },
            new FwDict()
            {
                {"name",zip_name},
                {"fw_name",Utils.name2fw(zip_name)},
                {"iname",Utils.name2human(zip_name)},
                {"is_identity",0},
                {"default",""},
                {"maxlen",11},
                {"numeric_precision",null},
                {"is_nullable",0},
                {"fw_type","varchar"},
                {"fw_subtype","nvarchar"}
            }
        ];
    }
}
