using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Pipeline;

namespace DocumentExtraction.Tests
{
    /// <summary>
    /// A discount printed only in the summary, on lines that don't say whether they are taxed: 10 x 10 and 2 x 25. The
    /// printed tax tells whether the discount came off before the tax or after it.
    /// </summary>
    [TestFixture]
    public sealed class SummaryDiscountTests
    {
        /// <param name="classified">Whether extraction classified the lines first, as auto-extract does, or left them open.</param>
        [Test]
        public void TakenBeforeTax(
            [Values("TaxExclusive", "TaxExclusiveCalculateQuantity", "TaxExclusiveCalculateUnitPrice")] string strategy,
            [Values(0.5, 7.35, 15, 75)] double discount, [Values(0, 10, 15)] int freight, [Values] bool classified)
        {
            // The tax on 150 either way: see FreightAsLargeAsTheDiscount.
            if (freight == 15 && discount == 15 && !classified) Assert.Pass();
            decimal tax = Cents((150 - (decimal)discount + freight) * 0.1m);
            var result = Run(strategy, Invoice(discount, tax, 150 - (decimal)discount + freight + tax), freight, classified);

            Assert.Multiple(() =>
            {
                Assert.That(result.TotalTax, Is.EqualTo(tax).Within(0.01m), "tax");
                Assert.That(result.SubTotal, Is.EqualTo(150 - (decimal)discount), "subtotal");
                Assert.That(result.RoundingAmount, Is.EqualTo(0m).Within(0.01m), "rounding");
                Assert.That(result.LineItems.Sum(l => l.Tax), Is.EqualTo((150 - (decimal)discount) * 0.1m).Within(0.002m), "tax on the lines");
                Assert.That(result.Confidence, Is.GreaterThanOrEqualTo(0.99));
            });
        }

        /// <summary>The tax is on the full goods and the discount comes off the total: this worked before and must go on working.</summary>
        [Test]
        public void TakenAfterTax(
            [Values("TaxExclusive", "TaxExclusiveCalculateQuantity", "TaxExclusiveCalculateUnitPrice")] string strategy,
            [Values(0.5, 7.35, 15, 75)] double discount, [Values(0, 10)] int freight, [Values] bool classified)
        {
            decimal tax = (150 + freight) * 0.1m;
            var result = Run(strategy, Invoice(discount, tax, 150 + freight + tax - (decimal)discount), freight, classified);

            Assert.That((result.TotalTax, result.RoundingAmount, result.LineItems.Sum(l => l.Tax)), Is.EqualTo((tax, 0m, 15m)));
        }

        /// <summary>On lines known to be taxed, with the tax of the full goods printed (and that of taxed freight).</summary>
        [Test]
        public void TakenAfterTaxOnTaxedLines(
            [Values("TaxExclusive", "TaxExclusiveCalculateQuantity", "TaxExclusiveCalculateUnitPrice")] string strategy,
            [Values(0.5, 7.35, 15, 75)] double discount, [Values(0, 10)] int freight)
        {
            decimal tax = (150 + freight) * 0.1m;
            var extracted = Invoice(discount, tax, 150 + freight + tax - (decimal)discount);
            foreach (var line in extracted.LineItems) line.HasTax = true;
            var result = Run(strategy, extracted, freight, classified: false);

            Assert.That((result.TotalTax, result.RoundingAmount, result.LineItems.Sum(l => l.Tax), result.Confidence), Is.EqualTo((tax, 0m, 15m, 1d)));
        }

        /// <summary>A tax of 15 is 10% of the full goods, or of the discounted goods with the freight. Nothing tells which, and both balance.</summary>
        [Test]
        public void FreightAsLargeAsTheDiscount()
        {
            var result = Run("TaxExclusive", Invoice(15, 15, 165), 15, classified: false);
            Assert.That((result.TotalTax, result.RoundingAmount, result.Confidence), Is.EqualTo((15m, 0m, 1d)));
        }

