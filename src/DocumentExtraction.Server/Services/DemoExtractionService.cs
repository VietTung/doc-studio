using System.Drawing;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using DocumentExtraction.Server.Models;
using DocumentExtraction.Pdf.Abstractions;
using DocumentExtraction.Pdf.AutoDetect;
using DocumentExtraction.Pdf.TemplateSelection;
using DocumentExtraction.Processing.SupplierDetection;
using DocumentExtraction.Domain.DataTransfer;
using DocumentExtraction.Domain.Shared.Helpers;
using DocumentExtraction.Domain.Shared.Utilities.Library;
using Microsoft.Extensions.Caching.Memory;

namespace DocumentExtraction.Server.Services
{
    /// <summary>
    /// Stateless, in-memory PDF auto-detection, boundary extraction, and region slicing service.
    /// Never writes PDFs, templates, or metadata to disk, SQL, or cloud storage.
    /// </summary>
    public sealed class DemoExtractionService
    {
        public const int MaxPdfBytes = 10 * 1024 * 1024; // 10 MB
        private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();
        private static readonly TimeSpan ReaderCacheTtl = TimeSpan.FromMinutes(5);
        private const int AutoDetectSampleRows = 15;

        private readonly IMemoryCache _cache;

        public DemoExtractionService(IMemoryCache cache)
        {
            _cache = cache;
        }

        public static bool TryDecodePdf(string? base64, out byte[] bytes, out string? error)
        {
            bytes = Array.Empty<byte>();
            error = null;

            if (string.IsNullOrWhiteSpace(base64))
            {
                error = "A PDF file is required.";
                return false;
            }

            string raw = base64.Contains(',') ? base64.Split(',', 2)[1] : base64;
            try
            {
                bytes = Convert.FromBase64String(raw);
            }
            catch (FormatException)
            {
                error = "The uploaded file is not valid base64.";
                return false;
            }

            if (bytes.Length == 0)
            {
                error = "The uploaded file is empty.";
                return false;
            }

            if (bytes.Length > MaxPdfBytes)
            {
                error = $"PDF exceeds the {MaxPdfBytes / (1024 * 1024)} MB demo size limit.";
                return false;
            }

            if (bytes.Length < PdfMagic.Length || !bytes.AsSpan(0, PdfMagic.Length).SequenceEqual(PdfMagic))
            {
                error = "Only valid PDF files (%PDF-) are accepted.";
                return false;
            }

            return true;
        }

        public DemoAutoDetectResponse AutoDetect(DemoAutoDetectRequest request)
        {
            if (!TryDecodePdf(request?.File, out var bytes, out var error))
                return new DemoAutoDetectResponse { IsSuccess = false, Info = error };

            var reader = GetCachedReader(bytes);
            AutoDetectResult detection;
            List<string> abns;

            lock (reader)
            {
                int pageCount = reader.GetPageCount();
                if (request!.PageIndex < 0 || request.PageIndex >= pageCount)
                    return new DemoAutoDetectResponse { IsSuccess = false, Info = $"The PDF has no page {request.PageIndex + 1} (total pages: {pageCount})." };

                detection = AutoExtraction.Detect(reader, request.PageIndex, "INVOICE");
                abns = ExtractAbns(reader);
            }

            return new DemoAutoDetectResponse
            {
                IsSuccess = detection.FoundTable,
                Info = detection.FoundTable ? null : "No line-items table was found on this page.",
                Template = JsonNode.Parse(detection.Template.Template.ToJson()),
                Detection = ToDetectionDto(detection),
                Abns = abns,
            };
        }

        public DemoAutoExtractResponse AutoExtract(DemoAutoExtractRequest request, CancellationToken cancellationToken = default)
        {
            if (!TryDecodePdf(request?.File, out var bytes, out var error))
                return new DemoAutoExtractResponse { IsSuccess = false, Info = error };

            var (taxRate, culture) = ResolveTaxSettings(request!.Country, request.TaxRate);
            var result = AutoExtraction.Extract(bytes, taxRate, culture, cancellationToken: cancellationToken);

            var reader = GetCachedReader(bytes);
            List<string> abns;
            lock (reader)
            {
                abns = ExtractAbns(reader);
            }

            var page = PageEvidence.From(result.Detection);
            string? expectedAbn = result.Detection.HeaderFields.FirstOrDefault(f => f.Field == HeaderField.SupplierAbn)?.Value
                                  ?? abns.FirstOrDefault();
            ExtractionScore? extractionScore = result.Invoices.Count > 0
                ? ExtractionScorer.Score(result.Invoices, expectedAbn, page)
                : null;

            var extracted = result.ExtractedInvoices();
            return new DemoAutoExtractResponse
            {
                IsSuccess = result.Source != AutoExtractSource.None,
                Info = result.Info,
                Source = result.Source.ToString(),
                EngineLineCount = result.EngineLineCount,
                DetectorLineCount = result.DetectorLineCount,
                Invoices = extracted.Select(i => new InvoiceDTO(i.ToInvoice(asRead: true), fileName: request.FileName)).ToList(),
                Detection = ToDetectionDto(result.Detection),
                Template = JsonNode.Parse(result.Detection.Template.Template.ToJson()),
                Page = page,
                ExtractionScore = extractionScore,
                Abns = abns,
                ExtractionJson = result.Invoices.Count == 0
                    ? null
                    : TemplateExtractionEnvelope.Build(
                        extracted,
                        TemplateExtractionEnvelope.SourceAutoExtract,
                        new[] { $"Auto-extracted via {result.Source} ({result.Detection.Table?.Confidence ?? DetectionConfidence.None} table confidence)." }),
            };
        }

