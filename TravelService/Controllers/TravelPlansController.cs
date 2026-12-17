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

            await AuditAdminAccess(AuditActions.PlanRead, id);
            return Ok(plan);
        }

        // Admin smije vidjeti i mijenjati tuđe planove; to se bilježi da bi zloupotreba admin naloga ostavila trag.
        private async Task AuditAdminAccess(string action, int planId)
        {
            if (GetUserRole() != "admin") return;
            var ownerId = await _service.GetOwnerId(planId);
            if (ownerId.HasValue && ownerId.Value != GetUserId())
                HttpContext.Audit().Log(action, AuditOutcome.Success, $"planId:{planId}", $"admin_access;ownerId:{ownerId}");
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
            HttpContext.Audit().Log(AuditActions.PlanCreate, AuditOutcome.Success, $"planId:{plan.Id}");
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

            var rangeError = await _service.CheckItemsInRange(id, dto.StartDate, dto.EndDate);
            if (rangeError != null)
                return BadRequest(new { message = rangeError });

            var plan = await _service.Update(id, dto, GetUserId(), GetUserRole());
            if (plan == null)
            {
                HttpContext.Audit().Log(AuditActions.PlanUpdate, AuditOutcome.Denied, $"planId:{id}", "not_found_or_not_owner");
                return NotFound();
            }

            HttpContext.Audit().Log(AuditActions.PlanUpdate, AuditOutcome.Success, $"planId:{id}", HttpContext.AccessVia());
            return Ok(plan);
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            // Vlasnik se čita prije brisanja; poslije brisanja plana više ga nema.
            var ownerId = GetUserRole() == "admin" ? await _service.GetOwnerId(id) : null;
            var result = await _service.Delete(id, GetUserId(), GetUserRole());
            if (!result.Found)
            {
                HttpContext.Audit().Log(AuditActions.PlanDelete, AuditOutcome.Denied, $"planId:{id}", "not_found_or_not_owner");
                return NotFound();
            }

            var detail = ownerId.HasValue && ownerId.Value != GetUserId()
                ? $"admin_access;ownerId:{ownerId}"
                : HttpContext.AccessVia();
            HttpContext.Audit().Log(AuditActions.PlanDelete, AuditOutcome.Success, $"planId:{id}", detail);

            // Plan je obrisan; ako drugi servis nije očistio svoje podatke, to ostaje zabilježeno za ručno čišćenje.
            if (result.CleanupFailed.Count > 0)
                HttpContext.Audit().Log(AuditActions.PlanCleanup, AuditOutcome.Failure, $"planId:{id}",
                    "pending:" + string.Join(",", result.CleanupFailed));
            return NoContent();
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

            var failed = await _service.DeleteAllForUser(userId);
            HttpContext.Audit().Log(AuditActions.PlanDeleteAllForUser, AuditOutcome.Success, $"userId:{userId}");
            foreach (var (planId, services) in failed)
                HttpContext.Audit().Log(AuditActions.PlanCleanup, AuditOutcome.Failure, $"planId:{planId}",
                    $"pending:{string.Join(",", services)};userId:{userId}");
            return NoContent();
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