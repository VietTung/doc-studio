using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Processing.Pipeline;
using DocumentExtraction.Server.Models;
using DocumentExtraction.Tests.Golden;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DocumentExtraction.Tests
{
    /// <summary>Invoice, credit note or statement, from the page title to the reconciled result; and the country and rate checks.</summary>
    [TestFixture]
    public sealed class DocumentKindTests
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

        [TestCase("CREDIT NOTE", "CREDIT_NOTE")]
        [TestCase("Tax Credit Note:", "CREDIT_NOTE")]
        [TestCase("Credit Memo", "CREDIT_NOTE")]
        [TestCase("ADJUSTMENT NOTE", "CREDIT_NOTE")]
        [TestCase("Credit Note CN-1001", "CREDIT_NOTE")]
        [TestCase("Credit Note No: 1001", "CREDIT_NOTE")]
        [TestCase("Statement of Account", "STATEMENT")]
        [TestCase("TAX INVOICE", "INVOICE")]
        [TestCase("Credit note will follow", null)]
        [TestCase("Bank statement reference", null)]
        [TestCase("Credit", null)]
        public void Title(string text, string? kind) =>
            Assert.That(DocumentKindDetector.KindOf(text)?.ToString(), Is.EqualTo(kind));

        /// <summary>Printed negative or positive, a credit note comes out as one, in positives, under its own number.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public async Task CreditNotePdf(bool negative)
        {
            byte[] pdf = SampleInvoiceGenerator.TitledDocument("CREDIT NOTE", negative,
                ("Credit Note No:", "SAMPLE-CN01"), ("Invoice Number:", "SAMPLE-0001"), ("Date:", "14/10/2026"));
            var (extracted, run) = await RunAsync(pdf);

            Assert.Multiple(() =>
            {
                Assert.That(extracted.Invoices.Single().InvoiceNumber, Is.EqualTo("SAMPLE-CN01"));
                Assert.That(run.Invoice!.DocType.ToString(), Is.EqualTo("CreditNote"));
                Assert.That(run.SelectedCoreLogic, Is.EqualTo("TaxExclusive"));
                Assert.That(run.Invoice.LineItems.Select(l => l.Quantity), Is.EqualTo(new[] { 10.0, 2.0 }));
                Assert.That(run.Invoice.TotalTax, Is.EqualTo(15m).Within(0.005m));
                Assert.That(run.Invoice.TotalAmount, Is.EqualTo(165m).Within(0.005m));
                Assert.That(run.Invoice.RoundingAmount, Is.EqualTo(0m).Within(0.005m));
                Assert.That(run.Invoice.Confidence, Is.EqualTo(1).Within(0.005));
            });
        }

        /// <summary>An invoice that prints a credit note's number is still an invoice, under the invoice number.</summary>
        [Test]
        public async Task InvoiceMentioningACreditNote()
        {
            byte[] pdf = SampleInvoiceGenerator.TitledDocument("TAX INVOICE", false,
                ("Invoice Number:", "SAMPLE-0001"), ("Credit Note:", "SAMPLE-CN01"), ("Statement:", "October"), ("Date:", "14/10/2026"));
            var (extracted, run) = await RunAsync(pdf);

            Assert.That(run.Invoice!.DocType.ToString(), Is.EqualTo("Invoice"));
            Assert.That(extracted.Invoices.Single().InvoiceNumber, Is.EqualTo("SAMPLE-0001"));
        }

        [Test]
        public async Task StatementPdf()
        {
            var (_, run) = await RunAsync(SampleInvoiceGenerator.TitledDocument("STATEMENT", false, ("Date:", "14/10/2026")));
            Assert.That(run.Invoice!.DocType.ToString(), Is.EqualTo("Statement"));
        }

        /// <summary>A country we have no standard rate for is an error without one, not a guess; so is an impossible rate.</summary>
        [TestCase("BRA", null, HttpStatusCode.BadRequest)]
        [TestCase("BRA", 17, HttpStatusCode.OK)]
        [TestCase("AUS", null, HttpStatusCode.OK)]
        [TestCase("AUS", -1, HttpStatusCode.BadRequest)]
        [TestCase("AUS", 101, HttpStatusCode.BadRequest)]
        public async Task CountryAndRate(string country, int? rate, HttpStatusCode expected)
        {
            var response = await _client.PostAsJsonAsync("/api/demo/process", new DemoProcessRequest { InvoiceJson = Envelope(10), Country = country, TaxRate = rate });
            Assert.That(response.StatusCode, Is.EqualTo(expected));
        }

        /// <summary>An invoice printed at 20% and processed at 10% must not look reliable.</summary>
        [Test]
        public async Task WrongRateIsNotTrusted()
        {
            var run = await ProcessAsync(Envelope(20), 10);
            Assert.That(run.Attempts.Max(a => a.Confidence), Is.LessThan(0.80));
        }

        private static string Envelope(int rate) =>
            TemplateExtractionEnvelope.Build(new[] { GoldenCases.OneLineAtRate(rate) }, TemplateExtractionEnvelope.SourceAutoExtract, Array.Empty<string>());

        private async Task<(DemoAutoExtractResponse Extracted, DemoRunResult Run)> RunAsync(byte[] pdf)
        {
            var response = await _client.PostAsJsonAsync("/api/demo/auto-extract", new DemoAutoExtractRequest
            {
                File = Convert.ToBase64String(pdf), FileName = "document.pdf", Country = "AUS", TaxRate = 10,
            });
            response.EnsureSuccessStatusCode();
            var extracted = (await response.Content.ReadFromJsonAsync<DemoAutoExtractResponse>(JsonOpts))!;
            Assert.That(extracted.IsSuccess, Is.True, extracted.Info);
            return (extracted, await ProcessAsync(extracted.ExtractionJson!, 10));
        }

        private async Task<DemoRunResult> ProcessAsync(string json, int rate)
        {
            var response = await _client.PostAsJsonAsync("/api/demo/process", new DemoProcessRequest { InvoiceJson = json, Country = "AUS", TaxRate = rate });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<DemoProcessResponse>(JsonOpts))!.Invoices.Single().Runs.Single();
        }
    }
}
