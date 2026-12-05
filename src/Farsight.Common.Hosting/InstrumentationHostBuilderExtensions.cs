using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

namespace Farsight.Common.Hosting;

/// <summary>
/// Extension methods for configuring OpenTelemetry metrics and logging on Farsight host builders.
/// </summary>
public static class InstrumentationHostBuilderExtensions
{
    /// <summary>
    /// Configures OpenTelemetry metrics (runtime, process, ASP.NET Core, and Prometheus HTTP listener) and OTLP logging.
    /// Metrics are enabled when <paramref name="metricsListenUrl"/> is provided, and OTLP logging is enabled when
    /// <paramref name="logsOtlpUrl"/> is provided.
    /// </summary>
    /// <typeparam name="TBuilder">The host application builder type.</typeparam>
    /// <param name="builder">The host application builder to configure.</param>
    /// <param name="serviceName">The OpenTelemetry <c>service.name</c> resource attribute value.</param>
    /// <param name="metricsListenUrl">Optional HTTP(S) listener prefix URL (supporting <c>*</c> or <c>+</c> wildcard hosts) for Prometheus metrics scraping.</param>
    /// <param name="logsOtlpUrl">Optional absolute HTTP(S) OTLP endpoint URL for exporting logs.</param>
    /// <param name="configureMetrics">Optional callback to register application-specific meters and views.</param>
    /// <returns>The same host builder for chaining.</returns>
    public static TBuilder AddFarsightInstrumentation<TBuilder>(
        this TBuilder builder,
        string serviceName,
        string? metricsListenUrl = null,
        string? logsOtlpUrl = null,
        Action<MeterProviderBuilder>? configureMetrics = null
    ) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        if(!String.IsNullOrWhiteSpace(metricsListenUrl))
        {
            if(!IsMetricsListenUrl(metricsListenUrl))
            {
                throw new ArgumentException(
                    "MetricsListenUrl must be a valid HTTP(S) listener URL without user info, query, or fragment.",
                    nameof(metricsListenUrl)
                );
            }

            string listenPrefix = $"{metricsListenUrl.TrimEnd('/')}/";

            _ = builder.Services.AddOpenTelemetry()
                .WithMetrics(metrics =>
                {
                    _ = metrics
                        .AddRuntimeInstrumentation()
                        .AddProcessInstrumentation()
                        .AddAspNetCoreInstrumentation();

                    configureMetrics?.Invoke(metrics);

                    _ = metrics.AddPrometheusHttpListener(options =>
                        // The exporter's UriBuilder rejects wildcard hosts; configure the listener prefix directly.
                        options.ConfigureHttpListener = (_, listener) =>
                        {
                            listener.Prefixes.Clear();
                            listener.Prefixes.Add(listenPrefix);
                        }
                    );
                });
        }

        if(!String.IsNullOrWhiteSpace(logsOtlpUrl))
        {
            if(!Uri.TryCreate(logsOtlpUrl, UriKind.Absolute, out var otlpEndpoint) || !IsHttpUrl(otlpEndpoint))
            {
                throw new ArgumentException(
                    "LogsOtlpUrl must be a valid absolute HTTP(S) URL.",
                    nameof(logsOtlpUrl)
                );
            }

            _ = builder.Logging.AddOpenTelemetry(options =>
            {
                options.IncludeFormattedMessage = true;
                _ = options.SetResourceBuilder(ResourceBuilder.CreateEmpty().AddService(serviceName));
                _ = options.AddOtlpExporter(exporter =>
                {
                    exporter.Endpoint = otlpEndpoint;
                    exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
                });
            });
        }

        return builder;
    }

    private static bool IsMetricsListenUrl(string value)
    {
        int schemeSeparatorIndex = value.IndexOf("://", StringComparison.Ordinal);
        if(schemeSeparatorIndex < 0)
        {
            return false;
        }

        int authorityStart = schemeSeparatorIndex + 3;
        if(authorityStart < value.Length
            && value[authorityStart] is '*' or '+'
            && (authorityStart + 1 == value.Length || value[authorityStart + 1] is ':' or '/'))
        {
            value = String.Concat(value.AsSpan(0, authorityStart), "localhost", value.AsSpan(authorityStart + 1));
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && IsHttpUrl(uri)
            && uri.UserInfo.Length == 0
            && uri.Query.Length == 0
            && uri.Fragment.Length == 0;
    }

    private static bool IsHttpUrl(Uri uri)
        => (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && !String.IsNullOrEmpty(uri.Host)
            && uri.Host is not ("*" or "+");
}
