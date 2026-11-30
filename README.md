# ASP.NET Core C# web framework optimized for building Business Applications

Created as simplified and lightweight alternative to other ASP.NET frameworks like ASP.NET MVC

![image](https://user-images.githubusercontent.com/1141095/75820467-0200b380-5d62-11ea-9340-e0942b460eb1.png)

## Features
- simple and straightforward in development and maintenance
- MVC-like
  - code, data, templates are split
  - code consists of: controllers, models, framework core and optional 3rd party libs
- uses [ParsePage template engine](https://github.com/osalabs/parsepage) ([detailed docs](docs/templates.md))
  - data stored by default in SQL Server, with optional SQLite/MySQL providers [using db.net](https://github.com/osalabs/db.net) ([detailed docs](docs/db.md))
- RESTful with some practical enhancements
- flexible CRUD flows with `FwDict`/`FwList` or typed DTOs ([guide](docs/crud.md))
- integrated auth - simple flat access levels auth
- UI based on [Bootstrap 5](http://getbootstrap.com) with minimal custom CSS and themes support - it's easy to customize or apply your own theme (see [README_THEMES](osafw-app/App_Data/README_THEMES))
- use of well-known 3rd party libraries: [jQuery](http://jquery.com), [jQuery Form](https://github.com/malsup/form), jGrowl, markdown libs, etc...
- extensible dashboard panels with charts, table and progress templates ([dashboard.md](docs/dashboard.md))
- dynamic controllers with JSON configuration (`FwDynamicController`) and Vue.js powered UI (`FwVueController`) ([detailed docs](docs/dynamic.md))
- base API controller (`FwApiController`) for building REST APIs
- attachments handling with optional Amazon S3 storage
- auto database updates and environment self-tests (`FwUpdates`, `FwSelfTest`)
- in-memory caching via `FwCache`
- optional Entity Builder for quick scaffolding
- per-user date/time and timezone handling (see "Per-user Date/Time and Timezones" below)

## Demo
http://demo.engineeredit.com/ - this is how it looks in action right after installation before customizations

## Documentation

- [Framework architecture and conventions](docs/architecture.md) - understand the behavior applications inherit and where to add business logic.

- [CRUD workflows with `FwModel`](docs/crud.md) - compare `FwDict`/`FwList` and typed DTO approaches for standard operations.
- [Feature modules](docs/feature_modules.md) - generate or scaffold modules from database tables.

### Development
1. clone this git repository
  - for an application fork, use the [new-application guide](docs/agents/new-application.md) to plan configuration and optional app-scoped cleanup
2. in Visual Studio open `osafw-asp.net-core.sln` (you may "save as" solution with your project name)
3. press Ctrl+F5 to run (or F5 for debugging). Home and https://localhost:PORT/Dev/Configure load before the configured database is available; use the configuration page to see what still needs setup.
4. configure and initialize the development database:
  - create an empty `demo` database (or the name configured by `appsettings.Development.json`)
  - or enable `isSQLite` in `osafw-app/osafw-app.csproj`, set the development `appSettings.db.main.type` to `SQLite`, and use `Data Source=App_Data/db/osafw.sqlite;Mode=ReadWriteCreate;Foreign Keys=True;Default Timeout=30;Pooling=True;`
  - run `dotnet run --project osafw-app -- database-init` from the repository root; the CLI refuses a non-empty database; production initialization is also supported with the target environment selected explicitly
  - retain the generated administrator password; see [configuration and upgrade instructions](docs/deploy.md#runtime-configuration-ownership)
5. review debug log in `/osafw-app/App_Data/logs/main.log`
6. edit or create new controllers and models in `/osafw-app/App_Code/controllers` and `/osafw-app/App_Code/models`
7. modify templates in `/osafw-app/App_Data/template`

### Deployment
All the details can be found in the [Microsoft docs](https://learn.microsoft.com/aspnet/core/host-and-deploy/iis/?view=aspnetcore-10.0)
Short summary how to deploy without VS publish (from clone git repo):
1. on the server - install IIS and .NET Core Hosting Bundle
2. install latest .NET 10 SDK to have `dotnet` CLI
4. create website directory
  - make `git clone` from repo to website directory
  - make `dotnet publish --configuration Release` in the directory
5. create website in IIS with root directory to `/osafw-app/bin/Release/net10.0/publish`
6. set website's app pool to "No managed code" (so pool works like a proxy to app core)
7. before starting the application pool, create the empty database and apply provider-specific SQL files in order:
  - fwdatabase.sql - core fw tables
  - database.sql - your app specific tables
  - lookups.sql - fill lookup tables
  - views.sql - (re-)create views
  - roles.sql (optional, only if RBAC used)
  - settings.sql - framework Site Settings definitions
  - demo.sql (optional, demo tables)
  - for SQLite, use the same file names from `osafw-app/App_Data/sql/sqlite/`
8. start the application pool and open the website; existing databases require the [upgrade procedure](docs/agents/migrations/settings.md) instead of fresh-schema scripts

### Directory structure
```
/osafw-tests         - application tests
/osafw-app           - application
  /App_Code          - all the C# code is here
    /controllers     - your controllers
    /fw              - framework core libs
    /models          - your models
  /App_Data          - non-public directory
    /sql             - initial database.sql script and update sql scripts
    /template        - all the html templates
    /logs/main.log   - application log (ensure to enable write rights to /logs dir for IIS)
  /upload            - upload dir for private files
  /wwwroot           - website public root folder
    /assets          - your web frontend assets
      /css
      /fonts
      /img
      /js
      /lib           - assets built from libman.json
    /upload          - upload dir for public files
    /favicon.ico     - change to your favicon!
    /robots.txt      - default robots.txt (empty)
  /appsettings.json  - deployment/bootstrap configuration: DB, identity, storage and hosting/logging
```

### REST mappings
FW maps URLs to controller actions by convention.

  - `GET /Controller` - list view `IndexAction()`
  - `GET /Controller/ID` - one record view `ShowAction()`
  - `GET /Controller/new` - one record new form `ShowFormAction()`
  - `GET /Controller/ID/edit` - one record edit form `ShowFormAction()`
  - `GET /Controller/ID/delete` - one record delete confirmation form `ShowDeleteAction()`
  - `POST /Controller` - insert new record `SaveAction()`
  - `PUT /Controller` or `PATCH /Controller` - update multiple records `SaveMultiAction()`
  - `POST /Controller/ID`, `PUT /Controller/ID`, or `PATCH /Controller/ID` - update record `SaveAction()`
  - `DELETE /Controller/ID` - delete record `DeleteAction()`
  - `GET/POST /Controller/(Something)[/ID]` - call for arbitrary action from the controller `SomethingAction()`

A `GET /Products` request calls `ProductsController.IndexAction()`. If the action returns page state, ParsePage uses `osafw-app/App_Data/template/products/index/` as its default template directory.

### Request Flow

`FW.run()` initializes the request, dispatches it, and runs the end-of-request hook. Extend the flow through the existing hooks and actions.

- `fw.initRequest()` calls **`FwHooks.initRequest()`** for request-wide setup.
- `fw.dispatch()` resolves the route and calls `fw.callRoute()`, which applies route access checks, initializes the controller, and invokes the action through `fw.callController()`.
  - Use **`SomeController.init()`** for controller-wide setup.
  - Use **`SomeController.SomeAction()`** to coordinate the request and invoke **`SomeModel.someMethod()`** for business rules and data access.
- `fw.endRequest()` calls **`FwHooks.finalizeRequest()`**.

If FW cannot find a controller, it uses `HomeController.NotFoundAction()`. For a missing action, FW checks the controller's `route_default_action` before falling back to a static template.

Custom actions that change state call `enforcePost()` before side effects. See [Framework architecture and conventions](docs/architecture.md#follow-a-request-through-the-framework).

#### Examples

- GET /Admin/Users
  - `FwHooks.initRequest()`
  - `AdminUsersController.init()`
  - `AdminUsersController.IndexAction()`
  - then ParsePage parses templates from `/template/admin/users/index/`

- GET /Admin/Users/123/edit
  - `FwHooks.initRequest()`
  - `AdminUsersController.init()`
  - `AdminUsersController.ShowFormAction(123)`
    - `Users.one(123)`
  - then ParsePage parses templates from `/template/admin/users/showform/`

- POST /Admin/Users/123
  - `FwHooks.initRequest()`
  - `AdminUsersController.init()`
  - `AdminUsersController.SaveAction(123)`
    - `Users.update(123)`
  - `afterSave()` handles the response after the update

- GET /Admin/Users/(Custom)/123?param1=1&param2=ABC - assuming the app defines a `CustomAction`
  - `FwHooks.initRequest()`
  - `AdminUsersController.init()`
  - `AdminUsersController.CustomAction(123)` - here you can get params using `reqi("param1") -> 1` and `reqs("param2") -> "ABC"`
  - then ParsePage parses templates from `/template/admin/users/custom/` unless you redirect somewhere else

- POST /Admin/Users/(Custom)/123 with posted params `param1=1` and `param2=ABC`
  - `FwHooks.initRequest()`
  - `AdminUsersController.init()`
  - `AdminUsersController.CustomAction(123)` - here you can still get params using `reqi("param1") -> 1` and `reqs("param2") -> "ABC"`
  - then ParsePage parses templates from `/template/admin/users/custom/` unless you redirect somewhere else

#### Flow in IndexAction

Frequently asked details about flow for the `IndexAction()` (in controllers inherited from `FwAdminController` and `FwDynamicController`):

1. `initFilter()` - initializes `Me.list_filter` from query string filter params `&f[xxx]=...`, note, filters remembered in session
1. `setListSorting()` - initializes `Me.list_orderby` based on `list_filter("sortby")` and `list_filter("sortdir")`, also uses `Me.list_sortdef` and `Me.list_sortmap` which can be set in controller's `init()` or in `config.json`
1. `setListSearch()` - initializes `Me.list_where` based on `list_filter("s")` and `Me.search_fields`
1. `setListSearchStatus()` - add to `Me.list_where` filtering  by `status` field if such field defined in the controller's model
1. `getListRows()` - query database and save rows to `Me.list_rows` (only current page based on `Me.list_filter("pagenum")` and `Me.list_filter("pagesize")`). Also sets `Me.list_count` to total rows matched by filters and `Me.list_pager` for pagination if there are more than one page. Uses `Me.list_view`, `Me.list_where`, `Me.list_orderby`

You could either override these particular methods or whole `IndexAction()` in your specific controller.

The following controller fields used above can be defined in controller's `init()` or in `config.json`:
- `Me.list_sortdef` - default list sorting in format: "sort_name[ asc|desc]"
- `Me.list_sortmap` - mapping for sort names (from `list_filter["sortby"]`) to actual db fields, `FwDict` `sort_name => db_field_name`
- `Me.search_fields` - search fields, space-separated
- `Me.list_view` - table/view to use in `getListRows()`, if empty model's `table_name` used

### Additional Framework Components

- **FwCache** â€“ simple wrapper around `IMemoryCache` for application and request caching. Accessible in controllers and models via `fw.cache`
- **FwUpdates** â€“ applies SQL scripts from `/osafw-app/App_Data/sql/updates` automatically in development
- **FwSelfTest** â€“ runs configuration and controller tests to verify environment
- **FwActivityLogs** â€“ unified activity and change logging model. Can be used directly or via `fw.logActivity` helper
- **FwApiController** â€“ base class for building authenticated REST APIs
- **Entity Builder** â€“ text based definition to generate SQL and CRUD scaffolding

SQLite `FwUpdates` scripts are loaded from `/osafw-app/App_Data/sql/sqlite/updates`; SQL Server scripts stay in `/osafw-app/App_Data/sql/updates`. MySQL scans the root updates folder plus `/osafw-app/App_Data/sql/mysql/updates`, where same-named MySQL scripts override the root script.

### Per-user Date/Time and Timezones

The framework supports per-user formatting and timezone conversion:
- Defaults come from `appsettings.json` (`appSettings.date_format`, `time_format`, `timezone`)
- For each user can be overridden - see `users` table fields `date_format`, `time_format`, `timezone` (e.g. on login/profile save).
- Rendering in templates uses these values automatically via ParsePage. Inputs are interpreted using the userâ€™s format; output can be converted from database timezone to the userâ€™s timezone.

See the detailed guide with examples and constants in [datetime.md](docs/datetime.md).

### `FwConfig`

Application configuration available via `fw.config([SettingName])`.
Most of the global settings are defined in `appsettings.json` `appSettings` section. But there are several calculated settings:

|SettingName|Description|Example|
|-------|-----------|-------|
|hostname|set from server variable HTTP_HOST|osalabs.com|
|ROOT_DOMAIN|protocol+hostname|https://osalabs.com|
|ROOT_URL|part of the url if Application installed under sub-url|/suburl if App installed under osalabs.com/suburl|
|site_root|physical application path to the root of public directory|C:\inetpub\somesite\www|
|template|physical path to the root of templates directory|C:\inetpub\somesite\www\osafw-app\App_Data\template|
|log|physical path to application log file|C:\inetpub\somesite\www\osafw-app\App_Data\logs\main.log|
|tmp|physical path to the system tmp directory|C:\Windows\Temp|

### How to Debug

Main and recommended approach - use `fw.logger()` function, which is available in controllers and models (so no prefix required).
Examples: `logger("some string to log", var_to_dump)`, `logger(LogLevel.WARN, "warning message")`
All logged messages and var content (complex objects will be dumped wit structure when possible) written on debug console as well as to log file (default `/osafw-app/App_Data/logs/main.log`)
You can configure log level in `appsettings.json` - search for `log_level` in `appSettings`

Another debug function that might be helpful is `fw.rw()` - but it output it's parameter directly into response output (i.e. you will see output right in the browser)

### Best Practices / Recommendations
- naming conventions:
  - table name: `user_lists` (lowercase, underscore delimiters is optional)
  - model name: `UserLists` (UpperCamelCase)
  - controller name: `UserListsController` or `AdminUserListsController` (UpperCamelCase with "Controller" suffix)
  - template path: `/template/userlists`
- keep all paths without trailing slash, use beginning slash where necessary
- db updates:
  - first, make changes in `/osafw-app/App_Data/sql/database.sql` - this file is used to create db from scratch
  - then create a file `/osafw-app/App_Data/sql/updates/updYYYY-MM-DD[-123].sql` with all the CREATE, ALTER, UPDATE... - this will allow to apply just this update to existing database instances
  - for MySQL, put provider-specific update overrides under `/osafw-app/App_Data/sql/mysql/updates/`
  - for SQLite, mirror the schema change under `/osafw-app/App_Data/sql/sqlite/database.sql` and put SQLite-specific updates under `/osafw-app/App_Data/sql/sqlite/updates/`
- use `fw.routeRedirect()` if you got request to one Controller.Action, but need to continue processing in another Controller.Action
  - for example, if for a logged user you need to show detailed data and always skip list view - in the `IndexAction()` just use `fw.routeRedirect("ShowForm")`
- uploads
  - save all public-readable uploads under `/osafw-app/upload` (default, see `UPLOAD_DIR` in `appsettings.json`)
  - for non-public uploads use `/upload`
  - or `S3` model and upload to the cloud
- put all validation code into controller's `Validate()`. See usage example in `AdminDemosController`
- use `logger()` and review `/osafw-app/App_Data/logs/main.log` if you stuck
  - make sure you have `log_level` set to `DEBUG` in `appsettings.json`

### Reports

**How to quickly create a Report**
- all reports accessed via `AdminReportsController`
  - `IndexAction` - shows a list of all available reports (basically renders static html template with a link to specific reports)
  - `ShowAction` - based on passed report code calls related Report model
- base report class is `FwReportsBase`, major methods (you may override in the specific report):
  - `setFilters()` - set data for the report filters
  - `getData()` - returns report data, usually based on some sql query (see Sample report)
- `ReportSample` model (in `\osafw-app\App_Code\models\Reports` folder) is a sample report implementation, that can be used as a template to build custom reports
- basic steps to create a new report:
  - copy `\osafw-app\App_Code\models\Reports\Sample.cs` to `\osafw-app\App_Code\models\Reports\Cool.cs` (to create Cool report)
  - edit `Cool.cs` and rename "Sample" to "Cool"
  - modify `setFilters()` to match your report filters
  - modify `getData()` to edit sql query and related post-processing
  - copy templates folder `\osafw-app\App_Data\template\reports\sample` to `\osafw-app\App_Data\template\reports\cool`
  - edit templates:
    - `title.html` - report title
    - `list_filter.html` - for filters
    - `report_html.html` - for report table/layout/appearance
  - add link to a new report to `\osafw-app\App_Data\template\reports\index\main.html`

**PDF Export for reports setup**
PDF reports render trusted static HTML using installed Microsoft Edge in headless mode. No Playwright, Node.js, browser driver, or browser download is required by the application.

1. Install Microsoft Edge if it is not already available on the server.
2. Edge is discovered automatically by default. If needed, set `defaults["pdf_converter"]` in `FwHooks.configure` to the absolute path of `msedge.exe`; deployment configuration may override it through `appSettings.pdf_converter`.
3. The application account needs permission to run Edge and write to its temporary directory and the PDF destination.
4. Use absolute `file:///` URLs for trusted local images or embed them as data URLs. The supplied PDF template disables JavaScript.

Letter paper, landscape, margins, scale, colors and page breaks are supported. Use CSS `@page` margin boxes for headers, footers and page numbers. PDF stylesheets load directly from the local assets folder. See [PDF export options](docs/reports.md#pdf-export-with-microsoft-edge).

### Background Service for Scheduled Tasks

Framework includes a background service for scheduled tasks (like send emails, run reports, etc...). Uses **Cronos** nuget package.
To enable:
- enable `isFwCronService` in `osafw-app/osafw-app.csproj`
- add tasks like `insert into fwcron(icode, cron) values ('example_sleep', '* * * * *')` - example task to run every minute
- update `FwCron.runJobAction` to call acutal code for tasks
