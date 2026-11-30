using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace osafw.Tests;

[TestClass, TestCategory("Browser")]
public class UsabilityBrowserTests
{
    private static async Task<IPage> FormPage(IBrowser browser)
    {
        var page = await browser.NewPageAsync();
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
