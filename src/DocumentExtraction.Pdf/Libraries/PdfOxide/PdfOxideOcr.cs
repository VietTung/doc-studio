using PdfOxide.Core;

namespace DocumentExtraction.Pdf.Libraries.Oxide
{
    /// <summary>
    /// PdfOxide's OCR engine, loaded from the library-neutral <c>PdfReaderOptions.OcrDataDirectory</c>.
    ///
    /// <para><b>What PdfOxide 0.3.78 offers.</b> OCR is compiled into the shipped native library. The engine is built
    /// from three files (native <c>pdf_ocr_engine_create(det_model_path, rec_model_path, dict_path)</c>): a text
    /// detection model, a text recognition model and the recognition model's character dictionary. It reads a whole
    /// page and returns its text with no positions, so it can't serve a region read. None of the files ship with the
    /// package or the repo.</para>
    ///
    /// <para><b>Layout of the directory.</b> One file each, found by name: a <c>.onnx</c> whose name contains <c>det</c>,
    /// a <c>.onnx</c> whose name contains <c>rec</c>, and a <c>.txt</c> whose name contains <c>dict</c> or <c>key</c>
    /// (for example <c>det.onnx</c>, <c>rec.onnx</c>, <c>dict.txt</c>).</para>
    ///
    /// <para>An engine is loaded once per directory and kept for the life of the process: loading models is slow, and
    /// every document opened with the same options shares it. Calls into one engine are serialised, because the
    /// native side gives no thread-safety guarantee.</para>
    /// </summary>
    internal static class PdfOxideOcr
    {
        private static readonly object Gate = new();
        private static readonly Dictionary<string, Loaded> Engines = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>An engine, or why there is none.</summary>
        internal sealed record Loaded(OcrEngine? Engine, string? Problem)
        {
            internal readonly object CallGate = new();
        }

        /// <summary>The engine for a directory, loading it on first use. Null directory: no OCR, no problem.</summary>
        internal static Loaded For(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) return new Loaded(null, null);
            string key = Path.GetFullPath(directory);
            lock (Gate)
            {
                if (!Engines.TryGetValue(key, out var loaded))
                    Engines[key] = loaded = Load(key);
                return loaded;
            }
        }

        private static Loaded Load(string directory)
        {
            if (!Directory.Exists(directory)) return new Loaded(null, $"The OCR data directory {directory} does not exist.");

            var files = Directory.GetFiles(directory);
            string? Pick(string extension, params string[] nameParts) => files.FirstOrDefault(f =>
                f.EndsWith(extension, StringComparison.OrdinalIgnoreCase) &&
                nameParts.Any(p => Path.GetFileName(f).Contains(p, StringComparison.OrdinalIgnoreCase)));

            string? detection = Pick(".onnx", "det");
            string? recognition = Pick(".onnx", "rec");
            string? dictionary = Pick(".txt", "dict", "key");
            var missing = new[] { ("detection model (*det*.onnx)", detection), ("recognition model (*rec*.onnx)", recognition), ("dictionary (*dict*.txt)", dictionary) }
                .Where(f => f.Item2 == null).Select(f => f.Item1).ToList();
            if (missing.Count > 0) return new Loaded(null, $"The OCR data directory {directory} has no {string.Join(", no ", missing)}.");

            try
            {
                return new Loaded(OcrEngine.Load(detection!, recognition!, dictionary!), null);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return new Loaded(null, $"PdfOxide could not load the OCR models in {directory}: {ex.Message}");
            }
        }
    }
}
