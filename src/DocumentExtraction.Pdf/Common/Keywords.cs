
using System.Collections.Generic;

namespace DocumentExtraction.Pdf.Common
{
    // used to figure out correct data when extracting text from PDF files
    public class InvoiceKeywords
    {
        public static string InvoiceNumber = "Invoice Number, Invoice No., Invoice #, Number";

        public static string SupplierABN = "A.B.N., A.B.N, ABN";

        public static string SupplierName = "Ltd, Limited";

        public static string InvoiceDate = "Invoice Date, Date";

        public static string ReferenceNumber = "Docket Number, Docket No, Docket #";

        public static string OrderNumber = "Purchase Order Number, PO Number, PO No.";

        public static string PromisedDate = "Promised Date, Due Date, Terms";

        public static string Telephone = "Telephone, Ph, Tel";

        public static string Fax = "Fax, Fx";

        public static string Email = "Email";

        public static string InvoiceDetails = "Qty, Quantity";

        public static string TotalAmountExclGST = "Sale Amount, Sub Total, Excl. GST";

        public static string FeightExclGST = "Freight";

        public static string TotalGST = "GST Amount, GST";

        public static string TotalAmountInclGST = "Incl. GST, Inc. GST, Total Amount";

        public static string TotalDiscount = "Total Discount";

        public static string Rounding = "Round, Rounding";

        public static string BSB = "BSB No., BSB";

        public static string BankAccount = "Account Number, Account, Acc, Acc#, Account No.";

        public static string DelieverTo = "Deliver To, Invoice To";

        public static string AdditionalFee = "Finance";
    }

    public class InvoiceDetailKeywords
    {
        public static string DocumentType = "Type, Description";
        public static string InvoiceDate = "Date, Doc Date, Transaction Date";

        public static string ItemNumber = "Code, No, Reference, Invoice, Invoice No, Activity";

        public static string Description = "Description, Product";

        public static string Quantity = "Quantity, Qty";

        public static string Unit = "UOM, Unit Pack, Unit";

        public static string Brand = "Brand";

        public static string UnitPrice = "Unit Price, Price";

        public static string Discount = "Discount, Disc";

        public static string SubTotal = "Total, Balance, Credit, Outstanding";

        public static string TaxAmount = "Tax, GST";

        public static string WetAmount = "WET, GW";

        public static string StockCategory = "Category, CAT";
    }

    public class InvoiceApplicationConstant
    {
        public static List<string> TaxKeyword = new List<string>() { "gst", "y", "*", "gw", "g", "x" };

        public static List<string> UOMs = new List<string>() { "kg", "pot", "bunch", "bag", "pn", "each", "tub", "tray", "punnet" };
    }
}
