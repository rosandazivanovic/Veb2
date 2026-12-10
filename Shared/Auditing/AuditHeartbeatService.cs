using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace TravelPlanner.Auditing
{
    /// <summary>
    /// Periodično upisuje događaj service.heartbeat. Ako servis padne, zaglavi se ili prestane slati logove
    /// (npr. stao Filebeat), u SIEM-u prestaju stizati ovi događaji i pravilo R12 to prijavljuje.
    /// Bez toga bi tišina u SIEM-u izgledala isto kao "nema napada".
    /// </summary>
    public sealed class AuditHeartbeatService : BackgroundService
    {
        private readonly IAuditLogger _audit;
        private readonly TimeSpan _interval;

        public AuditHeartbeatService(IAuditLogger audit, TimeSpan interval)
        {
            _audit = audit;
            _interval = interval;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var started = Stopwatch.StartNew();
            using var timer = new PeriodicTimer(_interval);
            do
            {
                try
                {
                    _audit.Log(AuditActions.ServiceHeartbeat, AuditOutcome.Success,
                        detail: $"uptime_min:{(int)started.Elapsed.TotalMinutes}");
                }
                catch
                {
                    // Greška pri upisu ne smije srušiti servis.
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
    }
}
