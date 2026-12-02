using Microsoft.AspNetCore.Authorization;
using TravelPlanner.Auditing;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using UserService.DTOs;
using UserService.Services;

namespace UserService.Controllers
{
    [ApiController]
    [Route("api/users")]
    [Authorize(Roles = "admin")]
    public class UsersController : ControllerBase
    {
        private readonly UserAdminService _service;

        public UsersController(UserAdminService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var users = await _service.GetAllAsync();
            return Ok(users);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var user = await _service.GetByIdAsync(id);
            if (user == null) return NotFound();
            return Ok(user);
        }

        [HttpPut("{id}/role")]
        public async Task<IActionResult> UpdateRole(int id, UpdateUserRoleDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (IsCurrentUser(id) && dto.Role != "admin")
            {
                HttpContext.Audit().Log(AuditActions.UserRoleChange, AuditOutcome.Denied, $"userId:{id}", "self_demotion");
                return BadRequest(new { message = "Ne možete sebi oduzeti admin ulogu." });
            }

            var updated = await _service.UpdateRoleAsync(id, dto.Role);
            if (updated == null)
            {
                HttpContext.Audit().Log(AuditActions.UserRoleChange, AuditOutcome.Failure, $"userId:{id}", "user_not_found");
                return NotFound();
            }

            HttpContext.Audit().Log(AuditActions.UserRoleChange, AuditOutcome.Success, $"userId:{id}", $"newRole={dto.Role}");
            return Ok(updated);
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            if (IsCurrentUser(id))
            {
                HttpContext.Audit().Log(AuditActions.UserDelete, AuditOutcome.Denied, $"userId:{id}", "self_delete");
                return BadRequest(new { message = "Ne možete obrisati sopstveni nalog." });
            }

            try
            {
                var result = await _service.DeleteAsync(id);
                if (!result)
                {
                    HttpContext.Audit().Log(AuditActions.UserDelete, AuditOutcome.Failure, $"userId:{id}", "user_not_found");
                    return NotFound();
                }

                HttpContext.Audit().Log(AuditActions.UserDelete, AuditOutcome.Success, $"userId:{id}");
                return NoContent();
            }
            catch (HttpRequestException)
            {
                HttpContext.Audit().Log(AuditActions.UserDelete, AuditOutcome.Failure, $"userId:{id}", "dependent_cleanup_failed");
                return StatusCode(502, new { message = "Brisanje povezanih podataka nije uspjelo, korisnik nije obrisan. Pokušajte ponovo." });
            }
        }

        private bool IsCurrentUser(int id) =>
            int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var currentId) && currentId == id;
    }
}