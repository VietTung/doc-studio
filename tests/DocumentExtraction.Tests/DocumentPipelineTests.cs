using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Pipeline;
using DocumentExtraction.Regions;
using DocumentExtraction.Server.Controllers;
using DocumentExtraction.Server.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using static DocumentExtraction.Tests.SampleInvoiceGenerator;

namespace DocumentExtraction.Tests
{
    /// <summary>The document pipeline: what it reports as printed, what it calculates, and what it accepts.</summary>
    [TestFixture]
    public sealed class DocumentPipelineTests
    {
        private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
        private WebApplicationFactory<Program> _factory = null!;
        private HttpClient _client = null!;

        [OneTimeSetUp]
        public void Setup()
        {
            _factory = new WebApplicationFactory<Program>();
            _client = _factory.CreateClient();
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            _client.Dispose();
            _factory.Dispose();
        }

        [Test]
        public async Task PrintedAndCalculatedFiguresAreApart()
        {
            var bundle = await ExtractAsync(TaxExclusiveSample());
            var result = bundle.Results.Single();
            var document = (TransactionDocument)result.Document!;

            Assert.Multiple(() =>
            {
                Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted));
                Assert.That(result.Failures, Is.Empty);
                Assert.That(result.Trace.Select(t => t.Step), Is.EqualTo(new[] { "Extraction", "Reconciled", "Confidence", "PageTotal", "PageTax", "LineCount", "LineFigures", "KnownKind" }));
                Assert.That(document.Kind, Is.EqualTo(DocumentKind.Invoice));
                Assert.That(document.Pages, Is.EqualTo(new PageRange(1, 1)));
                Assert.That(document.Number!.Value, Is.EqualTo("SAMPLE-0001"));
                Assert.That(document.Number.Region, Is.Not.Null);
                Assert.That(document.Totals.GrandTotal!.Value, Is.EqualTo(345.40m));
                Assert.That(document.Totals.GrandTotal.RawText, Does.Contain("345.40"));
                Assert.That(document.Lines, Has.Count.EqualTo(4));
                Assert.That(result.Reconciliation!.SelectedStrategy, Is.EqualTo("TaxExclusive"));
                Assert.That(result.Reconciliation.Totals.GrandTotal, Is.EqualTo(345.40m).Within(0.005m));
                Assert.That(bundle.Segments.Single().IsImageBased, Is.False);
            });
        }

        /// <summary>A wrong rate changes the calculation and the decision, never the printed figures.</summary>
        [Test]
        public async Task PrintedFiguresDoNotDependOnReconciliation()
        {
            var right = (await ExtractAsync(TaxExclusiveSample(), 10)).Results.Single();
            var wrong = (await ExtractAsync(TaxExclusiveSample(), 25)).Results.Single();

            Assert.That(wrong.Decision, Is.EqualTo(GateDecision.ManualReview));
            Assert.That(((TransactionDocument)wrong.Document!).Totals, Is.EqualTo(((TransactionDocument)right.Document!).Totals));
        }

        [Test]
        public async Task AScanGoesToReview()
        {
            var page = new Page(Array.Empty<TextItem>(), null, new[] { new RectFill(60, 60, 475, 720, 0.9f, 0.9f, 0.9f) });
            var bundle = await ExtractAsync(BuildA4Pages(page));

            Assert.That(bundle.Segments.Single().IsImageBased, Is.True);
            Assert.That(bundle.Results.Single().Document, Is.Null);
            Assert.That(bundle.Results.Single().Failures.Single().Check, Is.EqualTo(AcceptanceCheck.NothingExtracted));
        }

        [Test]
        public async Task AStatementGoesToReview()
        {
            var result = (await ExtractAsync(TitledDocument("STATEMENT", false, ("Date:", "14/10/2026")))).Results.Single();

            Assert.That(result.Document, Is.InstanceOf<StatementDocument>());
            Assert.That(result.Reconciliation, Is.Null);
            Assert.That(result.Failures.Single().Check, Is.EqualTo(AcceptanceCheck.StatementBalance));
        }

        /// <summary>The studio's list of countries is the registry's.</summary>
        [Test]
        public async Task RegionsOfTheStudio()
        {
            var regions = (await _client.GetFromJsonAsync<List<DemoRegion>>("/api/demo/regions", JsonOpts))!;
            Assert.That(regions.Select(r => r.Code), Is.EqualTo(RegionPackRegistry.Countries.Select(p => p.Code)));
            Assert.That(regions.Single(r => r.Code == "JP").Rates, Is.EqualTo(new[] { 10m, 8m, 0m }));
        }

        /// <summary>The studio reads and reconciles in two calls and sends the country only: the rate follows the invoice's date.</summary>
        [TestCase("SG", 13.20, 178.20)]
        [TestCase("JP", 204, 2452)]
        public async Task StudioTakesTheRateOfTheDate(string country, decimal tax, decimal total)
        {
            var pdf = country == "SG"
                ? RegionDocuments.Singapore(new(2023, 6, 1), new RegionDocuments.Line[] { new("Sample Product A", 10, 10, 100), new("Sample Product B", 5, 13, 65) },
                    new[] { ("Sub Total:", "165.00"), ("GST:", "13.20"), ("Total Amount:", "178.20") })
                : RegionDocuments.Japan(new RegionDocuments.Line[] { new("サンプル洗剤", 5, 247, 1235), new("サンプル茶", 1, 1013, 1013, "※") },
                    new[] { ("小計", "¥2,248"), ("10%対象 ¥1,235 消費税", "¥123"), ("8%対象 ¥1,013 消費税", "¥81"), ("合計", "¥2,452") });
            var extracted = await (await _client.PostAsJsonAsync("/api/demo/auto-extract", new DemoAutoExtractRequest { File = Convert.ToBase64String(pdf), Country = country }))
                .Content.ReadFromJsonAsync<DemoAutoExtractResponse>(JsonOpts);
            var processed = await (await _client.PostAsJsonAsync("/api/demo/process", new DemoProcessRequest { InvoiceJson = extracted!.ExtractionJson!, Country = country }))
                .Content.ReadFromJsonAsync<JsonElement>();
            var run = processed.GetProperty("invoices")[0].GetProperty("runs")[0];
            Assert.That(run.GetProperty("selectedCoreLogic").GetString(), Is.EqualTo("TaxByRate"), run.GetProperty("log").GetString());
            Assert.That(run.GetProperty("invoice").GetProperty("totalTax").GetDecimal(), Is.EqualTo(tax));
            Assert.That(run.GetProperty("invoice").GetProperty("totalAmount").GetDecimal(), Is.EqualTo(total));
        }

        /// <summary>Without a country each document is read as its own.</summary>
        [Test]
        public async Task WithoutACountryTheDocumentSaysIt()
        {
            var response = await _client.PostAsJsonAsync("/api/v1/documents/extract", new ExtractDocumentRequest { File = Convert.ToBase64String(TaxExclusiveSample()) });
            var bundle = (await response.Content.ReadFromJsonAsync<DocumentBundle>(JsonOpts))!;
            Assert.That(bundle.Segments.Single().DetectedRegionCode, Is.EqualTo("AUS"));
            Assert.That(bundle.Results.Single().Decision, Is.EqualTo(GateDecision.Accepted));
        }

        [TestCase("bm90IGEgcGRm", "AUS", null)] // "not a pdf"
        [TestCase("", "AUS", null)]
        [TestCase(null, "BRA", null)]
        [TestCase(null, "AUS", 101)]
        public async Task BadRequests(string? file, string country, int? rate)
        {
            var response = await _client.PostAsJsonAsync("/api/v1/documents/extract",
                new ExtractDocumentRequest { File = file ?? Convert.ToBase64String(TaxExclusiveSample()), Country = country, TaxRate = rate });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        /// <summary>A total that was not read, or differs from the result, is no agreement; a negative one is compared by amount.</summary>
        [TestCase(110, true)]
        [TestCase(-110, true)]
        [TestCase(100, false)]
        [TestCase(null, false)]
        public void PrintedTotalCheck(int? printed, bool accepted)
        {
            var document = new TransactionDocument
            {
                Kind = DocumentKind.Invoice,
                Pages = new PageRange(1, 1),
                Source = ExtractionSource.DeterministicEngine,
                Totals = new PrintedTotals(GrandTotal: printed is { } value ? new Extracted<decimal>(value, value.ToString(), 1) : null),
            };
            var result = new ReconciliationResult("TaxExclusive", new[] { new ReconciledLine("A", "A", 1, 100, 110, 0, 10, 100, 110, true) },
                new ReconciledTotals(100, 10, 0, 0, 0, 110), 0, new ConfidenceBreakdown(1, Array.Empty<ConfidencePart>(), ""));

            var (decision, failures, _) = AcceptanceGate.Evaluate(document, result, 1);

            Assert.That(decision, Is.EqualTo(accepted ? GateDecision.Accepted : GateDecision.ManualReview));
            Assert.That(failures.Select(f => f.Check), Is.EqualTo(accepted ? Array.Empty<AcceptanceCheck>() : new[] { AcceptanceCheck.PageTotal }));
        }

        /// <summary>Amounts with a currency before them, in one word or two; other letters are not a currency.</summary>
        [TestCase("$165.00", "$165.00")]
        [TestCase("165.00", "165.00")]
        [TestCase("GBP 165.00", "165.00")]
        [TestCase("GBP165.00", "165.00")]
        [TestCase("S$1,165.00", "1,165.00")]
        [TestCase("AU$ 165.00", "165.00")]
        [TestCase("\u00A3165.00", "165.00")]
        [TestCase("-GBP 165.00", "-165.00")]
        [TestCase("(EUR 165.00)", "(165.00)")]
        [TestCase("165.00 GBP", "165.00")]
        [TestCase("REF 165.00", null)]
        [TestCase("GBP", null)]
        public void TotalWithACurrency(string printed, string? expected)
        {
            byte[] pdf = BuildA4Pages(new Page(new List<TextItem> { new(52, 780, 14, "TAX INVOICE", true), new(340, 400, 9, "Total Amount:", true), new(455, 400, 9, printed) }));
            using var reader = PdfReaders.Open(pdf, AutoExtraction.ReaderOptions);
            Assert.That(HeaderFieldDetector.Detect(reader, 0, null).FirstOrDefault(f => f.Field == HeaderField.TotalAmount)?.Value, Is.EqualTo(expected));
        }

        /// <summary>Discounts of 1% and 0.5% read from the page: 10 x 100 and 4 x 50 before them, and 2 x 40 without one.</summary>
        [TestCase("Disc", "1%", "0.5%", "0%")]
        [TestCase("Disc %", "1%", "0.5%", "0%")]
        [TestCase("Disc %", "1", "0.5", "0")]
        [TestCase("Disc %", "1.00", "0.50", "0.00")]
        [TestCase("Disc %", "0.01", "0.005", "0")]
        [TestCase("Disc", "0.01", "0.005", "0")]
        [TestCase("Disc", "$10.00", "$1.00", "$0.00")]
        [TestCase("Disc", "10.00", "1.00", "0.00")]
        public async Task SmallDiscounts(string header, params string[] discounts)
        {
            var result = (await ExtractAsync(DiscountPdf(header, "2", discounts))).Results.Single();

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), string.Join("; ", result.Failures));
            Assert.That(result.Reconciliation!.Totals.Discount, Is.EqualTo(11m));
        }

        /// <summary>$4 off 80 is close to 4%: the engine's own line total (76.80) must not replace the printed 76.00.</summary>
        [TestCase("4.00")]
        [TestCase("$4.00")]
        [TestCase("5%")]
        public async Task AnAmountCloseToThePercentage(string discount)
        {
            var result = (await ExtractAsync(DiscountPdf("Disc", "2", new[] { "10.00", "1.00", discount }, lastTotal: 76))).Results.Single();

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), string.Join("; ", result.Failures));
            Assert.That(result.Reconciliation!.Totals.Discount, Is.EqualTo(15m));
        }

        /// <summary>The same invoice with its discounts in dollars or percent, and no quantity on the last line.</summary>
        [TestCase("$10.00", "$1.00", "$0.00")]
        [TestCase("1%", "0.5%", "0%")]
        public async Task DiscountsNextToAMissingQuantity(params string[] discounts)
        {
            var result = (await ExtractAsync(DiscountPdf("Disc", "", discounts))).Results.Single();

            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), string.Join("; ", result.Failures));
            Assert.That(result.Reconciliation!.Totals.Discount, Is.EqualTo(11m));
            Assert.That(result.Reconciliation.Lines.Select(l => l.Quantity), Is.EqualTo(new[] { 10m, 4m, 2m }));
        }

        /// <summary>No quantity printed on a discounted line: 2 x 40 less 5% or $4 is 76.00, and 2 x 38 with the 5% already in the price.</summary>
        [TestCase("Disc", "5%", "40.00", 15)]
        [TestCase("Disc %", "5", "40.00", 15)]
        [TestCase("Disc %", "0.05", "40.00", 15)]
        [TestCase("Disc", "$4.00", "40.00", 15)]
        [TestCase("Disc", "4.00", "40.00", 15)]
        [TestCase("Disc", "5%", "38.00", 11)]
        public async Task AMissingQuantityOnADiscountedLine(string header, string discount, string price, int totalDiscount)
        {
            string[] others = header.Contains('%') ? new[] { "1", "0.5" } : new[] { "1%", "0.5%" };
            var result = (await ExtractAsync(DiscountPdf(header, "", new[] { others[0], others[1], discount }, 76, price))).Results.Single();

            Assert.That(result.Reconciliation!.Lines.Select(l => l.Quantity), Is.EqualTo(new[] { 10m, 4m, 2m }));
            Assert.That(result.Reconciliation.Totals.Discount, Is.EqualTo((decimal)totalDiscount));
            Assert.That(result.Decision, Is.EqualTo(GateDecision.Accepted), string.Join("; ", result.Failures));
        }

        /// <summary>180.00 at 10.00 with a bare 10.00 is 20 less 10% or 19 less $10: a person decides.</summary>
        [Test]
        public async Task AMissingQuantityThatCannotBeTold()
        {
            var result = (await ExtractAsync(DiscountPdf("Disc", "", new[] { "1%", "0.5%", "10.00" }, 180, "10.00"))).Results.Single();

            Assert.That(result.Decision, Is.EqualTo(GateDecision.ManualReview));
            Assert.That(result.Failures.Select(f => f.Check), Has.Member(AcceptanceCheck.LineFigures));
            Assert.That(((TransactionDocument)result.Document!).Lines[2].Quantity, Is.Null, "nothing was printed");
        }

        private static byte[] DiscountPdf(string header, string lastQuantity, string[] discounts, decimal lastTotal = 80, string lastPrice = "40.00")
        {
            decimal net = 990 + 199 + lastTotal;
            string Money(decimal value) => value.ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture);
            float[] x = { 46, 105, 285, 326, 395, 492 };
            string[][] rows =
            {
                new[] { "SKU", "Product", "Qty", "Unit Price", header, "Ext Price" },
                new[] { "SMP-C1", "Sample Product C1", "10", "100.00", discounts[0], "990.00" },
                new[] { "SMP-C2", "Sample Product C2", "4", "50.00", discounts[1], "199.00" },
                new[] { "SMP-C3", "Sample Product C3", lastQuantity, lastPrice, discounts[2], Money(lastTotal) },
            };
            var texts = new List<TextItem>
            {
                new(52, 780, 14, "SAMPLE SUPPLIER C", true), new(52, 749, 9, "ABN: 42 000 000 003"), new(415, 778, 18, "TAX INVOICE", true),
                new(355, 712, 9, "Invoice Number:", true), new(455, 712, 9, "DISC-0001"), new(355, 696, 9, "Invoice Date:", true), new(455, 696, 9, "25/10/2026"),
                new(365, 438, 9, "Sub Total:", true), new(494, 438, 9, "$" + Money(net)), new(365, 418, 9, "GST:", true), new(494, 418, 9, "$" + Money(net * 0.1m)),
                new(365, 400, 9, "Invoice Total:", true), new(494, 400, 9, "$" + Money(net * 1.1m)),
            };
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < x.Length; c++) texts.Add(new(x[c], r == 0 ? 585 : 578 - 20 * r, 9, rows[r][c], r == 0));

            return BuildA4Pages(new Page(texts, new[] { new LineRule(40, 600, 555, 600), new LineRule(40, 578, 555, 578), new LineRule(40, 502, 555, 502) }));
        }

        /// <summary>The web app, the MCP server and any later host share the engine, so it cannot depend on one of them.</summary>
        [Test]
        public void NoEngineProjectReferencesTheServer()
        {
            var engine = new[] { typeof(DocumentBundle), typeof(AutoExtraction), typeof(Processing.InvoiceConfidence), typeof(DocumentPipeline) };
            Assert.That(engine.SelectMany(t => t.Assembly.GetReferencedAssemblies()).Select(a => a.Name), Has.None.EqualTo("DocumentExtraction.Server"));
        }

        private async Task<DocumentBundle> ExtractAsync(byte[] pdf, int rate = 10)
        {
            var response = await _client.PostAsJsonAsync("/api/v1/documents/extract",
                new ExtractDocumentRequest { File = Convert.ToBase64String(pdf), FileName = "document.pdf", Country = "AUS", TaxRate = rate });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<DocumentBundle>(JsonOpts))!;
        }
    }
}
