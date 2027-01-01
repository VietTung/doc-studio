using System.Text.Json;
using DocumentExtraction.Domain.Shared.DataTransfer;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Mapping;
using DocumentExtraction.Domain.Regions;
using TaxSubtotal = DocumentExtraction.Domain.Documents.TaxSubtotal;

namespace DocumentExtraction.Domain.Entities
{
    public class Invoice : InvoiceDB
    {
        const int threeDecimalPlaces = 3;
        const int twoDecimalPlaces = 2;
        #region required fields

        public IList<LineItem> LineItems { get; set; }
        public decimal AdditionalFees { get; set; }
        // Summary-scope additional fee resolved into its exclusive / inclusive split (parallel to
        // TaxExclusiveFreight / TaxInclusiveFreight). Populated by the summary-scope handler in Finalize.
        public decimal TaxExclusiveAdditionalFee { get; set; }
        public decimal TaxInclusiveAdditionalFee { get; set; }
        /// <summary>The tax rate (percent) to reconcile with; null uses the country's standard rate. 0 is a rate, not "unset".</summary>
        public decimal? TaxRate { get; set; }
        public decimal CalculatedLinesTotal { get; set; }
        public int DecimalPoint { get; set; } = twoDecimalPlaces;
        public int DecimalPointQuantity { get; set; } = threeDecimalPlaces;
        public int DecimalPointUnitPrice { get; set; } = threeDecimalPlaces;
        public int DecimalPointDiscount { get; set; } = threeDecimalPlaces;
        public int DecimalPointSubtotal { get; set; } = twoDecimalPlaces;
        public int DecimalPointTax { get; set; } = threeDecimalPlaces;

        public string? FileUrl { get; set; }
        public DocumentType.Type DocType { get; set; }
        public string? AccountNumber => GetAccountNumber();
        public IList<SectionDetail<double>> AdditionalDetails { get; set; } = new List<SectionDetail<double>>();

        public new DateOnly DueDate
        {
            get
            {
                // Fallback logic: if PromisedDate is not set, use InvoiceDate
                return base.DueDate > DateOnly.MinValue
                    ? base.DueDate
                    : this.InvoiceDate;
            }
            set
            {
                base.DueDate = value;
            }
        }

        #endregion

        /// <summary>The totals as printed, set once before the first strategy runs; null until then.</summary>
        public PrintedTotals? Printed { get; private set; }

        /// <summary>Records the current totals as the printed ones. Later calls change nothing.</summary>
        public void KeepPrintedTotals() => Printed ??= PrintedTotals.From(this);

        /// <summary>The tax per rate as printed; null when the page does not list it, or the country has one rate.</summary>
        public IReadOnlyList<TaxSubtotal>? PrintedTaxSubtotals { get; set; }
        /// <summary>The tax per rate as calculated, and how it was rounded; null from a strategy that works with one rate.</summary>
        public IReadOnlyList<TaxSubtotal>? TaxSubtotals { get; set; }
        public TaxRoundingMethod? TaxRounding { get; set; }

        #region fields influenced by logic processing
        public bool IsDiscountPercentage { get; set; } = false;
        public bool IsDiscountIncludeAdditionalFee { get; set; } = false;
        public bool IsTaxIncludeAdditionalFee { get; set; } = true;
        public byte FreightTaxType { get; set; } = (byte)ApplicationConstant.FEE_TAX_TYPE.UNDEFINED;
        public byte AdditionalFeeTaxType { get; set; } = (byte)ApplicationConstant.FEE_TAX_TYPE.UNDEFINED;
        // Tax basis of the subtotal / line total (formerly IsTaxInclusive).
        public bool IsSubtotalTaxInclusive { get; set; }
        // Backward-compatible alias for serialization and existing consumers.
        public bool IsTaxInclusive { get => IsSubtotalTaxInclusive; set => IsSubtotalTaxInclusive = value; }
        public bool IsTaxExclusive => !IsSubtotalTaxInclusive;
        // Tax basis of the line-item unit price. Defaults to the subtotal basis, overridable via additional param.
        public bool? IsLineItemUnitPriceTaxInclusive { get; set; } = null;
        public bool EffectiveLineItemUnitPriceTaxInclusive => IsLineItemUnitPriceTaxInclusive ?? IsSubtotalTaxInclusive;
        // Special-tax (e.g. WET) basis of the line-item unit price. Defaults to false, overridable via additional param.
        public bool? IsLineItemUnitPriceSpecialTaxInclusive { get; set; } = null;
        public bool EffectiveLineItemUnitPriceSpecialTaxInclusive => IsLineItemUnitPriceSpecialTaxInclusive ?? false;
        public decimal DefaultMissingQuantity { get; set; } = 0.0m;
        public bool IsDiscountInUnitPrice { get; set; } = false;
        public bool ApplyTaxToAdditionalFees { get; set; } = false;
        public bool ApplyTaxToFreight { get; set; } = false;
        public bool IsAllowZeroUnitPrice { get; set; } = false;
        public bool IsAllowZeroQuantity { get; set; } = false;
        public bool IsDiscountAppliedAfterTax { get; set; } = false;
        public bool IsDiscountAppliedBeforeTax => !IsDiscountAppliedAfterTax;
        public bool IsLineTotalTaxExclusive { get; set; } = false;

