using DocumentExtraction.Pdf.Common;
using DocumentExtraction.Pdf.Core;
using DocumentExtraction.Pdf.Template.CustomisedExtractors;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Util.TemplateFunctions
{
    public static class InvoiceExtractorExtension
    {
        public static Invoice RoundWithExtractedTotal(this CustomisedInvoiceExtractor InvoiceExtractor, Invoice invoice, double actualTotalAmount, int decimalPoint = ApplicationConstant.DEFAULT_TEMPLATE.INVOICE_DECIMAL_POINT)
        {
            if (invoice.TotalLines < 0 && invoice.TotalDiscount > 0)
                invoice.TotalDiscount *= -1;
            else if (invoice.TotalLines > 0 && invoice.TotalDiscount < 0)
                invoice.TotalDiscount *= -1;

            invoice.Rounding = 0;
            invoice.TotalAmount = MathHelper.Round(invoice.TotalLines - invoice.TotalDiscount + invoice.TaxExclusiveFreight + invoice.TotalTax, decimalPoint);
            
            if (invoice.ExtractedByOCRTemplate)
            {
                // Do not override the actual invoice total as the system needs to validate the sum of line-items against it.
                // This will ensure that the section "Invoice Total" is mapped and readable in scanned/encrypted PDFs
            }
            else
            {
                if (actualTotalAmount == 0)
                    actualTotalAmount = invoice.TotalAmount;
            }

            if (actualTotalAmount != invoice.TotalAmount)
            {
                invoice.Rounding = MathHelper.Round((actualTotalAmount - invoice.TotalAmount), decimalPoint);
                invoice.TotalAmount = actualTotalAmount;
            }
            
            return invoice;
        }


        public static Invoice RoundWithExtractedTotalWithMinusTotalAmount(this CustomisedInvoiceExtractor InvoiceExtractor, Invoice invoice, double actualTotalAmount)
        {
            if (actualTotalAmount == 0)
                actualTotalAmount = invoice.TotalAmount;

            if (actualTotalAmount == (invoice.TotalAmount * -1))
                actualTotalAmount = invoice.TotalAmount;

            if (actualTotalAmount != invoice.TotalAmount)
            {
                invoice.Rounding = Math.Round((actualTotalAmount - invoice.TotalAmount), 2);
            }

            if (invoice.Rounding != 0)
            {
                invoice.TotalAmount = actualTotalAmount;
            }
            return invoice;
        }
    }
}
