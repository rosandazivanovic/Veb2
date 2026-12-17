using ExpenseService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TravelPlanner.Auditing;

namespace ExpenseService.Controllers
{
    /// <summary>
    /// Interni endpoint za TravelService: ukupni troškovi za više planova jednim pozivom (lista planova).
    /// Zaštićen internim ključem; gateway blokira sve putanje /api/internal/*.
    /// </summary>
    [ApiController]
    [Route("api/internal/expense-totals")]
    [AllowAnonymous]
    public class InternalTotalsController : ControllerBase
    {
        private const int MaxPlans = 500;
        private readonly ExpenseItemService _service;

        public InternalTotalsController(ExpenseItemService service)
        {
            _service = service;
        }

        [HttpPost]
        public async Task<IActionResult> GetTotals([FromBody] List<int> planIds, [FromServices] IConfiguration config)
        {
            var secret = Request.Headers["X-Internal-Secret"].ToString();
            if (!global::ExpenseService.Security.InternalSecret.IsValid(secret, config["InternalServiceSecret"]))
            {
                HttpContext.Audit().Log(AuditActions.InternalSecretFailure, AuditOutcome.Denied, "expenses.totals");
                return Unauthorized();
            }

            if (planIds == null || planIds.Count > MaxPlans)
                return BadRequest(new { message = $"Očekuje se lista od najviše {MaxPlans} ID-jeva planova." });

            return Ok(await _service.GetTotalsSpent(planIds.Distinct().ToList()));
        }
    }
}
