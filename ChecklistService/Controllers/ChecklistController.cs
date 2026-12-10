using ChecklistService.DTOs;
using TravelPlanner.Auditing;
using ChecklistService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChecklistService.Controllers
{
    [ApiController]
    [Route("api/travel-plans/{planId}/checklist")]
    [AllowAnonymous]
    public class ChecklistController : ControllerBase
    {
        private readonly ChecklistItemService _service;

        public ChecklistController(ChecklistItemService service)
        {
            _service = service;
        }

        [HttpGet]
        [TypeFilter(typeof(global::ChecklistService.Filters.PlanAccessFilter))]
        public async Task<IActionResult> GetAll(int planId)
        {
            var items = await _service.GetAll(planId);
            return Ok(items);
        }

        [HttpPost]
        [TypeFilter(typeof(global::ChecklistService.Filters.PlanAccessFilter))]
        public async Task<IActionResult> Create(int planId, [FromBody] CreateChecklistItemDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var item = await _service.Create(planId, dto);
            HttpContext.AuditPlanItem(AuditActions.ChecklistCreate, planId, item.Id);
            return CreatedAtAction(nameof(GetAll), new { planId }, item);
        }

        [HttpPatch("{id}/toggle")]
        [TypeFilter(typeof(global::ChecklistService.Filters.PlanAccessFilter))]
        public async Task<IActionResult> Toggle(int planId, int id)
        {
            var item = await _service.Toggle(planId, id);
            if (item == null)
            {
                HttpContext.AuditPlanItem(AuditActions.ChecklistUpdate, planId, id, AuditOutcome.Denied, "not_found_in_plan");
                return NotFound();
            }
            HttpContext.AuditPlanItem(AuditActions.ChecklistUpdate, planId, id, AuditOutcome.Success, $"toggle;completed:{item.IsCompleted.ToString().ToLowerInvariant()}");
            return Ok(item);
        }

        [HttpDelete("{id}")]
        [TypeFilter(typeof(global::ChecklistService.Filters.PlanAccessFilter))]
        public async Task<IActionResult> Delete(int planId, int id)
        {
            var result = await _service.Delete(planId, id);
            if (!result)
            {
                HttpContext.AuditPlanItem(AuditActions.ChecklistDelete, planId, id, AuditOutcome.Denied, "not_found_in_plan");
                return NotFound();
            }
            HttpContext.AuditPlanItem(AuditActions.ChecklistDelete, planId, id);
            return NoContent();
        }

        [HttpDelete]
        public async Task<IActionResult> DeleteAllForPlan(int planId,
            [FromServices] IConfiguration config)
        {
            var secret = Request.Headers["X-Internal-Secret"].ToString();
            var expected = config["InternalServiceSecret"];

            if (!global::ChecklistService.Security.InternalSecret.IsValid(secret, expected))
            {
                HttpContext.Audit().Log(AuditActions.InternalSecretFailure, AuditOutcome.Denied, "checklist.delete_all_for_plan");
                return Unauthorized();
            }

            await _service.DeleteAllForPlan(planId);
            HttpContext.Audit().Log(AuditActions.PlanCleanup, AuditOutcome.Success, $"planId:{planId}", "checklist_deleted");
            return NoContent();
        }
    }
}