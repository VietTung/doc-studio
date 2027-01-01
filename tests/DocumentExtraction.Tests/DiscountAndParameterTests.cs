using System.Text.Json;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Reference;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Processing;
using DocumentExtraction.Processing.Pipeline;
using static DocumentExtraction.Domain.Shared.Utilities.Library.ApplicationConstant;

namespace DocumentExtraction.Tests
{
    /// <summary>How a printed line discount is read, and the parameters a supplier can be configured with.</summary>
    [TestFixture]
    public sealed class DiscountAndParameterTests
    {
        // Line A is 10 x 10 before its discount; line B is 2 x 25.
        [TestCase(1, "1%", "Disc", 99, 1)]
        [TestCase(0.5, "0.5%", "Disc", 99.5, 0.5)]
        [TestCase(0.05, "0.05%", "Disc", 99.95, 0.05)]
        [TestCase(-5, "-5%", "Disc", 95, 5)]
        [TestCase(1, "1", "Disc %", 99, 1)]
        [TestCase(0.5, "0.5", "Disc %", 99.5, 0.5)]
        [TestCase(0.05, "0.05", "Disc %", 95, 5, TestName = "A fraction under a % header, by the line total")]
        [TestCase(0.5, "0.5", "Disc %", 50, 50, TestName = "Half off as a fraction")]
        [TestCase(0.005, "0.005", "Disc %", 99.5, 0.5, TestName = "Half a percent as a fraction")]
        [TestCase(45, "45%", "Disc", 55, 45)]
        public void APercentageMeansWhatIsPrinted(double read, string cell, string header, double lineTotal, double expected)
        {
            foreach (string strategy in new[] { "TaxExclusive", "TaxExclusiveCalculateQuantity", "TaxExclusiveCalculateUnitPrice" })
            {
                var invoice = Run(Discounted(read, cell, header, lineTotal), strategy).Invoice;
                Assert.Multiple(() =>
                {
                    Assert.That(invoice.ProcessStatus, Is.EqualTo(Invoice.ProcessStatusType.Processed), strategy);
                    Assert.That(invoice.LineItems[0].Discount, Is.EqualTo((decimal)expected), strategy);
                    Assert.That(invoice.LineItems[0].DiscountAmount, Is.EqualTo(100m - (decimal)lineTotal), strategy);
                    Assert.That(invoice.LineItems[0].Quantity, Is.EqualTo(10m), strategy);
                    Assert.That(invoice.Confidence, Is.EqualTo(1), strategy);
                });
            }
        }

        [TestCase(0.05, "0.05", "Disc", "95.00", 5, true)]
        [TestCase(0.05, "0.05", "Disc %", "95.00", 5, true)]
        [TestCase(0.05, "0.05", "Disc", null, 5, true, TestName = "No sign and no line total: a fraction")]
        [TestCase(0.5, "0.5", "Disc %", null, 0.5, true, TestName = "A % header and no line total: as printed")]
        [TestCase(0.5, "0.5%", "Disc", "99.50", 0.5, true)]
        [TestCase(0.5, "$0.50", "Disc", null, 0.5, false)]
        [TestCase(5, "5", "Disc", "95.00", 5, true)]
        public void ExtractionSettlesABareFraction(double read, string cell, string header, string? lineTotal, double expected, bool isPercentage)
        {
            var line = new ExtractedLineItem { Quantity = 10, UnitPriceTaxExclusive = 10, Discount = read, DiscountText = cell, DiscountKeyword = header, LineTotalText = lineTotal };
            line.ReadDiscountKind();
            Assert.Multiple(() =>
            {
                Assert.That(line.Discount, Is.EqualTo(expected).Within(1e-9));
                Assert.That(line.DiscountIsPercentage, Is.EqualTo(isPercentage));
            });
        }

        /// <summary>The studio offers these defaults, so each must be readable and applicable.</summary>
        [Test]
        public void EveryParameterAcceptsItsOwnDefault()
        {
            foreach (string strategy in LogicClassResolver.AvailableCoreClasses)
            {
                var logic = (BaseLogicClass)LogicClassResolver.CreateInstance(strategy)!;
                foreach (string name in logic.AcceptedParameter()!.Keys)
                {
                    string value = AdditionalParameterCatalog.ComposeDefaultValue(AdditionalParameterCatalog.Get(name)!)!;
                    var invoice = Lines(("A", 10, 10, 100)).ToInvoice();
                    invoice.CountryCode = "AUS";
                    logic.HandleAdditionalParam(new() { [name] = value }, invoice, out var left);
                    Assert.That(left.Keys.Where(k => k.StartsWith("[ERR]")), Is.Empty, $"{strategy}, {name} = {value}");
                }
            }
        }

