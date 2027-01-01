using System.Text.Json;
using DocumentExtraction.Server.Models;
using DocumentExtraction.Server.Services;
using DocumentExtraction.Pipeline;
using DocumentExtraction.Processing;
using DocumentExtraction.Regions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DocumentExtraction.Server.Controllers
{
    [ApiController]
    [Route("api/demo")]
    [EnableRateLimiting("demo")]
    public sealed class DemoController : ControllerBase
    {
        private readonly DemoExtractionService _extraction;
        private readonly DemoProcessingService _processing;
        private readonly ILogger<DemoController> _logger;

        public DemoController(
            DemoExtractionService extraction,
            DemoProcessingService processing,
            ILogger<DemoController> logger)
        {
            _extraction = extraction;
            _processing = processing;
            _logger = logger;
        }

        [HttpPost("auto-detect")]
        [RequestSizeLimit(15 * 1024 * 1024)]
        public IActionResult AutoDetect([FromBody] DemoAutoDetectRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.File))
                return BadRequest(new { message = "A PDF file is required." });

            try
            {
                return Ok(_extraction.AutoDetect(request));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error running auto-detect");
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = $"Auto-detect failed: {ex.Message}" });
            }
        }

        [HttpPost("auto-extract")]
        [RequestSizeLimit(15 * 1024 * 1024)]
        public IActionResult AutoExtract([FromBody] DemoAutoExtractRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.File))
                return BadRequest(new { message = "A PDF file is required." });
            if (!ProcessingRegion.TryResolve(request.Country, request.TaxRate, out _, out var regionError))
                return BadRequest(new { message = regionError });

            try
            {
                return Ok(_extraction.AutoExtract(request, HttpContext.RequestAborted));
            }
            catch (OperationCanceledException)
            {
                return StatusCode(StatusCodes.Status408RequestTimeout, new { message = "Extraction timed out or was cancelled." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error running auto-extract");
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = $"Auto-extract failed: {ex.Message}" });
            }
        }

        [HttpPost("extract-region")]
        [RequestSizeLimit(15 * 1024 * 1024)]
        public IActionResult ExtractRegion([FromBody] DemoExtractRegionRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.File))
                return BadRequest(new { message = "A PDF file is required." });

            try
            {
                return Ok(_extraction.ExtractRegion(request));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extracting region");
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = $"Region extraction failed: {ex.Message}" });
            }
        }

        [HttpPost("process")]
        public async Task<IActionResult> Process([FromBody] DemoProcessRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.InvoiceJson))
                return BadRequest(new { message = "invoiceJson is required." });

            try
            {
                JsonDocument.Parse(request.InvoiceJson).Dispose();
            }
            catch (JsonException ex)
            {
                return BadRequest(new { message = $"invoiceJson is not valid JSON: {ex.Message}" });
            }

            if (request.Scenarios?.Any(s => string.IsNullOrWhiteSpace(s.CoreLogic) || !LogicClassResolver.IsKnown(s.CoreLogic)) == true)
                return BadRequest(new { message = "Every scenario must specify a known core logic class." });
            if (!ProcessingRegion.TryResolve(request.Country, request.TaxRate, out _, out var regionError))
                return BadRequest(new { message = regionError });

            try
            {
                return Ok(await _processing.ProcessAsync(request));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reconciling invoice");
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = $"Reconciliation failed: {ex.Message}" });
            }
        }

        /// <summary>The countries that can be chosen, with today's rates.</summary>
        [HttpGet("regions")]
        public IActionResult GetRegions()
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            return Ok(RegionPackRegistry.Countries.Select(p => new DemoRegion(p.Code, p.Name, p.Currency, p.StandardRateOn(today),
                p.RatesOn(today).Where(r => !r.IsExcise).Select(r => r.RatePercent).Distinct().OrderByDescending(r => r).ToList(), p.IsResearched)));
        }

        [HttpGet("core-logics")]
        public IActionResult GetCoreLogics() => Ok(_processing.GetCoreLogicClasses());

        [HttpGet("core-logics/{className}/parameters")]
        public IActionResult GetCoreLogicParameters(string className)
        {
            var parameters = _processing.GetCoreLogicParameters(className);
            if (parameters == null)
                return NotFound(new { message = $"Unknown core logic '{className}'." });
            return Ok(parameters);
        }
    }
}
