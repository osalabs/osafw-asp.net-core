# CRUD workflows with `FwModel`

Use `FwDict` for flexible rows or narrow changes and `FwModel<TRow>` for typed properties. The examples below show alternative definitions of an illustrative `Contacts` model. See [naming conventions](naming.md) for helper names.

## Controller saves

Start with the inherited `FwDict? SaveAction(int id = 0)` in [FwDynamicController](../osafw-app/App_Code/fw/FwDynamicController.cs) or [FwVueController](../osafw-app/App_Code/fw/FwVueController.cs). Adding an editable main-row field normally means updating the form configuration, `save_fields` and any validation. Preserve this sequence when extending the flow.

1. The action checks read-only access and loads an existing row with `modelOneOrFail`. Enforce row and parent authorization in the appropriate access or model hook. An existence check alone cannot establish permission. With `refresh=1` alone, classic forms redisplay without saving. Vue rejects refresh requests.
2. `prepareSaveFields(id, reqh("item"))` removes fields marked `is_edit_readonly` on edits before validation, calls `Validate` and `validateCheckResult`, filters by `save_fields`, handles checkbox defaults with PATCH semantics and removes protected values again. See [form issues](dynamic.md#form-issues). If overriding this hook to add a server-derived value, call base first and validate any added value separately.
3. `modelAddOrUpdate` runs dynamic field processing around the [base controller](../osafw-app/App_Code/fw/FwController.cs) write. The base converts [user input](datetime.md#converting-user-input-for-saving) once before calling the model. The helper returns the ID. With both `refresh=1` and `refresh_save=1`, a classic form validates and saves, then routes to ShowForm and returns `null`. Ordinary saves return the `afterSave` response, including Vue subtable metadata when applicable.

For a custom mutating action, call `enforcePost()` before side effects, preserve applicable read-only checks and authorize both the existing target and proposed bindings. Allowlist fields and validate before persistence. Mapping a raw request to a DTO does not restrict which properties a caller can change. Direct model writes require storage-ready data.

## Testing model behavior

Models initialized through `fw.model<T>()`, `fw.model(Type)`, or `FwModel.init(fw)` resolve their DB through that FW: the main `fw.db` or the model's named `db_config`. Use the [explicit DB factory and configuration scope](db.md#database-lifetime-and-explicit-dependencies) to run unchanged model flows with disposable SQLite or a strict fake. Model lookup caching is unchanged; no reflection into private caches is needed. Keep model behavior/data fixtures in the test project. The existing internal model-registration helper remains available when the collaborator itself must be replaced.

## FwDict workflow

### Why use FwDict?
FwDict-based models are quick to scaffold and easy to extend.
A row is simply a set of key/value pairs, making it trivial to add optional fields, merge dynamic metadata, or echo submitted data back to templates without defining dedicated classes.

### Model setup
```csharp
public class Contacts : FwModel
{
    public Contacts()
    {
        table_name = "contacts";
        field_id = "id";
        field_iname = "iname";
        field_status = "status";
    }
}
```

### Reading data
```csharp
var contacts = fw.model<Contacts>();

DBRow row = contacts.one(5);                     // load a single record
DBList active = contacts.list(new[] { FwModel.STATUS_ACTIVE });
DBList filtered = contacts.listByWhere(new FwDict // custom where expression
{
    ["status"] = 0,
    ["id"] = fw.db.opGT(0),
});
DBList page = contacts.listByWhere(new FwDict { ["status"] = 0 }, offset: 20, limit: 10, orderby: "id");
// one() returns an empty row for missing or nonpositive IDs.
```

`listByWhere()` accepts `offset, limit` paging arguments and passes them through to `DB.array()`. Use an explicit `orderby` when paging so the returned slice is stable.

### Writing data
```csharp
var contacts = fw.model<Contacts>();

var fresh = new FwDict
{
    ["iname"] = "Alice",
    ["status"] = FwModel.STATUS_ACTIVE,
};
int id = contacts.add(fresh);                    // insert

var changes = new FwDict
{
    ["iname"] = "Alice Johnson",
};
contacts.update(id, changes);                    // update

contacts.delete(id);                             // soft delete (uses field_status)
// For a permanent delete instead, use contacts.delete(id, true).
```

> `DB.h()` remains a handy helper when you only need one or two keys, but `new FwDict { ... }` keeps examples explicit.

Audit change detection compares full timestamps for submitted `DateTime`/`DateTimeOffset` values and colon-bearing timestamp text, normalizing Local/offset values to UTC. Date-only form strings and unspecified-midnight `DateTime` values retain calendar-date comparison, including against a stored timestamp. An unspecified timestamp is compared as its stored clock value. Database dictionary rows currently expose timestamps to second precision; fractional input may therefore be conservatively logged as changed.

Models that need a conditional administrative update can call the protected `update(id, item, conditions)` overload. The conditions are combined with the model's ID predicate in one database update. It retains the normal audit fields, activity logging and cache invalidation, and returns `false` if no row matches. Existing public `update(id, item)` overrides remain unchanged; use the protected overload from the model method that owns the conditional operation. Quiet worker bookkeeping can continue to use `DB.update` with explicit cache invalidation.

## Typed workflow

### When to choose DTOs?
Typed rows shine when you prefer compile-time checks, IDE navigation, and consistent naming across controllers, models, and templates.
They are ideal once your schema stabilises or when business logic benefits from strongly typed properties.

### Model setup
```csharp
public class Contacts : FwModel<Contacts.Row>
{
    public class Row
    {
        public int id { get; set; }

        [DBName("iname")]
        public string title { get; set; } = "";

        public int status { get; set; }
    }

    public Contacts()
    {
        table_name = "contacts";
        field_id = "id";
        field_iname = "iname";
        field_status = "status";
    }
}
```

### Reading data
```csharp
var contacts = fw.model<Contacts>();

Contacts.Row? row = contacts.oneT(5);                   // null if missing
Contacts.Row? byCode = contacts.oneTByIcode("demo");   // null if missing
List<Contacts.Row> active = contacts.listT(new[] { FwModel.STATUS_ACTIVE });           // list with typed rows
List<Contacts.Row> page = contacts.listTByWhere(offset: 20, limit: 10, orderby: "id");
Contacts.Row required = contacts.oneTOrFail(5);         // throws if missing
```

Typed lookups reuse request-cache snapshots and return detached copies; editing a returned DTO does not change the cached row. Standard model writes invalidate both typed and dictionary caches.

Typed single-row methods use `null` for "not found" because a default DTO can look like a real record with `0` and empty-string values. Use `oneTOrFail` when the route or workflow requires the record to exist.

### Writing data
```csharp
var contacts = fw.model<Contacts>();

var dto = new Contacts.Row
{
    // add() populates id on success
    title = "Alice",                              // maps to iname
    status = FwModel.STATUS_ACTIVE,
};
int id = contacts.add(dto);                          // insert DTO
int generatedId = dto.id;                         // add() populates the identity

var existing = contacts.oneTOrFail(id);              // load current values
existing.title = "Alice Johnson";
contacts.update(id, existing);                       // update DTO

contacts.delete(id);                                 // soft delete (status=127)
```

[Typed insert](../osafw-app/App_Code/fw/FwModel.Generic.cs) writes the generated ID and, when configured and logged in, the creator ID to matching writable DTO properties. Omit database-default columns such as `add_time` from the write DTO. A readable `DateTime` property initialized to its default can send year 1 and override the database default. Read the inserted row with `one(id)` when you need the stored timestamp. Typed updates send the prepared DTO fields, including unchanged properties. Prefer the dictionary overload for a narrow patch to avoid writing stale values.

## Working across both flows

Use `FwExtensions` to map a validated payload or convert query results.

```csharp
var contacts = fw.model<Contacts>();
FwDict item = new() { ["iname"] = "Alice" }; // already filtered and validated
Contacts.Row dto = item.to<Contacts.Row>(); // FwDict -> DTO

FwDict payload = dto.toFwDict();      // DTO -> FwDict
DBList rows = contacts.list();              // untyped query
List<Contacts.Row> typed = rows.toList<Contacts.Row>();
```

## Resolving models from runtime types

When configuration or reflection supplies a model `Type`, use the runtime overload instead of constructing the model directly:

```csharp
Type modelType = typeof(Contacts);
FwModel model = fw.model(modelType);
```

The type must be a closed, non-abstract `FwModel` type with a public parameterless constructor. The overload initializes the model through the current `FW` instance and shares the same per-instance cache used by `fw.model<T>()` and class-name lookups.

## Administrative attachment and autocomplete permissions

`AdminAttController.checkAccess` checks the existing parent before the framework dispatches an action, including bulk selections. Saving also checks the proposed parent after input conversion. `Att.checkAccess(FwDict, string)` shares the parent policy with file-serving checks while allowing administrators to manage inactive rows; the id overload still requires an active attachment. Both use the overridable `isParentAccessAllowed` hook. Copied-app parent models must authorize `view`, `edit`, and `delete` as appropriate. Read-only users cannot save attachment metadata or administer user credentials.

Autocomplete queries apply the model's protected `autocompleteWhere(FwDict parameters)` predicate before ordering and limiting. User Views and Filters include owned or system rows; User Lists include only owned rows. Models with other ownership rules should override this hook rather than filter an already limited result.

## My List links after permanent deletion

Standard Admin, Dynamic and inherited Vue single/bulk deletion remove My List links only after confirming the target record is physically absent. Links are scoped by the controller's `base_url` entity key across list owners; soft-deleted records retain their links for restoration. Custom guarded deletion actions should call `cleanupDeletedUserListItem(id)` after a successful delete. Direct model/database deletion has no controller entity context and must explicitly arrange list cleanup if applicable; no route aliases are inferred.
