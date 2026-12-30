namespace DocumentExtraction.Domain.Shared.DataTransfer
{
    public class PDFProformaInvoiceDetailUserNoteWrapper
    {
        public string FullName { get; set; }
        public string Note { get; set; }

        public PDFProformaInvoiceDetailUserNoteWrapper(string fullName, string note)
        {
            FullName = fullName;
            Note = note;
        }
    }
}
