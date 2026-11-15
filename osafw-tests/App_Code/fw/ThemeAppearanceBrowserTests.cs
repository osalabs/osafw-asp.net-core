using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace osafw.Tests;

[TestClass, TestCategory("Browser")]
public class ThemeAppearanceBrowserTests
{
    private static string Styles(int theme)
    {
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        return File.ReadAllText(Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css"))
            + File.ReadAllText(Path.Combine(root, "osafw-app/wwwroot/assets/css/site.css"))
            + (theme == 0 ? "" : File.ReadAllText(Path.Combine(root, $"osafw-app/wwwroot/assets/css/theme{theme}.css")));
    }

    private static string Form()
    {
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot() });
        return "<form class='fw-card' style='background:var(--fw-pane-bg)'>"
            + "<div>" + parser.parse_page("", "common/form/showform/input.html", new FwDict { ["field"] = "title", ["required"] = true }) + "</div>"
            + parser.parse_page("", "common/form/showform/select.html", new FwDict { ["field"] = "choice", ["is_option_empty"] = true })
            + parser.parse_page("", "common/form/showform/textarea.html", new FwDict { ["field"] = "notes" })
            + "<input id='check' type='checkbox' class='form-check-input'>"
            + "<button type='button' class='btn btn-primary' id='primary'>Save</button>"
            + "<button type='button' class='btn btn-default' id='secondary'>Cancel</button>"
            + "<a href='#' id='link'>Record name</a>"
            + "<table class='table list'><thead><tr><th id='sort' data-sort='title' tabindex='0'>Title</th>"
            + "<th id='active-sort' data-sort='date' class='active-sort' tabindex='0'>Date</th></tr></thead></table>"
            + "<div style='position:relative'><button type='button' class='fw-filter-toggle' id='filter' aria-label='Filters'></button></div></form>";
    }

    // Check rendered colors rather than locking a particular theme palette.
    private const string CONTRAST = """
        ({ selector, property, adjacent }) => {
            const rgb = color => color.match(/[\d.]+/g).slice(0, 3).map(Number);
            const luminance = color => rgb(color).map(x => {
                x /= 255;
                return x <= 0.04045 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4;
            }).reduce((sum, x, i) => sum + x * [0.2126, 0.7152, 0.0722][i], 0);
            const element = document.querySelector(selector);
            const first = luminance(getComputedStyle(element)[property]);
            let surface = adjacent ? document.querySelector(adjacent) : element;
            while (surface.parentElement && getComputedStyle(surface).backgroundColor === 'rgba(0, 0, 0, 0)') surface = surface.parentElement;
            const second = luminance(getComputedStyle(surface).backgroundColor);
            return (Math.max(first, second) + 0.05) / (Math.min(first, second) + 0.05);
        }
        """;

    [TestMethod]
    public async Task ThemesKeepControlsAndActionTextDistinguishableInBothModes()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();

        foreach (var theme in new[] { 0, 10, 20, 30 })
        {
            foreach (var mode in new[] { "light", "dark" })
            {
                await page.SetContentAsync($"<html data-bs-theme='{mode}'><head><style>{Styles(theme)}</style></head><body>{Form()}</body></html>");
                foreach (var selector in new[] { "#title", "#choice", "#notes", "#check" })
                {
                    foreach (var surface in new[] { "form", "body" })
                    {
                        var edge = await page.EvaluateAsync<double>(CONTRAST, new { selector, property = "borderTopColor", adjacent = surface });
                        Assert.IsTrue(edge >= 3, $"Theme {theme}/{mode} {selector} edge against {surface}: {edge}");
                    }
                    await page.Locator(selector).FocusAsync();
                    var contrast = await page.EvaluateAsync<double>(CONTRAST, new { selector, property = "outlineColor", adjacent = "form" });
                    Assert.IsTrue(contrast >= 3, $"Theme {theme}/{mode} {selector} focus: {contrast}");
                    Assert.AreEqual("solid", await page.Locator(selector).EvaluateAsync<string>("e => getComputedStyle(e).outlineStyle"));
                    await page.Locator(selector).BlurAsync();
                }

                foreach (var selector in new[] { "#primary", "#secondary", "#link" })
                {
                    var contrast = await page.EvaluateAsync<double>(CONTRAST, new { selector, property = "color", adjacent = selector == "#link" ? "form" : null });
                    Assert.IsTrue(contrast >= 4.5, $"Theme {theme}/{mode} {selector} text: {contrast}");
                }

                await page.Keyboard.PressAsync("Tab");
                foreach (var selector in new[] { "#primary", "#secondary", "#sort", "#active-sort", "#filter" })
                {
                    await page.Locator(selector).FocusAsync();
                    var adjacent = selector.Contains("sort") ? selector : "form";
                    var contrast = await page.EvaluateAsync<double>(CONTRAST, new { selector, property = "outlineColor", adjacent });
                    Assert.IsTrue(contrast >= 3, $"Theme {theme}/{mode} {selector} keyboard focus: {contrast}");
                    await Assertions.Expect(page.Locator(selector)).ToHaveCSSAsync("outline-style", "solid");
                    await Assertions.Expect(page.Locator(selector)).ToHaveCSSAsync("outline-width", "2px");
                }
            }
        }
    }

    [TestMethod]
    public async Task DashboardTitlesAndPrimarySeriesRemainReadableOnThemePanels()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        foreach (var theme in new[] { 0, 10, 20, 30 })
        {
            var parser = new ParsePage(new ParsePageOptions
            {
                TemplatesRoot = TestHelpers.TemplateRoot(),
                GlobalsGetter = () => new FwDict { ["ui_theme"] = theme.ToString() }
            });
            var title = parser.parse_page("", "main/index/pane_title.html", new FwDict { ["title"] = "Activity" });
            var script = parser.parse_page("", "main/index/head.js", []);
            foreach (var mode in new[] { "light", "dark" })
            {
                var page = await browser.NewPageAsync();
                await page.SetContentAsync($"<html data-bs-theme='{mode}'><head><style>{Styles(theme)}</style></head><body>"
                    + "<section class='dashboard-card' style='background:var(--fw-pane-bg)'>" + title + "<span id='series'>Series</span><span id='chart-label'>Label</span></section></body></html>");
                await page.AddScriptTagAsync(new() { Content = script });
                await page.EvaluateAsync("""
                    () => {
                        document.querySelector('#series').style.color = window.dashboardChartConfig.themeColor;
                        document.querySelector('#chart-label').style.color = window.dashboardChartConfig.bodyColor;
                    }
                    """);
                foreach (var selector in new[] { ".pane-title", "#chart-label", "#series" })
                {
                    var contrast = await page.EvaluateAsync<double>(CONTRAST, new { selector, property = "color", adjacent = "section" });
                    Assert.IsTrue(contrast >= (selector == "#series" ? 3 : 4.5), $"Theme {theme}/{mode} dashboard {selector}: {contrast}");
                }
                await page.CloseAsync();
            }
        }
    }

    [TestMethod]
    public async Task EnhancedControlsKeepContrastAfterTheirProductionIncludesLoad()
    {
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        string Include(string name) => File.ReadAllText(Path.Combine(TestHelpers.TemplateRoot(), "common", name + ".html"))
            .Replace("<~GLOBAL[ASSETS_URL]>", "/assets").Replace("<~GLOBAL[SITE_VERSION]>", "test");
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        var html = "";
        await page.RouteAsync("**/*", async route =>
        {
            var uri = new Uri(route.Request.Url);
            if (uri.Host != "theme-tests.invalid") { await route.AbortAsync(); return; }
            if (uri.AbsolutePath == "/") { await route.FulfillAsync(new() { ContentType = "text/html", Body = html }); return; }
            if (!uri.AbsolutePath.StartsWith("/assets/")) { await route.AbortAsync(); return; }
            var relative = uri.AbsolutePath[8..];
            var assetRoot = relative == "js/fw.js" ? Path.Combine(root, "osafw-app/wwwroot/assets") : assets;
            var file = Path.GetFullPath(Path.Combine(assetRoot, relative));
            if (!file.StartsWith(Path.GetFullPath(assetRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { await route.AbortAsync(); return; }
            await route.FulfillAsync(new() { Path = file, ContentType = relative.EndsWith(".css") ? "text/css" : "text/javascript" });
        });
        foreach (var theme in new[] { 0, 10, 20, 30 })
        {
            foreach (var mode in new[] { "light", "dark" })
            {
                html = $"<html data-bs-theme='{mode}'><head><style>{Styles(theme)}</style>"
                    + "<link rel='stylesheet' href='/assets/lib/vueform-multiselect/themes/default.css'></head><body>"
                    + """
                    <form style="background:var(--fw-pane-bg)">
                        <select id="enhanced" class="selectpicker" data-live-search="true"><option>One</option></select>
                        <select id="disabled" class="selectpicker" disabled><option>Disabled</option></select>
                        <textarea id="markdown" class="form-control markdown">Notes</textarea>
                        <div id="custom-select" style="--ms-border-color:rgb(12,34,56);--ms-bg:rgb(240,241,242);--ms-ring-color:rgb(50,60,70);--ms-ring-width:3px">
                            <div id="vue-select"></div>
                        </div>
                    </form>
                    <script src="/assets/lib/jquery/jquery.min.js"></script>
                    <script src="/assets/lib/bootstrap/js/bootstrap.bundle.min.js"></script>
                    <script src="/assets/js/fw.js"></script>
                    <script type="importmap">{"imports":{"vue":"/assets/lib/vue/vue.esm-browser.js"}}</script>
                    <script type="module">
                        import {createApp} from 'vue';
                        import Multiselect from '/assets/lib/vueform-multiselect/dist/multiselect.js';
                        createApp({components:{Multiselect}, template:'<Multiselect :options="[\'One\']" />'}).mount('#vue-select');
                    </script>
                    """
                    + Include("bootstrap_select") + Include("markdown_editor") + "</body></html>";
                await page.GotoAsync($"https://theme-tests.invalid/?theme={theme}&mode={mode}");
                await page.Locator(".md-editor").WaitForAsync();
                await page.Locator("#enhanced + .dropdown-toggle").WaitForAsync();
                await page.Locator(".multiselect").WaitForAsync();
                foreach (var selector in new[] { "#enhanced + .dropdown-toggle", ".md-editor" })
                {
                    var contrast = await page.EvaluateAsync<double>(CONTRAST, new { selector, property = "borderTopColor", adjacent = "form" });
                    Assert.IsTrue(contrast >= 3, $"Theme {theme}/{mode} enhanced {selector} edge: {contrast}");
                }
                foreach (var selector in new[] { "#enhanced + .dropdown-toggle", "#markdown" })
                {
                    await page.Locator(selector).FocusAsync();
                    var contrast = await page.EvaluateAsync<double>(CONTRAST, new { selector, property = "outlineColor", adjacent = "form" });
                    Assert.IsTrue(contrast >= 3, $"Theme {theme}/{mode} enhanced {selector} focus: {contrast}");
                    await Assertions.Expect(page.Locator(selector)).ToHaveCSSAsync("outline-style", "solid");
                    await Assertions.Expect(page.Locator(selector)).ToHaveCSSAsync("outline-width", "2px");
                }
                await Assertions.Expect(page.Locator("#disabled + .dropdown-toggle")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("disabled"));
                await page.Locator("#disabled + .dropdown-toggle").FocusAsync();
                await Assertions.Expect(page.Locator("#disabled + .dropdown-toggle")).ToHaveCSSAsync("outline-width", "0px");
                var restingBorder = await page.Locator("#enhanced + .dropdown-toggle").EvaluateAsync<string>("e => getComputedStyle(e).borderTopColor");
                foreach (var state in new[] { "is-invalid", "is-valid" })
                {
                    await page.Locator("#enhanced").EvaluateAsync("(e, state) => { e.parentElement.classList.remove('is-valid', 'is-invalid'); e.parentElement.classList.add(state); }", state);
                    await page.Locator("#enhanced + .dropdown-toggle").FocusAsync();
                    await Assertions.Expect(page.Locator("#enhanced + .dropdown-toggle")).Not.ToHaveCSSAsync("border-top-color", restingBorder);
                }
                await Assertions.Expect(page.Locator(".multiselect")).ToHaveCSSAsync("border-top-color", "rgb(12, 34, 56)");
                await Assertions.Expect(page.Locator(".multiselect")).ToHaveCSSAsync("background-color", "rgb(240, 241, 242)");
                await Assertions.Expect(page.Locator(".multiselect")).ToHaveCSSAsync("--ms-ring-color", "rgb(50,60,70)");
                await Assertions.Expect(page.Locator(".multiselect")).ToHaveCSSAsync("--ms-ring-width", "3px");
            }
        }
        Assert.IsEmpty(errors, string.Join("; ", errors));
    }

    [TestMethod]
    public async Task StrongerControlEdgesPreserveValidationAndCheckedStates()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();
        foreach (var theme in new[] { 0, 10, 20, 30 })
        {
            foreach (var mode in new[] { "light", "dark" })
            {
                await page.SetContentAsync($"<html data-bs-theme='{mode}'><head><style>{Styles(theme)}</style></head><body>{Form()}</body></html>");
                await page.Locator("#check").CheckAsync();
                Assert.IsTrue(await page.Locator("#check").IsCheckedAsync());
                var checkedBorder = await page.Locator("#check").EvaluateAsync<string>("e => getComputedStyle(e).borderTopColor");
                var checkedFill = await page.Locator("#check").EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor");
                Assert.AreEqual(checkedFill, checkedBorder, $"Theme {theme}/{mode}: checked state");

                foreach (var state in new[] { "is-invalid", "is-valid", "was-validated", "has-danger" })
                {
                    var expected = await page.EvaluateAsync<string>("""
                        state => {
                            const input = document.getElementById('title');
                            input.className = 'form-control' + (state === 'was-validated' || state === 'has-danger' ? '' : ' ' + state);
                            input.form.classList.toggle('was-validated', state === 'was-validated');
                            input.parentElement.classList.toggle('has-danger', state === 'has-danger');
                            input.focus();
                            const probe = document.createElement('span');
                            probe.style.color = 'var(--bs-form-' + (state === 'is-valid' ? 'valid' : 'invalid') + '-border-color)';
                            input.parentElement.append(probe);
                            const expected = getComputedStyle(probe).color;
                            probe.remove();
                            return expected;
                        }
                        """, state);
                    await Assertions.Expect(page.Locator("#title")).ToHaveCSSAsync("border-top-color", expected);
                }
            }
        }
    }
}
