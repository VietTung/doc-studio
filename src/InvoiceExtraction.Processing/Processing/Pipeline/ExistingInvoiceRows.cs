namespace InvoiceRipperV3.Contracts.Processing.Pipeline
{
    /// <summary>An Invoice row already saved for an attachment.</summary>
    public sealed record ExistingInvoiceRow(int InvoiceId, string? InvoiceNumber);

    /// <summary>
    /// The Invoice rows an attachment already has, claimed one by one as the invoices of a new run are saved, so a
    /// re-extract (whose processing message carries no InvoiceId), a re-process and a redelivered message update rows
    /// instead of adding new ones (2026-10-18; since <c>a920974</c> re-extract inserted a new row every time).
    /// <para>For each saved invoice, in order: the unclaimed row with the same invoice number; else the requested row
    /// (re-process's InvoiceId) if still unclaimed; else the next unclaimed row by id; else none (insert). Rows nobody
    /// claims are kept as they are (the user's decision) and reported by <see cref="Unclaimed"/> for the log.</para>
    /// One instance per attachment run, used sequentially.
    /// </summary>
    public sealed class ExistingInvoiceRows
    {
        private readonly List<ExistingInvoiceRow> _unclaimed;

        public ExistingInvoiceRows(IEnumerable<ExistingInvoiceRow> rows) =>
            _unclaimed = rows.OrderBy(r => r.InvoiceId).ToList();

        /// <summary>Rows no invoice of this run claimed.</summary>
        public IReadOnlyList<ExistingInvoiceRow> Unclaimed => _unclaimed;

        /// <summary>The row to update for an invoice with <paramref name="invoiceNumber"/>; null to insert a new one.</summary>
        public int? Claim(string? invoiceNumber, int? requestedId)
        {
            ExistingInvoiceRow? row = null;
            string number = (invoiceNumber ?? string.Empty).Trim();
            if (number.Length > 0)
                row = _unclaimed.FirstOrDefault(r => string.Equals((r.InvoiceNumber ?? string.Empty).Trim(), number, StringComparison.OrdinalIgnoreCase));
            row ??= requestedId is int id ? _unclaimed.FirstOrDefault(r => r.InvoiceId == id) : null;
            row ??= _unclaimed.FirstOrDefault();
            if (row == null) return null;
            _unclaimed.Remove(row);
            return row.InvoiceId;
        }
    }
}
