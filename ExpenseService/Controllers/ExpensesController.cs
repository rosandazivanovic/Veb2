using ExpenseService.DTOs;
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

        // Trošak može nastati prije putovanja (karta, smještaj), ali ne poslije njegovog kraja.
        // Kraj putovanja stiže iz TravelService-a preko filtera.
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
            if (expense == null) return NotFound();
            return Ok(expense);
        }

        [HttpDelete("{id}")]
        [TypeFilter(typeof(global::ExpenseService.Filters.PlanAccessFilter))]
        public async Task<IActionResult> Delete(int planId, int id)
        {
            var result = await _service.Delete(planId, id);
            if (!result) return NotFound();
            return NoContent();
        }

        [HttpDelete]
        public async Task<IActionResult> DeleteAllForPlan(int planId,
            [FromServices] IConfiguration config)
        {
            var secret = Request.Headers["X-Internal-Secret"].ToString();
            var expected = config["InternalServiceSecret"];

            if (!global::ExpenseService.Security.InternalSecret.IsValid(secret, expected))
                return Unauthorized();

            await _service.DeleteAllForPlan(planId);
            return NoContent();
        }

        [HttpGet("total")]
        public async Task<IActionResult> GetTotalSpent(int planId,
            [FromServices] IConfiguration config)
        {
            var secret = Request.Headers["X-Internal-Secret"].ToString();
            var expected = config["InternalServiceSecret"];

            if (!global::ExpenseService.Security.InternalSecret.IsValid(secret, expected))
                return Unauthorized();

            var total = await _service.GetTotalSpent(planId);
            return Ok(new { totalSpent = total });
        }
    }
}