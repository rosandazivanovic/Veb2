using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Net.Http.Json;
using TravelPlanner.Auditing;

namespace ExpenseService.Filters
{
    public class PlanAccessFilter : IAsyncActionFilter
    {
        private readonly IHttpClientFactory _httpClientFactory;

        public PlanAccessFilter(IHttpClientFactory httpClientFactory)
        {
            _httpClientFactory = httpClientFactory;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (!context.RouteData.Values.TryGetValue("planId", out var planIdValue) ||
                !int.TryParse(planIdValue?.ToString(), out var planId))
            {
                context.Result = new UnauthorizedObjectResult(
                    new { message = "Nevažeća putanja." });
                return;
            }

            var client = _httpClientFactory.CreateClient("TravelService");

            var authHeader = context.HttpContext.Request.Headers["Authorization"].ToString();
            var sharedToken = context.HttpContext.Request.Headers["X-Shared-Token"].ToString();
            var isAuthenticated = context.HttpContext.User?.Identity?.IsAuthenticated == true;

            // Poslat je JWT, ali nije prošao provjeru (istekao, krivotvoren): 401, da ga uhvati pravilo R7.
            // Ranije je ovakav zahtjev dobijao 403 bez korisnika, pa ga nijedno pravilo nije brojalo.
            if (!string.IsNullOrEmpty(authHeader) && !isAuthenticated)
            {
                context.Result = new UnauthorizedObjectResult(new { message = "Niste autorizovani." });
                return;
            }

            if (!isAuthenticated && string.IsNullOrEmpty(sharedToken))
            {
                context.Result = new UnauthorizedObjectResult(new { message = "Niste autorizovani." });
                return;
            }

            var request = new HttpRequestMessage(HttpMethod.Get, $"api/travel-plans/{planId}/access-check");

            if (!string.IsNullOrEmpty(authHeader))
                request.Headers.Add("Authorization", authHeader);
            if (!string.IsNullOrEmpty(sharedToken))
                request.Headers.Add("X-Shared-Token", sharedToken);

            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request);
            }
            catch
            {
                context.Result = new ObjectResult(
                    new { message = "Servis za provjeru pristupa nije dostupan." })
                { StatusCode = 503 };
                return;
            }

            if (!response.IsSuccessStatusCode)
            {
                context.Result = new UnauthorizedObjectResult(
                    new { message = "Niste autorizovani." });
                return;
            }

            var result = await response.Content.ReadFromJsonAsync<AccessCheckResult>();
            if ((result == null || !result.HasAccess) && !isAuthenticated)
            {
                // Pristup samo sa tokenom dijeljenog linka, a token ne važi: isti događaj kao na /api/shared-plans (pravilo R4).
                context.HttpContext.Audit().Log(AuditActions.ShareAccess, AuditOutcome.Failure,
                    $"token:{AuditLogger.Fingerprint(sharedToken)}", $"invalid_or_expired;planId:{planId}");
                context.Result = new UnauthorizedObjectResult(new { message = "Token nije validan ili je istekao." });
                return;
            }

            if (result == null || !result.HasAccess)
            {
                context.Result = new ObjectResult(
                    new { message = "Nemate pristup ovom planu." })
                { StatusCode = 403 };
                return;
            }

            var httpMethod = context.HttpContext.Request.Method;
            var isWriteOperation = httpMethod is "POST" or "PUT" or "PATCH" or "DELETE";

            if (isWriteOperation && !result.CanEdit)
            {
                context.Result = new ObjectResult(
                    new { message = "Nemate dozvolu za izmjenu." })
                { StatusCode = 403 };
                return;
            }

            // Kraj putovanja koristi kontroler za provjeru datuma troška.
            if (result.EndDate.HasValue)
                context.HttpContext.Items["PlanEnd"] = result.EndDate.Value;

            await next();
        }

        private class AccessCheckResult
        {
            public bool HasAccess { get; set; }
            public bool CanEdit { get; set; }
            public DateTime? StartDate { get; set; }
            public DateTime? EndDate { get; set; }
        }
    }
}