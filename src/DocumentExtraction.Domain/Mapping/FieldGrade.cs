using DocumentExtraction.Domain.Shared.Helpers;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>
    /// How strongly an extracted column header matches a field's keyword set. Ordered by strength; the numeric weight
    /// lives in <see cref="FieldGrader"/>. (A future SupplierExact tier - a supplier-configured column header - would
    /// sit above <see cref="Exact"/>.)
    /// </summary>
    public enum ColumnMatchStrength
    {
        None = 0,
        /// <summary>Normalized fuzzy (Jaro-Winkler) match above threshold - the thin fallback for unseen near-misses.</summary>
        Fuzzy = 1,
        /// <summary>The column header contains a keyword as a substring.</summary>
        Contains = 2,
        /// <summary>The column header equals a keyword.</summary>
        Exact = 3
    }

    /// <summary>
    /// Layer-1 grade for a single (column -&gt; field) pairing: how confident we are that this column maps to this
    /// field carrying this value. Combines the keyword match strength with the value validation, so a mis-mapped
    /// column (right header, wrong-looking value) is vetoed. Feeds SectionDetail provenance and, downstream, the
    /// SoT grading (see docs/mapping-layer-separation.md).
    ///
    /// A <see langword="readonly struct"/> so the many transient grades produced per invoice (one per candidate
    /// column x field pairing) live in their list's backing array rather than each being a heap allocation - the
    /// grading path is allocation-bound. The human-readable <c>Reasons</c> were dropped off this hot path; the
    /// structured fields (<see cref="MatchStrength"/>, <see cref="MatchedKeyword"/>, <see cref="ValueMatch"/>)
    /// carry the same information for shadow-mode logging without the per-grade <c>List&lt;string&gt;</c> churn.
    /// </summary>
    public readonly struct FieldGrade
    {
        public FieldSpec Field { get; }
        public string Column { get; }
        public string? Value { get; }
        public ColumnMatchStrength MatchStrength { get; }
        public string? MatchedKeyword { get; }
        /// <summary>Numeric weight of <see cref="MatchStrength"/> (0 .. 1).</summary>
        public double MatchScore { get; }
        /// <summary>Value-validation confidence (0 rejected .. 0.5 keyword-only .. 1 pattern-matched); null when validation was gated out.</summary>
        public double ValueConfidence { get; }
        /// <summary>The full value-validation result, or null when validation was skipped (no keyword match).</summary>
        public FieldMatch? ValueMatch { get; }
        /// <summary>Final grade: MatchScore x ValueConfidence. Multiplicative, so a rejected value zeroes the pairing.</summary>
        public double Score { get; }

        /// <summary>A pairing worth considering for assignment.</summary>
        public bool IsCandidate => Score > 0.0;

        internal FieldGrade(FieldSpec field, string column, string? value, ColumnMatchStrength strength, string? matchedKeyword,
            double matchScore, double valueConfidence, FieldMatch? valueMatch)
        {
            Field = field;
            Column = column;
            Value = value;
            MatchStrength = strength;
            MatchedKeyword = matchedKeyword;
            MatchScore = matchScore;
            ValueConfidence = valueConfidence;
            ValueMatch = valueMatch;
            Score = matchScore * valueConfidence;
        }
    }

    /// <summary>
    /// Layer-1 grading of (column -&gt; field) pairings. Two perf mitigations are built in:
    ///  - keyword-gated validation: the value regex only runs once the column keyword-matched the field, collapsing
    ///    the naive O(fields x columns) regex cost to ~O(matched pairs);
    ///  - compiled/cached patterns (in <see cref="FieldSpec"/>), so each regex is parsed once.
    /// This is Layer 1 only - no cross-column assignment, no SoT grading.
    /// </summary>
    public static class FieldGrader
    {
        /// <summary>
        /// Grades one column against one field. Match tiering is delegated to <see cref="ColumnMatcher"/>.
        /// When <paramref name="gateOnKeyword"/> is true (default) and nothing matched, value validation is skipped
        /// (the perf win). When <paramref name="enableFuzzy"/> is true, a thin Jaro-Winkler fallback runs on misses
        /// (opt-in; off by default so the tiered behaviour is additive). Pass gateOnKeyword=false only to demonstrate
        /// the un-gated cost.
        /// </summary>
        public static FieldGrade GradeField(FieldSpec field, string column, string? value, bool gateOnKeyword = true, bool enableFuzzy = false)
        {
            ColumnMatch match = ColumnMatcher.Match(field, column, enableFuzzy);
            double matchScore = match.Score;

            if (gateOnKeyword && match.Strength == ColumnMatchStrength.None)
            {
                return new FieldGrade(field, column, value, match.Strength, null, matchScore, 0.0, valueMatch: null);
            }

            FieldMatch valueMatch = field.Validate(value);
            // The date pattern takes few forms ("3 April 2026" and "03.04.2026" fail it). Checked here, not in the pattern:
            // the PDF detector uses that one to tell invoice numbers from dates.
            if (!valueMatch.IsAccepted && field.Format == FieldFormat.Date && DateTimeHelper.LooksLikeDate(value))
                valueMatch = FieldMatch.Accepted(value!, value!, "Written date", confidence: 1.0);
            return new FieldGrade(field, column, value, match.Strength, match.Keyword, matchScore, valueMatch.Confidence, valueMatch);
        }

        /// <summary>
        /// Grades one column against every candidate field and returns only the scoring candidates (Score &gt; 0),
        /// best-first. This is the per-column candidate set the future assignment step will resolve.
        /// </summary>
        public static IReadOnlyList<FieldGrade> GradeColumn(string column, string? value, IEnumerable<FieldSpec> fields, bool enableFuzzy = false)
            => fields
                .Select(field => GradeField(field, column, value, gateOnKeyword: true, enableFuzzy: enableFuzzy))
                .Where(grade => grade.IsCandidate)
                .OrderByDescending(grade => grade.Score)
                .ToList();
    }
}