        /// <summary>Printed tax that fits neither reading is not explained away.</summary>
        [Test]
        public void ATaxThatFitsNeitherIsNotBalanced([Values("TaxExclusive", "TaxInclusive")] string strategy, [Values] bool classified)
        {
            var result = Run(strategy, Invoice(15, 11, 146), 0, classified);
            Assert.That(result.RoundingAmount, Is.GreaterThan(10m));
        }

        /// <summary>"You saved $10" in the summary is the line's own discount again, not a second one.</summary>
        [Test]
        public void TheSumOfTheLineDiscountsCountsOnce([Values] bool classified)
        {
            var extracted = Invoice(10, 14, 154);
            var line = extracted.LineItems[0];
            (line.Discount, line.DiscountText, line.DiscountIsPercentage, line.LineTotal, line.PrintedLineTotal) = (10, "10%", true, 90, 90);
            var result = Run("TaxExclusive", extracted, 0, classified);

            Assert.That((result.TotalTax, result.SubTotal, result.RoundingAmount, result.Confidence), Is.EqualTo((14m, (decimal?)140m, 0m, 1d)));
        }

        /// <summary>A credit note in negative figures, with its discount printed either way.</summary>
        [Test]
        public void OnANegativeCreditNote([Values(15, -15)] int discount, [Values] bool classified)
        {
            var extracted = Invoice(discount, -13.5m, -148.5m);
            extracted.DocType = "CREDIT_NOTE";
            extracted.SubTotal = -150;
            foreach (var line in extracted.LineItems) (line.Quantity, line.LineTotal, line.PrintedLineTotal) = (-line.Quantity, -line.LineTotal, -line.LineTotal);
            var result = Run("TaxExclusive", extracted, 0, classified);

            Assert.That((result.TotalTax, result.TotalAmount, result.RoundingAmount, result.Confidence), Is.EqualTo((13.5m, 148.5m, 0m, 1d)));
        }

        /// <summary>Extraction marks the lines as taxed only when the discount came off before the tax; processing settles the others.</summary>
        [TestCase(13.5, true)]
        [TestCase(15, null)]
        [TestCase(11, null)]
        public void LinesMarkedByExtraction(double tax, bool? taxed)
        {
            var extracted = Invoice(15, (decimal)tax, 135 + (decimal)tax);
            extracted.ClassifyLines();
            Assert.That(extracted.LineItems.Select(l => l.HasTax), Is.All.EqualTo(taxed));
        }

        private static decimal Cents(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

        private static Invoice Run(string strategy, ExtractedInvoice extracted, int freight, bool classified)
        {
            if (classified)
            {
                // Freight whose tax is known, as extraction needs it.
                (extracted.FreightTaxExclusive, extracted.FreightTaxInclusive) = (freight, freight * 1.1);
                extracted.ClassifyLines();
            }
            var invoice = extracted.ToInvoice();
            invoice.CountryCode = "AUS";
            invoice.Freight = freight;

            var attempts = new List<CoreProcessorAttempt>();
            InvoiceProcessor.RunCoreProcessors(invoice, new List<CoreProcessor> { new() { Id = 0, KeyName = "Summary", ClassName = strategy } }, false, Guid.Empty,
                new LogHelper(), "summary.json", tryAll: true, attempts: attempts);
            return attempts.Single().Invoice!;
        }

        private static ExtractedInvoice Invoice(double discount, decimal tax, decimal total) => new()
        {
            InvoiceNumber = "SUMMARY-2",
            InvoiceDate = new DateOnly(2026, 4, 18),
            SubTotal = 150,
            TotalDiscount = discount,
            TotalTax = (double)tax,
            TotalAmount = (double)total,
            LineItems = new List<ExtractedLineItem> { Line("A", 10, 10), Line("B", 2, 25) },
        };

        private static ExtractedLineItem Line(string code, double quantity, double price) => new()
        {
            ProductCode = code, Description = "Item " + code, Quantity = quantity, UnitPriceTaxExclusive = price, LineTotal = quantity * price, PrintedLineTotal = quantity * price,
        };
    }
}