        public DemoExtractRegionResponse ExtractRegion(DemoExtractRegionRequest request)
        {
            if (!TryDecodePdf(request?.File, out var bytes, out _))
                return new DemoExtractRegionResponse();

            var reader = GetCachedReader(bytes);
            string text;
            lock (reader)
            {
                if (request!.PageIndex < 0 || request.PageIndex >= reader.GetPageCount())
                    return new DemoExtractRegionResponse();

                var rect = new RectangleF(request.X, request.Y, request.Width, request.Height);
                text = reader.GetTextFromPage(request.PageIndex, rect) ?? string.Empty;
            }

            var (keywords, value) = MappingTextSlicer.Slice(text, request.SectionType);
            return new DemoExtractRegionResponse
            {
                Text = text,
                Keywords = keywords,
                Value = value,
            };
        }

        private IPdfTextReader GetCachedReader(byte[] bytes)
        {
            string key = "demo:pdfreader:" + Convert.ToHexString(SHA256.HashData(bytes));
            if (_cache.TryGetValue(key, out IPdfTextReader? cached) && cached != null)
                return cached;

            IPdfTextReader reader = PdfReaders.Open(bytes, AutoExtraction.ReaderOptions);
            var options = new MemoryCacheEntryOptions
            {
                SlidingExpiration = ReaderCacheTtl,
                Size = 1,
            };
            options.RegisterPostEvictionCallback((_, value, _, _) => (value as IDisposable)?.Dispose());
            _cache.Set(key, reader, options);
            return reader;
        }

        private static List<string> ExtractAbns(IPdfTextReader reader)
        {
            int pages = Math.Min(reader.GetPageCount(), 5);
            var text = string.Join("\n", Enumerable.Range(0, pages).Select(reader.GetTextFromPage));
            return new AttachmentExtractor().Extract(text).Abns.Distinct().ToList();
        }

        public static (int TaxRate, CultureInfo Culture) ResolveTaxSettings(string? country, int? taxRate)
        {
            string code = string.IsNullOrWhiteSpace(country) ? ApplicationConstant.COUNTRY_CODES.AUSTRALIA : country.Trim().ToUpperInvariant();
            if (code == "AU") code = ApplicationConstant.COUNTRY_CODES.AUSTRALIA;
            if (code == "NZ") code = ApplicationConstant.COUNTRY_CODES.NEWZEALAND;
            if (code == "DE") code = ApplicationConstant.COUNTRY_CODES.GERMANY;

            if (code == "US")
                return (taxRate ?? 0, CultureInfo.GetCultureInfo("en-US"));
            if (code == "UK" || code == "GB")
                return (taxRate ?? 20, CultureInfo.GetCultureInfo("en-GB"));

            var settings = SupplierTaxSettings.From(new SupplierRecord(code, taxRate));
            return (settings.TaxRate, settings.Culture);
        }

        private static AutoDetectRegionDto ToRegionDto(RectangleF r) =>
            new() { X = r.X, Y = r.Y, Width = r.Width, Height = r.Height };

        private static AutoDetectDetectionDto ToDetectionDto(AutoDetectResult detection)
        {
            var table = detection.Table;
            var mapped = detection.Template.Mapped;
            var dto = new AutoDetectDetectionDto
            {
                PageIndex = detection.PageIndex,
                FoundTable = detection.FoundTable,
                Confidence = (table?.Confidence ?? DetectionConfidence.None).ToString(),
                ItemRows = table?.Rows.Count ?? 0,
                CheckableRows = table?.CheckableRows ?? 0,
                PassedRows = table?.PassedRows ?? 0,
                HeaderRegion = table == null ? null : ToRegionDto(table.HeaderRegion),
                TableRegion = table == null ? null : ToRegionDto(table.TableRegion),
                Warnings = detection.Warnings.ToList(),
            };

            if (table != null)
            {
                foreach (var column in table.Columns)
                {
                    dto.Columns.Add(new AutoDetectColumnDto
                    {
                        Header = column.Header,
                        Field = column.Field?.Name,
                        SectionType = column.Field == null
                            ? null
                            : mapped.FirstOrDefault(m => m.Field == column.Field.Name && m.Source == column.Header)?.SectionType,
                        Score = Math.Round(column.Score, 2),
                        Region = ToRegionDto(new RectangleF(column.X, table.TableRegion.Y, column.Right - column.X, table.TableRegion.Height)),
                        Contested = column.Contested.ToList(),
                        HasValues = column.HasValues,
                    });
                }
                dto.SampleRows = table.Rows.Take(AutoDetectSampleRows).Select(r => r.ToList()).ToList();
            }

            foreach (var field in detection.HeaderFields)
            {
                dto.HeaderFields.Add(new AutoDetectHeaderFieldDto
                {
                    Field = field.Field.ToString(),
                    SectionType = mapped.FirstOrDefault(m => m.Field == field.Field.ToString())?.SectionType,
                    Label = field.Label,
                    Value = field.Value,
                    Region = ToRegionDto(field.Region),
                });
            }

            foreach (var section in mapped)
            {
                dto.Overlays.Add(new AutoDetectOverlayDto
                {
                    Kind = section.SectionType == "SectionInvoiceDetails"
                        ? "table"
                        : section.SectionType.StartsWith("SectionInvoiceDetails", StringComparison.Ordinal)
                            ? "column"
                            : "header",
                    Label = section.Field,
                    SectionType = section.SectionType,
                    PageIndex = detection.PageIndex,
                    Region = ToRegionDto(section.Region),
                });
            }

            return dto;
        }
    }
}
