using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Pipeline;

namespace DocumentExtraction.Tests
{
    /// <summary>
    /// Nothing on the lines says whether they are taxed, so the tax is found from the summary: it is the tax on the
    /// discounted lines. Line A is 10 x 10 less its discount, line B 2 x 25.
    /// </summary>
    [TestFixture]
    public sealed class SummaryTaxDiscountTests
    {
        [Test]
        public void IsTakenAfterTheLineDiscount(
            [Values("TaxExclusive", "TaxExclusiveCalculateQuantity", "TaxExclusiveCalculateUnitPrice")] string strategy,
            [ValueSource(nameof(Discounts))] (double Discount, bool Percentage, double Net) line,
            [Values(0, 10)] int freight)
        {
            decimal subTotal = (decimal)line.Net + 50, tax = Math.Round((subTotal + freight) * 0.1m, 2, MidpointRounding.AwayFromZero);
            var extracted = new ExtractedInvoice
            {
                InvoiceNumber = "SUMMARY-1",
                InvoiceDate = new DateOnly(2026, 4, 18),
                SubTotal = (double)subTotal,
                TotalTax = (double)tax,
                TotalAmount = (double)(subTotal + freight + tax),
                LineItems = new List<ExtractedLineItem> { Line("A", 10, 10, line.Net), Line("B", 2, 25, 50) },
            };
            var discounted = extracted.LineItems[0];
            discounted.Discount = line.Discount;
            discounted.DiscountText = line.Discount == 0 ? null : line.Percentage ? $"{line.Discount}%" : $"${line.Discount}";
            discounted.DiscountIsPercentage = line.Percentage;
            var invoice = extracted.ToInvoice();
            invoice.CountryCode = "AUS";
            invoice.Freight = freight;

            var attempts = new List<CoreProcessorAttempt>();
            InvoiceProcessor.RunCoreProcessors(invoice, new List<CoreProcessor> { new() { Id = 0, KeyName = "Summary", ClassName = strategy } }, false, Guid.Empty,
                new LogHelper(), "summary.json", tryAll: true, attempts: attempts);
            var result = attempts.Single().Invoice!;

            Assert.Multiple(() =>
            {
                Assert.That(result.TotalTax, Is.EqualTo(tax), "tax");
                Assert.That(result.SubTotal, Is.EqualTo(subTotal), "subtotal");
                Assert.That(result.RoundingAmount, Is.EqualTo(0m), "rounding");
                Assert.That(result.LineItems.Select(l => l.Tax), Is.EqualTo(new[] { (decimal)line.Net * 0.1m, 5m }), "tax per line");
                Assert.That(result.Confidence, Is.EqualTo(1));
            });
        }

        private static readonly (double Discount, bool Percentage, double Net)[] Discounts = { (0, true, 100), (10, true, 90), (12.5, true, 87.5), (10, false, 90) };

        private static ExtractedLineItem Line(string code, double quantity, double price, double total) => new()
        {
            ProductCode = code, Description = "Item " + code, Quantity = quantity, UnitPriceTaxExclusive = price, LineTotal = total, PrintedLineTotal = total,
        };
    }
}
