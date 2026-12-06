using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace osafw.Tests;

[TestClass]
public class ClassicFormBrowserTests
{
    [TestMethod, TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AutocompleteLabelNamesAndFocusesVisibleTextbox(bool isLookupByValue)
    {
        var parser = new ParsePage(new ParsePageOptions
        {
            TemplatesRoot = Path.Combine(TestHelpers.RepoRoot(), "osafw-app/App_Data/template"),
        });
        var autocomplete = new FwDict
        {
            ["field"] = "dict_link_auto_id", ["type"] = "autocomplete", ["label"] = "DemoDicts Autocomplete",
            ["lookup_by_value"] = isLookupByValue, ["value"] = "Example dictionary", ["required"] = true,
            ["autocomplete_url"] = "/Admin/Demos/(Autocomplete)?q=", ["attrs_control"] = "readonly",
            ["errors"] = new FwList { new FwDict { ["code"] = "REQUIRED", ["text"] = "Choose a dictionary" } },
        };
        var ordinary = new FwDict { ["field"] = "iname", ["type"] = "input", ["label"] = "Name", ["value"] = "Example" };
        string Render(FwDict field) => parser.parse_page("/common/form/showform", "one_field.html", field);

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true, Channel = "chromium" });
        await using var context = await browser.NewContextAsync(new() { Offline = true });
        await context.RouteAsync("**/*", route => route.AbortAsync());
        var page = await context.NewPageAsync();
        await page.SetContentAsync("<form>" + Render(ordinary) + Render(autocomplete) + "</form>");

        var name = page.GetByRole(AriaRole.Textbox, new() { Name = "Name", Exact = true });
        Assert.AreEqual(1, await name.CountAsync(), "Ordinary input labels must retain their association.");
        await page.Locator("label").Filter(new() { HasText = "Name" }).ClickAsync();
        Assert.IsTrue(await name.EvaluateAsync<bool>("e => e === document.activeElement"));

        var hidden = page.Locator("input#dict_link_auto_id");
        Assert.AreEqual("hidden", await hidden.GetAttributeAsync("type"));
        Assert.AreEqual("item[dict_link_auto_id]", await hidden.GetAttributeAsync("name"));
        Assert.AreEqual("", await hidden.InputValueAsync());
        var visible = page.Locator("#dict_link_auto_id_iname");
        Assert.AreEqual("item[dict_link_auto_id_iname]", await visible.GetAttributeAsync("name"));
        Assert.AreEqual("Example dictionary", await visible.InputValueAsync());
        Assert.AreEqual("/Admin/Demos/(Autocomplete)?q=", await visible.GetAttributeAsync("data-autocomplete"));
        Assert.IsTrue(await visible.EvaluateAsync<bool>("e => e.required && e.readOnly"));
        Assert.AreEqual("Choose a dictionary", await page.Locator(".err-REQUIRED").InnerTextAsync());

        var failures = new List<string>();
        var namedTextbox = page.GetByRole(AriaRole.Textbox, new() { Name = "DemoDicts Autocomplete", Exact = true });
        if (await namedTextbox.CountAsync() != 1)
        {
            failures.Add("Visible autocomplete textbox has no accessible label.");
        }

        await page.Locator("label").Filter(new() { HasText = "DemoDicts Autocomplete" }).ClickAsync();
        if (!await visible.EvaluateAsync<bool>("e => e === document.activeElement"))
        {
            failures.Add("Clicking the autocomplete label does not focus its visible textbox.");
        }

        autocomplete["is_edit_readonly_active"] = true;
        await page.SetContentAsync(Render(autocomplete));
        Assert.AreEqual(0, await page.Locator("input").CountAsync(), "Framework read-only rendering must suppress editable controls.");
        Assert.AreEqual("Example dictionary", await page.Locator(".fw-edit-readonly").InnerTextAsync());
        Assert.IsEmpty(failures, string.Join(" ", failures));
    }
}
