using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Builder;
using Sardanapal.Identity.Authorization.Middlewares;
using Sardanapal.Identity.Contract.IService;

namespace Sardanapal.Identity.Authorization;

public static class Configuration
{
    /// <summary>
    /// Injecting Auth Filters required services
    /// </summary>
    /// <typeparam name="TTokenService"></typeparam>
    /// <param name="services"></param>
    /// <returns></returns>
    public static IServiceCollection AddAuthServices<TTokenService>(this IServiceCollection services)
        where TTokenService : class, ITokenService
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ITokenService, TTokenService>();
        return services;
    }

    /// <summary>
    /// Using Auth MiddleWares
    /// </summary>
    /// <param name="app"></param>
    /// <returns></returns>
    public static IApplicationBuilder UseSardanapalAuthentication(this IApplicationBuilder app, bool withRefreshToken = false)
    {
        if (!withRefreshToken)
        {
            app.UseMiddleware<SdAuthorizationMiddleware>();
        }
        else
        {
            app.UseMiddleware<SdAuthorizationMiddlewareWithRefreshToken>();
        }

        return app;
    }

    public static IApplicationBuilder UseSardanapalFirstPasswordChange(this IApplicationBuilder app)
    {
        app.UseMiddleware<FirstPasswordMiddleware>();
        return app;
    }
}
