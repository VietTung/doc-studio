using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.DataTransfer
{
    public class LineItemDTO : LineItemDb
    {
        [JsonIgnore]
        public new SectionDetail<decimal> SectionQuantity { get; set; } = new SectionDetail<decimal>();
        [JsonIgnore]
        public new SectionDetail<decimal> SectionDiscount { get; set; } = new SectionDetail<decimal>();
        [JsonIgnore]
        public new SectionDetail<decimal> SectionAdditionalFee { get; set; } = new SectionDetail<decimal>();

        /// <summary>true taxed, false GST-free, null unknown (2026-10-17; stored with the line-item migration, plan T6).</summary>
        public bool? HasTax { get; set; }
        /// <summary>true special tax (WET), false none, null unknown (migration 1.51).</summary>
        public bool? HasSpecialTax { get; set; }
        /// <summary>The special-tax (WET) amount printed on the line, when extraction read one.</summary>
        public decimal? SpecialTaxAmount { get; set; }

        public LineItemDTO() { }

        public LineItemDTO(LineItem lineItem)
        {
            InvoiceId = lineItem.InvoiceId;
            LineItemId = lineItem.LineItemId;
            ProductCode = lineItem.ProductCode;
            Description = lineItem.Description;
            UnitPriceTaxExclusive = lineItem.UnitPriceTaxExclusive;
            UnitPriceTaxInclusive = lineItem.UnitPriceTaxInclusive;
            Quantity = lineItem.Quantity;
            LineTotalTaxExclusive = lineItem.LineTotalTaxExclusive;
            LineTotalTaxInclusive = lineItem.LineTotalTaxInclusive;
            Discount = lineItem.Discount;
            AdditionalFees = lineItem.AdditionalFees;
            LineTotal = lineItem.LineTotal;
            Tax = lineItem.Tax;
            HasTax = lineItem.HasTax;
            HasSpecialTax = lineItem.HasSpecialTax;
            SpecialTaxAmount = lineItem.SpecialTaxAmount;
            BrandName = lineItem.BrandName;
            UnitOfMeasure = lineItem.UnitOfMeasure;
            UnitPack = lineItem.UnitPack;
            WeightOrVolume = lineItem.WeightOrVolume;
            Category = lineItem.Category;
            IsAccurate = lineItem.IsAccurate;

        }
    }
}
