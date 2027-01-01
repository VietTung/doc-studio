using System.Text.Json.Nodes;
using DocumentExtraction.Pdf.TemplateSelection;
using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Domain.DataTransfer;

namespace DocumentExtraction.Server.Models
{
    /// <summary>A country in the studio's list.</summary>
    /// <param name="StandardRate">Percent, today.</param>
    /// <param name="IsResearched">Its rules were checked with the tax office.</param>
    public sealed record DemoRegion(string Code, string Name, string? Currency, decimal StandardRate, IReadOnlyList<decimal> Rates, bool IsResearched);

    public sealed class DemoAutoDetectRequest
    {
        /// <summary>Base64 PDF bytes (without data-URL prefix).</summary>
        public string File { get; set; } = string.Empty;
        public int PageIndex { get; set; } = 0;
    }

    public sealed class DemoAutoDetectResponse
    {
        public bool IsSuccess { get; set; }
        public string? Info { get; set; }
        public JsonNode? Template { get; set; }
        public AutoDetectDetectionDto Detection { get; set; } = new();
        public List<string> Abns { get; set; } = new();
    }

    public sealed class DemoAutoExtractRequest
    {
        /// <summary>Base64 PDF bytes (without data-URL prefix).</summary>
        public string File { get; set; } = string.Empty;
        public string? FileName { get; set; }
        public int? TaxRate { get; set; }
        /// <summary>Country code (e.g. "AUS", "NZL", "DEU", "VN", "NB", "JP", "UK", "US"). Defaults to "AUS". Any other needs <see cref="TaxRate"/>.</summary>
        public string? Country { get; set; }
        /// <summary>The pages of the document to read, the first page being 1. Left out: the file's first invoice, credit note or statement.</summary>
        public int? StartPage { get; set; }
        public int? EndPage { get; set; }
    }

    public sealed class DemoAutoExtractResponse
    {
        public bool IsSuccess { get; set; }
        public string? Info { get; set; }
        /// <summary>"Engine", "Detector", or "None".</summary>
        public string Source { get; set; } = "None";
        public int EngineLineCount { get; set; }
        public int DetectorLineCount { get; set; }
        public List<InvoiceDTO> Invoices { get; set; } = new();
        public AutoDetectDetectionDto Detection { get; set; } = new();
        public JsonNode? Template { get; set; }
        public PageEvidence Page { get; set; } = PageEvidence.None;
        public ExtractionScore? ExtractionScore { get; set; }
        public List<string> Abns { get; set; } = new();
        /// <summary>Internal extraction envelope JSON ready to pass into /api/demo/process.</summary>
        public string? ExtractionJson { get; set; }
    }

    public sealed class DemoExtractRegionRequest
    {
        /// <summary>Base64 PDF bytes (without data-URL prefix).</summary>
        public string File { get; set; } = string.Empty;
        public int PageIndex { get; set; } = 0;
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
        public string? SectionType { get; set; }
    }

    public sealed class DemoExtractRegionResponse
    {
        public string Text { get; set; } = string.Empty;
        public string Keywords { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }

    public sealed class DemoProcessRequest
    {
        public string InvoiceJson { get; set; } = string.Empty;
        public string? FileName { get; set; }
        /// <summary>"auto" (default) or "scenarios".</summary>
        public string? Mode { get; set; }
        /// <summary>Country code for synthetic demo supplier (default "AUS"). One without rules here needs <see cref="TaxRate"/>.</summary>
        public string? Country { get; set; }
        /// <summary>Tax rate percentage to reconcile with, 0 included (default: the country's standard rate).</summary>
        public int? TaxRate { get; set; }
        public List<DemoScenarioRequest>? Scenarios { get; set; }
    }

    public sealed class DemoScenarioRequest
    {
        public string? Id { get; set; }
        public string? Label { get; set; }
        public string CoreLogic { get; set; } = string.Empty;
        public string? Parameters { get; set; }
    }

    public sealed class DemoProcessResponse
    {
        public string Mode { get; set; } = "auto";
        public double AcceptedConfidence { get; set; } = 1.0;
        public List<DemoInvoiceProcessResult> Invoices { get; set; } = new();
    }

    public sealed class DemoInvoiceProcessResult
    {
        public int Index { get; set; }
        public List<DemoRunResult> Runs { get; set; } = new();
    }

    public sealed class DemoRunResult
    {
        public string ScenarioId { get; set; } = string.Empty;
        public string? Label { get; set; }
        public string? CoreLogic { get; set; }
        public string Stop { get; set; } = string.Empty;
        public InvoiceDTO? Invoice { get; set; }
        public string? SelectedCoreLogic { get; set; }
        public string Log { get; set; } = string.Empty;
        public bool HeldForReview { get; set; }
        public List<DemoAttemptResult> Attempts { get; set; } = new();
    }

    public sealed class DemoAttemptResult
    {
        public string Source { get; set; } = string.Empty;
        public string CoreLogic { get; set; } = string.Empty;
        public bool IsDefaultProcessor { get; set; }
        public bool Succeeded { get; set; }
        public bool Selected { get; set; }
        public decimal RoundingAmount { get; set; }
        public int LineItemCount { get; set; }
        public double Confidence { get; set; }
        public ConfidenceBreakdown? ConfidenceBreakdown { get; set; }
        public string ProcessStatus { get; set; } = string.Empty;
        public string Log { get; set; } = string.Empty;
    }

    public sealed class DemoParameterDescriptor
    {
        public string ParameterName { get; set; } = string.Empty;
        public string DataType { get; set; } = "string";
        public string? DefaultValue { get; set; }
        public string? Description { get; set; }
        public List<DemoParameterDescriptor> Nested { get; set; } = new();
    }
}
