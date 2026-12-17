using Microsoft.EntityFrameworkCore;
using System.Net.Http.Json;
using TravelService.Data;
using TravelService.DTOs;
using TravelService.Models;

namespace TravelService.Services
{
    public class TravelPlanService
    {
        private readonly AppDbContext _context;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly TokenCacheService _tokenCache;
        private readonly ILogger<TravelPlanService> _logger;

        public TravelPlanService(
            AppDbContext context,
            IHttpClientFactory httpClientFactory,
            TokenCacheService tokenCache,
            ILogger<TravelPlanService> logger)
        {
            _context = context;
            _httpClientFactory = httpClientFactory;
            _tokenCache = tokenCache;
            _logger = logger;
        }

        public async Task<List<TravelPlanResponseDto>> GetAll(int userId)
        {
            var plans = await _context.TravelPlans
                .Where(p => p.UserId == userId)
                .ToListAsync();

            return await MapManyToDto(plans);
        }

        public async Task<List<TravelPlanResponseDto>> GetAllForAdmin()
        {
            var plans = await _context.TravelPlans.ToListAsync();

            return await MapManyToDto(plans);
        }

        /// <summary>
        /// Aktivnosti i destinacije koje ne bi bile unutar novog perioda plana. Null = sve je u redu.
        /// Troškovi su u drugom servisu i njih provjerava ExpenseService pri unosu.
        /// </summary>
        public async Task<string?> CheckItemsInRange(int id, DateTime start, DateTime end)
        {
            var activitiesOut = await _context.Activities
                .CountAsync(a => a.TravelPlanId == id && (a.Date.Date < start.Date || a.Date.Date > end.Date));
            var destinationsOut = await _context.Destinations
                .CountAsync(d => d.TravelPlanId == id && (d.ArrivalDate.Date < start.Date || d.DepartureDate.Date > end.Date));

            if (activitiesOut == 0 && destinationsOut == 0) return null;

            var parts = new List<string>();
            if (activitiesOut > 0) parts.Add($"aktivnosti: {activitiesOut}");
            if (destinationsOut > 0) parts.Add($"destinacije: {destinationsOut}");
            return $"Novi period ne obuhvata sve stavke plana ({string.Join(", ", parts)}). " +
                   "Prvo ih pomjerite ili obrišite, pa promijenite datume.";
        }

        public async Task<(DateTime Start, DateTime End)?> GetDateRange(int id)
        {
            var range = await _context.TravelPlans
                .Where(p => p.Id == id)
                .Select(p => new { p.StartDate, p.EndDate })
                .FirstOrDefaultAsync();
            return range == null ? null : (range.StartDate, range.EndDate);
        }

        public async Task<TravelPlanResponseDto?> GetById(int id, int userId, string role)
        {
            TravelPlan? plan;
            if (role == "admin")
                plan = await _context.TravelPlans.FirstOrDefaultAsync(p => p.Id == id);
            else
                plan = await _context.TravelPlans.FirstOrDefaultAsync(p => p.Id == id && p.UserId == userId);

            return plan == null ? null : await MapToDto(plan);
        }

        /// <summary>ID vlasnika plana ili null ako plan ne postoji (za audit admin pristupa tuđem planu).</summary>
        public async Task<int?> GetOwnerId(int id)
        {
            return await _context.TravelPlans
                .Where(p => p.Id == id)
                .Select(p => (int?)p.UserId)
                .FirstOrDefaultAsync();
        }

        public async Task<TravelPlanResponseDto> Create(CreateTravelPlanDto dto, int userId)
        {
            var plan = new TravelPlan
            {
                Title = dto.Title,
                Description = dto.Description ?? string.Empty,
                StartDate = dto.StartDate,
                EndDate = dto.EndDate,
                Budget = dto.Budget,
                Notes = dto.Notes ?? string.Empty,
                UserId = userId
            };

            _context.TravelPlans.Add(plan);
            await _context.SaveChangesAsync();
            return await MapToDto(plan);
        }

        public async Task<TravelPlanResponseDto?> Update(int id, UpdateTravelPlanDto dto, int userId, string role)
        {
            TravelPlan? plan;
            if (role == "admin")
                plan = await _context.TravelPlans.FirstOrDefaultAsync(p => p.Id == id);
            else
                plan = await _context.TravelPlans.FirstOrDefaultAsync(p => p.Id == id && p.UserId == userId);

            if (plan == null) return null;

            plan.Title = dto.Title;
            plan.Description = dto.Description ?? string.Empty;
            plan.StartDate = dto.StartDate;
            plan.EndDate = dto.EndDate;
            plan.Budget = dto.Budget;
            plan.Notes = dto.Notes ?? string.Empty;

            await _context.SaveChangesAsync();
            return await MapToDto(plan);
        }

