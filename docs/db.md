# Database access with DB

[DB](../osafw-app/App_Code/fw/DB.cs) builds parameterized queries, maps results and manages ADO.NET connections. See [provider status](#provider-status-fresh-schemas-and-updates) before choosing a database.

## Getting started

Use the model's business methods for application work. The examples here illustrate the underlying helpers with the [attachment category model](../osafw-app/App_Code/models/AttCategories.cs) and the current `FW` instance. Use the same wrapper for operations that share a transaction.

```csharp
var categories = fw.model<AttCategories>();
var db = fw.db;
string table = categories.table_name;
var active = DB.h("status", FwModel.STATUS_ACTIVE);

DBList rows = db.array(table, active, "iname, id");
foreach (DBRow row in rows)
    Console.WriteLine(row["iname"]);
```

`DB.h` builds an `FwDict` from alternating keys and values. `DBRow` maps column names to strings and `DBList` contains those rows. Use `row.toFwDict()` or `rows.toFwList()` for [framework collections](../osafw-app/App_Code/fw/FwCollections.cs) when adding nested template data. When no record matches, `db.row(...)` returns an empty `DBRow` (`Count == 0`).

Connections open on first use. Dispose wrappers you construct directly, for example `using var db = new DB(connectionString, DB.DBTYPE_SQLSRV);`.

### Database lifetime and explicit dependencies

Ordinary `fw.getDB(name)` calls create fresh wrappers; `fw.db` is the initial main wrapper. Wrapper timeouts and transaction handles are separate. With an HTTP context, wrappers using the same connection string can still share a physical connection. Offline wrappers normally open separate connections.

FW disposes every distinct wrapper it obtains, including named/repeated calls and a replacement assigned to `fw.db`. Keep those wrappers within the FW lifetime; use a directly constructed, caller-owned `DB` for a longer lifetime. Disposal attempts every wrapper and the logger even if one fails, then throws an `AggregateException`. Calls to `getDB` after FW disposal throw `ObjectDisposedException`. Constructor failures also clean up returned dependencies.

For an explicit dependency source, use the constructor overload:

```csharp
using var settingsScope = FwConfig.beginScope();
var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["appSettings:log_level"] = "0",
    }).Build();

using var fw = new FW(null, configuration, name => name switch
{
    "main" => new RejectingDb(), // test-owned fake; see FwTestScope.cs
    "archive" => new DB(new FwDict
    {
        ["type"] = DB.DBTYPE_SQLITE,
        ["connection_string"] = disposableConnectionString,
        ["timezone"] = "UTC",
    }, name),
    _ => throw new InvalidOperationException("Unexpected DB name."),
});
```

The factory receives every requested name, starting with `main` during base construction. It must return a DB or throw; a null result fails and never falls back to configured credentials. Pass dependencies through the constructor arguments rather than a virtual FW creation override. FW binds the context (null offline), logger, and `log_pii` policy. Returned instances transfer to FW ownership; allocations never returned remain the factory/caller's responsibility. A factory can return the same instance repeatedly to explicitly share its timeout/transaction state within one FW. Do not reuse an instance across FW lifetimes.

For tests, keep configuration in memory and allow only explicit names. [FwTestScope.cs](../osafw-tests/App_Code/fw/FwTestScope.cs) combines configuration and FW disposal. [FwDependencyTests.cs](../osafw-tests/App_Code/fw/FwDependencyTests.cs) demonstrates synthetic models and small strict fakes. [SQLiteFwTests.cs](../osafw-tests/App_Code/fw/SQLiteFwTests.cs) demonstrates a unique local SQLite file, typed mapping, missing rows, CRUD, rollback, and connection lifetime; it closes connections before deleting only its own file and sidecars.

### Small DB substitutes

Dictionary and typed `row`/`rowp` and `array`/`arrayp`, `col`/`colp`, `value`/`valuep`, `insert`, `update`, and `del` expose virtual operation boundaries. `query` is a lower-level read hook when an explicit ADO.NET reader is useful; its returned reader must be owned by the caller, which closes it through `closeQuery`. Existing conversion and missing-row semantics still apply: dictionary reads return an empty row, typed single-row reads return null.

A query override alone does not replace schema discovery or the connection work done before table queries. `loadTableSchemaFull` and `schemaFieldType` are virtual metadata boundaries; `connect` and `createConnection` are virtual connection boundaries. A strict fake should reject connection creation and unexpected operations, overriding only the behavior needed by the test. Do not return success by default or emulate a SQL engine. Use disposable SQLite when testing relational behavior.

`setLogger(callback)` returns the previous delegate; `setLogger(null)` suppresses logging and its returned delegate can be restored in a `finally` block. The method does not change PII redaction. Ordinary statement calls can ignore the return value. Code assigning the method group to an `Action<DB.LoggerDelegate?>` must use a lambda, for example `logger => { db.setLogger(logger); }`, or use a `Func<DB.LoggerDelegate?, DB.LoggerDelegate?>` when the previous delegate is needed.

### Isolated configuration scopes

`FwConfig.beginScope()` creates empty settings/cache state for the current async flow. Initialize it with `FwConfig.init` or an FW constructor. All static `FwConfig` consumers and `fw.config()` use the active scope, including host trust, route prefixes, reload, and configuration reinitialization. Nested scopes restore the prior state when disposed, including after exceptions. Repeating a successful disposal is harmless and leaves the current scope unchanged. Genuinely out-of-order disposal still throws and can be retried after inner scopes finish. Dispose scopes in nesting order, after their FW instances and dependent async work finish.

Child tasks inherit a scope and its mutable settings; independently initialized scopes have separate host buckets, nested dictionaries, base settings, and trusted-host caches, even with the same configuration provider. FW configuration is still ambient: use an FW only inside its intended active scope. This is not a per-instance configuration snapshot. Outside a scope, the existing shared application behavior remains.

Scopes do not isolate environment variables, caller-owned configuration-provider mutations, `FwCache.MemoryCache`, DB schema caches, or static SQL diagnostics. Do not mutate process environment variables for parallel tests. The existing suite retains its assembly-level parallelism restriction; targeted concurrent scope tests prove the narrower configuration guarantee.

For the current Debug defaults, run the safe suites with:

```powershell
pwsh -NoProfile -File scripts/test.ps1
pwsh -NoProfile -File scripts/test.ps1 -Profile SqlServer
```

The SQL Server profile provisions its own disposable LocalDB database and never reads application connection settings. Fast includes temporary SQLite fixtures. Preserve any additional project constants when selecting the SQLite variant. SQLite evidence does not prove other providers' SQL, locking, precision, mapping, or deployment behavior.

### SQLite provider
SQLite is optional and intended for embedded single-node deployments or disposable provider-neutral local/integration tests. It is the preferred database for parallel worktree isolation when the task does not depend on SQL Server-specific SQL, types, locking, or deployment behavior. SQL Server is the production-primary provider.

To enable SQLite:

1. Define `isSQLite` in `osafw-app/osafw-app.csproj` or pass `-p:DefineConstants=isSQLite` when building.
2. The project file includes the `Microsoft.Data.Sqlite` package automatically when `isSQLite` is defined.
3. Configure `appSettings.db.main` in the applicable `appsettings*.json` file:

```json
{
  "appSettings": {
    "db": {
      "main": {
        "connection_string": "Data Source=App_Data/db/osafw.sqlite;Mode=ReadWriteCreate;Foreign Keys=True;Default Timeout=30;Pooling=True;",
        "type": "SQLite",
        "timezone": "UTC"
      }
    }
  }
}
```

4. Initialize with the scripts from `osafw-app/App_Data/sql/sqlite/` in this order: `fwdatabase.sql`, `database.sql`, `settings.sql`, `lookups.sql`, `views.sql`, then optional `roles.sql` and `demo.sql`.

When the app is compiled with `isSQLite` and `type` is `SQLite`, `FwSessionCache` stores sessions in the SQLite `fwsessions` table and data-protection keys use `fwkeys` through the normal `FwKeysXmlRepository`. For multi-node deployments, use SQL Server or another verified distributed provider/cache instead of SQLite.

Data Protection key XML stored in `fwkeys` is protected with Windows DPAPI before it is written to the database. The current durable Settings protection contract requires Windows DPAPI. Session-cookie keys tolerate unavailable database storage during initial development setup; Settings credential protection requires persistence. No plaintext-key opt-in is shipped.

### Provider status, fresh schemas, and updates

SQL Server is the production-primary provider and owns the primary schema/update history under `osafw-app/App_Data/sql/`. SQLite is the verified optional provider for embedded single-node deployments and disposable provider-neutral tests; it has matching fresh-install scripts and compile-gated integration tests under `osafw-app/App_Data/sql/sqlite/`.

The MySQL compile/runtime adapter is available, but the bundled MySQL fresh-install schema is not at parity with the SQL Server/SQLite core schema. Do not treat `osafw-app/App_Data/sql/mysql/fwdatabase.sql` and `lookups.sql` as a turnkey new-database setup until their required framework-table parity has been verified or repaired for the target deployment.

Fresh schema files are destructive initialization inputs, not upgrade scripts: the `fwdatabase.sql` variants drop and recreate framework tables. Use them only for a new or disposable database. Existing deployments use additive scripts through `FwUpdates`:

- SQL Server scans `osafw-app/App_Data/sql/updates/`.
- SQLite scans only `osafw-app/App_Data/sql/sqlite/updates/` and does not replay SQL Server updates.
- MySQL scans the SQL Server/root update folder first, then `osafw-app/App_Data/sql/mysql/updates/`; a same-named MySQL file overrides the root file.

When a schema change applies to a provider, update its fresh-install schema and add the provider-appropriate additive script. Verify the exact runtime/provider path rather than assuming SQL syntax or schema parity. A bare `dotnet test` run omits SQLite-only tests. The repository test runner's default Fast profile includes them. For a focused Fast run:

```powershell
pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~SQLiteFwTests'
```

Use `-p:EnableSqliteTests=true` when running the test project directly.

## API summary

### Optional
- `connect()` – open connection manually
- `disconnect()` – close current connection
- `begin()` / `commit()` / `rollback()` – manage transactions

### Parameterised helpers
- `value(table, where[, field[, order]])`
- `row(table, where[, order])`
- `array(table, where[, order[, fields[, offset[, limit]]]])`
- `col(table, where, field[, order])`
- `insert(table, data)`
- `update(table, data, where)`
- `updateOrInsert(table, data, where)`
- `del(table, where)`

### Raw SQL
- `query(sql, params)`
- `exec(sql, params)` / `updatep(sql, params)`
- `valuep(sql, params)`
- `rowp(sql, params)`
- `arrayp(sql, params)`
- `colp(sql, params)`

### Helpers
- `qid(str)` / `q(str[, len])` / `qq(str)`
- `qi(obj)` / `qf(obj)` / `qdec(obj)` / `qd(obj)`
- `insql(list)` / `insqli(list)`
- `limit(sql, n[, offset])`
- `sqlNOW()` / `Now()` and constant `DB.NOW`
- `sqlTextExpr(expr)` / `sqlNumberExpr(expr)` / `sqlDateExpr(expr)` / `sqlConcat(...)`
- `left(str, len)`

### Where helpers
- `opEQ(value)` / `opNOT(value)`
- `opLE(value)` / `opLT(value)` / `opGE(value)` / `opGT(value)`
- `opIN(params)` / `opNOTIN(params)`
- `opBETWEEN(from,to)`
- `opLIKE(value)` / `opNOTLIKE(value)`
- `opISNULL()` / `opISNOTNULL()`

### DB structure information
- `tables()`
- `views()`
- `tableSchemaFull(table)`
- `schemaField(table, field)`
- `listForeignKeys([table])`

`loadTableSchemaFull(table)` and `tableSchemaFull(table)` expose provider-normalized `is_computed` metadata for SQL Server computed columns, SQLite stored/virtual generated columns, and MySQL generated columns. The value is `1` for a computed/generated column and `0` otherwise. MySQL schema discovery selects the active database inside the query, so cold connections work, and reads `COLUMN_TYPE` to preserve unsigned-bigint metadata for typed generation. Full schema rows also include an optional neutral `comments` value: SQL Server reads `MS_Description`, MySQL reads the column comment, OLE reads the provider description, and SQLite returns an empty value because SQLite has no native column-comment catalog.

SQL Server accepts either `table` or `schema.table` metadata names. Qualified names select that exact schema; unqualified names follow SQL Server object resolution and do not merge same-named tables from other schemas. OLE metadata opens its configured connection on a cold schema-cache miss, while a warm full-schema cache hit remains connection-free.

The bundled `demos` schema provides a provider-specific example: editable `icode` and `iname` columns produce the computed `display_name` value `CODE — Title`.

### Typed operations

Use `row<T>` or `rowp<T>` for a single object and `array<T>` or `arrayp<T>` for a `List<T>`. A typed single-row lookup returns `null` when no row matches. For a column whose name differs from the property, use `DBName`.

```csharp
public class CategoryLabel
{
    [DBName("iname")]
    public string Name { get; set; } = "";
}
```

With the variables from [Getting started](#getting-started), use the same mapping for a typed query or a dictionary conversion.

```csharp
CategoryLabel? first = db.row<CategoryLabel>(table, active, "id");
List<CategoryLabel> page = db.array<CategoryLabel>(table, active, "id", limit: 10);
CategoryLabel label = DB.h("iname", "Manuals").to<CategoryLabel>();
```

`insert<T>` and `update<T>` take the mapped readable members of the object. Use a narrow type containing only writable columns. For instance, `users.iname` is computed from `fname` and `lname` in the [SQL Server schema](../osafw-app/App_Data/sql/fwdatabase.sql). Leave computed and identity columns out of write data.

The same `CategoryLabel` type can write `att_categories.iname`. Try this in a disposable database. The generated ID stays separate from the values being updated.

```csharp
var category = new CategoryLabel { Name = "Catalog" };
int categoryId = db.insert(table, category);
category.Name = "New catalog";
var categoryKey = DB.h("id", categoryId);
db.update(table, category, categoryKey);
db.del(table, categoryKey);
```

## Usage examples

### Basic CRUD

Use a disposable database with the `att_categories` table for the write examples. They bypass model-level checks. Keep authorization, validation and audit handling in the normal [model and controller flow](crud.md).

```csharp
int id = db.insert(table, DB.h("iname", "Manuals"));
var byId = DB.h("id", id);
DBRow saved = db.row(table, byId);
string name = db.value(table, byId, "iname").toStr();

db.update(table, DB.h("iname", "Guides", "upd_time", DB.NOW), byId);
List<string> names = db.col(table, active, "iname", "iname, id");
db.del(table, byId);
```

Always scope writes to the authorized rows. An empty `del` predicate deletes every row. `updateOrInsert(table, fields, where)` accepts dictionaries. It tries the update first, then inserts **only the fields** when the update affects zero rows. Include required insert values in `fields`. The return value is the update count, even after an insert. The two statements do not provide an atomic upsert.

For example, in an empty test table, this creates a category with code `manuals` on the first call. The second call updates the priority. Only use a lookup key that identifies a single row in your data.

```csharp
var byCode = DB.h("icode", "manuals");
var fields = DB.h("icode", "manuals", "iname", "Manuals", "prio", 1);
int updated = db.updateOrInsert(table, fields, byCode);
fields["prio"] = 2;
int updatedAgain = db.updateOrInsert(table, fields, byCode);
```

For `array` and `array<T>`, `limit: -1` means unlimited. A positive `offset` requires a nonnegative limit and explicit order. Use a unique tie-breaker for stable paging.

```csharp
DBList secondPage = db.array(table, active, "iname, id", offset: 10, limit: 10);
```

### Using raw SQL

Use a model's `qTable()` for its identifier. Bind values through `DB.h`. For a read use `valuep` for one value, `rowp` for one row, `colp` for one column or `arrayp` for a row list.

```csharp
DBList labels = db.arrayp($@"
    select id, iname
    from {categories.qTable()}
    where status = @status
    order by iname, id",
    active);
```

The result shape determines which reader to use. This example keeps the SQL fixed and binds the category name. An absent row yields an empty `DBRow`, while a scalar query with no matching row yields `null`.

```csharp
string lookupSql = $@"
    select iname
    from {categories.qTable()}
    where iname = @iname
    order by id";
var argsByName = DB.h("iname", "Guide A");
string firstName = db.valuep(lookupSql, argsByName).toStr();
DBRow firstRow = db.rowp(lookupSql, argsByName);
List<string> allNames = db.colp(lookupSql, argsByName);
```

To process rows individually, close the reader even when the loop exits early.

```csharp
var reader = db.query(lookupSql, argsByName);
try
{
    while (reader.Read())
        Console.WriteLine(reader["iname"]);
}
finally
{
    db.closeQuery(reader);
}
```

To execute a parameterized update, use `exec` or its `updatep` wrapper. This example creates its own temporary category in the disposable database.

```csharp
int draftId = db.insert(table, DB.h("iname", "Draft category"));
int changed = db.updatep($@"
    update {categories.qTable()}
    set prio = @priority
    where id = @id",
    DB.h("priority", 1, "id", draftId));
db.del(table, DB.h("id", draftId));
```

### SQL readability

Keep embedded SQL indented beneath the C# call, with each clause and each condition on its own line. Split parenthesized AND/OR alternatives across lines as well. Use SQL parameters for values, including existing model constants; do not repeat numeric access levels or input-type codes in runtime SQL. Use the owning model's `qTable()` for its table identifier rather than repeating the table name. Literal defaults in schema/seed files are separate from C# query parameters.

```csharp
var settings = fw.model<Settings>();
var groups = db.arrayp($@"
    select icat
    from {settings.qTable()}
    where access_level <= @access_level
        and (
            @access_level >= @site_admin
            or input <> @credential
        )
    group by icat
    order by icat",
    DB.h(
        "access_level", fw.userAccessLevel,
        "site_admin", Users.ACL_SITEADMIN,
        "credential", Settings.INPUT_CREDENTIAL));
```

### Executing SQL scripts
`execMultipleSQL(sql)` runs trusted framework scripts such as files under `App_Data/sql/updates`. For SQL Server, line-only `GO` is the explicit batch separator. SQL Server batches containing variables or control-flow statements are kept intact so `DECLARE`, `IF`, `BEGIN`/`END`, and related statements keep their scope. Simple SQL Server batches without scoped T-SQL can still use semicolon-newline separators for compatibility. For other database types, scripts are split on simple semicolon or `GO` boundaries, so keep those scripts straightforward.

Use `GO` on its own line when SQL Server requires a separate batch, such as for `CREATE VIEW`, stored procedures, triggers, or other statements that must be first in a batch. `GO`-delimited view, procedure, function, and trigger bodies are preserved as one command. Keep update scripts straightforward; this helper is a practical script splitter, not a full SQL parser.

### Transactions

Keep all statements on the same `DB` instance. Call `rollback()` on failure and propagate the error.

```csharp
db.begin();
try
{
    int createdId = db.insert(table, DB.h("iname", "Draft"));
    db.update(table, DB.h("prio", createdId), DB.h("id", createdId));
    db.commit();
}
catch
{
    db.rollback();
    throw;
}
```

### Helper functions

- `qid` quotes identifiers for the selected provider. Only use trusted column names and ordering expressions. Keep values in parameters.
- `sqlConcat`, `sqlTextExpr`, `sqlNumberExpr` and `sqlDateExpr` build provider-specific SQL expressions. `sqlNOW()` returns a SQL expression, while `Now()` reads the database clock.
- Use `opIN` and `opNOTIN` for value lists in helper-built filters. `insql` and `insqli` produce SQL text.

These examples show the strings you can inspect in a debugger. For application input, use parameters even when a quoting helper is available.

```csharp
string quoted = db.qid("iname");                  // [iname] on SQL Server
string literal = db.q("O'Reilly");                // 'O''Reilly'
string escaped = db.qq("O'Reilly");               // O''Reilly
int number = db.qi("123");                        // 123
string letters = db.insql(new[] { "a", "b" });     // IN ('a', 'b')
string ids = db.insqli(new[] { 1, 2, 3 });         // IN (1, 2, 3)
string fullName = db.sqlConcat("fname", db.q(" "), "lname");
string day = db.sqlDateExpr("add_time");
string firstTen = db.limit(lookupSql, 10);
string nextTen = db.limit(lookupSql, 10, 10);     // SQL Server or SQLite
DateTime dbTime = db.Now();
```

When passing an offset to `limit()`, include an `ORDER BY` in the SQL. SQL Server requires it syntactically, and all providers need it for stable paging. Direct `limit()` offset paging is not supported for TOP-only providers such as Access/OLE; use `array()` or `selectRaw()` there so the framework can over-fetch and trim the requested page.

### Date, UTC, and datetimeoffset values
`DB` applies the framework datetime contract automatically for helper-built reads and writes:

- SQL `date` stays date-only.
- SQL `datetime`/`datetime2` is converted between the configured DB timezone and internal UTC.
- SQL Server helper-built queries and writes bind `datetime2` columns with full precision, including equality predicates. Legacy `datetime` columns and raw SQL parameters retain their existing binding behavior.
- Fields ending in `_utc` skip DB timezone conversion and are treated as UTC instants.
- SQL Server `datetimeoffset` and SQLite fields declared as `DATETIMEOFFSET` are treated as instants. Dictionary rows/scalars normalize output to UTC-compatible values; typed DTO properties can be `DateTimeOffset`.
- `DB.NOW` is field-aware in helper-built SQL: normal datetime fields use DB-local current time, `_utc` fields use current UTC time, and SQL Server `datetimeoffset` fields use an offset-aware current time.

The [demo schema](../osafw-app/App_Data/sql/demo.sql) includes all three datetime shapes. Given a disposable demo record with ID `demoId`, the helper looks up column metadata for each field.

```csharp
var demos = fw.model<Demos>();
var instant = DateTime.UtcNow;
db.update(demos.table_name, DB.h(
    "fdatetime", instant,
    "fdatetime_utc", instant,
    "fdatetime_offset", new DateTimeOffset(instant)),
    DB.h("id", demoId));
```

For raw SQL, `DB` cannot reliably infer the target column. To preserve UTC, use a parameter name ending in `_utc` or bind a `DateTimeOffset`. See [date and time conventions](datetime.md).

```csharp
db.exec($@"
    update {demos.qTable()}
    set fdatetime_utc = @fdatetime_utc
    where id = @id",
    DB.h("fdatetime_utc", instant, "id", demoId));
```

### Where helpers in queries

Filters in the same dictionary combine with `AND`. Use `opISNULL()` to test a database null and include the wildcard characters in a `LIKE` pattern.

```csharp
var filters = DB.h(
    "status", db.opNOT(FwModel.STATUS_DELETED),
    "prio", db.opBETWEEN(1, 10),
    "iname", db.opLIKE("Guide%"),
    "idesc", db.opISNULL());
DBList matches = db.array(table, filters, "prio, id");
DBList selected = db.array(table, DB.h("id", db.opIN(1, 2)));
```

The first query is equivalent to the following SQL, omitting provider-specific identifier quotes. The two bounds are inclusive.

```sql
SELECT * FROM att_categories
WHERE status <> @status
    AND prio BETWEEN @prio_1 AND @prio_2
    AND iname LIKE @iname
    AND idesc IS NULL
ORDER BY prio, id
```

The second uses `WHERE id IN (@id_1, @id_2)`. See the individual `op` methods in [DB.cs](../osafw-app/App_Code/fw/DB.cs) for the other C# and SQL pairs. To inspect a filter without running the SELECT, use `var predicate = db.prepareParams(table, filters);` and inspect `predicate.sql` and `predicate.@params`. This can still open a connection to read column metadata.

### Inspecting schema

```csharp
var tables = db.tables();
var views = db.views();
FwDict schema = db.tableSchemaFull("users");
DBList fkeys = db.listForeignKeys("demos");
foreach (DBRow key in fkeys)
    Console.WriteLine($"{key["column"]} -> {key["pk_table"]}.{key["pk_column"]}");
```

For dictionary and typed model examples, see [CRUD workflows](crud.md).

### Attachment lookup helpers

`Att.listByCategory(categoryCode, item_id: null, is_image: -1)` reads active attachments in an existing category. An omitted/null item filter means all item IDs; explicitly passing zero selects item zero. Unknown categories return an empty list. `Att.listAllByEntity(entityCode, is_image: -1)` explicitly reads across all items of an existing entity. Neither helper creates entity metadata. Both authorize every attachment through `checkAccess` before returning; if one parent is denied, the whole lookup fails. These helpers are for bounded result sets, not paginated attachment browsing.

`AttLinks.listByAtt(attachmentId)` first authorizes the attachment, then reads active links and authorizes every linked parent record. It returns no partial result on denied/missing parent access. Existing `listByEntity` and `listByEntityCategory` keep their exact zero/default filters; use `listByEntity` to read all categories for one item. URL creation and file delivery retain their existing access rules.

### Nullable conversion and shared Row fields

The string overloads of `toDate`, `toDateOrNull`, `toDecimal`, `toDouble`, `toFloat`, `toInt` and `toLong` accept `string?`. Null and whitespace retain their existing fallback result; parsing rules have not changed.

In the attachment, attachment-category, demo-dictionary and role-related Row classes, optional `idesc` fields use `string?` and nullable audit user IDs use `int?` to match the schema. New rows retain their previous empty-description and zero-user defaults. Database NULL is preserved during materialization. Callers that require an integer can use `GetValueOrDefault()`; handle a missing description before dereferencing it. Required names, IDs and timestamps keep their existing declarations, and `Att.Row.fsize` remains `long`.
