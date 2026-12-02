using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace TravelPlanner.Auditing
{
    public static class CorrelationHeader
    {
        public const string Name = "X-Correlation-Id";
    }

    public sealed class CorrelationIdMiddleware
    {
        public const string ItemKey = "CorrelationId";
        private readonly RequestDelegate _next;
        private readonly bool _trustIncoming;

        public CorrelationIdMiddleware(RequestDelegate next, bool trustIncoming)
        {
            _next = next;
            _trustIncoming = trustIncoming;
        }

        public Task InvokeAsync(HttpContext context)
        {
            string? id = null;
            if (_trustIncoming)
            {
                var incoming = context.Request.Headers[CorrelationHeader.Name].ToString();
                if (IsValid(incoming)) id = incoming;
            }
            id ??= Guid.NewGuid().ToString("N");

            context.Items[ItemKey] = id;
            context.Request.Headers[CorrelationHeader.Name] = id;
            context.Response.OnStarting(() =>
            {
                context.Response.Headers[CorrelationHeader.Name] = id;
                return Task.CompletedTask;
            });

            return _next(context);
        }

        private static bool IsValid(string value) =>
            !string.IsNullOrEmpty(value) && value.Length <= 64 &&
            value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');
    }

    public sealed class CorrelationIdHandler : DelegatingHandler
    {
        private readonly IHttpContextAccessor _accessor;

        public CorrelationIdHandler(IHttpContextAccessor accessor) => _accessor = accessor;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var id = _accessor.HttpContext?.Items[CorrelationIdMiddleware.ItemKey] as string;
            if (!string.IsNullOrEmpty(id) && !request.Headers.Contains(CorrelationHeader.Name))
                request.Headers.TryAddWithoutValidation(CorrelationHeader.Name, id);

            return base.SendAsync(request, cancellationToken);
        }
    }
}
