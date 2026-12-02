using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;

namespace TravelPlanner.Auditing
{
    public static class AuditExtensions
    {
        public static IServiceCollection AddAuditing(this IServiceCollection services, IConfiguration configuration, string serviceName)
        {
            var directory = ResolveLogDirectory(configuration["Audit:LogDirectory"]);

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
            services.AddSingleton<IAuditLogger, AuditLogger>();
            services.AddTransient<CorrelationIdHandler>();
            services.ConfigureHttpClientDefaults(b => b.AddHttpMessageHandler<CorrelationIdHandler>());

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
    }

    public sealed class AccessDeniedAuditMiddleware
    {
        private readonly RequestDelegate _next;

        public AccessDeniedAuditMiddleware(RequestDelegate next) => _next = next;

        public async Task InvokeAsync(HttpContext context)
        {
            await _next(context);

            var status = context.Response.StatusCode;
            if ((status == 401 || status == 403) && !context.Items.ContainsKey(AuditLogger.LoggedFlag))
            {
                context.Audit().Log(
                    status == 401 ? AuditActions.AccessUnauthorized : AuditActions.AccessForbidden,
                    AuditOutcome.Denied,
                    detail: $"http_{status}");
            }
        }
    }
}
