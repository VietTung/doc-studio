using System.Text.Json.Serialization;
using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Mapping;
using TaxSubtotal = DocumentExtraction.Domain.Documents.TaxSubtotal;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Domain.DataTransfer
{
    /// <summary>
    /// An invoice as this project's own extraction read it (saved template or auto-extract, both from
    /// <c>DocumentExtraction.Pdf</c>): the shape internal extraction hands processing, in the extraction blob's
    /// <c>internal_extraction</c> property. Property namesfollow
    /// <see cref="Invoice"/> / <see cref="LineItem"/>, so <see cref="ToInvoice"/> is a copy.
    /// <para>
    /// Not <c>InvoiceCTB</c>/<c>InvoiceDetail</c>, the PDF engine's native output: those cannot carry the line-item tax
    /// flags or special tax.
    /// </para>
    /// </summary>
    public sealed class ExtractedInvoice
    {
        /// <summary>"INVOICE", "CREDIT_NOTE" or "STATEMENT". Anything else is processed as an invoice.</summary>
        public string DocType { get; set; } = "INVOICE";
        public string SupplierABN { get; set; } = string.Empty;
        public string? SupplierName { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public string? ReferenceNumber { get; set; }
        public string? OrderReferenceNumber { get; set; }
        public DateOnly InvoiceDate { get; set; }
        public DateOnly DueDate { get; set; }
        public double SubTotal { get; set; }
        public double TotalTax { get; set; }
        public double TotalAmount { get; set; }
        public double TotalDiscount { get; set; }
        public double FreightTaxExclusive { get; set; }
        public double FreightTaxInclusive { get; set; }
        public bool IsTaxInclusive { get; set; }
        /// <summary>
        /// Whether the printed unit prices already include the special tax (WET), as the page's own figures show it; null
        /// when they don't tell. Goes to <see cref="Invoice.IsLineItemUnitPriceSpecialTaxInclusive"/>, which decides whether
        /// the core processors apply the WET multiplier (a supplier parameter still overrides it). See
        /// <see cref="ClassifyLines"/>.
        /// </summary>
        public bool? IsLineItemUnitPriceSpecialTaxInclusive { get; set; }
        public int? DecimalPoint { get; set; }
        public int? DecimalPointQuantity { get; set; }
        public int? DecimalPointUnitPrice { get; set; }
        public int? DecimalPointDiscount { get; set; }
        public int? DecimalPointSubtotal { get; set; }
        public int? DecimalPointTax { get; set; }
        /// <summary>The page the invoice starts on (0-based).</summary>
        public int PageIndex { get; set; }
        public List<ExtractedLineItem> LineItems { get; set; } = new();
        /// <summary>The tax per rate as printed under the lines; null when there is none, or the country has one rate.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<TaxSubtotal>? TaxSubtotals { get; set; }

        /// <summary>
        /// Classifies every line from the relationships between its own printed figures (<see cref="ExtractedLineItem.ClassifyByFigures"/>):
        /// whether a WET line's price already includes WET or WET is added on top, and the GST of a line whose tax cell
        /// was blank. Sets <see cref="IsLineItemUnitPriceSpecialTaxInclusive"/> from the WET lines that tell (for
        /// <see cref="SpecialTaxHandover.Both"/>). Called by the producers after the cells are read.
        /// </summary>
        public void ClassifyLines(double gstRate = 0.10, double specialTaxRate = 0.29)
        {
            foreach (var line in LineItems) line.ClassifyByFigures(gstRate, specialTaxRate);
            ClassifyByHeaderTotals(gstRate, specialTaxRate);
            int inPrice = LineItems.Count(l => l.HasSpecialTax == true && l.SpecialTaxInPrice == true);
            int added = LineItems.Count(l => l.HasSpecialTax == true && l.SpecialTaxInPrice == false);
            IsLineItemUnitPriceSpecialTaxInclusive = inPrice > added ? true : added > inPrice ? false : null;
        }

        /// <summary>
        /// What the lines leave open, read from the printed header totals (the invoice total and the GST total), when the
        /// lines are all priced and nothing else is on the invoice (no total discount; known freight is taken off the totals first):
        /// <list type="bullet">
        /// <item>WET lines whose own figures don't tell: WET is added on top when total ≈ goods with WET + GST on them
        /// (or GST ≈ 10% of that), already in the price when it matches with the prices as they are, else undecided.</item>
        /// <item>No line has a tax cell (GST printed only in the header): every line is taxed when
        /// the GST total ≈ 10% of the goods (the processors' <c>ApplyTaxToAllLineItems</c> rule, with WET counted).</item>
        /// </list>
        /// With a total discount only <see cref="ClassifyDiscountedGoods"/> applies.
        /// </summary>
        private void ClassifyByHeaderTotals(double gstRate, double specialTaxRate)
        {
            if (LineItems.Count == 0 || TotalAmount <= 0) return;
            // Freight counts only when both its figures are known: without the tax on it the rest can't be told.
            if ((FreightTaxExclusive != 0 || FreightTaxInclusive != 0) && !(FreightTaxExclusive > 0 && FreightTaxInclusive >= FreightTaxExclusive)) return;
            double linesAmount = TotalAmount - FreightTaxInclusive, linesTax = TotalTax - (FreightTaxInclusive - FreightTaxExclusive);
            if (LineItems.Any(l => !(l.Quantity > 0 && l.UnitPriceTaxExclusive > 0))) return;
            static bool Near(double actual, double expected) => Math.Abs(actual - expected) <= Math.Max(0.05, 0.005 * Math.Abs(expected));
            if (TotalDiscount != 0)
            {
                ClassifyDiscountedGoods(linesTax, gstRate, Near);
                return;
            }
            // A line's net goods: its discount taken as it sits on the line (ReadDiscountKind; 2026-10-18, discounted lines
            // used to be skipped, so their summary-only GST / WET was never found).
            static double Net(ExtractedLineItem l)
            {
                double price = l.Quantity * l.UnitPriceTaxExclusive;
                if (l.Discount == 0 || l.DiscountInPrice) return price;
                return l.DiscountIsPercentage ? price * (1 - l.Discount / 100) : price - l.Discount;
            }
            double Wet(ExtractedLineItem l) => l.SpecialTaxAmount ?? specialTaxRate * Net(l);
            bool allTaxUnknown = LineItems.All(l => l.HasTax == null);

            // goods and GST with the open WET lines counted as added (true) or as already in the price (false)
            (double Goods, double Gst) Sum(bool openAdded, bool everyLineTaxed)
            {
                double goods = 0, gst = 0;
                foreach (var l in LineItems)
                {
                    bool added = l.HasSpecialTax == true && (l.SpecialTaxInPrice == false || (l.SpecialTaxInPrice == null && openAdded));
                    double g = Net(l) + (added ? Wet(l) : 0);
                    goods += g;
                    if (l.HasTax == true || (l.HasTax == null && everyLineTaxed)) gst += gstRate * g;
                }
                return (goods, gst);
            }
            bool Fits((double Goods, double Gst) s) => Near(linesAmount, s.Goods + s.Gst) || (linesTax > 0 && s.Gst > 0 && Near(linesTax, s.Gst));

            if (LineItems.Any(l => l.HasSpecialTax == true && l.SpecialTaxInPrice == null))
            {
                bool added = Fits(Sum(true, allTaxUnknown)), inPrice = Fits(Sum(false, allTaxUnknown));
                if (added != inPrice)
                    foreach (var l in LineItems.Where(l => l.HasSpecialTax == true && l.SpecialTaxInPrice == null)) l.SpecialTaxInPrice = !added;
            }

            // WET printed only in the summary (no line says anything about it): every line carries WET, added on top, when
            // the total is the net with WET and GST and not the net with GST alone (for example 620.63 x 1.29 x 1.1
            // = 880.67). A mixed invoice (wine beside a fee line) fits neither and is left alone.
            if (LineItems.All(l => l.HasSpecialTax == null) && LineItems.All(l => l.HasTax != false))
            {
                double net = LineItems.Sum(Net);
                bool allWet = Near(linesAmount, net * (1 + specialTaxRate) * (1 + gstRate));
                bool noWet = Near(linesAmount, net * (1 + gstRate)) || Near(linesAmount, net);
                if (allWet && !noWet)
                    foreach (var l in LineItems) { l.HasSpecialTax = true; l.SpecialTaxInPrice = false; l.HasTax ??= true; }
            }

            if (allTaxUnknown && linesTax > 0 && LineItems.All(l => l.HasTax == null))
            {
                var taxed = Sum(false, true);
                if (Near(linesTax, taxed.Gst)) foreach (var l in LineItems) l.HasTax = true;
            }
        }

        /// <summary>
        /// A discount given only in the summary, on lines without a tax cell or WET: every line is taxed when the GST total
        /// is that on the goods less the discount. When it is closer to that on the full goods (the discount came off after
        /// it) the lines stay open, and processing reads the summary.
        /// </summary>
        private void ClassifyDiscountedGoods(double linesTax, double gstRate, Func<double, double, bool> near)
        {
            if (linesTax <= 0 || LineItems.Any(l => l.HasTax != null || l.HasSpecialTax == true || l.Discount != 0)) return;
            double full = gstRate * LineItems.Sum(l => l.Quantity * l.UnitPriceTaxExclusive), net = full - gstRate * Math.Abs(TotalDiscount);
            if (net > 0 && near(linesTax, net) && Math.Abs(linesTax - net) < Math.Abs(linesTax - full))
                foreach (var l in LineItems) l.HasTax = true;
        }

        /// <summary>How the lines' special-tax (WET) flags go to the core processors.</summary>
        public enum SpecialTaxHandover
        {
            /// <summary>Never: processing gets HasSpecialTax = false, as before 2026-10-17.</summary>
            Off,
            /// <summary>Only for lines whose figures show WET added on top of the price: the core adds WET to the unit
            /// price (HandleSpecialTax). A line whose price already includes WET is an ordinary line for the core.</summary>
            AddedOnly,
            /// <summary>For every line whose figures tell, with the invoice-level "price includes WET" switch set from them.</summary>
            Both,
        }

        /// <summary>
        /// The handover in use: <see cref="SpecialTaxHandover.AddedOnly"/> (measured on a replay of sample
        /// invoices, 2026-10-17). With auto-extract keeping the printed totals (<c>AutoExtraction.FillTotals</c>),
        /// balanced WET invoices of 58: Off 22, AddedOnly 24, Both 18; AddedOnly balances two of them
        /// exactly, which Off cannot. Before that fix Off looked best (47) only because the
        /// engine's line-derived totals left WET out on both sides. Handing every flagged line over, unclassified, took
        /// balanced WET invoices from 47 to 2.
        /// </summary>
        public static SpecialTaxHandover SpecialTaxMode { get; set; } = SpecialTaxHandover.AddedOnly;

        /// <summary>The invoice processing works on.</summary>
        public Invoice ToInvoice() => ToInvoice(false);

        /// <param name="asRead">true: every line keeps its special-tax flag as extraction read it (to show it: the
        /// playground). false: the flags the core processors get (<see cref="SpecialTaxMode"/>).</param>
        public Invoice ToInvoice(bool asRead)
        {
            bool Hand(ExtractedLineItem l) => asRead || SpecialTaxMode switch
            {
                SpecialTaxHandover.AddedOnly => l.HasSpecialTax == true && l.SpecialTaxInPrice == false,
                SpecialTaxHandover.Both => l.HasSpecialTax == true && l.SpecialTaxInPrice != null,
                _ => false,
            };
            var invoice = new Invoice
            {
                LineItems = LineItems.Select(l => l.ToLineItem(Hand(l))).ToList(),
                InvoiceDate = InvoiceDate,
                DueDate = DueDate,
                SupplierABN = SupplierABN,
                SupplierName = SupplierName,
                InvoiceNumber = InvoiceNumber,
                ReferenceNumber = ReferenceNumber,
                OrderReferenceNumber = OrderReferenceNumber,
                TotalAmount = Money.FromDouble(TotalAmount),
                TotalDiscount = Money.FromDouble(TotalDiscount),
                TotalTax = Money.FromDouble(TotalTax),
                SubTotal = Money.FromDouble(SubTotal),
                Freight = Money.FromDouble(FreightTaxExclusive),
                DecimalPoint = DecimalPoint ?? 2,
                DecimalPointQuantity = DecimalPointQuantity ?? 3,
                DecimalPointUnitPrice = DecimalPointUnitPrice ?? 3,
                DecimalPointDiscount = DecimalPointDiscount ?? 3,
                DecimalPointSubtotal = DecimalPointSubtotal ?? 2,
                DecimalPointTax = DecimalPointTax ?? 3,
                IsTaxInclusive = IsTaxInclusive,
                PrintedTaxSubtotals = TaxSubtotals,
                IsLineItemUnitPriceSpecialTaxInclusive = !asRead && SpecialTaxMode == SpecialTaxHandover.Both ? IsLineItemUnitPriceSpecialTaxInclusive : null,
            };
            invoice.FreightTaxType = invoice.GetTaxType(Money.FromDouble(FreightTaxExclusive), Money.FromDouble(FreightTaxInclusive));
            if (!string.IsNullOrWhiteSpace(SupplierABN)) invoice.Abns.Add(SupplierABN);
            // Written as "CREDIT_NOTE" by our extraction, "CreditNote" or "Credit note" elsewhere.
            invoice.DocType = new string((DocType ?? string.Empty).Where(char.IsLetter).ToArray()).ToUpperInvariant() switch
            {
                "STATEMENT" => DocumentType.Type.Statement,
                "CREDITNOTE" => DocumentType.Type.CreditNote,
                _ => DocumentType.Type.Invoice,
            };
            return invoice;
        }
    }

    /// <summary>A line item as internal extraction read it. See <see cref="ExtractedInvoice"/>.</summary>
    public sealed class ExtractedLineItem
    {
        public string? ProductCode { get; set; }
        public string? Description { get; set; }
        public string? BrandName { get; set; }
        public string? UnitOfMeasure { get; set; }
        public double Quantity { get; set; }
        public double UnitPriceTaxExclusive { get; set; }
        public double UnitPriceTaxInclusive { get; set; }
        /// <summary>The discount as read: a percentage or an amount, per <see cref="DiscountIsPercentage"/>.</summary>
        public double Discount { get; set; }
        /// <summary>The discount cell as printed ("5.00%", "$5.00"), when the template or table has a discount column.</summary>
        public string? DiscountText { get; set; }
        /// <summary>The discount column's header ("Disc %", "Discount").</summary>
        public string? DiscountKeyword { get; set; }
        /// <summary>
        /// True: <see cref="Discount"/> is a percentage; false: an amount (<see cref="ReadDiscountKind"/>). Processing reads it
        /// the way the AI path's is read: a "%" in the cell or the column header.
        /// </summary>
        public bool DiscountIsPercentage { get; set; } = true;
        /// <summary>
        /// True when the discount has no sign and the line no quantity or price to try both readings with: it is taken for a
        /// percentage, and the line is not trusted (either reading balances, each with its own quantity or price).
        /// </summary>
        public bool DiscountKindUnknown { get; set; }
        /// <summary>
        /// True when the printed line total shows the discount already taken off the unit price (quantity × price = line
        /// total): the discount is informational and processing doesn't apply it again (a "Landed Unit Cost" column, for example).
        /// </summary>
        public bool DiscountInPrice { get; set; }
        /// <summary>The printed line total, when the template or table has that column (the engine's own is recomputed).</summary>
        public string? LineTotalText { get; set; }
        /// <summary><see cref="LineTotalText"/> as a number; null when it was not read.</summary>
        public double? PrintedLineTotal { get; set; }
        /// <summary>The page prints an amount for the line and no quantity or price: <see cref="Quantity"/> 1 and the unit price are not printed.</summary>
        public bool AmountOnly { get; set; }

        /// <summary>
        /// How the discount sits on the line (2026-10-18; a 5% discount was once applied as $5).
        /// The printed line total decides first: ≈ quantity × price means the discount is already in the price; ≈ the price
        /// less the percentage means a percentage; ≈ the price less the number means an amount. Without a printed total (or
        /// when it fits none): a "%" in the cell or header says percentage, a currency sign says amount, otherwise
        /// percentage (the engine's own contract: it reads the column as <c>DiscountPercentage</c>).
        /// A number under 1 without a sign may be a fraction (0.05 for 5%): the line total decides, and without a "%"
        /// anywhere it is one unless the line total fits 0.05%.
        /// </summary>
        public void ReadDiscountKind(double taxRate = 0.10)
        {
            DiscountInPrice = DiscountKindUnknown = false;
            string text = DiscountText ?? string.Empty, header = DiscountKeyword ?? string.Empty;
            bool bare = Discount > 0 && Discount < 1 && !text.Contains('%') && !text.Contains('$'), asPercent = false;
            if (Discount != 0 && Quantity > 0 && UnitPriceTaxExclusive > 0 && PrintedAmount(LineTotalText) is double printed)
            {
                double price = Quantity * UnitPriceTaxExclusive;
                bool Near(double actual, double expected) => Math.Abs(actual - expected) <= Math.Max(0.05, 0.005 * Math.Abs(expected));
                bool inPrice = Near(printed, price), percent = Near(printed, price * (1 - Discount / 100)), amount = Near(printed, price - Discount);
                // The nearest reading, not any within the tolerance: that is as wide as a small discount.
                double Off(double expected) => Math.Abs(printed - expected);
                double fraction = price * (1 - Discount), asPrinted = Math.Min(Off(price), Math.Min(Off(price * (1 - Discount / 100)), Off(price - Discount)));
                if (bare && Near(printed, fraction) && Off(fraction) < asPrinted) { ReadAsFraction(); return; }
                if (inPrice && !percent && !amount) { DiscountInPrice = true; return; }
                if (percent && !amount) { DiscountIsPercentage = true; return; }
                if (amount && !percent) { ReadAsAmount(taxRate); return; }
                asPercent = percent;
            }
            if (text.Contains('%') || header.Contains('%')) DiscountIsPercentage = true;
            else if (text.Contains('$')) ReadAsAmount(taxRate);
            else
            {
                DiscountIsPercentage = true;
                DiscountKindUnknown = Discount != 0 && (Quantity == 0 || UnitPriceTaxExclusive == 0);
                if (bare && !asPercent) ReadAsFraction();
            }
        }

        // 4.00 is $4. A line total the engine worked out with 4%, without or with tax, is worked out again; a printed one stays.
        private void ReadAsAmount(double taxRate)
        {
            double price = Quantity * UnitPriceTaxExclusive, byPercentage = price * (1 - Discount / 100);
            if (price > 0 && (Math.Abs(LineTotal - byPercentage) <= 0.01 || Math.Abs(LineTotal - byPercentage * (1 + taxRate)) <= 0.01)) LineTotal = price - Discount;
            DiscountIsPercentage = false;
        }

        // 0.05 is 5%. A line total the engine worked out with 0.05% is worked out again; a printed one stays.
        private void ReadAsFraction()
        {
            double price = Quantity * UnitPriceTaxExclusive;
            if (price > 0 && Math.Abs(LineTotal - price * (1 - Discount / 100)) <= 0.01) LineTotal = price * (1 - Discount);
            Discount *= 100;
            DiscountIsPercentage = true;
        }
        public double LineTotal { get; set; }
        public double LineTotalTaxExclusive { get; set; }
        public double LineTotalTaxInclusive { get; set; }
        public double Tax { get; set; }
        public double AdditionalFees { get; set; }

        /// <summary>true taxed, false GST-free, null unknown (no tax column, or an empty cell): the processors infer.</summary>
        public bool? HasTax { get; set; }
        /// <summary>The tax rate the line prints, by figure or by a mark of its country ("ZR"); null when it says nothing.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? TaxRatePercent { get; set; }
        /// <summary>true special tax (WET), false none, null unknown (no column, an empty cell): tri-state like <see cref="HasTax"/>.</summary>
        public bool? HasSpecialTax { get; set; }
        /// <summary>The special-tax amount printed on the line (WET for AU), when there was one.</summary>
        public double? SpecialTaxAmount { get; set; }

        /// <summary>The tax cell as printed ("GST", "10%", "4.55", ...); null when there is no tax column.</summary>
        public string? TaxText { get; set; }
        /// <summary>The special-tax / WET cell as printed; null when there is no such column.</summary>
        public string? SpecialTaxText { get; set; }
        /// <summary>The header of the column the special-tax cell came from.</summary>
        public string? SpecialTaxKeyword { get; set; }
        /// <summary>
        /// For a WET line: true when its price already includes WET, false when WET is added on top, null when its figures
        /// don't tell (<see cref="ClassifyByFigures"/>).
        /// </summary>
        public bool? SpecialTaxInPrice { get; set; }
        /// <summary>A printed tax-inclusive line total, when the page has that column; null otherwise.</summary>
        public string? LineTotalInclusiveText { get; set; }

        /// <summary>
        /// Reads the line's own printed figures for what its cells leave open (the user's two WET scenarios, 2026-10-17).
        /// Only printed figures count: quantity × unit price (the base), the printed line total, and the printed GST, WET
        /// and inclusive-total cells. The engine's tax-inclusive total is its own arithmetic (net × 1.1) and proves nothing.
        /// <list type="bullet">
        /// <item>WET added on top of the price: WET ≈ rate × base; or the line total ≈ base × (1 + rate) or base + WET (with
        /// or without GST); or GST ≈ GST rate × (base + WET).</item>
        /// <item>WET already in the price: WET ≈ rate / (1 + rate) × base; or GST ≈ GST rate × base; or a printed inclusive
        /// total ≈ base × (1 + GST).</item>
        /// <item>A WET cell holding the rate itself ("29.00", "29%") is not an amount: <see cref="SpecialTaxAmount"/> is cleared.</item>
        /// <item>A blank tax cell with a printed inclusive total: ≈ base means GST-free; ≈ base × (1 + GST), WET included as
        /// classified, means taxed.</item>
        /// </list>
        /// Conflicting or no evidence leaves it null.
        /// </summary>
        public void ClassifyByFigures(double gstRate = 0.10, double specialTaxRate = 0.29)
        {
            // A discounted line's quantity x price isn't its base (for example 25% off, WET on the net).
            if (!(Quantity > 0 && UnitPriceTaxExclusive > 0) || Discount != 0) return;
            double baseAmount = Quantity * UnitPriceTaxExclusive;
            bool Near(double actual, double expected) => Math.Abs(actual - expected) <= Math.Max(0.05, 0.01 * Math.Abs(expected));
            double printedTotal = LineTotal;
            double? gst = PrintedAmount(TaxText);
            // "10.00" under GST is the rate ("WET % GST %" columns), unless it is 10% of the price.
            if (gst is double rate && Near(rate, gstRate * 100) && !Near(rate, gstRate * baseAmount)) gst = null;
            double? inc = PrintedAmount(LineTotalInclusiveText);
            double rateAmount = specialTaxRate * baseAmount, insideAmount = specialTaxRate / (1 + specialTaxRate) * baseAmount;

            // "29.00" under WET is the rate, unless the line's figures make it the amount.
            if (SpecialTaxAmount is double w && (Near(w, specialTaxRate * 100) || (SpecialTaxText ?? string.Empty).Contains('%'))
                && !Near(w, rateAmount) && !Near(w, insideAmount))
                SpecialTaxAmount = null;
            double wet = SpecialTaxAmount ?? 0;

            if (HasSpecialTax == true)
            {
                double topped = wet > 0 ? baseAmount + wet : baseAmount * (1 + specialTaxRate);
                int added = 0, inPrice = 0;
                if (wet > 0 && Near(wet, rateAmount)) added++;
                if (wet > 0 && Near(wet, insideAmount)) inPrice++;
                if (printedTotal > 0 && !Near(printedTotal, baseAmount) && (Near(printedTotal, topped) || Near(printedTotal, topped * (1 + gstRate)))) added++;
                if (gst is double g && Near(g, gstRate * topped) && !Near(g, gstRate * baseAmount)) added++;
                if (gst is double g2 && Near(g2, gstRate * baseAmount) && !Near(g2, gstRate * topped)) inPrice++;
                if (inc is double i1 && Near(i1, topped * (1 + gstRate)) && !Near(i1, baseAmount * (1 + gstRate))) added++;
                if (inc is double i2 && Near(i2, baseAmount * (1 + gstRate)) && !Near(i2, topped * (1 + gstRate))) inPrice++;
                SpecialTaxInPrice = added > 0 && inPrice == 0 ? false : inPrice > 0 && added == 0 ? true : null;
            }

            if (HasTax == null && inc is double inclusive)
            {
                double goods = HasSpecialTax == true && SpecialTaxInPrice == false ? (wet > 0 ? baseAmount + wet : baseAmount * (1 + specialTaxRate)) : baseAmount;
                if (Near(inclusive, goods * (1 + gstRate))) HasTax = true;
                else if (Near(inclusive, goods)) HasTax = false;
            }
        }

        // A cell that prints an amount ("$4.55"); null for an indicator ("GST", "Y", "10%") or nothing.
        private static double? PrintedAmount(string? text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Contains('%')) return null;
            var digits = new string(text.Where(c => char.IsDigit(c) || c == '.' || c == '-').ToArray());
            return double.TryParse(digits, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : null;
        }

        /// <summary>
        /// Reads the line's tax and special-tax cells with the rules the AI path uses (<see cref="LineItemTaxIndicator"/>).
        /// A cell under a column whose header doesn't name WET is an additional fee, not special tax (the rule of
        /// <c>LineItemMapper.UpdateAdditionalFee</c>): the engine's one extra-amount section holds either.
        /// </summary>
        public void ReadTaxCells(string? taxText, string? specialTaxText, string? specialTaxKeyword, string countryCode = ApplicationConstant.COUNTRY_CODES.AUSTRALIA)
        {
            TaxText = taxText;
            SpecialTaxText = specialTaxText;
            SpecialTaxKeyword = specialTaxKeyword;
            var reading = new LineItem();
            if (taxText != null) LineItemTaxIndicator.ReadTax(taxText, reading, countryCode);
            else reading.HasTax = null;

            if (specialTaxText != null)
            {
                bool wetColumn = NamesWet(specialTaxKeyword) || NamesWet(specialTaxText);
                if (wetColumn) LineItemTaxIndicator.ReadSpecialTax(specialTaxText, reading, countryCode);
                else
                {
                    var culture = ApplicationConstant.COUNTRY_CULTURE_INFOS[countryCode];
                    AdditionalFees = ValueParser.ConvertToDouble(specialTaxText, null, culture) ?? 0;
                }
            }
            HasTax = reading.HasTax;
            HasSpecialTax = reading.HasSpecialTax;
            SpecialTaxAmount = (double?)reading.SpecialTaxAmount;
        }

        // A WET keyword as a whole word: a customer name that contains the letters "WET" (read as a column header by
        // auto-detect) is not a WET column (2026-10-17).
        private static bool NamesWet(string? text) =>
            !string.IsNullOrWhiteSpace(text) && ApplicationConstant.WET_TAX_KEYWORD.Any(k =>
                System.Text.RegularExpressions.Regex.IsMatch(text, $@"(?<![a-z]){System.Text.RegularExpressions.Regex.Escape(k)}(?![a-z])",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase));

        private string DiscountCellForProcessing()
        {
            string text = DiscountText ?? string.Empty;
            if (Discount == 0 || !DiscountIsPercentage || text.Contains('%') || (DiscountKeyword ?? string.Empty).Contains('%')) return text;
            return Discount.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
        }

        /// <param name="withSpecialTax">Hand the special-tax flag on (see <see cref="ExtractedInvoice.SpecialTaxMode"/>).</param>
        public LineItem ToLineItem(bool withSpecialTax = true) => new()
        {
            BrandName = BrandName,
            // The cell and header go with the number, so processing tells a percentage from an amount as it does for the AI
            // path (LineItem.IsLineItemDiscountInPercentage: a "%" in either); a percentage without one gets it added.
            // A discount already in the price is not applied again (it stays in the extraction blob).
            SectionDiscount = DiscountInPrice
                ? new SectionDetail<decimal>(string.Empty, string.Empty, 0)
                : new SectionDetail<decimal>(DiscountCellForProcessing(), DiscountKeyword ?? string.Empty, Money.FromDouble(Discount)),
            UnitPriceTaxExclusive = Money.FromDouble(UnitPriceTaxExclusive),
            UnitPriceTaxInclusive = Money.FromDouble(UnitPriceTaxInclusive),
            UnitPrice = Money.FromDouble(UnitPriceTaxExclusive),
            UnitOfMeasure = UnitOfMeasure,
            HasTax = HasTax,
            TaxRatePercent = Money.FromDouble(TaxRatePercent),
            // Not handed over: processing doesn't get WET for this line; a flag extraction read stays unknown (null) rather
            // than a "no WET" the page never said.
            HasSpecialTax = withSpecialTax ? HasSpecialTax : HasSpecialTax == false ? false : (bool?)null,
            // What the mappers store in SpecialTax: the amount, or 1.0 for a line flagged without one.
            SpecialTax = withSpecialTax ? Money.FromDouble(SpecialTaxAmount) ?? (HasSpecialTax == true ? 1m : 0m) : 0m,
            SpecialTaxAmount = Money.FromDouble(SpecialTaxAmount),
            LineTotal = Money.FromDouble(LineTotal),
            Tax = Money.FromDouble(Tax),
            AdditionalFees = Money.FromDouble(AdditionalFees),
            Quantity = Money.FromDouble(Quantity),
            Description = Description,
            ProductCode = ProductCode,
            LineTotalTaxExclusive = Money.FromDouble(LineTotalTaxExclusive),
            LineTotalTaxInclusive = Money.FromDouble(LineTotalTaxInclusive),
            Indicators = Indicators(),
            Printed = new PrintedLine(AmountOnly ? 0 : Money.Printed(Quantity) ?? 0,
                AmountOnly ? 0 : Money.Printed(UnitPriceTaxExclusive != 0 ? UnitPriceTaxExclusive : UnitPriceTaxInclusive) ?? 0,
                Money.Printed(PrintedLineTotal), !string.IsNullOrWhiteSpace(DiscountText), DiscountKindUnknown, AmountOnly),
        };

        /// <summary>
        /// The tax and special-tax cells that print a mark rather than an amount ("G", "Y", "^"), as the line's
        /// indicators: a supplier's <c>TAX_INDICATOR</c> / <c>SPECIAL_TAX_INDICATOR</c> parameter then works on internal
        /// extraction as it does on the AI's Indicators column (2026-10-17). The list is flat, as on the AI path: a supplier
        /// that prints the same mark in both columns can't use the special-tax parameter.
        /// </summary>
        private List<string> Indicators() => new[] { TaxText, SpecialTaxText }
            .Select(t => t?.Trim() ?? string.Empty)
            .Where(t => t.Length > 0 && !t.Any(char.IsDigit))
            .Distinct()
            .ToList();
    }
}
