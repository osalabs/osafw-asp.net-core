# Per-user Date/Time and Timezone Support

- Each database connection resolves its own timezone. Configure it under `appSettings.db.<name>.timezone` or omit it and let `DB` autodetect (cached per connection string, falls back to `UTC`).
- `DB` converts SQL `datetime` values from the database timezone to UTC on read and from UTC to the database timezone on write.
- Field names ending in `_utc` are treated as already-UTC instants. `DB` does not apply database timezone conversion to those fields on read or helper-built writes.
- SQL Server `datetimeoffset` values are treated as instants. Untyped rows and scalar reads expose them as UTC-compatible `DateTime`/SQL strings; typed DTO reads may use `DateTimeOffset` to keep the stored offset.
- SQLite stores date/time values through `Microsoft.Data.Sqlite` as SQLite-compatible values. Use declared column types (`DATE`, `DATETIME`, `DATETIMEOFFSET`) so `DB` can apply the same date-only, datetime, and offset-aware rules. Configure SQLite databases with `timezone = "UTC"` unless you have a deliberate single-node DB timezone policy.
- SQL `date` values stay date-only. They are kept as calendar values and are not shifted through timezone conversion.
- Database values are read in SQL formats:
  - Date: `YYYY-MM-DD`
  - Datetime: `YYYY-MM-DD HH:mm:ss`
- On output, real datetimes can be converted to the user's timezone and formatted with the user's date/time formats. Date-only values keep the same calendar day for every user.

## Global defaults

`FwConfig` supplies DB-independent defaults for anonymous users and users without a profile override: English, MDY dates, 12-hour time, and UTC. Applications customize policy in the pure `FwHooks.configure(FwDict)` hook; the shipped application changes the default timezone to `Central Standard Time`. These values are available during startup and offline commands, before any Settings table can be read.

The resolved values remain available through `fw.config("date_format")`, `fw.config("time_format")`, and `fw.config("timezone")` and are copied into `fw.G`. Do not put these application defaults in `appsettings.json`; reserve that file for deployment/bootstrap values. Per-database `appSettings.db.<name>.timezone` remains a deployment setting because it describes how that database stores datetimes.

## Per-user overrides
On each request FW pulls user-specific settings from session, if present:
- `Session("date_format")`
- `Session("time_format")`
- `Session("timezone")`

Accessors:
- `FW.userDateFormat`
- `FW.userTimeFormat`
- `FW.userTimezone`

Set these session keys at login or on profile save to personalize formatting and conversions for a user.

## Constants and formats
DateUtils exposes constants and helpers:
- Formats
  - `DateUtils.DATE_FORMAT_MDY` = 0 -> `M/d/yyyy`
  - `DateUtils.DATE_FORMAT_DMY` = 10 -> `d/M/yyyy`
  - `DateUtils.TIME_FORMAT_12` = 0 -> `h:mm tt`
  - `DateUtils.TIME_FORMAT_24` = 10 -> `H:mm`
- Timezone
  - `DateUtils.TZ_UTC` = `"UTC"`
- Mapping helpers
  - `DateUtils.mapDateFormat(int)`
  - `DateUtils.mapTimeFormat(int)`
  - `DateUtils.mapTimeWithSecondsFormat(int)`

- `FW.formatUserDateTime(dbValue)` - takes a UTC `DateTime` (or SQL string) and returns a user-formatted string. Real datetimes are converted from UTC to the user's timezone; date-only values stay on the original calendar day.
- ParsePage templates are preconfigured from FW:
  - `DateFormat` = `mapDateFormat(userDateFormat)`
  - `DateFormatShort` = `DateFormat + " " + mapTimeFormat(userTimeFormat)`
  - `DateFormatLong` = `DateFormat + " " + mapTimeWithSecondsFormat(userTimeFormat)`
  - InputTimezone defaults to `UTC`
  - OutputTimezone = `fw.userTimezone`

## Date-only rendering rule
The framework treats these inputs as calendar dates, not instants in time:
- SQL `date` values such as `2026-04-13`
- User-formatted date-only strings that match the current user date format
- `DateTime` values that intentionally represent a date-only value (`DateTimeKind.Unspecified` at midnight)

Those values render without timezone shifting in both `FW.formatUserDateTime(...)` and ParsePage `<~tag date>`.

