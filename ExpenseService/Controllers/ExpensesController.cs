using ExpenseService.DTOs;
using TravelPlanner.Auditing;
using ExpenseService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExpenseService.Controllers
{
    [ApiController]
    [Route("api/travel-plans/{planId}/expenses")]
    [AllowAnonymous]
    public class ExpensesController : ControllerBase
    {
        private readonly ExpenseItemService _service;

        public ExpensesController(ExpenseItemService service)
        {
            _service = service;
        }

        private string? ValidateDate(DateTime date)
        {
            if (HttpContext.Items["PlanEnd"] is DateTime end && date.Date > end.Date)
                return $"Datum troška ne može biti poslije kraja putovanja ({end:dd.MM.yyyy}).";
            return null;
        }

        [HttpGet]
        [TypeFilter(typeof(global::ExpenseService.Filters.PlanAccessFilter))]
        public async Task<IActionResult> GetAll(int planId)
        {
            var expenses = await _service.GetAll(planId);
            return Ok(expenses);
        }

        [HttpPost]
        [TypeFilter(typeof(global::ExpenseService.Filters.PlanAccessFilter))]
        public async Task<IActionResult> Create(int planId, [FromBody] CreateExpenseDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (dto.Amount < 0)
                return BadRequest(new { message = "Iznos troška ne može biti negativan." });

            var dateError = ValidateDate(dto.Date);
            if (dateError != null)
                return BadRequest(new { message = dateError });

            var expense = await _service.Create(planId, dto);
            HttpContext.AuditPlanItem(AuditActions.ExpenseCreate, planId, expense.Id);
            return CreatedAtAction(nameof(GetAll), new { planId }, expense);
        }

        [HttpPut("{id}")]
        [TypeFilter(typeof(global::ExpenseService.Filters.PlanAccessFilter))]
        public async Task<IActionResult> Update(int planId, int id, [FromBody] CreateExpenseDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (dto.Amount < 0)
                return BadRequest(new { message = "Iznos troška ne može biti negativan." });

            var dateError = ValidateDate(dto.Date);
            if (dateError != null)
                return BadRequest(new { message = dateError });

            var expense = await _service.Update(planId, id, dto);
            if (expense == null)
            {
                HttpContext.AuditPlanItem(AuditActions.ExpenseUpdate, planId, id, AuditOutcome.Denied, "not_found_in_plan");
                return NotFound();
            }
            HttpContext.AuditPlanItem(AuditActions.ExpenseUpdate, planId, id);
            return Ok(expense);
        }

        [HttpDelete("{id}")]
        [TypeFilter(typeof(global::ExpenseService.Filters.PlanAccessFilter))]
        public async Task<IActionResult> Delete(int planId, int id)
        {
            var result = await _service.Delete(planId, id);
            if (!result)
            {
                HttpContext.AuditPlanItem(AuditActions.ExpenseDelete, planId, id, AuditOutcome.Denied, "not_found_in_plan");
                return NotFound();
            }
            HttpContext.AuditPlanItem(AuditActions.ExpenseDelete, planId, id);
            return NoContent();
        }

        [HttpDelete]
        public async Task<IActionResult> DeleteAllForPlan(int planId,
            [FromServices] IConfiguration config)
        {
            var secret = Request.Headers["X-Internal-Secret"].ToString();
            var expected = config["InternalServiceSecret"];

            if (!global::ExpenseService.Security.InternalSecret.IsValid(secret, expected))
            {
                HttpContext.Audit().Log(AuditActions.InternalSecretFailure, AuditOutcome.Denied, "expenses.delete_all_for_plan");
                return Unauthorized();
            }

            await _service.DeleteAllForPlan(planId);
            HttpContext.Audit().Log(AuditActions.PlanCleanup, AuditOutcome.Success, $"planId:{planId}", "expenses_deleted");
            return NoContent();
        }

        [HttpGet("total")]
        public async Task<IActionResult> GetTotalSpent(int planId,
            [FromServices] IConfiguration config)
        {
            var secret = Request.Headers["X-Internal-Secret"].ToString();
            var expected = config["InternalServiceSecret"];

            if (!global::ExpenseService.Security.InternalSecret.IsValid(secret, expected))
            {
                HttpContext.Audit().Log(AuditActions.InternalSecretFailure, AuditOutcome.Denied, "expenses.total");
                return Unauthorized();
            }

            var total = await _service.GetTotalSpent(planId);
            return Ok(new { totalSpent = total });
        }
    }
}