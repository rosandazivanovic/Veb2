using Microsoft.EntityFrameworkCore;
using TravelService.Data;

namespace TravelService.Services
{
    /// <summary>
    /// Provjerava da datumi aktivnosti i destinacija upadaju u period putovanja (StartDate - EndDate plana).
    /// Vraća poruku greške ili null ako je sve u redu. Poredi se samo datum, bez vremena.
    /// </summary>
    public static class PlanDateRange
    {
        public static async Task<string?> ValidateAsync(AppDbContext context, int planId, DateTime from, DateTime to)
        {
            var range = await context.TravelPlans
                .Where(p => p.Id == planId)
                .Select(p => new { p.StartDate, p.EndDate })
                .FirstOrDefaultAsync();

            if (range == null) return null; // nepostojeći plan hvata filter za pristup

            var start = range.StartDate.Date;
            var end = range.EndDate.Date;

            if (from.Date < start || to.Date > end)
                return $"Datum mora biti unutar perioda putovanja ({start:dd.MM.yyyy} - {end:dd.MM.yyyy}).";

            return null;
        }
    }
}
