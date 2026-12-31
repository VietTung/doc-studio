using System.Globalization;
using DocumentExtraction.Domain.Mapping;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Pipeline;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocumentExtraction.Tests
{
    /// <summary>Dates are read in the region's own order first, then the invariant culture, then common formats.</summary>
    [TestFixture]
    public sealed class DateParsingTests
    {
        // The same text, read by region.
        [TestCase("en-AU", "03/04/2026", "2026-04-03")]
        [TestCase("en-NZ", "03/04/2026", "2026-04-03")]
        [TestCase("en-GB", "03/04/2026", "2026-04-03")]
        [TestCase("de-DE", "03.04.2026", "2026-04-03")]
        [TestCase("nb-NO", "03.04.2026", "2026-04-03")]
        [TestCase("vi-VN", "03/04/2026", "2026-04-03")]
        [TestCase("en-US", "03/04/2026", "2026-03-04")]
        [TestCase("ja-JP", "2026/04/03", "2026-04-03")]
        [TestCase(null, "03/04/2026", "2026-03-04")]
        // Two-digit years.
        [TestCase("en-AU", "03/04/26", "2026-04-03")]
        [TestCase("en-US", "03/04/26", "2026-03-04")]
        [TestCase("ja-JP", "26/04/03", "2026-04-03")]
        [TestCase("en-AU", "03/04/55", "2055-04-03")]
        // Not possible in the region's order: the next step reads it.
        [TestCase("en-US", "13/04/2026", "2026-04-13")]
        [TestCase(null, "13/04/2026", "2026-04-13")]
        [TestCase("en-US", "13-04-2026", "2026-04-13")]
        [TestCase("en-US", "13.04.2026", "2026-04-13")]
        [TestCase("ja-JP", "13/04/2026", "2026-04-13")]
        [TestCase("en-AU", "04/13/2026", "2026-04-13")]
        // ISO means the same everywhere, and the printed day stays the printed day.
        [TestCase("en-AU", "2026-04-03", "2026-04-03")]
        [TestCase("en-US", "2026-04-03", "2026-04-03")]
        [TestCase("de-DE", "2026-04-03T23:30:00Z", "2026-04-03")]
        [TestCase("en-AU", "03/04/2026 10:30 AM", "2026-04-03")]
        // Month names, in English everywhere and in the region's own language.
        [TestCase("en-AU", "3 April 2026", "2026-04-03")]
        [TestCase("ja-JP", "3 April 2026", "2026-04-03")]
        [TestCase("ja-JP", "3-Apr-26", "2026-04-03")]
        [TestCase("en-US", "3-Apr-2026", "2026-04-03")]
        [TestCase("de-DE", "April 3, 2026", "2026-04-03")]
        [TestCase("de-DE", "3. Mai 2026", "2026-05-03")]
        [TestCase("de-DE", "3. M\u00e4rz 2026", "2026-03-03")]
        [TestCase("ja-JP", "2026\u5e744\u67083\u65e5", "2026-04-03")]
        [TestCase("en-AU", "2026\u5e744\u67083\u65e5", "2026-04-03")]
        [TestCase("en-AU", "3 Sept 2026", "2026-09-03")]
        [TestCase("en-US", "3 Sept. 2026", "2026-09-03")]
        [TestCase("en-AU", "03APR2026", "2026-04-03")]
        // Ordinals and labels; "August", "Monday" and "Saturday" keep their letters.
        [TestCase("en-AU", "1st August 2026", "2026-08-01")]
        [TestCase("en-AU", "Monday, 3rd August 2026", "2026-08-03")]
        [TestCase("en-US", "August 22nd, 2026", "2026-08-22")]
        [TestCase("en-AU", "Invoice Date: 03/04/2026", "2026-04-03")]
        [TestCase("en-AU", "Date\n03/04/2026", "2026-04-03")]
        [TestCase("en-AU", "03\u201304\u20132026", "2026-04-03")]
        // No separators.
        [TestCase("en-US", "20260403", "2026-04-03")]
        [TestCase("en-AU", "03042026", "2026-04-03")]
        [TestCase("en-US", "03042026", "2026-03-04")]
        [TestCase("en-AU", "030426", "2026-04-03")]
        [TestCase("ja-JP", "260403", "2026-04-03")]
        // Not a whole date: nothing is guessed.
        [TestCase("en-AU", "April 2026", null)]
        [TestCase("en-AU", "3 April", null)]
        [TestCase("en-AU", "03/04", null)]
        [TestCase("en-AU", "10:30", null)]
        [TestCase("en-AU", "31/02/2026", null)]
        [TestCase("en-AU", "46115", null)]
        [TestCase("en-AU", "12345678", null)]
        [TestCase("en-AU", "Net 30 days", null)]
        [TestCase("en-AU", "", null)]
        [TestCase("en-AU", null, null)]
        // Reiwa 8 is 2026.
        [TestCase("ja-JP", "\u4ee4\u548c8\u5e744\u67083\u65e5", "2026-04-03")]
        public void Reads(string? culture, string? text, string? expected)
        {
            bool read = DateTimeHelper.TryParseDate(text, culture == null ? null : CultureInfo.GetCultureInfo(culture), out var date);
            Assert.That(read ? Iso(date) : null, Is.EqualTo(expected));
        }

        /// <summary>Extraction JSON from another tool, through the reconciler, in the document's region.</summary>
        [TestCase("AUS", "03/04/2026", "13/05/2026", "2026-04-03", "2026-05-13")]
        [TestCase("USA", "03/04/2026", "05/13/2026", "2026-03-04", "2026-05-13")]
        [TestCase("JP", "2026/04/03", "2026/05/13", "2026-04-03", "2026-05-13")]
        [TestCase("DEU", "03.04.2026", "13.05.2026", "2026-04-03", "2026-05-13")]
        [TestCase("DEU", "3. M\u00e4rz 2026", "13. Mai 2026", "2026-03-03", "2026-05-13")]
        [TestCase("AUS", "3 April 2026", "May 13, 2026", "2026-04-03", "2026-05-13")]
        [TestCase("AUS", "2026-04-03", "2026-05-13", "2026-04-03", "2026-05-13")]
        public async Task ForeignJson(string country, string date, string due, string expectedDate, string expectedDue)
        {
            var region = ProcessingRegion.Resolve(country, null);
            var outcome = await new InvoiceReconciler(NullLogger<InvoiceReconciler>.Instance).ReconcileAsync("{ \"structured_invoice\": " + Json(date, due) + " }", region, "other-tool.json");
            Assert.That(outcome.Invoice, Is.Not.Null);
            Assert.That((Iso(outcome.Invoice!.InvoiceDate), Iso(outcome.Invoice.DueDate)), Is.EqualTo((expectedDate, expectedDue)));
        }

        /// <summary>The old mapper reads dates the same way.</summary>
        [Test]
        public void LegacyMapper()
        {
            var options = MappingOptions.FromConfig("Legacy", culture: CultureInfo.GetCultureInfo("en-AU"));
            var invoice = InvoiceMappingRunner.Map(Json("03/04/2026", "13/05/2026"), Array.Empty<SupplierFieldMapper>(), options);
            Assert.That((Iso(invoice.InvoiceDate), Iso(invoice.DueDate)), Is.EqualTo(("2026-04-03", "2026-05-13")));
        }

        /// <summary>A PDF, by either reading of the page (template engine or detector).</summary>
        [TestCase("AUS", "03/04/2026", "2026-04-03")]
        [TestCase("USA", "03/04/2026", "2026-03-04")]
        [TestCase("USA", "13/04/2026", "2026-04-13")]
        [TestCase("JP", "2026/04/03", "2026-04-03")]
        [TestCase("AUS", "2026-04-03", "2026-04-03")]
        [TestCase("DEU", "03.04.2026", "2026-04-03")]
        [TestCase("AUS", "3 August 2026", "2026-08-03")]
        public void PdfDate(string country, string printed, string expected)
        {
            var region = ProcessingRegion.Resolve(country, null);
            byte[] pdf = SampleInvoiceGenerator.TitledDocument("TAX INVOICE", false, ("Invoice Number:", "SAMPLE-0001"), ("Date:", printed));
            var result = AutoExtraction.Extract(pdf, region.TaxRate, region.Culture);
            Assert.That(Iso(result.Invoices.Single().InvoiceDate), Is.EqualTo(expected), result.Source.ToString());
        }

        /// <summary>The detector keeps the century of a year-first date: "2026-04-03" is not "26-04-03".</summary>
        [TestCase("2026-04-03")]
        [TestCase("2026/04/03")]
        public void DetectorKeepsTheCentury(string printed)
        {
            byte[] pdf = SampleInvoiceGenerator.TitledDocument("TAX INVOICE", false, ("Invoice Number:", "SAMPLE-0001"), ("Date:", printed));
            var fields = AutoExtraction.Extract(pdf).Detection.HeaderFields;
            Assert.That(fields.Single(f => f.Field == HeaderField.InvoiceDate).Value, Is.EqualTo("2026-04-03"));
        }

        private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string Json(string date, string due) => $$"""
            { "invoice_number": "T-1", "invoice_date": "{{date}}", "due_date": "{{due}}", "subtotal": 100, "total_tax": 0, "total_amount": 100,
              "line_items": [ { "description": "Item", "quantity": 10, "unit_price": 10, "line_total": 100 } ] }
            """;
    }
}