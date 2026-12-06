using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using DocumentFormat.OpenXml.Validation;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace osafw.Tests
{
    [TestClass()]
    public class ConvUtilsTests
    {
        [TestMethod]
        public async Task Html2Pdf_ThrowsWhenFilenameMissing()
        {
            var fw = TestHelpers.CreateFw();

            try
            {
                await ConvUtils.html2pdf(fw, "<html></html>", string.Empty);
                Assert.Fail("Expected ApplicationException for empty filename");
            }
            catch (ApplicationException ex)
            {
                StringAssert.Contains(ex.Message, "Wrong filename");
            }
        }

        [TestMethod]
        public async Task PdfExport_RejectsInvalidOptionsAndMissingEdgeBeforeChangingOutput()
        {
            using var scope = new FwTestScope(_ => new RejectingDb());
            var output = Path.GetTempFileName();
            File.WriteAllText(output, "previous report");
            try
            {
                Assert.ThrowsExactly<ArgumentException>(() => ConvUtils.parsePagePdf(scope.Fw, "", "/layout_print.html", [], output,
                    new FwDict { ["margin_top"] = "5mm; color:red" }));
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ConvUtils.parsePagePdf(scope.Fw, "", "/layout_print.html", [], output,
                    new FwDict { ["scale"] = 0 }));
                scope.Fw.config()["pdf_converter"] = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".exe");
                await Assert.ThrowsExactlyAsync<FileNotFoundException>(() => ConvUtils.html2pdf(scope.Fw, "<p>Report</p>", output));
                Assert.AreEqual("previous report", File.ReadAllText(output));
            }
            finally
            {
                File.Delete(output);
            }
        }

        [TestMethod]
        public void Html2xls_RequiresConfiguredConverter()
        {
            var fw = TestHelpers.CreateFw();
            var htmlFile = Path.GetTempFileName();
            var xlsFile = Path.GetTempFileName();

            try
            {
                ConvUtils.html2xls(fw, htmlFile, xlsFile);
                Assert.Fail("Expected ApplicationException when html_converter is missing");
            }
            catch (ApplicationException ex)
            {
                StringAssert.Contains(ex.Message, "html_converter");
            }
            finally
            {
                File.Delete(htmlFile);
                File.Delete(xlsFile);
            }
        }

        [TestMethod]
        public void ExportNativeExcel_EmptyReportProducesValidWorksheet()
        {
            var fw = TestHelpers.CreateFw();
            var filePath = Path.Combine(Path.GetTempPath(), $"convutils-{Guid.NewGuid()}.xlsx");

            try
            {
                ConvUtils.exportNativeExcel(fw, [], [], [], filePath);

                using var doc = SpreadsheetDocument.Open(filePath, false);
                var worksheet = doc.WorkbookPart!.WorksheetParts.Single().Worksheet;
                Assert.IsNotNull(worksheet);
                var errors = new OpenXmlValidator().Validate(worksheet).ToArray();

                Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors.Select(error => error.Description)));
                Assert.IsEmpty(worksheet.Elements<SheetData>().Single().Elements<Row>().Single().Elements<Cell>());
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        [TestMethod]
        public void ExportNativeExcel_WritesHeadersAndRows()
        {
            var fw = TestHelpers.CreateFw();
            var headers = new List<string> { "First", "Second" };
            var fields = new List<string> { "first", "second" };
            var rows = new FwList
            {
                new FwDict { { "first", "alpha" }, { "second", "1" } },
                new FwDict { { "first", "beta" } },
            };
            var filePath = Path.Combine(Path.GetTempPath(), $"convutils-{Guid.NewGuid()}.xlsx");

            try
            {
                ConvUtils.exportNativeExcel(fw, headers, fields, rows, filePath);

                Assert.IsTrue(File.Exists(filePath), "Excel file should be created");

                using var doc = SpreadsheetDocument.Open(filePath, false);
                var workbookPart = doc.WorkbookPart;
                Assert.IsNotNull(workbookPart);
                var worksheet = workbookPart!.WorksheetParts.First().Worksheet;
                Assert.IsNotNull(worksheet);
                Assert.HasCount(2, worksheet!.Elements<Columns>().Single().Elements<Column>());
                var sheetData = worksheet.Elements<SheetData>().First();
                var worksheetRows = sheetData.Elements<Row>().ToList();

                var headerCells = worksheetRows[0].Elements<Cell>().Select(c => c.CellValue!.Text).ToList();
                CollectionAssert.AreEqual(headers, headerCells, "Headers must match supplied list");

                var firstDataRow = worksheetRows[1].Elements<Cell>().Select(c => c.CellValue!.Text).ToList();
                CollectionAssert.AreEqual(new List<string> { "alpha", "1" }, firstDataRow, "First row must keep field order");

                var secondDataRow = worksheetRows[2].Elements<Cell>()
                    .Select(c => c.CellValue?.Text ?? string.Empty)
                    .ToList();
                CollectionAssert.AreEqual(new List<string> { "beta", string.Empty }, secondDataRow, "Missing cells should be empty strings");
            }
            finally
            {
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ExportNativeExcel_DownloadRemovesTemporaryWorkbook(bool isSendFailure)
        {
            var directory = Directory.CreateTempSubdirectory("fw-xlsx-download-");
            var previous = new[] { "TMP", "TEMP", "TMPDIR" }.ToDictionary(name => name, Environment.GetEnvironmentVariable);
            try
            {
                foreach (var name in previous.Keys)
                    Environment.SetEnvironmentVariable(name, directory.FullName);

                Assert.AreEqual(directory.FullName, Path.TrimEndingDirectorySeparator(Path.GetTempPath()));

                using var body = new MemoryStream();
                var failure = isSendFailure ? new IOException("Simulated interrupted download") : null;
                var response = new WorkbookDownloadResponse(body, failure);
                var context = TestHelpers.CreateHttpContext();
                context.Features.Set<IHttpResponseBodyFeature>(response);
                using var scope = new FwTestScope(_ => new RejectingDb(), context: context);

                void Download() => ConvUtils.exportNativeExcel(scope.Fw, ["Name"], ["name"],
                    [new FwDict { ["name"] = "Alpha" }], "Report download");

                if (failure == null)
                {
                    Download();

                    Assert.AreEqual("attachment; filename=\"Report download.xlsx\"", context.Response.Headers["Content-Disposition"].ToString());
                    body.Position = 0;
                    using var workbook = SpreadsheetDocument.Open(body, false);
                    var sheet = workbook.WorkbookPart?.WorksheetParts.Single().Worksheet;
                    Assert.IsNotNull(sheet);
                    var cells = sheet.Descendants<Cell>().Select(cell => cell.CellValue!.Text).ToArray();
                    CollectionAssert.AreEqual(new[] { "Name", "Alpha" }, cells);
                }
                else
                {
                    var error = Assert.ThrowsExactly<AggregateException>(Download);
                    Assert.AreSame(failure, error.InnerException);
                }

                Assert.IsNotNull(response.WorkbookPath);
                Assert.AreEqual(directory.FullName, Path.GetDirectoryName(response.WorkbookPath));
                Assert.IsFalse(File.Exists(response.WorkbookPath), "The temporary workbook should be removed after sending.");
            }
            finally
            {
                foreach (var (name, value) in previous)
                    Environment.SetEnvironmentVariable(name, value);

                directory.Delete(recursive: true);
            }
        }

        private sealed class WorkbookDownloadResponse(Stream body, IOException? failure) : StreamResponseBodyFeature(body)
        {
            public string? WorkbookPath { get; private set; }

            public override async Task SendFileAsync(string path, long offset, long? count, CancellationToken cancellationToken)
            {
                WorkbookPath = path;
                Assert.IsTrue(File.Exists(path), "The workbook must exist when the response opens it.");

                if (failure != null)
                    throw failure;

                await base.SendFileAsync(path, offset, count, cancellationToken).ConfigureAwait(false);
                Assert.IsTrue(File.Exists(path), "The workbook must remain available until the send completes.");
            }
        }

    }
}
