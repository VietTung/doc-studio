using DocumentExtraction.Domain.Shared.DataTransfer;
using DocumentExtraction.Domain.Shared.Helpers;
using System.Text.Json;


namespace DocumentExtraction.Domain.Entities
{
    public class LineItem : LineItemDb
    {
        public enum WeightOrVolumeType
        {
            dozen = 12,
            dozens = 12,
        }
        public bool IsLineItemDiscountInPercentage => SectionDiscount.OriginalString.Contains("%") || SectionDiscount.KeywordFound.Contains("%");
        public double DiscountAmount { get; set; } = 0;
        public double UnitPrice { get; set; }
        public double Freight { get; set; }
        // Per-line tax type for freight / additional fee. Null => fall back to the invoice-level type.
        // Handled independently of the goods tax basis (IsSubtotalTaxInclusive / IsLineItemUnitPriceTaxInclusive).
        public byte? FreightTaxType { get; set; }
        public byte? AdditionalFeeTaxType { get; set; }
        // Full exclusive / inclusive / tax breakdown for freight, parallel to the goods figures.
        public double FreightTaxExclusive { get; set; }
        public double FreightTaxInclusive { get; set; }
        public double FreightTax { get; set; }
        // Full exclusive / inclusive / tax breakdown for the additional fee.
        public double AdditionalFeeTaxExclusive { get; set; }
        public double AdditionalFeeTaxInclusive { get; set; }
        public double AdditionalFeeTax { get; set; }
        // Tri-state GST indicator from extraction:
        //   true  => extraction is confident the line is taxed
        //   false => extraction is confident the line is GST-free (explicit "0" / non-tax keyword)
        //   null  => unknown (no tax column, or an empty tax cell) => processors infer via residual/mismatch
        // Default is null so an absent tax column reads as "unknown", not "no tax".
        public bool? HasTax { get; set; }
        // Tri-state like HasTax (user decision 2026-10-18, stored by migration 1.51):
        //   true  => the line carries special tax (WET for AU): a WET mark, keyword or amount
        //   false => extraction is confident it doesn't (explicit "0" / "N" / non-tax keyword)
        //   null  => unknown (no special-tax column, an empty cell, or text no rule recognises)
        // The processors apply special tax only when true; null behaves as false did before.
        public bool? HasSpecialTax { get; set; }
        public bool IsLineItemTaxInclusive => UnitPriceTaxInclusive > 0.0;
        public double SpecialTax { get; set; }
        // The special-tax amount printed on the line (WET for AU invoices), when extraction read one; null when the
        // line only says it carries special tax, or nothing. Alongside HasSpecialTax as Tax is alongside HasTax.
        // Informational for now: the processors use HasSpecialTax and their own multiplier (2026-10-17).
        public double? SpecialTaxAmount { get; set; }
        public IList<string> Indicators { get; set; } = new List<string>();
        public bool ExcludeFromCalculations { get; set; } = false;
        /// <summary>The line's figures as printed, kept while the strategies overwrite the others; null for a line that is not on the page.</summary>
        public PrintedLine? Printed { get; set; }
        public LineItem()
        {
            Indicators = new List<string>();
        }

        public LineItem(InvoiceDetail v1LineItem)
        {
            BrandName = v1LineItem.BrandName;
            Discount = v1LineItem.DiscountPercentage;
            UnitPriceTaxExclusive = v1LineItem.TaxExclusiveUnitPrice;
            UnitPriceTaxInclusive = v1LineItem.TaxInclusiveUnitPrice;
            UnitPrice = v1LineItem.TaxExclusiveUnitPrice;
            UnitOfMeasure = v1LineItem.Unit;
            HasTax = !v1LineItem.IsGSTFree;
            HasSpecialTax = false; // Default to false, can be set based on specific conditions
            LineTotal = v1LineItem.SubTotal;
            Tax = v1LineItem.TaxBasisAmount;
            Quantity = v1LineItem.Quantity;
            Description = v1LineItem.Description;
            ProductCode = v1LineItem.ItemNumber;
            LineTotalTaxExclusive = v1LineItem.TaxExclusiveTotal;
            LineTotalTaxInclusive = v1LineItem.TaxInclusiveTotal;
        }

        public LineItem(LineItem lineItem)
            : this(
                lineItem.InvoiceId,
                lineItem.LineItemId,
                lineItem.ProductCode,
                lineItem.BrandName,
                lineItem.Description,
                lineItem.SectionQuantity,
                lineItem.Quantity,
                lineItem.SectionDiscount,
                lineItem.Discount,
                lineItem.DiscountAmount,
                lineItem.UnitPrice,
                lineItem.UnitPriceTaxInclusive,
                lineItem.UnitPriceTaxExclusive,
                lineItem.LineTotal,
                lineItem.LineTotalTaxInclusive,
                lineItem.LineTotalTaxExclusive,
                lineItem.Tax,
                lineItem.SectionAdditionalFee,
                lineItem.AdditionalFees,
                lineItem.Freight,
                lineItem.UnitOfMeasure,
                lineItem.UnitPack,
                lineItem.Category,
                lineItem.Indicators,
                lineItem.ExcludeFromCalculations,
                lineItem.WeightOrVolume,
                lineItem.HasTax,
                lineItem.HasSpecialTax,
                lineItem.SpecialTax,
                lineItem.IsAccurate
            )
        {
            SpecialTaxAmount = lineItem.SpecialTaxAmount;
            Printed = lineItem.Printed;
        }

        public LineItem(int invoiceId, long lineItemId, string? productCode, string? brandName, string? description, SectionDetail<double> sectionQuantity, double quantity, SectionDetail<double> sectionDiscount, double discount, double discountAmount, double unitPrice, double unitPriceTaxInclusive, double unitPriceTaxExclusive, double lineTotal, double lineTotalTaxInclusive, double lineTotalTaxExclusive, double tax, SectionDetail<double> sectionAdditionalFee, double additionalFees, double freight, string? unitOfMeasure, string? unitPack, string? category, IList<string> indicators, bool excludeFromCalculations, string? weightOrVolume, bool? hasTax, bool? hasSpecialTax, double specialTax, bool isAccurate)
            :base(invoiceId, lineItemId, productCode, description, unitPriceTaxInclusive, unitPriceTaxExclusive, sectionQuantity, quantity, lineTotalTaxInclusive, lineTotalTaxExclusive, tax, sectionDiscount, discount, sectionAdditionalFee, additionalFees, lineTotal, isAccurate, brandName, unitOfMeasure, unitPack, weightOrVolume, category)
        {
            DiscountAmount = discountAmount;
            UnitPrice = unitPrice;
            Freight = freight;
            UnitOfMeasure = unitOfMeasure;
            UnitPack = unitPack;
            Category = category;
            Indicators = indicators.ToList();
            ExcludeFromCalculations = excludeFromCalculations;
            WeightOrVolume = weightOrVolume;
            HasTax = hasTax;
            HasSpecialTax = hasSpecialTax;
            SpecialTax = specialTax;
        }

        public LineItem Clone()
        {
            return JsonSerializer.Deserialize<LineItem>(JsonSerializer.Serialize(this))!;
        }
    }
}
