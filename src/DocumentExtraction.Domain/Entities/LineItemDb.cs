using DocumentExtraction.Domain.Shared.Helpers;

namespace DocumentExtraction.Domain.Entities
{
    public class LineItemDb
    {

        public int InvoiceId { get; set; }
        public long LineItemId { get; set; }
        public string? ProductCode { get; set; }
        public string? Description { get; set; }
        public decimal UnitPriceTaxInclusive { get; set; }
        public decimal UnitPriceTaxExclusive { get; set; }

        public string? BrandName { get; set; }
        public string? UnitOfMeasure { get; set; }
        public string? UnitPack { get; set; }
        public string? WeightOrVolume { get; set; }
        public string? Category { get; set; }



        public SectionDetail<decimal> SectionQuantity { get; set; } = new SectionDetail<decimal>();

        public decimal Quantity
        {
            get => SectionQuantity.Value;
            set => SectionQuantity.Value = value;
        }

        public decimal LineTotalTaxInclusive { get; set; }
        public decimal LineTotalTaxExclusive { get; set; }

        public decimal Tax { get; set; }

        public SectionDetail<decimal> SectionDiscount { get; set; } = new SectionDetail<decimal>();
        public decimal Discount
        {
            get => SectionDiscount.Value;
            set => SectionDiscount.Value = value;
        }

        public SectionDetail<decimal> SectionAdditionalFee { get; set; } = new SectionDetail<decimal>();
        public decimal AdditionalFees
        {
            get => SectionAdditionalFee.Value;
            set => SectionAdditionalFee.Value = value;
        }
        public decimal LineTotal { get; set; }
        /// <summary>False when the calculated line contradicts a figure printed on it (set by <c>LineAgreement</c>).</summary>
        public bool IsAccurate { get; set; } = true;
        public LineItemDb()
        {
        }

        public LineItemDb(int invoiceId, long lineItemId, string? productCode, string? description, decimal unitPriceTaxInclusive, decimal unitPriceTaxExclusive, SectionDetail<decimal> sectionQuantity, decimal quantity, decimal lineTotalTaxInclusive, decimal lineTotalTaxExclusive, decimal tax, SectionDetail<decimal> sectionDiscount, decimal discount, SectionDetail<decimal> sectionAdditionalFee, decimal additionalFees, decimal lineTotal, bool isAccurate, string? brandName, string? unitOfMeasure, string? unitPack, string? weightOrVolume, string? category)
        {
            InvoiceId = invoiceId;
            LineItemId = lineItemId;
            ProductCode = productCode;
            Description = description;
            UnitPriceTaxInclusive = unitPriceTaxInclusive;
            UnitPriceTaxExclusive = unitPriceTaxExclusive;
            // Copies: Quantity, Discount and AdditionalFees write into these, and every strategy works on its own line.
            SectionQuantity = sectionQuantity.Copy();
            Quantity = quantity;
            LineTotalTaxInclusive = lineTotalTaxInclusive;
            LineTotalTaxExclusive = lineTotalTaxExclusive;
            Tax = tax;
            SectionDiscount = sectionDiscount.Copy();
            Discount = discount;
            SectionAdditionalFee = sectionAdditionalFee.Copy();
            AdditionalFees = additionalFees;
            LineTotal = lineTotal;
            IsAccurate = isAccurate;
            BrandName = brandName;
            UnitOfMeasure = unitOfMeasure;
            UnitPack = unitPack;
            WeightOrVolume = weightOrVolume;
            Category = category;
        }
    }
}
