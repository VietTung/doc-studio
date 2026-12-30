using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using InvoiceRipperV3.Shared.Helpers;

namespace InvoiceRipperV3.Domain.Mapping
{
    /// <summary>
    /// The value shape a target field is expected to carry. Ported (and trimmed to the AI-extraction-relevant subset)
    /// from the legacy InvoiceRipper.Template.SectionDataFormat.
    /// </summary>
    public enum FieldFormat
    {
        Text,
        Number,
        Currency,
        Date
    }

    /// <summary>
    /// Curated regex presets carried over from the legacy InvoiceRipper.KeywordMapper.EnumOptions.RegexPattern
    /// knowledge base (the [Description] syntaxes), expressed as the unified
    /// <see cref="InvoiceRipperV3.Shared.Helpers.RegexPattern"/>.
    /// </summary>
    public static class FieldPatterns
    {
        public static readonly RegexPattern Currency = new(RegexPatternType.Currency, "Currency", @"\-?\$?(\d*\,)*\d+(\.{1,}\d+)");
        public static readonly RegexPattern Number = new(RegexPatternType.Number, "Number", @"\-?\$?(\d*\,)*\d+\.?\d*");
        public static readonly RegexPattern Date = new(RegexPatternType.Date, "Date", @"\d{1,2}(?:\/|\-|\s)(?:\d{1,2}|\S{3})(?:\/|\-|\s)(?:\d{2}){1,2}");
        public static readonly RegexPattern Anything = new(RegexPatternType.Text, "Anything", @".*");
    }

    /// <summary>
    /// The outcome of validating a raw extracted value against a <see cref="FieldSpec"/>.
    /// </summary>
    public sealed class FieldMatch
    {
        public bool IsAccepted { get; }
        public string RawValue { get; }
        /// <summary>The regex-extracted portion of the value (or the raw value when no expected pattern is configured).</summary>
        public string ExtractedValue { get; }
        /// <summary>Description of the expected pattern that accepted the value, or null (keyword-only / rejected).</summary>
        public string? MatchedPattern { get; }
        /// <summary>0.0 (rejected) .. 1.0 (matched an expected pattern). Keyword-only acceptance scores 0.5.</summary>
        public double Confidence { get; }
        public string? RejectReason { get; }

        private FieldMatch(bool accepted, string raw, string extracted, string? matchedPattern, double confidence, string? reason)
        {
            IsAccepted = accepted;
            RawValue = raw;
            ExtractedValue = extracted;
            MatchedPattern = matchedPattern;
            Confidence = confidence;
            RejectReason = reason;
        }

        public static FieldMatch Accepted(string raw, string extracted, string? matchedPattern, double confidence)
            => new(true, raw, extracted, matchedPattern, confidence, null);

        public static FieldMatch Rejected(string raw, string reason)
            => new(false, raw, string.Empty, null, 0.0, reason);
    }

    /// <summary>
    /// Declarative extraction/validation spec for a single target field, capturing the knowledge the legacy
    /// InvoiceRipper Section / InvoiceSection classes held per field: the column-header keywords, the value's
    /// data format and decimal precision, and (crucially) the expected / unexpected regex the value must / must not
    /// match. Unlike the legacy classes this carries NO OCR / spatial concerns - AI structured extraction obviates
    /// coordinates, search directions and OCR options.
    ///
    /// This is additive: it does not yet drive <see cref="LineItemMapper"/> / <see cref="InvoiceMapper"/>. It is the
    /// foundation the column-to-property assignment (see docs/mapping-layer-separation.md) will consume, and the home
    /// the flat keyword lists will migrate into.
    /// </summary>
    public sealed class FieldSpec
    {
        /// <summary>Target property this field maps to, e.g. "InvoiceTotal", "LineItemUnitPrice".</summary>
        public string Name { get; }
        public FieldFormat Format { get; }
        /// <summary>Column-header keywords (contain-match, case-insensitive), matched against the extracted column name.</summary>
        public IReadOnlyList<string> Keywords { get; }
        /// <summary>
        /// <see cref="Keywords"/> pre-normalised (lowercase, alphanumerics only) and index-aligned, computed once at
        /// construction so <see cref="ColumnMatcher"/>'s fuzzy tier does not re-normalise the keyword set on every
        /// column it grades (the grading path is allocation-bound).
        /// </summary>
        public IReadOnlyList<string> NormalizedKeywords { get; }
        /// <summary>The value must match one of these to be accepted; the matched portion is extracted.</summary>
        public IReadOnlyList<RegexPattern> ExpectedPatterns { get; }
        /// <summary>If the value matches any of these it is rejected outright (checked before expected).</summary>
        public IReadOnlyList<RegexPattern> UnexpectedPatterns { get; }
        /// <summary>Decimal precision for numeric fields; null => use the invoice-level default.</summary>
        public int? DecimalPoint { get; }

