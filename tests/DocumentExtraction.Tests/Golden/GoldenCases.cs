using DocumentExtraction.Domain.DataTransfer;

namespace DocumentExtraction.Tests.Golden
{
    /// <summary>One synthetic invoice, as extraction would hand it to reconciliation.</summary>
    /// <param name="Name">Also the snapshot's file name.</param>
    /// <param name="Country">Processing country code, as stored on the invoice.</param>
    /// <param name="KnownDefect">
    /// The finding (implementation_plan_final.md, section 2) this snapshot is wrong because of. Fixing that finding is
    /// expected to change the snapshot; a change to any case without one is a regression until shown otherwise.
    /// </param>
    public sealed record GoldenCase(string Name, string Country, ExtractedInvoice Invoice, string? KnownDefect = null)
    {
        public override string ToString() => Name;
    }

    public static class GoldenCases
    {
        public static IEnumerable<GoldenCase> All()
        {
            // The two plain bases.
            yield return new("au-tax-exclusive", "AUS", Invoice(150, 15, 165, Line("A", 10, 10, 100, true), Line("B", 2, 25, 50, true)));
            yield return new("au-tax-inclusive", "AUS", Inclusive(Invoice(150, 15, 165, Line("A", 10, 11, 110, true), Line("B", 2, 27.5, 55, true))));

            // Tax flags: mixed, none, and tax printed only in the summary.
            yield return new("au-mixed-gst-free", "AUS", Invoice(150, 10, 160, Line("A", 10, 10, 100, true), Line("B", 2, 25, 50, false)));
            yield return new("au-all-gst-free", "AUS", Invoice(150, 0, 150, Line("A", 10, 10, 100, false), Line("B", 2, 25, 50, false)));
            yield return new("au-tax-in-summary-only", "AUS", Invoice(150, 15, 165, Line("A", 10, 10, 100, null), Line("B", 2, 25, 50, null)));

            // A misread or missing column: what the CalculateQuantity / CalculateUnitPrice strategies are for.
            yield return new("au-exclusive-missing-quantity", "AUS", Invoice(150, 15, 165, Line("A", 0, 10, 100, true), Line("B", 0, 25, 50, true)));
            yield return new("au-exclusive-missing-unit-price", "AUS", Invoice(150, 15, 165, Line("A", 10, 0, 100, true), Line("B", 2, 0, 50, true)));
            yield return new("au-inclusive-missing-quantity", "AUS", Inclusive(Invoice(150, 15, 165, Line("A", 0, 11, 110, true), Line("B", 0, 27.5, 55, true))));
            // Quantity 5 read where the page says 10. TaxExclusiveCalculateQuantity runs first and balances with 9.09 units;
            // the printed basis is what tells that TaxInclusiveCalculateQuantity's 10 is right.
            yield return new("au-inclusive-misread-quantity", "AUS", Inclusive(Invoice(100, 10, 110, Line("A", 5, 11, 110, true))));
            yield return new("au-inclusive-misread-quantity-high-price", "AUS", Inclusive(Invoice(100000, 10000, 110000, Line("A", 5, 11000, 110000, true))));
            yield return new("au-inclusive-missing-unit-price", "AUS", Inclusive(Invoice(150, 15, 165, Line("A", 10, 0, 110, true), Line("B", 2, 0, 55, true))));

            // Discounts, freight, WET.
            yield return new("au-line-discount-percent", "AUS", Invoice(140, 14, 154, Discounted(Line("A", 10, 10, 90, true), 10, "10%"), Line("B", 2, 25, 50, true)));
            var invoiceDiscount = Invoice(140, 14, 154, Line("A", 10, 10, 100, true), Line("B", 2, 25, 50, true));
            invoiceDiscount.TotalDiscount = 10;
            yield return new("au-invoice-discount", "AUS", invoiceDiscount);
            // The same without a tax column: the discount came off before the tax, then after it.
            var openDiscount = Invoice(140, 14, 154, Line("A", 10, 10, 100, null), Line("B", 2, 25, 50, null));
            openDiscount.TotalDiscount = 10;
            yield return new("au-invoice-discount-tax-in-summary", "AUS", openDiscount);
            var discountAfterTax = Invoice(150, 15, 155, Line("A", 10, 10, 100, null), Line("B", 2, 25, 50, null));
            discountAfterTax.TotalDiscount = 10;
            yield return new("au-invoice-discount-after-tax", "AUS", discountAfterTax);
            var freight = Invoice(150, 16, 176, Line("A", 10, 10, 100, true), Line("B", 2, 25, 50, true));
            freight.FreightTaxExclusive = 10;
            freight.FreightTaxInclusive = 11;
            yield return new("au-freight", "AUS", freight);
            var wet = Line("Wine", 10, 10, 100, true);
            wet.HasSpecialTax = true;
            wet.SpecialTaxAmount = 29;
            wet.SpecialTaxInPrice = false;
            yield return new("au-wet-added", "AUS", Invoice(129, 12.9, 141.9, wet));

            // Rounding: half-cent results, which a move from double to decimal can shift.
            yield return new("au-cent-rounding", "AUS", Invoice(46.17, 4.62, 50.79,
                Line("A", 3, 3.333, 10, true), Line("B", 7, 1.115, 7.81, true), Line("C", 1.5, 18.905, 28.36, true)));

            // Printed figures that do not agree.
            yield return new("au-wrong-printed-total", "AUS", Invoice(150, 15, 265, Line("A", 10, 10, 100, true), Line("B", 2, 25, 50, true)));
            yield return new("au-wrong-printed-tax", "AUS", Invoice(150, 40, 165, Line("A", 10, 10, 100, true), Line("B", 2, 25, 50, true)));
            yield return new("au-no-lines", "AUS", Invoice(150, 15, 165));

            // Credit notes, printed either way. A negative one is restated in positives, except its subtotal.
            yield return new("au-credit-note-negative", "AUS", CreditNote(Invoice(-150, -15, -165, Line("A", -10, 10, -100, true), Line("B", -2, 25, -50, true))));
            yield return new("au-credit-note-negative-price", "AUS", CreditNote(Invoice(-150, -15, -165, Line("A", 10, -10, -100, true), Line("B", 2, -25, -50, true))));
            yield return new("au-credit-note-negative-inclusive", "AUS", CreditNote(Inclusive(Invoice(-150, -15, -165, Line("A", -10, 11, -110, true), Line("B", -2, 27.5, -55, true)))));
            var creditDiscount = CreditNote(Invoice(-140, -14, -154, Line("A", -10, 10, -100, true), Line("B", -2, 25, -50, true)));
            creditDiscount.TotalDiscount = 10;
            yield return new("au-credit-note-negative-discount", "AUS", creditDiscount);
            yield return new("au-credit-note-positive", "AUS", CreditNote(Invoice(150, 15, 165, Line("A", 10, 10, 100, true), Line("B", 2, 25, 50, true))));

            // Other countries.
            yield return new("nz-tax-exclusive", "NZL", Invoice(1000, 150, 1150, Line("A", 10, 100, 1000, true)));
        }

