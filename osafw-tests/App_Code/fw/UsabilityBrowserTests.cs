using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace osafw.Tests;

[TestClass, TestCategory("Browser")]
public class UsabilityBrowserTests
{
    [TestMethod]
    [DataRow("America/Chicago", "UTC", "2026-11-30T00:30:00Z", "2026-11-30", "2026-11-24", "2026-11-01")]
    [DataRow("America/Los_Angeles", "America/Chicago", "2026-07-01T05:30:00Z", "2026-07-01", "2026-06-25", "2026-06-02")]
    [DataRow("America/Chicago", null, "2026-11-30T00:30:00Z", "2026-11-29", "2026-11-23", "2026-10-31")]
    [DataRow("America/Chicago", "Invalid/Profile", "2026-11-30T00:30:00Z", "2026-11-30", "2026-11-24", "2026-11-01")]
    public async Task ClassicDateShortcuts_UseProfileCalendarAndApplyAbsoluteDraft(string browserZone, string? profileZone,
        string instant, string today, string weekFrom, string monthFrom)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await FormPage(browser, isOffline: true, timezoneId: browserZone);
        await page.Clock.SetFixedTimeAsync(instant);
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var markup = parser.parse_page("", "common/list/thead.html", new FwDict
        {
            ["list_headers"] = new FwList
            {
                new FwDict
                {
                    ["field_name"] = "event_utc",
                    ["field_name_visible"] = "Event",
                    ["filter"] = new FwDict
                    {
                        ["type"] = "date_range",
                        ["field"] = "event_utc",
                        ["quick_timezone"] = profileZone
                    }
                }
            }
        });
        await page.EvaluateAsync("""
            markup => {
                document.body.insertAdjacentHTML('beforeend', '<form id="date-filter" data-list-filter><input name="f[is_search]" value="0"></form>'
                    + '<table class="list" data-filter="#date-filter">' + markup + '</table>');
                fw.setup_handlers();
                window.appliedDates = [];
                $('#date-filter').on('submit', function (event) {
                    event.preventDefault();
                    appliedDates.push($(this).find('input[name="search[event_utc]"]').val());
                });
            }
            """, markup);

        var from = page.Locator("[data-column-filter-from]");
        var to = page.Locator("[data-column-filter-to]");
        foreach (var (label, start) in new[] { ("Today", today), ("Week", weekFrom), ("30", monthFrom) })
        {
            await page.GetByRole(AriaRole.Button, new() { Name = label, Exact = true }).ClickAsync();
            Assert.AreEqual(start, await from.InputValueAsync());
            Assert.AreEqual(today, await to.InputValueAsync());
        }

