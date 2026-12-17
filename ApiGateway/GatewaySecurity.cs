using System.Text.RegularExpressions;
using TravelPlanner.Auditing;

namespace ApiGateway
{
    /// <summary>
    /// Zaštita na ulaznoj tački:
    ///  1. blokira interne endpointe koje servisi pozivaju jedni nad drugima (preko SF reverse proxy-ja, port 19081),
    ///     a koje frontend nikad ne koristi; pokušaj se bilježi kao gateway.blocked_internal;
    ///  2. bilježi odgovore 5xx (servis nedostupan, timeout) kao gateway.upstream_error.
    /// </summary>
    public static class GatewaySecurity
    {
        private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        // Interni endpointi bez obzira na HTTP metodu.
        private static readonly Regex[] InternalPaths =
        {
            new(@"^/api/travel-plans/[^/]+/access-check/?$", Opts),   // provjera pristupa za Expense/Checklist
            new(@"^/api/travel-plans/internal(/|$)", Opts),            // brisanje svih planova korisnika
            new(@"^/api/travel-plans/[^/]+/expenses/total/?$", Opts),  // ukupni trošak za PDF
            new(@"^/api/internal(/|$)", Opts),                          // zbirni ukupni troškovi za listu planova
        };

        // DELETE nad cijelom kolekcijom (bez ID-a stavke) briše sve troškove / stavke plana: samo interni poziv.
        private static readonly Regex BulkDelete = new(@"^/api/travel-plans/[^/]+/(expenses|checklist)/?$", Opts);

        public static bool IsInternal(string method, string path) =>
            InternalPaths.Any(r => r.IsMatch(path)) ||
            (HttpMethods.IsDelete(method) && BulkDelete.IsMatch(path));

        public static IApplicationBuilder UseGatewaySecurity(this IApplicationBuilder app) =>
            app.Use(async (context, next) =>
            {
                var path = context.Request.Path.Value ?? string.Empty;

                if (IsInternal(context.Request.Method, path))
                {
                    context.Audit().Log(AuditActions.GatewayBlockedInternal, AuditOutcome.Denied,
                        subject: path, detail: $"method={context.Request.Method}");
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                await next();

                if (context.Response.StatusCode >= 500)
                {
                    context.Audit().Log(AuditActions.GatewayUpstreamError, AuditOutcome.Failure,
                        subject: path, detail: $"http_{context.Response.StatusCode}");
                }
            });
    }
}
