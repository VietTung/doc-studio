using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DocumentExtraction.Server.Models;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Pipeline;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DocumentExtraction.Tests.Golden
{
    /// <summary>
    /// Records what reconciliation does today, right or wrong, so that a refactor cannot change a figure unnoticed.
    /// A snapshot is not a claim that the figure is correct: those known to be wrong carry a "knownDefect".
    /// </summary>
    [TestFixture]
    public sealed class GoldenTests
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

        private static IEnumerable<GoldenCase> Cases => GoldenCases.All();

        /// <summary>Every strategy's own result for the case, and which of the six automatic ones is selected.</summary>
        [TestCaseSource(nameof(Cases))]
        public void Strategies(GoldenCase golden)
        {
            var auto = Run(golden, InvoiceProcessor.AutoProcessors());
            var results = new JsonObject();
            // TaxByRate is not among Australia's strategies; RegionTests cover it.
            foreach (string name in LogicClassResolver.AvailableCoreClasses.Where(n => n != "TaxByRate").OrderBy(n => n, StringComparer.Ordinal))
            {
                var attempt = Run(golden, new List<CoreProcessor> { new() { Id = 0, KeyName = "Golden", ClassName = name } }).Attempts.Single();
                results[name] = Describe(attempt.Succeeded, attempt.Invoice!);
            }

            GoldenSnapshot.Verify("strategies/" + golden.Name, new JsonObject
            {
                ["knownDefect"] = golden.KnownDefect,
                ["selected"] = Selected(auto),
                ["selectedStatus"] = auto.Result.Invoice.ProcessStatus.ToString(),
                ["results"] = results,
            });
        }

        /// <summary>Each strategy works on its own copy: run after the others, it gives what it gives alone.</summary>
        [TestCaseSource(nameof(Cases))]
        public void StrategiesDoNotAffectEachOther(GoldenCase golden)
        {
            foreach (var attempt in Run(golden, InvoiceProcessor.AutoProcessors()).Attempts)
            {
                var alone = Run(golden, new List<CoreProcessor> { new() { Id = 0, KeyName = "Golden", ClassName = attempt.ClassName } }).Attempts.Single();
                Assert.That(Describe(attempt.Succeeded, attempt.Invoice!).ToJsonString(), Is.EqualTo(Describe(alone.Succeeded, alone.Invoice!).ToJsonString()), attempt.ClassName);
            }
        }

        /// <summary>Guards the case list itself: a strategy no case selects is not really covered.</summary>
        [Test]
        public void EveryAutomaticStrategyIsSelectedByACase()
        {
            var selected = GoldenCases.All().Select(c => Selected(Run(c, InvoiceProcessor.AutoProcessors()))).ToHashSet();
            Assert.That(InvoiceProcessor.AutoCoreLogics.Where(name => !selected.Contains(name)), Is.Empty);
        }

        /// <summary>Correct one-line invoices through the API with the country and rate the UI sends.</summary>
        [TestCase("AUS", 10, null)]
        [TestCase("NZL", 15, null)]
        [TestCase("UK", 20, null)]
        [TestCase("US", 0, null)]
        [TestCase("JPN", 10, null)]
        [TestCase("DEU", 19, null)]
        [TestCase("DEU", 7, null)]
        public async Task RequestedRate(string country, int rate, string? knownDefect)
        {
            string json = TemplateExtractionEnvelope.Build(new[] { GoldenCases.OneLineAtRate(rate) }, TemplateExtractionEnvelope.SourceAutoExtract, Array.Empty<string>());
            var run = await ProcessAsync(json, country, rate);
            GoldenSnapshot.Verify($"api/rate-{country.ToLowerInvariant()}-{rate}", Describe(run, knownDefect));
        }

        /// <summary>A credit note as extraction hands it over: the type reaches the strategies and the response.</summary>
        [Test]
        public async Task CreditNoteThroughTheApi()
        {
            var credit = GoldenCases.All().Single(c => c.Name == "au-credit-note-negative").Invoice;
            string json = TemplateExtractionEnvelope.Build(new[] { credit }, TemplateExtractionEnvelope.SourceAutoExtract, Array.Empty<string>());
            GoldenSnapshot.Verify("api/credit-note", Describe(await ProcessAsync(json, "AUS", 10), null));
        }

        /// <summary>The three demo PDFs from bytes to reconciled invoice.</summary>
        [TestCase("tax-exclusive")]
        [TestCase("tax-inclusive")]
        [TestCase("discount-mixed-tax")]
        public async Task SamplePdf(string sample)
        {
            byte[] pdf = sample switch
            {
                "tax-exclusive" => SampleInvoiceGenerator.TaxExclusiveSample(),
                "tax-inclusive" => SampleInvoiceGenerator.TaxInclusiveSample(),
                _ => SampleInvoiceGenerator.DiscountAndMixedTaxSample(),
            };
            var response = await _client.PostAsJsonAsync("/api/demo/auto-extract", new DemoAutoExtractRequest
            {
                File = Convert.ToBase64String(pdf), FileName = sample + ".pdf", Country = "AUS", TaxRate = 10,
            });
            response.EnsureSuccessStatusCode();
            var extracted = (await response.Content.ReadFromJsonAsync<DemoAutoExtractResponse>(JsonOpts))!;
            var result = Describe(await ProcessAsync(extracted.ExtractionJson!, "AUS", 10), null);
            result["extraction"] = new JsonObject
            {
                ["source"] = extracted.Source,
                ["score"] = extracted.ExtractionScore == null ? null : GoldenSnapshot.Number(extracted.ExtractionScore.Score),
                ["invoiceNumber"] = extracted.Invoices[0].InvoiceNumber,
                ["invoiceDate"] = extracted.Invoices[0].InvoiceDate.ToString("yyyy-MM-dd"),
                ["abn"] = extracted.Invoices[0].SupplierABN,
            };
            GoldenSnapshot.Verify("pdf/" + sample, result);
        }

        private async Task<DemoRunResult> ProcessAsync(string json, string country, int rate)
        {
            var response = await _client.PostAsJsonAsync("/api/demo/process", new DemoProcessRequest { InvoiceJson = json, Country = country, TaxRate = rate });
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<DemoProcessResponse>(JsonOpts);
            return body!.Invoices.Single().Runs.Single();
        }

        private static (InvoiceProcessor.CoreProcessorRunResult Result, List<CoreProcessorAttempt> Attempts) Run(GoldenCase golden, List<CoreProcessor> processors)
        {
            var invoice = golden.Invoice.ToInvoice();
            invoice.CountryCode = golden.Country;
            var attempts = new List<CoreProcessorAttempt>();
            var result = InvoiceProcessor.RunCoreProcessors(invoice, processors, false, Guid.Empty, new LogHelper(), "golden.json", tryAll: true, attempts: attempts);
            return (result, attempts);
        }

        private static string? Selected((InvoiceProcessor.CoreProcessorRunResult Result, List<CoreProcessorAttempt> Attempts) run) =>
            run.Attempts.FirstOrDefault(a => a.Succeeded && ReferenceEquals(a.Invoice, run.Result.Invoice))?.ClassName;

        private static JsonObject Describe(bool succeeded, Invoice invoice) => new()
        {
            ["succeeded"] = succeeded,
            ["confidence"] = GoldenSnapshot.Number(invoice.Confidence),
            ["rounding"] = GoldenSnapshot.Number(invoice.RoundingAmount),
            ["subTotal"] = GoldenSnapshot.Number(invoice.SubTotal ?? 0),
            ["tax"] = GoldenSnapshot.Number(invoice.TotalTax),
            ["discount"] = GoldenSnapshot.Number(invoice.TotalDiscount),
            ["freight"] = GoldenSnapshot.Number(invoice.Freight),
            ["total"] = GoldenSnapshot.Number(invoice.TotalAmount),
            ["lines"] = new JsonArray(invoice.LineItems.Select(l => (JsonNode)Describe(l, l.IsAccurate)).ToArray()),
        };

        private static JsonObject Describe(DemoRunResult run, string? knownDefect) => new()
        {
            ["knownDefect"] = knownDefect,
            ["selected"] = run.SelectedCoreLogic,
            ["succeeded"] = new JsonArray(run.Attempts.Where(a => a.Succeeded).Select(a => (JsonNode)a.CoreLogic).ToArray()),
            ["country"] = run.Invoice!.CountryCode,
            ["docType"] = run.Invoice.DocType.ToString(),
            ["confidence"] = GoldenSnapshot.Number(run.Invoice.Confidence),
            ["rounding"] = GoldenSnapshot.Number(run.Invoice.RoundingAmount),
            ["subTotal"] = GoldenSnapshot.Number(run.Invoice.SubTotal ?? 0),
            ["tax"] = GoldenSnapshot.Number(run.Invoice.TotalTax),
            ["discount"] = GoldenSnapshot.Number(run.Invoice.TotalDiscount),
            ["total"] = GoldenSnapshot.Number(run.Invoice.TotalAmount),
            ["lines"] = new JsonArray(run.Invoice.LineItems.Select(l => (JsonNode)Describe(l, l.IsAccurate)).ToArray()),
        };

        private static JsonObject Describe(LineItemDb line, bool accurate) => new()
        {
            ["code"] = line.ProductCode,
            ["quantity"] = GoldenSnapshot.Number(line.Quantity),
            ["unitExclusive"] = GoldenSnapshot.Number(line.UnitPriceTaxExclusive),
            ["unitInclusive"] = GoldenSnapshot.Number(line.UnitPriceTaxInclusive),
            ["totalExclusive"] = GoldenSnapshot.Number(line.LineTotalTaxExclusive),
            ["totalInclusive"] = GoldenSnapshot.Number(line.LineTotalTaxInclusive),
            ["discount"] = GoldenSnapshot.Number(line.Discount),
            ["tax"] = GoldenSnapshot.Number(line.Tax),
            ["accurate"] = accurate,
        };
    }
}
