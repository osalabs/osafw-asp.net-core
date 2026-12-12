# Templates and ParsePage

Start with the controller action and its matching folder under `osafw-app/App_Data/template/`. The action supplies page data, the layout wraps the screen and ParsePage renders the fragments. Keep business rules in the model and request handling in the controller.

See the [C# example](#sample), [tag syntax](#tag-syntax), [attributes](#supported-attributes) and [shared templates](#common-templates-common). For a new screen, start with the [Dynamic controller conventions](#dynamic-controller-conventions).

## Template Folder Structure

For an admin controller, look under `admin/<screen>/` for `config.json` and the `index/`, `show/` and `showform/` action folders. See [action-specific files](#default-file-structure-for-index-show-showform-directories) and the [Demos Dynamic templates](../osafw-app/App_Data/template/admin/demosdynamic/).

Shared partials live under `common/list/`, `common/form/` and `common/vue/`. Layouts such as [layout.html](../osafw-app/App_Data/template/layout.html) use fragments under `layout/`. Follow the includes before adding an override. A missing optional fragment usually renders empty.

### Template cache and read failures

Successfully read templates, including intentionally empty files, are cached across requests. Below DEBUG logging, successful entries are reused until the template cache is cleared or the application restarts. DEBUG and higher also check file modification times.

Missing files and directories render empty without warnings, preserving optional includes, but are not cached. I/O or access failures during a file read or modification check also render empty for that access without replacing a successful cache entry. Later access retries without clearing the shared cache. A single optional WARN call in `ParsePage.precache_file` is commented out by default; enable it temporarily to log the filename and exception message. This recovery does not guarantee a complete page during the failing request or detect a successfully read but accidentally empty file. Empty inline templates render empty even without a configured template root.

### Request-local rendering metadata

All `FW.parser` overloads shallow-copy the supplied page dictionary, preserving its comparer, before applying layout overrides, removing the JSON flag, or adding validation metadata. Existing nested `error` dictionaries are copied with their comparer before missing `details` are added. Controller-supplied details and `form_issues` remain authoritative. Rendering therefore cannot leave request-specific layout, validation details, or form issues in cached controller data, or remove its `_json` flag. Large nested datasets remain shared; controllers remain responsible for safe, user-independent cached content and any mutations they perform themselves.

Layout precedence is unchanged: a nonempty query `_layout` (or form `_layout` when the query value is empty) wins, followed by PJAX detection, followed by the explicit parser layout/controller `_layout`, then the default page layout. Templates see the effective override in render-local `_layout`; ordinary default rendering does not add that key. Controllers must not rely on rendering to modify their original dictionaries. The Home example retains its intentional shared-data cache.

For HTML responses, `_redirect` sends the browser to a URL through `fw.redirect()`. Use an app-local URL.

An action can return a server-supplied `_route_redirect` dictionary to dispatch another action in the current request. Set `method` to the action name and optionally provide `controller`. The first element of the `args` array supplies the record ID. Omitting `args` or passing an empty array clears the previous ID and route parameters.

At DEBUG and higher, rendering diagnostics record the response format, selected layout (`none` for JSON), and rendered character count, without page bodies.

## Common Patterns

Put `if`, `unless` and `repeat` on `<~...>` tags. An attribute on a plain HTML element such as `<div if="attachments">` has no effect on parsing.

### Include another template file

```html
<~/common/list/pagination>
<~/layout/sidebar>
```

### Shared icon partials

Use `osafw-app/App_Data/template/common/icons/` for static icons instead of writing icon-library markup directly in templates.

```html
<a class="btn btn-primary" href="<~../url>/new"><~/common/icons/plus-lg>`Add New`</a>
```

Icon partial filenames use the current Bootstrap icon name without the `bi-` prefix, such as `plus-lg.html` or `cloud-download.html`. The partial owns icon spacing with `me-1`, so do not add a literal space between the icon include and following label. Dynamic config-driven icons still use class strings documented in `dynamic.md`.

### Inline conditional block

```html
<~warning if="has_warning" inline>
  <div class="alert alert-warning"><~message></div>
</~warning>
```

### Repeat rows

```html
<~rows repeat inline>
  <tr>
    <td><~repeat.iteration></td>
    <td><~iname></td>
  </tr>
</~rows>
```

### Toggle a small HTML attribute

```html
<input
  type="checkbox"
  name="item[is_active]"
  value="1"
  <~/common/attr/checked if="i[is_active]">
>
```

### Render a partial with child data

```html
<~std_pane sub="panes[plate1]">
```

The [dashboard](dashboard.md) passes `panes[plate1]` to `std_pane.html`. The partial chooses the pane template from the supplied `type`.

## Dynamic Controller Conventions

For `FwDynamicController` and `FwVueController` screens, behavior is usually split across:

- controller overrides in `osafw-app/App_Code/controllers/`
- model helpers in `osafw-app/App_Code/models/`
- `config.json`
- shared `common/form`, `common/list`, or `common/vue` fragments
- screen-specific overrides under `osafw-app/App_Data/template/admin/...`

Follow the [action-specific file guide](#default-file-structure-for-index-show-showform-directories) for individual overrides. Reuse common fragments and put screen-specific JavaScript includes in `load_script.html`.

## Practical Rules

- Keep route literals such as `url.html` on a single line with no trailing newline byte. A newline can leak into generated URLs.
- Check [conditions](#conditions-and-inline-blocks) when a stored value such as `"0"` behaves unexpectedly. Use an explicit comparison for a status code.
- Use the [escaping rules](#escaping-and-formatting) before rendering HTML or markdown.
- Recursive file includes can render trees such as sitemaps. ParsePage logs a `WARN` and stops deeper includes at its recursion limit. Inside `title.html` use `<~title var>` to prevent unintended recursion.

## Related Docs

- [design_system.html](design_system.html) for visual design tokens, theme behavior, and shared UI component examples.
- [layout.md](layout.md) for page-shell composition.
- [dashboard.md](dashboard.md) for dashboard/admin screen structure.
- [dynamic.md](dynamic.md) for `config.json`-driven screens.

## Parser Reference

### Rendering from C#

A controller action usually returns an `FwDict`. [FW](../osafw-app/App_Code/fw/FW.cs) resolves the action directory and layout, then writes the response. Use the entry point that matches the output you need.

| Call | Result |
| --- | --- |
| `fw.parser(ps)` | Writes the response for the current route. For a JSON request, `ps["_json"] = true` returns the remaining page data. Assign a payload to `_json` to return just that value. |
| `fw.parsePage("/main/index", "/main/index/main.html", ps)` | Returns rendered HTML as a string. Supply the action directory, template file and page data. This example expects the [dashboard data](dashboard.md) from `MainController.IndexAction()`. |
| `parser.parse_page(bdir, tpl_name, ps)` | Renders a file under the configured template root and returns a string. Pass the actual filename, including its extension. |
| `parser.parse_string(tpl, ps)` | Renders inline text with the supplied data. Use this for a focused example without a layout. |
| `parser.parse_json(data)` | Returns JSON using `Utils.jsonEncode`. |

Use `fw.parsePageInstance()` for the request's configured [ParsePage](../osafw-app/App_Code/fw/ParsePage.cs) instance. A standalone `new ParsePage()` suffices for inline text that needs no files, globals or session. Treat template text and paths as application code. Pass user input as data.

### Sample

This example uses the `osafw` namespace. The same dictionary works as the return value of a template action.

```csharp
var parser = new ParsePage();
var ps = new FwDict
{
    ["customer"] = new FwDict { ["name"] = "Ada & Co" },
    ["items"] = new FwList
    {
        new FwDict { ["iname"] = "Pen" },
        new FwDict { ["iname"] = "Pencil" }
    }
};

string html = parser.parse_string(
    "<h2><~customer[name]></h2><ul>" +
    "<~items repeat inline><li><~repeat.iteration>. <~iname></li></~items></ul>",
    ps);
```

The rendered HTML contains the escaped customer name and one list item per row.

```html
<h2>Ada &amp; Co</h2><ul><li>1. Pen</li><li>2. Pencil</li></ul>
```

### Follow a page from layout to row

For a real example, open [layout.html](../osafw-app/App_Data/template/layout.html) and find `<~main>`. On the Demos Dynamic list screen the action directory is `admin/demosdynamic/index/`. Unless the action supplies a `main` value, the tag loads the screen's [main.html](../osafw-app/App_Data/template/admin/demosdynamic/index/main.html).

```text
App_Data/template/
  layout.html                         <~main> starts the screen
  admin/demosdynamic/index/
    main.html                         includes shared filters and <~list_table>
    list_table.html                   supplies this screen's table
  common/list/
    page_header.html                  shared header
    filter_std.html                   shared filter controls
```

To split the [sample](#sample) into files, keep `ps` in the action and return it. In the action's `main.html` put the following markup.

```html
<h2><~customer[name]></h2><ul><~items repeat></ul>
```

Beside it, put the repeated row in `items.html`. With the same data, the two files render the same heading and list as the inline version.

```html
<li><~repeat.iteration>. <~iname></li>
```

### Tag syntax

For a plain `<~name>`, ParsePage checks the current data first. A present key with a null or empty value renders empty. A missing key can trigger a file lookup. Use `<~name var>` for an optional data field, especially inside `name.html` where fallback would recurse.

| Tag | Lookup |
| --- | --- |
| `<~items[0][iname]>` | First row's name, `Pen` in the sample. Indexes start at zero. |
| `<~main>` | `main.html` in the action directory if the key is absent. |
| `<~./pane_title>` | `pane_title.html` beside the current template file. |
| `<~/common/list/pagination>` | `common/list/pagination.html` under the template root. |
| `<~status.sel>` | The named file in the action directory. An explicit extension replaces the default `.html`. |
| `<~parts/*.html>` | Concatenated matching files in the folder. Use explicit includes when order matters. |

### Objects support

Bracket lookups also read public properties and fields. For example, `ps["customer"] = new { Name = "Ada" };` supplies `<~customer[Name]>`. For repeated object rows, pass a list or array with named members. A dictionary key containing a dot is a single key, as in `<~repeat.index>`.

To try object rows with the same parser, use C# member names in the tags.

```csharp
var people = new[]
{
    new { Id = 1, Name = "Ada" },
    new { Id = 2, Name = "Jo" }
};
var data = new FwDict
{
    ["user"] = people[0],
    ["people"] = people
};

string line = parser.parse_string(
    "<~user[Name]>: <~people repeat inline><~Id> <~Name><~sep unless=\"repeat.last\" inline>, </~sep></~people>",
    data);
// Ada: 1 Ada, 2 Jo
```

### Supported attributes

#### Conditions and inline blocks

`if` renders a tag when its named value is true. `unless` reverses the test. Missing values, null, empty strings, `false`, zero, the strings `"0"` and `"false"` (case-insensitive), and empty `ICollection` values test false. A stored status of `0` can mean Active, so compare it explicitly.

```html
<~active_label ifeq="status" value="0" inline>Active</~active_label>
<~empty_state unless="items" inline>No items</~empty_state>
```

- Use `ifeq`, `ifne`, `ifgt`, `ifge`, `iflt` or `ifle` with a literal `value` or another field, as in `<~chosen ifeq="id" vvalue="selected_id" inline>Selected</~chosen>`. Integer comparisons use numeric order when both sides parse as integers. Collections compare by count.
- Choose one condition per tag. Use nested blocks for combined conditions.
- Use a distinct block name that does not collide with a data key. Close `<~label ... inline>` with `</~label>`. Identical opening tags in one template reuse the first matching body.

#### Repeating rows and changing scope

- `<~items repeat>` parses `items.html` once per row. With `repeat inline`, the body sits between the tags as in the [sample](#sample). Both expect an `IList` such as `FwList`, an array or `List<T>`. Materialize a deferred sequence before passing it.
- Each row gets `repeat.first`, `repeat.last`, `repeat.total`, zero-based `repeat.index` and one-based `repeat.iteration`. `repeat.even` and `repeat.odd` follow the zero-based index. Flags are `1` or `0`.
- Within a repeat, `<~PARSEPAGE.PARENT[customer][name]>` reads from the dictionary that supplied the rows. For a file render, `<~PARSEPAGE.TOP[customer][name]>` reads the page dictionary passed to `parse_page`.
- `<~std_pane sub="panes[progress]">` renders `std_pane.html` with that pane's fields. Bare `sub` uses the tag's own value. A `sub` keeps the existing repeat parent. Use `PARSEPAGE.TOP` for page values when rendering files.

#### Selects and labels

[Shared selectors](#selectoption-list-templates-commonsel) use `value|label` rows. The attribute names a **data key** containing the selection. With `ps["status"] = 0;`, the shared [status file](../osafw-app/App_Data/template/common/sel/status.sel) selects Active and supplies its translated label.

```html
<select name="item[status]"><~/common/sel/status.sel select="status"></select>
<span><~/common/sel/status.sel selvalue="status"></span>
```

- For multiple selections put `<~/common/sel/status.sel select="statuses" multi>` inside `<select multiple name="statuses">`. With `ps["statuses"] = "0,10";` both Active and Inactive are selected. Set `multi="|"` for pipe-separated values.
- For radio inputs use `<~/common/sel/yn.sel radio="is_active" name="item[is_active]" delim="inline">`.
- For options supplied by a model, `<~options select="category_id">` and `<~options selvalue="category_id">` read rows from `ps["options"]`. Supply an `FwList` with `id` and `iname`. Without an `id` key the name also serves as the value. See [dynamic selects](dynamic.md#type-select).

#### Escaping and formatting

ParsePage HTML-encodes ordinary data for HTML text and quoted attributes **before** applying modifiers such as `urlencode` and `strip_tags`. Choose encoding for the destination context and validate URL destinations separately. Keep the framework's POST and token checks for writes.

- `noescape` bypasses default encoding. For raw HTML, use it only with server-controlled or already-sanitized markup. `htmlescape` applies an additional encoding pass, which can double-encode ordinary values.
- `markdown` uses [Markdig](https://github.com/lunet-io/markdig) with raw HTML and markdown attribute extensions disabled by default. Reserve `markdown="trusted"` for server-controlled or already-sanitized content. `<~tab_overview.md markdown="trusted">` expands the server-owned file and its nested tags before formatting the result. Nested values follow the usual escaping rules. Output may include paragraph tags.
- `json` serializes a value before normal HTML encoding. `url` adds `http://` when a scheme followed by `://` is missing.
- For a validated return path passed as a single query parameter, use `?return_url=<~return_url noescape urlencode>` as in [the shared return link](../osafw-app/App_Data/template/common/list/urlq_ret.html). This encodes `&` as `%26`. With `urlencode` alone, `&` first becomes `&amp;` and the parameter decodes to the wrong value.
- `default` supplies text for an empty result, as in `<~nickname var default="Guest">`. `count` returns a collection's size or enumerates a non-string sequence.
- `number_format` defaults to two decimals with grouping. For `123456.789`, `<~amount number_format>` yields `123,456.79` and `<~amount number_format="1" nfthousands="">` yields `123456.8`. `currency` uses the current culture. `<~file_size bytes>` formats sizes such as `12.35 MiB`.
- `<~add_time date>` renders the date. Use `<~add_time date="short">` to include hours and minutes or `<~add_time date="long">` to include seconds. `date="sql"` uses `yyyy-MM-dd HH:mm:ss` and `date="datetime-local"` uses `yyyy-MM-ddTHH:mm`. Custom formats use .NET patterns such as `date="dd MMM yyyy HH:mm"`. Date-only inputs keep their calendar day. Actual timestamps, including midnight, can cross a date boundary in the user's time zone. See [date-only rendering](datetime.md#date-only-rendering-rule).
- `trim`, `lower`, `upper`, `capitalize` and `capitalize="all"` format text. `nl2br` converts LF, CRLF and CR line endings to `<br>`. `strip_tags` removes literal tags and collapses whitespace. It leaves encoded tags visible. Never rely on it for sanitization.
- `<~description truncate="80" trchar="..." trword="1" trend="1">` shows the defaults for end truncation at a word boundary. With `trend="0"` the length counts characters kept from both ends, excluding the inserted marker.
- `noparse` includes a file verbatim after the condition check. `nolang` skips translation when parsing an included file.

#### Session and globals

`<~session[ui_theme]>` reads an ASP.NET Core session string. `<~global[lang]>` reads `FW.G`. Framework globals start as a deep copy of `fw.config()` except `db` and `override`, then receive request state and cached Settings display overrides. Keys are case-sensitive. `ROOT_URL` and `ROOT_DOMAIN` also work as standalone tags.

The attribute forms `<~ui_theme session>` and `<~lang global>` can also read named entries. For a POST form, include `<input type="hidden" name="XSS" value="<~SESSION[XSS]>">`. A custom write action calls `enforcePost()` before any side effects.

Use `FwHooks.initRequest` for safe application-wide values and controller page data for screen-specific values. Keep credentials out of both.

### Commenting tags

Prefix a single tag with `#` to suppress it, as in `<~#std_pane sub="panes[progress]">`. To hide a whole block, wrap it in a condition on an absent key. HTML comments alone still allow ParsePage tags to run.

```html
<~hide if="#" inline>
  <~items repeat inline><~iname></~items>
</~hide>
```

### Multi-language support

Backticks mark translatable text. In `App_Data/template/lang/es.txt`, a line containing `Hello === Hola` translates the greeting below to `Hola Ada` when `lang` is `es` and `username` is `Ada`. Missing translations fall back to the original text.

```html
`Hello` <~username>
```

Translation runs before inline blocks are parsed. Backticks in inline scripts inside HTML therefore act as translation markers. Use quoted strings or move JavaScript template literals into a separate `.js` file, where automatic translation is disabled.

### Common Templates (`/common`)

Use root-relative paths for shared fragments so they resolve from any action directory.

#### Utility and HTML Attribute Templates
- **cl/active.html**: Outputs `active` (for menu highlighting). Usage: `<~/common/cl/active>`
- **attr/checked.html**: Outputs `checked="checked"` (for form checkboxes). Usage: `<~/common/attr/checked>`
- **attr/disabled.html**: Outputs `disabled="disabled"` (for form elements). Usage: `<~/common/attr/disabled>`
- **comma.html**: Outputs a comma, used in lists. Usage: `<~/common/comma>` (with `unless="repeat.last"` to avoid trailing comma).
- **dot.html**: Outputs a middle dot between nonbreaking spaces. Usage: `<~/common/dot>`
- **char/**: `<~/common/char/gt>` outputs `&gt;&nbsp;`.

#### JavaScript Components and CSS Includes
- **ajaxform.html**: Includes jQuery Form plugin. Usage: `<~/common/ajaxform>`
- **att.html**: Includes attachment selection modal. Usage: `<~/common/att>`
- **autocomplete.html**: Includes Bootstrap Simple Autocomplete JS through `fw.initComponent` so repeated includes share one loaded asset. Usage: `<~/common/autocomplete>`
- **bootstrap_select.html**: Includes bootstrap-select JS/CSS through `fw.initComponent`, initializes `select.selectpicker`, and preserves autosave/list-filter behavior. Usage: `<~/common/bootstrap_select>`
- **modal.html**: Loads `fw-modal.js`, adds `.on-fw-modal` remote modal triggers, `.on-fw-modal-link` same-modal link loading, and lookup add/edit helpers. Usage: `<~/common/modal>`
- **select2.html**: Includes Select2 JS/CSS and related helpers for styled selects. Initializes on all `.select2` elements. Usage: `<~/common/select2>`
- **calendar.html**: Includes Bootstrap Datepicker JS/CSS and datepicker initialization on all `.date` elements. Usage: `<~/common/calendar>`
- **html_editor.html**: Includes HTML editor (TinyMCE) JS/CSS and initialize it on all `.fw-html-editor` elements. Usage: `<~/common/html_editor>`
- **markdown_editor.html**: Includes Markdown editor JS/CSS and initializes it on all `textarea.markdown` elements. The preview follows the safe default renderer: raw HTML and markdown attribute/container extensions are disabled. For server-controlled or already-sanitized editor fields only, add `data-markdown-trusted="1"` or class `markdown-trusted` to enable raw HTML plus container/attribute extensions in preview. Markdown edits use the same autosave timing as plain textareas: 30 seconds after typing stops or on blur. Usage: `<~/common/markdown_editor>`
- **sortable.html**: Includes jQuery UI Sortable JS and initializes on `.fw-sortable` elements. Usage: `<~/common/sortable>`
- **uploader.html**: Includes File Upload JS/CSS. Usage: `<~/common/uploader>`

#### Autosave and leaving forms

Classic forms opt into autosave with `data-autosave` and navigation protection with `data-check-changes`. Blur/change queues a save after 500 ms; typing schedules a form-local save after 30 seconds idle. `data-noautosave` suppresses a control's save triggers, not its inclusion in a later whole-form save. Manual-only edits do not trigger a save through an unrelated control's blur. Option-search widgets do not mark business data as changed; enhanced-select form-level change events still do.

The shared Cancel handler waits for queued and running autosaves, then checks whether changes remain. Failed saves and manual-only edits still require confirmation. Opening that confirmation cancels the idle timer so it cannot save behind the dialog. Successful responses acknowledge only the edit revision submitted; later input remains unsaved. Native browser leave/reload warnings remain enabled for unsaved forms. Cancel does not undo a completed autosave.

Classic sortable list headers support Tab, Enter and Space without changing their rotated/dense markup. Vue headers expose equivalent keyboard sorting and sort state. Shared field and selection controls retain their submitted names while supplying accessible labels.

#### Browser asset versions

When changing browser-loaded framework JavaScript or CSS under `wwwroot/assets`, advance `SITE_VERSION` in `osafw-app/appsettings.json` in the same PR. Use this value in the URL emitted by the layout or component loader so browsers fetch the updated file. If the affected URL has no cache key, add the version there too. Trace the URL that serves the changed file and check its cache key against the current target branch before merging. If another asset PR landed first, advance the version again. Inline code delivered in server-rendered HTML needs no bump on its own.

#### Creating JavaScript Component Includes

Prefer a small `/common/*.html` include that calls `fw.initComponent()` with a scoped init. Include that template wherever the controls appear, including remote modal content.

```html
<script>
  fw.initComponent('component_name', {
    scope: fw.scopeFromScript(),
    assetsUrls: [
      '<~GLOBAL[ASSETS_URL]>/lib/vendor/vendor.css?v<~GLOBAL[SITE_VERSION]>',
      '<~GLOBAL[ASSETS_URL]>/lib/vendor/vendor.js?v<~GLOBAL[SITE_VERSION]>'
    ],
    params: {
      optionName: 'compact'
    },
    init: function (scope, params) {
      var $scope = $(scope || document);
      $scope.find('.component-selector').each(function () {
        var $el = $(this);
        if ($el.data('fw-component-name-inited')) return;
        $el.data('fw-component-name-inited', true);

        // Initialize the vendor plugin or framework behavior here.
      });
    }
  });
</script>
```

`fw.initComponent()` deduplicates CSS and JS loads by component name and asset index, waits for those assets, and then runs `init(scope, params)` for the current include. This is the normal pattern for reusable form controls and modal content. Use a distinct component name when the asset list changes.

Keep component init idempotent. Mark initialized elements with jQuery `data(...)`, and guard document-level event bindings with a document data flag so repeated includes do not bind duplicate handlers.

If a component creates plugin state or DOM outside the current scope, make cleanup idempotent too. `fw.disposeComponents(scope)` dispatches `fw-dispose`, calls registered component `dispose(scope)` callbacks, and runs framework cleanup for common plugins before modal content is replaced or removed.

Use `fw.registerComponent(name, config)` only when the config must be reused later by name without repeating the full asset and init block:

```js
fw.registerComponent('component_name', {
  assetsUrls: ['...'],
  init: function (scope, params) {
    // shared init
  }
});

fw.initComponent('component_name', {
  scope: fw.scopeFromScript(),
  params: {}
});
```

Do not call registered component `init` directly. The registry stores reusable config only; asset load state is tracked separately by `fw.loadScript()` and `fw.loadStyle()`, so all usage should still go through `fw.initComponent()`.

`modal.html` lookup saves update the target select/input, dispatch a bubbling `fw-lookup-saved` event from the target, then dispatch the usual bubbling `change` event for compatibility. `event.detail` contains `mode`, `id`, `value`, `label`, `data`, `option`, `target`, `trigger`, `modal`, and `form`.

Remote modal content can namespace duplicate DOM IDs. Generic modal triggers opt in with `data-fw-modal-namespace-ids="1"`; lookup add/edit modals namespace IDs by default and can opt out with `data-fw-modal-namespace-ids="0"`. Namespaced elements keep `data-fw-original-id`; add `data-fw-keep-id="1"` to preserve an ID. Modal scripts that run with namespacing should use scoped selectors such as `$(fw.scopeFromScript()).find(...)`.

Remote modal triggers copy Bootstrap `data-bs-*` modal options to the generated modal, except trigger/dismiss attributes (`data-bs-toggle`, `data-bs-target`, `data-bs-dismiss`). For a static backdrop, use `data-bs-backdrop="static" data-bs-keyboard="false"`. Use `data-modal-class` to add classes to the generated root `.modal`; keep using `data-modal-dialog-class` or `data-modal-content-class` for dialog/content class overrides.

Remote modals focus the first visible form control after fetched content is loaded and Bootstrap has shown the modal. Set `data-modal-focus="#field_id"` on the trigger to choose a specific focus target, or `data-modal-focus="none"` to leave Bootstrap's default modal focus unchanged. In namespaced lookup modals, a simple `#field_id` selector can target either the rendered ID or the original `data-fw-original-id`.

Before replacing modal content or removing a modal, `fw-modal.js` calls `fw.disposeComponents(scope)`. Custom components that attach DOM outside their own scope or need explicit cleanup should either register a component `dispose(scope)` callback or listen for the bubbling `fw-dispose` event.

#### Select/Option List Templates (`/common/sel`)

Selector files use `value|label` rows. ParsePage skips rows without a pipe separator and keeps any later pipes as part of the label.

- **sel/access_level.sel**: List of access levels for user roles. Usage: `<select><~/common/sel/access_level.sel select="access_level"></select>`.
- **sel/country.sel**: List of countries. Usage: `<select><~/common/sel/country.sel select="country"></select>`.
- **sel/state.sel**: List of US states. Usage: `<select><~/common/sel/state.sel select="state"></select>`.
- **sel/status.sel**: List of common statuses (Active, Inactive, etc.). Usage: `<select><~/common/sel/status.sel select="status"></select>`.
- **sel/yn.sel**: Yes/No options with 1|0 values. Usage: `<select><~/common/sel/yn.sel select="field"></select>`.
- **sel/yn_char.sel**: Yes/No options with 'Y'|'N' values. Usage: `<select><~/common/sel/yn_char.sel select="field"></select>`.

#### Other Common Templates
- **list/** - Directory with common templates for list screens.
  - `list/filters/*.html` renders opt-in typed list column filters for Dynamic/Vue-compatible server-rendered tables. The shared `thead.html` delegates each search cell to `list/filters/cell.html`, which chooses text, date range, multi-select/autocomplete, number, boolean, or none based on the nested `filter` metadata on each `list_headers` row. Text filters stay inline as a compact operator/input group; other typed filters render a one-line dropdown trigger with draft controls plus `Apply` and `Clear`.
  - Custom server-rendered column filters use static controller-local overrides: set `list_column_filters.fields[field].template` to `custom`, then add `index/list_filter_custom.html` under the controller template directory. The partial receives the same header context as the common cell, so use nested `filter[...]` values such as `filter[type]`, `filter[field]`, `filter[label]`, `filter[search_value]`, `filter[is_active]`, `filter[selected_options]`, and the shared `list/filters/summary.html` partial when useful. Keep the visible cell one line high and commit the typed JSON into the hidden `search[field]` input only on `Apply` for dropdown-style filters.
- **form/** - Directory with common templates for form screens.
- **form/show/** - Directory with common templates for showing records. Used in Dynamic controllers.
- **form/showform/** - Directory with common templates for edit forms. Used in Dynamic controllers.
- **form/showdelete/** - Directory with common templates for delete confirmation screens.
- **activitylogs/** - Directory with common templates for displaying activity logs.
- **vue/** - Directory with Vue.js components for Vue-based controllers.
  - `vue/list-column-filter.html` is the shared Vue table-header filter component. It reads nested `header.filter` metadata, keeps using `header.search_value`, and serializes typed filters back through `search[field]` JSON. Custom `filter.component` implementations are still supported and should own their own compact/dropdown UI.
- **virtual/** - Directory with standard templates for Virtual controllers.
- **icons/** - Shared Bootstrap icon partials for static icons.
- **list/return_breadcrumbs.html** - Shared origin breadcrumb. Controllers can pass app-local `return_url` plus `return_title`; shared list/form headers render the origin link only when that metadata is present.
- **list/return_inputs.html** - Shared hidden `return_url`/`return_title` inputs for forms that need to preserve return navigation.
- **list/urlq.html, list/urlqa.html** - Shared cached URL suffix fragments for preserving `related_id`, `return_url`, and `return_title` in links that need a new query string (`urlq`) or append to an existing query string (`urlqa`). Keep URL-fragment templates single-line with no trailing newline because they render inside HTML URL attributes.

---

## Login Return Navigation

An anonymous ordinary browser GET to a protected page redirects to `/Login?gourl=...`. The framework URL-encodes the original application-relative path and query string as one `gourl` value. It excludes `PathBase`, because `FW.redirect()` applies `ROOT_URL` when sending the user back. URL fragments are not sent to the server and cannot be captured this way.

`LoginController.IndexAction()` exposes a validated `gourl` in page state. Keep the hidden `gourl` input in `login/index/form.html` when customizing the login form; it preserves the destination through a failed login and resubmission. Password login and an existing MFA challenge validate the destination again on completion. A user who is already signed in also follows a valid `gourl` when opening `/Login`.

`Utils.isAppUrl()` permits application-relative paths and absolute URLs under configured `ROOT_DOMAIN`. External origins, protocol-relative paths, backslash paths, and raw control characters are rejected. Invalid or absent login destinations fall back to `LOGGED_DEFAULT_URL`.

Signed-in users still require permission for the requested page; denied access returns HTTP 403. Form submissions, method overrides to a non-GET action, JSON, and AJAX/PJAX requests retain the existing anonymous redirect through `UNLOGGED_DEFAULT_URL`, without capturing a return destination. Logout also continues to use `UNLOGGED_DEFAULT_URL`. Optional Windows login and first-time MFA enrollment retain their existing landing/continuation behavior.

## Default File Structure for /index, /show, /showform Directories

When creating templates for dynamic controllers (such as admin CRUD screens), the following subdirectories and files are commonly used under each entity's template folder (e.g. `/template/admin/demosdynamic`). Each subdirectory corresponds to a controller action:

### /index
Used for the list (index) view. Typical files:
- **main.html**: Main entry point for the list page. Includes title, filter, table, and buttons.
  - to switch list screen to an optional compact header:
    1. index/main.html changes: `page_header -> page_header_compact`, `filter_std -> filter_compact`
    2. index/list_filter_more.html changes: remove/cleanup or update custom filters
- **title.html**: Page title for the list view.
- **list_table.html**: Table markup for displaying the list of records. Usually includes or overrides common list templates.
- **list_row_btn.html**: Custom buttons for each row in the list.
- **list_filter_more.html**: Additional filter fields for the list.
- **btn_multidel_more.html**: Additional multi-delete buttons (optional, can be removed if empty).
- **col_custom.html**: Custom column rendering (optional).
- **onload.js**: JS to run on jquery page load (optional, can be removed if empty).
- **load_script.html**: Additional scripts to include (optional, can be removed if empty).
- **return_url.html, row_click_url.html, userlist_entity.html, list_filter_search_placeholder.html**: Advanced customizations (optional).

### /show
Used for the view (read-only) details page. Typical files:
- **main.html**: Main entry point for the show page. Includes navigation, buttons, and the form.
- **title.html**: Page title for the show view.
- **form.html**: Renders the fields for the record. Can use repeat to render each field, or override for custom fields.
- **custom_field.html**: Custom rendering for specific fields (optional).
- **subtable.html, subtable_demos_items.html**: For related subtables (optional, can be removed if no subtables used in specific controller).
- **btn_std_more.html**: Additional standard buttons (optional, can be removed if empty).
- **userlist_entity.html, return_url.html**: Advanced customizations (optional).
- **onload.js, load_script.html**: JavaScript and scripts for the show page (optional, can be removed if empty).

### /showform
Used for the add/edit (form) page. Typical files:
- **main.html**: Main entry point for the form page. Includes navigation, buttons, and the form.
- **title.html**: Page title for the form (add/edit) view.
- **form.html**: Renders the form fields. Can use repeat to render each field, or override for custom fields.
- **subtable.html, subtable_demos_items.html**: For related subtables (optional, can be removed if no subtables used in specific controller).
- **btn_std_more.html**: Additional standard buttons (optional, can be removed if empty).
- **onload.js**: JS to run on jquery page load (optional, can be removed if empty).
- **load_script.html**: Additional scripts to include, typically: `<~/common/calendar>` (optional, can be removed if empty).

## Error presentation

`FW.errMsg` classifies bad input (400), denied access (403), missing pages (404) and server errors (500). The HTML guidance is owned by the corresponding templates under `error/400`, `error/403`, `error/404` and `error`; their backtick-delimited text uses the normal ParsePage translation files. The existing `error/4xx` entry delegates 400, 403 and 404 responses to their status-specific templates. Exception-based and static-page 404 responses share `error/404` content; existing application overrides of the `error/4xx` entry still apply.

`error/message.html` escapes `error.message` and supplies the shared actions. A direct anonymous 403 rendered through `FW.errMsg` adds `error.login_url`, so the template can offer sign-in with a validated app-local return URL and preserve a configured URL prefix. Normal anonymous page dispatch redirects before `errMsg`; those redirects keep their existing behavior. Existing JSON messages, legacy fields and `error.details` remain available, production exception masking is unchanged, and debug dumps remain behind the existing development gate. Copied applications can override the status templates and shared fragment without replacing framework error classification.

## Select-template label lookups

When loading option lists, `FormUtils.selectTplOptions` skips rows without a pipe separator. It keeps the order of valid rows and treats any later pipes as part of the label. To provide a blank label for a value, use `value|`.

`FormUtils.selectTplName` caches parsed labels for up to 128 canonical template paths. Each lookup checks the file's UTC modification time and length; replacing a file must change at least one of these values. Deleted files invalidate their cached labels. A temporary read failure retains the last successful parse until the file can be read again. A file with no successful parse returns an empty label on failure.

For single-label lookups, lines use `value|description`. Malformed lines and empty descriptions are skipped, language markers are removed, and the first nonempty description for a duplicate value wins. Values match exactly, including whitespace and case. Relative template paths still require a base path. Resolved paths must remain under the configured template directory. Cache entries are shared by path across configuration scopes and contain only the unlocalized template labels.