        [Test]
        public void DefaultQuantityFillsOnlyWhatWasNotRead(
            [Values("TaxExclusive", "TaxExclusiveCalculateUnitPrice")] string strategy, [Values("2", "2.5")] string quantity)
        {
            decimal q = decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture);
            var extracted = Lines(("A", 0, 10, 10 * (double)q), ("B", 2, 25, 50));
            var lines = Run(extracted, strategy, Parameters(("DefaultQuantity", quantity))).Invoice.LineItems;
            Assert.Multiple(() =>
            {
                Assert.That(lines.Select(l => l.Quantity), Is.EqualTo(new[] { q, 2m }));
                Assert.That(lines[0].UnitPriceTaxExclusive, Is.EqualTo(10m));
            });
        }

        [Test]
        public void AQuantityPrintedAsZeroStaysZero()
        {
            var invoice = Lines(("A", 0, 10, 100)).ToInvoice();
            invoice.LineItems[0].SectionQuantity.OriginalString = "0";
            new Probe().HandleAdditionalParam(new() { ["DefaultQuantity"] = "2" }, invoice, out _);
            Assert.That(invoice.LineItems[0].Quantity, Is.Zero);
        }

        /// <summary>10 x 10 and 2 x 25 less 10%, with the discount printed only in a note.</summary>
        [Test]
        public void ADiscountForEveryLine()
        {
            var invoice = Run(Lines(("A", 10, 10, 90), ("B", 2, 25, 45)), "TaxExclusive", Parameters(("ApplyDiscountToAllItems", "10"))).Invoice;
            Assert.Multiple(() =>
            {
                Assert.That(invoice.LineItems.Select(l => l.Discount), Is.All.EqualTo(10m));
                Assert.That(invoice.TotalDiscount, Is.EqualTo(15m));
                Assert.That(invoice.RoundingAmount, Is.Zero);
            });
        }

        [TestCase("Exclusive", FEE_TAX_TYPE.EXCLUSIVE)]
        [TestCase("3", FEE_TAX_TYPE.INCLUSIVE)]
        public void TaxTypesAreReadByNameOrNumberIntoTheirOwnField(string value, FEE_TAX_TYPE expected)
        {
            var invoice = new Invoice();
            new Probe().HandleAdditionalParam(new() { ["AdditionalFeeTaxType"] = value }, invoice, out _);
            Assert.That((invoice.AdditionalFeeTaxType, invoice.FreightTaxType), Is.EqualTo(((byte)expected, (byte)FEE_TAX_TYPE.UNDEFINED)));
            new Probe().HandleAdditionalParam(new() { ["FreightTaxType"] = value }, invoice, out _);
            Assert.That(invoice.FreightTaxType, Is.EqualTo((byte)expected));
        }

        /// <summary>A bad value is named in the log; the supplier's other parameters still apply, in every strategy.</summary>
        [Test]
        public void ABadParameterDoesNotStopTheOthers()
        {
            // The NoSubtotal strategies are stubs: they have no Execute of their own and read no parameters.
            var strategies = LogicClassResolver.AvailableCoreClasses
                .Where(s => LogicClassResolver.CreateInstance(s)!.GetType().GetMethod("Execute")!.DeclaringType != typeof(BaseLogicClass)).ToList();
            Assert.That(strategies, Has.Count.EqualTo(LogicClassResolver.AvailableCoreClasses.Count() - 2));
            foreach (string strategy in strategies)
            {
                var (invoice, log) = Run(Lines(("A", 10, 10, 100)), strategy, Parameters(("DefaultQuantity", "two"), ("QuantityDecimal", "1")));
                Assert.Multiple(() =>
                {
                    Assert.That(log, Does.Contain("Parameter DefaultQuantity was not applied"), strategy);
                    Assert.That(invoice.DecimalPointQuantity, Is.EqualTo(1), strategy);
                });
            }
        }

