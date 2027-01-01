using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Pipeline;

namespace DocumentExtraction.Tests
{
    /// <summary>Where calculating in decimal differs from double: exact cents, and no infinity or NaN to fall back on.</summary>
    [TestFixture]
    public sealed class DecimalCalculationTests
    {
        [Test]
        public void TruncatingKeepsAnExactResult()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BaseLogicClass.GetRounding(100m * 1.15m, 3), Is.EqualTo(115m));
                // 100 / 1.15 does not end, and comes back as 99.999...
                Assert.That(BaseLogicClass.GetRounding(100m / 1.15m * 1.15m, 2), Is.EqualTo(100m));
                Assert.That(BaseLogicClass.GetRounding(99.999m, 2), Is.EqualTo(99.99m), "still truncates");
                Assert.That(BaseLogicClass.GetRounding(1.005m, 2, MidpointRounding.AwayFromZero), Is.EqualTo(1.01m));
            });
        }

        [TestCase(0.1, 0.1)]
        [TestCase(double.NaN, 0)]
        [TestCase(double.PositiveInfinity, 0)]
        [TestCase(1e30, 0)]
        [TestCase(-1e30, 0)]
        public void AFigureNoInvoiceCanHoldIsNotRead(double read, double expected) =>
            Assert.That(Money.FromDouble(read), Is.EqualTo((decimal)expected));

        /// <summary>Dividing by what is left after a 100% discount: the other lines still balance.</summary>
        [TestCase(0, null)]
        [TestCase(100, """{"IsDiscountPercentage":"true","AddDiscountToUnitPrice":"true"}""")]
        public void AFullDiscount(double lineTotal, string? parameters)
        {
            var free = Line("A", 10, 10, lineTotal);
            free.Discount = 100;
            free.DiscountText = "100%";
            var invoice = Run(Invoice(50, 5, 55, free, Line("B", 2, 25, 50)), parameters);

            Assert.Multiple(() =>
            {
                Assert.That(invoice.ProcessStatus, Is.EqualTo(Domain.Entities.Invoice.ProcessStatusType.Processed));
                Assert.That(invoice.TotalAmount, Is.EqualTo(55m));
                Assert.That(invoice.TotalTax, Is.EqualTo(5m));
            });
        }

        [Test]
        public void AnInvoiceDiscountOnGoodsThatCancelOut()
        {
            var extracted = Invoice(0, 0, 0, Line("A", 10, 10, 100), Line("B", -10, 10, -100));
            extracted.TotalDiscount = 10;
            Assert.That(Run(extracted).ProcessStatus, Is.EqualTo(Domain.Entities.Invoice.ProcessStatusType.RoundingError));
        }

        /// <summary>A garbled figure is never fully trusted, and never stops the run.</summary>
        [TestCase(1e30, 10, 100, 165)]
        [TestCase(10, 1e30, 100, 165)]
        [TestCase(10, 10, 1e30, 165)]
        [TestCase(9e12, 9e12, 9e12, 165)]
        [TestCase(10, 10, 100, 1e30)]
        [TestCase(10, 10, 100, double.NaN)]
        [TestCase(1e30, 1e30, 1e30, 1e30)]
        public void GarbledFiguresGoToReview(double quantity, double price, double lineTotal, double total)
        {
            var invoice = Run(Invoice(150, 15, total, Line("A", quantity, price, lineTotal), Line("B", 2, 25, 50)));
            Assert.That(invoice.Confidence, Is.LessThan(1));
        }

        private static Invoice Run(ExtractedInvoice extracted, string? parameters = null)
        {
            var invoice = extracted.ToInvoice();
            invoice.CountryCode = "AUS";
            return InvoiceProcessor.RunCoreProcessors(invoice, InvoiceProcessor.AutoProcessors(), false, Guid.Empty, new LogHelper(), "decimal.json",
                requestParameters: parameters, tryAll: true).Invoice;
        }

        private static ExtractedInvoice Invoice(double subTotal, double tax, double total, params ExtractedLineItem[] lines) => new()
        {
            InvoiceNumber = "DECIMAL-1",
            InvoiceDate = new DateOnly(2026, 4, 18),
            SubTotal = subTotal,
            TotalTax = tax,
            TotalAmount = total,
            LineItems = lines.ToList(),
        };

        private static ExtractedLineItem Line(string code, double quantity, double unitPrice, double lineTotal) => new()
        {
            ProductCode = code,
            Description = "Item " + code,
            Quantity = quantity,
            UnitPriceTaxExclusive = unitPrice,
            LineTotal = lineTotal,
            PrintedLineTotal = lineTotal,
            HasTax = true,
        };
    }
}