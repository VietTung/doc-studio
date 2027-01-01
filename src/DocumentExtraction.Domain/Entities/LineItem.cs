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
        public decimal DiscountAmount { get; set; } = 0;
        public decimal UnitPrice { get; set; }
        public decimal Freight { get; set; }
        // Per-line tax type for freight / additional fee. Null => fall back to the invoice-level type.
        // Handled independently of the goods tax basis (IsSubtotalTaxInclusive / IsLineItemUnitPriceTaxInclusive).
        public byte? FreightTaxType { get; set; }
        public byte? AdditionalFeeTaxType { get; set; }
        // Full exclusive / inclusive / tax breakdown for freight, parallel to the goods figures.
        public decimal FreightTaxExclusive { get; set; }
        public decimal FreightTaxInclusive { get; set; }
        public decimal FreightTax { get; set; }
        // Full exclusive / inclusive / tax breakdown for the additional fee.
        public decimal AdditionalFeeTaxExclusive { get; set; }
        public decimal AdditionalFeeTaxInclusive { get; set; }
        public decimal AdditionalFeeTax { get; set; }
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
        public bool IsLineItemTaxInclusive => UnitPriceTaxInclusive > 0.0m;
        public decimal SpecialTax { get; set; }
        // The special-tax amount printed on the line (WET for AU invoices), when extraction read one; null when the
        // line only says it carries special tax, or nothing. Alongside HasSpecialTax as Tax is alongside HasTax.
        // Informational for now: the processors use HasSpecialTax and their own multiplier (2026-10-17).
        public decimal? SpecialTaxAmount { get; set; }
        public IList<string> Indicators { get; set; } = new List<string>();
        public bool ExcludeFromCalculations { get; set; } = false;
        /// <summary>The line's figures as printed, kept while the strategies overwrite the others; null for a line that is not on the page.</summary>
        public PrintedLine? Printed { get; set; }
        /// <summary>The tax rate the line prints, by figure or by mark; null when it says nothing.</summary>
        public decimal? TaxRatePercent { get; set; }
        public LineItem()
        {
            Indicators = new List<string>();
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
            TaxRatePercent = lineItem.TaxRatePercent;
        }

        public LineItem(int invoiceId, long lineItemId, string? productCode, string? brandName, string? description, SectionDetail<decimal> sectionQuantity, decimal quantity, SectionDetail<decimal> sectionDiscount, decimal discount, decimal discountAmount, decimal unitPrice, decimal unitPriceTaxInclusive, decimal unitPriceTaxExclusive, decimal lineTotal, decimal lineTotalTaxInclusive, decimal lineTotalTaxExclusive, decimal tax, SectionDetail<decimal> sectionAdditionalFee, decimal additionalFees, decimal freight, string? unitOfMeasure, string? unitPack, string? category, IList<string> indicators, bool excludeFromCalculations, string? weightOrVolume, bool? hasTax, bool? hasSpecialTax, decimal specialTax, bool isAccurate)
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
