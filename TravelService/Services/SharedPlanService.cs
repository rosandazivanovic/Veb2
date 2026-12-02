using Microsoft.EntityFrameworkCore;
using System.Net.Http.Json;
using TravelService.Data;
using TravelService.DTOs;
using TravelService.Models;

namespace TravelService.Services
{
    public class SharedPlanService
    {
        private readonly AppDbContext _context;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly TokenCacheService _tokenCache;
        private readonly ILogger<SharedPlanService> _logger;

        public SharedPlanService(
            AppDbContext context,
            IHttpClientFactory httpClientFactory,
            TokenCacheService tokenCache,
            ILogger<SharedPlanService> logger)
        {
            _context = context;
            _httpClientFactory = httpClientFactory;
            _tokenCache = tokenCache;
            _logger = logger;
        }

        public async Task<SharedPlanResponseDto> Create(int planId, CreateSharedPlanDto dto)
        {
            var shared = new SharedPlan
            {
                TravelPlanId = planId,
                AccessType = dto.AccessType,
                ExpiresAt = DateTime.UtcNow.AddDays(dto.ExpiresInDays)
            };

            _context.SharedPlans.Add(shared);
            await _context.SaveChangesAsync();

            await _tokenCache.SetAsync(shared.Token, new SharedPlanCacheEntry
            {
                TravelPlanId = shared.TravelPlanId,
                AccessType = shared.AccessType,
                ExpiresAt = shared.ExpiresAt
            });

            return new SharedPlanResponseDto
            {
                Token = shared.Token,
                AccessType = shared.AccessType,
                ExpiresAt = shared.ExpiresAt
            };
        }

        public async Task<(TravelPlan? plan, string? accessType, List<ChecklistItemDto> checklist)> GetByToken(string token)
        {
            var shared = await _context.SharedPlans
                .Include(s => s.TravelPlan)
                    .ThenInclude(p => p.Destinations)
                .Include(s => s.TravelPlan)
                    .ThenInclude(p => p.Activities)
                .FirstOrDefaultAsync(s => s.Token == token && s.ExpiresAt > DateTime.UtcNow);

            if (shared == null) return (null, null, new List<ChecklistItemDto>());

            var checklist = await GetChecklistForPlan(shared.TravelPlan.Id, token);

            return (shared.TravelPlan, shared.AccessType, checklist);
        }

        // Prosljeđuje shared token, pa ChecklistService može preko access-check endpointa
        // potvrditi da link važi za ovaj plan.
        private async Task<List<ChecklistItemDto>> GetChecklistForPlan(int planId, string sharedToken)
        {
            try
            {
                var client = _httpClientFactory.CreateClient("ChecklistService");
                using var request = new HttpRequestMessage(HttpMethod.Get, $"api/travel-plans/{planId}/checklist");
                request.Headers.TryAddWithoutValidation("X-Shared-Token", sharedToken);

                using var response = await client.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("ChecklistService je vratio {Status} za plan {PlanId}", (int)response.StatusCode, planId);
                    return new List<ChecklistItemDto>();
                }

                return await response.Content.ReadFromJsonAsync<List<ChecklistItemDto>>()
                       ?? new List<ChecklistItemDto>();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Poziv ka ChecklistService nije uspio za plan {PlanId}", planId);
                return new List<ChecklistItemDto>();
            }
        }
    }
}