        /// <summary>The discount of the lines carrying a mark; the name templates used before "DiscountSymbol" is still read.</summary>
        [TestCase("""{"DiscountIndicator":{"DiscountSymbol":"#","DefaultDiscountPerItem":10}}""", 10)]
        [TestCase("""{"DiscountIndicator":{"DiscountSymbol":"#","DefaultDiscountPerItem":2.5}}""", 2.5)]
        [TestCase("""{"DiscountIndicator":"{\"DiscountSymbol\":\"#\",\"DefaultDiscountPerItem\":\"2.5\"}"}""", 2.5)]
        [TestCase("""{"DiscountIndicator":{"DiscountIndicator":"#","DefaultDiscountPerItem":10}}""", 10)]
        public void ADiscountForTheMarkedLines(string parameters, double percentage)
        {
            var extracted = Lines(("A", 10, 20, 200 - 2 * percentage), ("B", 2, 25, 50));
            extracted.LineItems[0].TaxText = "#";
            var invoice = Run(extracted, "TaxExclusive", parameters).Invoice;
            Assert.Multiple(() =>
            {
                Assert.That(invoice.LineItems.Select(l => l.Discount), Is.EqualTo(new[] { (decimal)percentage, 0m }));
                Assert.That(invoice.TotalDiscount, Is.EqualTo(2 * (decimal)percentage));
                Assert.That(invoice.RoundingAmount, Is.Zero);
            });
        }

        [Test]
        public void AMarkWithoutADiscountKeepsThePrintedOne()
        {
            var extracted = Discounted(5, "5%", "Disc", 95);
            extracted.LineItems[0].TaxText = "#";
            var line = Run(extracted, "TaxExclusive", """{"DiscountIndicator":{"DiscountSymbol":"#","DefaultDiscountPerItem":0}}""").Invoice.LineItems[0];
            Assert.That((line.Discount, line.DiscountAmount), Is.EqualTo((5m, 5m)));
        }

        /// <summary>FALSE is the same as leaving the flag out. Lines that every flag would change: no quantity, price, tax or total.</summary>
        [Test]
        public void AFlagSetToFalseDoesNothing()
        {
            var flags = new Probe().AcceptedParameter()!.Where(p => p.Value == DATATYPE.BOOL).Select(p => p.Key).ToList();
            var changedByTrue = new List<string>();
            foreach (string flag in flags)
            {
                string Apply(string? value)
                {
                    var extracted = Lines(("A", 10, 20, 190), ("B", 0, 0, 55), ("C", 1, 10, 0), ("D", 3, 10, 30), ("FUEL LEVY", 1, 10, 10));
                    extracted.TotalDiscount = 10;
                    var invoice = extracted.ToInvoice();
                    invoice.CountryCode = "AUS";
                    foreach (var line in invoice.LineItems) line.HasTax = null;
                    (invoice.LineItems[0].Discount, invoice.LineItems[0].AdditionalFees, invoice.LineItems[1].Tax) = (5, 10, 5);
                    invoice.LineItems[3].HasSpecialTax = true;
                    if (value != null) new Probe().HandleAdditionalParam(new() { [flag] = value }, invoice, out _);
                    return JsonSerializer.Serialize(new { invoice.LineItems, invoice.Freight, invoice.ApplyTaxToFreight, invoice.IsDiscountInUnitPrice, invoice.IsDiscountPercentage });
                }
                string without = Apply(null);
                Assert.That(Apply("FALSE"), Is.EqualTo(without), flag);
                if (Apply("TRUE") != without) changedByTrue.Add(flag);
            }
            // These only set a field that the comparison leaves out.
            Assert.That(flags.Except(changedByTrue), Is.EquivalentTo(new[] { "IsDiscountIncludeAdditionalFee", "IsLineTotalTaxExclusive",
                "ApplyTaxToAdditionalFees", "IsLineItemUnitPriceTaxInclusive", "IsLineItemUnitPriceSpecialTaxInclusive" }));
        }