        public string? FreightAsLineItemKeywords { get; set; }

        public string? DiscountLineItemKeywords { get; set; }

        public string? AdditionalFeeAsLineItemKeywords { get; set; }

        public bool IsAllowZeroLineTotal { get; set; } = false;

        #endregion
        public List<string> Abns = new List<string>();

        public byte GetTaxType(decimal taxExcValue, decimal taxIncValue)
        {
            if (Math.Abs(taxExcValue) < Math.Abs(taxIncValue)) return (byte)ApplicationConstant.FEE_TAX_TYPE.EXCLUSIVE;
            if (Math.Abs(taxExcValue) == Math.Abs(taxIncValue)) return (byte)ApplicationConstant.FEE_TAX_TYPE.NOTAX;
            return (byte)ApplicationConstant.FEE_TAX_TYPE.UNDEFINED;
        }

        public Invoice()
        {
            LineItems = new List<LineItem>();
        }

        public Invoice(Invoice invoice)
           : this(
               invoice.EmailAttachmentId,
               invoice.SupplierABN,
               invoice.CountryCode,
               invoice.DocType,
               invoice.ProcessStatus,
               invoice.InvoiceNumber,
               invoice.InvoiceDate,
               invoice.TotalAmount,
               invoice.LastUpdatedDateTime,
               invoice.CreateDate,
               invoice.InvoiceId,
               invoice.LineItems.Select(lineItem => new LineItem(lineItem)).ToList(),
               invoice.Memo,
               invoice.ResetDate,
               invoice.SubTotal,
               invoice.ReferenceNumber,
               invoice.SupplierName,
               invoice.OrderReferenceNumber,
               invoice.DueDate,
               invoice.BSB,
               invoice.BankAccount,
               invoice.Freight,
               invoice.DeliverTo,
               invoice.TaxExclusiveFreight,
               invoice.TaxInclusiveFreight,
               invoice.TaxRate,
               invoice.TotalTax,
               invoice.CalculatedLinesTotal,
               invoice.TotalDiscount,
               invoice.RoundingAmount,
               invoice.DecimalPoint,
               invoice.DecimalPointQuantity,
               invoice.DecimalPointUnitPrice,
               invoice.DecimalPointDiscount,
               invoice.DecimalPointSubtotal,
               invoice.DecimalPointTax,
               invoice.IsDiscountPercentage,
               invoice.IsDiscountIncludeAdditionalFee,
               invoice.IsTaxIncludeAdditionalFee,
               invoice.FreightTaxType,
               invoice.AdditionalFeeTaxType,
               invoice.IsTaxInclusive,
               invoice.Abns,
               invoice.AdditionalDetails,
               invoice.DefaultMissingQuantity,
               invoice.IsDiscountInUnitPrice,
               invoice.ApplyTaxToAdditionalFees,
               invoice.ApplyTaxToFreight,
               invoice.FileUrl,
               invoice.IsAllowZeroQuantity,
               invoice.IsAllowZeroUnitPrice,
               invoice.IsAllowZeroLineTotal,
               invoice.FreightAsLineItemKeywords,
               invoice.DiscountLineItemKeywords,
               invoice.AdditionalFeeAsLineItemKeywords,
               invoice.Confidence,
               invoice.IsProcessedUsingRawExtraction,
               invoice.IsDiscountAppliedAfterTax,
               invoice.AdditionalFees,
               invoice.Credit,
               invoice.CoreProcessorId,
               invoice.StampDuty,
               invoice.IsLineTotalTaxExclusive,
               invoice.UserNotes
           )
        {
            Printed = invoice.Printed;
            PrintedTaxSubtotals = invoice.PrintedTaxSubtotals;
            TaxSubtotals = invoice.TaxSubtotals;
            TaxRounding = invoice.TaxRounding;
        }

