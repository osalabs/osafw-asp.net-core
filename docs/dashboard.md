# Dashboard panels

[MainController.IndexAction](../osafw-app/App_Code/controllers/Main.cs) returns an `FwDict` with a `panes` dictionary. Each key identifies one panel. The panel's `type` selects its renderer. Two panels can share a type and display different data.

## Add a panel

For another progress bar, add a new key before `return ps;` in `IndexAction()`. The sample uses a fixed percentage. For real data calculate a value from 0 to 100 and handle an empty denominator.

```csharp
panes["review_progress"] = new FwDict
{
    ["type"] = "progress",
    ["title"] = "Reviews complete",
    ["percent"] = 75,
    ["progress_class"] = "bg-success"
};
```

Place the following tag in the desired grid column in [main.html](../osafw-app/App_Data/template/main/index/main.html). It passes the new dictionary to [std_pane.html](../osafw-app/App_Data/template/main/index/std_pane.html). The page only renders the panels it explicitly includes.

```html
<~std_pane sub="panes[review_progress]">
```

Check that the page shows a separate “Reviews complete” card at 75% and still shows the existing Active Users card. Compare the data keys with [type_progress.html](../osafw-app/App_Data/template/main/index/type_progress.html) if the title or bar is missing.

## Built-in panel templates

| Type | Use |
| --- | --- |
| `bignum` | One value with an optional badge, link and icon. The markup lives directly in `std_pane.html`. |
| `barchart`, `piechart`, `linechart`, `areachart` | Apache ECharts charts. Use distinct chart IDs when placing multiple charts. |
| `table` | Headers and rows prepared by `addTableHeadersAndCols`. |
| `progress` | A percentage and a Bootstrap progress bar class. |
| `html` | [Raw HTML](../osafw-app/App_Data/template/main/index/type_html.html). Supply only server-controlled or already-sanitized markup. |
| `assistant` | A prompt form that continues in `/Assistant` when `ASSISTANT_ENABLED` is true. A missing OpenAI key leaves the pane visible. Submission reports the configuration problem without creating assistant or RAG records. |

The dashboard ships with sample aggregates. Some apply current-user filters for lower access levels, while others such as Users by Type show sample totals. Check application permissions before querying each dataset. Hiding a panel alone does not restrict access to the underlying data.

## Enable the two optional examples in MainController

[MainController.IndexAction](../osafw-app/App_Code/controllers/Main.cs) has both C# blocks ready to uncomment. Enable each matching tag in [main.html](../osafw-app/App_Data/template/main/index/main.html) separately. The examples are disabled in the shipped dashboard.

### Embed a report as an HTML panel

The sample report reads the event log across users. Keep the Site Admin check around the query. `createHtml` also runs the report's own access check. The date filter starts at the beginning of yesterday in the viewer's time zone. Choosing [report_html.html](../osafw-app/App_Data/template/admin/reports/sample/report_html.html) as the layout returns the table without the surrounding print page.

```csharp
if (fw.userAccessLevel >= Users.ACL_SITEADMIN)
{
    var today = DateUtils.convertTimezone(System.DateTime.UtcNow, DateUtils.TZ_UTC, fw.userTimezone);
    var filters = new FwDict { ["from_date"] = DateUtils.Date2Str(today.AddDays(-1), fw.userDateFormat) };
    var options = new FwDict { ["_layout"] = "report_html.html" };
    panes["htmldata"] = new FwDict
    {
        ["type"] = "html",
        ["title"] = "Events since yesterday",
        ["html"] = FwReportsBase.createHtml(fw, "sample", filters, options)
    };
}
```

Replace the disabled `<~#std_pane sub="panes[htmldata]">` with this tag. The condition keeps the card out of the layout for other readers.

```html
<~std_pane sub="panes[htmldata]" if="panes[htmldata]">
```

[The HTML renderer](../osafw-app/App_Data/template/main/index/type_html.html) inserts the result with `noescape`. Keep ordinary values escaped in the report template. See [report authoring](reports.md). With a Site Admin account, check for one card containing a table or the report’s empty result. A member should see neither the card nor its data.

### Reuse the daily counts in an area chart

Insert this immediately after `panes["linechart"] = one;`. The new panel has its own chart ID and shares the existing rows. That preserves the current user's scope and avoids another query.

```csharp
panes["areachart"] = new FwDict
{
    ["type"] = "areachart",
    ["title"] = "Events by day",
    ["id"] = "events_area",
    ["rows"] = one["rows"]
};
```

Place this tag beside the line chart in a visible column. The disabled `areachart` tag at the end of `main.html` is also inside an HTML comment. Removing only the `#` there would leave the chart hidden.

```html
<~std_pane sub="panes[areachart]">
```

Compare the two charts. The dates and counts should match. [type_areachart.html](../osafw-app/App_Data/template/main/index/type_areachart.html) uses `ilabel` for the date and `ivalue` for the count. Keep these chart inputs server-generated because the template writes them into JavaScript.

## Creating a custom panel type

Only add a renderer when the existing types cannot display the data. For a `notice` type, create `main/index/type_notice.html` under the [template root](../osafw-app/App_Data/template/) with an escaped message.

```html
<~pane_title if="title">
<p><~message var></p>
```

Register the type alongside the other conditions in `std_pane.html`.

```html
<~type_notice ifeq="type" value="notice">
```

Follow the [panel example](#add-a-panel) with a distinct key, `type` set to `"notice"` and a `message` field. Place its matching `sub` tag in `main.html`.

See [ParsePage scope](templates.md#repeating-rows-and-changing-scope) and the [dashboard card design](design_system.html#components) for layout and styling.
