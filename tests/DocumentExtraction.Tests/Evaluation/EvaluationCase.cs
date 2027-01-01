namespace DocumentExtraction.Tests.Evaluation
{
    /// <summary>A line as printed: its total is on the document's own tax basis, after any line discount.</summary>
    public sealed record TrueLine(decimal Quantity, decimal Total);

    /// <summary>
    /// What a person reads on one document. Amounts of a credit note are positive, however they are printed: that is how
    /// the engine reports them.
    /// </summary>
    public sealed record TrueDocument(string Kind, string Number, DateOnly Date, decimal Tax, decimal Total, IReadOnlyList<TrueLine> Lines, bool TaxInclusive = false);

    /// <summary>One file with the right answer beside it.</summary>
    /// <param name="Country">Sent with the request, as the UI does; null leaves it to the document.</param>
    /// <param name="TaxRate">Null: the country's own on the document's date.</param>
    /// <param name="Layout">Groups the report: "table", "multi-page", "transposed", ...</param>
    /// <param name="Documents">Every document in the file; empty when there is nothing to extract.</param>
    /// <param name="ShouldAccept">
    /// False when a person has to look whatever is extracted: the printed figures contradict each other, or it is not a
    /// financial document.
    /// </param>
    /// <param name="KnownFalseAccept">The finding (F1, F2, ...) that explains why this case is accepted wrongly today; null when none is known.</param>
    public sealed record EvaluationCase(string Name, string? Country, int? TaxRate, string Layout, byte[] Pdf, IReadOnlyList<TrueDocument> Documents,
        bool ShouldAccept = true, string? KnownFalseAccept = null);
}