        public Invoice(Guid emailAttachmentId, string supplierABN, string countryCode, DocumentType.Type documentType, ProcessStatusType processStatus,
            string invoiceNumber, DateOnly invoiceDate, decimal totalAmount, DateTime lastUpdatedDateTime, DateTime createdDate, int invoiceId, IList<LineItem> lineItems,
            string? memo, DateTime? resetDate, decimal? subTotal, string? referenceNumber, string? supplierName, string? orderReferenceNumber, DateOnly dueDate, string? bSB,
            string? bankAccount, decimal freight, string? deliverTo, decimal taxExclusiveFreight, decimal taxInclusiveFreight, decimal? taxRate, decimal totalTax, decimal calculatedLinesTotal,
            decimal totalDiscount, decimal rounding, int decimalPoint, int decimalPointQuantity, int decimalPointUnitPrice, int decimalPointDiscount, int decimalPointSubtotal,
            int decimalPointTax, bool isDiscountPercentage, bool isDiscountIncludeAdditionalFee, bool isTaxIncludeAdditionalFee, byte freightTaxType, byte additionalFeeTaxType,
            bool isTaxInclusive, List<string> abns,
            IList<SectionDetail<double>> additionalDetails, decimal defaultMissingQty, bool isDiscountInUnitPrice, bool applyTaxToAdditionalfees, bool applyTaxToFreight, string? fileUrl,
            bool isAllowZeroQty, bool isAllowZeroUnitPrice, bool isAllowZeroLineTotal, string? freightLineItemKeywords, string? discountLineItemKeywords, string? additionalFeeAsLineItemKeywords, double confidence, bool isProcessedUsingRawExtraction, bool isDiscountAppliedAfterTax, decimal additionalFees,
            decimal credit, int? coreProcessorId, decimal stampDuty, bool isLineToalTaxExclusive, string? userNotes)
            : base(invoiceId, emailAttachmentId, supplierABN, countryCode, invoiceNumber, invoiceDate, createdDate, dueDate, lastUpdatedDateTime, subTotal, freight, taxExclusiveFreight, taxInclusiveFreight,
                  totalTax, totalDiscount, totalAmount, rounding, referenceNumber, supplierName, orderReferenceNumber, bSB, bankAccount, deliverTo, resetDate ?? TimezoneHelper.CurrentDateTime, processStatus,
                  memo, confidence, isProcessedUsingRawExtraction, credit, coreProcessorId, stampDuty, userNotes)
        {

            LineItems = lineItems;
            DocType = documentType;
            TaxRate = taxRate;
            CalculatedLinesTotal = calculatedLinesTotal;
            DecimalPoint = decimalPoint;
            DecimalPointQuantity = decimalPointQuantity;
            DecimalPointUnitPrice = decimalPointUnitPrice;
            DecimalPointDiscount = decimalPointDiscount;
            DecimalPointSubtotal = decimalPointSubtotal;
            DecimalPointTax = decimalPointTax;
            IsDiscountPercentage = isDiscountPercentage;
            IsDiscountIncludeAdditionalFee = isDiscountIncludeAdditionalFee;
            IsTaxIncludeAdditionalFee = isTaxIncludeAdditionalFee;
            FreightTaxType = freightTaxType;
            AdditionalFeeTaxType = additionalFeeTaxType;
            IsTaxInclusive = isTaxInclusive;
            Abns = abns;
            AdditionalDetails = additionalDetails;
            DefaultMissingQuantity = defaultMissingQty;
            IsDiscountInUnitPrice = isDiscountInUnitPrice;
            ApplyTaxToAdditionalFees = applyTaxToAdditionalfees;
            ApplyTaxToFreight = applyTaxToFreight;
            FileUrl = fileUrl;
            IsAllowZeroQuantity = isAllowZeroQty;
            IsAllowZeroUnitPrice = isAllowZeroUnitPrice;
            IsAllowZeroLineTotal = isAllowZeroLineTotal;
            FreightAsLineItemKeywords = freightLineItemKeywords;
            DiscountLineItemKeywords = discountLineItemKeywords;
            AdditionalFeeAsLineItemKeywords = additionalFeeAsLineItemKeywords;
            Confidence = confidence;
            IsDiscountAppliedAfterTax = isDiscountAppliedAfterTax;
            AdditionalFees = additionalFees;
            IsLineTotalTaxExclusive = isLineToalTaxExclusive;
        }





        #region implementation 


        private string RemoveSpecialCharacters(string input)
        {
            return new string(input.Where(c => char.IsLetterOrDigit(c)).ToArray());
        }

        private string? GetAccountNumber()
        {
            if (!string.IsNullOrEmpty(BSB) && !string.IsNullOrEmpty(BankAccount))
            {
                string cleanedBSB = RemoveSpecialCharacters(BSB);
                string cleanedAccountNumber = RemoveSpecialCharacters(BankAccount);
                return $"{cleanedBSB}{cleanedAccountNumber}";
            }
            return null;
        }

        
        #endregion
    }
}