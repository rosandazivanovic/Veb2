using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using TravelPlanner.Auditing;
using System.Threading.Tasks;
using UserService.DTOs;
using UserService.Services;

namespace UserService.Controllers
{
    [ApiController]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly AuthService _authService;
        private readonly LoginAttemptTracker _attempts;

        public AuthController(AuthService authService, LoginAttemptTracker attempts)
        {
            _authService = authService;
            _attempts = attempts;
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register(RegisterDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var result = await _authService.Register(dto);
            if (result == null)
            {
                HttpContext.Audit().Log(AuditActions.AuthRegister, AuditOutcome.Failure, dto.Email, "email_exists");
                return BadRequest(new { message = "Email već postoji." });
            }

            HttpContext.Audit().Log(AuditActions.AuthRegister, AuditOutcome.Success, dto.Email);
            return Ok(result);
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login(LoginDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            // Pokušaj se broji prije provjere lozinke, da istovremeni zahtjevi ne zaobiđu zaključavanje.
            if (!_attempts.TryBeginAttempt(dto.Email, out var remaining, out var lockedNow))
            {
                if (lockedNow)
                    HttpContext.Audit().Log(AuditActions.AuthLockout, AuditOutcome.Failure, dto.Email,
                        $"locked_after_{LoginAttemptTracker.MaxFailures}_concurrent_attempts");
                else
                    HttpContext.Audit().Log(AuditActions.AuthLockout, AuditOutcome.Denied, dto.Email,
                        $"locked_retry_after_{(int)Math.Ceiling(remaining.TotalSeconds)}s");
                return StatusCode(StatusCodes.Status429TooManyRequests,
                    new { message = $"Nalog je privremeno zaključan zbog previše neuspjelih prijava. Pokušajte ponovo za {(int)Math.Ceiling(remaining.TotalMinutes)} min." });
            }

            var result = await _authService.Login(dto);
            if (result == null)
            {
                HttpContext.Audit().Log(AuditActions.AuthLogin, AuditOutcome.Failure, dto.Email, "invalid_credentials");
                if (_attempts.CompleteFailure(dto.Email))
                    HttpContext.Audit().Log(AuditActions.AuthLockout, AuditOutcome.Failure, dto.Email,
                        $"locked_after_{LoginAttemptTracker.MaxFailures}_failures");
                return Unauthorized(new { message = "Pogrešan email ili lozinka." });
            }

            _attempts.Reset(dto.Email);
            HttpContext.Audit().Log(AuditActions.AuthLogin, AuditOutcome.Success, dto.Email);
            return Ok(result);
        }

    }
}