        // Redoslijed: prvo se briše plan (sa aktivnostima, destinacijama i share linkovima, kaskadno u istoj bazi),
        // pa tek onda troškovi i lista u drugim servisima. Ranije je bilo obrnuto, pa je kod greške korisnik mogao
        // ostati sa planom bez troškova. Sada najgori slučaj su troškovi bez plana: niko ih ne može vidjeti
        // (provjera pristupa za taj plan vraća 404), a neuspjelo čišćenje se bilježi kao plan.cleanup failure.
        public async Task<PlanDeleteResult> Delete(int id, int userId, string role)
        {
            TravelPlan? plan;
            if (role == "admin")
                plan = await _context.TravelPlans.FirstOrDefaultAsync(p => p.Id == id);
            else
                plan = await _context.TravelPlans.FirstOrDefaultAsync(p => p.Id == id && p.UserId == userId);

            if (plan == null) return new PlanDeleteResult { Found = false };

            _context.TravelPlans.Remove(plan);
            await _context.SaveChangesAsync();
            await _tokenCache.RemoveByPlanIdAsync(id);

            return new PlanDeleteResult { Found = true, CleanupFailed = await DeleteCrossServiceDataAsync(id) };
        }

        /// <summary>Briše sve planove korisnika. Vraća planove čije čišćenje u drugim servisima nije uspjelo.</summary>
        public async Task<Dictionary<int, List<string>>> DeleteAllForUser(int userId)
        {
            var plans = await _context.TravelPlans
                .Where(p => p.UserId == userId)
                .ToListAsync();

            var ids = plans.Select(p => p.Id).ToList();
            _context.TravelPlans.RemoveRange(plans);
            await _context.SaveChangesAsync();
            await _tokenCache.RemoveByPlanIdsAsync(ids);

            var failed = new Dictionary<int, List<string>>();
            foreach (var planId in ids)
            {
                var f = await DeleteCrossServiceDataAsync(planId);
                if (f.Count > 0) failed[planId] = f;
            }
            return failed;
        }

        private async Task<List<string>> DeleteCrossServiceDataAsync(int planId)
        {
            var failed = new List<string>();
            if (!await TryDeleteAsync("ExpenseService", $"api/travel-plans/{planId}/expenses")) failed.Add("expenses");
            if (!await TryDeleteAsync("ChecklistService", $"api/travel-plans/{planId}/checklist")) failed.Add("checklist");
            return failed;
        }

        private async Task<bool> TryDeleteAsync(string clientName, string url)
        {
            try
            {
                var client = _httpClientFactory.CreateClient(clientName);
                using var response = await client.DeleteAsync(url);
                if (response.IsSuccessStatusCode) return true;

                _logger.LogWarning("{Client} je vratio {Status} za DELETE {Url}", clientName, (int)response.StatusCode, url);
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "DELETE ka {Client} nije uspio ({Url})", clientName, url);
                return false;
            }
        }

        private async Task<decimal?> GetTotalSpent(int planId)
        {
            try
            {
                var client = _httpClientFactory.CreateClient("ExpenseService");
                var response = await client.GetFromJsonAsync<TotalSpentDto>(
                    $"api/travel-plans/{planId}/expenses/total");
                return response?.TotalSpent ?? 0;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Ukupni trošak plana {PlanId} nije dostupan", planId);
                return null;
            }
        }

        // Jedan poziv ExpenseService-u za sve planove liste (ranije jedan poziv po planu, redom).
        // Null = servis nije odgovorio, pa nijedan iznos nije poznat.
        private async Task<Dictionary<int, decimal>?> GetTotalsSpent(IReadOnlyCollection<int> planIds)
        {
            if (planIds.Count == 0) return new Dictionary<int, decimal>();
            try
            {
                var client = _httpClientFactory.CreateClient("ExpenseService");
                using var response = await client.PostAsJsonAsync("api/internal/expense-totals", planIds);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<Dictionary<int, decimal>>() ?? new Dictionary<int, decimal>();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Ukupni troškovi za {Count} planova nisu dostupni", planIds.Count);
                return null;
            }
        }

        private async Task<List<TravelPlanResponseDto>> MapManyToDto(List<TravelPlan> plans)
        {
            var totals = await GetTotalsSpent(plans.Select(p => p.Id).ToList());
            return plans
                .Select(p => ToDto(p, totals == null ? null : (decimal?)totals.GetValueOrDefault(p.Id, 0m)))
                .ToList();
        }

        private async Task<TravelPlanResponseDto> MapToDto(TravelPlan plan)
            => ToDto(plan, await GetTotalSpent(plan.Id));

        private static TravelPlanResponseDto ToDto(TravelPlan plan, decimal? total)
        {
            var totalSpent = total ?? 0;

            return new TravelPlanResponseDto
            {
                Id = plan.Id,
                Title = plan.Title,
                Description = plan.Description,
                StartDate = plan.StartDate,
                EndDate = plan.EndDate,
                Budget = plan.Budget,
                Notes = plan.Notes,
                TotalSpent = totalSpent,
                RemainingBudget = plan.Budget - totalSpent,
                TotalSpentAvailable = total.HasValue,
                CreatedAt = plan.CreatedAt
            };
        }

        public async Task<string?> CheckSharedAccess(int planId, string token)
        {
            var shared = await _context.SharedPlans
                .FirstOrDefaultAsync(s => s.Token == token
                    && s.TravelPlanId == planId
                    && s.ExpiresAt > DateTime.UtcNow);
            return shared?.AccessType;
        }

    }
}