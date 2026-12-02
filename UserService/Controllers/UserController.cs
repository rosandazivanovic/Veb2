using Microsoft.AspNetCore.Authorization;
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
                return BadRequest(new { message = "Ne možete sebi oduzeti admin ulogu." });

            var updated = await _service.UpdateRoleAsync(id, dto.Role);
            if (updated == null) return NotFound();

            return Ok(updated);
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            if (IsCurrentUser(id))
                return BadRequest(new { message = "Ne možete obrisati sopstveni nalog." });

            try
            {
                var result = await _service.DeleteAsync(id);
                if (!result) return NotFound();

                return NoContent();
            }
            catch (HttpRequestException)
            {
                return StatusCode(502, new { message = "Brisanje povezanih podataka nije uspjelo, korisnik nije obrisan. Pokušajte ponovo." });
            }
        }

        private bool IsCurrentUser(int id) =>
            int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var currentId) && currentId == id;
    }
}