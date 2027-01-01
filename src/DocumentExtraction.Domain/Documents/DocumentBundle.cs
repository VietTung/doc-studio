using System.Text.Json.Serialization;

namespace DocumentExtraction.Domain.Documents
{
    /// <summary>What happens to a document next.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<GateDecision>))]
    public enum GateDecision { Accepted, AcceptedNeedsConfirmation, EscalateToAi, ManualReview, Ignored }

    /// <summary>The checks a document has to pass to be accepted without a person looking.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<AcceptanceCheck>))]
    public enum AcceptanceCheck
    {
        /// <summary>Something was read at all.</summary>
        NothingExtracted,
        /// <summary>A strategy balanced the figures.</summary>
        Reconciled,
        /// <summary>The processing confidence is high enough.</summary>
        Confidence,
        /// <summary>The total printed on the page was read, and the result agrees with it.</summary>
        PageTotal,
        /// <summary>The result agrees with the tax printed on the page, when one was read.</summary>
        PageTax,
        /// <summary>No line item seen on the page is missing.</summary>
        LineCount,
        /// <summary>Every line agrees with the quantity, price and total printed on it.</summary>
        LineFigures,
        /// <summary>The document says what it is.</summary>
        KnownKind,
        /// <summary>A statement's entries lead from its opening to its closing balance.</summary>
        StatementBalance,
        /// <summary>The pages tell clearly where the document starts and ends.</summary>
        DocumentBoundary,
        /// <summary>The printed tax rates were in force on the document's date, and the tax of each follows from the lines.</summary>
        TaxRates,
        /// <summary>It is clear which country's date order and tax the document has.</summary>
        Region,
    }

    /// <param name="Message">For a person: may name the figures.</param>
    /// <param name="Fields">The fields to read again. Safe to pass to a reader: no expected values.</param>
    public sealed record CheckFailure(AcceptanceCheck Check, string Message, IReadOnlyList<string> Fields);

    /// <summary>One step of how a decision was reached, in order.</summary>
    public sealed record DecisionTrace(string Step, bool Passed, string Detail);

    /// <summary>The pages of one document within a file.</summary>
    /// <param name="IsImageBased">None of its pages has text: a scan.</param>
    public sealed record DocumentSegment(int SegmentIndex, PageRange Pages, DocumentKind PredictedKind, string? DetectedRegionCode, bool IsImageBased,
        IReadOnlyList<string> Signals);

    /// <summary>One document's way through the pipeline.</summary>
    /// <param name="Document">As printed; null when nothing could be read.</param>
    /// <param name="Reconciliation">Null when there was nothing to reconcile, and for a statement.</param>
    /// <param name="Statement">A statement's own check; null for other documents and for a statement without entries.</param>
    public sealed record DocumentPipelineResult(int SegmentIndex, ExtractedDocument? Document, ReconciliationResult? Reconciliation, GateDecision Decision,
        IReadOnlyList<CheckFailure> Failures, IReadOnlyList<DecisionTrace> Trace, StatementReconciliation? Statement = null);

    /// <summary>Everything found in one file.</summary>
    public sealed record DocumentBundle(string FileName, int TotalPages, IReadOnlyList<DocumentSegment> Segments, IReadOnlyList<DocumentPipelineResult> Results);
}
