using DocumentExtraction.Domain.Entities;

namespace DocumentExtraction.Domain.DataTransfer
{
    /// <summary>
    /// Invoice DTO which handle exposed properties when sending data to client

    public class InvoiceDTO : InvoiceDB
    {
        /// <summary>The invoice comes from a batch test (its email's IsTest; SearchInvoice 1.50).</summary>
        public bool IsTest { get; set; }

        public DocumentType.Type DocType { get; set; }
        public string? FileName { get; set; }
        public string? OriginalFileName { get; set; }
        public string? FromEmail { get; set; }
        public string? ToEmail { get; set; }
        public IEnumerable<LineItemDTO> LineItems { get; set; }
        public string AttachmentFileName => string.Format("{0}{1}", (Path.GetFileNameWithoutExtension(FileName) ?? "NA").ToLower(), Path.GetExtension(OriginalFileName));
        public string ExtractionFileName => string.Format("{0}{1}", Path.GetFileNameWithoutExtension(FileName), ".json").ToLower();
        public string EmailSubject { get; set; } = string.Empty;

        public InvoiceDTO(string? fileName, string? originalFileName, string? fromEmail, string? toEmail, IEnumerable<LineItemDTO> lineItems, string emailSubject)
        {
            FileName = fileName;
            OriginalFileName = originalFileName;
            FromEmail = fromEmail;
            ToEmail = toEmail;
            LineItems = lineItems;
            EmailSubject = emailSubject;
        }


        public InvoiceDTO(Invoice invoice, string? fileName = null, string? originalFileName = null, string? fromEmail = null, string? toEmail = null)
        {
            InvoiceId = invoice.InvoiceId;
            EmailAttachmentId = invoice.EmailAttachmentId;
            SupplierABN = invoice.SupplierABN;
            CountryCode = invoice.CountryCode;
            DocType = invoice.DocType;
            InvoiceNumber = invoice.InvoiceNumber;
            InvoiceDate = invoice.InvoiceDate;
            CreateDate = invoice.CreateDate;
            DueDate = invoice.DueDate;
            LastUpdatedDateTime = invoice.LastUpdatedDateTime;
            SubTotal = invoice.SubTotal;
            Freight = invoice.Freight;
            TaxExclusiveFreight = invoice.TaxExclusiveFreight;
            TaxInclusiveFreight = invoice.TaxInclusiveFreight;
            TotalTax = invoice.TotalTax;
            TotalDiscount = invoice.TotalDiscount;
            TotalAmount = invoice.TotalAmount;
            RoundingAmount = invoice.RoundingAmount;
            ReferenceNumber = invoice.ReferenceNumber;
            SupplierName = invoice.SupplierName;
            OrderReferenceNumber = invoice.OrderReferenceNumber;
            BSB = invoice.BSB;
            BankAccount = invoice.BankAccount;
            DeliverTo = invoice.DeliverTo;
            ResetDate = invoice.ResetDate;
            ProcessStatus = invoice.ProcessStatus;
            Memo = invoice.Memo;
            Confidence = invoice.Confidence;
            IsProcessedUsingRawExtraction = invoice.IsProcessedUsingRawExtraction;
            LineItems = invoice.LineItems.Select(x => new LineItemDTO(x)).ToList();
            FileName = fileName;
            OriginalFileName = originalFileName;
            FromEmail = fromEmail;
            ToEmail = toEmail;
        }
        public InvoiceDTO(int invoiceId, Guid emailAttachmentId, string supplierABN, string countryCode, string invoiceNumber, DateOnly invoiceDate, DateTime createdDate, DateOnly dueDate,
            DateTime lastUpdatedDateTime, decimal? subTotal, decimal freight, decimal taxExclusiveFreight, decimal taxInclusiveFreight, decimal totalTax, decimal totalDiscount, decimal totalAmount,
            decimal rounding, string? referenceNumber, string? supplierName, string? orderReferenceNumber, string? bSB, string? bankAccount, string? deliverTo, DateTime? resetDate, ProcessStatusType processStatus,
            string? memo, double confidence, bool isProcessedUsingRawExtraction, decimal credit, int? coreProcessorId, decimal stampDuty, string? userNotes)
            : base(invoiceId, emailAttachmentId, supplierABN, countryCode, invoiceNumber, invoiceDate, createdDate, dueDate, lastUpdatedDateTime, subTotal, freight,
              taxExclusiveFreight, taxInclusiveFreight, totalTax, totalDiscount, totalAmount, rounding, referenceNumber, supplierName, orderReferenceNumber,
              bSB, bankAccount, deliverTo, resetDate, processStatus, memo, confidence, isProcessedUsingRawExtraction, credit, coreProcessorId, stampDuty, userNotes)
        {

            LineItems = new List<LineItemDTO>();
        }

        public InvoiceDTO()
        {
            LineItems = new List<LineItemDTO>();
        }

    }
}