        /// <summary>10 x 20 less 5% is 190, whichever parameters say so and in any order.</summary>
        [TestCase(20, 5, "5", false, """{"IsDiscountPercentage":"TRUE"}""")]
        [TestCase(20, 0.05, "0.05", false, """{"IsDiscountPercentage":"TRUE"}""")]
        [TestCase(20, 5, "5%", true, """{"IsDiscountPercentage":"FALSE"}""", TestName = "A printed % stays one")]
        [TestCase(20, 5, "5%", true, """{"IsDiscountInUnitPrice":"TRUE"}""")]
        [TestCase(20, 1, "$1.00", false, """{"IsDiscountInUnitPrice":"TRUE"}""", TestName = "An amount off each unit")]
        [TestCase(19, 5, "5", false, """{"IsDiscountPercentage":"TRUE","AddDiscountToUnitPrice":"TRUE"}""")]
        [TestCase(19, 5, "5", false, """{"AddDiscountToUnitPrice":"TRUE","IsDiscountPercentage":"TRUE"}""")]
        [TestCase(19, 5, "5%", true, """{"AddDiscountToUnitPrice":"TRUE"}""")]
        [TestCase(19, 1, "$1.00", false, """{"AddDiscountToUnitPrice":"TRUE"}""")]
        [TestCase(20, 19, "19.00", false, """{"LineItemDiscountAsFinalUnitPrice":"TRUE"}""")]
        [TestCase(20, 19, "19.00", true, """{"LineItemDiscountAsFinalUnitPrice":"TRUE"}""", TestName = "A final price taken for a percentage")]
        public void ALineDiscountByParameter(double price, double read, string cell, bool isPercentage, string parameters)
        {
            foreach (string strategy in new[] { "TaxExclusive", "TaxExclusiveCalculateQuantity" })
            {
                var extracted = Lines(("A", 10, price, 190), ("B", 2, 25, 50));
                var line = extracted.LineItems[0];
                (line.Discount, line.DiscountText, line.DiscountKeyword, line.DiscountIsPercentage) = (read, cell, "Disc", isPercentage);
                var invoice = Run(extracted, strategy, parameters).Invoice;
                Assert.Multiple(() =>
                {
                    Assert.That(invoice.LineItems[0].Discount, Is.EqualTo(5m), strategy);
                    Assert.That(invoice.LineItems[0].DiscountAmount, Is.EqualTo(10m), strategy);
                    Assert.That(invoice.LineItems[0].UnitPriceTaxExclusive, Is.EqualTo(20m), strategy);
                    Assert.That(invoice.RoundingAmount, Is.Zero, strategy);
                });
            }
        }

        /// <summary>10 x 20 less 5% or $10, and 2 x 25, in automatic mode: a figure missing from either line is worked out.</summary>
        [Test]
        public void ADiscountNextToAMissingFigure([Values("5%", "$10.00", "10.00")] string cell,
            [Values("nothing", "quantity A", "price A", "quantity B", "price B")] string missing, [Values] bool taxInclusive, [Values] bool creditNote)
        {
            var extracted = Lines(("A", missing == "quantity A" ? 0 : 10, missing == "price A" ? 0 : 20, 190), ("B", missing == "quantity B" ? 0 : 2, missing == "price B" ? 0 : 25, 50));
            if (taxInclusive) (extracted.SubTotal, extracted.TotalTax, extracted.TotalAmount) = (218.18, 21.82, 240);
            var line = extracted.LineItems[0];
            (line.Discount, line.DiscountText, line.DiscountKeyword, line.LineTotalText) = (cell == "5%" ? 5 : 10, cell, "Disc", "190.00");
            line.ReadDiscountKind();
            var input = extracted.ToInvoice();
            input.CountryCode = "AUS";
            if (creditNote) input.DocType = DocumentType.Type.CreditNote;

            var invoice = InvoiceProcessor.RunCoreProcessors(input, InvoiceProcessor.AutoProcessors(), true, Guid.Empty, new LogHelper(), "discount.json", tryAll: true).Invoice;

            if (cell == "10.00" && missing.EndsWith('A'))
            {
                // Nothing on the page tells it from 10%: read as that, and never fully trusted.
                Assert.That(line.DiscountIsPercentage, Is.True);
                Assert.That(invoice.Confidence, Is.LessThan(1));
                return;
            }
            Assert.Multiple(() =>
            {
                Assert.That(line.DiscountIsPercentage, Is.EqualTo(cell == "5%"));
                Assert.That(invoice.LineItems.Select(l => l.Quantity), Is.EqualTo(new[] { 10m, 2m }));
                Assert.That(invoice.LineItems.Select(l => taxInclusive ? l.UnitPriceTaxInclusive : l.UnitPriceTaxExclusive), Is.EqualTo(new[] { 20m, 25m }));
                Assert.That(invoice.LineItems.Select(l => l.DiscountAmount), Is.EqualTo(new[] { 10m, 0m }));
                Assert.That(invoice.RoundingAmount, Is.Zero);
                Assert.That(invoice.Confidence, Is.EqualTo(1));
            });
        }

