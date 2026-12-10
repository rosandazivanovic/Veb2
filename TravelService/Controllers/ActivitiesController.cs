using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TravelPlanner.Auditing;
using TravelService.DTOs;
using TravelService.Filters;
using TravelService.Services;

namespace TravelService.Controllers
{
    [ApiController]
    [Route("api/travel-plans/{planId}/activities")]
    [AllowAnonymous]
    [TypeFilter(typeof(SharedTokenOrJwtFilter))]
    public class ActivitiesController : ControllerBase
    {
        private readonly ActivityService _service;

        public ActivitiesController(ActivityService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll(int planId)
        {
            var activities = await _service.GetAll(planId);
            return Ok(activities);
        }

        [HttpPost]
        public async Task<IActionResult> Create(int planId, [FromBody] CreateActivityDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (dto.EstimatedCost < 0)
                return BadRequest(new { message = "Procijenjeni trošak ne može biti negativan." });

            var dateError = await _service.ValidateDates(planId, dto.Date);
            if (dateError != null)
                return BadRequest(new { message = dateError });

            var activity = await _service.Create(planId, dto);
            HttpContext.AuditPlanItem(AuditActions.ActivityCreate, planId, activity.Id);
            return CreatedAtAction(nameof(GetAll), new { planId }, activity);
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int planId, int id, [FromBody] CreateActivityDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (dto.EstimatedCost < 0)
                return BadRequest(new { message = "Procijenjeni trošak ne može biti negativan." });

            var dateError = await _service.ValidateDates(planId, dto.Date);
            if (dateError != null)
                return BadRequest(new { message = dateError });

            var activity = await _service.Update(planId, id, dto);
            if (activity == null)
            {
                HttpContext.AuditPlanItem(AuditActions.ActivityUpdate, planId, id, AuditOutcome.Denied, "not_found_in_plan");
                return NotFound();
            }
            HttpContext.AuditPlanItem(AuditActions.ActivityUpdate, planId, id);
            return Ok(activity);
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int planId, int id)
        {
            var result = await _service.Delete(planId, id);
            if (!result)
            {
                HttpContext.AuditPlanItem(AuditActions.ActivityDelete, planId, id, AuditOutcome.Denied, "not_found_in_plan");
                return NotFound();
            }
            HttpContext.AuditPlanItem(AuditActions.ActivityDelete, planId, id);
            return NoContent();
        }
    }
}