using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DocumentExtraction.Tests.Golden
{
    /// <summary>
    /// Compares a result with the JSON file committed under Golden/Snapshots. Set the environment variable
    /// UPDATE_GOLDEN=1 to rewrite the files instead, then review the diff before committing it.
    /// </summary>
    internal static class GoldenSnapshot
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        public static bool Updating => Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1";

        public static void Verify(string name, JsonNode actual)
        {
            string path = Path.Combine(Folder(), name + ".json");
            string text = Normalize(actual.ToJsonString(Options));
            if (Updating)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
                return;
            }

            Assert.That(File.Exists(path), Is.True, $"No snapshot at {path}. Run once with UPDATE_GOLDEN=1 and review the new file.");
            Assert.That(text, Is.EqualTo(Normalize(File.ReadAllText(path))), $"Result differs from the snapshot {name}.json");
        }

        /// <summary>
        /// Six decimals: fine enough to catch any change in cents, coarse enough to ignore the last bits of a double.
        /// </summary>
        public static JsonNode Number(decimal value) => Number((double)value);

        public static JsonNode Number(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return JsonValue.Create(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            double rounded = Math.Round(value, 6);
            return JsonValue.Create(rounded == 0 ? 0 : rounded); // also turns -0 into 0
        }

        private static string Normalize(string text) => text.Replace("\r\n", "\n").TrimEnd() + "\n";

        private static string Folder([CallerFilePath] string thisFile = "") => Path.Combine(Path.GetDirectoryName(thisFile)!, "Snapshots");
    }
}
