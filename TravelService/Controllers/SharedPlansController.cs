using Microsoft.AspNetCore.Authorization;
using TravelPlanner.Auditing;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using TravelService.DTOs;
using TravelService.Services;

namespace TravelService.Controllers
{
    [ApiController]
    [Route("api/shared-plans")]
    public class SharedPlansController : ControllerBase
    {
        private readonly SharedPlanService _service;
        private readonly TravelPlanService _travelPlanService;

        public SharedPlansController(SharedPlanService service, TravelPlanService travelPlanService)
        {
            _service = service;
            _travelPlanService = travelPlanService;
        }

        [HttpPost("{planId}")]
        [Authorize]
        public async Task<IActionResult> Create(int planId, [FromBody] CreateSharedPlanDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (dto.AccessType != "VIEW" && dto.AccessType != "EDIT")
                return BadRequest(new { message = "AccessType mora biti VIEW ili EDIT." });

            var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            var role = User.FindFirst(ClaimTypes.Role)?.Value ?? "user";

            var plan = await _travelPlanService.GetById(planId, userId, role);
            if (plan == null)
            {
                HttpContext.Audit().Log(AuditActions.ShareCreate, AuditOutcome.Denied, $"planId:{planId}", "not_found_or_not_owner");
                return NotFound(new { message = "Plan putovanja nije pronađen." });
            }

            var result = await _service.Create(planId, dto);
            HttpContext.Audit().Log(AuditActions.ShareCreate, AuditOutcome.Success, $"planId:{planId}",
                $"access={dto.AccessType};days={dto.ExpiresInDays};token:{AuditLogger.Fingerprint(result.Token)}");
            return Ok(result);
        }

        // Opoziv: svi linkovi plana prestaju važiti odmah (npr. link je poslan pogrešnoj osobi ili je procurio).
        [HttpDelete("{planId:int}")]
        [Authorize]
        public async Task<IActionResult> RevokeAll(int planId)
        {
            var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            var role = User.FindFirst(ClaimTypes.Role)?.Value ?? "user";

            var plan = await _travelPlanService.GetById(planId, userId, role);
            if (plan == null)
            {
                HttpContext.Audit().Log(AuditActions.ShareRevoke, AuditOutcome.Denied, $"planId:{planId}", "not_found_or_not_owner");
                return NotFound(new { message = "Plan putovanja nije pronađen." });
            }

            var count = await _service.RevokeAllForPlan(planId);
            HttpContext.Audit().Log(AuditActions.ShareRevoke, AuditOutcome.Success, $"planId:{planId}",
                $"revoked:{count};{HttpContext.AccessVia()}");
            return Ok(new { revoked = count });
        }

        [HttpGet("{token}")]
        public async Task<IActionResult> GetByToken(string token)
        {
            var (plan, accessType, checklist) = await _service.GetByToken(token);
            if (plan == null)
            {
                HttpContext.Audit().Log(AuditActions.ShareAccess, AuditOutcome.Failure, $"token:{AuditLogger.Fingerprint(token)}", "invalid_or_expired");
                return Unauthorized(new { message = "Token nije validan ili je istekao." });
            }

            HttpContext.Audit().Log(AuditActions.ShareAccess, AuditOutcome.Success, $"planId:{plan.Id}",
                $"access={accessType};token:{AuditLogger.Fingerprint(token)}");

            return Ok(new
            {
                plan = new
                {
                    plan.Id,
                    plan.Title,
                    plan.Description,
                    plan.StartDate,
                    plan.EndDate,
                    plan.Budget,
                    plan.Notes,
                    destinations = plan.Destinations?.Select(d => new
                    {
                        d.Id,
                        d.Name,
                        d.Location,
                        d.ArrivalDate,
                        d.DepartureDate,
                        d.Description,
                        d.Notes
                    }),
                    activities = plan.Activities?.Select(a => new
                    {
                        a.Id,
                        a.Name,
                        a.Date,
                        a.Time,
                        a.Location,
                        a.Description,
                        a.EstimatedCost,
                        a.Status
                    }),
                    checklist = checklist.Select(c => new
                    {
                        c.Id,
                        c.Name,
                        c.IsCompleted
                    })
                },
                accessType
            });
        }
    }
}