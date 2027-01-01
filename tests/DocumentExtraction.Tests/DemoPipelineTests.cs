using System.Net;
using DocumentExtraction.Domain.Documents;
using System.Net.Http.Json;
using System.Text.Json;
using DocumentExtraction.Server.Models;
using DocumentExtraction.Pdf.AutoDetect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DocumentExtraction.Tests
{
    [TestFixture]
    public sealed class DemoPipelineTests
    {
        private WebApplicationFactory<Program> _factory = null!;
        private HttpClient _client = null!;
        private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

        [OneTimeSetUp]
        public void Setup()
        {
            // These tests together send more than the demo's 60 requests a minute; the limiter would hold the rest for the next minute.
            _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("RateLimit:PermitsPerMinute", "1000"));
            _client = _factory.CreateClient();
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            _client.Dispose();
            _factory.Dispose();
        }

        [Test]
        public async Task HealthEndpoint_ReturnsOk()
        {
            var res = await _client.GetAsync("/api/health");
            Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        [Test]
        public async Task CoreLogicsAndParameters_AreServedWithoutDatabase()
        {
            var logics = await _client.GetFromJsonAsync<List<string>>("/api/demo/core-logics", JsonOpts);
            Assert.That(logics, Is.Not.Null);
            Assert.That(logics, Does.Contain("TaxExclusive"));
            Assert.That(logics, Does.Contain("TaxInclusive"));

            foreach (string logic in logics!)
            {
                var parameters = await _client.GetFromJsonAsync<List<DemoParameterDescriptor>>($"/api/demo/core-logics/{logic}/parameters", JsonOpts);
                Assert.That(parameters, Is.Not.Null.And.Not.Empty, logic);
            }
        }

        [Test]
        public async Task AutoDetect_RejectsNonPdfBytes()
        {
            var res = await _client.PostAsJsonAsync("/api/demo/auto-detect", new DemoAutoDetectRequest
            {
                File = Convert.ToBase64String("not a pdf at all"u8.ToArray()),
            });
            Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var body = await res.Content.ReadFromJsonAsync<DemoAutoDetectResponse>(JsonOpts);
            Assert.That(body, Is.Not.Null);
            Assert.That(body!.IsSuccess, Is.False);
            Assert.That(body.Info, Does.Contain("PDF"));
        }

        [Test]
        public async Task Sample1_TaxExclusive_EndToEnd_HighConfidenceAndZeroRounding()
        {
            byte[] pdf = SampleInvoiceGenerator.TaxExclusiveSample();
            string b64 = Convert.ToBase64String(pdf);

            // 1. Auto-detect boundaries
            var detectRes = await _client.PostAsJsonAsync("/api/demo/auto-detect", new DemoAutoDetectRequest { File = b64 });
            detectRes.EnsureSuccessStatusCode();
            var detected = await detectRes.Content.ReadFromJsonAsync<DemoAutoDetectResponse>(JsonOpts);
            Assert.That(detected, Is.Not.Null);
            Assert.That(detected!.IsSuccess, Is.True);
            Assert.That(detected.Detection.Confidence, Is.EqualTo(nameof(DetectionConfidence.High)));
            Assert.That(detected.Detection.ItemRows, Is.EqualTo(4));
            Assert.That(detected.Detection.Overlays, Is.Not.Empty);
            Assert.That(detected.Abns, Does.Contain("80000000001"));

            // 2. Auto-extract
            var extractRes = await _client.PostAsJsonAsync("/api/demo/auto-extract", new DemoAutoExtractRequest
            {
                File = b64,
                FileName = "sample-tax-exclusive.pdf",
                Country = "AUS",
                TaxRate = 10,
            });
            extractRes.EnsureSuccessStatusCode();
            var extracted = await extractRes.Content.ReadFromJsonAsync<DemoAutoExtractResponse>(JsonOpts);
            Assert.That(extracted, Is.Not.Null);
            Assert.That(extracted!.IsSuccess, Is.True);
            Assert.That(extracted.Invoices, Has.Count.EqualTo(1));
            Assert.That(extracted.Invoices[0].LineItems, Has.Count.EqualTo(4));
            Assert.That(extracted.ExtractionJson, Is.Not.Null.And.Not.Empty);
            Assert.That(extracted.ExtractionScore, Is.Not.Null);

            // 3. Reconcile via 6 Core Tax Logics
            var procRes = await _client.PostAsJsonAsync("/api/demo/process", new DemoProcessRequest
            {
                InvoiceJson = extracted.ExtractionJson!,
                FileName = "sample-tax-exclusive.pdf",
                Mode = "auto",
                Country = "AUS",
                TaxRate = 10,
            });
            procRes.EnsureSuccessStatusCode();
            var processed = await procRes.Content.ReadFromJsonAsync<DemoProcessResponse>(JsonOpts);
            Assert.That(processed, Is.Not.Null);
            var run = processed!.Invoices[0].Runs[0];
            Assert.That(run.Attempts, Has.Count.EqualTo(6));
            Assert.That(run.SelectedCoreLogic, Is.EqualTo("TaxExclusive"));
            Assert.That(Math.Abs(run.Invoice!.RoundingAmount), Is.LessThanOrEqualTo(0.05m));
            var winner = run.Attempts.Single(a => a.Selected);
            Assert.That(winner.ConfidenceBreakdown, Is.Not.Null);
            Assert.That(winner.Confidence, Is.GreaterThanOrEqualTo(0.95));
        }

        [Test]
        public async Task Sample2_TaxInclusive_EndToEnd_SelectsTaxInclusiveWithZeroRounding()
        {
            byte[] pdf = SampleInvoiceGenerator.TaxInclusiveSample();
            string b64 = Convert.ToBase64String(pdf);

            var extractRes = await _client.PostAsJsonAsync("/api/demo/auto-extract", new DemoAutoExtractRequest
            {
                File = b64,
                FileName = "sample-tax-inclusive.pdf",
                Country = "AUS",
                TaxRate = 10,
            });
            extractRes.EnsureSuccessStatusCode();
            var extracted = await extractRes.Content.ReadFromJsonAsync<DemoAutoExtractResponse>(JsonOpts);
            Assert.That(extracted!.IsSuccess, Is.True);
            Assert.That(extracted.Detection.Confidence, Is.EqualTo(nameof(DetectionConfidence.High)));
            Assert.That(extracted.Invoices[0].LineItems, Has.Count.EqualTo(4));

            var procRes = await _client.PostAsJsonAsync("/api/demo/process", new DemoProcessRequest
            {
                InvoiceJson = extracted.ExtractionJson!,
                FileName = "sample-tax-inclusive.pdf",
                Mode = "auto",
                Country = "AUS",
                TaxRate = 10,
            });
            procRes.EnsureSuccessStatusCode();
            var processed = await procRes.Content.ReadFromJsonAsync<DemoProcessResponse>(JsonOpts);
            var run = processed!.Invoices[0].Runs[0];
            Assert.That(run.Invoice, Is.Not.Null);
            Assert.That(run.Attempts, Has.Count.EqualTo(6));
            Assert.That(Math.Abs(run.Invoice!.RoundingAmount), Is.LessThanOrEqualTo(0.05m));
            Assert.That(run.Invoice.TotalAmount, Is.EqualTo(297.00m).Within(0.05m));
            Assert.That(run.Invoice.TotalTax, Is.EqualTo(27.00m).Within(0.05m));
            Assert.That(run.Invoice.SubTotal, Is.EqualTo(270.00m).Within(0.05m));
            Assert.That(run.Attempts.Single(a => a.Selected).Confidence, Is.GreaterThanOrEqualTo(0.95));
        }

        [Test]
        public async Task Sample3_DiscountAndMixedTax_EndToEnd_ExtractsAndReconciles()
        {
            byte[] pdf = SampleInvoiceGenerator.DiscountAndMixedTaxSample();
            string b64 = Convert.ToBase64String(pdf);

            var extractRes = await _client.PostAsJsonAsync("/api/demo/auto-extract", new DemoAutoExtractRequest
            {
                File = b64,
                FileName = "sample-discount-mixed-tax.pdf",
                Country = "AUS",
                TaxRate = 10,
            });
            extractRes.EnsureSuccessStatusCode();
            var extracted = await extractRes.Content.ReadFromJsonAsync<DemoAutoExtractResponse>(JsonOpts);
            Assert.That(extracted!.IsSuccess, Is.True);
            Assert.That(extracted.Invoices[0].LineItems, Has.Count.EqualTo(4));

            var procRes = await _client.PostAsJsonAsync("/api/demo/process", new DemoProcessRequest
            {
                InvoiceJson = extracted.ExtractionJson!,
                FileName = "sample-discount-mixed-tax.pdf",
                Mode = "auto",
                Country = "AUS",
                TaxRate = 10,
            });
            procRes.EnsureSuccessStatusCode();
            var processed = await procRes.Content.ReadFromJsonAsync<DemoProcessResponse>(JsonOpts);
            var run = processed!.Invoices[0].Runs[0];
            Assert.That(run.Invoice, Is.Not.Null);
            Assert.That(Math.Abs(run.Invoice!.RoundingAmount), Is.LessThanOrEqualTo(0.05m));
        }

        [Test]
        public async Task ExtractRegion_ReturnsLiveSlicedTextForDrawnRectangle()
        {
            byte[] pdf = SampleInvoiceGenerator.TaxExclusiveSample();
            string b64 = Convert.ToBase64String(pdf);

            // Region covering "Invoice Number: SAMPLE-0001" around (350, 705, 200, 22)
            var res = await _client.PostAsJsonAsync("/api/demo/extract-region", new DemoExtractRegionRequest
            {
                File = b64,
                PageIndex = 0,
                X = 350,
                Y = 705,
                Width = 200,
                Height = 22,
                SectionType = "SectionInvoiceNumber",
            });
            res.EnsureSuccessStatusCode();
            var body = await res.Content.ReadFromJsonAsync<DemoExtractRegionResponse>(JsonOpts);
            Assert.That(body, Is.Not.Null);
            Assert.That(body!.Text, Does.Contain("SAMPLE-0001"));
            Assert.That(body.Value, Does.Contain("SAMPLE-0001"));
        }

        /// <summary>The server keeps 16 open readers: a file beyond that must be read like any other, also several at once.</summary>
        [Test]
        public async Task MoreFilesThanTheReaderCacheHolds()
        {
            var files = Enumerable.Range(1, 40).Select(n => Convert.ToBase64String(
                SampleInvoiceGenerator.TitledDocument("TAX INVOICE", false, ("Invoice Number:", $"SAMPLE-{n:0000}"), ("Date:", "14/10/2026")))).ToList();
            foreach (var batch in files.Chunk(4))
            {
                var responses = await Task.WhenAll(batch.Select(file => _client.PostAsJsonAsync("/api/demo/auto-detect", new DemoAutoDetectRequest { File = file })));
                Assert.That(responses.Select(r => r.StatusCode), Is.All.EqualTo(HttpStatusCode.OK));
            }
        }

        /// <summary>The Studio opens one document of a file at a time: each must read as the pipeline read it.</summary>
        [Test]
        public async Task AutoExtractReadsTheChosenPages()
        {
            string file = Convert.ToBase64String(SampleLayoutGenerator.MixedDocumentsSample());
            var bundleResponse = await _client.PostAsJsonAsync("/api/v1/documents/extract", new { file, country = "AUS", taxRate = 10 });
            bundleResponse.EnsureSuccessStatusCode();
            var bundle = (await bundleResponse.Content.ReadFromJsonAsync<DocumentBundle>(JsonOpts))!;
            var invoices = bundle.Results.Select(r => r.Document).OfType<TransactionDocument>().ToList();
            Assert.That(invoices, Has.Count.EqualTo(2));

            async Task<DemoAutoExtractResponse> ExtractAsync(int? start, int? end)
            {
                var response = await _client.PostAsJsonAsync("/api/demo/auto-extract", new DemoAutoExtractRequest { File = file, Country = "AUS", TaxRate = 10, StartPage = start, EndPage = end });
                response.EnsureSuccessStatusCode();
                return (await response.Content.ReadFromJsonAsync<DemoAutoExtractResponse>(JsonOpts))!;
            }

            foreach (var invoice in invoices)
            {
                var extracted = await ExtractAsync(invoice.Pages.StartPage, invoice.Pages.EndPage);
                Assert.That(extracted.IsSuccess, Is.True, extracted.Info);
                Assert.That(extracted.Invoices.Single().InvoiceNumber, Is.EqualTo(invoice.Number!.Value));
                Assert.That(extracted.Invoices.Single().LineItems, Has.Count.EqualTo(invoice.Lines.Count));
            }

            var outside = await ExtractAsync(bundle.TotalPages + 1, null);
            Assert.That(outside.IsSuccess, Is.False);
            Assert.That(outside.Info, Does.Contain($"total pages: {bundle.TotalPages}"));
        }

        /// <summary>
        /// Regenerates the demo's committed sample PDFs. Explicit, so an ordinary test run leaves the source tree alone:
        /// dotnet test --filter "Name=WriteSyntheticSamplePdfsToClientPublicFolder"
        /// </summary>
        [Test, Explicit("Writes into the client's source folder.")]
        public void WriteSyntheticSamplePdfsToClientPublicFolder()
        {
            string? dir = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "src", "document-extraction-client", "public", "samples"));
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "sample-tax-exclusive.pdf"), SampleInvoiceGenerator.TaxExclusiveSample());
            File.WriteAllBytes(Path.Combine(dir, "sample-tax-inclusive.pdf"), SampleInvoiceGenerator.TaxInclusiveSample());
            File.WriteAllBytes(Path.Combine(dir, "sample-discount-mixed-tax.pdf"), SampleInvoiceGenerator.DiscountAndMixedTaxSample());
            File.WriteAllBytes(Path.Combine(dir, "sample-mixed-documents.pdf"), SampleLayoutGenerator.MixedDocumentsSample());
            File.WriteAllBytes(Path.Combine(dir, "sample-transposed.pdf"), SampleLayoutGenerator.TransposedSample());
            File.WriteAllBytes(Path.Combine(dir, "sample-service-bill.pdf"), SampleLayoutGenerator.ServiceBillSample());
            File.WriteAllBytes(Path.Combine(dir, "sample-statement.pdf"), SampleLayoutGenerator.StatementSample());
            Assert.That(File.Exists(Path.Combine(dir, "sample-tax-exclusive.pdf")), Is.True);
        }
    }
}
