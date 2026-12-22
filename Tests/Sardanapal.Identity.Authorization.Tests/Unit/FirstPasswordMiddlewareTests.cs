using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Sardanapal.Identity.Authorization.Filters;
using Sardanapal.Identity.Authorization.Middlewares;
using Sardanapal.Identity.Contract.IService;
using Sardanapal.Identity.Share.Static;
using Sardanapal.ViewModel.Response;
using Xunit;

namespace Sardanapal.Identity.Authorization.Tests.Unit
{
    public class FirstPasswordMiddlewareTests
    {
        private static IIdentityProvider CreateProvider(string? claim, bool authorized = true)
        {
            IIdentityProvider provider = Substitute.For<IIdentityProvider>();
            provider.IsAuthorized.Returns(authorized);
            provider.Claims.Returns(claim is null
                ? null
                : new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(SdClaimTypes.MustChangePassword, claim) }, "Test")));
            return provider;
        }

        private static DefaultHttpContext CreateContext(bool hasEndpoint, bool allowChange)
        {
            DefaultHttpContext context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();
            if (hasEndpoint)
            {
                object[] metadata = allowChange
                    ? new object[] { new AllowFirstPasswordChangeAttribute() }
                    : Array.Empty<object>();
                context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(metadata), "test"));
            }

            return context;
        }

        [Theory]
        [InlineData(null, true, false)]
        [InlineData("false", true, false)]
        [InlineData("true", false, false)]
        [InlineData("true", true, true)]
        public async Task Middleware_PassesThrough_WhenNotRestricted(string? claim, bool hasEndpoint, bool allowChange)
        {
            DefaultHttpContext context = CreateContext(hasEndpoint, allowChange);
            bool called = false;
            FirstPasswordMiddleware middleware = new FirstPasswordMiddleware(_ =>
            {
                called = true;
                return Task.CompletedTask;
            });

            await middleware.InvokeAsync(context, CreateProvider(claim));

            called.Should().BeTrue();
            context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        }

        [Fact]
        public async Task Middleware_ReturnsForbiddenResponse_WhenPasswordChangeIsRequired()
        {
            DefaultHttpContext context = CreateContext(true, false);
            bool called = false;
            FirstPasswordMiddleware middleware = new FirstPasswordMiddleware(_ =>
            {
                called = true;
                return Task.CompletedTask;
            });

            await middleware.InvokeAsync(context, CreateProvider("true"));

            called.Should().BeFalse();
            context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
            context.Response.Headers.CacheControl.ToString().Should().Be("no-store");
            context.Response.Body.Position = 0;
            using JsonDocument body = await JsonDocument.ParseAsync(context.Response.Body);
            body.RootElement.GetProperty("statusCode").GetByte().Should().Be((byte)StatusCode.Forbidden);
            body.RootElement.GetProperty("userMessage").GetString().Should().Be("Password change required.");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Authorize_StillRequiresAuthentication_OnAllowedEndpoint(bool authorized)
        {
            DefaultHttpContext context = CreateContext(true, true);
            IIdentityProvider provider = CreateProvider(authorized ? "true" : null, authorized);
            using ServiceProvider services = new ServiceCollection().AddSingleton(provider).BuildServiceProvider();
            context.RequestServices = services;
            ActionContext actionContext = new ActionContext(context, new RouteData(), new ActionDescriptor());
            ActionExecutingContext executing = new ActionExecutingContext(
                actionContext, new List<IFilterMetadata>(), new Dictionary<string, object?>(), new object());
            bool called = false;
            ActionExecutionDelegate next = () =>
            {
                called = true;
                return Task.FromResult(new ActionExecutedContext(actionContext, new List<IFilterMetadata>(), new object()));
            };

            await new AuthorizeAttribute().OnActionExecutionAsync(executing, next);

            called.Should().Be(authorized);
            if (!authorized)
            {
                executing.Result.Should().BeOfType<UnauthorizedResult>();
            }
        }
    }
}
