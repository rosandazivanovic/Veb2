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
        /// <summary>Postavlja se kada je zahtjev već zabilježen kao neuspjeh ili odbijanje, da middleware ne doda opšti događaj.</summary>
        public const string LoggedFlag = "Audit.Logged";

        /// <summary>Razlog odbijanja JWT-a (token_expired, token_bad_signature...), upisuje ga JwtBearerEvents.OnAuthenticationFailed.</summary>
        public const string AuthErrorKey = "Audit.AuthError";

        private const int MaxFieldLength = 256;

        private readonly ILogger _logger;
        private readonly IHttpContextAccessor _accessor;
        private readonly AuditOptions _options;

        public AuditLogger(ILoggerFactory loggerFactory, IHttpContextAccessor accessor, AuditOptions options)
        {
            _logger = loggerFactory.CreateLogger("Audit");
            _accessor = accessor;
            _options = options;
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
                forwardedFor = Truncate(ctx.Request.Headers["X-Forwarded-For"].ToString(), 200);
                ip = ClientIp(ctx, forwardedFor);
                userAgent = Truncate(ctx.Request.Headers["User-Agent"].ToString(), 200);
                correlationId = ctx.Items[CorrelationIdMiddleware.ItemKey] as string;
                method = ctx.Request.Method;
                path = Truncate(ctx.Request.Path.Value, MaxFieldLength);

                // Samo neuspjeh i odbijanje "pokrivaju" zahtjev; uspješan događaj ne smije sakriti kasniji 401/403.
                if (outcome != AuditOutcome.Success)
                    ctx.Items[LoggedFlag] = true;
            }

            var level = outcome == AuditOutcome.Success ? LogLevel.Information : LogLevel.Warning;

            _logger.Log(level,
                "AUDIT {AuditAction} {AuditOutcome} user={UserId} role={UserRole} subject={Subject} ip={ClientIp} " +
                "correlation={CorrelationId} {Method} {Path} detail={Detail} forwardedFor={ForwardedFor} userAgent={UserAgent}",
                action, outcome, userId, role, Truncate(subject, MaxFieldLength), ip, correlationId, method, path,
                Truncate(detail, MaxFieldLength), forwardedFor, userAgent);
        }

        private string? ClientIp(HttpContext ctx, string? forwardedFor)
        {
            var remote = ctx.Connection.RemoteIpAddress;

            // X-Forwarded-For se uzima u obzir samo ako ga je postavio naš proxy (gateway / SF reverse proxy).
            if (!string.IsNullOrWhiteSpace(forwardedFor) && _options.IsTrustedProxy(remote))
            {
                var first = forwardedFor.Split(',').Select(s => s.Trim()).FirstOrDefault(s => s.Length > 0);
                if (first != null && System.Net.IPAddress.TryParse(StripZone(first), out var parsed))
                    return NormalizeIp(parsed.ToString());
            }
            return NormalizeIp(remote?.ToString());
        }

        private static string StripZone(string ip)
        {
            var pct = ip.IndexOf('%');
            return pct >= 0 ? ip.Substring(0, pct) : ip;
        }

        private static string? NormalizeIp(string? ip)
        {
            if (string.IsNullOrWhiteSpace(ip)) return ip;
            ip = StripZone(ip);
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

        /// <summary>
        /// Pretvara izuzetak iz JWT provjere u kratak razlog za audit log. Poredi se po imenu tipa da zajednički
        /// modul ne bi zavisio od JWT paketa (gateway ga nema).
        /// </summary>
        public static string DescribeAuthError(Exception? ex) => ex?.GetType().Name switch
        {
            "SecurityTokenExpiredException" => "token_expired",
            "SecurityTokenNotYetValidException" => "token_not_yet_valid",
            "SecurityTokenInvalidSignatureException" => "token_bad_signature",
            "SecurityTokenSignatureKeyNotFoundException" => "token_bad_signature",
            "SecurityTokenInvalidIssuerException" => "token_bad_issuer",
            "SecurityTokenInvalidAudienceException" => "token_bad_audience",
            "SecurityTokenMalformedException" => "token_malformed",
            _ => "token_invalid",
        };
    }
}
