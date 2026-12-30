using System.Runtime.Serialization;
using System.Text;
using System.Text.Json.Serialization;

namespace DocumentExtraction.Domain.Shared.DataTransfer
{
    [KnownType(typeof(InvoiceDetail))]
    [DataContract]
    public class InvoiceCTB
    {
        private static readonly DateOnly _defaultDate = new DateOnly(1989, 10, 1);

        private DateOnly _invoiceDate = _defaultDate;
        private DateOnly _promisedDate = _defaultDate;

        [DataMember]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ExtractedByOCRTemplate { get; set; }

        [DataMember]
        public string? DocumentType { get; set; }

        [DataMember]
        public string InvoiceNumber { get; set; } = null!;

        [DataMember]
        public string? ReferenceNumber { get; set; }

        [DataMember]
        public string? ImageFilePath { get; set; }

        [DataMember]
        public string? SupplierName { get; set; }

        [DataMember]
        public string SupplierABN { get; set; } = null!;

        [DataMember]
        public string CTBReceiverEmailAddress { get; set; } = null!;

        [DataMember]
        public string? OrderReferenceNumber { get; set; }

        [DataMember]
        public DateOnly InvoiceDate
        {
            get => _invoiceDate;
            set { if (value > _defaultDate) _invoiceDate = value; }
        }

        [DataMember]
        public DateOnly PromisedDate
        {
            get => _invoiceDate > _promisedDate ? _invoiceDate : _promisedDate;
            set { if (value > _defaultDate) _promisedDate = value; }
        }

        [DataMember]
        public DateTime ReceivedDate { get; set; }

        [DataMember]
        public double TaxExclusiveFreight { get; set; }

        private double _taxInclusiveFreight;

        [DataMember]
        public double TaxInclusiveFreight
        {
            get => _taxInclusiveFreight == 0 ? TaxExclusiveFreight : _taxInclusiveFreight;
            set => _taxInclusiveFreight = value;
        }

        [DataMember]
        public bool IsTaxInclusive { get; set; }

        [DataMember]
        public double TotalTax { get; set; }

        [DataMember]
        public double TotalLines { get; set; }

        [DataMember]
        public double TotalAmount { get; set; }

        [DataMember]
        public double TotalDiscount { get; set; }

        [DataMember]
        public double Rounding { get; set; }

        [DataMember]
        public string? DeliverTo { get; set; }

        [DataMember]
        public int? DecimalPoint { get; set; }

        [DataMember]
        public int? DecimalPointQuantity { get; set; }

        [DataMember]
        public int? DecimalPointUnitPrice { get; set; }

        [DataMember]
        public int? DecimalPointDiscount { get; set; }

        [DataMember]
        public int? DecimalPointSubtotal { get; set; }

        [DataMember]
        public int? DecimalPointTax { get; set; }

        [DataMember]
        public int IRId { get; set; }

        [DataMember]
        public bool? IsAiExtracted { get; set; }

        [DataMember]
        public int ProcessedThrough { get; set; }

        [DataMember]
        public IList<InvoiceDetail> InvoiceDetails { get; set; } = new List<InvoiceDetail>();

        [DataMember]
        public IList<PDFProformaInvoiceDetailUserNoteWrapper> UserNotes { get; set; } = new List<PDFProformaInvoiceDetailUserNoteWrapper>();

        public InvoiceCTB() { }

        public override string ToString()
        {
            var builder = new StringBuilder();
            builder.AppendLine();
            builder.AppendLine("To: " + CTBReceiverEmailAddress);
            builder.AppendLine();
            builder.AppendLine("Document Type: " + DocumentType);
            builder.AppendLine("Invoice Number: " + InvoiceNumber);
            builder.AppendLine("Invoice Date: " + InvoiceDate.ToString("dd/MM/yyyy"));
            builder.AppendLine("Promised Date: " + PromisedDate.ToString("dd/MM/yyyy"));
            builder.AppendLine();
            builder.AppendLine("Supplier ABN: " + SupplierABN);
            builder.AppendLine("Supplier Name: " + SupplierName);
            builder.AppendLine("Reference No.: " + OrderReferenceNumber);
            builder.AppendLine("Delivery To: " + DeliverTo);

            if (InvoiceDetails != null)
            {
                builder.AppendLine();
                builder.AppendLine("Number of Items: " + InvoiceDetails.Count);
                builder.AppendLine();
                foreach (var detail in InvoiceDetails)
                {
                    builder.Append(detail.ToString());
                    builder.AppendLine();
                }
            }

            builder.AppendLine("Total Amount Excl. GST: " + TotalLines);
            builder.AppendLine("Total Discount Excl. GST: " + TotalDiscount);
            builder.AppendLine("Freight Excl. GST: " + TaxExclusiveFreight);
            builder.AppendLine("Freight Inc. GST: " + _taxInclusiveFreight);
            builder.AppendLine("Total GST: " + TotalTax);
            builder.AppendLine("Rounding: " + Rounding);
            builder.AppendLine("Total Amount Incl. GST: " + TotalAmount);

            return builder.ToString();
        }

        public override bool Equals(object? obj)
        {
            if (obj == null) return false;
            if (obj is not InvoiceCTB invoice) return false;
            return Equals(invoice);
        }

        public bool Equals(InvoiceCTB invoice)
        {
            if (invoice == null) return false;

            if (!InvoiceNumber.Equals(invoice.InvoiceNumber)
                || !SupplierABN.Equals(invoice.SupplierABN)
                || TotalAmount != invoice.TotalAmount)
                return false;

            if (InvoiceDetails == null && invoice.InvoiceDetails == null) return true;
            if (InvoiceDetails == null || invoice.InvoiceDetails == null) return false;
            if (InvoiceDetails.Count != invoice.InvoiceDetails.Count) return false;

            var countFlag = 0;
            for (int i = 0; i < InvoiceDetails.Count; i++)
            {
                var thisDetail = InvoiceDetails[i];
                var invDetail = invoice.InvoiceDetails[i];

                if (thisDetail == null || invDetail == null) countFlag++;
                else if (string.IsNullOrEmpty(thisDetail.Description) || string.IsNullOrEmpty(invDetail.Description)) countFlag++;
                else if (!thisDetail.Description.Equals(invDetail.Description)) countFlag++;
            }

            return (InvoiceDetails.Count > 10 && countFlag <= 2)
                || (InvoiceDetails.Count > 5 && countFlag <= 1)
                || (InvoiceDetails.Count <= 5 && countFlag == 0);
        }

        public override int GetHashCode() => HashCode.Combine(InvoiceNumber, SupplierABN, TotalAmount);

        public InvoiceCTB Clone() => (InvoiceCTB)MemberwiseClone();
    }
}
