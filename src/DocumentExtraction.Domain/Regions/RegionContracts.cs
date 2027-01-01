using System.Globalization;

namespace DocumentExtraction.Domain.Regions
{
    /// <summary>What is rounded: each line's tax, the tax of each rate, or the document's whole tax.</summary>
    public enum TaxRoundingScope { PerLine, PerRatePerDocument, DocumentTotal }

    public enum TaxRoundingMode { HalfUp, Down, Up }

    /// <summary>One way a seller may round. A document is right when any method its country allows gives the printed tax.</summary>
    public sealed record TaxRoundingMethod(TaxRoundingScope Scope, TaxRoundingMode Mode);

    /// <summary>A tax rate and the days it applies to.</summary>
    /// <param name="ValidFrom">Null when it was not looked up, or always applied.</param>
    /// <param name="ValidTo">The last day; null while it still applies.</param>
    /// <param name="IsExcise">A tax added to the price before the ordinary one (wine equalisation tax in Australia).</param>
    /// <param name="IsStandard">The rate of a line that says nothing else.</param>
    /// <param name="LineMarks">What a line prints to say it has this rate ("ZR"), beside the rate itself.</param>
    public sealed record TaxRateRule(string Code, decimal RatePercent, DateOnly? ValidFrom = null, DateOnly? ValidTo = null, bool IsExcise = false,
        bool IsStandard = false, string? SourceUrl = null, IReadOnlyList<string>? LineMarks = null)
    {
        public bool AppliesOn(DateOnly date) => (ValidFrom is not { } from || date >= from) && (ValidTo is not { } to || date <= to);
    }

    /// <param name="IsVerified">Its check digits are right. Without it the number only looks like one.</param>
    public sealed record TaxIdMatch(string Value, bool IsVerified);

    public interface ITaxIdScheme
    {
        /// <summary>As it is printed: "ABN".</summary>
        string Name { get; }
        /// <summary>The numbers of this form in a page's text, in order.</summary>
        IEnumerable<TaxIdMatch> FindIn(string text);
    }

    /// <summary>
    /// The words a country's documents use, added to the English ones. Every pack's words are active on every document: a
    /// word that means something else in another country does not belong here.
    /// </summary>
    /// <param name="Columns">Line-item field name to column headers.</param>
    /// <param name="Labels">Header field name ("InvoiceNumber", "TotalTax") to the labels before its value.</param>
    /// <param name="TableEnds">What the first row under the line items starts with.</param>
    public sealed record RegionWords(
        IReadOnlyDictionary<string, string[]> Columns,
        IReadOnlyDictionary<string, string[]> Labels,
        IReadOnlyList<string> TableEnds,
        IReadOnlyList<string> InvoiceTitles,
        IReadOnlyList<string> CreditNoteTitles,
        IReadOnlyList<string> StatementTitles);

    /// <summary>What has to be known about a country to read and check its documents. Data only: no pack contains logic.</summary>
    public interface IRegionPack
    {
        string Code { get; }
        string Name { get; }
        /// <summary>Other codes callers send for it.</summary>
        IReadOnlyList<string> Aliases { get; }
        CultureInfo Culture { get; }
        /// <summary>ISO 4217; null when it cannot be told.</summary>
        string? Currency { get; }
        int CurrencyDecimalPlaces { get; }
        ITaxIdScheme? TaxId { get; }
        /// <summary>Every rate, with its dates.</summary>
        IReadOnlyList<TaxRateRule> Rates { get; }
        IReadOnlyList<TaxRoundingMethod> AllowedRounding { get; }
        /// <summary>The unit a total to pay may be rounded to, up or down (0.05 in Singapore); null when it may not.</summary>
        decimal? CashRounding { get; }
        RegionWords? Words { get; }
        /// <summary>Patterns of what only this country's documents print: a currency code, a word of its language.</summary>
        IReadOnlyList<string> Hints { get; }
        /// <summary>The strategies to try, in order, by name. An unknown one stops the program at start.</summary>
        IReadOnlyList<string> StrategyIds { get; }
        /// <summary>Its documents are checked rate by rate, with the tax of each rate the page prints.</summary>
        bool TaxesByRate => StrategyIds.Contains("TaxByRate");
        /// <summary>True when its rates and rules were checked with the tax office; the report and the UI say so.</summary>
        bool IsResearched { get; }

        IReadOnlyList<TaxRateRule> RatesOn(DateOnly date) => Rates.Where(r => r.AppliesOn(date)).ToList();
        /// <summary>The standard rate on a day, 0 where there is none.</summary>
        decimal StandardRateOn(DateOnly date) => Rates.FirstOrDefault(r => r.IsStandard && r.AppliesOn(date))?.RatePercent ?? 0;
        /// <summary>The excise rate added on marked lines, 0 where there is none.</summary>
        decimal ExciseRateOn(DateOnly date) => Rates.FirstOrDefault(r => r.IsExcise && r.AppliesOn(date))?.RatePercent ?? 0;
    }
}