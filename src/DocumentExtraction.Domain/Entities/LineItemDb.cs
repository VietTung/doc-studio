using DocumentExtraction.Domain.Shared.Helpers;

namespace DocumentExtraction.Domain.Entities
{
    public class LineItemDb
    {

        public int InvoiceId { get; set; }
        public long LineItemId { get; set; }
        public string? ProductCode { get; set; }
        public string? Description { get; set; }
        public double UnitPriceTaxInclusive { get; set; }
        public double UnitPriceTaxExclusive { get; set; }

        public string? BrandName { get; set; }
        public string? UnitOfMeasure { get; set; }
        public string? UnitPack { get; set; }
        public string? WeightOrVolume { get; set; }
        public string? Category { get; set; }



        public SectionDetail<double> SectionQuantity { get; set; } = new SectionDetail<double>();

        public double Quantity
        {
            get => SectionQuantity.Value;
            set => SectionQuantity.Value = value;
        }

        public double LineTotalTaxInclusive { get; set; }
        public double LineTotalTaxExclusive { get; set; }

        public double Tax { get; set; }

        public SectionDetail<double> SectionDiscount { get; set; } = new SectionDetail<double>();
        public double Discount
        {
            get => SectionDiscount.Value;
            set => SectionDiscount.Value = value;
        }

        public SectionDetail<double> SectionAdditionalFee { get; set; } = new SectionDetail<double>();
        public double AdditionalFees
        {
            get => SectionAdditionalFee.Value;
            set => SectionAdditionalFee.Value = value;
        }
        public double LineTotal { get; set; }
        /// <summary>False when the calculated line contradicts a figure printed on it (set by <c>LineAgreement</c>).</summary>
        public bool IsAccurate { get; set; } = true;
        public LineItemDb()
        {
        }

        public LineItemDb(int invoiceId, long lineItemId, string? productCode, string? description, double unitPriceTaxInclusive, double unitPriceTaxExclusive, SectionDetail<double> sectionQuantity, double quantity, double lineTotalTaxInclusive, double lineTotalTaxExclusive, double tax, SectionDetail<double> sectionDiscount, double discount, SectionDetail<double> sectionAdditionalFee, double additionalFees, double lineTotal, bool isAccurate, string? brandName, string? unitOfMeasure, string? unitPack, string? weightOrVolume, string? category)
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
