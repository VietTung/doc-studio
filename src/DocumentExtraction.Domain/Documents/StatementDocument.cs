using System.Text.Json.Serialization;

namespace DocumentExtraction.Domain.Documents
{
    // A printed "balance brought forward" row is the opening balance, not an entry: the balance check would count it twice.
    [JsonConverter(typeof(JsonStringEnumConverter<StatementEntryType>))]
    public enum StatementEntryType { Invoice, CreditNote, Payment, Adjustment, Other }

    public sealed record AgingSummary(decimal? Current, decimal? Days30, decimal? Days60, decimal? Days90Plus);

    /// <param name="Amount">Signed: charges are positive, credits and payments negative.</param>
    public sealed record StatementEntry(
        StatementEntryType Type,
        Extracted<string>? DocNumber,
        Extracted<DateOnly>? Date,
        Extracted<DateOnly>? DueDate,
        Extracted<decimal> Amount,
        Extracted<decimal>? RunningBalance,
        string? Reference = null);

    /// <summary>A statement of account. Its entries are not read yet, so one always goes to review.</summary>
    public sealed record StatementDocument : ExtractedDocument
    {
        public string? AccountNumber { get; init; }
        public Extracted<DateOnly>? StatementDate { get; init; }
        public ServicePeriod? Period { get; init; }
        public Extracted<decimal>? OpeningBalance { get; init; }
        public Extracted<decimal>? ClosingBalance { get; init; }
        public AgingSummary? Aging { get; init; }
        public IReadOnlyList<StatementEntry> Entries { get; init; } = Array.Empty<StatementEntry>();
    }
}
