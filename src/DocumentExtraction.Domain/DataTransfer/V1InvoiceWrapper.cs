using DocumentExtraction.Domain.Shared.DataTransfer;

namespace DocumentExtraction.Domain.DataTransfer
{
    public class V1InvoiceWrapper
    {
        public IEnumerable<InvoiceCTB>? raw_invoice { get; set; }
        public IEnumerable<InvoiceCTB>? structured_invoice { get; set; }
        public string raw_extraction_status { get; set; } = string.Empty;
        public string recalculated_extraction_status { get; set; } = string.Empty;
        public string memo { get; set; } = string.Empty;
        public bool is_success { get; set; }
        public string document_type { get; set; } = string.Empty;
    }
}
