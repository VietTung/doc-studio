using Microsoft.Extensions.Configuration;

namespace DocumentExtraction.Pdf.Configuration
{
    public static class PdfAppConfiguration
    {
        private static IConfiguration? _configuration;

        public static void Initialize(IConfiguration configuration)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        }

        public static string GetValue(string key) =>
            _configuration?[key] ?? string.Empty;

        public static IConfigurationSection GetSection(string key) =>
            _configuration?.GetSection(key) ?? throw new InvalidOperationException("PdfAppConfiguration is not initialized.");
    }
}