        public FieldSpec(
            string name,
            FieldFormat format,
            IReadOnlyList<string> keywords,
            IReadOnlyList<RegexPattern>? expectedPatterns = null,
            IReadOnlyList<RegexPattern>? unexpectedPatterns = null,
            int? decimalPoint = null)
        {
            Name = name;
            Format = format;
            Keywords = keywords ?? Array.Empty<string>();
            NormalizedKeywords = BuildNormalized(Keywords);
            ExpectedPatterns = expectedPatterns ?? DefaultExpectedFor(format);
            UnexpectedPatterns = unexpectedPatterns ?? Array.Empty<RegexPattern>();
            DecimalPoint = decimalPoint;
        }

        /// <summary>
        /// Returns a copy of this spec with a different keyword set (all other facets - format, patterns, precision -
        /// preserved). Used by <see cref="FieldSpecSetBuilder"/> to fold per-supplier column overrides into a
        /// per-invoice spec set without mutating the shared <see cref="FieldSpecCatalog"/> instances.
        /// </summary>
        public FieldSpec WithKeywords(IReadOnlyList<string> keywords)
            => new FieldSpec(Name, Format, keywords, ExpectedPatterns, UnexpectedPatterns, DecimalPoint);

        private static IReadOnlyList<string> BuildNormalized(IReadOnlyList<string> keywords)
        {
            var normalized = new string[keywords.Count];
            for (int i = 0; i < keywords.Count; i++)
            {
                normalized[i] = ColumnMatcher.Normalize(keywords[i]);
            }
            return normalized;
        }

        /// <summary>
        /// True when <paramref name="columnName"/> (a normalised extracted column header) matches one of this field's
        /// keywords. Contain-match, case-insensitive - parity with the legacy keyword matching.
        /// </summary>
        public bool MatchesColumn(string? columnName)
        {
            if (string.IsNullOrWhiteSpace(columnName)) return false;
            return Keywords.Any(k => columnName.Contains(k, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Validates a raw extracted value against this field's patterns, mirroring the legacy Section.SearchValue
        /// order: reject on any unexpected pattern, then accept + extract on the first expected pattern. With no
        /// expected patterns configured (free text) the value is accepted as-is at reduced confidence.
        /// </summary>
        public FieldMatch Validate(string? rawValue)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                return FieldMatch.Rejected(rawValue ?? string.Empty, "empty value");
            }

            string value = rawValue.Trim();

            foreach (var pattern in UnexpectedPatterns)
            {
                if (IsMatch(value, pattern))
                {
                    return FieldMatch.Rejected(value, $"matched unexpected pattern '{pattern.Desc}'");
                }
            }

            if (ExpectedPatterns.Count > 0)
            {
                foreach (var pattern in ExpectedPatterns)
                {
                    string extracted = Extract(value, pattern);
                    if (!string.IsNullOrEmpty(extracted))
                    {
                        return FieldMatch.Accepted(value, extracted, pattern.Desc, confidence: 1.0);
                    }
                }
                return FieldMatch.Rejected(value, "no expected pattern matched");
            }

            // No value validation configured: keyword match alone accepts, at reduced confidence.
            return FieldMatch.Accepted(value, value, matchedPattern: null, confidence: 0.5);
        }

        private static IReadOnlyList<RegexPattern> DefaultExpectedFor(FieldFormat format) => format switch
        {
            FieldFormat.Currency => new[] { FieldPatterns.Currency },
            FieldFormat.Number => new[] { FieldPatterns.Number },
            FieldFormat.Date => new[] { FieldPatterns.Date },
            _ => Array.Empty<RegexPattern>()
        };

        // Each distinct (syntax, options) is parsed into a Regex exactly once and reused, so validation cost is a
        // per-Match scan rather than a re-parse - and it stays robust past .NET's static-Regex cache limit (15) if
        // per-supplier custom patterns proliferate. Interpreted (not RegexOptions.Compiled) to avoid JIT startup cost,
        // which wins for many short inputs.
        private static readonly ConcurrentDictionary<(string Syntax, RegexOptions Options), Regex> RegexCache = new();

        private static Regex GetRegex(RegexPattern pattern)
            => RegexCache.GetOrAdd((pattern.Syntax, ToOptions(pattern)), key => new Regex(key.Syntax, key.Options));

        private static bool IsMatch(string value, RegexPattern pattern)
            => GetRegex(pattern).IsMatch(value);

        private static string Extract(string value, RegexPattern pattern)
        {
            var match = GetRegex(pattern).Match(value);
            return match.Success ? match.Value.Trim() : string.Empty;
        }

        private static RegexOptions ToOptions(RegexPattern pattern)
        {
            var options = RegexOptions.None;
            if (pattern.OptionIgnoreCase ?? true) options |= RegexOptions.IgnoreCase;
            if (pattern.OptionRightToLeft ?? true) options |= RegexOptions.RightToLeft;
            return options;
        }
    }
}
