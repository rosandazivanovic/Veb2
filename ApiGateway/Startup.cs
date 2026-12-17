using System;
using TravelPlanner.Auditing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Yarp.ReverseProxy;

namespace ApiGateway
{
    public class Startup
    {
        private readonly IConfiguration _configuration;
        public Startup(IConfiguration configuration) => _configuration = configuration;

        public void ConfigureServices(IServiceCollection services)
        {
            services.AddAuditing(_configuration, "gateway", trustForwardedHeaders: false);

            var allowedOrigins = _configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                                  ?? Array.Empty<string>();

            services.AddCors(options =>
            {
                options.AddPolicy("AllowFrontend", policy =>
                    policy.WithOrigins(allowedOrigins)
                          .AllowAnyHeader().AllowAnyMethod().AllowCredentials()
                          // Frontend čita ID zahtjeva i prikazuje ga uz grešku, da ga korisnik može prijaviti.
                          .WithExposedHeaders(CorrelationHeader.Name));
            });

            services.AddGatewayRateLimiting(_configuration);
            services.AddReverseProxy().LoadFromConfig(_configuration.GetSection("ReverseProxy"));
        }

        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            app.UseCorrelationId(trustIncoming: false);
            app.UseCors("AllowFrontend");
            app.UseGatewaySecurity();
            // Poslije CORS-a, da i odgovor 429 ima CORS zaglavlja (frontend može pročitati poruku).
            app.UseRateLimiter();
            app.UseRouting();
            app.UseEndpoints(endpoints => endpoints.MapReverseProxy());
        }
    }
}