using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace osafw.Tests;

[TestClass]
public class VueInteractionBrowserTests
{
    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task BulkAndDetailDeleteRequireConfirmation()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-btn-multi></list-btn-multi><view-header></view-header>");
        await page.EvaluateAsync("""
            () => {
                testStore.list_rows=[{id:7,status:0}]; testStore.hchecked_rows={7:true};
                testStore.current_id=7; testStore.edit_data={i:{id:7,status:0}};
                testStore.uioptions.list.btnMulti={isDelete:true,buttons:[]};
                window.deletes=0; window.prompts=[]; window.isConfirmed=false;
                window.confirm=async (message, options) => { prompts.push({message,options}); return isConfirmed; };
                testStore.deleteCheckedRows=async () => { deletes++; };
                testStore.deleteRow=async () => { deletes++; return false; };
            }
            """);
        var bulk = page.Locator("#list-btn-multi button.btn-danger");
        var detail = page.Locator(".page-header-actions-extra a").Filter(new() { HasTextRegex = new Regex("^(?:Permanent )?Delete$") });
        await bulk.ClickAsync();
        await detail.ClickAsync();
        Assert.AreEqual(0, await page.EvaluateAsync<int>("deletes"));
        Assert.AreEqual(2, await page.EvaluateAsync<int>("prompts.length"));
        await page.EvaluateAsync("isConfirmed=true");
        await bulk.ClickAsync();
        await detail.ClickAsync();
        Assert.AreEqual(2, await page.EvaluateAsync<int>("deletes"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("prompts.every(p => p.options.buttons[0].class === 'btn-danger' && p.options.focus === 1)"));
        await page.EvaluateAsync("() => { testStore.edit_data.i.status=127; testStore.access_level=100; isConfirmed=false; }");
        await detail.ClickAsync();
        StringAssert.Contains(await page.EvaluateAsync<string>("prompts.at(-1).message"), "Permanently");
        Assert.IsFalse(await page.EvaluateAsync<bool>("prompts.some(p => p.message.includes(String.fromCharCode(96)))"));
        Assert.AreEqual(2, await page.EvaluateAsync<int>("deletes"));
        await page.EvaluateAsync("() => { window.confirm=async () => { testStore.current_id=8; return true; }; }");
        await detail.ClickAsync();
        Assert.AreEqual(2, await page.EvaluateAsync<int>("deletes"));
        await page.EvaluateAsync("() => { window.confirm=async () => { testStore.hchecked_rows={}; return true; }; }");
        await bulk.ClickAsync();
        Assert.AreEqual(2, await page.EvaluateAsync<int>("deletes"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task FiltersFitMobileAndKeepDesktopResetText()
    {
        var browser = await Browser();
        var page = await Page(browser, "<main class='px-4'><list-filters></list-filters></main>");
        await page.EvaluateAsync("() => testStore.uioptions.list.filters={s:{placeholder:'Search'},print:true,export:true}");
        foreach (var width in new[] { 320, 390, 1280 })
        {
            await page.SetViewportSizeAsync(width, 844);
            Assert.IsTrue(await page.Locator(".fw-list-search").EvaluateAsync<bool>("e => e.scrollWidth <= e.clientWidth + 1"));
            Assert.IsTrue(await page.Locator("#list-filters-s").EvaluateAsync<bool>("e => e.getBoundingClientRect().width >= 100"));
            Assert.AreEqual(width >= 576, await page.Locator(".on-filter-reset .d-none.d-sm-inline").IsVisibleAsync());
            Assert.AreEqual(width >= 576, await page.Locator(".on-print .d-none.d-sm-inline").IsVisibleAsync());
        }
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("America/Chicago", "UTC", "2026-11-30T00:30:00Z", "2026-11-30", "2026-11-24", "2026-11-01")]
    [DataRow("America/Los_Angeles", "America/Chicago", "2026-07-01T05:30:00Z", "2026-07-01", "2026-06-25", "2026-06-02")]
    [DataRow("America/Chicago", null, "2026-11-30T00:30:00Z", "2026-11-29", "2026-11-23", "2026-10-31")]
    [DataRow("America/Chicago", "Invalid/Profile", "2026-11-30T00:30:00Z", "2026-11-30", "2026-11-24", "2026-11-01")]
    public async Task VueDateShortcuts_UseProfileCalendarAndApplyAbsoluteDraft(string browserZone, string? profileZone,
        string instant, string today, string weekFrom, string monthFrom)
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-table></list-table>",
            isRealAutocompleteFilter: true, timezoneId: browserZone);
        await page.Clock.SetFixedTimeAsync(instant);
        await page.EvaluateAsync("""
            profileZone => {
                testStore.is_initial_load = false;
                testStore.is_list_search_open = true;
                testStore.list_headers = [{field_name: 'event_utc', field_name_visible: 'Event', search_value: '',
                    filter: {type: 'date_range', quick_timezone: profileZone}}];
                window.appliedDates = [];
                testStore.api.get = async (_, options) => { appliedDates.push(options.query['search[event_utc]']); return {}; };
            }
            """, profileZone);
        await page.Locator(".fw-column-filter-summary").ClickAsync();

        var dates = page.Locator(".fw-column-filter-menu input[type='date']");
        foreach (var (label, start) in new[] { ("Today", today), ("Week", weekFrom), ("30", monthFrom) })
        {
            await page.GetByRole(AriaRole.Button, new() { Name = label, Exact = true }).ClickAsync();
            Assert.AreEqual(start, await dates.Nth(0).InputValueAsync());
            Assert.AreEqual(today, await dates.Nth(1).InputValueAsync());
        }

        await dates.Nth(0).FillAsync(weekFrom);
        Assert.AreEqual(0, await page.EvaluateAsync<int>("appliedDates.length"));
        Assert.AreEqual("", await page.EvaluateAsync<string>("testStore.list_headers[0].search_value"));
        await page.Locator("[data-column-filter-apply]").ClickAsync();
        await page.WaitForFunctionAsync("appliedDates.length === 1");
        var payload = Utils.jsonDecodeDict(await page.EvaluateAsync<string>("appliedDates[0]"))!;
        Assert.HasCount(3, payload);
        Assert.AreEqual("date_range", payload["type"]);
        Assert.AreEqual(weekFrom, payload["from"]);
        Assert.AreEqual(today, payload["to"]);
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task ReadOnlyYesNoListCellsDisplayLabelsAndPreserveOtherValues()
    {
        var browser = await Browser();
        var page = await Page(browser, "<table><tbody><list-table-row v-for='row in fwStore.list_rows' :key='row.id' :row='row'></list-table-row></tbody></table>", isRealListCells: true);
        await page.EvaluateAsync("""
            async () => {
                const values = [0, '0', false, 'false', 1, '1', true, 'true', '', null, 'other', 2, 'True', 'False', 'TRUE', 'FALSE', ' 1 '];
                const fields = [
                    {field:'enabled',type:'yesno'},
                    {field:'numeric',type:'number'},
                    {field:'custom',type:'yesno'}
                ];
                window.originalRows = values.map((value, index) => ({id:String(index + 1), enabled:value, numeric:value, custom:value}));
                testStore.uioptions.list.table.rowButtons = false;
                testStore.api.get = async () => ({
                    showform_fields: fields,
                    list_headers: fields.map(def => ({field_name:def.field,field_name_visible:def.field})),
                    list_rows: structuredClone(originalRows),
                    view_list_custom: {custom:true}
                });
                testStore.cellFormatter = row => 'custom:' + String(row.custom ?? '');
                await testStore.loadIndex();
            }
            """);
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.list_headers[0].input_type === 'yesno'"),
            "Normal list loading must carry form metadata to the read-only row.");
        await Assertions.Expect(page.Locator("td[data-fw-column='enabled']").First).ToHaveTextAsync("No");
        CollectionAssert.AreEqual(new[] { "No", "No", "No", "No", "Yes", "Yes", "Yes", "Yes", "", "", "other", "2", "Yes", "No", "Yes", "No", " 1 " },
            new List<string>(await page.Locator("td[data-fw-column='enabled'] .ro").AllTextContentsAsync()));
        var rawValues = await page.Locator("td[data-fw-column='numeric'] .ro").AllTextContentsAsync();
        CollectionAssert.AreEqual(new[] { "0", "0", "false", "false", "1", "1", "true", "true", "", "", "other", "2", "True", "False", "TRUE", "FALSE", " 1 " },
            new List<string>(rawValues));
        await Assertions.Expect(page.Locator("td[data-fw-column='custom']").First).ToHaveTextAsync("custom:0");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => JSON.stringify(testStore.list_rows) === JSON.stringify(originalRows)"), "List formatting must preserve raw row values.");

        await page.EvaluateAsync("""
            () => {
                testStore.canAction = () => true;
                testStore.saveCell = () => {};
                testStore.is_list_edit = true;
            }
            """);
        var checkbox = page.Locator("#cell-1-enabled");
        await checkbox.CheckAsync();
        Assert.AreEqual("1", await page.EvaluateAsync<string>("() => testStore.list_rows[0].enabled"));
        await checkbox.UncheckAsync();
        Assert.AreEqual("0", await page.EvaluateAsync<string>("() => testStore.list_rows[0].enabled"));
        await page.EvaluateAsync("() => testStore.is_list_edit = false");
        await Assertions.Expect(page.Locator("td[data-fw-column='enabled']").First).ToHaveTextAsync("No");
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task GeneratedBooleanShowFieldsRenderYesNoAndPreserveNullableAndOrdinaryFields()
    {
        var fw = TestHelpers.CreateFw();
        var config = new FwDict();
        new DevCodeGen(fw).updateControllerConfig(new FwDict
        {
            ["model_name"] = "GeneratedBooleanWidgets",
            ["table"] = "generated_boolean_widgets",
            ["is_fw"] = true,
            ["controller"] = new FwDict { ["url"] = "/Admin/GeneratedBooleanWidgets", ["type"] = "vue" },
            ["fields"] = new FwList
            {
                new FwDict { ["name"] = "approved", ["fw_type"] = "int", ["fw_subtype"] = "bit", ["is_nullable"] = false },
                new FwDict { ["name"] = "reviewed", ["fw_type"] = "int", ["fw_subtype"] = "boolean", ["is_nullable"] = false },
                new FwDict { ["name"] = "maybe_approved", ["fw_type"] = "int", ["fw_subtype"] = "bit", ["is_nullable"] = true },
                new FwDict { ["name"] = "quantity", ["fw_type"] = "int", ["fw_subtype"] = "int", ["is_nullable"] = false },
                new FwDict { ["name"] = "is_legacy", ["fw_type"] = "int", ["fw_subtype"] = "int", ["is_nullable"] = false }
            },
            ["foreign_keys"] = new FwList()
        }, config);
        var demoConfig = DevEntityBuilder.loadJson<FwDict>(Path.Combine(RepoRoot, "osafw-app/App_Data/template/admin/demosvue/config.json"));
        foreach (FwDict field in (FwList)demoConfig["show_fields_details"]!)
        {
            if (field["field"].toStr() == "is_checkbox")
                ((FwList)config["show_fields"]!).Add(new FwDict(field));
        }
        var page = await Page(await Browser(), """
            <main>
                <form-one-def v-for="(def,index) in fwStore.treeTabbedShowFields" :key="index"
                              :form="fwStore.edit_data" :def="def" :lookups="fwStore.lookups" />
            </main>
            """);
        await page.EvaluateAsync("""
            async config => {
                testStore.current_screen='view';
                testStore.show_fields=config.show_fields;
                testStore.edit_data={i:{id:7,approved:true,reviewed:false,maybe_approved:null,quantity:17,is_legacy:2,is_checkbox:false}};
                await new Promise(requestAnimationFrame);
            }
            """, config);

        var checkboxFailures = new List<string>();
        foreach (var (value, expected) in new (object, string)[]
        {
            (true, "Yes"), (false, "No"), (1, "Yes"), (0, "No"),
            ("1", "Yes"), ("0", "No"), ("True", "Yes"), ("False", "No")
        })
        {
            await page.EvaluateAsync("""
                async value => {
                    testStore.edit_data.i.approved=value;
                    testStore.edit_data.i.reviewed=value;
                    testStore.edit_data.i.is_checkbox=value;
                    await new Promise(requestAnimationFrame);
                }
                """, value);
            foreach (var label in new[] { "Approved", "Reviewed" })
            {
                var output = page.Locator(".form-row").Filter(new() { Has = page.GetByText(label, new() { Exact = true }) }).Locator("p.form-control-plaintext");
                Assert.AreEqual(1, await output.CountAsync(), label + ": " + value);
                Assert.AreEqual(expected, (await output.InnerTextAsync()).Trim(), label + ": " + value);
            }
            var checkbox = page.Locator(".form-row").Filter(new() { Has = page.GetByText("Checkbox", new() { Exact = true }) }).Locator("input[type=checkbox]");
            if ((expected == "Yes") != await checkbox.IsCheckedAsync())
                checkboxFailures.Add(value + " (" + value.GetType().Name + "): expected " + expected);
            Assert.IsTrue(await checkbox.IsDisabledAsync());
        }
        Assert.IsEmpty(checkboxFailures, "Readonly checkbox: " + string.Join("; ", checkboxFailures));

        foreach (var (label, expected) in new[] { ("Maybe Approved", ""), ("Quantity", "17"), ("Is Legacy", "2") })
        {
            var output = page.Locator(".form-row").Filter(new() { Has = page.GetByText(label, new() { Exact = true }) }).Locator("p.form-control-plaintext");
            Assert.AreEqual(expected, (await output.InnerTextAsync()).Trim(), label);
        }
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task SortHeadersSupportKeyboardWithoutCapturingResizeControls()
    {
        var browser = await Browser();
        var page = await Page(browser, "<table class='list'><list-table-header></list-table-header></table>");
        await page.EvaluateAsync("""
            () => {
                testStore.list_headers=[{field_name:'title',field_name_visible:'Title',is_sortable:true}];
                testStore.f.sortby='title'; testStore.f.sortdir='asc';
                window.sorts=[];
                testStore.setFilters=values => { sorts.push(values); Object.assign(testStore.f, values); };
            }
            """);
        var header = page.Locator("th[data-fw-column='title']");
        await header.PressAsync("Enter");
        await page.WaitForFunctionAsync("sorts.length === 1");
        Assert.AreEqual("descending", await header.GetAttributeAsync("aria-sort"));
        await header.PressAsync("Space");
        await page.WaitForFunctionAsync("sorts.length === 2");
        Assert.AreEqual("ascending", await header.GetAttributeAsync("aria-sort"));
        await header.GetByRole(AriaRole.Button).PressAsync("Space");
        Assert.AreEqual(2, await page.EvaluateAsync<int>("sorts.length"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task RowButtonAlignmentUsesBooleanGlobalsAndPreservesOverrides()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-row-btn :row='{id:1}' :is-left='fwStore.uioptions.list.table.isButtonsLeft ?? false'></list-row-btn>");
        var failures = await page.EvaluateAsync<string[]>("""
            async () => {
                const cases = [
                    [false, null, false], [true, null, true],
                    [false, undefined, false], [true, undefined, true],
                    [true, false, false], [false, true, true]
                ];
                const failures = [];
                for (const [globalValue, override, expected] of cases) {
                    testStore.global.is_list_btn_left = globalValue;
                    testStore.uioptions.list.table.isButtonsLeft = override;
                    testStore.applyDefaultsAfterLoad({});
                    await new Promise(requestAnimationFrame);
                    const actual = testStore.uioptions.list.table.isButtonsLeft;
                    if (actual !== expected) failures.push(JSON.stringify({globalValue, override, expected, actual}));
                    const rightAligned = !!document.querySelector('td.text-end');
                    if (rightAligned !== !expected) failures.push('Rendered alignment differs: ' + JSON.stringify({globalValue, override}));
                }
                return failures;
            }
            """);
        Assert.IsEmpty(failures, string.Join("; ", failures));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("relations", "relations")]
    [DataRow("unknown", "")]
    public async Task StartupPreservesValidTabLinksAndRejectsUnknownTabs(string requestedTab, string expectedTab)
    {
        var browser = await Browser();
        var page = await Page(browser, "<div>Startup test</div>");
        var appScript = Template("app.js").Replace("const app = createFwApp(mainApp);", "window.testMainApp = mainApp;");
        await page.AddScriptTagAsync(new() { Type = "module", Content = appScript });
        await page.WaitForFunctionAsync("() => !!window.testMainApp");
        await page.EvaluateAsync("""
            async tab => {
                history.replaceState({}, '', '/Admin/Test/7/edit?tab=' + tab);
                testStore.base_url = '/Admin/Test';
                testStore.current_screen = 'edit'; testStore.current_id = 7;
                testStore.initApi = () => {};
                testStore.api.get = async () => ({
                    form_tabs: [{tab:'',label:'Main'},{tab:'relations',label:'Relations'}],
                    showform_fields: [], showform_fields_tabs: {relations:[]}
                });
                testStore.loadItem = async () => {};
                await testMainApp.mounted.call({fwStore:testStore,$el:document.body.firstElementChild});
            }
            """, requestedTab);
        Assert.AreEqual(expectedTab, await page.EvaluateAsync<string>("() => testStore.activeFormTab"));
        Assert.AreEqual(expectedTab, await page.EvaluateAsync<string>("() => new URLSearchParams(location.search).get('tab') || ''"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task GeneratedFormLabelsTargetTheirOwnControlsAcrossRepeatedForms()
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <div v-if="fwStore.edit_data" v-for="n in 2" :key="n" class="replica">
                <form-one-group v-for="def in fwStore.showform_fields" :key="def.field"
                    :form="fwStore.edit_data" :def="def" :lookups="fwStore.lookups"
                    @update-form-field="fwStore.edit_data.i[$event.field]=$event.value"></form-one-group>
            </div>
            """);
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='edit';
                testStore.edit_data={i:{id:7,title:'Name',active:'0',choice:0},multi_rows:{links:[{id:1,iname:'First option',is_checked:false}]}};
                testStore.lookups={choices:[{id:0,iname:'No'},{id:1,iname:'Yes'}]};
                testStore.showform_fields=[
                    {field:'title',type:'input',label:'Title'},
                    {field:'code',type:'input',label:'Code',is_edit_readonly:true},
                    {field:'display',type:'plaintext',label:'Display'},
                    {field:'notes',type:'textarea',label:'Notes'},
                    {field:'choice',type:'select',label:'Choice',lookup_model:'choices'},
                    {field:'active',type:'cb',label:'Active'},
                    {field:'enabled',type:'switch',label:'Enabled'},
                    {field:'amount',type:'currency',label:'Amount'},
                    {field:'time',type:'time',label:'Time'},
                    {field:'level',type:'range',label:'Level'},
                    {field:'date',type:'date_combo',label:'Date'},
                    {field:'radio',type:'radio',label:'Radio choice',lookup_model:'choices'},
                    {field:'links',type:'multicb',label:'Links'},
                    {field:'lookup',type:'autocomplete',label:'Lookup',autocomplete_url:'/lookup'}
                ];
            }
            """);
        for (var index = 0; index < 2; index++)
        {
            var form = page.Locator(".replica").Nth(index);
            await form.Locator("label.col-form-label").Filter(new() { HasText = "Title" }).ClickAsync();
            Assert.IsTrue(await form.GetByRole(AriaRole.Textbox, new() { Name = "Title", Exact = true }).EvaluateAsync<bool>("e => e === document.activeElement"));
            foreach (var label in new[] { "Notes", "Choice", "Active", "Enabled", "Amount", "Time", "Level", "Date - Day", "Date - Month", "Date - Year", "Lookup" })
                Assert.AreEqual(1, await form.GetByLabel(label, new() { Exact = true }).CountAsync(), label);
            await form.GetByRole(AriaRole.Group, new() { Name = "Radio choice", Exact = true }).GetByLabel("Yes", new() { Exact = true }).CheckAsync();
            await form.GetByRole(AriaRole.Group, new() { Name = "Links", Exact = true }).GetByLabel("First option", new() { Exact = true }).CheckAsync();
        }
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => {
                const ids = [...document.querySelectorAll('.replica [id]')].map(e => e.id);
                return ids.length === new Set(ids).size && [...document.querySelectorAll('.replica label[for]')].every(label => label.control);
            }
            """), "Repeated fields must have unique IDs and every native label must target a control.");
        Assert.AreEqual(0, await page.GetByRole(AriaRole.Textbox, new() { Name = "Code", Exact = true }).CountAsync());
        await page.EvaluateAsync("() => { testStore.current_id=0; testStore.edit_data.i={id:0,is_new:true}; }");
        Assert.AreEqual(2, await page.GetByRole(AriaRole.Textbox, new() { Name = "Code", Exact = true }).CountAsync());
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => [...document.querySelectorAll('.replica label[for]')].every(label => label.control)"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("radio")]
    [DataRow("yesno")]
    public async Task GeneratedRadioChoices_ArrowKeysSelectWithinOneField(string type)
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <div v-if="fwStore.edit_data">
                <div v-for="(form, index) in fwStore.edit_data.forms" :key="index" class="replica">
                    <form-one-group :def="fwStore.showform_fields[0]" :form="form" :lookups="fwStore.lookups"
                        @update-form-field="form.i[$event.field]=$event.value"></form-one-group>
                </div>
            </div>
            """);
        await page.EvaluateAsync("""
            type => {
                testStore.showform_fields=[{field:'delivery', type, label:'Delivery', lookup_model:'choices'}];
                testStore.lookups={choices:[{id:0, iname:'No'},{id:1, iname:'Yes'}]};
                testStore.edit_data={forms:[{i:{delivery:0}},{i:{delivery:1}}]};
            }
            """, type);

        var groups = page.GetByRole(AriaRole.Group, new() { Name = "Delivery", Exact = true });
        var firstNo = groups.Nth(0).GetByRole(AriaRole.Radio, new() { Name = "No", Exact = true });
        var firstYes = groups.Nth(0).GetByRole(AriaRole.Radio, new() { Name = "Yes", Exact = true });
        var secondYes = groups.Nth(1).GetByRole(AriaRole.Radio, new() { Name = "Yes", Exact = true });
        await Assertions.Expect(firstNo).ToBeCheckedAsync();
        await Assertions.Expect(secondYes).ToBeCheckedAsync();

        await firstNo.FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");

        await Assertions.Expect(firstYes).ToBeFocusedAsync();
        await Assertions.Expect(firstYes).ToBeCheckedAsync();
        await Assertions.Expect(firstNo).Not.ToBeCheckedAsync();
        await Assertions.Expect(secondYes).ToBeCheckedAsync();
        CollectionAssert.AreEqual(new[] { 1, 1 }, await page.EvaluateAsync<int[]>("() => testStore.edit_data.forms.map(form => form.i.delivery)"));

        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(secondYes).ToBeFocusedAsync();
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task NumberEditRendersCommaDecimalsWithoutChangingSaveValues()
    {
        var browser = await Browser();
        var page = await Page(browser, "<edit-form></edit-form>");
        await page.EvaluateAsync("""
            async () => {
                testStore.base_url = '/AdminDemosVue';
                testStore.showform_fields = [
                    {field:'amount', type:'number', label:'Amount', min:0, max:2, step:0.25},
                    {field:'exponent', type:'number', label:'Exponent', step:'any'},
                    {field:'invariant', type:'number', label:'Invariant', step:'any'},
                    {field:'grouped', type:'number', label:'Grouped', step:'any'},
                    {field:'text', type:'input', label:'Text'},
                    {field:'readonly', type:'number', label:'Read-only amount', is_edit_readonly:true}
                ];
                testStore.api.get = async (id, options) => {
                    if (id !== 7 || options.query.mode !== 'edit') throw new Error('Expected the edit request');
                    return {id, i:{
                        id, amount:'1,25', exponent:'-1,234567890123456789e-2', invariant:'0.100000000000000000001',
                        grouped:'1.234,56', text:'1,25', readonly:'1,25'
                    }};
                };
                window.postedItems = [];
                testStore.api.post = async (id, request) => {
                    postedItems.push(JSON.parse(JSON.stringify(request)).item);
                    return {id};
                };
                await testStore.openEditScreen(7);
            }
            """);

        var amount = page.GetByRole(AriaRole.Spinbutton, new() { Name = "Amount", Exact = true });
        Assert.AreEqual("1.25", await amount.InputValueAsync());
        Assert.AreEqual("0", await amount.GetAttributeAsync("min"));
        Assert.AreEqual("2", await amount.GetAttributeAsync("max"));
        Assert.AreEqual("0.25", await amount.GetAttributeAsync("step"));
        Assert.IsTrue(await amount.EvaluateAsync<bool>("input => input.validity.valid"));
        Assert.AreEqual("-1.234567890123456789e-2", await page.GetByLabel("Exponent", new() { Exact = true }).InputValueAsync());
        Assert.AreEqual("0.100000000000000000001", await page.GetByLabel("Invariant", new() { Exact = true }).InputValueAsync());
        Assert.AreEqual("", await page.GetByLabel("Grouped", new() { Exact = true }).InputValueAsync());
        Assert.AreEqual("1,25", await page.GetByLabel("Text", new() { Exact = true }).InputValueAsync());
        Assert.AreEqual("1,25", await page.Locator("[data-fw-field='readonly'] .fw-edit-readonly").InnerTextAsync());

        await page.EvaluateAsync("() => testStore.saveEditData()");
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => postedItems[0].amount === '1,25' && postedItems[0].exponent === '-1,234567890123456789e-2'
                && postedItems[0].invariant === '0.100000000000000000001' && postedItems[0].text === '1,25'
            """), "Rendering must preserve the original strings in the untouched save payload.");

        await amount.FillAsync("1.50");
        await amount.PressAsync("Tab");
        await page.WaitForFunctionAsync("() => postedItems.length >= 2");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => postedItems[1].amount === 1.5"));

        await amount.FillAsync("");
        await amount.PressAsync("Tab");
        await page.WaitForFunctionAsync("() => postedItems.length >= 3");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => postedItems[2].amount === ''"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task RecordTitlesFollowCurrentRecordAndPreserveFallbackTitles()
    {
        var browser = await Browser();
        var page = await Page(browser, "<edit-header></edit-header><view-header></view-header>");
        await page.EvaluateAsync("""
            () => {
                testStore.edit_title='Configured edit'; testStore.view_title='Configured view'; testStore.add_new_title='Add New Demo';
                testStore.current_id=7; testStore.edit_data={id:7,i:{custom_key:7,iname:'<b>Record</b>',status:0}};
            }
            """);
        await Assertions.Expect(page.Locator("h1").Nth(0)).ToHaveTextAsync("Edit <b>Record</b>");
        await Assertions.Expect(page.Locator("h1").Nth(1)).ToHaveTextAsync("View <b>Record</b>");
        Assert.AreEqual(0, await page.Locator("h1 b").CountAsync());
        Assert.AreEqual(0, await page.Locator(".page-header-title p").CountAsync());
        await page.EvaluateAsync("() => testStore.edit_data.record_title='Public name'");
        await Assertions.Expect(page.Locator("h1").Nth(0)).ToHaveTextAsync("Edit Public name");
        await page.EvaluateAsync("() => { testStore.edit_data.id=8; testStore.edit_data.i.id=7; }");
        await Assertions.Expect(page.Locator("h1").Nth(0)).ToHaveTextAsync("Configured edit");
        await Assertions.Expect(page.Locator("h1").Nth(1)).ToHaveTextAsync("Configured view");
        await page.EvaluateAsync("() => { testStore.edit_data.id=7; testStore.edit_data.is_hide_record_identity=true; }");
        await Assertions.Expect(page.Locator("h1").Nth(0)).ToHaveTextAsync("Configured edit");
        await page.EvaluateAsync("() => { testStore.edit_data={i:{id:7,iname:'Legacy response',status:0}}; }");
        await Assertions.Expect(page.Locator("h1").Nth(0)).ToHaveTextAsync("Edit Legacy response");
        await page.EvaluateAsync("() => { testStore.edit_data.i.iname=''; }");
        await Assertions.Expect(page.Locator("h1").Nth(0)).ToHaveTextAsync("Configured edit");
        await page.EvaluateAsync("() => { testStore.current_id=0; testStore.edit_data={i:{iname:'Unsaved'}}; }");
        await Assertions.Expect(page.Locator("h1").Nth(0)).ToHaveTextAsync("Add New Demo");
        await Assertions.Expect(page.Locator("h1").Nth(1)).ToHaveTextAsync("Configured view");
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("view")]
    [DataRow("edit")]
    [DataRow("quickedit")]
    [DataRow("custom")]
    public async Task SelectionCheckboxDoubleClickStaysOnList(string mode)
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-table v-if='fwStore.count > 0'></list-table>", isRealListCells: true);
        await page.EvaluateAsync("""
            mode => {
                testStore.is_list_edit = false;
                testStore.capabilities = { edit: true };
                testStore.uioptions.list.table.rowDblClick = mode;
                testStore.list_headers = [{ field_name: 'title', field_name_visible: 'Title' }];
                testStore.list_rows = [{ id: '7', title: 'Example record' }];
                testStore.count = 1;

                window.rowActions = [];
                testStore.openViewScreen = async id => rowActions.push('view:' + id);
                testStore.openEditScreen = async id => rowActions.push('edit:' + id);
                testStore.openEditPane = async id => rowActions.push('quickedit:' + id);
                testStore.onRowDblClick = async row => rowActions.push('custom:' + row.id);
            }
            """, mode);

        var checkbox = page.GetByRole(AriaRole.Checkbox, new() { Name = "Select record 7", Exact = true });
        await checkbox.ClickAsync();
        await Assertions.Expect(checkbox).ToBeCheckedAsync();
        await checkbox.DblClickAsync();
        await Assertions.Expect(checkbox).ToBeCheckedAsync();
        var actionsFromCheckbox = await page.EvaluateAsync<string[]>("() => rowActions.slice()");

        await page.Locator("td[data-fw-column='title']").DblClickAsync();
        Assert.AreEqual($"{mode}:7", await page.EvaluateAsync<string>("() => rowActions.at(-1)"));
        Assert.IsEmpty(actionsFromCheckbox, string.Join(", ", actionsFromCheckbox));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task BulkActionsAppearOnlyWithSelection()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-btn-multi></list-btn-multi>");
        Assert.IsFalse(await page.Locator("#list-btn-multi").IsVisibleAsync());
        await page.EvaluateAsync("() => { testStore.list_rows=[{id:7,status:0}]; testStore.hchecked_rows={7:true}; }");
        await page.Locator("#list-btn-multi").WaitForAsync(new() { State = WaitForSelectorState.Visible });
        Assert.AreEqual("1", await page.Locator(".rows-num").InnerTextAsync());
        await page.EvaluateAsync("() => testStore.hchecked_rows={}");
        await page.Locator("#list-btn-multi").WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task VuePagination_ExposesAccessibleControlsAndTheCurrentPage()
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <list-pagination :pager="[{pagenum:1,pagenum_show:2,is_cur_page:1,is_show_prev:true,pagenum_prev:0,is_show_next:true,pagenum_next:2},
                                     {pagenum:2,pagenum_show:3}]" :pagesize="20"></list-pagination>
            """);

        Assert.AreEqual(1, await page.GetByRole(AriaRole.Link, new() { Name = "Previous Page", Exact = true }).CountAsync());
        Assert.AreEqual(1, await page.GetByRole(AriaRole.Link, new() { Name = "Next Page", Exact = true }).CountAsync());
        Assert.AreEqual("20", await page.GetByRole(AriaRole.Combobox, new() { Name = "Page Size", Exact = true }).InputValueAsync());
        Assert.AreEqual(1, await page.Locator("a[aria-current=page]").CountAsync());
        Assert.AreEqual("2", await page.Locator("a[aria-current=page]").InnerTextAsync());
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task SelectAllReflectsOnlyCheckedVisibleRows()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-table v-if='fwStore.count > 0'></list-table>");
        await page.EvaluateAsync("""
            () => {
                testStore.list_rows = [{id:'7'}, {id:'8'}];
                testStore.count = 2;
            }
            """);
        var all = page.Locator("thead input[name='all']");
        var first = page.GetByRole(AriaRole.Checkbox, new() { Name = "Select record 7" });
        var second = page.GetByRole(AriaRole.Checkbox, new() { Name = "Select record 8" });

        await all.CheckAsync();
        await Assertions.Expect(first).ToBeCheckedAsync();
        await Assertions.Expect(second).ToBeCheckedAsync();
        await second.UncheckAsync();
        Assert.IsFalse(await all.IsCheckedAsync(), "Unchecking a row must uncheck Select All.");

        await page.EvaluateAsync("() => testStore.hchecked_rows = {7:true, 42:true}");
        Assert.IsFalse(await all.IsCheckedAsync(), "An off-page selection must not count as a visible selection.");
        await second.CheckAsync();
        Assert.IsTrue(await all.IsCheckedAsync(), "Every visible row is selected despite the off-page selection.");
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task InlineDateCombo_KeepsPartialDraftWithoutPatching()
    {
        var page = await InlineDateComboPage(null);
        var controls = page.Locator("table.list tbody .fdate-combo select");

        await controls.Nth(0).SelectOptionAsync("12");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => datePatches.length === 0 && testStore.list_rows[0].fdate_combo === null"),
            "Selecting part of a new date must leave the saved value alone.");
        Assert.AreEqual("12", await controls.Nth(0).InputValueAsync());

        await controls.Nth(1).SelectOptionAsync("2");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => datePatches.length"));
        Assert.AreEqual("12", await controls.Nth(0).InputValueAsync());
        Assert.AreEqual("2", await controls.Nth(1).InputValueAsync());

        await controls.Nth(2).SelectOptionAsync("2026");
        CollectionAssert.AreEqual(new[] { "2026-02-12" }, await page.EvaluateAsync<string[]>("() => datePatches"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task InlineDateCombo_KeepsInvalidDraftAndRespectsIntentionalClear(bool isRequired)
    {
        var page = await InlineDateComboPage("2026-01-31T00:00:00", isRequired);
        var cell = page.Locator("table.list tbody .fdate-combo");
        var day = cell.Locator("select").Nth(0);
        var month = cell.Locator("select").Nth(1);
        var feedback = cell.Locator(".invalid-tooltip");

        await month.SelectOptionAsync("2");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => datePatches.length === 0 && testStore.list_rows[0].fdate_combo === '2026-01-31T00:00:00'"),
            "An impossible date must not erase the stored date.");
        Assert.AreEqual("31", await day.InputValueAsync());
        Assert.AreEqual("2", await month.InputValueAsync());
        await Assertions.Expect(feedback).ToHaveTextAsync("Invalid value");

        await month.SelectOptionAsync("1");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => datePatches.length"), "Restoring the saved date is a no-op.");
        await Assertions.Expect(feedback).ToHaveCountAsync(0);

        await month.SelectOptionAsync("2");
        await day.SelectOptionAsync("28");
        CollectionAssert.AreEqual(new[] { "2026-02-28" }, await page.EvaluateAsync<string[]>("() => datePatches"));
        await Assertions.Expect(feedback).ToHaveCountAsync(0);

        await day.SelectOptionAsync("");
        var expected = isRequired ? new[] { "2026-02-28" } : new[] { "2026-02-28", "" };
        CollectionAssert.AreEqual(expected, await page.EvaluateAsync<string[]>("() => datePatches"));
        var saved = isRequired ? "2026-02-28" : "";
        Assert.AreEqual(saved, await page.EvaluateAsync<string>("() => testStore.list_rows[0].fdate_combo"));

        await day.SelectOptionAsync("");
        CollectionAssert.AreEqual(expected, await page.EvaluateAsync<string[]>("() => datePatches"), "Selecting an already blank part must not write again.");
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task InlineDateCombo_RetriesRejectedDateAndClear()
    {
        var page = await InlineDateComboPage("2026-01-31T00:00:00");
        await page.EvaluateAsync("""
            () => {
                const rejected = new Set();
                testStore.api.patch = async (_, request) => {
                    const value = request.item.fdate_combo;
                    datePatches.push(value);
                    if (!rejected.has(value)) {
                        rejected.add(value);
                        throw { body: { error: { message: 'Try saving again' } } };
                    }
                    return { id: 7 };
                };
            }
            """);
        var cell = page.Locator("table.list tbody .fdate-combo");
        var day = cell.Locator("select").Nth(0);
        var month = cell.Locator("select").Nth(1);
        var feedback = cell.Locator(".invalid-tooltip");

        await month.SelectOptionAsync("2");
        await day.SelectOptionAsync("28");
        await Assertions.Expect(feedback).ToHaveTextAsync("Try saving again");
        await day.SelectOptionAsync("31");
        await Assertions.Expect(feedback).ToHaveTextAsync("Invalid value");
        await day.SelectOptionAsync("28");
        CollectionAssert.AreEqual(new[] { "2026-02-28", "2026-02-28" },
            await page.EvaluateAsync<string[]>("() => datePatches"), "Correcting a rejected candidate should retry it.");
        await Assertions.Expect(feedback).ToHaveCountAsync(0);

        await day.SelectOptionAsync("");
        await Assertions.Expect(feedback).ToHaveTextAsync("Try saving again");
        await day.SelectOptionAsync("28");
        await day.SelectOptionAsync("");
        CollectionAssert.AreEqual(new[] { "2026-02-28", "2026-02-28", "", "" },
            await page.EvaluateAsync<string[]>("() => datePatches"), "Choosing blank again should retry a rejected optional clear.");
        await Assertions.Expect(feedback).ToHaveCountAsync(0);
        await AssertNoClientErrors(page);
    }

    private static async Task<IPage> InlineDateComboPage(string? initialDate, bool isRequired = false)
    {
        var page = await Page(await Browser(), "<list-table v-if='fwStore.count > 0'></list-table>", isRealListCells: true);
        await page.EvaluateAsync("""
            ({ initialDate, isRequired }) => {
                testStore.loadIndex = async () => {};
                testStore.is_list_edit = true;
                testStore.list_headers = [{field_name:'fdate_combo',field_name_visible:'Date Combo',input_type:'date_combo',required:isRequired}];
                testStore.list_rows = [{id:'7',fdate_combo:initialDate}];
                testStore.count = 1;
                window.datePatches = [];
                testStore.api.patch = async (_, request) => {
                    datePatches.push(request.item.fdate_combo);
                    return { id: 7 };
                };
            }
            """, new { initialDate, isRequired });
        return page;
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task InlineDateComboGivesEachSelectADistinctAccessibleName()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-table v-if='fwStore.count > 0'></list-table>", isRealListCells: true);
        await page.EvaluateAsync("""
            () => {
                testStore.is_list_edit = true;
                testStore.list_headers = [{field_name:'fdate_combo',field_name_visible:'Date Combo',input_type:'date_combo'}];
                testStore.list_rows = [{id:'7',fdate_combo:'2026-01-31'}];
                testStore.count = 1;
            }
            """);
        var cell = page.Locator("tbody [data-fw-column='fdate_combo']");
        await Assertions.Expect(cell.Locator("select").First).ToBeVisibleAsync();

        Assert.AreEqual("31", await cell.GetByRole(AriaRole.Combobox, new() { Name = "Date Combo - Day", Exact = true }).InputValueAsync(new() { Timeout = 2000 }));
        Assert.AreEqual("1", await cell.GetByRole(AriaRole.Combobox, new() { Name = "Date Combo - Month", Exact = true }).InputValueAsync(new() { Timeout = 2000 }));
        Assert.AreEqual("2026", await cell.GetByRole(AriaRole.Combobox, new() { Name = "Date Combo - Year", Exact = true }).InputValueAsync(new() { Timeout = 2000 }));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("parent_id", null, "0", "- none -")]
    [DataRow("demo_dicts_id", "No <parent> & no item", "", "No <parent> & no item")]
    [DataRow("demo_dicts_id", null, "", "")]
    public async Task InlineSelectUsesConfiguredBlankOptionTitle(string field, string? title, string blankValue, string expectedTitle)
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-table v-if='fwStore.count > 0'></list-table>", isRealListCells: true);
        var config = (FwDict)Utils.jsonDecodeOrThrow(TemplatePath("admin/demosvue/config.json"))!;
        var def = ((List<object?>)config["showform_fields"]!).OfType<FwDict>().Single(entry => entry["field"].toStr() == field);
        if (title is not null)
            def["option0_title"] = title;

        await page.EvaluateAsync("""
            def => {
                testStore.is_list_edit = true;
                testStore.capabilities = {edit: true};
                testStore.showform_fields = [def];
                testStore.list_headers = [{field_name: def.field, field_name_visible: def.label}];
                testStore.list_rows = [{id: '7', [def.field]: 41}];
                testStore.lookups = {[def.lookup_model]: [{id: 41, iname: 'Current entry'}]};
                testStore.applyDefaultsAfterLoad({showform_fields: testStore.showform_fields});
                testStore.count = 1;
                window.inlineSelectPatches = [];
                testStore.api.patch = async (id, payload) => { inlineSelectPatches.push({id, item: payload.item}); };
            }
            """, def);

        var select = page.Locator($"#cell-7-{field}");
        await Assertions.Expect(select).ToHaveValueAsync("41");
        var option = select.Locator($"option[value='{blankValue}']");
        var renderedTitle = await option.TextContentAsync();

        await select.SelectOptionAsync(blankValue);
        await page.WaitForFunctionAsync("() => inlineSelectPatches.length > 0");
        Assert.HasCount(1, await page.EvaluateAsync<string[]>("() => inlineSelectPatches.map(patch => patch.id)"));
        Assert.AreEqual("7", await page.EvaluateAsync<string>("() => inlineSelectPatches[0].id"));
        Assert.AreEqual(blankValue, await page.EvaluateAsync<string>("field => inlineSelectPatches[0].item[field]", field));
        Assert.AreEqual(expectedTitle, renderedTitle);
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task AttachmentPickerAllowsSelectionOnlyFromLatestCategory()
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <form-one-control v-if="fwStore.edit_data"
                :def="{field: 'att_id', type: 'att_edit', att_category: 'general'}"
                :form="fwStore.edit_data" :lookups="{}"
                @update-form-field="fwStore.edit_data.i[$event.field] = $event.value">
            </form-one-control>
            """, isRealAttachmentPicker: true);
        page.SetDefaultTimeout(7500);
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(RepoRoot, "osafw-app/wwwroot/assets");
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/js/bootstrap.bundle.min.js") });

        var olderRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseOlder = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await page.RouteAsync(new Regex(@"^https://vue-tests\.invalid/Admin/Att/\(Select\)\?"), async route =>
        {
            var query = new Uri(route.Request.Url).Query;
            var (categoryId, name) = query switch
            {
                "?category=general" => (1, "General attachment"),
                "?att_categories_id=2" => (2, "Older attachment"),
                "?att_categories_id=3" => (3, "Latest attachment"),
                _ => throw new InvalidOperationException("Unexpected attachment picker query"),
            };
            if (categoryId == 2)
            {
                olderRequested.TrySetResult();
                await releaseOlder.Task;
            }

            var data = new
            {
                XSS = "fixture",
                att_categories_id = categoryId,
                select_att_categories_id = new[] { new { id = 1, iname = "General" }, new { id = 2, iname = "Older" }, new { id = 3, iname = "Latest" } },
                att_dr = new[]
                {
                    new { id = categoryId * 10, iname = name, att_categories_id = categoryId, url_preview = "data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7" },
                },
            };
            await route.FulfillAsync(new() { ContentType = "application/json", Body = Utils.jsonEncode(data) });
        });
        await page.EvaluateAsync("""
            () => {
                testStore.edit_data = {i: {id: 7, att_id: 0}, attachments: {}};
                window.attachmentSaves = 0;
                testStore.saveEditDataDebounced = () => { attachmentSaves++; };

                // Observe body consumption and the following promise continuations in the browser.
                const fetchResponse = window.fetch.bind(window);
                window.fetch = async (...args) => {
                    const response = await fetchResponse(...args);
                    if (new URL(response.url).searchParams.get('att_categories_id') === '2') {
                        const readBody = response.json.bind(response);
                        response.json = async () => {
                            const data = await readBody();
                            setTimeout(() => { window.olderAttachmentResponseSettled = true; }, 0);
                            return data;
                        };
                    }
                    return response;
                };
            }
            """);

        await page.GetByRole(AriaRole.Button, new() { Name = "Select/Upload" }).ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog);
        var category = dialog.GetByRole(AriaRole.Combobox);
        var thumbnails = dialog.Locator(".thumbnail");
        var latest = dialog.Locator(".thumbnail[title='Latest attachment']");
        await Assertions.Expect(thumbnails).ToHaveTextAsync("General attachment");
        await Assertions.Expect(category).ToHaveValueAsync("1");

        int pendingThumbnails;
        try
        {
            await category.SelectOptionAsync("2");
            await olderRequested.Task.WaitAsync(TimeSpan.FromSeconds(7));
            pendingThumbnails = await thumbnails.CountAsync();
            await category.SelectOptionAsync("3");
            await latest.WaitForAsync();
        }
        finally
        {
            releaseOlder.TrySetResult();
        }
        await page.WaitForFunctionAsync("() => window.olderAttachmentResponseSettled === true");
        var names = string.Join(", ", await thumbnails.AllTextContentsAsync()).Trim();
        Assert.AreEqual((0, "3", "Latest attachment"), (pendingThumbnails, await category.InputValueAsync(), names),
            "Expected no selectable thumbnails while loading, then the newest category and its attachment after the stale response.");

        await latest.ClickAsync();
        await dialog.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        Assert.AreEqual(30, await page.EvaluateAsync<int>("() => testStore.edit_data.i.att_id"));
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => attachmentSaves"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task VueAttachmentDrop_RespectsTheFileSelectionLimit(bool multiple)
    {
        var browser = await Browser();
        string flag = multiple ? "true" : "false";
        var page = await Page(browser, $$"""
            <form-one-control v-if="fwStore.edit_data?.i?.id"
                              :def="{type:'att_files_edit',field:'files',multiple:{{flag}},att_upload_url:'/fixture-upload'}"
                              :lookups="{}" :form="fwStore.edit_data"></form-one-control>
            """);
        int uploadCount = 0;
        await page.RouteAsync("https://vue-tests.invalid/fixture-upload", route =>
        {
            int id = System.Threading.Interlocked.Increment(ref uploadCount);
            return route.FulfillAsync(new()
            {
                ContentType = "application/json",
                Body = $$"""{"id":{{id}},"iname":"draft.txt","url":"/draft.txt"}"""
            });
        });
        await page.EvaluateAsync("testStore.edit_data = {i:{id:7}, att_files:{}}");
        var area = page.Locator(".fw-file-drop-area");
        const string drop = """
            (area, names) => {
                const transfer = new DataTransfer();
                for (const name of names) transfer.items.add(new File(['draft'], name));
                area.dispatchEvent(new DragEvent('drop', { dataTransfer: transfer, bubbles: true, cancelable: true }));
            }
            """;

        await area.EvaluateAsync(drop, new[] { "first.txt", "second.txt" });
        if (!multiple)
        {
            Assert.AreEqual("Please drop one file at a time.", await page.EvaluateAsync<string>("toasts[0] ?? ''"));
            Assert.AreEqual(0, uploadCount);
            await area.EvaluateAsync(drop, new[] { "single.txt" });
        }
        int expected = multiple ? 2 : 1;
        await page.WaitForFunctionAsync("expected => testStore.edit_data.att_files.files?.length === expected", expected);
        Assert.AreEqual(expected, uploadCount);
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task CustomizeColumnsCancelDiscardsUnsavedChoices()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-filters></list-filters>", isRealColumnCustomization: true);
        await page.EvaluateAsync("""
            () => {
                testStore.all_list_columns = [
                    { field_name: 'iname', field_name_visible: 'Name', is_checked: true },
                    { field_name: 'status', field_name_visible: 'Status', is_checked: false }
                ];
                window.savedColumnViews = [];
                testStore.api.post = async (_, request) => {
                    savedColumnViews.push(request.fld);
                    return { success: true };
                };
                testStore.reloadIndex = async () => {};
            }
            """);

        var customize = page.Locator("a[title='`Customize Columns`']");
        var modal = page.Locator("#modal-custom-cols");
        var name = modal.GetByRole(AriaRole.Checkbox, new() { Name = "Name", Exact = true });
        var status = modal.GetByRole(AriaRole.Checkbox, new() { Name = "Status", Exact = true });
        await customize.ClickAsync();
        await name.UncheckAsync();
        await status.CheckAsync();
        await modal.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await modal.WaitForAsync(new() { State = WaitForSelectorState.Detached });

        await customize.ClickAsync();
        Assert.IsTrue(await name.IsCheckedAsync(), "Cancel should preserve the saved Name column.");
        Assert.IsFalse(await status.IsCheckedAsync(), "Cancel should discard the unsaved Status column.");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => savedColumnViews.length"));

        await status.CheckAsync();
        await modal.GetByRole(AriaRole.Button, new() { Name = "Save changes" }).ClickAsync();
        await page.WaitForFunctionAsync("() => savedColumnViews.length === 1");
        Assert.AreEqual("""{"iname":1,"status":2}""",
            await page.EvaluateAsync<string>("() => JSON.stringify(savedColumnViews[0])"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task CustomizeColumnsDoesNotSaveACanceledNewViewName()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-filters></list-filters>", isRealColumnCustomization: true);
        await page.EvaluateAsync("""
            () => {
                testStore.all_list_columns = [{ field_name: 'iname', field_name_visible: 'Name', is_checked: true }];
                window.savedColumnViewNames = [];
                testStore.api.post = async (_, request) => {
                    savedColumnViewNames.push(request.item?.iname ?? '');
                    return { success: true };
                };
                testStore.reloadIndex = async () => {};
            }
            """);

        var customize = page.Locator("a[title*='Customize Columns']");
        var columns = page.Locator("#modal-custom-cols");
        var title = page.Locator("#userviews-iname");
        var newView = page.Locator(".modal").Filter(new() { Has = title });

        await customize.ClickAsync();
        await columns.GetByRole(AriaRole.Button, new() { Name = "Saved Views" }).ClickAsync();
        await columns.GetByRole(AriaRole.Link, new() { Name = "Save as New View" }).ClickAsync();
        await title.FillAsync("Discard this name");
        await newView.GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).Last.ClickAsync();
        await newView.WaitForAsync(new() { State = WaitForSelectorState.Hidden });

        await columns.GetByRole(AriaRole.Button, new() { Name = "Save changes" }).ClickAsync();
        await columns.WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await page.WaitForFunctionAsync("() => savedColumnViewNames.length === 1");
        Assert.AreEqual("", await page.EvaluateAsync<string>("() => savedColumnViewNames[0]"),
            "Saving the current view must discard the name from the closed dialog.");

        await customize.ClickAsync();
        await columns.GetByRole(AriaRole.Button, new() { Name = "Saved Views" }).ClickAsync();
        await columns.GetByRole(AriaRole.Link, new() { Name = "Save as New View" }).ClickAsync();
        await title.FillAsync("Keep this view");
        await newView.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await page.WaitForFunctionAsync("() => savedColumnViewNames.length === 2");
        Assert.AreEqual("Keep this view", await page.EvaluateAsync<string>("() => savedColumnViewNames[1]"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("edit", "Office ::: 17 ::: 42", true, 42)]
    [DataRow("view", "Office ::: East ::: 43", true, 43)]
    [DataRow("view", "Warehouse ::: 68", true, 68)]
    [DataRow("edit", "Custom ::: 9 ::: 2147483648", true, 9)]
    [DataRow("view", "Custom ::: 9 ::: 42X", true, 9)]
    [DataRow("edit", "Office ::: 17 ::: 42", false, 17)]
    [DataRow("view", "Typed search", false, 0)]
    public async Task QuickSearchUsesFinalRecordIdOnlyForStockSelections(string screen, string value, bool isSelected, int expectedId)
    {
        var browser = await Browser();
        var page = await Page(browser, $"<{screen}-header v-if='fwStore.base_url'></{screen}-header>", isRealAutocomplete: true);
        page.SetDefaultTimeout(5000);
        await page.RouteAsync(new Regex(@"^https://vue-tests\.invalid/Admin/Test/\(QuickSearch\)\?q="), async route =>
        {
            string[] options = isSelected ? [value] : [];
            await route.FulfillAsync(new() { ContentType = "application/json", Body = Utils.jsonEncode(options) });
        });
        await page.EvaluateAsync("""
            () => {
                testStore.base_url = '/Admin/Test';
                window.quickSearchActions = [];
                window.quickSearchFilter = '';
                testStore.openEditScreen = async id => quickSearchActions.push({ screen: 'edit', id });
                testStore.openViewScreen = async id => quickSearchActions.push({ screen: 'view', id });
                testStore.openListScreen = async () => quickSearchActions.push({ screen: 'list', id: 0 });
                testStore.setFilters = values => { window.quickSearchFilter = values.s; };
            }
            """);

        var input = page.GetByRole(AriaRole.Textbox, new() { Name = "Search by ID or name" });
        if (isSelected)
        {
            await input.FillAsync(value.Split(' ')[0]);
            await page.GetByRole(AriaRole.Option, new() { Name = value, Exact = true }).ClickAsync();
        }
        else
        {
            await input.FillAsync(value);
            await input.PressAsync("Enter");
        }

        await page.WaitForFunctionAsync("() => quickSearchActions.length > 0");
        Assert.HasCount(1, await page.EvaluateAsync<int[]>("() => quickSearchActions.map(action => action.id)"));
        Assert.AreEqual(expectedId, await page.EvaluateAsync<int>("() => quickSearchActions[0].id"));
        Assert.AreEqual(expectedId > 0 ? screen : "list", await page.EvaluateAsync<string>("() => quickSearchActions[0].screen"));
        if (expectedId == 0)
            Assert.AreEqual(value, await page.EvaluateAsync<string>("() => quickSearchFilter"));
        await AssertNoClientErrors(page);
    }

    private static string RepoRoot => TestHelpers.RepoRoot();

    private static string Template(string name)
    {
        if (!Path.HasExtension(name)) name += ".html";
        return TemplatePath(Path.Combine("common/vue", name));
    }

    private static string TemplatePath(string relativePath)
    {
        var content = File.ReadAllText(Path.Combine(RepoRoot, "osafw-app/App_Data/template", relativePath));
        return Regex.Replace(content, @"<~/common/vue/([^>]+)>", match => Template(match.Groups[1].Value))
            .Replace("<~/common/icons/x>", "<span aria-hidden=\"true\">&#215;</span>"); // Preserve nested icon hit targeting without loading fonts.
    }

    private static async Task<IPage> Page(IBrowser browser, string markup, FwDict? validationMessages = null, bool isRealListCells = false, bool isRealAutocompleteFilter = false, bool isRealAttachmentPicker = false, bool isRealColumnCustomization = false, bool isRealAutocomplete = false,
        string? timezoneId = null)
    {
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(RepoRoot, "osafw-app/wwwroot/assets");
        if (!File.Exists(Path.Combine(assets, "lib/vue/vue.esm-browser.js"))) Assert.Inconclusive("Restore frontend libraries, or set FW_BROWSER_ASSETS_ROOT to a restored assets directory.");
        var context = await browser.NewContextAsync(new() { Offline = true, TimezoneId = timezoneId });
        await context.RouteAsync("**/*", async route =>
        {
            var uri = new Uri(route.Request.Url);
            if (uri.Host != "vue-tests.invalid") { await route.AbortAsync(); return; }
            var relative = uri.AbsolutePath.TrimStart('/');
            if (relative == "") { await route.FulfillAsync(new() { ContentType = "text/html", Body = "<html><head></head><body></body></html>" }); return; }
            if (!relative.StartsWith("lib/") && relative != "js/apputils.js" && relative != "js/vue-interactions.js" && relative != "css/site.css") { await route.AbortAsync(); return; }
            var assetRoot = relative is "js/apputils.js" or "js/vue-interactions.js" or "css/site.css" ? Path.Combine(RepoRoot, "osafw-app/wwwroot/assets") : assets;
            var file = Path.GetFullPath(Path.Combine(assetRoot, relative));
            if (!file.StartsWith(Path.GetFullPath(assetRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { await route.AbortAsync(); return; }
            await route.FulfillAsync(new() { ContentType = relative.EndsWith(".css") ? "text/css" : "text/javascript", Body = await File.ReadAllTextAsync(file) });
        });
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await page.GotoAsync("https://vue-tests.invalid/");
        var diagnostics = """
            <script>
            window.testErrors = [];
            window.addEventListener('error', event => testErrors.push(event.error?.message ?? event.message));
            window.addEventListener('unhandledrejection', event => testErrors.push(event.reason?.message ?? String(event.reason)));
            </script>
            """;
        var imports = """
            <script type="importmap">{"imports":{
                "vue":"/lib/vue/vue.esm-browser.js","pinia":"/lib/pinia/pinia.esm-browser.js","mande":"/lib/mande/dist/mande.mjs",
                "Multiselect":"/lib/vueform-multiselect/dist/multiselect.js","vue-demi":"/lib/vue-demi/lib/index.mjs","@vue/devtools-api":"/lib/vue-devtools-api/dist/index.js",
                "@vue/devtools-shared":"/lib/vue-devtools-shared/dist/index.js","@vue/devtools-kit":"/lib/vue-devtools-kit/dist/index.js",
                "bootstrap-simple-autocomplete":"/lib/bootstrap-simple-autocomplete/bootstrap-simple-autocomplete.mjs",
                "perfect-debounce":"/lib/perfect-debounce/dist/index.mjs","hookable":"/lib/hookable/dist/index.mjs","birpc":"/lib/birpc/dist/index.mjs"
            }}</script><script src="/js/apputils.js"></script><link rel="stylesheet" href="/lib/bootstrap/css/bootstrap.min.css"><link rel="stylesheet" href="/css/site.css">
            """;
        if (isRealAutocompleteFilter)
            imports += """<script src="/lib/bootstrap/js/bootstrap.bundle.min.js"></script>""";
        var parser = new ParsePage(new ParsePageOptions
        {
            TemplatesRoot = Path.Combine(RepoRoot, "osafw-app/App_Data/template"),
        });
        if (validationMessages == null)
        {
            validationMessages = [];
            foreach (var line in File.ReadAllLines(Path.Combine(RepoRoot, "osafw-app/App_Data/template/common/form/validation-messages.sel")))
            {
                var pair = line.Split('|', 2);
                validationMessages[pair[0]] = parser.parse_string(pair[1], []);
            }
        }
        var storeScript = Template("store.js").Replace("<~GLOBAL[ASSETS_URL]>", "").Replace("<~GLOBAL[SITE_VERSION]>", "test").Replace("<~validation_messages json noescape>",
            parser.parse_string("<~validation_messages json noescape>", new FwDict { ["validation_messages"] = validationMessages }));

        var autocompleteStub = (isRealAutocompleteFilter || isRealAutocomplete) ? "" : """
            fwApp.component('autocomplete', { props: ['modelValue'], emits: ['update:modelValue'], template: `<input :value="modelValue" @input="$emit('update:modelValue', $event.target.value)">` });
            """;
        var setup = """
            <script type="module">
            import { createApp } from 'vue'; import { defineStore, createPinia } from 'pinia';
            const fwStoreState = {}, fwStoreGetters = {}, fwStoreActions = {};
            const mande = () => ({}); window.toasts = []; window.Toast = message => toasts.push(message);
            """ + storeScript + """
            const pinia = createPinia(); window.testStore = useFwStore(pinia);
            window.testStore.handleError = () => {};
            window.confirm = async () => true;
            window.testStore.api = { get: async () => ({}), post: async () => ({ id: 7 }), delete: async () => ({ id: 7 }) };
            window.fwApp = createApp({ template: '#test-root-template', setup: () => ({ fwStore: window.testStore }) }); fwApp.use(pinia);
            fwApp.config.globalProperties.AppUtils = AppUtils;
            fwApp.config.warnHandler = message => testErrors.push('Vue warning: ' + message);
            fwApp.config.errorHandler = error => testErrors.push('Vue error: ' + (error?.message ?? String(error)));
            """ + autocompleteStub + """
            for (const name of ['list-column-filter', 'list-cell-ro', 'list-cell-input', 'list-cell-date-combo', 'list-cell-select', 'list-cell-checkbox', 'att-select', 'list-btn-userlists', 'list-customize-columns'])
                fwApp.component(name, { template: '<span></span>' });
            </script>
            """;
        var components = isRealAutocomplete ? Template("autocomplete.html") : "";
        if (isRealColumnCustomization)
        {
            imports = imports.Replace("""{"imports":{""",
                """{"imports":{"vue-draggable-next":"/lib/vue-draggable-next/dist/vue-draggable-next.esm-browser.js",""")
                + """<script src="/lib/bootstrap/js/bootstrap.bundle.min.js"></script>""";
            setup = setup.Replace(", 'list-customize-columns'", "");
            components += parser.parse_string(Template("list-customize-columns"), []);
        }
        if (isRealAttachmentPicker)
        {
            setup = setup.Replace("'att-select', ", "");
            components += parser.parse_string(Regex.Replace(Template("att-select.html"), @"<~[^>]+>", ""), []);
        }
        if (isRealAutocompleteFilter)
        {
            setup = setup.Replace("'list-column-filter', ", "");
            foreach (var name in new[] { "autocomplete.html", "list-column-filter.html" })
                components += parser.parse_string(Regex.Replace(Template(name), @"<~[^>]+>", ""), []);
        }
        if (isRealListCells)
        {
            setup = setup.Replace("'list-cell-ro', 'list-cell-input', 'list-cell-date-combo', ", "").Replace("'list-cell-select', 'list-cell-checkbox', ", "");
            foreach (var name in new[] { "list-cell-ro.html", "list-cell-input.html", "list-cell-date-combo.html", "list-cell-select.html", "list-cell-checkbox.html" })
            {
                var component = Regex.Replace(Template(name), @"<~[^>]+>", "");
                components += name is "list-cell-ro.html" or "list-cell-date-combo.html" ? parser.parse_string(component, []) : component;
            }
        }
        foreach (var name in new[] { "list-table-header.html", "list-row-btn.html", "list-table-row.html", "list-table.html", "list-edit-pane.html", "form-control-help-block.html", "form-one-control.html", "form-one-group.html", "form-one-form-row.html", "form-one-row.html", "form-one-col.html", "form-one-fieldset.html", "form-one-def.html", "edit-header.html", "edit-form.html", "list-header.html", "view-header.html", "list-btn-multi.html" })
        {
            var component = Regex.Replace(Template(name).Replace("<~GLOBAL[ASSETS_URL]>", "").Replace("<~GLOBAL[SITE_VERSION]>", "test"), @"<~[^>]+>", "");
            // HTML components translate inline script strings; .js store templates do not.
            if (name is "view-header.html" or "edit-header.html" or "list-btn-multi.html" or "form-one-control.html") component = parser.parse_string(component, []);
            components += component;
        }
        components += Regex.Replace(TemplatePath("admin/demosvue/index/vue/subtable_demos_items.html"), @"<~[^>]+>", "");
        components += parser.parse_page("", "common/vue/list-pagination.html", []);
        foreach (var name in new[] { "list-filters.html", "list-filters-table-btn.html" })
            components += Regex.Replace(Template(name), @"<~[^>]+>", "").Replace("`Hide filters`", "Hide filters").Replace("`Show filters`", "Show filters");
        await page.SetContentAsync(diagnostics + imports + "<script type='text/x-template' id='test-root-template'>" + markup + "</script><div id='app'></div>" + setup + components + "<script type='module'>fwApp.mount('#app'); window.testReady=true;</script>");
        try { await page.WaitForFunctionAsync("() => window.testReady === true", options: new() { Timeout = 10000 }); }
        catch (TimeoutException) { Assert.Fail("Vue startup failed: " + string.Join("; ", errors)); }
        Assert.IsEmpty(errors, "Vue component scripts must load: " + string.Join("; ", errors));
        await AssertNoClientErrors(page);
        return page;
    }

    private static async Task AssertNoClientErrors(IPage page)
    {
        var errors = await page.EvaluateAsync<string[]>("() => window.testErrors");
        Assert.IsEmpty(errors, "Vue browser fixture reported client errors: " + string.Join("; ", errors));
    }

    private static IPlaywright? playwright;
    private static IBrowser? sharedBrowser;

    private static async Task<IBrowser> Browser()
    {
        if (sharedBrowser != null)
            return sharedBrowser;
        playwright = await Playwright.CreateAsync();
        sharedBrowser = await playwright.Chromium.LaunchAsync(new() { Headless = true, Channel = "chromium" });
        return sharedBrowser;
    }

    [TestCleanup]
    public async Task CloseContexts()
    {
        if (sharedBrowser != null)
            foreach (var context in sharedBrowser.Contexts)
                await context.CloseAsync();
    }

    [ClassCleanup]
    public static async Task CloseBrowser()
    {
        if (sharedBrowser != null)
            await sharedBrowser.DisposeAsync();
        playwright?.Dispose();
        sharedBrowser = null;
        playwright = null;
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task VuePaginationWrapsAtNarrowWidths()
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <main class="px-3"><div class="float-md-end"><div class="d-flex justify-content-md-end">
                <list-pagination :pager="fwStore.pager" :pagesize="25" :count="600" is-show-count></list-pagination>
            </div></div></main>
            """);
        await page.SetViewportSizeAsync(1280, 844);
        await page.EvaluateAsync("pager => { testStore.pager = JSON.parse(pager); }", Utils.jsonEncode(FormUtils.getPager(600, 8, 25)));

        var pager = page.Locator(".pagination");
        await Assertions.Expect(pager.GetByRole(AriaRole.Link, new() { Name = "9", Exact = true })).ToBeVisibleAsync();
        Assert.IsTrue(await pager.Locator("li a.page-link").CountAsync() >= 13);
        Assert.AreEqual("25", await pager.Locator("select").InputValueAsync());
        const string rowCount = "e => new Set([...e.children].map(item => item.offsetTop)).size";
        Assert.AreEqual(1, await pager.EvaluateAsync<int>(rowCount));
        foreach (var width in new[] { 320, 360 })
        {
            await page.SetViewportSizeAsync(width, 844);
            Assert.IsTrue(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth + 1"),
                $"Pagination overflowed at {width}px.");
            Assert.IsTrue(await pager.EvaluateAsync<int>(rowCount) > 1,
                $"Pagination did not wrap at {width}px.");
        }
        await AssertNoClientErrors(page);
    }

    [TestMethod]
    public void DemoSubtableIsIncludedOnlyInDemoComponentBundle()
    {
        var parser = new ParsePage(new ParsePageOptions
        {
            TemplatesRoot = Path.Combine(RepoRoot, "osafw-app/App_Data/template"),
        });
        var demo = parser.parse_page("/admin/demosvue/index", "vue_components.html", []);
        var virtualController = parser.parse_page("/common/virtual/index", "vue_components.html", []);

        StringAssert.Contains(demo, "fwApp.component('subtable_demos_items'");
        StringAssert.Contains(demo, "class=\"invalid-tooltip fw-subtable-feedback\"");
        StringAssert.Contains(virtualController, "fwApp.component('form-one-control'");
        StringAssert.Contains(virtualController, ":is=\"'subtable_'+def.field\"");
        Assert.IsFalse(virtualController.Contains("subtable_demos_items"));
        Assert.IsFalse(virtualController.Contains("DemoDicts"));
        Assert.IsFalse(virtualController.Contains("/Admin/Demos/"));
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task ShowPlaintextUsesTemplateLabelAndKeepsAnUnknownValue()
    {
        var page = await Page(await Browser(), """
            <main>
                <form-one-def v-for="(def,index) in fwStore.treeTabbedShowFields" :key="index"
                              :form="fwStore.edit_data" :def="def" :lookups="fwStore.lookups" />
            </main>
            """);
        await page.EvaluateAsync("""
            async () => {
                testStore.current_screen='view';
                testStore.show_fields=[{field:'status',label:'State',type:'plaintext',lookup_tpl:'./states.sel'}];
                testStore.edit_data={i:{id:7,status:'0'},lookups_by_field:{status:[{id:'0',iname:'Active'}]}};
                await new Promise(requestAnimationFrame);
            }
            """);

        var output = page.Locator("p.form-control-plaintext");
        Assert.AreEqual("Active", (await output.InnerTextAsync()).Trim());

        await page.EvaluateAsync("""
            async () => {
                testStore.edit_data={i:{id:8,status:'obsolete'}};
                await new Promise(requestAnimationFrame);
            }
            """);
        Assert.AreEqual("obsolete", (await output.InnerTextAsync()).Trim());
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task LocalizedValidationMessages_ArePlainTextInIssueSummary()
    {
        var browser = await Browser();
        const string REQUIRED_MESSAGE = "必填字段 ' \" </script><img src=x onerror=alert(1)>";
        var messages = new FwDict
        {
            ["REQUIRED"] = REQUIRED_MESSAGE,
            ["EMAIL"] = "电子邮件无效",
            ["EXISTS"] = "名称已存在",
            ["WRONG"] = "无效",
            ["INVALID"] = "无效值",
        };
        var page = await Page(browser, Template("form-issues.html"), messages);
        await page.EvaluateAsync("""
            () => {
                testStore.edit_data = {save_result:{error:{details:{title:true,email:'EMAIL',other:'UNKNOWN'}}}};
                testStore.uioptions.edit.is_validation_summary = true;
            }
            """);

        Assert.AreEqual("title: " + REQUIRED_MESSAGE, await page.Locator(".fw-validation-summary button").Nth(0).TextContentAsync());
        Assert.AreEqual("email: 电子邮件无效", await page.Locator(".fw-validation-summary button").Nth(1).TextContentAsync());
        Assert.AreEqual("other: 无效值", await page.Locator(".fw-validation-summary button").Nth(2).TextContentAsync());
        Assert.AreEqual(0, await page.Locator("img").CountAsync());
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task AutocompleteColumnFilterPreservesSelectedLabelsWithCommas()
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <list-column-filter v-if="fwStore.list_headers.length" :header="fwStore.list_headers[0]"></list-column-filter>
            """, isRealAutocompleteFilter: true);
        const string NORTH = "Sample, North ::: 27";
        const string SOUTH = "Sample, South ::: 31";
        await page.RouteAsync(new Regex(@"^https://vue-tests\.invalid/column-autocomplete\?q="), async route =>
        {
            await route.FulfillAsync(new()
            {
                ContentType = "application/json",
                Body = new Uri(route.Request.Url).Query == "?q=Sample" ? Utils.jsonEncode(new[] { NORTH, SOUTH }) : "[]"
            });
        });
        await page.EvaluateAsync("""
            () => {
                testStore.is_initial_load = false;
                testStore.list_headers = [{
                    field_name:'region', field_name_visible:'Region', search_value:'',
                    filter:{type:'autocomplete', autocomplete_url:'/column-autocomplete?q='}
                }];
                window.filterRequests = [];
                testStore.api.get = async (_, {query}) => { filterRequests.push(query); return {}; };
            }
            """);

        var toggle = page.Locator(".fw-column-filter-summary");
        var input = page.Locator("input[data-autocomplete]");
        var apply = page.Locator("[data-column-filter-apply]");
        Task<string[]> AppliedValues() =>
            page.EvaluateAsync<string[]>("() => JSON.parse(testStore.list_headers[0].search_value).values");

        await toggle.ClickAsync();
        await input.FillAsync("Sample");
        await page.GetByRole(AriaRole.Option, new() { Name = NORTH, Exact = true }).ClickAsync();
        Assert.AreEqual(NORTH, await input.InputValueAsync());
        await apply.ClickAsync();
        CollectionAssert.AreEqual(new[] { NORTH }, await AppliedValues());
        Assert.AreEqual("Sample, North", (await toggle.InnerTextAsync()).Trim());
        await page.WaitForFunctionAsync("() => filterRequests.length === 1");
        CollectionAssert.AreEqual(new[] { NORTH }, await page.EvaluateAsync<string[]>("() => JSON.parse(filterRequests[0]['search[region]']).values"));

        await toggle.ClickAsync();
        Assert.AreEqual(NORTH, await input.InputValueAsync());
        await apply.ClickAsync();
        CollectionAssert.AreEqual(new[] { NORTH }, await AppliedValues());

        await page.EvaluateAsync("""
            values => {
                testStore.list_headers[0].search_value = JSON.stringify({type:'autocomplete', values});
            }
            """, new[] { NORTH, SOUTH });
        await toggle.ClickAsync();
        Assert.AreEqual(NORTH + "," + SOUTH, await input.InputValueAsync());
        await apply.ClickAsync();
        CollectionAssert.AreEqual(new[] { NORTH, SOUTH }, await AppliedValues());

        await toggle.ClickAsync();
        await input.FillAsync(" West, , East ");
        await apply.ClickAsync();
        CollectionAssert.AreEqual(new[] { "West", "East" }, await AppliedValues());

        await toggle.ClickAsync();
        await input.FillAsync("Sample");
        await page.GetByRole(AriaRole.Option, new() { Name = SOUTH, Exact = true }).ClickAsync();
        await apply.ClickAsync();
        CollectionAssert.AreEqual(new[] { SOUTH }, await AppliedValues());
        Assert.AreEqual("Sample, South", (await toggle.InnerTextAsync()).Trim());

        await toggle.ClickAsync();
        await page.Locator("[data-column-filter-clear]").ClickAsync();
        Assert.AreEqual("", await page.EvaluateAsync<string>("() => testStore.list_headers[0].search_value"));
        await page.WaitForFunctionAsync("() => filterRequests.length > 1 && !('search[region]' in filterRequests.at(-1))");
        await toggle.ClickAsync();
        Assert.AreEqual("", await input.InputValueAsync());
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task ColumnResizeSupportsKeyboardPointerBoundsAndCleanup()
    {
        var browser = await Browser();
        var page = await Page(browser, "<table class='list'><list-table-header v-if='fwStore.count !== -1'></list-table-header></table>");
        await page.EvaluateAsync("() => { testStore.list_headers=[{field_name:'title',field_name_visible:'Title'}]; testStore.count=1; window.widthSaves=[]; testStore.api.post=async (_, data) => { widthSaves.push(JSON.parse(data.widths)); return {}; }; }");
        var resize = page.GetByRole(AriaRole.Button, new() { Name = "Resize Title", Exact = true });
        await resize.PressAsync("End");
        await page.WaitForFunctionAsync("() => widthSaves.length === 1");
        Assert.AreEqual(800, await page.EvaluateAsync<int>("() => testStore.columnWidths().title"));
        await resize.PressAsync("Home");
        await page.WaitForFunctionAsync("() => widthSaves.length === 2");
        Assert.AreEqual(60, await page.EvaluateAsync<int>("() => testStore.columnWidths().title"));
        var box = (await resize.BoundingBoxAsync())!;
        await page.Mouse.MoveAsync(box.X + 3, box.Y + 3);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(box.X + 250, box.Y + 3);
        await page.Mouse.UpAsync();
        await page.WaitForFunctionAsync("() => widthSaves.length === 3");
        await resize.DblClickAsync();
        await page.WaitForFunctionAsync("() => widthSaves.length >= 4");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.columnWidths().title >= 60 && testStore.columnWidths().title <= 800"));
        await page.Mouse.MoveAsync(box.X + 3, box.Y + 3);
        await page.Mouse.DownAsync();
        await page.EvaluateAsync("() => testStore.count = -1");
        var before = await page.EvaluateAsync<int>("() => widthSaves.length");
        await page.Mouse.UpAsync();
        Assert.AreEqual(before, await page.EvaluateAsync<int>("() => widthSaves.length"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => { testStore.list_user_view.widths = {unknown:99,title:900}; const widths=testStore.columnWidths(); return widths.title===800 && !(\"unknown\" in widths); }"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => {
                testStore.all_list_columns=Array.from({length:105},(_,index)=>({field_name:'field'+index}));
                testStore.list_headers=[testStore.all_list_columns[5]];
                testStore.list_user_view.widths=Object.fromEntries(testStore.all_list_columns.map((header,index)=>[header.field_name,index<5?0:100+index]));
                const widths=testStore.columnWidths();
                return Object.keys(widths).length===100 && !('field0' in widths) && widths.field104===204 && widths.field6===106;
            }
            """));
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            async () => {
                testStore.all_list_columns=[{field_name:'visible'},{field_name:'hidden'}];
                testStore.list_headers=[testStore.all_list_columns[0]];
                testStore.list_user_view.widths={visible:100,hidden:140}; testStore.is_list_edit=false;
                const oldCalls=[]; const newCalls=[]; let release;
                testStore.api={post:async (_,data)=>{oldCalls.push(data); await new Promise(resolve=>release=resolve); return {};}};
                const first=testStore.saveColumnWidth('visible',120);
                await new Promise(resolve=>setTimeout(resolve,0));
                testStore.api={post:async (_,data)=>{newCalls.push(data); return {};}}; testStore.is_list_edit=true;
                const second=testStore.saveColumnWidth('hidden',160); release(); await Promise.all([first,second]);
                return oldCalls.length===1 && oldCalls[0].is_list_edit===false && newCalls.length===1 && newCalls[0].is_list_edit===true
                    && JSON.parse(newCalls[0].widths).hidden===160;
            }
            """));
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            async () => {
                const previous={...testStore.list_user_view.widths};
                testStore.api={post:async()=>({success:false})};
                const saved=await testStore.saveColumnWidth('visible',300);
                return saved===false && JSON.stringify(testStore.list_user_view.widths)===JSON.stringify(previous);
            }
            """));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task FullTableLoadsSavedWidthsAndResizeStyles()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-table v-if='fwStore.count > 0'></list-table>");
        await page.EvaluateAsync("""
            () => {
                testStore.loadIndex = async () => {};
                testStore.list_headers = [{field_name:'title',field_name_visible:'Title'}, {field_name:'notes',field_name_visible:'Notes'}];
                testStore.list_rows = [{id:7,title:'Example',notes:'Text'}];
                testStore.list_user_view = {widths:{title:230}};
                testStore.count = 1;
            }
            """);
        await page.WaitForFunctionAsync("() => document.querySelector('table.list')?.style.tableLayout === 'fixed'");
        Assert.AreEqual("fixed", await page.Locator("table.list").EvaluateAsync<string>("el => getComputedStyle(el).tableLayout"));
        Assert.AreEqual(230, await page.Locator("th[data-fw-column='title']").EvaluateAsync<double>("el => el.getBoundingClientRect().width"), 1);
        Assert.AreEqual(4, await page.Locator("colgroup col").CountAsync());
        var handle = page.GetByRole(AriaRole.Button, new() { Name = "Resize Title", Exact = true });
        Assert.AreEqual("absolute|8px|col-resize|none", await handle.EvaluateAsync<string>("el => { const s=getComputedStyle(el); return [s.position,s.width,s.cursor,s.touchAction].join('|'); }"));
        Assert.AreEqual("1px|rgba(0, 0, 0, 0)", await handle.EvaluateAsync<string>("el => { const s=getComputedStyle(el); return [s.borderRightWidth,s.borderRightColor].join('|'); }"));
        await handle.HoverAsync();
        Assert.AreEqual("col-resize", await handle.EvaluateAsync<string>("el => getComputedStyle(el).cursor"), "The resize cursor must override Bootstrap's button cursor.");
        Assert.AreNotEqual("rgba(0, 0, 0, 0)", await handle.EvaluateAsync<string>("el => getComputedStyle(el).borderRightColor"));
        await page.Mouse.MoveAsync(0, 0);
        Assert.AreEqual("rgba(0, 0, 0, 0)", await handle.EvaluateAsync<string>("el => getComputedStyle(el).borderRightColor"));
        await handle.FocusAsync();
        Assert.AreNotEqual("rgba(0, 0, 0, 0)", await handle.EvaluateAsync<string>("el => getComputedStyle(el).borderRightColor"), "Keyboard focus should expose the resize control too.");
        Assert.AreEqual("relative", await page.Locator("th[data-fw-column='title']").EvaluateAsync<string>("el => getComputedStyle(el).position"));
        Assert.AreEqual("hidden", await page.Locator("td[data-fw-column='title']").EvaluateAsync<string>("el => getComputedStyle(el).overflow"));
        await page.EvaluateAsync("() => testStore.uioptions.list.table.rowButtons = false");
        await page.WaitForFunctionAsync("() => document.querySelectorAll('colgroup col').length === 3");
        Assert.AreEqual(3, await page.Locator("colgroup col").CountAsync());
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FixedWidthRowActionsRemainInsideTheirCellAndClickable(bool isButtonsLeft)
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <list-table v-if="fwStore.count > 0">
                <template #list-row-btn-prepend><a href="#" @click.prevent="fwStore.count++">Audit</a> </template>
                <template #list-row-btn-append> <a href="#" @click.prevent="fwStore.count++">History</a></template>
            </list-table>
            """);
        await page.EvaluateAsync("""
            isButtonsLeft => {
                testStore.loadIndex = async () => {};
                testStore.uioptions.list.table.isButtonsLeft = isButtonsLeft;
                testStore.uioptions.list.table.rowButtons.buttons = [{label:'Review record details',url:'review'}];
                testStore.list_headers = [{field_name:'title',field_name_visible:'Title'}];
                testStore.list_rows = [{id:7,title:'Example'}];
                testStore.list_user_view = {widths:{title:230}};
                window.customClicks = 0;
                testStore.onRowBtnCustomClick = () => customClicks++;
                window.deletes = 0;
                testStore.deleteRow = async () => { deletes++; return false; };
                testStore.count = 1;
            }
            """, isButtonsLeft);
        var controls = page.Locator("td.list-row-controls");
        await controls.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        Assert.AreEqual("nowrap", await controls.EvaluateAsync<string>("el => getComputedStyle(el).whiteSpace"));
        Assert.IsTrue(await controls.EvaluateAsync<bool>("""
            cell => {
                const bounds = cell.getBoundingClientRect();
                return [...cell.querySelectorAll('a')].every(link => [...link.getClientRects()].every(rect =>
                    rect.left >= bounds.left && rect.right <= bounds.right && rect.top >= bounds.top && rect.bottom <= bounds.bottom));
            }
            """), "Resizing must not let action links overlap adjacent cells, including custom actions.");
        await controls.GetByRole(AriaRole.Link, new() { Name = "Review record details", Exact = true }).ClickAsync();
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => customClicks"));
        await page.Locator("tbody input.multicb").CheckAsync();
        await controls.GetByRole(AriaRole.Link, new() { Name = "Delete", Exact = false }).Locator("span").ClickAsync();
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => deletes"));
        Assert.IsTrue(await page.Locator("tbody input.multicb").IsCheckedAsync(), "Clicking the delete icon must preserve selection after failure.");
        await controls.GetByRole(AriaRole.Link, new() { Name = "Audit", Exact = true }).ClickAsync();
        await controls.GetByRole(AriaRole.Link, new() { Name = "History", Exact = true }).ClickAsync();
        Assert.AreEqual(3, await page.EvaluateAsync<int>("() => testStore.count"));

        var initialControlsWidth = await controls.EvaluateAsync<double>("cell => cell.getBoundingClientRect().width");
        await page.EvaluateAsync("() => testStore.uioptions.list.table.rowButtons.buttons.push({label:'Additional action revealed after loading '.repeat(5),url:'extra'})");
        await page.WaitForFunctionAsync("width => document.querySelector('td.list-row-controls').getBoundingClientRect().width > width", initialControlsWidth);
        Assert.IsTrue(await controls.EvaluateAsync<bool>("""
            cell => [...cell.querySelectorAll('a')].every(link =>
                link.getClientRects().length === 1 && link.getBoundingClientRect().right <= cell.getBoundingClientRect().right)
            """), "Actions revealed by child updates must fit inside the fixed action column.");

        await page.EvaluateAsync("() => testStore.is_readonly = true");
        Assert.AreEqual("none", await controls.GetByRole(AriaRole.Link, new() { Name = "Review record details", Exact = true })
            .EvaluateAsync<string>("el => getComputedStyle(el).pointerEvents"));
        await controls.GetByRole(AriaRole.Link, new() { Name = "Review record details", Exact = true }).PressAsync("Enter");
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => customClicks"), "Read-only actions must also reject keyboard activation.");
        Assert.AreEqual(0, await controls.GetByRole(AriaRole.Link, new() { Name = "Delete", Exact = false }).CountAsync());

        await page.EvaluateAsync("() => { testStore.is_readonly = false; testStore.list_user_view.widths = {}; }");
        Assert.AreEqual("nowrap", await controls.EvaluateAsync<string>("el => getComputedStyle(el).whiteSpace"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task InlineNumberRendersCommaDecimalAndPreservesCancelAndPatchValues()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-table v-if='fwStore.is_list_edit'></list-table>", isRealListCells: true);
        await page.EvaluateAsync("""
            () => {
                const fields = [
                    {field:'ffloat', type:'number', label:'Float', min:0, max:2, step:0.25},
                    {field:'precise', type:'number', label:'Precision', step:'any'},
                    {field:'grouped', type:'number', label:'Grouped', step:'any'},
                    {field:'description', type:'input', label:'Description'},
                    {field:'level', type:'range', label:'Level', min:0, max:10, step:1}
                ];
                window.inlinePatches = [];
                testStore.XSS = 'list-token';
                testStore.api.get = async (path, {query}) => {
                    if (path !== '' || query.is_list_edit !== true) throw new Error('Expected an editable list request');
                    return {
                        is_list_edit:true,
                        list_headers:fields.map(({field,label}) => ({field_name:field, field_name_visible:label})),
                        showform_fields:fields,
                        list_rows:[{
                            id:'7', ffloat:'1,25', precise:'0.100000000000000000001',
                            grouped:'1.234,56', description:'1,25', level:'3'
                        }],
                        count:1
                    };
                };
                testStore.api.patch = async (id, request) => {
                    inlinePatches.push({id, request:JSON.parse(JSON.stringify(request))});
                    return {id};
                };
                testStore.is_list_edit = true;
            }
            """);

        var amount = page.Locator("#cell-7-ffloat");
        Assert.AreEqual("1.25", await amount.InputValueAsync());
        Assert.AreEqual("0.25", await amount.GetAttributeAsync("step"));
        Assert.IsTrue(await amount.EvaluateAsync<bool>("input => input.validity.valid"));
        Assert.AreEqual("0.100000000000000000001", await page.Locator("#cell-7-precise").InputValueAsync());
        Assert.AreEqual("", await page.Locator("#cell-7-grouped").InputValueAsync());
        Assert.AreEqual("1,25", await page.Locator("#cell-7-description").InputValueAsync());
        Assert.AreEqual("3", await page.Locator("#cell-7-level").InputValueAsync());
        Assert.AreEqual("1,25", await page.EvaluateAsync<string>("() => testStore.list_rows[0].ffloat"));

        await amount.FillAsync("1.75");
        await amount.PressAsync("Escape");
        Assert.AreEqual("1.25", await amount.InputValueAsync());
        Assert.AreEqual("1,25", await page.EvaluateAsync<string>("() => testStore.list_rows[0].ffloat"));
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => inlinePatches.length"));

        await amount.FillAsync("1.50");
        await amount.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => inlinePatches.length === 1");
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => {
                const {id, request} = inlinePatches[0];
                return id === '7' && request.XSS === 'list-token' && request.item.ffloat === 1.5
                    && Object.keys(request.item).length === 1;
            }
            """));

        await amount.FillAsync("");
        await amount.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => inlinePatches.length === 2");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => inlinePatches[1].request.item.ffloat === ''"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task InlineTextEnterSavesOnceAndMovesFocus()
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <list-table v-if="fwStore.count > 0"></list-table>
            <button type="button">Outside table</button>
            """, isRealListCells: true);
        await page.EvaluateAsync("""
            () => {
                testStore.is_list_edit = true;
                testStore.capabilities = {edit: true};
                testStore.list_headers = [{field_name: 'title', field_name_visible: 'Title', input_type: 'input'}];
                testStore.list_rows = [{id: '7', title: 'Before first'}, {id: '8', title: 'Before second'}];
                testStore.count = 2;
                window.inlinePatches = [];
                window.rejectNextInlinePatch = false;
                testStore.api.patch = async (id, {item}) => {
                    inlinePatches.push({id, title: item.title});
                    if (rejectNextInlinePatch) {
                        rejectNextInlinePatch = false;
                        throw new Error('Test save rejection');
                    }
                };
            }
            """);

        var first = page.Locator("#cell-7-title");
        var second = page.Locator("#cell-8-title");
        await first.PressAsync("Control+a");
        await first.PressSequentiallyAsync("Edited first");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => inlinePatches.length"));
        await first.PressAsync("Enter");
        await Assertions.Expect(second).ToBeFocusedAsync();

        await second.PressAsync("Control+a");
        await second.PressSequentiallyAsync("Edited second");
        var outside = page.GetByRole(AriaRole.Button, new() { Name = "Outside table" });
        await outside.ClickAsync();
        await page.WaitForFunctionAsync("() => inlinePatches.some(patch => patch.id === '8')");
        var patches = await page.EvaluateAsync<string[]>("() => inlinePatches.map(patch => patch.id + ': ' + patch.title)");
        CollectionAssert.AreEqual(new[] { "7: Edited first", "8: Edited second" }, patches, string.Join(", ", patches));

        await page.EvaluateAsync("() => { rejectNextInlinePatch = true; }");
        await second.PressAsync("Control+a");
        await second.PressSequentiallyAsync("Rejected edit");
        await second.PressAsync("Enter");
        await Assertions.Expect(second).ToBeFocusedAsync();
        var error = page.Locator("td[data-fw-column='title'] .invalid-tooltip");
        await Assertions.Expect(error).ToBeVisibleAsync();

        await second.PressAsync("Control+a");
        await second.PressSequentiallyAsync("Retried edit");
        await outside.ClickAsync();
        await page.WaitForFunctionAsync("() => inlinePatches.some(patch => patch.title === 'Retried edit')");
        patches = await page.EvaluateAsync<string[]>("() => inlinePatches.slice(2).map(patch => patch.id + ': ' + patch.title)");
        CollectionAssert.AreEqual(new[] { "8: Rejected edit", "8: Retried edit" }, patches, string.Join(", ", patches));
        await Assertions.Expect(error).ToHaveCountAsync(0);
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task FirstColumnResizePreservesOtherColumnsAndSingleLineActions(bool isEditable, bool isButtonsLeft)
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-table v-if='fwStore.count > 0'></list-table>", isRealListCells: true);
        await page.EvaluateAsync("""
            options => {
                testStore.loadIndex = async () => {};
                testStore.is_list_edit = options.isEditable;
                testStore.uioptions.list.table.isButtonsLeft = options.isButtonsLeft;
                testStore.uioptions.list.table.rowButtons.quickedit = {title:'Quick Edit'};
                testStore.list_headers = [
                    {field_name:'code',field_name_visible:'Code',input_type:'input'},
                    {field_name:'title',field_name_visible:'Display name',input_type:'input'},
                    {field_name:'email',field_name_visible:'Email',input_type:'email'},
                    {field_name:'is_active',field_name_visible:'CB',input_type:'cb'},
                    {field_name:'status',field_name_visible:'Status',input_type:'input'}];
                testStore.list_rows = [{id:'7',code:'D-7',title:'Example business record',email:'test@example.invalid',is_active:true,status:'Open'}];
                testStore.list_user_view = {widths:{},density:'table-sm'};
                testStore.count = 1;
                window.widthSaves = [];
                testStore.api.post = async (_,data) => { widthSaves.push(JSON.parse(data.widths)); return {}; };
                window.measureLayout = () => [...document.querySelector('table.list').tHead.rows[0].cells].map(cell => {
                    const rect=cell.getBoundingClientRect();
                    return {field:cell.dataset.fwColumn,width:rect.width,left:rect.left};
                });
                window.otherColumnsUnchanged = () => measureLayout().every((cell,index) =>
                    cell.field === 'email' || Math.abs(cell.width-beforeLayout[index].width) <= 1);
            }
            """, new { isEditable, isButtonsLeft });
        var table = page.Locator("table.list");
        var handle = page.GetByRole(AriaRole.Button, new() { Name = "Resize Email", Exact = true });
        await handle.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await page.EvaluateAsync("() => window.beforeLayout = measureLayout()");
        var box = (await handle.BoundingBoxAsync())!;
        await page.Mouse.MoveAsync(box.X + 4, box.Y + 4);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(box.X + 36, box.Y + 4);
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => otherColumnsUnchanged()"), "First drag must preserve all other rendered column widths.");
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => {
                const before=beforeLayout.find(cell=>cell.field==='email'), after=measureLayout().find(cell=>cell.field==='email');
                return Math.abs(after.left-before.left)<=1 && Math.abs(after.width-before.width-32)<=1;
            }
            """), "The dragged divider must stay under the pointer instead of jumping with the table layout.");
        await page.EvaluateAsync("""
            () => {
                window.actionMeasurements = 0;
                window.originalRangeRect = Range.prototype.getBoundingClientRect;
                Range.prototype.getBoundingClientRect = function() { actionMeasurements++; return originalRangeRect.call(this); };
            }
            """);
        await page.Mouse.MoveAsync(box.X + 40, box.Y + 4);
        await page.Mouse.MoveAsync(box.X + 44, box.Y + 4);
        await page.Mouse.MoveAsync(box.X + 36, box.Y + 4);
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => actionMeasurements"), "Further pointer moves must not remeasure every row's actions.");
        await page.EvaluateAsync("() => Range.prototype.getBoundingClientRect = originalRangeRect");
        await page.Mouse.UpAsync();
        await page.WaitForFunctionAsync("() => widthSaves.length === 1");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => Object.keys(widthSaves[0]).join(',')==='email' && otherColumnsUnchanged()"));
        Assert.AreEqual("nowrap", await page.Locator("td.list-row-controls").EvaluateAsync<string>("el => getComputedStyle(el).whiteSpace"));
        Assert.IsTrue(await page.Locator("td.list-row-controls").EvaluateAsync<bool>("""
            cell => {
                const bounds=cell.getBoundingClientRect(), links=[...cell.querySelectorAll('a')];
                return links.every(link=>link.getClientRects().length===1 && link.getBoundingClientRect().right<=bounds.right)
                    && Math.max(...links.map(link=>link.getBoundingClientRect().top))-Math.min(...links.map(link=>link.getBoundingClientRect().top))<2;
            }
            """), "All standard actions must remain on a single line inside their column.");

        await page.EvaluateAsync("() => testStore.list_user_view.widths = {}");
        await page.WaitForFunctionAsync("() => document.querySelector('table.list').style.tableLayout === ''");
        await page.EvaluateAsync("() => window.beforeLayout = measureLayout()");
        await handle.PressAsync("ArrowRight");
        await page.WaitForFunctionAsync("() => widthSaves.length === 2");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => otherColumnsUnchanged()"), "Keyboard resize after Reset must also preserve other columns.");

        await page.EvaluateAsync("() => testStore.list_user_view.widths = {}");
        await page.WaitForFunctionAsync("() => document.querySelector('table.list').style.tableLayout === ''");
        await page.EvaluateAsync("() => window.beforeLayout = measureLayout()");
        await handle.DblClickAsync();
        await page.WaitForFunctionAsync("() => widthSaves.length === 3");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => otherColumnsUnchanged()"), "Single-column auto-fit must preserve other columns.");
        var savedWidth = await page.EvaluateAsync<double>("() => testStore.columnWidths().email");
        await page.EvaluateAsync("() => testStore.count = 0");
        await table.WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await page.EvaluateAsync("() => testStore.count = 1");
        await page.WaitForFunctionAsync("() => document.querySelector('table.list')?.style.tableLayout === 'fixed'");
        Assert.AreEqual(savedWidth, await page.Locator("th[data-fw-column='email']").EvaluateAsync<double>("el => el.getBoundingClientRect().width"), 1);
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CtrlDoubleClickFitsVisibleColumnsInOneSaveAndRetainsHiddenWidths(bool isEditable)
    {
        var browser = await Browser();
        var title = new string('W', 120);
        var titleCell = isEditable ? "<input value='" + title + "'>" : title;
        var page = await Page(browser, "<table class='list'><list-table-header></list-table-header><tbody><tr><td></td>"
            + "<td data-fw-column='title'>" + titleCell + "</td>"
            + "<td data-fw-column='notes'>A medium length value</td><td data-fw-column='code'>x</td></tr></tbody></table>");
        await page.EvaluateAsync("""
            () => {
                testStore.uioptions.list.table.rowButtons=false;
                testStore.list_headers=[{field_name:'title',field_name_visible:'Title',is_sortable:true},
                    {field_name:'notes',field_name_visible:'Notes'},{field_name:'code',field_name_visible:'X'}];
                testStore.all_list_columns=[...testStore.list_headers,{field_name:'hidden'}];
                testStore.list_user_view={widths:{title:100,notes:333,code:333,hidden:190}};
                window.widthSaves=[]; window.sorts=0;
                testStore.setFilters=()=>sorts++;
                testStore.api.post=async(_,data)=>{widthSaves.push(JSON.parse(data.widths)); return {};};
            }
            """);
        var handle = page.GetByRole(AriaRole.Button, new() { Name = "Resize Title", Exact = true });
        await handle.DblClickAsync();
        await page.WaitForFunctionAsync("() => widthSaves.length===1");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => widthSaves[0].title===800 && widthSaves[0].notes===333 && widthSaves[0].code===333 && widthSaves[0].hidden===190"));
        await handle.DblClickAsync(new() { Modifiers = new[] { KeyboardModifier.Control } });
        await page.WaitForFunctionAsync("() => widthSaves.length===2");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => widthSaves[1].title===800 && widthSaves[1].notes>60 && widthSaves[1].notes<333 && widthSaves[1].code===60 && widthSaves[1].hidden===190 && sorts===0"));
        await page.EvaluateAsync("() => testStore.api.post=async()=>({success:false})");
        var previous = await page.EvaluateAsync<string>("() => JSON.stringify(testStore.columnWidths())");
        Assert.IsFalse(await page.EvaluateAsync<bool>("() => testStore.saveColumnWidths({title:80,notes:90,unknown:120})"));
        Assert.AreEqual(previous, await page.EvaluateAsync<string>("() => JSON.stringify(testStore.columnWidths())"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("demo", 45296, "12:34:56", null, "12:34:56", 45296)]
    [DataRow("1", 45296, "12:34:56", "12:34:57", "12:34:57", 45297)]
    [DataRow("30", 45270, "12:34:30", null, "12:34:30", 45270)]
    [DataRow("any", 45296, "12:34:56", "12:34:57.123", "12:34:57", 45297)]
    [DataRow("", 45296, "12:34", "12:35", "12:35", 45300)]
    [DataRow("300", 45000, "12:30", "12:35", "12:35", 45300)]
    public async Task NativeTimeForm_RendersAndSavesAtTheConfiguredPrecision(
        string step, int storedSeconds, string renderedTime, string? editedTime, string savedTime, int expectedSeconds)
    {
        var browser = await Browser();
        var page = await Page(browser, "<edit-form></edit-form>");
        var demoConfig = (FwDict)Utils.jsonDecodeOrThrow(TemplatePath("admin/demosvue/config.json"))!;
        var timeDef = ((List<object?>)demoConfig["showform_fields_details"]!).OfType<FwDict>().Single(def => def["field"].toStr() == "ftime");
        if (step != "demo")
        {
            timeDef.Remove("step");
            if (step.Length > 0)
                timeDef["step"] = step;
        }

        await page.EvaluateAsync("""
            ({timeDef, storedSeconds}) => {
                testStore.current_screen = 'edit';
                testStore.current_id = 7;
                testStore.form_tabs = [{tab:'details', label:'Details'}];
                testStore.showform_fields_tabs = {details:[timeDef, {field:'title', type:'input', label:'Title'}]};
                testStore.edit_data = {id:7, i:{id:7, title:'Before', ftime:storedSeconds}};
                window.timePosts = [];
                testStore.api.post = async (id, payload) => {
                    timePosts.push({id, payload});
                    return {id};
                };
            }
            """, new { timeDef, storedSeconds });

        var time = page.Locator("[data-fw-field='ftime'] input[type='time']");
        string initialValue = await time.InputValueAsync();
        Assert.IsTrue(await time.EvaluateAsync<bool>("input => input.checkValidity()"));
        var title = page.GetByRole(AriaRole.Textbox, new() { Name = "Title", Exact = true });
        await title.FillAsync("After");
        if (editedTime is not null)
            await time.FillAsync(editedTime);

        await page.Locator("#FEdit").EvaluateAsync("form => form.requestSubmit()");
        await page.WaitForFunctionAsync("() => timePosts.length > 0 && testStore.savedStatus === true");
        Assert.AreEqual(7, await page.EvaluateAsync<int>("() => timePosts.at(-1).id"));
        Assert.AreEqual("After", await page.EvaluateAsync<string>("() => timePosts.at(-1).payload.item.title"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => Number.isInteger(timePosts.at(-1).payload.item.ftime)"));
        Assert.AreEqual(expectedSeconds, await page.EvaluateAsync<int>("() => timePosts.at(-1).payload.item.ftime"));
        Assert.AreEqual(renderedTime, initialValue);
        await Assertions.Expect(time).ToHaveValueAsync(savedTime);
        Assert.AreEqual(step == "demo" ? "1" : step.Length > 0 ? step : null, await time.GetAttributeAsync("step"));
        if (step == "demo")
        {
            Assert.AreEqual("12:34", await page.EvaluateAsync<string>("() => AppUtils.formatTime(45296)"));
            Assert.AreEqual(45240, await page.EvaluateAsync<int>("() => AppUtils.timeToSeconds('12:34:56')"));
        }

        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("demo", 45296, "12:34:56", "12:34:57", 45297)]
    [DataRow("any", 45296, "12:34:56", "12:34:57.123", 45297)]
    [DataRow("", 45296, "12:34", "12:35", 45300)]
    [DataRow("300", 45000, "12:30", "12:35", 45300)]
    public async Task NativeTimeCell_PatchesSecondsAtTheConfiguredPrecision(
        string step, int storedSeconds, string renderedTime, string editedTime, int expectedSeconds)
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-table v-if='fwStore.count > 0'></list-table>", isRealListCells: true);
        var demoConfig = (FwDict)Utils.jsonDecodeOrThrow(TemplatePath("admin/demosvue/config.json"))!;
        var timeDef = ((List<object?>)demoConfig["showform_fields_details"]!).OfType<FwDict>().Single(def => def["field"].toStr() == "ftime");
        if (step.Length == 0)
            timeDef.Remove("step");
        else if (step != "demo")
            timeDef["step"] = step;

        await page.EvaluateAsync("""
            ({timeDef, storedSeconds}) => {
                testStore.is_list_edit = true;
                testStore.capabilities = {edit: true};
                testStore.list_rows = [{id: '7', ftime: storedSeconds}];
                testStore.list_headers = [{field_name: 'ftime', field_name_visible: 'Time'}];
                testStore.form_tabs = [{tab: 'details', label: 'Details'}];
                testStore.showform_fields_tabs = {details: [timeDef]};
                testStore.showform_fields = [];
                testStore.applyDefaultsAfterLoad({showform_fields: testStore.showform_fields});
                testStore.count = 1;
                window.timePatches = [];
                testStore.api.patch = async (id, payload) => { timePatches.push({id, payload}); };
            }
            """, new { timeDef, storedSeconds });

        var time = page.Locator("td[data-fw-column='ftime'] input[type='time']");
        var initialValue = await time.InputValueAsync();
        Assert.AreEqual(step == "demo" ? "1" : step.Length > 0 ? step : null, await time.GetAttributeAsync("step"));
        Assert.IsTrue(await time.EvaluateAsync<bool>("input => input.checkValidity()"));
        Assert.AreEqual(storedSeconds, await page.EvaluateAsync<int>("() => testStore.list_rows[0].ftime"));
        await time.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => timePatches.length === 1");
        Assert.AreEqual(storedSeconds, await page.EvaluateAsync<int>("() => timePatches[0].payload.item.ftime"));

        await time.FillAsync(editedTime);
        await page.WaitForFunctionAsync("() => timePatches.length === 2");
        Assert.AreEqual("7", await page.EvaluateAsync<string>("() => timePatches[1].id"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => Number.isInteger(timePatches[1].payload.item.ftime)"));
        Assert.AreEqual(expectedSeconds, await page.EvaluateAsync<int>("() => timePatches[1].payload.item.ftime"));
        Assert.AreEqual(renderedTime, initialValue);
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task ValidationRevealsTabAndFieldsetAndReadonlyOnEditFieldsStayReadOnly()
    {
        var browser = await Browser();
        var page = await Page(browser, "<edit-form></edit-form>");
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.uioptions.edit.is_validation_summary=true;
                testStore.form_tabs=[{tab:'',label:'Main'},{tab:'details',label:'Details'}];
                testStore.showform_fields_tabs={'':[],details:[{type:'fieldset',label:'Values'},{field:'code',type:'input',label:'Code',is_edit_readonly:true,help_text:'Set when creating the record; read-only when editing.'},{field:'title',type:'input',label:'Title'},{type:'end_fieldset'}]};
                testStore.edit_data={id:7,i:{id:7,code:'Fixed',title:'Entered'},save_result:{error:{message:'Review'},form_issues:[{severity:'error',field:'title',tab:'details',message:'Check title',value:'<img src=x onerror=alert(1)>'},{severity:'warning',field:'code',message:'Check code'}]}};
            }
            """);
        await page.GetByRole(AriaRole.Button, new() { Name = "Title: Check title", Exact = true }).ClickAsync();
        await page.WaitForFunctionAsync("() => document.activeElement?.closest('[data-fw-field]')?.dataset.fwField === 'title'");
        Assert.AreEqual(0, await page.Locator("[data-fw-field='code'] input").CountAsync());
        Assert.AreEqual("Set when creating the record; read-only when editing.", await page.Locator("[data-fw-field='code'] .form-text").InnerTextAsync());
        Assert.AreEqual(0, await page.Locator("img[src='x']").CountAsync());
        await page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Values") }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Title: Check title", Exact = true }).ClickAsync();
        await page.WaitForFunctionAsync("() => !document.querySelector('.fw-fieldset.is-collapsed')");
        await page.EvaluateAsync("() => { testStore.current_id=0; testStore.edit_data.id=0; testStore.edit_data.i.id=0; testStore.form_tabs=[]; testStore.showform_fields=[{field:'code',type:'input',label:'Code',is_edit_readonly:true,help_text:'Set when creating the record; read-only when editing.'}]; }");
        await page.Locator("[data-fw-field='code'] input").WaitForAsync(new() { State = WaitForSelectorState.Visible });
        Assert.AreEqual("Set when creating the record; read-only when editing.", await page.Locator("[data-fw-field='code'] .form-text").InnerTextAsync());
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => {
                testStore.edit_data.save_result={error:{details:{title:true,REQUIRED:true,other:true,INVALID:true}},
                    form_issues:[{severity:'error',field:'title',message:'Structured title'}]};
                const issues=testStore.formIssues();
                return issues.length===2 && issues[0].field==='title' && issues[0].message==='Structured title'
                    && issues[1].field==='other' && issues[1].message==='Required field';
            }
            """));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task ValidationPresentationUsesOneFieldMessageOptionalSummaryAndDeduplicatedToast()
    {
        var browser = await Browser();
        var page = await Page(browser, "<edit-form></edit-form>");
        await page.EvaluateAsync("""
            async () => {
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.showform_fields=[{field:'email',type:'email',label:'Email'},{field:'title',type:'input',label:'Title'}];
                testStore.edit_data={id:7,i:{id:7,email:'bad',title:''}};
                window.invalidResponse={error:{message:'Please review your input',details:{email:'EMAIL',title:true}},
                    form_issues:[{severity:'error',field:'email',message:'Invalid Email'}]};
                testStore.api.post=async()=>invalidResponse;
                await testStore.saveEditData();
            }
            """);
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => toasts.length"));
        Assert.AreEqual(0, await page.Locator(".alert-danger").CountAsync(), "Ordinary validation has no global alert; summary defaults off.");
        Assert.AreEqual(1, await page.Locator("[data-fw-field='email'] .fw-field-feedback").CountAsync());
        Assert.AreEqual("Invalid Email", (await page.Locator("[data-fw-field='email'] .fw-field-feedback").InnerTextAsync()).Trim());
        Assert.AreEqual("Required field", (await page.Locator("[data-fw-field='title'] .fw-field-feedback").InnerTextAsync()).Trim());
        Assert.AreEqual(2, await page.Locator("input.is-invalid").CountAsync());
        await page.EvaluateAsync("async () => { testStore.uioptions.edit.is_validation_summary=true; await testStore.saveEditData(); }");
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => toasts.length"), "Repeated autosave failures must not repeat the same toast.");
        Assert.AreEqual(1, await page.Locator(".fw-validation-summary.alert-danger").CountAsync());
        Assert.AreEqual(0, await page.Locator(".fw-validation-summary ul,.fw-validation-summary li").CountAsync());
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => {
                const summary = document.querySelector('.fw-validation-summary');
                const label = document.createRange(), link = document.createRange();
                label.selectNodeContents(summary.querySelector('.fw-semibold'));
                link.selectNodeContents(summary.querySelector('button'));
                return Math.abs(label.getBoundingClientRect().top - link.getBoundingClientRect().top) < 1;
            }
            """), "Summary label and field-link text must share the same baseline.");
        await page.GetByRole(AriaRole.Button, new() { Name = "Email: Invalid Email", Exact = true }).ClickAsync();
        await page.WaitForFunctionAsync("() => document.activeElement?.closest('[data-fw-field]')?.dataset.fwField==='email'");
        await page.EvaluateAsync("""
            async () => {
                testStore.api.post=async()=>({id:7,form_issues:[{severity:'warning',field:'email',message:'Check address'}]});
                await testStore.saveEditData();
            }
            """);
        Assert.AreEqual(0, await page.Locator("input.is-invalid").CountAsync());
        Assert.AreEqual(1, await page.Locator(".fw-validation-summary.alert-warning").CountAsync());
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.savedStatus && !testStore.failedFormTabs.length && toasts.length===1"));
        await page.EvaluateAsync("async () => { testStore.edit_data.i.email='bad again'; testStore.api.post=async()=>invalidResponse; await testStore.saveEditData(); }");
        Assert.AreEqual(2, await page.EvaluateAsync<int>("() => toasts.length"), "A new failure after a successful save must notify again.");
        await page.EvaluateAsync("async () => { testStore.api.post=async()=>{throw {response:403,body:{error:{message:'Permission denied'}}};}; await testStore.saveEditData(); }");
        Assert.AreEqual(0, await page.Locator(".fw-validation-summary").CountAsync());
        Assert.AreEqual("Permission denied", (await page.Locator(".alert-danger").InnerTextAsync()).Trim());
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task FilterToggleKeepsItsPositionAndDraftValuesWhenCollapsed()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-header></list-header><list-filters></list-filters><div id='table-start'>List table</div>");
        var toggle = page.Locator(".fw-filter-toggle");
        var search = page.Locator("#list-filters-s");
        await search.FillAsync("Keep this filter");
        var expanded = await toggle.BoundingBoxAsync();
        var panel = await page.Locator(".fw-filter-panel").BoundingBoxAsync();
        var form = await page.Locator("[data-list-filter]").BoundingBoxAsync();
        Assert.AreEqual(panel!.Y, form!.Y, 0.5, "The toggle must not add space above the open form.");
        Assert.AreEqual("Hide filters", await toggle.GetAttributeAsync("title"));
        Assert.AreEqual(0, await page.Locator(".page-header .fw-filter-toggle").CountAsync());
        await toggle.ClickAsync();
        Assert.IsFalse(await search.IsVisibleAsync());
        Assert.AreEqual("Show filters", await toggle.GetAttributeAsync("title"));
        Assert.AreEqual("false", await toggle.GetAttributeAsync("aria-expanded"));
        var collapsed = await toggle.BoundingBoxAsync();
        var collapsedPanel = await page.Locator(".fw-filter-panel").BoundingBoxAsync();
        var tableStart = await page.Locator("#table-start").BoundingBoxAsync();
        Assert.AreEqual(0, collapsedPanel!.Height, "The collapsed panel must reserve no vertical space.");
        Assert.AreEqual(panel.Y, tableStart!.Y, 0.5, "The table must reclaim all filter-panel space.");
        Assert.AreEqual(expanded!.X, collapsed!.X, 0.5);
        Assert.AreEqual(expanded.Y, collapsed.Y, 0.5);
        Assert.AreEqual(expanded.Width, collapsed.Width);
        Assert.AreEqual(expanded.Height, collapsed.Height);
        await toggle.PressAsync("Enter");
        Assert.IsTrue(await search.IsVisibleAsync());
        Assert.AreEqual("Keep this filter", await search.InputValueAsync());
        Assert.AreEqual("true", await toggle.GetAttributeAsync("aria-expanded"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FormDateCombo_KeepsIncompleteDraftWithoutAutosaving(bool isPane)
    {
        var page = await FormDateComboPage(isPane, null);
        var controls = page.Locator("[data-fw-field='fdate_combo'] select");

        await controls.Nth(0).SelectOptionAsync("12");
        await page.Clock.RunForAsync(3100);
        Assert.AreEqual("[]", await page.EvaluateAsync<string>("() => JSON.stringify(datePosts.map(post => post.item.fdate_combo))"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.edit_data.i.fdate_combo === null"));
        await Assertions.Expect(controls.Nth(0)).ToHaveValueAsync("12");

        await controls.Nth(1).SelectOptionAsync("2");
        await page.Clock.RunForAsync(3100);
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => datePosts.length"));
        await Assertions.Expect(controls.Nth(0)).ToHaveValueAsync("12");
        await Assertions.Expect(controls.Nth(1)).ToHaveValueAsync("2");

        await controls.Nth(2).SelectOptionAsync("2026");
        await page.Clock.RunForAsync(600);
        CollectionAssert.AreEqual(new[] { "2026-02-12" }, await page.EvaluateAsync<string[]>("() => datePosts.map(post => post.item.fdate_combo)"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public async Task FormDateCombo_KeepsImpossibleDraftAndSavesOnlyValidOrIntentionalClear(bool isPane, bool isRequired)
    {
        const string savedDate = "2026-01-31T00:00:00";
        var page = await FormDateComboPage(isPane, savedDate, isRequired);
        var field = page.Locator("[data-fw-field='fdate_combo']");
        var day = field.Locator("select").Nth(0);
        var month = field.Locator("select").Nth(1);
        var feedback = field.Locator(".invalid-feedback");

        await month.SelectOptionAsync("2");
        await page.Clock.RunForAsync(3100);
        Assert.AreEqual("[]", await page.EvaluateAsync<string>("() => JSON.stringify(datePosts.map(post => post.item.fdate_combo))"),
            "An impossible date must not autosave an empty stored value.");
        Assert.AreEqual(savedDate, await page.EvaluateAsync<string>("() => testStore.edit_data.i.fdate_combo"));
        await Assertions.Expect(day).ToHaveValueAsync("31");
        await Assertions.Expect(month).ToHaveValueAsync("2");
        await Assertions.Expect(feedback).ToHaveTextAsync("Invalid value");

        var title = page.Locator("[data-fw-field='title'] input");
        await title.FillAsync("After");
        await title.PressAsync("Tab");
        await page.Clock.RunForAsync(600);
        Assert.AreEqual("After", await page.EvaluateAsync<string>("() => datePosts[0].item.title"));
        CollectionAssert.AreEqual(new[] { savedDate }, await page.EvaluateAsync<string[]>("() => datePosts.map(post => post.item.fdate_combo)"));
        await Assertions.Expect(month).ToHaveValueAsync("2");

        await month.SelectOptionAsync("1");
        await page.Clock.RunForAsync(3100);
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => datePosts.length"), "Restoring the saved date is a no-op.");
        await Assertions.Expect(feedback).ToHaveCountAsync(0);

        await month.SelectOptionAsync("2");
        await day.SelectOptionAsync("28");
        await page.Clock.RunForAsync(600);
        CollectionAssert.AreEqual(new[] { savedDate, "2026-02-28" }, await page.EvaluateAsync<string[]>("() => datePosts.map(post => post.item.fdate_combo)"));
        await Assertions.Expect(feedback).ToHaveCountAsync(0);

        await day.SelectOptionAsync("");
        await page.Clock.RunForAsync(3100);
        var expected = isRequired ? new[] { savedDate, "2026-02-28" } : new[] { savedDate, "2026-02-28", "" };
        CollectionAssert.AreEqual(expected, await page.EvaluateAsync<string[]>("() => datePosts.map(post => post.item.fdate_combo)"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FormDateCombo_RetriesRejectedDateAndClear(bool isPane)
    {
        var page = await FormDateComboPage(isPane, "2026-01-31T00:00:00");
        await page.EvaluateAsync("""
            () => {
                const rejected = new Set();
                testStore.api.post = async (id, request) => {
                    const value = request.item.fdate_combo;
                    datePosts.push(request);
                    if (!rejected.has(value)) {
                        rejected.add(value);
                        return { success: false, error: { message: 'Try saving again' } };
                    }
                    return { id };
                };
            }
            """);
        var field = page.Locator("[data-fw-field='fdate_combo']");
        var day = field.Locator("select").Nth(0);
        var month = field.Locator("select").Nth(1);

        await month.SelectOptionAsync("2");
        await day.SelectOptionAsync("28");
        await page.Clock.RunForAsync(600);
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.failedFormTabs.some(failure => failure.tab === 'details')"));
        await day.SelectOptionAsync("31");
        await Assertions.Expect(field.Locator(".invalid-feedback")).ToHaveTextAsync("Invalid value");
        await day.SelectOptionAsync("28");
        await page.Clock.RunForAsync(600);
        CollectionAssert.AreEqual(new[] { "2026-02-28", "2026-02-28" },
            await page.EvaluateAsync<string[]>("() => datePosts.map(post => post.item.fdate_combo)"),
            "Correcting a rejected date should submit it again.");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.failedFormTabs.length === 0"));

        await day.SelectOptionAsync("");
        await page.Clock.RunForAsync(600);
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.failedFormTabs.some(failure => failure.tab === 'details')"));
        await day.SelectOptionAsync("28");
        await day.SelectOptionAsync("");
        await page.Clock.RunForAsync(600);
        CollectionAssert.AreEqual(new[] { "2026-02-28", "2026-02-28", "", "" },
            await page.EvaluateAsync<string[]>("() => datePosts.map(post => post.item.fdate_combo)"),
            "A rejected intentional clear should remain retryable.");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.failedFormTabs.length === 0"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FormDateCombo_LeavingNullDraftBlankDoesNotRetryUnrelatedFailure(bool isPane)
    {
        var page = await FormDateComboPage(isPane, null);
        await page.EvaluateAsync("""
            () => {
                testStore.api.post = async (_, request) => {
                    datePosts.push(request);
                    return { success: false, error: { message: 'Title save failed' } };
                };
            }
            """);
        var title = page.Locator("[data-fw-field='title'] input");
        await title.FillAsync("Edited title");
        await title.PressAsync("Tab");
        await page.Clock.RunForAsync(600);
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.failedFormTabs.some(failure => failure.tab === 'details')"));

        var day = page.Locator("[data-fw-field='fdate_combo'] select").Nth(0);
        await day.SelectOptionAsync("12");
        await day.SelectOptionAsync("");
        await page.Clock.RunForAsync(3100);

        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => datePosts.length"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.edit_data.i.fdate_combo === null"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(null, "", "")]
    [DataRow("2026-01-31T00:00:00", "31", "1")]
    public async Task FormDateCombo_DiscardsDraftWhenAnotherRecordHasSameDate(string? initialDate, string expectedDay, string expectedMonth)
    {
        var page = await FormDateComboPage(false, initialDate);
        var field = page.Locator("[data-fw-field='fdate_combo']");
        var day = field.Locator("select").Nth(0);
        var month = field.Locator("select").Nth(1);
        if (initialDate == null)
            await day.SelectOptionAsync("12");
        else
            await month.SelectOptionAsync("2");

        await page.EvaluateAsync("""
            async ({ initialDate }) => {
                testStore.base_url = '/Admin/Demo';
                testStore.api.get = async id => ({ id, i: { id, title: 'Next record', fdate_combo: initialDate } });
                await testStore.openEditScreen(8);
            }
            """, new { initialDate });

        Assert.AreEqual(8, await page.EvaluateAsync<int>("() => testStore.edit_data.id"));
        Assert.AreEqual(expectedDay, await day.InputValueAsync());
        Assert.AreEqual(expectedMonth, await month.InputValueAsync());
        await Assertions.Expect(field.Locator(".invalid-feedback")).ToHaveCountAsync(0);
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => datePosts.length"));
        await AssertNoClientErrors(page);
    }

    private static async Task<IPage> FormDateComboPage(bool isPane, string? initialDate, bool isRequired = false)
    {
        var page = await Page(await Browser(), isPane ? "<list-edit-pane></list-edit-pane>" : "<edit-form></edit-form>");
        await page.Clock.InstallAsync();
        await page.EvaluateAsync("""
            ({ isPane, initialDate, isRequired }) => {
                testStore.current_screen = isPane ? 'list' : 'edit';
                testStore.current_id = 7;
                testStore.is_list_edit_pane = isPane;
                testStore.is_quick_edit_keep_context = true;
                testStore.form_tabs = [{tab:'details',label:'Details'}];
                testStore.showform_fields_tabs = {details:[
                    {field:'fdate_combo',type:'date_combo',label:'Date combo',required:isRequired},
                    {field:'title',type:'input',label:'Title'}
                ]};
                testStore.edit_data = {id:7,i:{id:7,title:'Before',fdate_combo:initialDate}};
                window.datePosts = [];
                testStore.api.post = async (id, req) => { datePosts.push(req); return {id}; };
            }
            """, new { isPane, initialDate, isRequired });
        return page;
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task SaveFailuresWarningsDuplicateCallsPermissionsAndVisibilityKeepTheirContracts()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-header></list-header>");
        await page.EvaluateAsync("""
            () => {
                testStore.base_url='/Items'; testStore.current_screen='list'; testStore.is_list_edit_pane=true;
                testStore.edit_data={id:7,i:{id:7,title:'Draft'}};
                window.reloads=0; testStore.loadIndex=async () => reloads++;
                window.posts=0; testStore.api.post=async () => { posts++; return {error:{message:'No'},form_issues:[{severity:'error',field:'title',message:'Invalid'}]}; };
            }
            """);
        await page.EvaluateAsync("async () => { await testStore.saveEditData(); }");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => reloads"));
        await page.EvaluateAsync("async () => { testStore.api.post=async () => { posts++; await new Promise(resolve=>setTimeout(resolve,50)); return {id:7,form_issues:[{severity:'warning',field:'title',message:'Review'}]}; }; await Promise.all([testStore.saveEditData(),testStore.saveEditData()]); }");
        Assert.AreEqual(2, await page.EvaluateAsync<int>("() => posts"));
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => reloads"));
        await page.EvaluateAsync("() => { testStore.capabilities={create:false,edit:false,delete:false}; }");
        Assert.AreEqual(0, await page.GetByRole(AriaRole.Button, new() { Name = "Add New", Exact = false }).CountAsync());
        await page.EvaluateAsync("async () => { await testStore.saveEditData(); }");
        Assert.AreEqual(2, await page.EvaluateAsync<int>("() => posts"));
        Assert.IsFalse(await page.EvaluateAsync<bool>("() => { testStore.list_rows=[{id:7},{id:8,_capabilities:{delete:false}}]; testStore.hchecked_rows={7:1,8:1}; return testStore.canDeleteSelection(); }"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => { testStore.capabilities.delete=true; testStore.hchecked_rows={7:1}; return testStore.canDeleteSelection(); }"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => { testStore.restoreFilterVisibility(); testStore.toggleFilterPanel(); testStore.restoreFilterVisibility(); return !testStore.is_filter_panel_open; }"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => { testStore.base_url='/Other'; testStore.restoreFilterVisibility(); return testStore.is_filter_panel_open; }"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => { Object.defineProperty(window,'localStorage',{get:()=>{throw new Error('blocked');}}); testStore.restoreFilterVisibility(); return testStore.is_filter_panel_open; }"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task AddNewUsesCreateCapabilityWhileExistingRowEditIsDenied()
    {
        var browser = await Browser();
        var page = await Page(browser, "<edit-header></edit-header>");
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.capabilities={create:true,edit:false};
                testStore.edit_data={id:7,i:{id:7,title:'Read only row',_capabilities:{edit:false}},subtables:{},save_result:{}};
                window.opened=[]; testStore.openEditScreen=async id => opened.push(id);
            }
            """);

        var addNew = page.GetByRole(AriaRole.Button, new() { Name = "Add New", Exact = false });
        Assert.IsFalse(await page.EvaluateAsync<bool>("() => testStore.canSaveForm()"));
        Assert.IsTrue(await addNew.IsEnabledAsync());
        await addNew.ClickAsync();
        CollectionAssert.AreEqual(new[] { 0 }, await page.EvaluateAsync<int[]>("() => opened"));

        await page.EvaluateAsync("() => { testStore.edit_save_states.push({form:testStore.edit_data,requests:[]}); }");
        Assert.IsFalse(await addNew.IsEnabledAsync(), "An active save still guards navigation to a new record.");
        await page.EvaluateAsync("() => { testStore.edit_save_states=[]; testStore.is_readonly=true; }");
        Assert.AreEqual(0, await page.GetByRole(AriaRole.Button, new() { Name = "Add New", Exact = false }).CountAsync(), "Read-only mode still removes create actions.");
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task QuickEditPaneAutosavesFromListScreen()
    {
        var browser = await Browser();
        var page = await Page(browser, "<list-edit-pane></list-edit-pane>");
        await page.EvaluateAsync("""
            async () => {
                testStore.current_screen='list'; testStore.current_id=0;
                testStore.is_quick_edit_keep_context=true; testStore.is_initial_load=false;
                testStore.showform_fields=[{field:'title',type:'input',label:'Title'},{field:'description',type:'textarea',label:'Description'}];
                window.posts=[];
                testStore.api.get=async id => id===7
                    ? {id:7,i:{id:7,title:'Before',description:''},subtables:{}}
                    : {list_rows:[{id:7,title:'After'}],count:1};
                testStore.api.post=async (_,req) => { posts.push(req); return {id:7}; };
                await testStore.openEditPane(7);
            }
            """);
        await page.Locator("[data-fw-field='title'] input").FillAsync("After");
        await page.Locator("[data-fw-field='description'] textarea").ClickAsync();
        await page.WaitForFunctionAsync("() => posts.length===1");
        Assert.AreEqual("After", await page.EvaluateAsync<string>("() => posts[0].item.title"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.is_list_edit_pane && testStore.savedStatus===true"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("older-first")]
    [DataRow("older-last")]
    [DataRow("older-error")]
    public async Task QuickEditPane_OnlyTheLatestRecordOwnsTheFormAndSpinner(string order)
    {
        var page = await DeferredQuickEditPage(await Browser());
        var quickEdit = page.Locator(".on-quickedit");
        await quickEdit.Nth(0).ClickAsync();
        await quickEdit.Nth(1).ClickAsync();
        await page.WaitForFunctionAsync("() => itemResponses.size === 2");
        var input = page.Locator(".list-edit-pane [data-fw-field='title'] input");

        if (order == "older-last")
        {
            await page.EvaluateAsync("() => completeItemLoad(8)");
            Assert.AreEqual("Second", await input.InputValueAsync());
        }

        bool isError = order == "older-error";
        await page.EvaluateAsync("failed => completeItemLoad(7, failed)", isError);
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => itemErrors.length"));
        if (order != "older-last")
        {
            Assert.IsTrue(await page.Locator(".list-edit-pane .spinner-border").IsVisibleAsync());
            Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.loading_progress < 100"));
            await page.EvaluateAsync("failed => completeItemLoad(8, failed)", isError);
        }

        if (isError)
        {
            CollectionAssert.AreEqual(new[] { "loadItem" }, await page.EvaluateAsync<string[]>("() => itemErrors"));
            Assert.AreEqual(0, await input.CountAsync());
        }
        else
            Assert.AreEqual("Second", await input.InputValueAsync());
        await page.WaitForFunctionAsync("() => !testStore.is_loading_item");
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("close")]
    [DataRow("list")]
    [DataRow("new")]
    public async Task QuickEditPane_LeavingWhileLoadingDoesNotRestoreTheOldRecord(string destination)
    {
        var page = await DeferredQuickEditPage(await Browser());
        await page.Locator(".on-quickedit").First.ClickAsync();
        await page.WaitForFunctionAsync("() => itemResponses.has(7)");

        if (destination == "close")
            await page.Locator(".list-edit-pane").GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
        else if (destination == "list")
            await page.EvaluateAsync("() => testStore.openListScreen()");
        else
            await page.EvaluateAsync("async () => { await testStore.openEditScreen(0); testStore.edit_data.i.title = 'New draft'; }");

        await page.EvaluateAsync("() => completeItemLoad(7)");
        if (destination == "new")
            Assert.AreEqual("New draft", await page.EvaluateAsync<string>("() => testStore.edit_data.i.title"));
        else
            Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.edit_data === null"));
        Assert.IsFalse(await page.EvaluateAsync<bool>("() => testStore.is_list_edit_pane || testStore.is_loading_item"));
        await AssertNoClientErrors(page);
    }

    private static async Task<IPage> DeferredQuickEditPage(IBrowser browser)
    {
        var page = await Page(browser, "<list-table></list-table>");
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen = 'list';
                testStore.base_url = '/Items';
                testStore.capabilities = {edit: true, create: true};
                testStore.list_rows = [{id: 7}, {id: 8}];
                testStore.count = 2;
                testStore.uioptions.list.table.isButtonsLeft = true;
                testStore.showform_fields = [{field: 'title', type: 'input', label: 'Title'}];
                window.itemResponses = new Map();
                window.itemErrors = [];
                const openings = new Map();
                const openEditPane = testStore.openEditPane;
                testStore.openEditPane = id => {
                    const opening = openEditPane(id);
                    openings.set(id, opening);
                    return opening;
                };
                testStore.api.get = id => new Promise((resolve, reject) => itemResponses.set(id, {resolve, reject}));
                testStore.handleError = (_, caller) => itemErrors.push(caller);
                window.completeItemLoad = async (id, failed = false) => {
                    const response = itemResponses.get(id);
                    if (failed) response.reject(new Error('Earlier request failed.'));
                    else response.resolve({id, i: {id, title: id === 7 ? 'First' : 'Second'}, subtables: {}});
                    await openings.get(id);
                };
            }
            """);
        return page;
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task QuickEditSaveRefreshesListAndPreservesFocusedDraftContext()
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <div class="list-edit-pane" style="height:60px;overflow:auto">
                <div style="height:100px"></div>
                <input v-if="fwStore.edit_data" id="quick-draft" v-model="fwStore.edit_data.i.title">
            </div>
            <div id="list-count">{{fwStore.count}}</div>
            <div id="first-row">{{fwStore.list_rows[0]?.title}}</div>
            """);
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='list'; testStore.current_id=7; testStore.is_list_edit_pane=true;
                testStore.is_quick_edit_keep_context=true; testStore.is_initial_load=false;
                testStore.edit_data={id:7,i:{id:7,title:'Draft changed'},subtables:{},save_result:{}};
                testStore.list_rows=[{id:7,title:'Before'}]; testStore.count=1;
                window.posts=0; window.gets=0; window.handled=[];
                testStore.handleError=(error, source) => handled.push(source);
                testStore.api.post=async () => { posts++; return {id:7}; };
                testStore.api.get=async () => { gets++; return {list_rows:[{id:7,title:'After'},{id:8,title:'Added'}],count:2}; };
            }
            """);
        var input = page.Locator("#quick-draft");
        await input.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await page.EvaluateAsync("""
            () => {
                const pane=document.querySelector('.list-edit-pane'); const input=document.querySelector('#quick-draft');
                input.focus(); input.setSelectionRange(2, 7); pane.scrollTop=75; window.expectedPaneScroll=pane.scrollTop;
            }
            """);
        await page.EvaluateAsync("async () => { await testStore.saveEditData(); }");
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => posts"));
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => gets"));
        Assert.AreEqual("2", await page.Locator("#list-count").TextContentAsync());
        Assert.AreEqual("After", await page.Locator("#first-row").TextContentAsync());
        Assert.AreEqual("Draft changed", await input.InputValueAsync());
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => document.activeElement?.id==='quick-draft' && document.activeElement.selectionStart===2 && document.activeElement.selectionEnd===7 && document.querySelector('.list-edit-pane').scrollTop===expectedPaneScroll"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.savedStatus === true"));

        await page.EvaluateAsync("""
            async () => {
                testStore.api.post=async () => { posts++; return {id:7}; };
                testStore.api.get=async () => { gets++; throw new Error('refresh unavailable'); };
                await testStore.saveEditData();
            }
            """);
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.savedStatus === true"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.edit_data.save_result.is_list_refresh_failed && !testStore.formIssues().length"));
        CollectionAssert.Contains(await page.EvaluateAsync<string[]>("() => handled"), "refreshQuickEditList");
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task ChangedDraftDuringInflightSaveQueuesExactlyOneFollowup()
    {
        var browser = await Browser();
        var page = await Page(browser, "<input v-if='fwStore.edit_data' id='queued-draft' v-model='fwStore.edit_data.i.title'>");
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.edit_data={id:7,i:{id:7,title:'First draft'},subtables:{},save_result:{}};
                window.payloads=[]; window.releaseFirst=null;
                testStore.api.post=async (_, req) => {
                    payloads.push(JSON.parse(JSON.stringify(req)));
                    if (payloads.length===1) await new Promise(resolve => releaseFirst=resolve);
                    return {id:7};
                };
                window.firstSave=testStore.saveEditData();
            }
            """);
        await page.WaitForFunctionAsync("() => payloads.length===1 && testStore.is_saving_edit");
        await page.Locator("#queued-draft").FillAsync("Changed while saving");
        await page.EvaluateAsync("() => { testStore.saveEditData(); testStore.saveEditData(); releaseFirst(); }");
        await page.EvaluateAsync("async () => { await firstSave; }");
        Assert.AreEqual(2, await page.EvaluateAsync<int>("() => payloads.length"));
        Assert.AreEqual("First draft", await page.EvaluateAsync<string>("() => payloads[0].item.title"));
        Assert.AreEqual("Changed while saving", await page.EvaluateAsync<string>("() => payloads[1].item.title"));
        Assert.IsFalse(await page.EvaluateAsync<bool>("() => testStore.is_saving_edit || testStore.is_pending_edit_save"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false, false, 100)]
    [DataRow(true, false, 200)]
    [DataRow(false, true, 300)]
    [DataRow(true, true, 300)]
    public async Task QueuedColumnWidthsRollbackToLastConfirmedValue(bool isFirstSuccess, bool isSecondSuccess, int expected)
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            results => {
                testStore.list_headers=[{field_name:'title'}];
                testStore.list_user_view={widths:{title:100}};
                window.widthRequests=[];
                testStore.api.post=async (_,request) => {
                    const index=widthRequests.length;
                    widthRequests.push(JSON.parse(request.widths));
                    if(index===0) await new Promise(resolve=>window.releaseWidth=resolve);
                    return {success:results[index]};
                };
                window.widthSaves=[testStore.saveColumnWidth('title',200),testStore.saveColumnWidth('title',300)];
            }
            """, new[] { isFirstSuccess, isSecondSuccess });
        await page.WaitForFunctionAsync("() => typeof releaseWidth === 'function'");
        await page.EvaluateAsync("async () => { releaseWidth(); await Promise.all(widthSaves); }");
        Assert.AreEqual(expected, await page.EvaluateAsync<int>("() => testStore.columnWidths().title"));
        CollectionAssert.AreEqual(new[] { 200, 300 }, await page.EvaluateAsync<int[]>("() => widthRequests.map(widths=>widths.title)"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("reset", 0)]
    [DataRow("load", 450)]
    [DataRow("density", 300)]
    [DataRow("named-save", 300)]
    public async Task UserViewMutationWaitsForPendingWidthsAndRemainsLast(string mutation, int expectedWidth)
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            mutation => {
                testStore.list_headers=[{field_name:'title'}];
                testStore.list_user_view={widths:{title:100},density:'table-sm'};
                testStore.XSS='first-token'; testStore.is_list_edit=false;
                window.serverWidths={title:100}; window.viewRequests=[]; window.reloads=0;
                testStore.api.post=async (_,request) => {
                    viewRequests.push(JSON.parse(JSON.stringify(request)));
                    if(viewRequests.length===1) await new Promise(resolve=>window.releaseFirstWidth=resolve);
                    if(request.widths) serverWidths=JSON.parse(request.widths);
                    if(request.is_reset) serverWidths={};
                    if(request.load_id) serverWidths={title:450};
                    return {success:true};
                };
                testStore.reloadIndex=async () => {
                    reloads++;
                    testStore.list_user_view={widths:{...serverWidths},density:'table-sm'};
                };
                const firstWidth = testStore.saveColumnWidth('title',200);
                const secondWidth = testStore.saveColumnWidth('title',300);
                const finalWrite = mutation==='reset' ? testStore.saveUserViews({is_reset:true})
                    : mutation==='load' ? testStore.saveUserViews({load_id:17})
                    : mutation==='density' ? testStore.setListDensity('table-normal')
                    : testStore.saveUserViews({fld:{title:1},item:{iname:'Named view'}});
                window.orderedWrites=[firstWidth,secondWidth,finalWrite];
                testStore.XSS='later-token';
            }
            """, mutation);

        await page.WaitForFunctionAsync("() => viewRequests.length===1 && typeof releaseFirstWidth==='function'");
        Assert.AreEqual(300, await page.EvaluateAsync<int>("() => testStore.columnWidths().title"), "Queued resize remains optimistic while the first request is pending.");
        await page.EvaluateAsync("async () => { releaseFirstWidth(); await Promise.all(orderedWrites); }");

        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => viewRequests.length===3
                && JSON.parse(viewRequests[0].widths).title===200
                && JSON.parse(viewRequests[1].widths).title===300
                && viewRequests.every(request => request.XSS==='first-token' && request.is_list_edit===false)
                && reloads===1
            """));
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            mutation => mutation==='reset' ? viewRequests[2].is_reset===true
                : mutation==='load' ? viewRequests[2].load_id===17
                : mutation==='density' ? viewRequests[2].density==='table-normal'
                : viewRequests[2].fld.title===1 && viewRequests[2].item.iname==='Named view'
            """, mutation));
        Assert.AreEqual(expectedWidth, await page.EvaluateAsync<int>("() => testStore.columnWidths().title ?? 0"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task ColumnResizeAfterViewMutationUsesRefreshedWidths(bool isLoad, bool isWidthSuccess)
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            options => {
                testStore.list_headers=['title','old','loaded'].map(field_name=>({field_name}));
                testStore.list_user_view={widths:{title:100,old:250}};
                window.serverWidths={title:100,old:250}; window.viewRequests=[];
                testStore.api.post=async (_,request)=>{
                    viewRequests.push(request);
                    if(!request.widths) {
                        await new Promise(resolve=>window.releaseMutation=resolve);
                        serverWidths=options.isLoad ? {title:450,loaded:175} : {};
                        return {success:true};
                    }
                    if(options.isWidthSuccess) serverWidths=JSON.parse(request.widths);
                    return {success:options.isWidthSuccess};
                };
                testStore.reloadIndex=async()=>{ testStore.list_user_view={widths:{...serverWidths}}; };
                window.viewWrites=[testStore.saveUserViews(options.isLoad ? {load_id:17} : {is_reset:true}), testStore.saveColumnWidth('title',300)];
            }
            """, new { isLoad, isWidthSuccess });
        await page.WaitForFunctionAsync("() => typeof releaseMutation==='function'");
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => viewRequests.length"));
        await page.EvaluateAsync("async()=>{ releaseMutation(); await Promise.all(viewWrites); }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => viewRequests.length===2 && JSON.parse(viewRequests[1].widths).title===300
                && !('old' in JSON.parse(viewRequests[1].widths))
                && JSON.stringify(testStore.columnWidths())===JSON.stringify(serverWidths)
            """));
        Assert.AreEqual(isLoad ? 175 : 0, await page.EvaluateAsync<int>("() => testStore.columnWidths().loaded ?? 0"));
        Assert.AreEqual(isWidthSuccess ? 300 : isLoad ? 450 : 0, await page.EvaluateAsync<int>("() => testStore.columnWidths().title ?? 0"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task ColumnResizeUsesMutationResultWhenRefreshCannotRun(bool isLoad, bool isContextChange)
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            options => {
                testStore.list_headers=['title','old','loaded'].map(field_name=>({field_name}));
                testStore.list_user_view={widths:{old:250}}; testStore.is_list_edit=false;
                window.serverWidths={old:250}; window.viewRequests=[];
                testStore.api.post=async (_,request)=>{
                    viewRequests.push(request);
                    if(!request.widths) {
                        await new Promise(resolve=>window.releaseMutation=resolve);
                        serverWidths=options.isLoad ? {loaded:175} : {};
                        return {success:true,widths:{...serverWidths}};
                    }
                    serverWidths=JSON.parse(request.widths);
                    return {success:true};
                };
                testStore.reloadIndex=async()=>{ throw new Error('refresh failed'); };
                window.viewWrites=[testStore.saveUserViews(options.isLoad ? {load_id:17} : {is_reset:true}), testStore.saveColumnWidth('title',300)];
                if(options.isContextChange) {
                    testStore.api={post:()=>{throw new Error('Wrong origin API');}}; testStore.is_list_edit=true;
                    testStore.list_user_view={widths:{title:777}};
                }
                // Observe rejection before releasing the intentionally failed refresh.
                window.finishedViews=Promise.allSettled(viewWrites);
            }
            """, new { isLoad, isContextChange });
        await page.WaitForFunctionAsync("() => typeof releaseMutation==='function'");
        await page.EvaluateAsync("async()=>{ releaseMutation(); await finishedViews; }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => viewRequests.length===2 && viewRequests.every(request=>request.is_list_edit===false)
                && serverWidths.title===300 && !('old' in serverWidths)
            """));
        Assert.AreEqual(isLoad ? 175 : 0, await page.EvaluateAsync<int>("() => serverWidths.loaded ?? 0"));
        Assert.AreEqual(isContextChange ? 777 : 300, await page.EvaluateAsync<int>("() => testStore.columnWidths().title"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task ColumnResizeWaitsForKnownLoadedWidths()
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        Assert.IsFalse(await page.EvaluateAsync<bool>("""
            async () => {
                testStore.list_headers=[{field_name:'title'}]; testStore.list_user_view={widths:{title:250}};
                window.viewRequests=[];
                testStore.api.post=async (_,request)=>{ viewRequests.push(request); return {success:true}; };
                testStore.reloadIndex=async()=>{}; // An older server response plus a failed refresh supplies no usable base.
                const load=testStore.saveUserViews({load_id:17}); const resize=testStore.saveColumnWidth('title',300);
                await load;
                return await resize;
            }
            """));
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => viewRequests.length"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task WidthWritesAcrossViewRefreshKeepNewerResizes()
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            () => {
                testStore.list_headers=['title','notes','old'].map(field_name=>({field_name}));
                testStore.list_user_view={widths:{old:250}};
                window.serverWidths={old:250}; window.viewRequests=[];
                testStore.api.post=async (_,request)=>{
                    viewRequests.push(request);
                    if(request.is_reset) { serverWidths={}; return {success:true}; }
                    if(viewRequests.length===2) await new Promise(resolve=>window.releaseWidth=resolve);
                    serverWidths=JSON.parse(request.widths);
                    return {success:true};
                };
                testStore.reloadIndex=async()=>{ testStore.list_user_view={widths:{...serverWidths}}; };
                window.viewWrites=[testStore.saveUserViews({is_reset:true}), testStore.saveColumnWidth('title',300), testStore.saveColumnWidth('notes',350)];
            }
            """);
        await page.WaitForFunctionAsync("() => typeof releaseWidth==='function'");
        await page.EvaluateAsync("async()=>{ viewWrites.push(testStore.saveColumnWidth('title',500)); releaseWidth(); await Promise.all(viewWrites); }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => viewRequests.length===4 && serverWidths.title===500 && serverWidths.notes===350
                && !('old' in serverWidths) && JSON.stringify(testStore.columnWidths())===JSON.stringify(serverWidths)
            """));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task OtherTabSuccessCannotNavigatePastNewerUnsavedEdits(bool isQueued)
    {
        var browser = await Browser();
        var page = await TabbedSavePage(browser);
        await page.EvaluateAsync("""
            queued => {
                testStore.edit_data.route_return='Index';
                window.navigations=0; testStore.openListScreen=()=>navigations++;
                window.firstSave=testStore.saveEditData();
                originalDetail.idesc='Newer unsaved detail';
                testStore.setFormTab('relations');
                if(queued) testStore.saveEditData();
            }
            """, isQueued);
        await page.EvaluateAsync("async () => { releaseFirst(); await firstSave; }");
        if (!isQueued) await page.EvaluateAsync("async () => { await testStore.saveEditData(); }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => databaseRows.lines[0].idesc==='Original detail' && originalDetail.idesc==='Newer unsaved detail' && navigations===0"));
        await page.EvaluateAsync("async () => { await testStore.saveEditData(); }");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => navigations"), "Unacknowledged edits must survive later independent saves too.");
        await page.EvaluateAsync("async () => { testStore.setFormTab(''); await testStore.saveEditData(); }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => databaseRows.lines[0].idesc==='Newer unsaved detail' && navigations===1"), "Saving the changed tab restores navigation.");
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task LoadedDraftKeepsUnsubmittedOtherTabChanges()
    {
        var browser = await Browser();
        var page = await TabbedSavePage(browser);
        await page.EvaluateAsync("""
            async () => {
                const loaded=JSON.parse(JSON.stringify(testStore.edit_data));
                testStore.api.get=async()=>loaded;
                await testStore.loadItem(7,'edit');
                window.originalDetail=testStore.edit_data.subtables.lines[0];
                originalDetail.idesc='Changed before first save';
                testStore.edit_data.route_return='Index';
                window.navigations=0; testStore.openListScreen=()=>navigations++;
                testStore.setFormTab('relations');
                window.firstSave=testStore.saveEditData();
            }
            """);
        await page.EvaluateAsync("async () => { releaseFirst(); await firstSave; }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => navigations===0 && originalDetail.idesc==='Changed before first save' && databaseRows.lines[0].idesc==='Original detail'"));
        await page.EvaluateAsync("async () => { testStore.setFormTab(''); await testStore.saveEditData(); }");
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => navigations"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("multicb", false)]
    [DataRow("multicb_prio", false)]
    [DataRow("att_files_edit", false)]
    [DataRow("att_links_edit", false)]
    [DataRow("multicb", true)]
    [DataRow("multicb_prio", true)]
    [DataRow("att_files_edit", true)]
    [DataRow("att_links_edit", true)]
    public async Task CompoundFieldChangesRemainUnsavedUntilTheirOwnTabSucceeds(string type, bool isNew)
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            async ({type,isNew}) => {
                testStore.current_screen='edit';
                testStore.form_tabs=[{tab:'',label:'Main'},{tab:'other',label:'Other'}];
                testStore.showform_fields=[{field:'links',type}];
                testStore.showform_fields_tabs={'':testStore.showform_fields,other:[]};
                if (isNew) await testStore.openEditScreen(0);
                else {
                    const loaded={id:7,i:{id:7},multi_rows:{links:[{id:1,is_checked:false}]},att_files:{links:[]},att_links:[]};
                    testStore.api.get=async()=>loaded;
                    await testStore.loadItem(7,'edit');
                }
                testStore.edit_data.route_return='Index';
                if (type.startsWith('multicb')) testStore.edit_data.multi_rows={links:[{id:1,is_checked:true}]};
                else if (type==='att_files_edit') testStore.edit_data.att_files={links:[1]};
                else testStore.edit_data.att_links=[1];
                window.navigations=0; testStore.openListScreen=()=>navigations++;
                window.savedLinks={};
                testStore.api.post=async(_,req)=>{
                    if (!req.tab) savedLinks=req[type.startsWith('multicb') ? 'links_multi' : type==='att_files_edit' ? 'links' : 'att'];
                    return {id:7};
                };
                testStore.setFormTab('other');
                await testStore.saveEditData();
            }
            """, new { type, isNew });
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => navigations===0 && Object.keys(savedLinks).length===0"));
        await page.EvaluateAsync("async () => { testStore.setFormTab(''); await testStore.saveEditData(); }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => navigations===1 && savedLinks[1]===1"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("New", "edit", 0)]
    [DataRow("Show", "view", 41)]
    [DataRow("Index", "list", 0)]
    [DataRow("", "edit", 41)]
    public async Task NewFormEntryFollowsSuccessfulSaveDestination(string destination, string screen, int id)
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            async destination => {
                await testStore.openEditScreen(0);
                testStore.edit_data.i.title='New record';
                testStore.edit_data.route_return=destination;
                testStore.api.post=async()=>({id:41});
                testStore.api.get=async()=>({id:41,i:{id:41,title:'New record'}});
                await testStore.saveEditData();
            }
            """, destination);
        Assert.AreEqual(screen, await page.EvaluateAsync<string>("() => testStore.current_screen"));
        Assert.AreEqual(id, await page.EvaluateAsync<int>("() => testStore.current_id"));
        if (destination == "New")
            Assert.IsTrue(await page.EvaluateAsync<bool>("() => !testStore.edit_data.id && Object.keys(testStore.edit_data.i).length===0"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task NewFormAcknowledgesCompoundFieldsSavedInReverseOrder()
    {
        var browser = await Browser();
        var page = await TabbedSavePage(browser);
        await page.EvaluateAsync("""
            async () => {
                await testStore.openEditScreen(0);
                testStore.edit_data.subtables={lines:[{id:11,idesc:'New line'}],links:[{id:21,idesc:'New link'}]};
                testStore.edit_data.route_return='Index';
                window.navigations=0; testStore.openListScreen=()=>navigations++;
                testStore.setFormTab('relations');
                window.firstSave=testStore.saveEditData();
            }
            """);
        await page.EvaluateAsync("async () => { releaseFirst(); await firstSave; }");
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => navigations"));
        await page.EvaluateAsync("async () => { testStore.setFormTab(''); await testStore.saveEditData(); }");
        Assert.AreEqual(1, await page.EvaluateAsync<int>("() => navigations"));
        await AssertNoClientErrors(page);
    }

    private static async Task<IPage> TabbedSavePage(IBrowser browser)
    {
        var page = await Page(browser, "<edit-form></edit-form><button id='explicit-save' @click='fwStore.saveEditData'>Save current tab</button>");
        await page.EvaluateAsync("""
            () => {
                fwApp.component('subtable_lines', fwApp.component('subtable_demos_items'));
                fwApp.component('subtable_links', fwApp.component('subtable_demos_items'));
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.form_tabs=[{tab:'',label:'Details'},{tab:'relations',label:'Relations'},{tab:'audit',label:'Audit'}];
                testStore.showform_fields=[{field:'lines',type:'subtable_edit'}];
                testStore.showform_fields_tabs={'':testStore.showform_fields,relations:[{field:'links',type:'subtable_edit'}],audit:[]};
                testStore.lookups={DemoDicts:[]};
                window.databaseRows={lines:[{id:11,iname:'Detail',idesc:'Original detail'}],links:[{id:21,iname:'Relation',idesc:'Original relation'}]};
                testStore.edit_data={id:7,i:{id:7},subtables:JSON.parse(JSON.stringify(databaseRows)),save_result:{}};
                window.originalDetail=testStore.edit_data.subtables.lines[0];
                window.originalRelation=testStore.edit_data.subtables.links[0];
                window.payloads=[];
                testStore.api.post=async (_, req) => {
                    payloads.push(JSON.parse(JSON.stringify(req)));
                    if (payloads.length===1) await new Promise(resolve => window.releaseFirst=resolve);
                    const failure = await window.tabSaveFailure?.(req);
                    if (failure) return failure;
                    // FwDynamicController processes only the tab's definitions. FwVueController's
                    // response still includes every submitted subtable, including ignored tabs.
                    const field=req.tab==='relations' ? 'links' : req.tab ? null : 'lines';
                    if (field) databaseRows[field]=Object.keys(req['item-'+field]).map(id =>
                        ({id:Number(id),...req['item-'+field+'#'+id],iname:'Saved '+field}));
                    return {id:7,subtables:JSON.parse(JSON.stringify(databaseRows))};
                };
            }
            """);
        return page;
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task InflightSaveUsesTheTabOfTheRequestedExplicitOrAutosave(bool autosave)
    {
        var browser = await Browser();
        var page = await TabbedSavePage(browser);
        await page.EvaluateAsync("() => { window.firstSave=testStore.saveEditData(); }");
        await page.GetByRole(AriaRole.Link, new() { Name = "Relations", Exact = true }).ClickAsync();
        await page.Locator("[data-fw-row='21'] textarea").FillAsync("Requested relation");
        if (autosave) await page.Locator("[data-fw-row='21'] textarea").DispatchEventAsync("change");
        else await page.Locator("#explicit-save").DispatchEventAsync("click");
        await page.WaitForFunctionAsync("() => testStore.is_pending_edit_save");
        await page.EvaluateAsync("async () => { releaseFirst(); await firstSave; }");
        CollectionAssert.AreEqual(new[] { "", "relations" }, await page.EvaluateAsync<string[]>("() => payloads.map(req=>req.tab??'')"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => databaseRows.links[0].idesc==='Requested relation' && originalRelation===testStore.edit_data.subtables.links[0] && originalRelation.idesc==='Requested relation' && originalRelation.iname==='Saved links'"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task TabIdentityAndIgnoredSubtableResponsesPreserveAnUnchangedDraft(bool requestRelationSave)
    {
        var browser = await Browser();
        var page = await TabbedSavePage(browser);
        await page.EvaluateAsync("() => { originalRelation.idesc='Draft before first request'; window.firstSave=testStore.saveEditData(); }");
        await page.GetByRole(AriaRole.Link, new() { Name = "Relations", Exact = true }).ClickAsync();
        if (requestRelationSave) await page.EvaluateAsync("() => testStore.saveEditData()");
        await page.EvaluateAsync("async () => { releaseFirst(); await firstSave; }");
        CollectionAssert.AreEqual(requestRelationSave ? new[] { "", "relations" } : new[] { "" }, await page.EvaluateAsync<string[]>("() => payloads.map(req=>req.tab??'')"));
        Assert.AreEqual("Draft before first request", await page.EvaluateAsync<string>("() => originalRelation.idesc"));
        Assert.AreEqual(requestRelationSave ? "Draft before first request" : "Original relation", await page.EvaluateAsync<string>("() => databaseRows.links[0].idesc"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => originalDetail.iname==='Saved lines' && originalRelation===testStore.edit_data.subtables.links[0] && !testStore.is_saving_edit"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task MultipleRequestedTabsCoalesceInOrderAndSurviveLaterNavigation(bool autosave)
    {
        var browser = await Browser();
        var page = await TabbedSavePage(browser);
        await page.EvaluateAsync("""
            () => {
                originalRelation.idesc='Pending relation';
                window.firstSave=testStore.saveEditData();
                originalDetail.idesc='Pending detail';
            }
            """);
        await page.EvaluateAsync("autosave => { if(autosave) testStore.saveEditDataDebounced(20); else testStore.saveEditData(); }", autosave);
        await page.GetByRole(AriaRole.Link, new() { Name = "Relations", Exact = true }).ClickAsync();
        await page.EvaluateAsync("autosave => { if(autosave) { testStore.saveEditDataDebounced(100); testStore.saveEditDataDebounced(100); } else { testStore.saveEditData(); testStore.saveEditData(); } }", autosave);
        await page.GetByRole(AriaRole.Link, new() { Name = "Audit", Exact = true }).ClickAsync();
        if (autosave) await page.WaitForTimeoutAsync(150);
        await page.EvaluateAsync("async () => { releaseFirst(); await firstSave; }");
        CollectionAssert.AreEqual(new[] { "", "", "relations" }, await page.EvaluateAsync<string[]>("() => payloads.map(req=>req.tab??'')"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => databaseRows.lines[0].idesc==='Pending detail' && databaseRows.links[0].idesc==='Pending relation' && originalDetail.idesc==='Pending detail' && originalRelation.idesc==='Pending relation' && testStore.current_form_tab==='audit' && !testStore.is_pending_edit_save && !testStore.is_saving_edit"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow("structured")]
    [DataRow("form-wide")]
    [DataRow("details")]
    [DataRow("transport")]
    [DataRow("authorization")]
    [DataRow("server")]
    public async Task FailedTabSaveSurvivesOtherTabSuccessUntilItsOwnSuccessfulRetry(string failureKind)
    {
        var browser = await Browser();
        var page = await TabbedSavePage(browser);
        await page.EvaluateAsync("""
            kind => {
                testStore.uioptions.edit.is_validation_summary = true;
                originalDetail.idesc='Invalid detail'; originalRelation.idesc='Requested relation';
                testStore.edit_data.route_return='Index';
                window.navigations=0; testStore.openListScreen=() => navigations++;
                window.tabSaveFailure=req => {
                    if(req.tab || req['item-lines#11'].idesc!=='Invalid detail') return;
                    if(kind==='transport') throw new Error('Connection lost');
                    if(kind==='authorization' || kind==='server') throw {response:kind==='authorization'?403:500,body:{error:{message:'Request failed',details:{'item-lines#11[idesc]':'Technical detail'}}}};
                    const failure={success:false,error:{message:'Details failed',details:{'item-lines#11[idesc]':'WRONG'}}};
                    if(kind==='structured') failure.form_issues=[{severity:'error',field:'item-lines#11[idesc]',row_id:'11',message:'Correct detail'}];
                    if(kind==='form-wide') {
                        failure.error.details={INVALID:true};
                        failure.form_issues=[{severity:'error',field:'',message:'Review this form'}];
                    }
                    return failure;
                };
                window.firstSave=testStore.saveEditData();
            }
            """, failureKind);
        await page.GetByRole(AriaRole.Link, new() { Name = "Relations", Exact = true }).ClickAsync();
        await page.EvaluateAsync("() => testStore.saveEditData()");
        await page.EvaluateAsync("async () => { releaseFirst(); await firstSave; }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => databaseRows.lines[0].idesc==='Original detail' && databaseRows.links[0].idesc==='Requested relation' && originalDetail.idesc==='Invalid detail'"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.savedStatus===false && testStore.savedErrorMessage.includes('Details') && navigations===0"), "A successful Relations save cannot resolve the failed Details tab or navigate away.");
        var isValidation = failureKind is "structured" or "details" or "form-wide";
        Assert.AreEqual(isValidation, await page.EvaluateAsync<bool>("() => testStore.formIssues().some(issue=>issue.severity==='error' && issue.tab==='')"), "Only validation failures belong in form issues.");
        Assert.AreEqual(isValidation ? 0 : 1, await page.GetByRole(AriaRole.Alert).CountAsync());
        Assert.AreEqual(0, await page.GetByRole(AriaRole.Status).CountAsync(), "No redundant unsaved-status row above the form.");
        Assert.AreEqual(1, await page.Locator(".nav-link .text-danger").CountAsync(), "The failed tab remains marked.");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.failedFormTabs.length===1 && testStore.failedFormTabs[0].label==='Details'"));

        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            async () => {
                const form = testStore.edit_data, screen = testStore.current_screen, id = testStore.current_id;
                const url = location.href;
                window.confirm = async () => false;
                const result = await testStore.setCurrentScreen('view', 99);
                return result === false && testStore.edit_data === form && testStore.current_screen === screen
                    && testStore.current_id === id && location.href === url;
            }
            """), "Cancelling manual navigation must preserve the failed draft and URL.");
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            async () => {
                const tab = testStore.current_form_tab;
                await testStore.afterMounted();
                testStore.current_form_tab = tab;
                const event = new Event('beforeunload', { cancelable: true });
                window.dispatchEvent(event);
                history.replaceState({screen:'view',id:99}, '', '/99');
                await testStore.setCurrentScreen('view', 99, {skipHistory:true});
                return event.defaultPrevented && history.state.screen === 'edit' && history.state.id === 7
                    && location.pathname === testStore.buildScreenUrl('edit', 7, tab).split('?')[0];
            }
            """), "Hard navigation warns, and declining browser history navigation restores the current URL.");

        await page.EvaluateAsync("async () => { originalRelation.idesc='Later relation'; await testStore.saveEditData(); }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.savedStatus===false && navigations===0 && databaseRows.links[0].idesc==='Later relation'"), "The failure must outlive the original request queue.");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => { testStore.saveEditDataDebounced(20); return testStore.savedStatus===false && testStore.savedErrorMessage.includes('Details'); }"), "Debouncing must not hide an unresolved failure.");
        await page.WaitForFunctionAsync("() => payloads.length===4 && !testStore.is_saving_edit");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => testStore.savedStatus===false && navigations===0"));

        await page.EvaluateAsync("""
            async () => {
                const formA=testStore.edit_data, apiA=testStore.api;
                testStore.edit_data={id:8,i:{id:8},save_result:{}}; testStore.current_id=8;
                testStore.api={post:async () => ({id:8})};
                await testStore.saveEditData();
                window.otherFormSucceeded=testStore.savedStatus===true;
                testStore.edit_data=formA; testStore.current_id=7; testStore.api=apiA;
            }
            """);
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => otherFormSucceeded && testStore.savedStatus===false && navigations===0"), "Failures belong to the captured form.");

        if (!isValidation || failureKind == "form-wide") await page.GetByRole(AriaRole.Link, new() { NameRegex = new Regex("^Details") }).ClickAsync();
        else
        {
            await page.Locator(".fw-validation-summary button").Filter(new() { HasText = failureKind == "structured" ? "Correct detail" : "Invalid" }).ClickAsync();
            await page.WaitForFunctionAsync("() => testStore.activeFormTab==='' && document.activeElement?.closest('[data-fw-row]')?.dataset.fwRow==='11'");
        }
        await page.Locator("[data-fw-row='11'] textarea").FillAsync("Corrected detail");
        await page.EvaluateAsync("async () => { await testStore.saveEditData(); }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => databaseRows.lines[0].idesc==='Corrected detail' && databaseRows.links[0].idesc==='Later relation' && testStore.savedStatus===true && !testStore.formIssues().some(issue=>issue.severity==='error') && navigations===1"), "A successful retry of Details clears its failure and restores normal navigation.");
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            async () => {
                originalDetail.idesc = 'Invalid detail';
                await testStore.saveEditData();
                let isPrompted = false;
                window.confirm = async () => { isPrompted = true; return true; };
                testStore.loadItem = async () => {};
                await testStore.setCurrentScreen('view', 7);
                const event = new Event('beforeunload', { cancelable: true });
                window.dispatchEvent(event);
                return isPrompted && testStore.current_screen === 'view' && testStore.edit_data === null
                    && !event.defaultPrevented;
            }
            """), "A user can explicitly leave an unresolved failed form.");
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task SubtableInflightEditsAdditionsAndRemovalsSurviveServerReconciliation()
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <form v-if="fwStore.edit_data">
                <subtable_demos_items :def="{field:'lines',type:'subtable_edit'}" :lookups="fwStore.lookups" :form="fwStore.edit_data"></subtable_demos_items>
            </form>
            """);
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.lookups={DemoDicts:[]};
                testStore.edit_data={id:7,i:{id:7},subtables:{lines:[
                    {id:11,iname:'Original',idesc:'First'}, {id:22,iname:'Remove existing',idesc:'Remove'},
                    {id:'new-submitted',is_new:true,iname:'Submitted',idesc:'New first'},
                    {id:'new-removed',is_new:true,iname:'Remove submitted',idesc:'Remove new'}
                ]},save_result:{}};
                window.originalRow=testStore.edit_data.subtables.lines[0];
                window.submittedRow=testStore.edit_data.subtables.lines[2];
                window.payloads=[];
                testStore.api.post=async (_, req) => {
                    payloads.push(JSON.parse(JSON.stringify(req)));
                    if (payloads.length===1) {
                        await new Promise(resolve => window.releaseFirst=resolve);
                        return {id:7,subtable_row_ids:{lines:{'new-submitted':101,'new-removed':102}},subtables:{lines:[
                            {id:11,iname:'Server title',idesc:'First'}, {id:22,iname:'Remove existing',idesc:'Remove'},
                            {id:101,iname:'Submitted',idesc:'New first'}, {id:102,iname:'Remove submitted',idesc:'Remove new'},
                            {id:200,iname:'Server-added',idesc:'Fresh server value'}
                        ]}};
                    }
                    const map={};
                    const rows=Object.keys(req['item-lines']).map(id => {
                        const savedId=id.startsWith('new-') ? (map[id]=103) : Number(id);
                        return {id:savedId,...req['item-lines#'+id]};
                    });
                    return {id:7,subtable_row_ids:{lines:map},subtables:{lines:rows}};
                };
                window.firstSave=testStore.saveEditData();
            }
            """);
        await page.Locator("[data-fw-row='11'] textarea").FillAsync("Changed while saving");
        await page.Locator("[data-fw-row='new-submitted'] textarea").FillAsync("New changed while saving");
        await page.Locator("tr").Filter(new() { Has = page.Locator("[data-fw-row='22']") }).Locator("button[title='Delete']").ClickAsync();
        await page.Locator("tr").Filter(new() { Has = page.Locator("[data-fw-row='new-removed']") }).Locator("button[title='Delete']").ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Add More", Exact = true }).ClickAsync();
        await page.Locator("tbody tr:last-child textarea").FillAsync("Added while saving");
        await page.EvaluateAsync("async () => { testStore.saveEditData(); testStore.saveEditData(); releaseFirst(); await firstSave; }");
        Assert.AreEqual(2, await page.EvaluateAsync<int>("() => payloads.length"));
        Assert.AreEqual("First", await page.EvaluateAsync<string>("() => payloads[0]['item-lines#11'].idesc"));
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => {
                const req=payloads[1], ids=Object.keys(req['item-lines']), rows=testStore.edit_data.subtables.lines;
                return req['item-lines#11'].idesc==='Changed while saving' && req['item-lines#11'].iname==='Server title'
                    && req['item-lines#101'].idesc==='New changed while saving'
                    && !ids.includes('22') && !ids.includes('102') && !ids.includes('new-submitted') && !ids.includes('new-removed')
                    && ids.filter(id => id.startsWith('new-')).length===1
                    && req['item-lines#'+ids.find(id => id.startsWith('new-'))].idesc==='Added while saving'
                    && rows.length===4 && rows.find(row=>row.id===11)===originalRow && rows.find(row=>row.id===101)===submittedRow
                    && rows.some(row=>row.id===103 && !row.is_new) && rows.some(row=>row.id===200 && row.idesc==='Fresh server value');
            }
            """));
        Assert.IsTrue(await page.EvaluateAsync<bool>("""
            () => {
                const rows=testStore.edit_data.subtables.lines;
                testStore.applySubtableSaveResult({subtables:{lines:[{id:11,iname:'Explicit refresh',idesc:'Refreshed'}]}});
                return rows===testStore.edit_data.subtables.lines && rows.length===1 && rows[0]===originalRow && rows[0].idesc==='Refreshed';
            }
            """));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task InflightSaveKeepsOtherFormsSaveEntryAndResultsIndependent(bool autosave)
    {
        var browser = await Browser();
        var page = await Page(browser, "<edit-form></edit-form>");
        await page.SetViewportSizeAsync(900, 700); // Exercise the real responsive form Save button.
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.edit_data={id:7,i:{id:7,title:'A'},subtables:{},save_result:{}};
                window.formA=testStore.edit_data; window.payloads=[]; window.releases={};
                testStore.api.post=async (id, req) => {
                    payloads.push({id,item:JSON.parse(JSON.stringify(req.item))});
                    await new Promise(resolve => releases[id]=resolve);
                    return {id,form_issues:[{severity:'warning',field:'title',message:'Saved '+req.item.title}]};
                };
                window.firstSave=testStore.saveEditData();
                testStore.current_id=8; testStore.edit_data={id:8,i:{id:8,title:'B'},subtables:{},save_result:{}};
                window.formB=testStore.edit_data;
            }
            """);
        Assert.IsFalse(await page.Locator("button[type='submit']").IsDisabledAsync(), "A pending save must not disable B's save button.");
        if (autosave) await page.EvaluateAsync("() => testStore.saveEditDataDebounced(20)");
        else await page.Locator("button[type='submit']").ClickAsync();
        await page.WaitForFunctionAsync("() => payloads.length===2");
        await page.EvaluateAsync("async () => { testStore.edit_data=formA; testStore.current_id=7; releases[8](); await new Promise(resolve=>setTimeout(resolve,0)); }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => formB.save_result.id===8 && !formA.save_result.id && testStore.is_saving_edit"));
        await page.EvaluateAsync("async () => { releases[7](); await firstSave; }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => formA.save_result.id===7 && formB.save_result.id===8 && !testStore.is_saving_edit"));
        CollectionAssert.AreEqual(new[] { "A", "B" }, await page.EvaluateAsync<string[]>("() => payloads.map(req=>req.item.title)"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task RequestedFollowupStaysWithCapturedFormAndApiAfterNavigation()
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.edit_data={id:7,i:{id:7,title:'First'},subtables:{},save_result:{}};
                window.formA=testStore.edit_data; window.payloads=[]; window.otherPosts=0; window.loads=0;
                testStore.loadIndex=async () => loads++;
                testStore.api={post:async (id,req) => {
                    payloads.push({id,item:JSON.parse(JSON.stringify(req.item))});
                    if(payloads.length===1) await new Promise(resolve=>window.releaseFirst=resolve);
                    return {id};
                }};
                window.firstSave=testStore.saveEditData();
                formA.i.title='Requested followup'; testStore.saveEditData();
                testStore.edit_data={id:8,i:{id:8,title:'Not requested'},save_result:{}};
                testStore.current_screen='list'; testStore.current_id=8;
                testStore.api={post:async () => { otherPosts++; return {id:8}; }};
            }
            """);
        await page.EvaluateAsync("async () => { releaseFirst(); await firstSave; }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => payloads.length===2 && payloads[1].id===7 && payloads[1].item.title==='Requested followup' && otherPosts===0 && loads===0 && !testStore.edit_data.save_result.id && formA.save_result.id===7 && testStore.edit_save_states.length===0"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task NavigationAloneNeverSavesANewFormAndStaleResponseKeepsItsDraftIds()
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.edit_data={id:7,i:{id:7,title:'A'},subtables:{lines:[{id:'new-1',is_new:true,idesc:'First'}]},save_result:{}};
                window.formA=testStore.edit_data; window.posts=0; window.mergeCalls=0;
                const apply=testStore.applySubtableSaveResult;
                testStore.applySubtableSaveResult=(...args) => { mergeCalls++; apply(...args); };
                testStore.api.post=async () => {
                    posts++; await new Promise(resolve=>window.releaseFirst=resolve);
                    return {id:7,subtable_row_ids:{lines:{'new-1':101}},subtables:{lines:[{id:101,idesc:'First'}]}};
                };
                window.firstSave=testStore.saveEditData();
                formA.subtables.lines[0].idesc='Unsaved edit';
                testStore.edit_data={id:8,i:{id:8,title:'B'},subtables:{},save_result:{}}; testStore.current_id=8;
            }
            """);
        await page.EvaluateAsync("async () => { releaseFirst(); await firstSave; }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => posts===1 && mergeCalls===0 && !testStore.edit_data.save_result.id && formA.subtables.lines[0].id===101 && formA.subtables.lines[0].idesc==='Unsaved edit'"));
        await page.EvaluateAsync("async () => { testStore.edit_data=formA; testStore.current_id=7; testStore.api.post=async (_,req) => { posts++; window.returnPayload=req; return {id:7}; }; await testStore.saveEditData(); }");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => posts===2 && mergeCalls===1 && !('new-1' in returnPayload['item-lines']) && returnPayload['item-lines#101'].idesc==='Unsaved edit'"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task QueuedCreateUsesAssignedIdAndLastChildRemovalStaysRemoved(bool requestFollowup)
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            queue => {
                testStore.current_screen='edit'; testStore.current_id=0;
                testStore.edit_data={id:0,i:{title:'First'},subtables:{lines:[{id:'new-1',is_new:true,idesc:'Remove'}]},save_result:{}};
                window.payloads=[]; window.opened=[]; testStore.openEditScreen=async id => opened.push(id);
                testStore.api.post=async (id,req) => {
                    payloads.push({id,req:JSON.parse(JSON.stringify(req))});
                    if(payloads.length===1) { await new Promise(resolve=>window.releaseFirst=resolve); return {id:70,subtable_row_ids:{lines:{'new-1':101}},subtables:{lines:[{id:101,idesc:'Remove'}]}}; }
                    return {id:70,subtables:{lines:[]}};
                };
                window.firstSave=testStore.saveEditData();
                testStore.edit_data.i.title='Second'; testStore.edit_data.subtables.lines=[];
                if (queue) testStore.saveEditData();
            }
            """, requestFollowup);
        await page.EvaluateAsync("async () => { releaseFirst(); await firstSave; }");
        if (requestFollowup)
        {
            Assert.IsTrue(await page.EvaluateAsync<bool>("() => payloads.length===2 && payloads[0].id===0 && payloads[1].id===70 && payloads[1].req.item.title==='Second' && ('item-lines' in payloads[1].req) && Object.keys(payloads[1].req['item-lines']).length===0 && testStore.edit_data.subtables.lines.length===0"));
            CollectionAssert.AreEqual(new[] { 70 }, await page.EvaluateAsync<int[]>("() => opened"));
            }
        else
        {
            Assert.IsTrue(await page.EvaluateAsync<bool>("() => payloads.length===1 && testStore.edit_data.id===70 && testStore.current_id===70 && location.pathname==='/70/edit' && testStore.edit_data.i.title==='Second' && testStore.edit_data.subtables.lines.length===0"));
            Assert.AreEqual(0, await page.EvaluateAsync<int>("() => opened.length"));
        }
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task RowDeleteRequiresConfirmationAndReloadsOnlyAfterSuccess()
    {
        var browser = await Browser();
        var page = await Page(browser, "<table><tbody><list-table-row v-if='fwStore.list_rows.length' :row='fwStore.list_rows[0]'></list-table-row></tbody></table>");
        await page.EvaluateAsync("""
            () => {
                testStore.list_rows=[{id:7,title:'Row'}]; testStore.list_headers=[];
                testStore.uioptions.list.table.isButtonsLeft=true;
                testStore.uioptions.list.table.rowButtons={view:false,edit:false,quickedit:false,delete:true,buttons:[]};
                window.deletes=0; window.reloads=0;
                testStore.loadIndexDebounced=async () => reloads++;
                testStore.api.delete=async () => { deletes++; return {success:false}; };
            }
            """);
        var assets = Environment.GetEnvironmentVariable("FW_BROWSER_ASSETS_ROOT") ?? Path.Combine(RepoRoot, "osafw-app/wwwroot/assets");
        await page.AddScriptTagAsync(new() { Path = Path.Combine(assets, "lib/bootstrap/js/bootstrap.bundle.min.js") });
        await page.AddScriptTagAsync(new() { Path = Path.Combine(RepoRoot, "osafw-app/wwwroot/assets/js/bootstrap-alert-confirm-prompt.js") });
        StringAssert.Contains(TemplatePath("layout/vue/sys_footer.html"), "bootstrap-alert-confirm-prompt.js");
        var delete = page.Locator(".list-row-controls a.text-danger");
        await delete.ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog);
        Assert.IsTrue(await dialog.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).EvaluateAsync<bool>("e => e.classList.contains('btn-danger')"));
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
        await dialog.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => deletes"));
        Assert.IsTrue((await delete.GetAttributeAsync("aria-label"))?.Contains("Delete", StringComparison.Ordinal) == true);
        await delete.ClickAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();
        await dialog.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        await page.WaitForFunctionAsync("() => deletes===1");
        await page.WaitForTimeoutAsync(50);
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => reloads"));

        await page.EvaluateAsync("() => { testStore.api.delete=async () => { deletes++; return {id:7}; }; }");
        await delete.ClickAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }).ClickAsync();
        await dialog.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        await page.WaitForFunctionAsync("() => reloads===1");
        Assert.AreEqual(2, await page.EvaluateAsync<int>("() => deletes"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task DebouncedSaveDoesNotCrossFormsAndStillSavesTheActiveForm()
    {
        var browser = await Browser();
        var page = await Page(browser, "<div></div>");
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.edit_data={id:7,i:{id:7,title:'Old form'},subtables:{},save_result:{}};
                window.posts=[];
                testStore.api.post=async (_, req) => { posts.push(req.item.title); return {id:req.item.id}; };
                testStore.saveEditDataDebounced(30);
                testStore.current_id=8;
                testStore.edit_data={id:8,i:{id:8,title:'New form'},subtables:{},save_result:{}};
            }
            """);
        await page.WaitForTimeoutAsync(75);
        Assert.AreEqual(0, await page.EvaluateAsync<int>("() => posts.length"));

        await page.EvaluateAsync("() => testStore.saveEditDataDebounced(20)");
        await page.WaitForFunctionAsync("() => posts.length===1");
        CollectionAssert.AreEqual(new[] { "New form" }, await page.EvaluateAsync<string[]>("() => posts"));
        await AssertNoClientErrors(page);
    }

    [TestMethod, TestCategory("VueBrowser"), TestCategory("Browser")]
    public async Task SubtableIssuesFocusTheMatchingRowAndReadonlyOnEditExistingRowsOnly()
    {
        var browser = await Browser();
        var page = await Page(browser, """
            <form id="subtable-form" v-if="fwStore.edit_data">
                <button v-if="fwStore.formIssues().length" id="subtable-issue" type="button" @click="fwStore.focusFormIssue(fwStore.formIssues()[0], $event.currentTarget.closest('form'))">{{fwStore.issueLabel(fwStore.formIssues()[0])}}: {{fwStore.formIssues()[0].message}}</button>
                <subtable_demos_items
                    :def="{field:'lines',type:'subtable_edit',showform_fields:[{field:'demo_dicts_id',is_edit_readonly:true},{field:'iname',is_edit_readonly:true},{field:'idesc',is_edit_readonly:true},{field:'is_checkbox',is_edit_readonly:true}]}"
                    :lookups="fwStore.lookups" :form="fwStore.edit_data"></subtable_demos_items>
            </form>
            """);
        await page.EvaluateAsync("""
            () => {
                testStore.current_screen='edit'; testStore.current_id=7;
                testStore.lookups={DemoDicts:[{id:1,iname:'One'},{id:2,iname:'Two'}]};
                testStore.showform_fields=[{field:'lines',label:'Subtable',type:'subtable_edit',showform_fields:[{field:'idesc',label:'Notes'}]}];
                testStore.edit_data={id:7,i:{id:7},subtables:{lines:[
                    {id:11,demo_dicts_id:1,iname:'First',idesc:'First notes',is_checkbox:1},
                    {id:22,demo_dicts_id:2,iname:'Second',idesc:'Second notes',is_checkbox:0}
                ]},save_result:{error:{details:{'item-lines#22[idesc]':'WRONG'}},form_issues:[{severity:'error',field:'item-lines#22[idesc]',row_id:'22',message:'Review second notes'}]}};
            }
            """);
        var rows = page.Locator("#subtable-form tbody tr");
        await rows.Nth(1).WaitForAsync(new() { State = WaitForSelectorState.Visible });
        var rowHeight = await rows.Nth(1).EvaluateAsync<double>("row => row.getBoundingClientRect().height");
        var tooltip = rows.Nth(1).Locator(".fw-subtable-feedback");
        Assert.AreEqual(1, await tooltip.CountAsync(), "Legacy and structured errors share one subtable message.");
        Assert.IsFalse(await tooltip.IsVisibleAsync());
        Assert.AreEqual("Subtable Notes: Review second notes", await page.Locator("#subtable-issue").InnerTextAsync());
        await page.Locator("#subtable-issue").ClickAsync();
        await page.WaitForFunctionAsync("() => document.activeElement?.closest('[data-fw-row]')?.dataset.fwRow==='22'");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => document.activeElement?.tagName==='TEXTAREA' && document.activeElement.closest('[data-fw-field]')?.dataset.fwField==='item-lines#22[idesc]'"));
        Assert.IsTrue(await tooltip.IsVisibleAsync());
        Assert.AreEqual(rowHeight, await rows.Nth(1).EvaluateAsync<double>("row => row.getBoundingClientRect().height"));
        Assert.AreEqual(await tooltip.GetAttributeAsync("id"), await rows.Nth(1).Locator("textarea").GetAttributeAsync("aria-describedby"));
        await rows.Nth(0).Locator("textarea").FocusAsync();
        Assert.IsFalse(await tooltip.IsVisibleAsync());
        await rows.Nth(1).Locator("textarea").HoverAsync();
        Assert.IsTrue(await tooltip.IsVisibleAsync());
        Assert.AreEqual(rowHeight, await rows.Nth(1).EvaluateAsync<double>("row => row.getBoundingClientRect().height"));

        var existing = rows.Nth(0);
        Assert.IsTrue(await existing.Locator("select").IsDisabledAsync());
        Assert.IsTrue(await existing.Locator("textarea").IsEditableAsync() == false);
        Assert.IsTrue(await existing.Locator("input[type=checkbox]").IsDisabledAsync());
        Assert.AreEqual(0, await existing.Locator("input:not([type=checkbox])").CountAsync());

        await page.GetByRole(AriaRole.Button, new() { Name = "Add More", Exact = true }).ClickAsync();
        var added = rows.Nth(2);
        await added.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        Assert.IsFalse(await added.Locator("select").IsDisabledAsync());
        Assert.IsTrue(await added.Locator("textarea").IsEditableAsync());
        Assert.IsFalse(await added.Locator("input[type=checkbox]").IsDisabledAsync());
        Assert.AreEqual(1, await added.Locator("input:not([type=checkbox])").CountAsync());
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => document.activeElement?.closest('tr') === document.querySelector('#subtable-form tbody tr:last-child')"));
        await page.EvaluateAsync("""
            () => {
                const row = testStore.edit_data.subtables.lines.at(-1);
                testStore.edit_data.save_result = {form_issues:[{severity:'error',field:`item-lines#${row.id}[idesc]`,row_id:String(row.id),message:'Required field'}]};
            }
            """);
        Assert.AreEqual("Subtable Notes: Required field", await page.Locator("#subtable-issue").InnerTextAsync());
        await page.Locator("#subtable-issue").ClickAsync();
        await page.WaitForFunctionAsync("() => document.activeElement?.tagName==='TEXTAREA' && document.activeElement.closest('tr') === document.querySelector('#subtable-form tbody tr:last-child')");
        Assert.IsTrue(await page.EvaluateAsync<bool>("() => document.activeElement?.tagName==='TEXTAREA' && document.activeElement.closest('tr') === document.querySelector('#subtable-form tbody tr:last-child')"));
        await AssertNoClientErrors(page);
    }
}
