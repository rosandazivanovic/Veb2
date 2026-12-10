using ExpenseService.Data;
using TravelPlanner.Auditing;
using ExpenseService.Filters;
using ExpenseService.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Fabric.Query;
using System.Text;

namespace ExpenseService
{
    public class ExpenseStartup
    {
        private readonly IConfiguration _configuration;

        public ExpenseStartup(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public void ConfigureServices(IServiceCollection services)
        {
            services.AddAuditing(_configuration, "expense");

            var allowedOrigins = _configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                                 ?? Array.Empty<string>();

            services.AddCors(options =>
            {
                options.AddPolicy("AllowFrontend", policy =>
                    policy.WithOrigins(allowedOrigins)
                          .AllowAnyHeader()
                          .AllowAnyMethod()
                          .AllowCredentials());
            });

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlServer(_configuration.GetConnectionString("DefaultConnection")));

            services.AddScoped<ExpenseItemService>();

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidIssuer = _configuration["Jwt:Issuer"],
                        ValidAudience = _configuration["Jwt:Audience"],
                        IssuerSigningKey = new SymmetricSecurityKey(
                            Encoding.UTF8.GetBytes((_configuration["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key nije podešen u appsettings.json.")))),
                        ClockSkew = TimeSpan.Zero
                    };
                    // Razlog odbijanja tokena (istekao, loš potpis...) ide u audit događaj access.unauthorized.
                    options.Events = new JwtBearerEvents
                    {
                        OnAuthenticationFailed = ctx =>
                        {
                            ctx.HttpContext.Items[AuditLogger.AuthErrorKey] = AuditLogger.DescribeAuthError(ctx.Exception);
                            return Task.CompletedTask;
                        }
                    };
                });

            services.AddAuthorization();
            services.AddHttpClient("TravelService", c =>
            {
                c.BaseAddress = new Uri(_configuration["Services:TravelServiceUrl"]!);
            });

            services.AddScoped<global::ExpenseService.Filters.PlanAccessFilter>();

            services.AddControllers();
        }

        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            app.UseCorrelationId(trustIncoming: true);
            app.UseAccessDeniedAudit();
            app.UseCors("AllowFrontend");
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseEndpoints(endpoints => endpoints.MapControllers());
        }
    }
}