using System;
using System.IO;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace TravelPlanner.Auditing
{
    public static class AuditExtensions
    {
        /// <param name="trustForwardedHeaders">
        /// true za servise iza gateway-a; false za sam gateway, koji je ulazna tačka i ne smije vjerovati
        /// X-Forwarded-For zaglavlju koje pošalje klijent.
        /// </param>
        public static IServiceCollection AddAuditing(this IServiceCollection services, IConfiguration configuration,
            string serviceName, bool trustForwardedHeaders = true)
        {
            var directory = ResolveLogDirectory(configuration["Audit:LogDirectory"]);
            var options = new AuditOptions
            {
                ServiceName = serviceName,
                TrustForwardedHeaders = trustForwardedHeaders,
                TrustedProxies = AuditOptions.ParseNetworks(configuration.GetSection("Audit:TrustedProxies").Get<string[]>()),
            };

            var logger = new Serilog.LoggerConfiguration()
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
                .MinimumLevel.Override("System", Serilog.Events.LogEventLevel.Warning)
                .Enrich.WithProperty("Service", serviceName)
                .Enrich.WithProperty("ProcessId", Environment.ProcessId)
                .WriteTo.Logger(lc => lc
                    .Filter.ByIncludingOnly(Serilog.Filters.Matching.FromSource("Audit"))
                    .WriteTo.File(
                        new Serilog.Formatting.Compact.CompactJsonFormatter(),
                        Path.Combine(directory, $"audit-{serviceName}-.json"),
                        rollingInterval: Serilog.RollingInterval.Day,
                        retainedFileCountLimit: 30,
                        shared: true))
                .WriteTo.Logger(lc => lc
                    .Filter.ByExcluding(Serilog.Filters.Matching.FromSource("Audit"))
                    .WriteTo.File(
                        Path.Combine(directory, $"app-{serviceName}-.log"),
                        restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Warning,
                        rollingInterval: Serilog.RollingInterval.Day,
                        retainedFileCountLimit: 30,
                        shared: true))
                .CreateLogger();

            services.AddLogging(builder => builder.AddSerilog(logger, dispose: true));
            services.AddHttpContextAccessor();
            services.AddSingleton(options);
            services.AddSingleton<IAuditLogger, AuditLogger>();
            services.AddTransient<CorrelationIdHandler>();
            services.ConfigureHttpClientDefaults(b => b.AddHttpMessageHandler<CorrelationIdHandler>());

            // Znak života svakih N sekundi (Audit:HeartbeatSeconds, zadano 60, 0 = isključeno), za pravilo R12.
            var heartbeat = configuration.GetValue<int?>("Audit:HeartbeatSeconds") ?? 60;
            if (heartbeat > 0)
                services.AddHostedService(sp => new AuditHeartbeatService(
                    sp.GetRequiredService<IAuditLogger>(), TimeSpan.FromSeconds(heartbeat)));

            return services;
        }

        private static string ResolveLogDirectory(string? configured)
        {
            var wanted = string.IsNullOrWhiteSpace(configured) ? @"C:\TravelPlannerLogs" : configured;
            try
            {
                Directory.CreateDirectory(wanted);
                return wanted;
            }
            catch
            {
                var fallback = Path.Combine(Path.GetTempPath(), "TravelPlannerLogs");
                Directory.CreateDirectory(fallback);
                return fallback;
            }
        }

        public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app, bool trustIncoming)
        {
            app.Use(async (context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    if (context.Response.StatusCode == StatusCodes.Status404NotFound)
                        context.Response.Headers["X-ServiceFabric"] = "ResourceNotFound";
                    return Task.CompletedTask;
                });
                await next();
            });
            return app.UseMiddleware<CorrelationIdMiddleware>(trustIncoming);
        }

        public static IApplicationBuilder UseAccessDeniedAudit(this IApplicationBuilder app)
            => app.UseMiddleware<AccessDeniedAuditMiddleware>();

        public static IAuditLogger Audit(this HttpContext context)
            => context.RequestServices.GetRequiredService<IAuditLogger>();

        /// <summary>
        /// Kojim pravom je zahtjev prošao provjeru pristupa planu: "via=admin" (admin nalog), "via=owner"
        /// (prijavljeni vlasnik) ili "via=share_link" (token dijeljenog linka, bez prijave). Ide u polje Detail.
        /// </summary>
        public static string AccessVia(this HttpContext context)
        {
            if (context.User?.Identity?.IsAuthenticated == true)
                return context.User.FindFirst(ClaimTypes.Role)?.Value == "admin" ? "via=admin" : "via=owner";
            return "via=share_link";
        }

        /// <summary>Bilježi izmjenu stavke plana: Subject = planId, Detail = ID stavke i pravo pristupa.</summary>
        public static void AuditPlanItem(this HttpContext context, string action, int planId, int? itemId,
            string outcome = AuditOutcome.Success, string? reason = null)
        {
            var detail = (itemId.HasValue ? $"itemId:{itemId};" : "") + context.AccessVia()
                         + (reason != null ? ";" + reason : "");
            context.Audit().Log(action, outcome, $"planId:{planId}", detail);
        }
    }

    public sealed class AccessDeniedAuditMiddleware
    {
        private readonly RequestDelegate _next;

        public AccessDeniedAuditMiddleware(RequestDelegate next) => _next = next;

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                // Neobrađena greška: ranije je završavala samo u app-*.log, koji se ne šalje u SIEM.
                // Upisuje se samo tip izuzetka (bez poruke, koja može sadržati podatke), pa se izuzetak
                // prosljeđuje dalje, da odgovor ostane isti (HTTP 500).
                if (!context.RequestAborted.IsCancellationRequested)
                    context.Audit().Log(AuditActions.ServiceError, AuditOutcome.Failure, detail: DescribeException(ex));
                throw;
            }

            var status = context.Response.StatusCode;
            if (status >= 500 && !context.Items.ContainsKey(AuditLogger.LoggedFlag))
            {
                // 5xx bez izuzetka (npr. 503 kada drugi servis ne odgovara pri provjeri pristupa).
                context.Audit().Log(AuditActions.ServiceError, AuditOutcome.Failure, detail: $"http_{status}");
                return;
            }

            if ((status == 401 || status == 403) && !context.Items.ContainsKey(AuditLogger.LoggedFlag))
            {
                context.Audit().Log(
                    status == 401 ? AuditActions.AccessUnauthorized : AuditActions.AccessForbidden,
                    AuditOutcome.Denied,
                    detail: status == 401 ? UnauthorizedReason(context) : "http_403");
            }
        }

        // Npr. "DbUpdateException<SqlException": vanjski i najdublji tip, dovoljno za razlikovanje greške baze od greške u kodu.
        private static string DescribeException(Exception ex)
        {
            var inner = ex;
            while (inner.InnerException != null) inner = inner.InnerException;
            return inner == ex ? ex.GetType().Name : $"{ex.GetType().Name}<{inner.GetType().Name}";
        }

        // Razlikuje istekao token od krivotvorenog (loš potpis) i od zahtjeva bez ikakvog tokena.
        private static string UnauthorizedReason(HttpContext context)
        {
            if (context.Items[AuditLogger.AuthErrorKey] is string reason) return reason;
            return string.IsNullOrEmpty(context.Request.Headers.Authorization.ToString()) ? "no_token" : "http_401";
        }
    }
}
