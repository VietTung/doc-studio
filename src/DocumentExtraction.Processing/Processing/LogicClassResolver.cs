using DocumentExtraction.Domain.Regions;
using DocumentExtraction.Processing.Core;

namespace DocumentExtraction.Processing
{
    /// <summary>
    /// The registry of core logic classes: resolves one by its simple class name and exposes its accepted additional
    /// parameters (<see cref="BaseLogicClass.AcceptedParameter"/>). Acts as the guard for the params API endpoint: only
    /// the classes listed here are resolvable, so a request-supplied class name can never instantiate an arbitrary type.
    /// A new logic class must be added to the list (a test fails if one is missing).
    /// </summary>
    public static class LogicClassResolver
    {
        private static readonly Dictionary<string, Func<BaseLogicClass>> CoreByName = new(StringComparer.Ordinal)
        {
            [nameof(TaxByRate)] = () => new TaxByRate(),
            [nameof(TaxExclusive)] = () => new TaxExclusive(),
            [nameof(TaxExclusiveCalculateQuantity)] = () => new TaxExclusiveCalculateQuantity(),
            [nameof(TaxExclusiveCalculateUnitPrice)] = () => new TaxExclusiveCalculateUnitPrice(),
            [nameof(TaxExclusiveForLiquorUsingBasePrice)] = () => new TaxExclusiveForLiquorUsingBasePrice(),
            [nameof(TaxExclusiveNoSubtotal)] = () => new TaxExclusiveNoSubtotal(),
            [nameof(TaxInclusive)] = () => new TaxInclusive(),
            [nameof(TaxInclusiveCalculateQuantity)] = () => new TaxInclusiveCalculateQuantity(),
            [nameof(TaxInclusiveCalculateUnitPrice)] = () => new TaxInclusiveCalculateUnitPrice(),
            [nameof(TaxInclusiveNoSubtotal)] = () => new TaxInclusiveNoSubtotal(),
        };

        /// <summary>Simple class names of every resolvable core logic class.</summary>
        public static IReadOnlyCollection<string> AvailableCoreClasses => CoreByName.Keys;

        public static bool IsKnown(string? className) =>
            !string.IsNullOrWhiteSpace(className) && CoreByName.ContainsKey(className);

        /// <summary>Stops a program whose region packs name a strategy that does not exist. Call it once, at start.</summary>
        public static void RequireKnown(IEnumerable<IRegionPack> packs)
        {
            var unknown = packs.SelectMany(p => p.StrategyIds.Where(s => !IsKnown(s)).Select(s => $"{p.Code}: {s}")).ToList();
            if (unknown.Count > 0) throw new InvalidOperationException("Unknown strategies in the region packs: " + string.Join(", ", unknown));
        }

        /// <summary>
        /// A new instance of the named logic class, or null when <paramref name="className"/> is not in the registry.
        /// Callers that need to run a logic class go through here.
        /// </summary>
        public static BaseLogicClass? CreateInstance(string? className) =>
            !string.IsNullOrWhiteSpace(className) && CoreByName.TryGetValue(className, out var create) ? create() : null;

        /// <summary>
        /// The accepted additional parameters (param name to data-type name) for the named logic class,
        /// or null when it is not a recognised logic class.
        /// </summary>
        public static Dictionary<string, string>? GetAcceptedParameters(string? className) =>
            CreateInstance(className)?.AcceptedParameter();
    }
}