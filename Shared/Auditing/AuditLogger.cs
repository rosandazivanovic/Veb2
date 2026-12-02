using System;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace TravelPlanner.Auditing
{
    public sealed class AuditLogger : IAuditLogger
    {
        public const string LoggedFlag = "Audit.Logged";

        private readonly ILogger _logger;
        private readonly IHttpContextAccessor _accessor;

        public AuditLogger(ILoggerFactory loggerFactory, IHttpContextAccessor accessor)
        {
            _logger = loggerFactory.CreateLogger("Audit");
            _accessor = accessor;
        }

        public void Log(string action, string outcome, string? subject = null, string? detail = null)
        {
            var ctx = _accessor.HttpContext;

            string? userId = null, role = null, ip = null, forwardedFor = null, userAgent = null;
            string? correlationId = null, method = null, path = null;

            if (ctx != null)
            {
                userId = ctx.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                role = ctx.User?.FindFirst(ClaimTypes.Role)?.Value;
                forwardedFor = ctx.Request.Headers["X-Forwarded-For"].ToString();
                ip = ClientIp(ctx, forwardedFor);
                userAgent = Truncate(ctx.Request.Headers["User-Agent"].ToString(), 200);
                correlationId = ctx.Items[CorrelationIdMiddleware.ItemKey] as string;
                method = ctx.Request.Method;
                path = ctx.Request.Path.Value;
                ctx.Items[LoggedFlag] = true;
            }

            var level = outcome == AuditOutcome.Success ? LogLevel.Information : LogLevel.Warning;

            _logger.Log(level,
                "AUDIT {AuditAction} {AuditOutcome} user={UserId} role={UserRole} subject={Subject} ip={ClientIp} " +
                "correlation={CorrelationId} {Method} {Path} detail={Detail} forwardedFor={ForwardedFor} userAgent={UserAgent}",
                action, outcome, userId, role, subject, ip, correlationId, method, path, detail, forwardedFor, userAgent);
        }

        private static string? ClientIp(HttpContext ctx, string forwardedFor)
        {
            if (!string.IsNullOrWhiteSpace(forwardedFor))
            {
                var first = forwardedFor.Split(',').Select(s => s.Trim()).FirstOrDefault(s => s.Length > 0);
                if (first != null) return Truncate(NormalizeIp(first), 64);
            }
            return NormalizeIp(ctx.Connection.RemoteIpAddress?.ToString());
        }

        private static string? NormalizeIp(string? ip)
        {
            if (string.IsNullOrWhiteSpace(ip)) return ip;
            var pct = ip.IndexOf('%');
            if (pct >= 0) ip = ip.Substring(0, pct);
            if (ip.StartsWith("::ffff:", StringComparison.OrdinalIgnoreCase) && ip.IndexOf('.') > 0) ip = ip.Substring(7);
            return ip;
        }

        private static string? Truncate(string? value, int max) =>
            string.IsNullOrEmpty(value) ? value : (value.Length <= max ? value : value.Substring(0, max));

        public static string Fingerprint(string value)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value ?? string.Empty));
            return Convert.ToHexString(hash, 0, 4).ToLowerInvariant();
        }
    }
}
