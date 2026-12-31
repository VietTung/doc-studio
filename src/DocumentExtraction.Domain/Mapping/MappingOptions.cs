using System.Globalization;

namespace DocumentExtraction.Domain.Mapping
{
    /// <summary>How the invoice mapping entry point (<see cref="InvoiceMappingRunner"/>) resolves extraction JSON to a
    /// domain <see cref="Entities.Invoice"/>.</summary>
    public enum MappingMode
    {
        /// <summary>The greedy legacy <see cref="InvoiceMapper"/> only. Production default - zero behaviour change.</summary>
        Legacy,
        /// <summary>
        /// Run both paths, compute the field-level divergences (for harvesting before the switch), but return the
        /// legacy result - so behaviour is unchanged while real divergence data is produced.
        /// </summary>
        Shadow,
        /// <summary>The assignment-based <see cref="AssignmentInvoiceMapper"/> result (the new path, live).</summary>
        Assigner
    }

    /// <summary>
    /// Explicit options for the mapping entry point, passed in by the caller rather than read from a hidden static, so
    /// the mapping path stays a pure, testable function of (json, mappers, options). Built from config by the
    /// ProcessingFunction; defaults to <see cref="MappingMode.Legacy"/> so an absent/unknown config value never
    /// changes production behaviour.
    /// </summary>
    public sealed class MappingOptions
    {
        public MappingMode Mode { get; init; } = MappingMode.Legacy;

        /// <summary>Enable the opt-in Jaro-Winkler fuzzy fallback in the assignment path (off by default).</summary>
        public bool EnableFuzzy { get; init; }

        /// <summary>The document's region, whose date order is tried first (03/04/2026). Null: the invariant culture, month first.</summary>
        public CultureInfo? Culture { get; init; }

        /// <summary>Legacy-only mapping (the safe default).</summary>
        public static readonly MappingOptions Legacy = new();

        /// <summary>
        /// Parses a configured mode string into options. Case-insensitive; a null / empty / unrecognised value falls
        /// back to <see cref="MappingMode.Shadow"/>.
        /// </summary>
        public static MappingOptions FromConfig(string? mode, bool enableFuzzy = false, CultureInfo? culture = null)
            => new MappingOptions
            {
                Mode = Enum.TryParse<MappingMode>(mode, ignoreCase: true, out var parsed)
                    ? parsed
                    : MappingMode.Shadow,
                EnableFuzzy = enableFuzzy,
                Culture = culture
            };
    }
}
