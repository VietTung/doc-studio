using DocumentExtraction.Domain.Entities;
using DocumentExtraction.Domain.Shared.Helpers;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// Field-level comparison of two mapped invoices (greedy legacy vs assignment) for shadow-mode diagnostics. Logs
    /// only the fields that differ, at info level, so the harvested report is the real divergence set to quantify
    /// before the assignment path is switched on. Values are compared by string form - cheap and type-agnostic; this
    /// runs only in the opt-in shadow mode, never on the hot legacy path.
    /// </summary>
    internal static class MappingDivergence
    {
        public static void Write(LogHelper log, Invoice legacy, Invoice assigner)
        {
            int diffs = 0;

            diffs += Cmp(log, "InvoiceNumber", legacy.InvoiceNumber, assigner.InvoiceNumber);
            diffs += Cmp(log, "SupplierName", legacy.SupplierName, assigner.SupplierName);
            diffs += Cmp(log, "SupplierABN", legacy.SupplierABN, assigner.SupplierABN);
            diffs += Cmp(log, "InvoiceDate", legacy.InvoiceDate, assigner.InvoiceDate);
            diffs += Cmp(log, "DueDate", legacy.DueDate, assigner.DueDate);
            diffs += Cmp(log, "DocType", legacy.DocType, assigner.DocType);
            diffs += Cmp(log, "TotalAmount", legacy.TotalAmount, assigner.TotalAmount);
            diffs += Cmp(log, "SubTotal", legacy.SubTotal, assigner.SubTotal);
            diffs += Cmp(log, "TotalTax", legacy.TotalTax, assigner.TotalTax);
            diffs += Cmp(log, "Freight", legacy.Freight, assigner.Freight);
            diffs += Cmp(log, "AdditionalFees", legacy.AdditionalFees, assigner.AdditionalFees);
            diffs += Cmp(log, "TotalDiscount", legacy.TotalDiscount, assigner.TotalDiscount);
            diffs += Cmp(log, "Credit", legacy.Credit, assigner.Credit);
            diffs += Cmp(log, "StampDuty", legacy.StampDuty, assigner.StampDuty);
            diffs += Cmp(log, "BSB", legacy.BSB, assigner.BSB);
            diffs += Cmp(log, "BankAccount", legacy.BankAccount, assigner.BankAccount);
            diffs += Cmp(log, "ReferenceNumber", legacy.ReferenceNumber, assigner.ReferenceNumber);
            diffs += Cmp(log, "OrderReferenceNumber", legacy.OrderReferenceNumber, assigner.OrderReferenceNumber);

            int legacyCount = legacy.LineItems?.Count ?? 0;
            int assignerCount = assigner.LineItems?.Count ?? 0;
            if (legacyCount != assignerCount)
            {
                log.AppendWarning($"LineItems.Count: legacy='{legacyCount}' assigner='{assignerCount}'");
                diffs++;
            }
            else
            {
                for (int i = 0; i < legacyCount; i++)
                {
                    diffs += CompareLine(log, i, legacy.LineItems![i], assigner.LineItems![i]);
                }
            }

            log.AppendInfo(diffs == 0 ? "no divergences" : $"{diffs} field(s) diverged");
        }

        private static int CompareLine(LogHelper log, int index, LineItem legacy, LineItem assigner)
        {
            int diffs = 0;
            using (log.BeginScope($"Line[{index}]"))
            {
                diffs += Cmp(log, "Description", legacy.Description, assigner.Description);
                diffs += Cmp(log, "ProductCode", legacy.ProductCode, assigner.ProductCode);
                diffs += Cmp(log, "UnitPrice", legacy.UnitPrice, assigner.UnitPrice);
                diffs += Cmp(log, "LineTotal", legacy.LineTotal, assigner.LineTotal);
                diffs += Cmp(log, "Quantity", legacy.SectionQuantity?.Value, assigner.SectionQuantity?.Value);
                diffs += Cmp(log, "Tax", legacy.Tax, assigner.Tax);
                diffs += Cmp(log, "HasTax", legacy.HasTax, assigner.HasTax);
            }
            return diffs;
        }

        private static int Cmp(LogHelper log, string field, object? legacy, object? assigner)
        {
            string a = legacy?.ToString() ?? "(null)";
            string b = assigner?.ToString() ?? "(null)";
            if (string.Equals(a, b, StringComparison.Ordinal))
            {
                return 0;
            }
            log.AppendWarning($"{field}: legacy='{a}' assigner='{b}'");
            return 1;
        }
    }
}