Real datetimes still follow the normal timezone pipeline:
- DB read: database timezone -> UTC
- Display: UTC -> `fw.userTimezone`
- Save from UI: `fw.userTimezone` -> UTC

UTC and offset-bearing instants use the explicit instant pipeline:
- `_utc` `datetime`/`datetime2`: stored and read as UTC with no database timezone shift.
- `datetimeoffset`: stored as an offset-aware instant; untyped framework output normalizes to UTC, while typed DTOs can preserve `DateTimeOffset`. SQLite uses declared `DATETIMEOFFSET` columns for the same framework contract.

## Converting user input for saving
The [standard controller save](crud.md#controller-saves) calls `FwModel.convertUserInput(item)` inside `FwController.modelAddOrUpdate`. Convert human-entered values once. Direct dictionary `add` and `update` calls bypass this step, so supply storage-ready values or convert the validated input first.
- `date` fields -> `YYYY-MM-DD` via `DateUtils.Str2SQL(str, fw.userDateFormat)`
- `datetime` fields -> parsed with the user's formats, converted from `fw.userTimezone` to UTC, and passed to DB as UTC `DateTime` values.
- `datetimeoffset` fields -> parsed like `datetime`, then passed as UTC `DateTimeOffset` values.
- `datetime_local` Dynamic/Vue controls submit browser-native `YYYY-MM-DDTHH:mm`; the backend treats that as a user-local datetime and uses the same UTC save pipeline.
- Dynamic form fields with type `date`, `date_popup`, or `date_combo` are normalized to SQL `YYYY-MM-DD` on save even if the backing DB column is `datetime`, so semantically date-only fields do not pick up per-user timezone shifts later.
- Vue edit and quick-edit date combos keep unfinished dates local. Autosave keeps the existing date until you choose a valid replacement or deliberately clear an optional date.

Notes:
- If a value is already a `DateTime` (UTC) or `DB.NOW`, form conversion leaves it alone; DB helpers resolve `DB.NOW` with field metadata so `_utc` fields use current UTC time.
- If a value is already a `DateTimeOffset`, offset-aware fields accept it directly; `_utc` fields normalize it to a UTC offset.
- If the string is already in SQL datetime format, it is parsed as UTC and passed through.
- If the string is browser `datetime-local` format, it is parsed as a user-local wall time.
- Raw SQL cannot infer target field names. For raw `query`/`exec` calls, name UTC datetime parameters with an `_utc` suffix or pass `DateTimeOffset` when no DB timezone conversion should be applied.

## Timezone conversion utilities
- Resolved DB timezone is cached per connection (configured or autodetected).
- `DateUtils.convertTimezone(DateTime dt, string from_tz, string to_tz)` - low-level helper reused by models.

- Show a timestamp from DB:
  - C#: `ps["created_on"] = fw.formatUserDateTime(row["created_on"]);`
- Show a date-only value from DB or UI:
  - C#: `ps["due_date"] = fw.formatUserDateTime(row["due_date"]);`
  - Result stays on the same day for every user when `row["due_date"]` is a SQL `date` or other date-only value.
- Accept a date from a form and save:
  - Controller builds `item` from request, Model calls `convertUserInput(item)` to normalize and convert to UTC, then `add/update`.

## Choosing the user's timezone
Timezones must match Windows time zone IDs (used by `TimeZoneInfo.FindSystemTimeZoneById`). Examples: `"UTC"`, `"Pacific Standard Time"`, `"Europe/Berlin"`.

In `/My/Settings`, `auto` stores an empty `users.timezone` preference and uses the browser-detected timezone for the active session. New users default to this empty auto preference. `UTC` is a separate explicit option for users who want the UI to stay in UTC regardless of browser auto-detect results.

If an invalid timezone is supplied, `DateUtils.convertTimezone` logs the issue and returns the original `DateTime`.

- Set application defaults in `FwHooks.configure(FwDict)` and keep optional per-DB `timezone` overrides in `appsettings.json`.
- Set session values to emulate a user preference and verify formatting on pages and API responses.

## Related source
- FW accessors and initialization: `osafw-app/App_Code/fw/FW.cs`
- Input conversion: `osafw-app/App_Code/fw/FwModel.cs` - `convertUserInput`
- Dynamic save normalization: `osafw-app/App_Code/fw/FwDynamicController.cs`
- Date helpers and constants: `osafw-app/App_Code/fw/DateUtils.cs`
