namespace InvoiceRipperV3.Contracts.Processing.Core
{
    /// <summary>
    /// Intended for tax-EXCLUSIVE invoices that expose no line-item subtotal column. Currently a stub: it does not
    /// override <see cref="BaseLogicClass.Execute"/>, so it falls through to the base no-op and performs NO per-line
    /// recalculation - line items keep their raw extracted values and only <see cref="BaseLogicClass.Finalize"/> runs.
    /// The exclusive "derive unit price / quantity" mathwork for this case is not yet implemented here.
    /// </summary>
    public class TaxExclusiveNoSubtotal : BaseLogicClass
    {

    }
}