        await from.FillAsync(weekFrom);
        Assert.AreEqual(0, await page.EvaluateAsync<int>("appliedDates.length"));
        await page.Locator("[data-column-filter-apply]").ClickAsync();
        var payload = Utils.jsonDecodeDict(await page.EvaluateAsync<string>("appliedDates[0]"))!;
        Assert.HasCount(3, payload);
        Assert.AreEqual("date_range", payload["type"]);
        Assert.AreEqual(weekFrom, payload["from"]);
        Assert.AreEqual(today, payload["to"]);
    }

    [TestMethod]
    public async Task ClassicQuickSearchMarksOnlyNativeSuggestionSubmission()
    {
        const string OPTION = "Office ::: 17 ::: 42";
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var markup = parser.parse_page("/admin/demosdynamic/showform", "main.html", new FwDict
        {
            ["id"] = 7,
            ["is_showform"] = true,
            ["related_id"] = "8",
            ["return_url"] = "/admin/parent",
            ["return_title"] = "Parent"
        });
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT")
            ?? Path.Combine(TestHelpers.RepoRoot(), "osafw-app/wwwroot/assets");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var context = await browser.NewContextAsync(new() { Offline = true });
        await context.RouteAsync("**/*", async route =>
        {
            var url = new Uri(route.Request.Url);
            if (url.Host != "audit.test")
            {
                await route.AbortAsync();
                return;
            }

            switch (url.GetComponents(UriComponents.Path, UriFormat.Unescaped))
            {
                case "edit":
                    await route.FulfillAsync(new() { ContentType = "text/html", Body = markup });
                    break;
                case "Admin/DemosDynamic/(QuickSearch)":
                    await route.FulfillAsync(new() { ContentType = "application/json", Body = Utils.jsonEncode(new[] { OPTION }) });
                    break;
                case "Admin/DemosDynamic/(Go)":
                    await route.FulfillAsync(new() { Status = 204 });
                    break;
                default:
                    await route.AbortAsync();
                    break;
            }
        });
        var page = await context.NewPageAsync();
        await page.GotoAsync("https://audit.test/edit");
        await page.AddStyleTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap-simple-autocomplete/bootstrap-simple-autocomplete.js") });
        await page.EvaluateAsync("() => { new BootstrapSimpleAutocomplete(document.querySelector('.on-fw-quick-search')); }");

        var search = page.Locator(".on-fw-quick-search");
        await search.FillAsync("Office");
        var option = page.GetByRole(AriaRole.Option, new() { Name = OPTION, Exact = true });
        var selected = await page.RunAndWaitForRequestAsync(
            () => option.EvaluateAsync("item => item.click()"), response => new Uri(response.Url).AbsolutePath.EndsWith("/(Go)", StringComparison.Ordinal));
        var selectionQuery = QueryHelpers.ParseQuery(new Uri(selected.Url).Query);
        Assert.AreEqual(OPTION, selectionQuery["s"].ToString());
        Assert.AreEqual("1", selectionQuery["is_quick_search_selection"].ToString());
        Assert.AreEqual("1", selectionQuery["is_edit"].ToString());
        Assert.AreEqual("8", selectionQuery["related_id"].ToString());
        Assert.AreEqual("/admin/parent", selectionQuery["return_url"].ToString());
        Assert.AreEqual("Parent", selectionQuery["return_title"].ToString());

        // The 204 response keeps the original form mounted to exercise a later typed submit.
        await page.EvaluateAsync("() => document.querySelector('.on-fw-quick-search').focus()");
        var typed = await page.RunAndWaitForRequestAsync(
            () => page.Keyboard.PressAsync("Enter"), response => new Uri(response.Url).AbsolutePath.EndsWith("/(Go)", StringComparison.Ordinal));
        var typedQuery = QueryHelpers.ParseQuery(new Uri(typed.Url).Query);
        Assert.AreEqual(OPTION, typedQuery["s"].ToString());
        Assert.IsFalse(typedQuery.ContainsKey("is_quick_search_selection"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ClassicDateTimePickerKeepsTimeWhenChoosingAnotherDay(bool use24HourTime)
    {
        var dateFormatId = use24HourTime ? DateUtils.DATE_FORMAT_DMY : DateUtils.DATE_FORMAT_MDY;
        var timeFormatId = use24HourTime ? DateUtils.TIME_FORMAT_24 : DateUtils.TIME_FORMAT_12;
        var dateFormat = DateUtils.mapDateFormat(dateFormatId);
        var timeFormat = DateUtils.mapTimeFormat(timeFormatId);
        var globals = new FwDict
        {
            ["ASSETS_URL"] = "/assets",
            ["date_format"] = dateFormatId,
            ["time_format"] = timeFormatId,
        };
        var parser = new ParsePage(new ParsePageOptions
        {
            TemplatesRoot = TestHelpers.TemplateRoot(),
            IsLangUpdate = false,
            GlobalsGetter = () => globals,
            DateFormat = dateFormat,
            DateFormatShort = $"{dateFormat} {timeFormat}",
        });

        string Render(string template, string field, DateTime? value, string defaultTime = "") =>
            parser.parse_page("", $"common/form/showform/{template}.html", new FwDict
            {
                ["field"] = field,
                ["value"] = value,
                ["default_time"] = defaultTime,
            });

        var initialDate = new DateTime(2026, 11, 28, 16, 45, 0, DateTimeKind.Utc);
        var blankDefault = use24HourTime ? "09:00" : "9:00 AM";
        var populated = Render("datetime_popup", "scheduled", initialDate, "now");
        var blank = Render("datetime_popup", "new_time", null, blankDefault);
        var dateOnly = Render("date_popup", "due", initialDate.Date);
        var calendar = parser.parse_page("", "common/calendar.html", []);
        var markup = $"""
            <link rel="stylesheet" href="/assets/lib/bootstrap/css/bootstrap.min.css">
            <form id="record" method="post">{populated}{blank}{dateOnly}</form>
            <button id="outside" type="button">Outside calendar</button>
            <script src="/assets/lib/jquery/jquery.min.js"></script>
            <script src="/assets/js/fw.js"></script>
            {calendar}
            """;

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var context = await browser.NewContextAsync(new() { Offline = true, TimezoneId = "UTC" });
        var page = await context.NewPageAsync();
        var appAssets = Path.Combine(TestHelpers.RepoRoot(), "osafw-app/wwwroot/assets");
        var libraryAssets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? appAssets;
        await page.RouteAsync("**/*", route =>
        {
            var url = new Uri(route.Request.Url);
            if (url.Host != "calendar.test")
                return route.AbortAsync();

            return url.AbsolutePath switch
            {
                "/" => route.FulfillAsync(new() { Body = markup, ContentType = "text/html" }),
                "/assets/lib/bootstrap/css/bootstrap.min.css" => route.FulfillAsync(new() { Path = Path.Combine(libraryAssets, "lib/bootstrap/css/bootstrap.min.css") }),
                "/assets/lib/jquery/jquery.min.js" => route.FulfillAsync(new() { Path = Path.Combine(libraryAssets, "lib/jquery/jquery.min.js") }),
                "/assets/js/fw.js" => route.FulfillAsync(new() { Path = Path.Combine(appAssets, "js/fw.js") }),
                "/assets/js/bootstrap-datepicker.js" => route.FulfillAsync(new() { Path = Path.Combine(appAssets, "js/bootstrap-datepicker.js") }),
                "/assets/css/datepicker.css" => route.FulfillAsync(new() { Path = Path.Combine(appAssets, "css/datepicker.css") }),
                _ => route.AbortAsync(),
            };
        });
        await page.Clock.SetFixedTimeAsync("2026-11-28T12:00:00Z");
        await page.GotoAsync("https://calendar.test/");
        await page.WaitForFunctionAsync("() => typeof $ !== 'undefined' && $('#scheduled').closest('.date').data('datepicker')");
        await page.EvaluateAsync("""
            () => {
                window.pickerChanges = [];
                $('#scheduled').on('change', function () { pickerChanges.push(this.value); });
            }
            """);

        async Task ChooseDay(string field, string day)
        {
            await page.Locator($".date:has(#{field}) button").ClickAsync();
            await page.Locator(".datepicker:visible .datepicker-days td.day:not(.old):not(.new)")
                .Filter(new() { HasTextRegex = new Regex($"^{day}$") }).ClickAsync();
        }

        var input = page.Locator("#scheduled");
        var originalTime = use24HourTime ? "16:45" : "4:45 PM";
        var manualTime = use24HourTime ? "20:17" : "8:17 PM";
        var selectedDate = use24HourTime ? "29/11/2026" : "11/29/2026";
        var nextDate = use24HourTime ? "30/11/2026" : "11/30/2026";
        var initialText = $"{initialDate.ToString(dateFormat)} {originalTime}";
        Assert.AreEqual(initialText, await input.InputValueAsync());
        await ChooseDay("scheduled", "29");
        var firstChange = await page.EvaluateAsync<string>("() => pickerChanges[0]");
        var firstSelection = await input.InputValueAsync();

        var manualInput = $"{selectedDate} {manualTime}";
        await input.FillAsync(manualInput);
        await page.Locator("#outside").ClickAsync();
        Assert.AreEqual(manualInput, await input.InputValueAsync());
        await ChooseDay("scheduled", "30");
        await ChooseDay("new_time", "29");
        await ChooseDay("due", "29");

        var values = await page.Locator("#record").EvaluateAsync<string[]>("""
            form => ['scheduled', 'new_time', 'due'].map(name => new FormData(form).get('item[' + name + ']'))
            """);
        Assert.AreEqual($"{selectedDate} {blankDefault}", values[1]);
        Assert.AreEqual(selectedDate, values[2]);
        Assert.AreEqual($"{selectedDate} {originalTime}", firstSelection);
        Assert.AreEqual(firstSelection, firstChange);
        Assert.AreEqual($"{nextDate} {manualTime}", values[0]);
    }

    private static async Task<IPage> FormPage(IBrowser browser, bool isOffline = false, string? timezoneId = null)
    {
        var page = await browser.NewPageAsync(new() { Offline = isOffline, TimezoneId = timezoneId });
        await page.RouteAsync("https://audit.test/**", route => route.FulfillAsync(new() { ContentType = "text/html", Body = """
            <form id="edit" data-check-changes data-autosave>
              <input id="title" name="title"><textarea id="manual" name="manual" data-noautosave></textarea>
              <input id="options-filter" class="on-multi-search" data-noautosave><input id="named-filter" name="tags$search" class="on-multi-search" data-noautosave>
              <span class="form-saved-status"></span>
              <button type="button" class="on-cancel" data-href="#left">Cancel</button>
            </form><button id="outside">Outside</button>
            """ }));
        await page.GotoAsync("https://audit.test/");
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery/jquery.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/js/fw.js") });
        await page.EvaluateAsync("""
            () => {
                window.requests = []; window.confirmations = 0;
                fw.confirm = () => { confirmations++; };
                fw.error = () => {};
                $.fn.ajaxSubmit = function(options) { requests.push({options, values: this.serialize()}); };
                fw.setup_cancel_form_handlers();
                fw.setup_autosave_form_handlers();
            }
            """);
        return page;
    }

    [TestMethod]
    [DataRow("<p><strong>formatted</strong></p>")]
    [DataRow("<html><head><title>Clipboard</title></head><body><p><strong>formatted</strong></p></body></html>")]
    public async Task MarkdownPaste_ConvertsFormattedClipboardHtmlAtTheCursor(string html)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var page = await browser.NewPageAsync();
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var parser = new ParsePage(new ParsePageOptions
        {
            TemplatesRoot = TestHelpers.TemplateRoot(),
            GlobalsGetter = () => new FwDict { ["ASSETS_URL"] = "/assets" }
        });

        await page.RouteAsync("**/*", route => route.AbortAsync());
        await page.RouteAsync("https://markdown.test/assets/lib/**", async route =>
        {
            string relative = new Uri(route.Request.Url).AbsolutePath["/assets/".Length..];
            string type = relative.EndsWith(".css", StringComparison.Ordinal) ? "text/css" : "text/javascript";
            await route.FulfillAsync(new() { ContentType = type, Body = await File.ReadAllTextAsync(Path.Combine(assets, relative)) });
        });
        await page.RouteAsync("https://markdown.test/", route => route.FulfillAsync(new()
        {
            ContentType = "text/html",
            Body = """<textarea id="markdown" class="markdown">Before old after</textarea>"""
        }));
        await page.GotoAsync("https://markdown.test/");
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery/jquery.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/js/fw.js") });
        string editor = parser.parse_page("", "common/markdown_editor.html", []);
        await page.Locator("body").EvaluateAsync("(body, markup) => $(body).append(markup)", editor);
        await page.WaitForFunctionAsync("$('#markdown').data('fw-md-inited') === true");

        var markdown = page.Locator("#markdown");
        await markdown.FocusAsync();
        bool handled = await markdown.EvaluateAsync<bool>("""
            (field, html) => {
                field.setSelectionRange(7, 10);
                const clipboard = new DataTransfer();
                clipboard.setData('text/html', html);
                const paste = new ClipboardEvent('paste', {clipboardData: clipboard, cancelable: true, bubbles: true});
                return !field.dispatchEvent(paste);
            }
            """, html);

        Assert.AreEqual("Before **formatted** after", await markdown.InputValueAsync());
        Assert.IsTrue(handled);
    }

    [TestMethod]
    public async Task ClassicSave_UsesOnlyTheActionOfTheValidButtonClick()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await FormPage(browser);
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var buttons = parser.parse_page("", "common/form/btn_top_save_addnew.html", []);
        await page.EvaluateAsync("""
            buttons => {
                document.body.innerHTML = `${buttons}
                    <iframe name="save-result" hidden></iframe>
                    <form id="FEdit" method="post" action="/save" target="save-result">
                      <input id="page-title" name="item[iname]" required>
                    </form>`;
                window.invalidTitleCount = 0;
                document.querySelector('#page-title').addEventListener('invalid', () => invalidTitleCount++);
            }
            """, buttons);

        const string saveUrl = "https://audit.test/save";
        var postCount = 0;
        await page.RouteAsync(saveUrl, async route =>
        {
            postCount++;
            await route.FulfillAsync(new() { ContentType = "text/html", Body = "<p>Saved</p>" });
        });

        var addNew = page.GetByRole(AriaRole.Button, new() { Name = "Save and Add New", Exact = true });
        await addNew.ClickAsync();
        Assert.AreEqual(1, await page.EvaluateAsync<int>("invalidTitleCount"));
        Assert.AreEqual(0, postCount);

        await page.Locator("#page-title").FillAsync("Sample page");
        var save = page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true });
        var ordinary = await page.RunAndWaitForResponseAsync(() => save.ClickAsync(), response => response.Url == saveUrl);
        Assert.AreEqual("POST", ordinary.Request.Method);
        Assert.AreEqual("item%5Biname%5D=Sample+page", ordinary.Request.PostData);

        var another = await page.RunAndWaitForResponseAsync(() => addNew.ClickAsync(), response => response.Url == saveUrl);
        Assert.AreEqual("item%5Biname%5D=Sample+page&route_return=New", another.Request.PostData);
        Assert.AreEqual(2, postCount);
    }

    [TestMethod]
    public async Task Cancel_WaitsForBlurQueueAndRequestThenLeavesWithoutStaleWarning()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await FormPage(browser);
        await page.Locator("#title").FillAsync("changed");
        await page.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await page.WaitForFunctionAsync("requests.length === 1");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("confirmations"));
        Assert.AreEqual("", await page.EvaluateAsync<string>("location.hash"));
        await page.EvaluateAsync("requests[0].options.success({success:true})");
        await page.WaitForFunctionAsync("location.hash === '#left'");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("confirmations"));
        Assert.IsFalse(await page.EvaluateAsync<bool>("$('#edit').data('is-changed')"));
    }

    [TestMethod]
    public async Task Cancel_FailedSaveAndManualOnlyEditsStillWarn()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await FormPage(browser);
        await page.Locator("#title").FillAsync("changed");
        await page.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await page.WaitForFunctionAsync("requests.length === 1");
        await page.EvaluateAsync("requests[0].options.error({status:500})");
        await page.WaitForFunctionAsync("confirmations === 1");
        Assert.AreEqual("", await page.EvaluateAsync<string>("location.hash"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("$('#edit').data('is-changed')"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("!!$(window).triggerHandler('beforeunload')"));
        await page.CloseAsync();

        page = await FormPage(browser);
        await page.Locator("#manual").FillAsync("manual change");
        await page.Locator("#title").FocusAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await page.WaitForFunctionAsync("confirmations === 1");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("requests.length"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("$('#edit').data('is-changed')"));
    }

    [TestMethod]
    public async Task OptionFiltersStayCleanAndEnhancedSelectChangesStillSave()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await FormPage(browser);
        foreach (var selector in new[] { "#options-filter", "#named-filter" })
        {
            await page.Locator(selector).FillAsync("find option");
            await page.Locator("#title").FocusAsync();
            await page.Locator("#outside").ClickAsync();
            Assert.IsFalse(await page.EvaluateAsync<bool>("$('#edit').data('is-changed') === true"));
            Assert.IsTrue(await page.EvaluateAsync<bool>("!document.querySelector('#edit')._to_autosave"));
        }
        Assert.AreEqual(0, await page.EvaluateAsync<int>("requests.length"));
        await page.EvaluateAsync("$('#edit').trigger('change', [document.querySelector('#manual')])");
        Assert.IsTrue(await page.EvaluateAsync<bool>("$('#edit').data('is-changed')"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("!document.querySelector('#edit')._to_autosave"));
        await page.EvaluateAsync("$('#edit').trigger('change')");
        await page.WaitForFunctionAsync("requests.length === 1");
        Assert.IsTrue(await page.EvaluateAsync<bool>("$('#edit').data('is-changed')"));
    }

    [TestMethod]
    public async Task ClassicCheckboxListSearchMatchesQuotedNamesLiterally()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await FormPage(browser, isOffline: true);
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot(), IsLangUpdate = false });

        string RenderChoices(string field, string label) =>
            parser.parse_page("", "common/form/showform/multi.html", new FwDict
            {
                ["field"] = field,
                ["label"] = label,
                ["multi_datarow"] = new FwList
                {
                    new() { ["id"] = 1, ["iname"] = "Acme \"Blue\"", ["field"] = field, ["is_checked"] = true },
                    new() { ["id"] = 2, ["iname"] = "Acme Blue", ["field"] = field },
                    new() { ["id"] = 3, ["iname"] = "Other choice", ["field"] = field },
                },
            });

        await page.EvaluateAsync("""
            markup => {
                document.querySelector('#edit').insertAdjacentHTML('beforeend', markup);
                fw.setup_handlers();
            }
            """, RenderChoices("choices", "Choices") + RenderChoices("other_choices", "Other choices"));

        var search = page.GetByRole(AriaRole.Textbox, new() { Name = "Filter Choices", Exact = true });
        var groups = page.Locator(".field-multi-value");
        var primary = groups.Nth(0);
        var secondary = groups.Nth(1);
        var visibleLabels = primary.Locator(".form-check:visible label");

        await search.PressSequentiallyAsync("aCmE \"Blue\"");
        var quotedMatches = (await visibleLabels.AllTextContentsAsync()).ToArray();
        Assert.AreEqual(3, await secondary.Locator(".form-check:visible").CountAsync());

        await search.PressAsync("Control+a");
        await search.PressSequentiallyAsync("aCmE");
        CollectionAssert.AreEqual(new[] { "Acme \"Blue\"", "Acme Blue" }, (await visibleLabels.AllTextContentsAsync()).ToArray());
        await search.PressSequentiallyAsync("  ");
        Assert.AreEqual(0, await visibleLabels.CountAsync());

        await search.PressAsync("Control+a");
        await search.PressAsync("Backspace");
        Assert.AreEqual(3, await visibleLabels.CountAsync());
        Assert.IsTrue(await primary.GetByRole(AriaRole.Checkbox, new() { Name = "Acme \"Blue\"", Exact = true }).IsCheckedAsync());
        await page.Locator("#outside").ClickAsync();
        Assert.IsFalse(await page.EvaluateAsync<bool>("$('#edit').data('is-changed') === true"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("!document.querySelector('#edit')._to_autosave"));
        Assert.AreEqual(0, await page.EvaluateAsync<int>("requests.length"));
        CollectionAssert.AreEqual(new[] { "Acme \"Blue\"" }, quotedMatches, string.Join(", ", quotedMatches));
    }

    [TestMethod]
    public async Task RemoteClassicModal_InitializesTheStockAttachmentChooserAndDropArea()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var page = await browser.NewPageAsync();
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var fields = new FwDict
        {
            ["i"] = new FwDict { ["id"] = 7 },
            ["att_upload_url"] = "/fixture-upload",
            ["att_post_prefix"] = "photos"
        };
        string attachment = parser.parse_page("", "common/form/showform/att_files.html", fields);
        await page.RouteAsync("**/*", route => route.AbortAsync());
        await page.RouteAsync("https://modal.test/", route => route.FulfillAsync(new()
        {
            ContentType = "text/html",
            Body = """<a class="on-fw-modal" href="/fixture-form">Open form</a>"""
        }));
        await page.RouteAsync("https://modal.test/fixture-form*", route => route.FulfillAsync(new()
        {
            ContentType = "text/html",
            Body = """<div class="modal-body"><form><input name="XSS" type="hidden" value="fixture-token">""" + attachment + "</form></div>"
        }));
        int uploads = 0;
        await page.RouteAsync("https://modal.test/fixture-upload", route =>
        {
            int id = System.Threading.Interlocked.Increment(ref uploads);
            string name = id == 1 ? "chosen.txt" : "dropped.txt";
            return route.FulfillAsync(new()
            {
                ContentType = "application/json",
                Body = $$"""{"id":{{id}},"iname":"{{name}}","url":"/{{name}}"}"""
            });
        });
        await page.GotoAsync("https://modal.test/");
        await page.AddStyleTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery/jquery.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/js/bootstrap.bundle.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/js/fw.js") });
        await page.EvaluateAsync("() => { fw.setup_file_drop_area(); fw.setup_att_files_upload(); }");
        await page.AddScriptTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/js/fw-modal.js") });

        await page.GetByRole(AriaRole.Link, new() { Name = "Open form" }).ClickAsync();
        var area = page.Locator(".fw-modal .fw-file-drop-area");
        var chooser = await page.RunAndWaitForFileChooserAsync(() => area.Locator(".fake-btn").ClickAsync(), new() { Timeout = 5000 });
        await chooser.SetFilesAsync(new FilePayload { Name = "chosen.txt", MimeType = "text/plain", Buffer = new byte[] { 1 } });
        await page.GetByRole(AriaRole.Link, new() { Name = "chosen.txt" }).WaitForAsync();
        await area.EvaluateAsync("""
            area => {
                const transfer = new DataTransfer();
                transfer.items.add(new File(['draft'], 'dropped.txt'));
                area.dispatchEvent(new DragEvent('drop', {dataTransfer: transfer, bubbles: true, cancelable: true}));
            }
            """);
        await page.GetByRole(AriaRole.Link, new() { Name = "dropped.txt" }).WaitForAsync();

        Assert.AreEqual(2, uploads);
    }

    [TestMethod]
    public async Task SaveResponse_DoesNotAcknowledgeNewerEditsIncludingManualControls()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        foreach (var selector in new[] { "#title", "#manual" })
        {
            var page = await FormPage(browser);
            await page.Locator("#title").FillAsync("first");
            await page.Locator("#outside").ClickAsync();
            await page.WaitForFunctionAsync("requests.length === 1");
            await page.Locator(selector).FillAsync("newer");
            if (selector == "#manual")
            {
                await page.Locator("#title").FocusAsync();
                await page.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
            }
            await page.EvaluateAsync("requests[0].options.success({success:true})");
            Assert.IsTrue(await page.EvaluateAsync<bool>("$('#edit').data('is-changed')"), selector);
            Assert.IsTrue(await page.EvaluateAsync<bool>("!!$(window).triggerHandler('beforeunload')"), selector);
            if (selector == "#title")
            {
                await page.Locator("#outside").ClickAsync();
                await page.WaitForFunctionAsync("requests.length === 2");
                StringAssert.Contains(await page.EvaluateAsync<string>("requests[1].values"), "title=newer");
                await page.EvaluateAsync("requests[1].options.success({success:true})");
                Assert.IsFalse(await page.EvaluateAsync<bool>("$('#edit').data('is-changed')"));
            }
            else
            {
                await page.WaitForFunctionAsync("confirmations === 1");
                Assert.AreEqual(1, await page.EvaluateAsync<int>("requests.length"));
            }
            await page.CloseAsync();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ClassicAttachmentDrop_RespectsTheFileSelectionLimit(bool multiple)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var page = await browser.NewPageAsync();
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var fields = new FwDict { ["i"] = new FwDict { ["id"] = 7 }, ["multiple"] = multiple ? 1 : 0 };
        await page.RouteAsync("**/*", route => route.AbortAsync());
        await page.SetContentAsync(parser.parse_page("", "common/form/showform/att_files.html", fields));
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery/jquery.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/js/fw.js") });
        await page.EvaluateAsync("""
            () => {
                window.dropChanges = [];
                window.dropErrors = [];
                fw.error = message => dropErrors.push(message);
                document.querySelector('input[type=file]').addEventListener('change', event => {
                    dropChanges.push([...event.target.files].map(file => file.name));
                });
                fw.setup_file_drop_area();
            }
            """);

        var area = page.Locator(".fw-file-drop-area");
        const string drop = """
            (area, names) => {
                const transfer = new DataTransfer();
                for (const name of names) transfer.items.add(new File(['draft'], name));
                area.dispatchEvent(new DragEvent('drop', { dataTransfer: transfer, bubbles: true, cancelable: true }));
            }
            """;
        await area.EvaluateAsync(drop, new[] { "first.txt", "second.txt" });
        if (multiple)
        {
            Assert.AreEqual("first.txt,second.txt", await page.EvaluateAsync<string>("dropChanges[0].join(',')"));
            Assert.AreEqual(0, await page.EvaluateAsync<int>("dropErrors.length"));
        }
        else
        {
            Assert.AreEqual("Please drop one file at a time.", await page.EvaluateAsync<string>("dropErrors[0] ?? ''"));
            Assert.AreEqual(0, await page.EvaluateAsync<int>("dropChanges.length"));
            await area.EvaluateAsync(drop, new[] { "single.txt" });
            Assert.AreEqual("single.txt", await page.EvaluateAsync<string>("dropChanges[0].join(',')"));
        }
    }

    [TestMethod]
    [DataRow("Enter")]
    [DataRow("Space")]
    public async Task ClassicAttachmentField_OpensFileChooserFromTheKeyboard(string key)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var page = await browser.NewPageAsync();
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var fields = new FwDict
        {
            ["i"] = new FwDict { ["id"] = 7 },
            ["multiple"] = 1
        };
        string attachment = parser.parse_page("", "common/form/showform/att_files.html", fields);

        await page.RouteAsync("**/*", route => route.AbortAsync());
        await page.SetContentAsync("""<form onsubmit="event.preventDefault(); this.dataset.submitted = 'yes'"><input id="before">""" + attachment + "</form>");
        await page.AddStyleTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery/jquery.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/js/fw.js") });
        await page.EvaluateAsync("fw.setup_file_drop_area()");

        await page.Locator("#before").FocusAsync();
        await page.Keyboard.PressAsync("Tab");
        Assert.IsTrue(await page.EvaluateAsync<bool>("document.activeElement.classList.contains('fake-btn')"));
        Assert.AreEqual("BUTTON", await page.EvaluateAsync<string>("document.activeElement.tagName"));
        var chooser = await page.RunAndWaitForFileChooserAsync(() => page.Keyboard.PressAsync(key), new() { Timeout = 3000 });

        Assert.IsTrue(chooser.IsMultiple);
        Assert.IsNull(await page.Locator("form").GetAttributeAsync("data-submitted"));
    }

    [TestMethod]
    public async Task SortHeaders_SupportEnterAndSpaceWithoutCapturingChildControls()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await FormPage(browser);
        await page.EvaluateAsync("""
            () => {
                document.body.insertAdjacentHTML('beforeend', `<form id="filter" data-list-filter><input name="f[sortby]"><input name="f[sortdir]"></form>
                    <table class="list" data-filter="#filter"><thead><tr data-sortby="title" data-sortdir="asc"><th data-sort="title"><div><span>Title</span></div><input id="nested"></th></tr></thead></table>`);
                window.sorts = [];
                $('#filter').on('submit', e => { e.preventDefault(); sorts.push($('#filter').serialize()); });
                fw.make_table_list($('table.list'));
            }
            """);
        var header = page.Locator("th[data-sort]");
        await header.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await page.Keyboard.PressAsync("Space");
        Assert.AreEqual(2, await page.EvaluateAsync<int>("sorts.length"));
        Assert.AreEqual("descending", await header.GetAttributeAsync("aria-sort")); // A real submission reloads the server sort state.
        await page.Locator("#nested").PressAsync("Space");
        Assert.AreEqual(2, await page.EvaluateAsync<int>("sorts.length"));
        await header.GetByText("Title", new() { Exact = true }).ClickAsync();
        Assert.AreEqual("descending", await header.GetAttributeAsync("aria-sort"));
    }

    [TestMethod]
    [DataRow("radio", "Standard", "Express")]
    [DataRow("yesno", "No", "Yes")]
    public async Task ClassicRadioChoices_ExposeTheFieldNameAndStayKeyboardOperable(string type, string first, string second)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var page = await browser.NewPageAsync();
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var field = new FwDict
        {
            ["type"] = type,
            ["label"] = "Shipping",
            ["field"] = "shipping",
            ["select_options"] = new FwList
            {
                new FwDict { ["id"] = 1, ["iname"] = first, ["field"] = "shipping", ["value"] = 1 },
                new FwDict { ["id"] = 2, ["iname"] = second, ["field"] = "shipping", ["value"] = 1 }
            }
        };
        string form = parser.parse_page("", "common/form/showform/one_fieldgroup.html", field);
        await page.SetContentAsync(form);

        var group = page.GetByRole(AriaRole.Radiogroup, new() { Name = "Shipping", Exact = true });
        Assert.AreEqual(1, await group.CountAsync());
        var start = group.GetByRole(AriaRole.Radio, new() { Name = first, Exact = true });
        var next = group.GetByRole(AriaRole.Radio, new() { Name = second, Exact = true });
        Assert.IsTrue(await start.IsCheckedAsync());
        await start.FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        Assert.IsTrue(await next.IsCheckedAsync());
        Assert.IsFalse(await start.IsCheckedAsync());
    }

    [TestMethod]
    public async Task RemoteClassicModal_InitializesAndDisposesStockAutocomplete()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var context = await browser.NewContextAsync(new() { Offline = true });
        var page = await context.NewPageAsync();
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var field = new FwDict
        {
            ["field"] = "place_id",
            ["type"] = "autocomplete",
            ["autocomplete_url"] = "/fixture-lookup?q="
        };
        string autocomplete = parser.parse_page("", "common/form/showform/one_fieldsel.html", field);
        await page.RouteAsync("**/*", route => route.AbortAsync());
        await page.RouteAsync("https://modal.test/", route => route.FulfillAsync(new()
        {
            ContentType = "text/html",
            Body = """<a class="on-fw-modal" href="/fixture-form" data-fw-modal-namespace-ids="1">Open lookup form</a>"""
        }));
        await page.RouteAsync("https://modal.test/fixture-form*", route => route.FulfillAsync(new()
        {
            ContentType = "text/html",
            Body = """<div class="modal-body"><form>""" + autocomplete
                + """</form><button type="button" data-bs-dismiss="modal">Close</button></div>"""
        }));
        var requests = new System.Collections.Concurrent.ConcurrentQueue<string>();
        await page.RouteAsync("https://modal.test/fixture-lookup?*", route =>
        {
            requests.Enqueue(new Uri(route.Request.Url).Query);
            return route.FulfillAsync(new() { ContentType = "application/json", Body = """["North:::17"]""" });
        });
        await page.RouteAsync("https://modal.test/assets/lib/bootstrap-simple-autocomplete/bootstrap-simple-autocomplete.js",
            route => route.FulfillAsync(new()
            {
                ContentType = "application/javascript",
                Path = Path.Combine(assets, "lib/bootstrap-simple-autocomplete/bootstrap-simple-autocomplete.js")
            }));
        await page.GotoAsync("https://modal.test/");
        await page.AddStyleTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery/jquery.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/js/bootstrap.bundle.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/js/fw.js") });
        await page.EvaluateAsync("() => fw.initAutocompleteInputs(document)");
        await page.AddScriptTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/js/fw-modal.js") });

        var open = page.GetByRole(AriaRole.Link, new() { Name = "Open lookup form" });
        var modal = page.Locator(".fw-modal");
        var input = modal.Locator("input[data-fw-original-id='place_id_iname']");
        async Task SelectLookupInNewModal()
        {
            await open.ClickAsync();
            await Assertions.Expect(input).ToHaveAttributeAsync("aria-autocomplete", "list", new() { Timeout = 5000 });
            await input.EvaluateAsync("e => e.addEventListener('autocomplete', event => e.dataset.chosen = event.detail.value, {once:true})");
            await input.FillAsync("Nor");
            var result = modal.GetByRole(AriaRole.Option, new() { Name = "North:::17" });
            await Assertions.Expect(result).ToBeVisibleAsync();
            await input.PressAsync("Enter");
            Assert.AreEqual("North:::17", await input.InputValueAsync());
            Assert.AreEqual("North:::17", await input.GetAttributeAsync("data-chosen"));
            await Assertions.Expect(result).ToHaveCountAsync(0);
        }

        await SelectLookupInNewModal();
        await page.EvaluateAsync("""
            () => {
                window.disposedAutocompleteInputs = [];
                const destroy = BootstrapSimpleAutocomplete.prototype.destroy;
                BootstrapSimpleAutocomplete.prototype.destroy = function () {
                    window.disposedAutocompleteInputs.push(this.input.dataset.fwOriginalId);
                    destroy.call(this);
                };
            }
            """);
        await modal.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
        await Assertions.Expect(modal).ToHaveCountAsync(0);
        CollectionAssert.AreEqual(new[] { "place_id_iname" }, await page.EvaluateAsync<string[]>("window.disposedAutocompleteInputs"));

        await SelectLookupInNewModal();
        await modal.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
        await Assertions.Expect(modal).ToHaveCountAsync(0);
        CollectionAssert.AreEqual(new[] { "place_id_iname", "place_id_iname" }, await page.EvaluateAsync<string[]>("window.disposedAutocompleteInputs"));
        CollectionAssert.AreEqual(new[] { "?q=Nor", "?q=Nor" }, requests.ToArray());
    }

    [TestMethod]
    public async Task Density_SendsTokenWithoutAContainingFormAndPreservesFormTokenAndReload()
    {
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var session = new TestHelpers.FakeSession();
        session.SetString("XSS", "density-token");
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot(), Session = session, IsLangUpdate = false });
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        foreach (bool isForm in new[] { false, true })
        {
            var state = new FwDict { ["list_user_view"] = new FwDict() };
            int posts = 0;
            var page = await browser.NewPageAsync();
            await page.RouteAsync("**/*", async route =>
            {
                string path = new Uri(route.Request.Url).AbsolutePath;
                if (path == "/jquery.js" || path == "/fw.js")
                {
                    await route.FulfillAsync(new() { Path = path == "/jquery.js" ? Path.Combine(assets, "lib/jquery/jquery.min.js") : Path.Combine(root, "osafw-app/wwwroot/assets/js/fw.js") });
                    return;
                }
                if (route.Request.Method == "POST")
                {
                    Assert.AreEqual("/Admin/Settings/(SaveUserViews)", path);
                    var fields = QueryHelpers.ParseQuery(route.Request.PostData!);
                    Assert.AreEqual("density-token", fields["XSS"].ToString());
                    state["list_user_view"] = new FwDict { ["density"] = fields["density"].ToString() };
                    posts++;
                    await route.FulfillAsync(new() { ContentType = "application/json", Body = "{\"success\":true}" });
                    return;
                }

                string html;
                if (isForm)
                {
                    // A copied form-based list keeps working even when its toolbar has no token attribute.
                    html = parser.parse_page("", "common/list/filter_table_buttons.html", state)
                        + parser.parse_page("", "common/list/form_list.html", state);
                }
                else
                {
                    html = parser.parse_page("/admin/settings/index", "main.html", state);
                }
                html += "<script src='/jquery.js'></script><script src='/fw.js'></script><script>fw.setup_handlers();</script>";
                await route.FulfillAsync(new() { ContentType = "text/html", Body = html });
            });
            await page.GotoAsync("https://density.test/Admin/Settings/");
            Assert.AreEqual(isForm, await page.Locator("table.list").EvaluateAsync<bool>("table => !!table.closest('form')"));
            Assert.IsTrue(await page.Locator("table.list").EvaluateAsync<bool>("table => table.classList.contains('table-sm')"));
            foreach (string density in new[] { "table-dense", "table-normal", "table-sm" })
            {
                var response = await page.RunAndWaitForResponseAsync(() => page.Locator(".on-toggle-density").ClickAsync(), response => response.Request.Method == "POST");
                Assert.IsTrue(response.Ok);
                Assert.IsTrue(await page.Locator("table.list").EvaluateAsync<bool>("(table, density) => table.classList.contains(density)", density));
                await page.ReloadAsync();
                Assert.IsTrue(await page.Locator("table.list").EvaluateAsync<bool>("(table, density) => table.classList.contains(density)", density));
            }
            Assert.AreEqual(3, posts);
            await page.Locator("table.list").EvaluateAsync("table => table.remove()");
            await page.Locator(".on-toggle-density").ClickAsync();
            Assert.AreEqual(3, posts, "A toolbar with no list table must not submit a preference.");
            await page.CloseAsync();
        }
    }

    [TestMethod]
    public async Task StandardFilters_FitNarrowScreensAndKeepDesktopResetText()
    {
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var search = parser.parse_page("", "common/list/fsearch.html", new FwDict());
        var actions = parser.parse_page("", "common/list/filter_actions_static.html", new FwDict());
        var css = File.ReadAllText(Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css"))
            + File.ReadAllText(Path.Combine(root, "osafw-app/wwwroot/assets/css/site.css"));
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        foreach (var width in new[] { 320, 390, 1280 })
        {
            await page.SetViewportSizeAsync(width, 844);
            await page.SetContentAsync($"<style>{css}</style><form data-list-filter class='fw-card m-3'><div class='row form-row'>{search}{actions}</div></form>");
            Assert.IsTrue(await page.Locator(".fw-list-search").EvaluateAsync<bool>("e => e.scrollWidth <= e.clientWidth + 1"));
            var reset = page.GetByRole(AriaRole.Link, new() { Name = "Reset", Exact = true });
            Assert.AreEqual(width >= 576, await reset.Locator(".d-none.d-sm-inline").IsVisibleAsync());
            if (width < 576)
            {
                Assert.IsTrue(await page.Locator("#fs").EvaluateAsync<bool>("e => e.getBoundingClientRect().width >= 100"));
                Assert.IsTrue(await reset.EvaluateAsync<bool>("e => e.getBoundingClientRect().width < 60"));
            }
        }
    }
    [TestMethod]
    [DataRow("pagination.html")]
    [DataRow("pagination_always.html")]
    public async Task ClassicPagination_ExposesAccessibleControlsAndTheCurrentPage(string template)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var page = await browser.NewPageAsync();
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var state = new FwDict
        {
            ["pager"] = FormUtils.getPager(60, 1, 20),
            ["f"] = new FwDict { ["pagesize"] = 20 }
        };
        await page.SetContentAsync(parser.parse_page("", "common/list/" + template, state));

        Assert.AreEqual(1, await page.GetByRole(AriaRole.Link, new() { Name = "Previous Page", Exact = true }).CountAsync());
        Assert.AreEqual(1, await page.GetByRole(AriaRole.Link, new() { Name = "Next Page", Exact = true }).CountAsync());
        Assert.AreEqual("20", await page.GetByRole(AriaRole.Combobox, new() { Name = "Page Size", Exact = true }).InputValueAsync());
        Assert.AreEqual(1, await page.Locator("a[aria-current=page]").CountAsync());
        Assert.AreEqual("2", await page.Locator("a[aria-current=page]").InnerTextAsync());
    }

    [TestMethod]
    public async Task CompactFiltersFitAt320Pixels()
    {
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var markup = parser.parse_page("", "common/list/filter_compact_static.html", new FwDict());
        var css = File.ReadAllText(Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css"))
            + File.ReadAllText(Path.Combine(root, "osafw-app/wwwroot/assets/css/site.css"));
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 320, Height = 844 } });
        await page.SetContentAsync($"<style>{css}</style><main class='px-4'>{markup}</main>");
        Assert.IsTrue(await page.Locator(".fw-list-search").EvaluateAsync<bool>("e => e.scrollWidth <= e.clientWidth + 1"));
        Assert.IsTrue(await page.Locator("#fs").EvaluateAsync<bool>("e => e.getBoundingClientRect().width >= 100"));
    }

    [TestMethod]
    [DataRow("pagination.html")]
    [DataRow("pagination_always.html")]
    public async Task ClassicPaginationWrapsAtNarrowWidths(string template)
    {
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var state = new FwDict
        {
            ["pager"] = FormUtils.getPager(600, 8, 25),
            ["f"] = new FwDict { ["pagesize"] = 25 }
        };
        var markup = parser.parse_page("", "common/list/" + template, state);
        var css = File.ReadAllText(Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css"))
            + File.ReadAllText(Path.Combine(root, "osafw-app/wwwroot/assets/css/site.css"));
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var context = await browser.NewContextAsync(new() { Offline = true });
        var page = await context.NewPageAsync();
        await page.SetViewportSizeAsync(1280, 844);
        await page.SetContentAsync($"<style>{css}</style><main class='px-3'><div class='float-md-end'><div class='d-flex justify-content-md-end'>{markup}</div></div></main>");

        var pager = page.Locator(".pagination");
        Assert.IsTrue(await pager.Locator("li a.page-link").CountAsync() >= 13);
        Assert.AreEqual("25", await pager.Locator("select").InputValueAsync());
        const string rowCount = "e => new Set([...e.children].map(item => item.offsetTop)).size";
        await Assertions.Expect(pager.GetByRole(AriaRole.Link, new() { Name = "9", Exact = true })).ToBeVisibleAsync();
        Assert.AreEqual(1, await pager.EvaluateAsync<int>(rowCount));
        foreach (var width in new[] { 320, 360 })
        {
            await page.SetViewportSizeAsync(width, 844);
            Assert.IsTrue(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth + 1"),
                $"Pagination overflowed at {width}px.");
            Assert.IsTrue(await pager.EvaluateAsync<int>(rowCount) > 1,
                $"Pagination did not wrap at {width}px.");
        }
    }

    [TestMethod]
    public async Task ClassicAutocompleteFilter_KeepsACommaLabelAsOneDraftAndAppliedChoice()
    {
        const string selected = "Sample, North ::: 27";
        const string other = "Other ::: 42";
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        string renderFilter(string applied = "", string display = "") =>
            parser.parse_page("", "common/list/filters/multi_select.html", new FwDict
            {
                ["filter"] = new FwDict
                {
                    ["type"] = "autocomplete",
                    ["field"] = "lookup_id",
                    ["label"] = "Category",
                    ["autocomplete_url"] = "/lookup?q=",
                    ["search_value"] = applied,
                    ["values_csv"] = display,
                },
            });

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        await page.RouteAsync("**/*", async route =>
        {
            var url = new Uri(route.Request.Url);
            if (url.Host != "column-filter.test")
            {
                await route.AbortAsync();
                return;
            }

            switch (url.AbsolutePath)
            {
                case "/":
                    await route.FulfillAsync(new() { ContentType = "text/html", Body = "<!doctype html>" });
                    break;
                case "/lookup":
                    await route.FulfillAsync(new() { ContentType = "application/json", Body = Utils.jsonEncode(new ObjList { selected }) });
                    break;
                case "/assets/lib/bootstrap-simple-autocomplete/bootstrap-simple-autocomplete.js":
                    var vendor = Path.Combine(assets, "lib/bootstrap-simple-autocomplete/bootstrap-simple-autocomplete.js");
                    await route.FulfillAsync(new() { ContentType = "application/javascript", Body = File.ReadAllText(vendor) });
                    break;
                default:
                    await route.AbortAsync();
                    break;
            }
        });
        await page.GotoAsync("https://column-filter.test/");
        await page.SetContentAsync("<form data-list-filter><input type='hidden' name='f[is_search]'>" + renderFilter() + "</form>");
        await page.AddStyleTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery/jquery.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/js/bootstrap.bundle.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/js/fw.js") });
        await page.EvaluateAsync("""
            () => {
                window.submissions = [];
                $('form[data-list-filter]').on('submit', e => {
                    e.preventDefault();
                    submissions.push($('[data-column-filter-json]').val());
                });
                fw.setup_handlers();
            }
            """);
        await page.WaitForSelectorAsync("[data-autocomplete-initialized='1']", new() { State = WaitForSelectorState.Attached });

        var open = page.Locator(".fw-column-filter-summary");
        var input = page.Locator("[data-column-filter-values-text]");
        var hidden = page.Locator("input[name='search[lookup_id]']");
        var apply = page.Locator("[data-column-filter-apply]");
        await open.ClickAsync();
        await input.FillAsync("Sample");
        await page.GetByRole(AriaRole.Option, new() { Name = selected, Exact = true }).ClickAsync();
        Assert.AreEqual(selected, await input.InputValueAsync());
        Assert.AreEqual("", await hidden.InputValueAsync());
        Assert.AreEqual(0, await page.EvaluateAsync<int>("submissions.length"));

        await apply.ClickAsync();
        CollectionAssert.AreEqual(new[] { selected }, await page.EvaluateAsync<string[]>("JSON.parse(submissions[0]).values"));

        var saved = Utils.jsonEncode(new FwDict { ["type"] = "autocomplete", ["values"] = new ObjList { selected, other } });
        await page.EvaluateAsync("markup => document.querySelector('.fw-column-filter').outerHTML = markup", renderFilter(saved, selected + "," + other));
        await page.EvaluateAsync("() => fw.initAutocompleteInputs(document)");
        await open.ClickAsync();
        await apply.ClickAsync();
        CollectionAssert.AreEqual(new[] { selected, other }, await page.EvaluateAsync<string[]>("JSON.parse(submissions[1]).values"));

        await input.FillAsync("31, 42");
        await apply.ClickAsync();
        CollectionAssert.AreEqual(new[] { "31", "42" }, await page.EvaluateAsync<string[]>("JSON.parse(submissions[2]).values"));

        await page.Locator("[data-column-filter-clear]").ClickAsync();
        Assert.AreEqual("", await input.InputValueAsync());
        Assert.AreEqual("", await page.EvaluateAsync<string>("submissions[3]"));
    }

    [TestMethod]
    public async Task ClassicBulkActionsFollowCheckboxesAndHistoryRestoration()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await FormPage(browser);
        var root = TestHelpers.RepoRoot();
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var buttons = parser.parse_page("", "common/list/btn_multidel.html", []);
        await page.AddStyleTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/css/site.css") });
        await page.EvaluateAsync("""
            buttons => {
                document.body.innerHTML = `<form><table class="list"><thead><tr><th><input type="checkbox" class="on-list-chkall" aria-label="All"></th></tr></thead>
                    <tbody><tr><td><input class="multicb" type="checkbox" aria-label="First"></td></tr><tr><td><input class="multicb" type="checkbox" aria-label="Second"></td></tr></tbody></table>${buttons}</form>`;
                fw.setup_handlers();
            }
            """, buttons);
        Assert.IsFalse(await page.Locator("#list-btn-multi").IsVisibleAsync());
        await page.GetByLabel("First").CheckAsync();
        Assert.IsTrue(await page.Locator("#list-btn-multi").IsVisibleAsync());
        Assert.AreEqual("1", await page.Locator(".rows-num").InnerTextAsync());
        await page.GetByLabel("All", new() { Exact = true }).CheckAsync();
        Assert.AreEqual("2", await page.Locator(".rows-num").InnerTextAsync());
        await page.GetByLabel("All", new() { Exact = true }).UncheckAsync();
        Assert.IsFalse(await page.Locator("#list-btn-multi").IsVisibleAsync());
        // Browsers restore persisted input state after the pageshow handlers return.
        await page.EvaluateAsync("() => { window.dispatchEvent(new Event('pageshow')); document.querySelector('.multicb').checked=true; }");
        await Assertions.Expect(page.Locator("#list-btn-multi")).ToBeVisibleAsync();
        Assert.AreEqual("1", await page.Locator(".rows-num").InnerTextAsync());
    }

    [TestMethod]
    public async Task ClassicSaveNewViewRequiresATitleAndAcceptsEnter()
    {
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        var markup = parser.parse_page("/common/list/userviews", "modal.html", []);
        markup = Regex.Replace(markup, @"<script src=""[^""]+""></script>", "");
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync(new() { Offline = true });
        await page.SetContentAsync("<button class='on-create-userviews' type='button'>Save as New View</button>");
        await page.AddStyleTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery/jquery.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/js/bootstrap.bundle.min.js") });
        await page.EvaluateAsync("""
            markup => {
                $('body').append(markup);
                window.savedViewTitles = [];
                $('#modal-custom-cols form').on('submit', function (event) {
                    event.preventDefault();
                    savedViewTitles.push($(this).find('input[name="item[iname]"]').val());
                });
            }
            """, markup);

        await page.GetByRole(AriaRole.Button, new() { Name = "Save as New View" }).ClickAsync();
        var modal = page.Locator("#modal-create-userview");
        await modal.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => savedViewTitles.length"),
            "An empty new-view title must not submit a change to the current view.");

        var title = modal.GetByRole(AriaRole.Textbox, new() { Name = "Title" });
        await title.FillAsync("My columns");
        await title.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => savedViewTitles.length === 1");
        Assert.AreEqual("My columns", await page.EvaluateAsync<string>("() => savedViewTitles[0]"));
    }

    [TestMethod]
    public void ClassicRecordTitlesEscapeNamesAndPreserveFallbackAndCustomTitles()
    {
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        foreach (var template in new[] { "page_header", "page_header_edit" })
        {
            var verb = template == "page_header" ? "View" : "Edit";
            var state = new FwDict { ["id"] = 7, ["title"] = "Configured title", ["i"] = new FwDict { ["iname"] = "<b>Record</b>" } };
            string Heading()
            {
                var html = parser.parse_page("", "common/form/" + template + ".html", state);
                var heading = Regex.Match(html, @"<h1\b[^>]*>([\s\S]*?)</h1>").Groups[1].Value;
                return Regex.Replace(heading, @"\s+", " ").Trim();
            }

            Assert.AreEqual(verb + " &lt;b&gt;Record&lt;/b&gt;", Heading());
            state["record_title"] = "Public name";
            Assert.AreEqual(verb + " Public name", Heading());
            foreach (var name in new[] { "0", "false" })
            {
                state["record_title"] = name;
                Assert.AreEqual(verb + " " + name, Heading());
                state["record_title"] = "";
                state["i"] = new FwDict { ["iname"] = name };
                Assert.AreEqual(verb + " " + name, Heading());
            }
            state["is_hide_record_identity"] = true;
            Assert.AreEqual("Configured title", Heading());
            state["is_hide_record_identity"] = false;
            state["id"] = 0;
            Assert.AreEqual("Configured title", Heading());
            state["id"] = 7;
            state["record_title"] = "";
            state["i"] = new FwDict();
            Assert.AreEqual("Configured title", Heading());
        }

        var custom = parser.parse_page("", "common/form/page_header_custom.html", new FwDict
        {
            ["id"] = 7, ["title"] = "My Profile", ["i"] = new FwDict { ["iname"] = "Person" }
        });
        StringAssert.Contains(custom, ">My Profile</h1>");
        Assert.IsFalse(custom.Contains("Person"));

        foreach (var route in new[] { "/admin/cron/show", "/admin/kbarticles/show" })
        {
            var state = new FwDict { ["id"] = 7, ["is_hide_record_identity"] = route.Contains("kbarticles"), ["i"] = new FwDict { ["iname"] = "Authored record title" } };
            var html = parser.parse_page(route, "main.html", state);
            var heading = Regex.Match(html, @"<h1\b[^>]*>([\s\S]*?)</h1>").Groups[1].Value;
            Assert.AreEqual(route.Contains("kbarticles") ? "Authored record title" : "View Authored record title", Regex.Replace(heading, @"\s+", " ").Trim(), route);
        }
    }

}
