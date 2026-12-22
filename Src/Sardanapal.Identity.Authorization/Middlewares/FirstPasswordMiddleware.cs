using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Sardanapal.Identity.Authorization.Filters;
using Sardanapal.Identity.Contract.IService;
using Sardanapal.Identity.Share.Static;
using Sardanapal.ViewModel.Response;

namespace Sardanapal.Identity.Authorization.Middlewares
{
    public sealed class FirstPasswordMiddleware
    {
        private readonly RequestDelegate _next;

        public FirstPasswordMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context, IIdentityProvider identityProvider)
        {
            Endpoint? endpoint = context.GetEndpoint();
            if (endpoint is null ||
                endpoint.Metadata.GetMetadata<AllowFirstPasswordChangeAttribute>() is not null ||
                identityProvider.Claims?.HasClaim(SdClaimTypes.MustChangePassword, "true") != true)
            {
                await _next(context);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.WriteAsJsonAsync(new Response(NullLogger.Instance)
            {
                StatusCode = StatusCode.Forbidden,
                UserMessage = "Password change required."
            }, context.RequestAborted);
        }
    }
}
