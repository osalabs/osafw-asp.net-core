using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace osafw.Tests;

[TestClass, TestCategory("Browser")]
public class AttachmentPickerDropBrowserTests
{
    private const string ORIGIN = "http://attachment-picker-drop.test";
    private const string RESULT = """{"id":42,"iname":"picked.txt","url":"/Att/42","is_image":0}""";

    [TestMethod]
    public async Task Drop_UsesCurrentMultipartFormAndIgnoresFurtherDropsWhileUploading()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await PickerPage(browser);
        await page.Locator("#modal-att select").SelectOptionAsync("34");
        await page.WaitForFunctionAsync("document.querySelector('#modal-att .thumbs a')?.dataset.id === '34'");
        await BindModal(page);
        var attempts = 0;
        var release = new TaskCompletionSource();
        var request = new TaskCompletionSource<IRequest>();
        await page.RouteAsync(ORIGIN + "/Admin/Att", async route =>
        {
            attempts++;
            request.TrySetResult(route.Request);
            await release.Task;
            await route.FulfillAsync(new() { ContentType = "application/json", Body = RESULT });
        });

        Assert.IsTrue(await Drag(page, "dragover", "#modal-att .modal-title", 1));
        Assert.IsTrue(await Drag(page, "drop", "#modal-att .modal-title", 1));
        await page.WaitForFunctionAsync("!document.querySelector('#modal-att .msg-uploading').classList.contains('d-none')");
        Assert.IsTrue(await Drag(page, "drop", "#modal-att .modal-body", 1, "second.txt"));
        Assert.AreEqual("picked.txt", await page.Locator("#modal-att input[type=file]").EvaluateAsync<string>("input => input.files[0].name"));
        release.SetResult();
        await page.WaitForFunctionAsync("selections.length === 1 && modalHides === 1");
        Assert.AreEqual(1, attempts, "A pending upload and repeated binding must not submit a second file.");
        Assert.AreEqual("[42,\"picked.txt\",\"/Att/42\",0]", await page.EvaluateAsync<string>("JSON.stringify(selections[0])"));
        var uploaded = await request.Task;
        Assert.AreEqual("POST", uploaded.Method);
        StringAssert.StartsWith(uploaded.Headers["content-type"], "multipart/form-data; boundary=");
        StringAssert.Contains(uploaded.PostData!, "name=\"XSS\"\r\n\r\ndrop-token");
        StringAssert.Contains(uploaded.PostData!, "name=\"mode\"\r\n\r\nselect");
        StringAssert.Contains(uploaded.PostData!, "name=\"item[att_categories_id]\"\r\n\r\n34");
        StringAssert.Contains(uploaded.PostData!, "name=\"file1\"; filename=\"picked.txt\"");
        StringAssert.Contains(uploaded.PostData!, "drop contents");
        StringAssert.Contains((await uploaded.AllHeadersAsync())["cookie"], "picker-auth=fixture");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("uploadErrors.length"));
    }

    [TestMethod]
    public async Task Drop_RejectsMultipleFilesAndIgnoresTextAndOtherForms()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await PickerPage(browser);
        var attempts = 0;
        await page.RouteAsync(ORIGIN + "/Admin/Att", async route =>
        {
            attempts++;
            await route.FulfillAsync(new() { ContentType = "application/json", Body = RESULT });
        });

        Assert.IsFalse(await Drag(page, "dragover", "#modal-att .modal-body", 0));
        Assert.IsFalse(await Drag(page, "drop", "#modal-att .modal-body", 0));
        Assert.IsFalse(await Drag(page, "drop", "#unrelated", 1));
        Assert.AreEqual(0, await page.EvaluateAsync<int>("uploadErrors.length"));
        Assert.IsTrue(await Drag(page, "drop", "#modal-att .modal-body", 2));
        Assert.AreEqual(1, await page.EvaluateAsync<int>("uploadErrors.length"));
        Assert.AreEqual(0, await page.EvaluateAsync<int>("selections.length"));
        Assert.AreEqual(0, attempts);
        Assert.AreEqual(0, await page.Locator("#modal-att input[type=file]").EvaluateAsync<int>("input => input.files.length"));
        Assert.AreEqual(0, await page.Locator("#unrelated input").EvaluateAsync<int>("input => input.files.length"));
        Assert.IsTrue(await page.Locator("#modal-att .msg-button").IsVisibleAsync());
    }

    [TestMethod]
    public async Task Picker_PreservesKeyboardFileChooserAndExistingSelection()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await PickerPage(browser);
        var request = new TaskCompletionSource<IRequest>();
        await page.RouteAsync(ORIGIN + "/Admin/Att", async route =>
        {
            request.SetResult(route.Request);
            await route.FulfillAsync(new() { ContentType = "application/json", Body = RESULT });
        });

        var input = page.Locator("#modal-att input[type=file]");
        await input.FocusAsync();
        var chooser = await page.RunAndWaitForFileChooserAsync(() => page.Keyboard.PressAsync("Enter"));
        Assert.IsFalse(chooser.IsMultiple);
        await chooser.SetFilesAsync(new FilePayload { Name = "chosen.txt", MimeType = "text/plain", Buffer = Encoding.UTF8.GetBytes("chooser contents") });
        await page.WaitForFunctionAsync("selections.length === 1 && modalHides === 1");
        StringAssert.Contains((await request.Task).PostData!, "name=\"file1\"; filename=\"chosen.txt\"");
        Assert.AreEqual("[42,\"picked.txt\",\"/Att/42\",0]", await page.EvaluateAsync<string>("JSON.stringify(selections[0])"));
        await page.EvaluateAsync("() => modal_att_open('general', (e, ...args) => selections.push(args))");
        await page.Locator("#modal-att .thumbs a").ClickAsync();
        Assert.AreEqual("[12,\"Existing file\",\"/Att/12\",0]", await page.EvaluateAsync<string>("JSON.stringify(selections[1])"));
        Assert.AreEqual(2, await page.EvaluateAsync<int>("modalHides"));
    }

    private static Task<bool> Drag(IPage page, string eventName, string selector, int files, string filename = "picked.txt") => page.EvaluateAsync<bool>("""
        ([eventName, selector, count, filename]) => {
            const transfer = new DataTransfer();
            if (!count) transfer.setData('text/plain', 'unrelated text');
            for (let i = 0; i < count; i++) transfer.items.add(new File(['drop contents'], i ? 'extra.txt' : filename, {type: 'text/plain'}));
            const event = new DragEvent(eventName, {bubbles: true, cancelable: true, dataTransfer: transfer});
            document.querySelector(selector).dispatchEvent(event);
            return event.defaultPrevented;
        }
        """, new object[] { eventName, selector, files, filename });

    private static async Task BindModal(IPage page)
    {
        var script = File.ReadAllText(Path.Combine(TestHelpers.TemplateRoot(), "admin/att/select/modal.html"));
        script = script[(script.IndexOf("<script>", StringComparison.Ordinal) + 8)..script.LastIndexOf("</script>", StringComparison.Ordinal)];
        await page.AddScriptTagAsync(new() { Content = script });
        await page.EvaluateAsync("() => new Promise(resolve => $(resolve))");
    }

    private static async Task<IPage> PickerPage(IBrowser browser)
    {
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var session = new TestHelpers.FakeSession();
        session.Set("XSS", Encoding.UTF8.GetBytes("drop-token"));
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot(), Session = session });
        var modal = parser.parse_page("", "admin/att/select/modal.html", new FwDict());
        var onload = File.ReadAllText(Path.Combine(TestHelpers.TemplateRoot(), "admin/att/select/onload.js"));
        var page = await browser.NewPageAsync();
        await page.Context.AddCookiesAsync(new[] { new Cookie { Name = "picker-auth", Value = "fixture", Url = ORIGIN } });
        await page.RouteAsync(ORIGIN + "/**", route => route.AbortAsync());
        await page.RouteAsync(ORIGIN + "/fixture", route => route.FulfillAsync(new() { ContentType = "text/html", Body = "<div id='host'></div><form id='unrelated'><input type='file'></form>" }));
        await page.RouteAsync(ORIGIN + "/Admin/Att/(Select)**", route =>
        {
            var category = route.Request.Url.Contains("att_categories_id=34", StringComparison.Ordinal) ? 34 : 12;
            var markup = parser.parse_page("/admin/att/select", "main.html", new FwDict
            {
                ["att_categories_id"] = category,
                ["select_att_categories_id"] = new FwList { new() { ["id"] = 12, ["iname"] = "General" }, new() { ["id"] = 34, ["iname"] = "Other" } },
                ["att_dr"] = new FwList { new() { ["id"] = category, ["iname"] = "Existing file", ["url"] = "/Att/" + category, ["is_image"] = 0 } }
            });
            return route.FulfillAsync(new() { ContentType = "text/html", Body = markup + "<script>" + onload + "</script>" });
        });
        await page.GotoAsync(ORIGIN + "/fixture");
        await page.AddStyleTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css") });
        await page.AddStyleTagAsync(new() { Path = Path.Combine(root, "osafw-app/wwwroot/assets/css/site.css") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery/jquery.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery-form/dist/jquery.form.min.js") });
        await page.EvaluateAsync("""
            () => {
                window.uploadErrors = []; window.selections = []; window.modalHides = 0;
                window.fw = { HTML_LOADING: 'Loading', error: message => uploadErrors.push(message) };
                $.fn.modal = function (action) { if (action === 'hide') modalHides++; return this.toggleClass('show', action === 'show').css('display', action === 'show' ? 'block' : 'none'); };
            }
            """);
        await page.EvaluateAsync("markup => $('#host').html(markup)", modal);
        await page.EvaluateAsync("() => new Promise(resolve => $(resolve))");
        await page.EvaluateAsync("() => modal_att_open('general', (e, ...args) => selections.push(args))");
        await page.WaitForFunctionAsync("document.querySelector('#modal-att input[type=file]') !== null");
        return page;
    }
}
