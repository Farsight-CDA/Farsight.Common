using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics;

namespace Farsight.Common.Hosting;

/// <summary>
/// Extension methods for configuring Farsight ASP.NET Core web application builders.
/// </summary>
public static class WebApplicationBuilderExtensions
{
    extension(WebApplicationBuilder builder)
    {
        /// <summary>
        /// Configures Farsight API defaults: host options, <c>ProblemDetails</c> with <c>traceId</c>, and <c>ForwardedHeaders</c>.
        /// </summary>
        public WebApplicationBuilder AddFarsightApi(
            TimeSpan? startupTimeout = null,
            TimeSpan? shutdownTimeout = null
        )
        {
            ArgumentNullException.ThrowIfNull(builder);

            _ = builder.ConfigureFarsightHostOptions(startupTimeout, shutdownTimeout);

            _ = builder.Services.AddProblemDetails(static options =>
                options.CustomizeProblemDetails = static context =>
                    context.ProblemDetails.Extensions["traceId"] = Activity.Current?.TraceId.ToString()
                        ?? context.HttpContext.TraceIdentifier
            );

            _ = builder.Services.Configure<ForwardedHeadersOptions>(static options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
                    | ForwardedHeaders.XForwardedProto
                    | ForwardedHeaders.XForwardedHost;
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();
            });

            return builder;
        }
    }
}
