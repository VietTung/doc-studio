using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;

namespace DocumentExtraction.Domain.Entities
{
    public class InvoiceDB 
    {
        public enum ProcessStatusType
        {
            Created = 0,
            Processing = 1,
            Processed = 2,
            ProcessFailed = 3,
            Sending = 4,
            Sent = 5,
            SentFailed = 6,
            NoABN = 7,
            NoTemplate = 8,
            NoMailbox = 9,
            RoundingError = 10,
            AutoProcessed = 11,
            NoSupplierFound = 12,
            ReExtracting = 13,
            ReProcessing = 14,
        }

        public int InvoiceId { get; set; }
        public Guid EmailAttachmentId { get; set; } = Guid.Empty;
        public string SupplierABN { get; set; } = string.Empty;
        public string CountryCode { get; set; } = ApplicationConstant.COUNTRY_CODES.AUSTRALIA;
        public string InvoiceNumber { get; set; } = string.Empty;
        public DateOnly InvoiceDate { get; set; }
        public DateTime CreateDate { get; set; } = TimezoneHelper.CurrentDateTime;
        public DateOnly DueDate { get; set; }
        public DateTime LastUpdatedDateTime { get; set; } = TimezoneHelper.CurrentDateTime;
        public decimal? SubTotal { get; set; }
        public decimal Freight { get; set; }
        public decimal TaxExclusiveFreight { get; set; }
        public decimal TaxInclusiveFreight { get; set; }
        public decimal TotalTax { get; set; }
        //public double TotalSpecialTax { get; set; }
        public decimal TotalDiscount { get; set; }
        public decimal TotalAmount { get; set; }

        /// <summary>
        /// rounding amount (LinesTotal - TotalDiscount + AdditionalFees + TotalTax - TotalAmount)
        /// </summary>
        public decimal RoundingAmount { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? SupplierName { get; set; }
        public string? OrderReferenceNumber { get; set; }
        public string? BSB { get; set; }
        public string? BankAccount { get; set; }
        public string? DeliverTo { get; set; }
        public DateTime? ResetDate { get; set; }
        public ProcessStatusType ProcessStatus { get; set; }
        public string? Memo { get; set; }
        public bool IsProcessedUsingRawExtraction { get; set; }
        public double Confidence { get; set; } = 0.0;
        public decimal Credit { get; set; }
        public decimal StampDuty { get; set; }
        public string? UserNotes { get; set; }

        public int? CoreProcessorId { get; set; }
        public InvoiceDB()
        {
        }

        public InvoiceDB(int invoiceId, Guid emailAttachmentId, string supplierABN, string countryCode, string invoiceNumber, DateOnly invoiceDate, DateTime createdDate, DateOnly dueDate, DateTime lastUpdatedDateTime, decimal? subTotal, decimal freight, decimal taxExclusiveFreight, decimal taxInclusiveFreight, decimal totalTax, decimal totalDiscount, decimal totalAmount, decimal rounding, string? referenceNumber, string? supplierName, string? orderReferenceNumber, string? bSB, string? bankAccount, string? deliverTo, DateTime? resetDate, ProcessStatusType processStatus, string? memo, double confidence, bool isProcessedUsingRawExtraction, decimal credit, int? coreProcessorId, decimal stampDuty, string? userNotes)
        {
            InvoiceId = invoiceId;
            EmailAttachmentId = emailAttachmentId;
            SupplierABN = supplierABN;
            CountryCode = countryCode;
            InvoiceNumber = invoiceNumber;
            InvoiceDate = invoiceDate;
            CreateDate = createdDate;
            DueDate = dueDate;
            LastUpdatedDateTime = lastUpdatedDateTime;
            SubTotal = subTotal;
            Freight = freight;
            TaxExclusiveFreight = taxExclusiveFreight;
            TaxInclusiveFreight = taxInclusiveFreight;
            TotalTax = totalTax;
            TotalDiscount = totalDiscount;
            TotalAmount = totalAmount;
            RoundingAmount = rounding;
            ReferenceNumber = referenceNumber;
            SupplierName = supplierName;
            OrderReferenceNumber = orderReferenceNumber;
            BSB = bSB;
            BankAccount = bankAccount;
            DeliverTo = deliverTo;
            ResetDate = resetDate;
            ProcessStatus = processStatus;
            Memo = memo;
            Confidence = confidence;
            IsProcessedUsingRawExtraction = isProcessedUsingRawExtraction;
            Credit = credit;
            CoreProcessorId = coreProcessorId;
            StampDuty = stampDuty;
            UserNotes = userNotes;
        }
    }
}
