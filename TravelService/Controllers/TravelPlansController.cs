using Microsoft.AspNetCore.Authorization;
using TravelPlanner.Auditing;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using TravelService.DTOs;
using TravelService.Services;

namespace TravelService.Controllers
{
    [ApiController]
    [Route("api/travel-plans")]
    [Authorize]
    public class TravelPlansController : ControllerBase
    {
        private readonly TravelPlanService _service;

        public TravelPlansController(TravelPlanService service)
        {
            _service = service;
        }

        private int GetUserId() =>
            int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        private string GetUserRole() =>
            User.FindFirst(ClaimTypes.Role)?.Value ?? "user";

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            if (GetUserRole() == "admin")
            {
                var allPlans = await _service.GetAllForAdmin();
                return Ok(allPlans);
            }

            var plans = await _service.GetAll(GetUserId());
            return Ok(plans);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var plan = await _service.GetById(id, GetUserId(), GetUserRole());
            if (plan == null)
            {
                // Tuđi ili nepostojeći plan: bilježi se da bi pravilo R6 vidjelo isprobavanje tuđih ID-jeva (IDOR).
                HttpContext.Audit().Log(AuditActions.PlanRead, AuditOutcome.Denied, $"planId:{id}", "not_found_or_not_owner");
                return NotFound();
            }
            return Ok(plan);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateTravelPlanDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (dto.EndDate < dto.StartDate)
                return BadRequest(new { message = "Krajnji datum ne može biti prije početnog." });

            if (dto.Budget < 0)
                return BadRequest(new { message = "Budžet ne može biti negativan." });

            var plan = await _service.Create(dto, GetUserId());
            return CreatedAtAction(nameof(GetById), new { id = plan.Id }, plan);
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, [FromBody] UpdateTravelPlanDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (dto.EndDate < dto.StartDate)
                return BadRequest(new { message = "Krajnji datum ne može biti prije početnog." });

            if (dto.Budget < 0)
                return BadRequest(new { message = "Budžet ne može biti negativan." });

            var plan = await _service.Update(id, dto, GetUserId(), GetUserRole());
            if (plan == null)
            {
                HttpContext.Audit().Log(AuditActions.PlanUpdate, AuditOutcome.Denied, $"planId:{id}", "not_found_or_not_owner");
                return NotFound();
            }
            return Ok(plan);
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                var result = await _service.Delete(id, GetUserId(), GetUserRole());
                if (!result)
                {
                    HttpContext.Audit().Log(AuditActions.PlanDelete, AuditOutcome.Denied, $"planId:{id}", "not_found_or_not_owner");
                    return NotFound();
                }

                HttpContext.Audit().Log(AuditActions.PlanDelete, AuditOutcome.Success, $"planId:{id}");
                return NoContent();
            }
            catch (HttpRequestException)
            {
                HttpContext.Audit().Log(AuditActions.PlanDelete, AuditOutcome.Failure, $"planId:{id}", "dependent_cleanup_failed");
                return StatusCode(502, new { message = "Brisanje povezanih podataka nije uspjelo, plan nije obrisan. Pokušajte ponovo." });
            }
        }

        [HttpDelete("internal/by-user/{userId}")]
        [AllowAnonymous]
        public async Task<IActionResult> DeleteAllForUser(int userId, [FromServices] IConfiguration config)
        {
            var secret = Request.Headers["X-Internal-Secret"].ToString();
            var expected = config["InternalServiceSecret"];

            if (!global::TravelService.Security.InternalSecret.IsValid(secret, expected))
            {
                HttpContext.Audit().Log(AuditActions.InternalSecretFailure, AuditOutcome.Denied, "plans.delete_by_user");
                return Unauthorized();
            }

            try
            {
                await _service.DeleteAllForUser(userId);
                HttpContext.Audit().Log(AuditActions.PlanDeleteAllForUser, AuditOutcome.Success, $"userId:{userId}");
                return NoContent();
            }
            catch (HttpRequestException)
            {
                return StatusCode(502, new { message = "Brisanje povezanih podataka nije uspjelo. Pokušajte ponovo." });
            }
        }

        private async Task<IActionResult> AccessResult(int planId, bool hasAccess, bool canEdit)
        {
            if (!hasAccess) return Ok(new { hasAccess = false, canEdit = false });

            var range = await _service.GetDateRange(planId);
            return Ok(new
            {
                hasAccess = true,
                canEdit,
                startDate = range?.Start,
                endDate = range?.End
            });
        }

        [HttpGet("{id}/access-check")]
        [AllowAnonymous]
        public async Task<IActionResult> CheckAccess(int id)
        {
            var sharedToken = Request.Headers["X-Shared-Token"].ToString();

            if (User?.Identity?.IsAuthenticated == true)
            {
                var role = GetUserRole();
                if (role == "admin") return await AccessResult(id, true, true);

                var userId = GetUserId();
                var plan = await _service.GetById(id, userId, role);
                var ownsPlan = plan != null;
                return await AccessResult(id, ownsPlan, ownsPlan);
            }

            if (!string.IsNullOrWhiteSpace(sharedToken))
            {
                var accessType = await _service.CheckSharedAccess(id, sharedToken);
                if (accessType == null) return Ok(new { hasAccess = false, canEdit = false });
                return await AccessResult(id, true, accessType == "EDIT");
            }

            return Ok(new { hasAccess = false, canEdit = false });
        }
    }
}