using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Pipeline;
using static DocumentExtraction.Domain.Shared.Utilities.Library.ApplicationConstant;

namespace DocumentExtraction.Tests
{
    /// <summary>Freight in the summary: its tax is counted once, and read as the printed tax says. The lines are 10 x 10 and 2 x 25, net.</summary>
    [TestFixture]
    public sealed class FreightTaxTests
    {
        private const string TaxFreight = """{"ApplyTaxToFreight":"true"}""";
        private static readonly string[] Strategies = { "TaxExclusive", "TaxExclusiveCalculateQuantity", "TaxExclusiveCalculateUnitPrice" };

        /// <param name="linesTaxed">Null: nothing on the lines tells, so the tax is found from the summary.</param>
        private static IEnumerable<TestCaseData> Cases()
        {
            foreach (string strategy in Strategies)
            {
                TestCaseData Case(string name, bool? linesTaxed, double freight, double tax, double total, double net, double gross, string? parameters = null, int sign = 1) =>
                    new TestCaseData(strategy, linesTaxed, (decimal)freight, (decimal)tax, (decimal)total, (decimal)net, (decimal)gross, parameters, sign).SetArgDisplayNames(strategy, name);

                foreach (bool? lines in new bool?[] { null, true })
                {
                    string flags = lines == null ? "lines unknown" : "lines taxed";
                    yield return Case($"{flags}, tax on top", lines, 10, 16, 176, 10, 11);
                    yield return Case($"{flags}, tax on top, set by parameter", lines, 10, 16, 176, 10, 11, TaxFreight);
                    yield return Case($"{flags}, large freight", lines, 100, 25, 275, 100, 110);
                    yield return Case($"{flags}, small freight", lines, 0.5, 15.05, 165.55, 0.5, 0.55);
                    yield return Case($"{flags}, no tax on freight", lines, 10, 15, 175, 10, 10);
                    yield return Case($"{flags}, credit note printed negative", lines, 10, 16, 176, 10, 11, sign: -1);
                }
                yield return Case("lines taxed, tax inside the freight", true, 11, 16, 176, 10, 11);
                yield return Case("lines tax-free, tax on top", false, 10, 1, 161, 10, 11);
                yield return Case("lines tax-free, tax on top, set by parameter", false, 10, 1, 161, 10, 11, TaxFreight);
                yield return Case("nothing taxed", false, 10, 0, 160, 10, 10);
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void IsCountedOnce(string strategy, bool? linesTaxed, decimal freight, decimal tax, decimal total, decimal net, decimal gross, string? parameters, int sign)
        {
            var invoice = Extracted(linesTaxed, tax, total, sign).ToInvoice();
            invoice.CountryCode = "AUS";
            invoice.Freight = sign * freight;
            invoice.FreightTaxType = (byte)FEE_TAX_TYPE.UNDEFINED;
            var processor = new CoreProcessor { Id = 0, KeyName = "Freight", ClassName = strategy };
            var attempts = new List<CoreProcessorAttempt>();
            InvoiceProcessor.RunCoreProcessors(invoice, new List<CoreProcessor> { processor }, false, Guid.Empty, new LogHelper(), "freight.json",
                requestParameters: parameters, tryAll: true, attempts: attempts);
            var attempt = attempts.Single();
            var result = attempt.Invoice!;

            Assert.Multiple(() =>
            {
                Assert.That(result.TotalTax, Is.EqualTo(tax), "tax");
                Assert.That((result.TaxExclusiveFreight, result.TaxInclusiveFreight), Is.EqualTo((net, gross)), "freight");
                Assert.That(Math.Abs(result.SubTotal ?? 0), Is.EqualTo(150m), "subtotal"); // keeps its printed sign on a credit note
                Assert.That(result.RoundingAmount, Is.EqualTo(0m), "rounding");
                Assert.That(attempt.Succeeded, Is.True);
                Assert.That(result.Confidence, Is.EqualTo(1));
            });
        }

        private static ExtractedInvoice Extracted(bool? linesTaxed, decimal tax, decimal total, int sign) => new()
        {
            InvoiceNumber = "FREIGHT-1",
            InvoiceDate = new DateOnly(2026, 4, 18),
            DocType = sign < 0 ? "CREDIT_NOTE" : "INVOICE",
            SubTotal = sign * 150,
            TotalTax = sign * (double)tax,
            TotalAmount = sign * (double)total,
            LineItems = new List<ExtractedLineItem> { Line("A", 10, 10, linesTaxed, sign), Line("B", 2, 25, linesTaxed, sign) },
        };

        private static ExtractedLineItem Line(string code, double quantity, double price, bool? taxed, int sign) => new()
        {
            ProductCode = code,
            Description = "Item " + code,
            Quantity = sign * quantity,
            UnitPriceTaxExclusive = price,
            LineTotal = sign * quantity * price,
            PrintedLineTotal = sign * quantity * price,
            HasTax = taxed,
        };
    }
}
