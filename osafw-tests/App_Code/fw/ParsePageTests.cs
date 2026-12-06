using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace osafw.Tests
{
    [TestClass()]
    public class ParsePageTests
    {
        [TestMethod()]
        public void parse_jsonTest()
        {
            FwDict h1 = [];
            h1["AAA"] = 1;
            h1["BBB"] = 2;
            h1["CCC"] = 3;
            h1["DDD"] = 4;

            var p = new ParsePage(null!);
            string r = p.parse_json(h1);

            Assert.AreEqual(0, r.IndexOf("{"));
            Assert.IsGreaterThanOrEqualTo(0, r.IndexOf("\"AAA\":1"));
            Assert.IsGreaterThanOrEqualTo(0, r.IndexOf("\"BBB\":2"));
            Assert.IsGreaterThanOrEqualTo(0, r.IndexOf("\"CCC\":3"));
            Assert.IsGreaterThanOrEqualTo(0, r.IndexOf("\"DDD\":4"));

            bool isException = false;
            try
            {
                _ = p.parse_json(null!);
            }
            catch (NullReferenceException)
            {
                isException = true;
            }
            Assert.IsTrue(isException);

        }

        [TestMethod()]
        public void tag_tplpathTest()
        {
            var parser = new ParsePage(null!);

            Assert.AreEqual("./base/fragment.html", parser.tag_tplpath("./fragment", "./base/template.html"));
            Assert.AreEqual("partial.html", parser.tag_tplpath("partial", "templates/view.html"));
            Assert.AreEqual("common/footer.html", parser.tag_tplpath("common/footer.html", "templates/view.html"));
        }

        [TestMethod()]
        public void langMapTest()
        {
            var parser = new ParsePage(null!);

            Assert.AreEqual("Hello", parser.langMap("Hello"));
            Assert.AreEqual("Hello", parser.langMap("Hello", "context"));
        }

        [TestMethod()]
        public void parse_string_concurrent_lang_cache_does_not_throw_or_corrupt_state()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"parsepage-lang-concurrency-{Guid.NewGuid():N}");
            string langDir = Path.Combine(tempDir, "lang");
            Directory.CreateDirectory(langDir);

            try
            {
                File.WriteAllText(Path.Combine(langDir, "es.txt"), "Hello === Hola" + Environment.NewLine + "Save === Guardar");

                var parser = new ParsePage(new ParsePageOptions
                {
                    TemplatesRoot = tempDir,
                    Lang = "es",
                    IsLangUpdate = false,
                });

                var tasks = Enumerable.Range(0, 32)
                    .Select(_ => Task.Run(() =>
                    {
                        for (int i = 0; i < 200; i++)
                        {
                            var output = parser.parse_string("`Hello` `Save`", []);
                            Assert.AreEqual("Hola Guardar", output);
                        }
                    }))
                    .ToArray();

                Task.WaitAll(tasks);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }

        [TestMethod()]
        public void parse_pageTest()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "parsepage-include-tests");
            Directory.CreateDirectory(tempDir);

            File.WriteAllText(Path.Combine(tempDir, "main.html"), "<~./include>");
            File.WriteAllText(Path.Combine(tempDir, "include.html"), "Included <~value>");

            var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = tempDir });
            var ps = new FwDict { { "value", "content" } };

            var output = parser.parse_page("", "main.html", ps);
            Assert.AreEqual("Included content", output);

            Directory.Delete(tempDir, true);
        }

        [TestMethod()]
        public void parse_page_attr_partials_render_accessible_labels()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"parsepage-attr-partials-{Guid.NewGuid():N}");
            string attrDir = Path.Combine(tempDir, "common", "attr");
            Directory.CreateDirectory(attrDir);

            try
            {
                File.WriteAllText(Path.Combine(attrDir, "choose_date.html"), "title=\"`Choose date`\" aria-label=\"`Choose date`\"");
                File.WriteAllText(Path.Combine(attrDir, "remove.html"), "title=\"`Remove`\" aria-label=\"`Remove`\"");
                File.WriteAllText(
                    Path.Combine(tempDir, "main.html"),
                    "<button <~/common/attr/choose_date>></button><button <~/common/attr/remove>></button>");

                var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = tempDir });
                string output = parser.parse_page("", "main.html", []);

                StringAssert.Contains(output, "<button title=\"Choose date\" aria-label=\"Choose date\"></button>");
                StringAssert.Contains(output, "<button title=\"Remove\" aria-label=\"Remove\"></button>");
                Assert.IsFalse(output.Contains("`Remove`"));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }

        [TestMethod()]
        public void parse_page_recursive_template_renders_until_depth_limit_and_logs_warning()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"parsepage-recursion-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                File.WriteAllText(Path.Combine(tempDir, "main.html"), "Before<~title>After");
                File.WriteAllText(Path.Combine(tempDir, "title.html"), "T<~title>");

                List<string> warnings = [];
                var parser = new ParsePage(new ParsePageOptions
                {
                    TemplatesRoot = tempDir,
                    Logger = (level, messages) =>
                    {
                        if (level == LogLevel.WARN)
                            warnings.Add(string.Concat(messages));
                    },
                });

                var output = parser.parse_page("", "main.html", []);
                var expectedTitleRecursions = new string('T', ParsePage.MAX_TEMPLATE_RECURSION_DEPTH - 1);

                Assert.AreEqual("Before" + expectedTitleRecursions + "After", output);
                Assert.AreEqual(1, warnings.Count);
                StringAssert.Contains(warnings[0], "template recursion depth limit exceeded");
                StringAssert.Contains(warnings[0], "title.html");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }

        [TestMethod()]
        public void parse_page_sitemap_style_recursive_templates_render_tree_without_warning()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"parsepage-tree-recursion-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                File.WriteAllText(Path.Combine(tempDir, "main.html"), "<ul><~pages_tree repeat></ul>");
                File.WriteAllText(Path.Combine(tempDir, "pages_tree.html"), "<li><~iname><~pages_children></li>");
                File.WriteAllText(Path.Combine(tempDir, "pages_children.html"), "<ul><~children repeat></ul>");
                File.WriteAllText(Path.Combine(tempDir, "children.html"), "<~pages_tree>");

                var child = new FwDict
                {
                    { "iname", "Child" },
                    { "children", new FwList() },
                };
                var root = new FwDict
                {
                    { "iname", "Root" },
                    { "children", new FwList { child } },
                };

                List<string> warnings = [];
                var parser = new ParsePage(new ParsePageOptions
                {
                    TemplatesRoot = tempDir,
                    Logger = (level, messages) =>
                    {
                        if (level == LogLevel.WARN)
                            warnings.Add(string.Concat(messages));
                    },
                });

                var output = parser.parse_page("", "main.html", new FwDict
                {
                    { "pages_tree", new FwList { root } },
                });

                Assert.AreEqual("<ul><li>Root<ul><li>Child<ul></ul></li></ul></li></ul>", output);
                Assert.AreEqual(0, warnings.Count);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
        }

        [TestMethod()]
        public void parse_stringTest()
        {
            string tpl = "<~AAA><br/><~BBB><br/><~CCC><br/><~DDD><br/>";
            FwDict h1 = [];
            h1["AAA"] = 1;
            h1["BBB"] = 2;
            h1["CCC"] = 3;
            h1["DDD"] = 4;

            string r = new ParsePage(null!).parse_string(tpl, h1);
            Assert.AreEqual("1<br/>2<br/>3<br/>4<br/>", r);
        }

        [TestMethod()]
        public void parse_string_repeatTest()
        {
            string tpl = "<~arr repeat inline><~AAA><br/><~BBB><br/><~CCC><br/><~DDD><br/></~arr>";
            FwDict h1 = [];
            h1["AAA"] = 1;
            h1["BBB"] = 2;
            h1["CCC"] = 3;
            h1["DDD"] = 4;
            FwList arr = [h1, h1, h1];
            FwDict ps = new() { { "arr", arr } };

            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("1<br/>2<br/>3<br/>4<br/>1<br/>2<br/>3<br/>4<br/>1<br/>2<br/>3<br/>4<br/>", r);
        }

        private class User
        {
            // properties
            public int id { get; set; }
            public string Name { get; set; } = string.Empty;
            public string Email = string.Empty;
        }

        [TestMethod()]
        public void parse_string_objectTest()
        {
            string tpl = "User ID:<~user[id]>;Username:<~user[Name]>;Email:<~user[Email]>;<~all_users repeat inline><~id>-<~Name>-<~Email>;</~all_users>";
            var u1 = new User { id = 1, Name = "John", Email = "john@email.com" };
            var u2 = new User { id = 2, Name = "Amy", Email = "amy@email.com" };
            var ps = new FwDict
            {
                { "user", u1 },
                { "all_users", new List<User> { u1, u2 } }
            };

            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("User ID:1;Username:John;Email:john@email.com;1-John-john@email.com;2-Amy-amy@email.com;", r);
        }

        [TestMethod()]
        public void parse_string_ifTest()
        {
            string tpl = "<~if_block if=\"AAA\" inline>Text</~if_block>";
            FwDict ps = [];

            ps["AAA"] = 1;
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);

            ps["AAA"] = true;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);

            ps["AAA"] = new FwDict() { { "AAA", 1 } };
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);

            ps["AAA"] = 0;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);

            ps["AAA"] = null;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);

            ps["AAA"] = false;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
        }

        [TestMethod()]
        public void parse_string_unlessTest()
        {
            string tpl = "<~if_block unless=\"AAA\" inline>Text</~if_block>";
            FwDict ps = [];

            ps["AAA"] = 0;
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);
            ps["AAA"] = false;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);
            ps["AAA"] = null;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);

            ps["AAA"] = 1;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
            ps["AAA"] = true;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
            ps["AAA"] = new FwDict() { { "AAA", 1 } };
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
        }

        [TestMethod()]
        public void parse_string_ifqeTest()
        {
            string tpl = "<~if_block ifeq=\"AAA\" vvalue=\"value\" inline>Text</~if_block>";
            FwDict ps = [];

            ps["AAA"] = "test";
            ps["value"] = "test";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);
            ps["AAA"] = 123;
            ps["value"] = 123;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);
            ps["AAA"] = true;
            ps["value"] = true;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);


            ps["AAA"] = "test1";
            ps["value"] = "test";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
            ps["AAA"] = 1234;
            ps["value"] = 123;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
            ps["AAA"] = true;
            ps["value"] = false;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
        }

        [TestMethod()]
        public void parse_string_ifneTest()
        {
            string tpl = "<~if_block ifne=\"AAA\" vvalue=\"value\" inline>Text</~if_block>";
            FwDict ps = [];

            ps["AAA"] = "test1";
            ps["value"] = "test";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);
            ps["AAA"] = 1234;
            ps["value"] = 123;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);
            ps["AAA"] = true;
            ps["value"] = false;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);


            ps["AAA"] = "test";
            ps["value"] = "test";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
            ps["AAA"] = 123;
            ps["value"] = 123;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
            ps["AAA"] = false;
            ps["value"] = false;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
        }

        [TestMethod()]
        public void parse_string_ifgtTest()
        {
            string tpl = "<~if_block ifgt=\"AAA\" vvalue=\"value\" inline>Text</~if_block>";
            FwDict ps = [];

            ps["AAA"] = 100;
            ps["value"] = 10;
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);


            ps["AAA"] = 10;
            ps["value"] = 100;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
            ps["AAA"] = 100;
            ps["value"] = 100;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
        }

        [TestMethod()]
        public void parse_string_ifgeTest()
        {
            string tpl = "<~if_block ifge=\"AAA\" vvalue=\"value\" inline>Text</~if_block>";
            FwDict ps = [];

            ps["AAA"] = 100;
            ps["value"] = 10;
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);

            ps["AAA"] = 100;
            ps["value"] = 100;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);


            ps["AAA"] = 10;
            ps["value"] = 100;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
        }

        [TestMethod()]
        public void parse_string_ifltTest()
        {
            string tpl = "<~if_block iflt=\"AAA\" vvalue=\"value\" inline>Text</~if_block>";
            FwDict ps = [];

            ps["AAA"] = 10;
            ps["value"] = 100;
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);


            ps["AAA"] = 100;
            ps["value"] = 10;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
            ps["AAA"] = 100;
            ps["value"] = 100;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
        }

        [TestMethod()]
        public void parse_string_ifleTest()
        {
            string tpl = "<~if_block ifle=\"AAA\" vvalue=\"value\" inline>Text</~if_block>";
            FwDict ps = [];

            ps["AAA"] = 10;
            ps["value"] = 100;
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);

            ps["AAA"] = 100;
            ps["value"] = 100;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Text", r);


            ps["AAA"] = 100;
            ps["value"] = 10;
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("", r);
        }

        [TestMethod()]
        public void parse_string_selectTest()
        {
            string tpl = "<select name = \"item[fruit]\">" +
                "<option value=\"\">- select a fruit -</option>" +
                "<~fruits_select select=\"fruit\">" +
                "</select>";
            var newline = Environment.NewLine;
            string tpl_result = "<select name = \"item[fruit]\">" +
                "<option value=\"\">- select a fruit -</option>" +
                "<option value=\"1\">Apple</option>" + newline +
                "<option value=\"2\">Plum</option>" + newline +
                "<option value=\"3\" selected>Banana</option>" + newline +
                "</select>";
            FwDict ps = [];
            ps["fruits_select"] = new FwList() {
                new FwDict() { { "id", "1" }, { "iname", "Apple" } },
                new FwDict() { { "id", "2" }, { "iname", "Plum" } },
                new FwDict() { { "id", "3" }, { "iname", "Banana" } }
            };
            ps["fruit"] = "3";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(tpl_result, r);
        }


        [TestMethod]
        [DataRow("select=\"selected\"", "value=\"b\" selected")]
        [DataRow("radio=\"selected\" name=\"choice\"", "value=\"b\" checked='checked'")]
        [DataRow("selvalue=\"selected\"", "Beta|secondary")]
        public void FileSelectorIgnoresMalformedRows(string attributes, string expected)
        {
            var root = Path.Combine(Path.GetTempPath(), "parsepage-selector-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllLines(Path.Combine(root, "choices.sel"), new[]
                {
                    "a|Alpha",
                    "Malformed option row",
                    "b|Beta|secondary"
                });
                var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = root });

                string result = parser.parse_string("<~/choices.sel " + attributes + ">",
                    new FwDict { ["selected"] = "b" });

                StringAssert.Contains(result, expected);
                StringAssert.Contains(result, "Beta|secondary");
                Assert.IsFalse(result.Contains("Malformed option row", StringComparison.Ordinal));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [TestMethod]
        [DataRow("2", "2")]
        [DataRow("R&D", "R&amp;D")]
        public void FileRadioChecksTheStoredValueBeforeEscaping(string selected, string escaped)
        {
            var root = Path.Combine(Path.GetTempPath(), "parsepage-radio-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllLines(Path.Combine(root, "options.sel"), new[] { "1|One", "2|Two", "R&D|Research" });
                File.WriteAllText(Path.Combine(root, "main.html"), "<~options.sel radio=\"selected\" name=\"selected\" delim=\"inline\">");

                var parser = new ParsePage(new ParsePageOptions { TemplatesRoot = root });
                string result = parser.parse_page("", "main.html", new FwDict { ["selected"] = selected });

                StringAssert.Contains(result, "form-check inline");
                StringAssert.Contains(result, "value=\"1\"");
                StringAssert.Contains(result, $"value=\"{escaped}\" checked='checked'");
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [TestMethod()]
        public void parse_string_htmlescapeTest()
        {
            string tpl = "<~AAA htmlescape>";
            FwDict ps = [];
            ps["AAA"] = "<p>tag</p>";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("&amp;lt;p&amp;gt;tag&amp;lt;/p&amp;gt;", r);

            tpl = "<~AAA>";
            ps["AAA"] = "<p>tag</p>";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("&lt;p&gt;tag&lt;/p&gt;", r);
        }

        [TestMethod()]
        public void parse_string_noescapeTest()
        {
            string tpl = "<~AAA noescape>";
            FwDict ps = [];
            ps["AAA"] = "<p>tag</p>";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("<p>tag</p>", r);
        }

        [TestMethod()]
        public void parse_string_urlTest()
        {
            string tpl = "<~AAA url>";
            FwDict ps = [];
            ps["AAA"] = "test.com";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("http://test.com", r);

            tpl = "<~AAA>";
            ps["AAA"] = "test.com";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("test.com", r);
        }

        [TestMethod()]
        public void parse_string_number_formatTest()
        {
            string tpl = "<~AAA>";
            FwDict ps = [];
            ps["AAA"] = "123456.789";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("123456.789", r);

            tpl = "<~AAA number_format>";
            ps["AAA"] = "123456.789";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("123,456.79", r);

            tpl = "<~AAA number_format=\"1\" nfthousands=\"\">";
            ps["AAA"] = "123456.789";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("123456.8", r);
        }

        [TestMethod()]
        public void parse_string_dateTest()
        {
            DateTime d = DateTime.Now;
            string tpl = "<~AAA>";
            FwDict ps = [];
            ps["AAA"] = d;
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(d.ToString(), r);

            tpl = "<~AAA date>";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(d.ToString("M/d/yyyy"), r);

            tpl = "<~AAA date=\"short\">";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(d.ToString("M/d/yyyy HH:mm"), r);

            tpl = "<~AAA date=\"long\">";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(d.ToString("M/d/yyyy HH:mm:ss"), r);

            tpl = "<~AAA date=\"sql\">";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(d.ToString("yyyy-MM-dd HH:mm:ss"), r);


            tpl = "<~AAA date=\"d M Y H:i\">";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(d.ToString("d M Y H:i"), r);
        }

        [TestMethod()]
        public void parse_string_date_preserves_date_only_values_across_timezones()
        {
            var parser = new ParsePage(new ParsePageOptions { OutputTimezone = "Central Standard Time" });

            var ps = new FwDict
            {
                ["AAA"] = "4/13/2026",
            };
            var r = parser.parse_string("<~AAA date>", ps);
            Assert.AreEqual("4/13/2026", r);

            ps["AAA"] = new DateTime(2026, 4, 13);
            r = parser.parse_string("<~AAA date>", ps);
            Assert.AreEqual("4/13/2026", r);

            ps["AAA"] = new DateTime(2026, 4, 13, 2, 30, 0, DateTimeKind.Utc);
            r = parser.parse_string("<~AAA date>", ps);
            Assert.AreEqual("4/12/2026", r);
        }

        [TestMethod()]
        public void parse_string_date_formats_datetime_local()
        {
            var parser = new ParsePage(new ParsePageOptions { OutputTimezone = "Eastern Standard Time" });
            var ps = new FwDict
            {
                ["AAA"] = new DateTime(2024, 6, 1, 12, 30, 0, DateTimeKind.Utc),
            };

            var r = parser.parse_string("<~AAA date=\"datetime-local\">", ps);

            Assert.AreEqual("2024-06-01T08:30", r);
        }

        [TestMethod()]
        public void parse_string_date_options_do_not_leak_between_instances()
        {
            var ps = new FwDict
            {
                ["AAA"] = new DateTime(2026, 12, 5, 19, 1, 0, DateTimeKind.Utc),
            };
            var customParser = new ParsePage(new ParsePageOptions
            {
                DateFormat = "d/M/yyyy",
                DateFormatShort = "d/M/yyyy H:mm",
                DateFormatLong = "d/M/yyyy H:mm:ss",
            });

            Assert.AreEqual("5/12/2026 19:01", customParser.parse_string("<~AAA date=\"short\">", ps));

            var defaultParser = new ParsePage(null);

            Assert.AreEqual("12/5/2026 19:01", defaultParser.parse_string("<~AAA date=\"short\">", ps));
        }

        [TestMethod()]
        public void parse_string_date_uses_explicit_user_formats_only()
        {
            var parser = new ParsePage(new ParsePageOptions
            {
                DateFormat = "d/M/yyyy",
                DateFormatShort = "d/M/yyyy H:mm",
                DateFormatLong = "d/M/yyyy H:mm:ss",
            });

            var ps = new FwDict
            {
                ["AAA"] = "11/3/2026",
            };

            var r = parser.parse_string("<~AAA date>", ps);
            Assert.AreEqual("11/3/2026", r);
        }


        [TestMethod()]
        public void parse_string_truncateTest()
        {
            string tpl = "<~AAA truncate>";
            FwDict ps = [];
            ps["AAA"] = "test test test test test test test test test test test test test test test test test test test test test test test test test test test test test test test test ";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            var text = ps["AAA"]?.ToString() ?? string.Empty;
            Assert.AreEqual(text[..80].Trim() + " test...", r);

            tpl = "<~AAA>";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(ps["AAA"], r);
        }

        [TestMethod]
        [DataRow("0123456789", "4", "...", "01...89")]
        [DataRow("0123456789", "5", "~", "01~789")]
        [DataRow("0123456789", "5", "", "01789")]
        [DataRow("01234", "5", "...", "01234")]
        [DataRow("0123", "5", "...", "0123")]
        [DataRow("0123", "invalid", "...", "0123")]
        public void ParseString_MiddleTruncationRetainsBothEnds(string value, string length, string marker, string expected)
        {
            var template = $"<~value truncate=\"{length}\" trchar=\"{marker}\" trend=\"0\">";

            var result = new ParsePage(null!).parse_string(template, new FwDict { ["value"] = value });

            Assert.AreEqual(expected, result);
        }

        [TestMethod()]
        public void parse_string_strip_tagsTest()
        {
            string tpl = "<~AAA noescape strip_tags>";
            FwDict ps = [];
            ps["AAA"] = "<p>tag</p>";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("tag", r);

            tpl = "<~AAA noescape>";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(ps["AAA"], r);
        }

        [TestMethod()]
        public void parse_string_trimTest()
        {
            string tpl = "<~AAA trim>";
            FwDict ps = [];
            ps["AAA"] = " tag ";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("tag", r);
        }

        [TestMethod]
        [DataRow("tag\ntag2", "tag<br>tag2")]
        [DataRow("tag\r\ntag2", "tag<br>tag2")]
        [DataRow("tag\rtag2", "tag<br>tag2")]
        [DataRow("tag\r\ntag2\rtag3\ntag4", "tag<br>tag2<br>tag3<br>tag4")]
        public void parse_string_nl2brTest(string value, string expected)
        {
            string tpl = "<~AAA nl2br>";
            FwDict ps = [];
            ps["AAA"] = value;
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(expected, r);
        }

        [TestMethod()]
        public void parse_string_countTest()
        {
            string tpl = "<~AAA count>";
            FwDict ps = [];
            ps["AAA"] = new string[] { "AAA", "BBB", "CCC", "DDD" };
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("4", r);
        }

        [TestMethod()]
        public void parse_string_lowerTest()
        {
            string tpl = "<~AAA lower>";
            FwDict ps = [];
            ps["AAA"] = "TAG";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("tag", r);
            Assert.AreNotEqual(ps["AAA"], r);
        }

        [TestMethod()]
        public void parse_string_upperTest()
        {
            string tpl = "<~AAA upper>";
            FwDict ps = [];
            ps["AAA"] = "tag";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("TAG", r);
            Assert.AreNotEqual(ps["AAA"], r);
        }


        [TestMethod()]
        public void parse_string_capitalizeTest()
        {
            string tpl = "<~AAA capitalize>";
            FwDict ps = [];
            ps["AAA"] = "test test1 test2";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Test test1 test2", r);

            tpl = "<~AAA capitalize=\"all\">";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("Test Test1 Test2", r);

            Assert.AreNotEqual(ps["AAA"], r);
        }

        [TestMethod()]
        public void parse_string_defaultTest()
        {
            string tpl = "<~AAA default=\"default value\">";
            FwDict ps = [];
            ps["AAA"] = "tag";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("tag", r);

            ps["AAA"] = "";
            r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("default value", r);
        }


        [TestMethod()]
        public void parse_string_urlencodeTest()
        {
            string tpl = "<~AAA urlencode>";
            FwDict ps = [];
            ps["AAA"] = "item[tag]=1&item[tag2]=2";
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual("item%5btag%5d%3d1%26amp%3bitem%5btag2%5d%3d2", r);
        }


        [TestMethod()]
        public void parse_string_jsonTest()
        {
            string tpl = "<~AAA json>";
            FwDict ps = [];
            FwDict h1 = [];
            h1["AAA"] = 1;
            h1["BBB"] = 2;
            h1["CCC"] = 3;
            h1["DDD"] = 4;
            ps["AAA"] = h1;
            string r = new ParsePage(null!).parse_string(tpl, ps);
            Assert.AreEqual(0, r.IndexOf("{"));
            Assert.IsGreaterThanOrEqualTo(0, r.IndexOf("&quot;AAA&quot;:1"));
            Assert.IsGreaterThanOrEqualTo(0, r.IndexOf("&quot;BBB&quot;:2"));
            Assert.IsGreaterThanOrEqualTo(0, r.IndexOf("&quot;CCC&quot;:3"));
            Assert.IsGreaterThanOrEqualTo(0, r.IndexOf("&quot;DDD&quot;:4"));
        }

    }
}
