using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Processing;

namespace DocumentExtraction.Tests
{
    /// <summary>A calculated line against the figures printed on it. Every calculated line here is taxed at 10%.</summary>
    [TestFixture]
    public sealed class LineAgreementTests
    {
        private const decimal Wet = 1.29m;

        [TestCase(10, 10, 100, 10, 10, true, TestName = "Printed without tax")]
        [TestCase(10, 11, 110, 10, 10, true, TestName = "Printed with tax")]
        [TestCase(-10, 10, -100, 10, 10, true, TestName = "Credit note in negatives")]
        [TestCase(10, 10, 90, 10, 10, false, TestName = "Total misprinted")]
        [TestCase(10, 10, 90, 9, 10, false, TestName = "Quantity derived against the printed one")]
        [TestCase(10, 10, 90, 10, 9, false, TestName = "Price derived against the printed one")]
        [TestCase(0, 10, 90, 9, 10, true, TestName = "No quantity printed")]
        [TestCase(10, 0, 90, 10, 9, true, TestName = "No price printed")]
        [TestCase(10, 10, null, 10, 10, true, TestName = "No total printed")]
        [TestCase(50, 3.33, 166.67, 50, 3.333, true, TestName = "Price printed to the cent")]
        [TestCase(50, 3.33, 166.67, 50, 3.33, false, TestName = "Line total 17 cents off the printed one")]
        public void OneLine(double printedQuantity, double printedPrice, double? printedTotal, double quantity, double price, bool agrees) =>
            Assert.That(Marks(Line((decimal)quantity, (decimal)price, new PrintedLine((decimal)printedQuantity, (decimal)printedPrice, (decimal?)printedTotal, false))), Is.EqualTo(new[] { agrees }));

        /// <summary>The engine explains a low total by a discount; only a discount on the page is one.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void ADiscountCountsOnlyWhenPrinted(bool printed)
        {
            var line = Line(10, 10, new PrintedLine(10, 10, 90, printed));
            line.Discount = 10;
            Assert.That(Marks(line), Is.EqualTo(new[] { printed }));
        }

        [Test]
        public void SpecialTaxMayBeAddedBelow()
        {
            var line = Line(10, 12.9m, new PrintedLine(10, 10, 100, false));
            line.HasSpecialTax = true;
            Assert.That(Marks(line), Is.EqualTo(new[] { true }));
        }

        /// <summary>All lines are printed the same way, so a total that is off by exactly the tax is still wrong.</summary>
        [Test]
        public void ATotalOffByTheTaxIsWrong() =>
            Assert.That(Marks(Line(10, 10, new PrintedLine(10, 10, 110, false)), Line(2, 25, new PrintedLine(2, 25, 50, false)), Line(1, 30, new PrintedLine(1, 30, 30, false))),
                Is.EqualTo(new[] { false, true, true }));

        /// <summary>A line processing adds itself, such as an invoice discount, is not on the page.</summary>
        [Test]
        public void AnAddedLineContradictsNothing() => Assert.That(Marks(Line(1, -10, null)), Is.EqualTo(new[] { true }));

        private static LineItem Line(decimal quantity, decimal price, PrintedLine? printed) => new()
        {
            Quantity = quantity,
            UnitPriceTaxExclusive = price,
            UnitPriceTaxInclusive = price * 1.1m,
            LineTotalTaxExclusive = quantity * price,
            LineTotalTaxInclusive = quantity * price * 1.1m,
            Printed = printed,
        };

        private static bool[] Marks(params LineItem[] lines)
        {
            var invoice = new Invoice { LineItems = lines.ToList(), DecimalPointQuantity = 3, DecimalPointUnitPrice = 3 };
            LineAgreement.Mark(invoice, Wet);
            return invoice.LineItems.Select(l => l.IsAccurate).ToArray();
        }
    }
}
