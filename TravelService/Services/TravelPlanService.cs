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

            var result = new List<TravelPlanResponseDto>();
            foreach (var plan in plans)
                result.Add(await MapToDto(plan));

            return result;
        }

        public async Task<List<TravelPlanResponseDto>> GetAllForAdmin()
        {
            var plans = await _context.TravelPlans.ToListAsync();

            var result = new List<TravelPlanResponseDto>();
            foreach (var plan in plans)
                result.Add(await MapToDto(plan));

            return result;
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

        public async Task<bool> Delete(int id, int userId, string role)
        {
            TravelPlan? plan;
            if (role == "admin")
                plan = await _context.TravelPlans.FirstOrDefaultAsync(p => p.Id == id);
            else
                plan = await _context.TravelPlans.FirstOrDefaultAsync(p => p.Id == id && p.UserId == userId);

            if (plan == null) return false;

            // Plan se briše tek kad su obrisani i troškovi i checklista; inače bi ostali bez vlasnika.
            if (!await DeleteCrossServiceDataAsync(id))
                throw new HttpRequestException($"Brisanje povezanih podataka za plan {id} nije uspjelo.");

            await _tokenCache.RemoveByPlanIdAsync(id);

            _context.TravelPlans.Remove(plan);
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task DeleteAllForUser(int userId)
        {
            var plans = await _context.TravelPlans
                .Where(p => p.UserId == userId)
                .ToListAsync();

            // Brišu se samo planovi čiji su povezani podaci uspješno obrisani.
            // Ako bilo koji ne uspije, na kraju se baca izuzetak (pozivalac ne briše korisnika), a ponovni pokušaj je siguran.
            var cleaned = new List<TravelPlan>();
            var anyFailed = false;

            foreach (var plan in plans)
            {
                if (await DeleteCrossServiceDataAsync(plan.Id))
                    cleaned.Add(plan);
                else
                    anyFailed = true;
            }

            if (cleaned.Count > 0)
            {
                await _tokenCache.RemoveByPlanIdsAsync(cleaned.Select(p => p.Id));
                _context.TravelPlans.RemoveRange(cleaned);
                await _context.SaveChangesAsync();
            }

            if (anyFailed)
                throw new HttpRequestException($"Brisanje povezanih podataka nije uspjelo za sve planove korisnika {userId}.");
        }

        // Vraća true samo ako su oba servisa potvrdila brisanje (2xx).
        private async Task<bool> DeleteCrossServiceDataAsync(int planId)
        {
            var expensesOk = await TryDeleteAsync("ExpenseService", $"api/travel-plans/{planId}/expenses");
            var checklistOk = await TryDeleteAsync("ChecklistService", $"api/travel-plans/{planId}/checklist");
            return expensesOk && checklistOk;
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

        private async Task<decimal> GetTotalSpent(int planId)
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
                _logger.LogWarning(ex, "Ukupni trošak plana {PlanId} nije dostupan, prikazuje se 0", planId);
                return 0;
            }
        }

        private async Task<TravelPlanResponseDto> MapToDto(TravelPlan plan)
        {
            var totalSpent = await GetTotalSpent(plan.Id);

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