using System.Reflection;

namespace InvoiceRipperV3.Contracts.Processing
{
    /// <summary>
    /// Resolves a core/custom logic class by its simple class name and exposes its accepted additional parameters
    /// (<see cref="BaseLogicClass.AcceptedParameter"/>). Acts as the guard for the params API endpoint: only concrete
    /// <see cref="BaseLogicClass"/> subtypes declared in the Contracts.Processing.Core / .Custom namespaces are
    /// resolvable, so a request-supplied class name can never instantiate an arbitrary type.
    /// </summary>
    public static class LogicClassResolver
    {
        private const string CoreNamespace = "InvoiceRipperV3.Contracts.Processing.Core";
        private const string CustomNamespace = "InvoiceRipperV3.Contracts.Processing.Custom";

        private static readonly Dictionary<string, Type> _coreByName = BuildTypeMap(CoreNamespace);
        private static readonly Dictionary<string, Type> _customByName = BuildTypeMap(CustomNamespace);

        /// <summary>Simple class names of every resolvable core logic class.</summary>
        public static IReadOnlyCollection<string> AvailableCoreClasses => _coreByName.Keys;

        /// <summary>Simple class names of every resolvable custom logic class.</summary>
        public static IReadOnlyCollection<string> AvailableCustomClasses => _customByName.Keys;

        public static bool IsKnown(string? className) =>
            !string.IsNullOrWhiteSpace(className) && (_coreByName.ContainsKey(className) || _customByName.ContainsKey(className));

        /// <summary>
        /// Resolves and instantiates the named logic class, or null when <paramref name="className"/> is not a
        /// recognised core/custom logic class. Single resolution seam: callers that need to run a logic class
        /// (e.g. ProcessAttachments.ExecuteFile) go through here instead of reflecting over assembly/namespace themselves.
        /// </summary>
        public static BaseLogicClass? CreateInstance(string? className)
        {
            if (string.IsNullOrWhiteSpace(className))
            {
                return null;
            }
            var type = _coreByName.GetValueOrDefault(className) ?? _customByName.GetValueOrDefault(className);
            return type is null ? null : Activator.CreateInstance(type) as BaseLogicClass;
        }

        /// <summary>
        /// The accepted additional parameters (param name → data-type name) for the named logic class,
        /// or null when it is not a recognised logic class.
        /// </summary>
        public static Dictionary<string, string>? GetAcceptedParameters(string? className) =>
            CreateInstance(className)?.AcceptedParameter();

        private static Dictionary<string, Type> BuildTypeMap(string @namespace)
        {
            var baseType = typeof(BaseLogicClass);
            return baseType.Assembly.GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && baseType.IsAssignableFrom(t) && t.Namespace == @namespace)
                .ToDictionary(t => t.Name, t => t, StringComparer.Ordinal);
        }
    }
}
