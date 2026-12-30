using System;

namespace DocumentExtraction.Domain.Entities
{
    public class SupplierFieldMapper
    {
        public int? Id { get; set; }
        public string? InvoiceNumber { get; set; }
        public string KeyField { get; set; } 
        public string? SupplierName { get; set; }
        public string? SupplierAddress { get; set; }
        public string? SubTotal { get; set; }
        public string? Total { get; set; }
        public string? InvoiceFreight { get; set; }
        public string? InvoiceAdditionalFees { get; set; }
        public string? InvoiceDiscount { get; set; }
        public string? InvoiceTax { get; set; }
        public bool IsInvoiceDiscountInPercentage { get; set; }
        public string? BSB { get; set; }
        public string? AccountNumber { get; set; }
        public string? ProductCode { get; set; }
        public string? Quantity { get; set; }
        public string? UnitPrice { get; set; }
        public string? Description { get; set; }
        public string? LineItemAdditionalFees { get; set; }
        public string? Brand { get; set; }
        public string? LineItemFreight { get; set; }
        public string? Measurement { get; set; }
        public string? Category { get; set; }
        public string? LineTotal { get; set; }
        public string? LineItemSpecialTax { get; set; }
        public string? LineItemDiscount { get; set; }
        public string? LineItemTax { get; set; }
        public bool IsLineItemDiscountInPercentage { get; set; }
        public bool IsLineItemTaxInPercentage { get; set; }
        public string? InvoiceSpecialTax { get; set; }
        public string? WeightOrVolume { get; set; } 
        public string? CustomCode { get; set; }
        public string? InvoiceReference { get; set; }
        public string? PurchaseOrderReference { get; set; }
        public bool IsUpdatedFromV3 { get; set; }
        public DateTime CreatedDateTime { get; set; }
        public DateTime UpdatedDateTime { get; set; }

        public string? AttachmentReference { get; set; }

        public SupplierFieldMapper()
        {
            KeyField = string.Empty;
        }

        public SupplierFieldMapper(
            int? id,
            string? invoiceNumber,
            string keyField,
            string? supplierName,
            string? supplierAddress,
            string? subTotal,
            string? total,
            string? invoiceFreight,
            string? invoiceAdditionalFees,
            string? invoiceDiscount,
            string? invoiceTax,
            bool isInvoiceDiscountInPercentage,
            string? bsb,
            string? accountNumber,
            string? productCode,
            string? quantity,
            string? unitPrice,
            string? description,
            string? lineItemAdditionalFees,
            string? brand,
            string? lineItemFreight,
            string? measurement,
            string? category,
            string? lineTotal,
            string? lineItemSpecialTax,
            string? lineItemDiscount,
            string? lineItemTax,
            bool isLineItemDiscountInPercentage,
            bool isLineItemTaxInPercentage,
            string? invoiceSpecialTax,
            string? weightOrVolume,
            string? customCode,
            bool isUpdatedFromV3,
            DateTime createdDateTime,
            DateTime updatedDateTime)
        {
            Id = id;
            InvoiceNumber = invoiceNumber;
            KeyField = keyField;
            SupplierName = supplierName;
            SupplierAddress = supplierAddress;
            SubTotal = subTotal;
            Total = total;
            InvoiceFreight = invoiceFreight;
            InvoiceAdditionalFees = invoiceAdditionalFees;
            InvoiceDiscount = invoiceDiscount;
            InvoiceTax = invoiceTax;
            IsInvoiceDiscountInPercentage = isInvoiceDiscountInPercentage;
            BSB = bsb;
            AccountNumber = accountNumber;
            ProductCode = productCode;
            Quantity = quantity;
            UnitPrice = unitPrice;
            Description = description;
            LineItemAdditionalFees = lineItemAdditionalFees;
            Brand = brand;
            LineItemFreight = lineItemFreight;
            Measurement = measurement;
            Category = category;
            LineTotal = lineTotal;
            LineItemSpecialTax = lineItemSpecialTax;
            LineItemDiscount = lineItemDiscount;
            LineItemTax = lineItemTax;
            IsLineItemDiscountInPercentage = isLineItemDiscountInPercentage;
            IsLineItemTaxInPercentage = isLineItemTaxInPercentage;
            InvoiceSpecialTax = invoiceSpecialTax;
            WeightOrVolume = weightOrVolume;
            CustomCode = customCode;
            IsUpdatedFromV3 = isUpdatedFromV3;
            CreatedDateTime = createdDateTime;
            UpdatedDateTime = updatedDateTime;
        }
    }
}