        /// <summary>A one-line, tax-exclusive invoice of net 1,000 at <paramref name="ratePercent"/>: correct as printed.</summary>
        public static ExtractedInvoice OneLineAtRate(double ratePercent) =>
            Invoice(1000, 10 * ratePercent, 1000 + 10 * ratePercent, Line("A", 10, 100, 1000, ratePercent != 0));

        private static ExtractedInvoice Invoice(double subTotal, double tax, double total, params ExtractedLineItem[] lines) => new()
        {
            InvoiceNumber = "GOLDEN-1",
            InvoiceDate = new DateOnly(2026, 4, 18),
            DueDate = new DateOnly(2026, 5, 18),
            SubTotal = subTotal,
            TotalTax = tax,
            TotalAmount = total,
            LineItems = lines.ToList(),
        };

        private static ExtractedInvoice Inclusive(ExtractedInvoice invoice)
        {
            invoice.IsTaxInclusive = true;
            return invoice;
        }

        private static ExtractedInvoice CreditNote(ExtractedInvoice invoice)
        {
            invoice.DocType = "CREDIT_NOTE";
            return invoice;
        }

        private static ExtractedLineItem Line(string code, double quantity, double unitPrice, double lineTotal, bool? hasTax) => new()
        {
            ProductCode = code,
            Description = "Item " + code,
            Quantity = quantity,
            UnitPriceTaxExclusive = unitPrice,
            LineTotal = lineTotal,
            PrintedLineTotal = lineTotal,
            HasTax = hasTax,
        };

        private static ExtractedLineItem Discounted(ExtractedLineItem line, double discount, string text)
        {
            line.Discount = discount;
            line.DiscountText = text;
            line.DiscountIsPercentage = true;
            return line;
        }
    }
}
