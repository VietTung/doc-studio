using System.Collections.Generic;

namespace DocumentExtraction.Pdf.Core
{
    public class ExtractResult
    {
        public ExtractResult()
        {

        }

        public ExtractResult(bool isSuccess, string info)
        {
            this.IsSuccess = isSuccess;
            this.Info = info;
        }
  

        public bool IsSuccess { get; set; }
        public string Info { get; set; }
        public string DocType { get; set; }
        public int TemplateEntryNo { get; set; }
        public bool IsOCRTemplate { get; set; }

        public IEnumerable<Invoice> invoices { get; set; }
    }
}
