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
        public static int GetFailInvocieStatus(string error, bool isFromV1 = false)
        {
            int processedResult = isFromV1 ? ApplicationConstant.INVOICE_FILE_STATUS.V1_SENT_FAILED : ApplicationConstant.INVOICE_FILE_STATUS.V2_FAILED_SEND;
            if (TextHelper.IsDatabaseExpiredError(error))
            {
                processedResult = isFromV1 ? ApplicationConstant.INVOICE_FILE_STATUS.V1_FAILED_EXPIRED :  ApplicationConstant.INVOICE_FILE_STATUS.V2_FAILED_EXPIRED;
            }
            if (TextHelper.IsNoABN(error))
            {
                processedResult = ApplicationConstant.INVOICE_FILE_STATUS.V2_NO_ABN;
            }
            else if (TextHelper.IsDuplicateInvoiceNumberError(error))
            {
                processedResult = isFromV1 ? ApplicationConstant.INVOICE_FILE_STATUS.V1_FAILED_DUPLICATED : ApplicationConstant.INVOICE_FILE_STATUS.V2_FAILED_DUPLICATE;
            }
            return processedResult;
        }
    }
}
