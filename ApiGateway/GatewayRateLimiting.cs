using System;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TravelPlanner.Auditing;

namespace ApiGateway
{
    /// <summary>
    /// Ograničenje broja zahtjeva po IP adresi klijenta, prije prosljeđivanja servisima. Ranije su masovni PDF
    /// izvoz, pogađanje tokena i password spraying bili samo otkriveni (SIEM), a sada se i usporavaju.
    /// Granice (zahtjeva u minuti) su u appsettings.json, sekcija RateLimiting; Enabled=false isključuje sve.
    /// Odbijen zahtjev dobija 429 i bilježi se kao gateway.rate_limited (pravilo R15).
    /// </summary>
    public static class GatewayRateLimiting
    {
        private static readonly RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;
        private static readonly Regex Auth = new(@"^/api/auth/(login|register)/?$", Opts);
        private static readonly Regex Share = new(@"^/api/shared-plans/[^/]+/?$", Opts);
        private static readonly Regex Pdf = new(@"^/api/travel-plans/[^/]+/pdf/?$", Opts);

        /// <summary>Grupa zahtjeva: prijava/registracija, otvaranje dijeljenog linka, PDF ili sve ostalo.</summary>
        public static string Classify(HttpRequest request)
        {
            var path = request.Path.Value ?? "/";
            if (HttpMethods.IsPost(request.Method) && Auth.IsMatch(path)) return "auth";
            if (HttpMethods.IsGet(request.Method) && Share.IsMatch(path)) return "share";
            if (HttpMethods.IsGet(request.Method) && Pdf.IsMatch(path)) return "pdf";
            return "general";
        }

        public static IServiceCollection AddGatewayRateLimiting(this IServiceCollection services, IConfiguration configuration)
        {
            var section = configuration.GetSection("RateLimiting");
            var enabled = section.GetValue("Enabled", true);
            int Limit(string key, int fallback) => Math.Max(1, section.GetValue($"{key}PerMinute", fallback));
            var limits = new System.Collections.Generic.Dictionary<string, int>
            {
                ["auth"] = Limit("Auth", 30),
                ["share"] = Limit("Share", 30),
                ["pdf"] = Limit("Pdf", 20),
                ["general"] = Limit("General", 600),
            };

            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                {
                    if (!enabled || HttpMethods.IsOptions(context.Request.Method))
                        return RateLimitPartition.GetNoLimiter("none");

                    var group = Classify(context.Request);
                    var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                    return RateLimitPartition.GetFixedWindowLimiter($"{group}:{ip}", _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits[group],
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
                });
                options.OnRejected = async (ctx, token) =>
                {
                    var group = Classify(ctx.HttpContext.Request);
                    ctx.HttpContext.Audit().Log(AuditActions.GatewayRateLimited, AuditOutcome.Denied,
                        detail: $"group:{group};limit:{limits[group]}/min");
                    ctx.HttpContext.Response.Headers.RetryAfter = "60";
                    await ctx.HttpContext.Response.WriteAsJsonAsync(
                        new { message = "Previše zahtjeva. Sačekajte minut pa pokušajte ponovo." }, token);
                };
            });
            return services;
        }
    }
}