        [TestCase(76, 40, 0, null, "Disc", 1.9, TestName = "No discount: as before")]
        [TestCase(76, 40, 5, "5%", "Disc", 2)]
        [TestCase(-76, 40, 5, "5%", "Disc", -2, TestName = "A credited line")]
        [TestCase(76, 40, 0.05, "0.05", "Disc %", 2)]
        [TestCase(76, 40, 4, "$4.00", "Disc", 2)]
        [TestCase(76, 40, 4, "4.00", "Disc", 2)]
        [TestCase(76, 38, 5, "5%", "Disc", 2, TestName = "Already in the price")]
        [TestCase(90, 10, 10, "10%", "Disc", 10, TestName = "Whole either way: the printed % is taken off")]
        [TestCase(90, 10, 10, "10.00", "Disc", 10, TestName = "Every discount reading gives 10")]
        [TestCase(57, 40, 5, "5%", "Disc", 1.5, TestName = "Sold by weight")]
        [TestCase(6.33, 3.33, 5, "5%", "Disc", 2, TestName = "A total rounded to the cent")]
        [TestCase(180, 10, 10, "10.00", "Disc", null, TestName = "20 less 10% or 19 less $10")]
        [TestCase(53.7, 40, 5, "5.00", "Disc", null, TestName = "No reading is whole")]
        [TestCase(40, 40, 100, "100%", "Disc", 1, TestName = "All off, yet a total is printed")]
        public void AQuantityThatIsNotPrinted(double total, double price, double discount, string? cell, string header, double? expected)
        {
            double? quantity = Pdf.Template.MissingQuantity.Solve(total, price, discount, cell, header);
            Assert.That(quantity, expected is { } value ? Is.EqualTo(value).Within(1e-9) : Is.Null);
        }

        /// <summary>The figures of a line agree with its discount as an amount, whatever the sign of the line.</summary>
        [TestCase(10, 190, false)]
        [TestCase(-10, -190, false)]
        [TestCase(10, 180, true)]
        public void AnAmountIsTakenOffTheLine(int quantity, int lineTotal, bool mismatch)
        {
            var line = new LineItem { Quantity = quantity, UnitPrice = 20, LineTotal = lineTotal, Discount = 10 };
            new Probe().lineItemHasTax(line, out _, out bool found);
            Assert.That(found, Is.EqualTo(mismatch));
        }

        /// <summary>IsDiscountPercentage is about the lines: $15 off in the summary stays $15.</summary>
        [Test]
        public void ASummaryDiscountIsAnAmount()
        {
            var extracted = Lines(("A", 10, 20, 200), ("B", 2, 25, 50));
            (extracted.SubTotal, extracted.TotalDiscount, extracted.TotalTax, extracted.TotalAmount) = (235, 15, 23.5, 258.5);
            var invoice = Run(extracted, "TaxExclusive", Parameters(("IsDiscountPercentage", "TRUE"))).Invoice;
            Assert.That((invoice.TotalDiscount, invoice.TotalTax, invoice.RoundingAmount, invoice.Confidence), Is.EqualTo((15m, 23.5m, 0m, 1d)));
        }

        private sealed class Probe : BaseLogicClass { }

        private static string Parameters(params (string Name, string Value)[] parameters) =>
            JsonSerializer.Serialize(parameters.ToDictionary(p => p.Name, p => p.Value));

        private static (Invoice Invoice, string Log) Run(ExtractedInvoice extracted, string strategy, string? parameters = null)
        {
            var invoice = extracted.ToInvoice();
            invoice.CountryCode = "AUS";
            var log = new LogHelper();
            var result = InvoiceProcessor.RunCoreProcessors(invoice, new List<CoreProcessor> { new() { Id = 0, KeyName = "Test", ClassName = strategy } },
                false, Guid.Empty, log, "parameters.json", requestParameters: parameters, tryAll: true);
            return (result.Invoice, log.ToString());
        }

        private static ExtractedInvoice Discounted(double read, string cell, string header, double lineTotal)
        {
            var invoice = Lines(("A", 10, 10, lineTotal), ("B", 2, 25, 50));
            var line = invoice.LineItems[0];
            (line.Discount, line.DiscountText, line.DiscountKeyword) = (read, cell, header);
            return invoice;
        }

        /// <summary>A tax-exclusive invoice at 10% of the given code, quantity, price and line total.</summary>
        private static ExtractedInvoice Lines(params (string Code, double Quantity, double Price, double Total)[] lines)
        {
            double net = lines.Sum(l => l.Total);
            return new()
            {
                InvoiceNumber = "PARAM-1",
                InvoiceDate = new DateOnly(2026, 4, 18),
                SubTotal = net,
                TotalTax = Math.Round(net * 0.1, 2, MidpointRounding.AwayFromZero),
                TotalAmount = Math.Round(net * 1.1, 2, MidpointRounding.AwayFromZero),
                LineItems = lines.Select(l => new ExtractedLineItem
                {
                    ProductCode = l.Code, Description = "Item " + l.Code, Quantity = l.Quantity, UnitPriceTaxExclusive = l.Price,
                    LineTotal = l.Total, PrintedLineTotal = l.Total, HasTax = true,
                }).ToList(),
            };
        }
    }
}