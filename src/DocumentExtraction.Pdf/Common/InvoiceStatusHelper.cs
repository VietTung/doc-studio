using DocumentExtraction.Pdf.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Pdf.Common
{
    public static class InvoiceStatusHelper
    {
        public static int GetFailInvocieStatus(string error)
        {
            int processedResult = ApplicationConstant.INVOICE_FILE_STATUS.V2_FAILED_SEND;
            if (TextHelper.IsDatabaseExpiredError(error))
            {
                processedResult = ApplicationConstant.INVOICE_FILE_STATUS.V2_FAILED_EXPIRED;
            }
            if (TextHelper.IsNoABN(error))
            {
                processedResult = ApplicationConstant.INVOICE_FILE_STATUS.V2_NO_ABN;
            }
            else if (TextHelper.IsDuplicateInvoiceNumberError(error))
            {
                processedResult = ApplicationConstant.INVOICE_FILE_STATUS.V2_FAILED_DUPLICATE;
            }
            return processedResult;
        }
    }
}
