using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Pipeline;
using DocumentExtraction.Server.Controllers;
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
                Assert.That(result.Trace.Select(t => t.Step), Is.EqualTo(new[] { "Extraction", "Reconciled", "Confidence", "PageTotal", "LineCount", "LineFigures", "KnownKind" }));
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
