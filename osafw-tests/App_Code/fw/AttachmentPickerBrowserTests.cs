using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace osafw.Tests;

[TestClass, TestCategory("Browser")]
public class AttachmentPickerBrowserTests
{
    private const string ORIGIN = "http://attachment-picker.test";
    private const string UPLOAD_RESULT = """{"id":42,"iname":"retry.txt","url":"/Att/42","is_image":false}""";

    [TestMethod]
    [DataRow("application")]
    [DataRow("http")]
    [DataRow("network")]
    public async Task UploadFailure_RestoresStatusAndAllowsSameFileRetry(string failure)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await PickerPage(browser);
        var attempts = 0;
        var release = new TaskCompletionSource();
        var requests = new List<IRequest>();
        await page.RouteAsync(ORIGIN + "/Admin/Att", async route =>
        {
            requests.Add(route.Request);
            attempts++;
            if (attempts > 1)
            {
                await route.FulfillAsync(new() { ContentType = "application/json", Body = UPLOAD_RESULT });
                return;
            }

            await release.Task;
            if (failure == "network")
            {
                await route.AbortAsync("failed");
            }
            else
            {
                await route.FulfillAsync(new()
                {
                    Status = failure == "http" ? 503 : 200,
                    ContentType = "application/json",
                    Body = """{"error":{"message":"Upload rejected"}}"""
                });
            }
        });

        await ChooseFile(page);
        await page.WaitForFunctionAsync("document.querySelector('.msg-button').style.display === 'none'");
        Assert.IsTrue(await page.Locator(".msg-uploading").IsVisibleAsync());
        Assert.AreEqual(0, await page.EvaluateAsync<int>("selections.length"));
        release.SetResult();
        await page.WaitForFunctionAsync("uploadErrors.length === 1");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("selections.length"));
        Assert.AreEqual(0, await page.EvaluateAsync<int>("modalHides"));
        Assert.IsTrue(await page.Locator(".msg-button").IsVisibleAsync());
        Assert.IsFalse(await page.Locator(".msg-uploading").IsVisibleAsync());
        Assert.AreEqual("", await page.Locator("input[type=file]").InputValueAsync(), "Clearing the native input allows the same file to raise change again.");
        Assert.AreEqual(failure == "network" ? "Server error" : "Upload rejected", await page.EvaluateAsync<string>("uploadErrors[0]"));

        await ChooseFile(page);
        await page.WaitForFunctionAsync("selections.length === 1 && modalHides === 1");
        Assert.AreEqual(2, attempts);
        Assert.AreEqual("[42,\"retry.txt\",\"/Att/42\",false]", await page.EvaluateAsync<string>("JSON.stringify(selections[0])"));
        foreach (var request in requests)
        {
            Assert.AreEqual("POST", request.Method);
            StringAssert.StartsWith(request.Headers["content-type"], "multipart/form-data; boundary=");
            StringAssert.Contains(request.PostData!, "name=\"XSS\"\r\n\r\npicker-token");
            StringAssert.Contains(request.PostData!, "name=\"mode\"\r\n\r\nselect");
            StringAssert.Contains(request.PostData!, "name=\"file1\"; filename=\"retry.txt\"");
            StringAssert.Contains(request.PostData!, "retry contents");
            StringAssert.Contains((await request.AllHeadersAsync())["cookie"], "picker-auth=fixture");
        }
        Assert.IsTrue(await page.Locator(".msg-button").IsVisibleAsync());
        Assert.IsFalse(await page.Locator(".msg-uploading").IsVisibleAsync());
    }

    [TestMethod]
    public async Task Picker_PreservesSuccessfulUploadAndExistingSelection()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await PickerPage(browser);
        await page.RouteAsync(ORIGIN + "/Admin/Att", route => route.FulfillAsync(new() { ContentType = "application/json", Body = UPLOAD_RESULT }));
        await page.Locator("input[type=file]").DispatchEventAsync("change");
        Assert.AreEqual(1, await page.EvaluateAsync<int>("uploadErrors.length"));
        Assert.IsTrue(await page.Locator(".msg-button").IsVisibleAsync());
        Assert.IsFalse(await page.Locator(".msg-uploading").IsVisibleAsync());
        await ChooseFile(page);
        await page.WaitForFunctionAsync("selections.length === 1 && modalHides === 1");
        Assert.AreEqual("[42,\"retry.txt\",\"/Att/42\",false]", await page.EvaluateAsync<string>("JSON.stringify(selections[0])"));

        await page.Locator(".thumbs a").ClickAsync();
        Assert.AreEqual("[7,\"Existing file\",\"/Att/7\",0]", await page.EvaluateAsync<string>("JSON.stringify(selections[1])"));
        Assert.AreEqual(2, await page.EvaluateAsync<int>("modalHides"));
    }

    private static Task ChooseFile(IPage page) => page.Locator("input[type=file]").SetInputFilesAsync(new FilePayload
    {
        Name = "retry.txt",
        MimeType = "text/plain",
        Buffer = Encoding.UTF8.GetBytes("retry contents")
    });

    private static async Task<IPage> PickerPage(IBrowser browser)
    {
        var root = TestHelpers.RepoRoot();
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(root, "osafw-app/wwwroot/assets");
        var session = new TestHelpers.FakeSession();
        session.Set("XSS", Encoding.UTF8.GetBytes("picker-token"));
        var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = TestHelpers.TemplateRoot(), Session = session });
        var markup = parser.parse_page("/admin/att/select", "main.html", new FwDict
        {
            ["att_dr"] = new FwList { new() { ["id"] = 7, ["iname"] = "Existing file", ["url"] = "/Att/7", ["is_image"] = 0 } }
        });
        var page = await browser.NewPageAsync();
        await page.Context.AddCookiesAsync(new[] { new Cookie { Name = "picker-auth", Value = "fixture", Url = ORIGIN } });
        await page.RouteAsync(ORIGIN + "/**", route => route.AbortAsync());
        await page.RouteAsync(ORIGIN + "/picker", route => route.FulfillAsync(new() { ContentType = "text/html", Body = "<div id='modal-att'>" + markup + "</div>" }));
        await page.GotoAsync(ORIGIN + "/picker");
        await page.AddStyleTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/css/bootstrap.min.css") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery/jquery.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/jquery-form/dist/jquery.form.min.js") });
        await page.EvaluateAsync("""
            () => {
                window.uploadErrors = []; window.selections = []; window.modalHides = 0;
                window.fw = { error: message => uploadErrors.push(message) };
                $.fn.modal = function (action) { if (action === 'hide') modalHides++; return this; };
                $('#modal-att').on('select.modal-att', (e, ...args) => selections.push(args));
            }
            """);
        await page.AddScriptTagAsync(new() { Path = Path.Combine(TestHelpers.TemplateRoot(), "admin/att/select/onload.js") });
        return page;
    }
}
