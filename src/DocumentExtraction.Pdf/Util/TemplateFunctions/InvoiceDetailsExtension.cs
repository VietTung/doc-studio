using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Pdf.Template;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Util.TemplateFunctions
{
    public static class InvoiceDetailsExtension
    {
        public static void ApplyWetToUnitPrice(this InvoiceDetail detail, bool hasWet, int decimalPoint)
        {
            detail.TaxExclusiveUnitPrice = hasWet ? MathHelper.Round(detail.TaxExclusiveUnitPrice * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY, decimalPoint) : detail.TaxExclusiveUnitPrice;
            detail.TaxExclusiveTotal = MathHelper.Round(detail.TaxExclusiveUnitPrice * detail.Quantity, decimalPoint);
        }

        public static void ApplyWetToUnitPrice(this InvoiceDetail detail, bool hasWet, MathRounder mathRounder)
        {
            detail.TaxExclusiveUnitPrice = hasWet ? mathRounder.Round<SectionInvoiceDetailsUnitPrice>(detail.TaxExclusiveUnitPrice * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY) : detail.TaxExclusiveUnitPrice;
            detail.TaxExclusiveTotal = mathRounder.Round<SectionInvoiceDetailsSubTotal>(detail.TaxExclusiveUnitPrice * detail.Quantity);
        }

        public static void ApplyWetToItem(this InvoiceDetail detail, bool hasWet, int taxRate, int decimalPoint)
        {
            detail.TaxExclusiveUnitPrice = hasWet ? MathHelper.Round(detail.TaxExclusiveUnitPrice * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY, decimalPoint) : detail.TaxExclusiveUnitPrice;
            detail.TaxExclusiveTotal = MathHelper.Round(detail.TaxExclusiveUnitPrice * detail.Quantity, decimalPoint);
            bool hasGst = detail.TaxBasisAmount != 0 ? true : false;
            detail.TaxInclusiveUnitPrice = hasGst ? MathHelper.Round(detail.TaxExclusiveUnitPrice * TaxHelper.GetMultiply(taxRate), decimalPoint) : detail.TaxExclusiveUnitPrice;
            detail.TaxInclusiveTotal = hasGst ? MathHelper.Round(detail.TaxExclusiveTotal * TaxHelper.GetMultiply(taxRate), decimalPoint) : detail.TaxExclusiveTotal;

            detail.SubTotal = MathHelper.Round(detail.TaxInclusiveTotal / detail.DiscountMultiply);
            detail.TaxBasisAmount = MathHelper.Round((detail.TaxInclusiveTotal - detail.TaxExclusiveTotal) / detail.DiscountMultiply, decimalPoint);
        }

        public static void ApplyWetToItem(this InvoiceDetail detail, bool hasWet, int taxRate, MathRounder mathRounder)
        {
            detail.TaxExclusiveUnitPrice = hasWet ? mathRounder.Round<SectionInvoiceDetailsUnitPrice>(detail.TaxExclusiveUnitPrice * ApplicationConstant.DEFAULT_TAX_RATE.WET_MULTIPLY) : detail.TaxExclusiveUnitPrice;
            detail.TaxExclusiveTotal = mathRounder.Round<SectionInvoiceDetailsSubTotal>(detail.TaxExclusiveUnitPrice * detail.Quantity);
            bool hasGst = detail.TaxBasisAmount != 0 ? true : false;
            detail.TaxInclusiveUnitPrice = hasGst ? mathRounder.Round<SectionInvoiceDetailsUnitPrice>(detail.TaxExclusiveUnitPrice * TaxHelper.GetMultiply(taxRate)) : detail.TaxExclusiveUnitPrice;
            detail.TaxInclusiveTotal = hasGst ? mathRounder.Round<SectionInvoiceDetailsSubTotal>(detail.TaxExclusiveTotal * TaxHelper.GetMultiply(taxRate)) : detail.TaxExclusiveTotal;

            detail.SubTotal = mathRounder.Round<SectionInvoiceDetailsSubTotal>(detail.TaxInclusiveTotal / detail.DiscountMultiply);
            detail.TaxBasisAmount = mathRounder.Round<SectionInvoiceDetailsTaxAmount>((detail.TaxInclusiveTotal - detail.TaxExclusiveTotal) / detail.DiscountMultiply);
        }

        public static void RecalculateSubtotal(this InvoiceDetail detail, int taxRate, MathRounder mathRounder)
        {
            bool hasGst = detail.TaxBasisAmount != 0 ? true : false;

            detail.TaxExclusiveTotal = mathRounder.Round<SectionInvoiceDetailsSubTotal>(detail.TaxExclusiveUnitPrice * detail.Quantity);
            detail.TaxInclusiveUnitPrice = hasGst ? mathRounder.Round<SectionInvoiceDetailsUnitPrice>(detail.TaxExclusiveUnitPrice * TaxHelper.GetMultiply(taxRate)) : detail.TaxExclusiveUnitPrice;
            detail.TaxInclusiveTotal = hasGst ? mathRounder.Round<SectionInvoiceDetailsSubTotal>(detail.TaxExclusiveTotal * TaxHelper.GetMultiply(taxRate)) : detail.TaxExclusiveTotal;

            detail.SubTotal = mathRounder.Round<SectionInvoiceDetailsSubTotal>(detail.TaxInclusiveTotal / detail.DiscountMultiply);
            detail.TaxBasisAmount = mathRounder.Round<SectionInvoiceDetailsTaxAmount>((detail.TaxInclusiveTotal - detail.TaxExclusiveTotal) / detail.DiscountMultiply);

        }
    }
}
