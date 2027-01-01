using DocumentExtraction.Domain.Documents;
using DocumentExtraction.Pipeline;
using DocumentExtraction.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DocumentExtraction.Server.Controllers
{
    public sealed class ExtractDocumentRequest
    {
        /// <summary>The PDF, base64.</summary>
        public string File { get; set; } = string.Empty;
        public string? FileName { get; set; }
        /// <summary>Country code. Left out, each document is read as the country its tax number, currency or language shows. One without a known standard rate needs <see cref="TaxRate"/>.</summary>
        public string? Country { get; set; }
        /// <summary>Percent, 0 included; the country's standard rate on the document's date when left out.</summary>
        public int? TaxRate { get; set; }
    }

    /// <summary>The pipeline over HTTP: one call from a PDF to a decision per document. Nothing is stored.</summary>
    [ApiController]
    [Route("api/v1/documents")]
    [EnableRateLimiting("demo")]
    public sealed class DocumentsController : ControllerBase
    {
        private readonly DocumentPipeline _pipeline;
        private readonly ILogger<DocumentsController> _logger;

        public DocumentsController(DocumentPipeline pipeline, ILogger<DocumentsController> logger)
        {
            _pipeline = pipeline;
            _logger = logger;
        }

        [HttpPost("extract")]
        [RequestSizeLimit(15 * 1024 * 1024)]
        [ProducesResponseType<DocumentBundle>(StatusCodes.Status200OK)]
        public async Task<IActionResult> Extract([FromBody] ExtractDocumentRequest request)
        {
            if (!DemoExtractionService.TryDecodePdf(request.File, out var pdf, out var fileError))
                return BadRequest(new { message = fileError });
            // With no country the rate is still checked as for any.
            if (!ProcessingRegion.TryResolve(request.Country, request.TaxRate, out var region, out var regionError))
                return BadRequest(new { message = regionError });
            if (string.IsNullOrWhiteSpace(request.Country)) region = ProcessingRegion.Automatic(request.TaxRate);

            string fileName = string.IsNullOrWhiteSpace(request.FileName) ? "document.pdf" : request.FileName;
            try
            {
                return Ok(await _pipeline.RunAsync(pdf, fileName, region, HttpContext.RequestAborted));
            }
            catch (OperationCanceledException)
            {
                return StatusCode(StatusCodes.Status408RequestTimeout, new { message = "Extraction timed out or was cancelled." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extracting a document");
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = $"Extraction failed: {ex.Message}" });
            }
        }
    }
}
