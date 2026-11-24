using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using TravelService.Services;

namespace TravelService.Controllers
{
    [ApiController]
    [Route("api/travel-plans")]
    [Authorize]
    public class PdfController : ControllerBase
    {
        private readonly PdfService _pdfService;
        private readonly ILogger<PdfController> _logger;

        public PdfController(PdfService pdfService, ILogger<PdfController> logger)
        {
            _pdfService = pdfService;
            _logger = logger;
        }

        private int GetUserId() =>
            int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        private string GetUserRole() =>
            User.FindFirst(ClaimTypes.Role)?.Value ?? "user";

        [HttpGet("{id}/pdf")]
        public async Task<IActionResult> GetPdf(int id)
        {
            try
            {
                var authHeader = Request.Headers.Authorization.ToString();
                var bytes = await _pdfService.GeneratePlanPdfAsync(id, GetUserId(), GetUserRole(), authHeader);
                if (bytes == null)
                    return NotFound(new { message = "Plan putovanja nije pronađen." });

                return File(bytes, "application/pdf", $"plan-{id}.pdf");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Greška pri generisanju PDF-a za plan {PlanId}", id);
                return StatusCode(500, new { message = "Greška pri generisanju PDF-a." });
            }
        }
    }
}