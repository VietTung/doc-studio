using System.Text.Json.Serialization;

namespace DocumentExtraction.Domain.Documents
{
    [JsonConverter(typeof(JsonStringEnumConverter<DocumentKind>))]
    public enum DocumentKind { Unknown = 0, Invoice = 1, CreditNote = 2, Statement = 3 }

    /// <summary>What read the document.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<ExtractionSource>))]
    public enum ExtractionSource
    {
        StructuredEInvoice,
        DeterministicEngine,
        DeterministicDetector,
        DeterministicTransposed,
        DeterministicService,
        DeterministicStatement,
        AiVision,
        AiText,
        PreRecordedDemo,
        Manual,
    }

    /// <summary>A box on a page, in PDF points from the bottom left.</summary>
    public sealed record Box(float X, float Y, float Width, float Height);

    /// <summary>Pages as a person counts them: the first is 1, the last is included.</summary>
    public sealed record PageRange(int StartPage, int EndPage)
    {
        public int Count => EndPage - StartPage + 1;
    }

    /// <summary>A value read from the document, and where. It is never changed afterwards.</summary>
    /// <param name="RawText">The text it was read from; null when the reader reports only the value.</param>
    /// <param name="Page">The page it is on, or the document's first page when the reader does not say.</param>
    public sealed record Extracted<T>(T Value, string? RawText, int Page, Box? Region = null);

    public sealed record Party(string? Name, string? TaxIdScheme, string? TaxIdValue);

    public sealed record ServicePeriod(DateOnly Start, DateOnly End);

    /// <summary>One document of a file, as printed. Reconciliation reads it and reports separately (<see cref="ReconciliationResult"/>).</summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(TransactionDocument), "transaction")]
    [JsonDerivedType(typeof(StatementDocument), "statement")]
    public abstract record ExtractedDocument
    {
        public Guid DocumentId { get; init; } = Guid.NewGuid();
        /// <summary>The kind its title names; Unknown when it prints none.</summary>
        public required DocumentKind Kind { get; init; }
        public required PageRange Pages { get; init; }
        public Party? Issuer { get; init; }
        public Party? Recipient { get; init; }
        /// <summary>ISO 4217; null when not known.</summary>
        public string? Currency { get; init; }
        public string? RegionCode { get; init; }
        public required ExtractionSource Source { get; init; }
    }
}
