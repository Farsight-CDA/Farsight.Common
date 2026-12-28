using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using System.Reflection;

namespace Farsight.Common.Hosting;

/// <summary>
/// Extension methods for configuring Farsight host application builders.
/// </summary>
public static class IHostApplicationBuilderExtensions
{
    private const string DOCKER_SECRETS_DIRECTORY = "/run/secrets";
    private static readonly TimeSpan _defaultStartupTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _defaultShutdownTimeout = TimeSpan.FromSeconds(5);

    extension<TBuilder>(TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        /// <summary>
        /// Adds required JSON files (relative to <see cref="AppContext.BaseDirectory"/>), optional dev user secrets, and <c>/run/secrets</c>.
        /// </summary>
        public TBuilder AddFarsightConfiguration(
            Assembly? userSecretsAssembly = null,
            params ReadOnlySpan<string> jsonFiles
        )
        {
            ArgumentNullException.ThrowIfNull(builder);

            foreach(string jsonFile in jsonFiles)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(jsonFile);

                string resolvedPath = Path.Combine(AppContext.BaseDirectory, jsonFile);
                _ = builder.Configuration.AddJsonFile(resolvedPath, optional: false, reloadOnChange: false);
            }

            if(userSecretsAssembly is not null && builder.Environment.IsDevelopment())
            {
                _ = builder.Configuration.AddUserSecrets(userSecretsAssembly, optional: true);
            }

            _ = builder.Configuration.AddKeyPerFile(DOCKER_SECRETS_DIRECTORY, optional: true, reloadOnChange: false);

            return builder;
        }

        /// <summary>
        /// Configures <see cref="HostOptions"/> to stop on background service exceptions with 30s/5s default startup/shutdown timeouts.
        /// </summary>
        public TBuilder ConfigureFarsightHostOptions(
            TimeSpan? startupTimeout = null,
            TimeSpan? shutdownTimeout = null
        )
        {
            ArgumentNullException.ThrowIfNull(builder);

            _ = builder.Services.Configure<HostOptions>(options =>
            {
                options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.StopHost;
                options.StartupTimeout = startupTimeout ?? _defaultStartupTimeout;
                options.ShutdownTimeout = shutdownTimeout ?? _defaultShutdownTimeout;
            });

            return builder;
        }

        /// <summary>
        /// Configures UTC colored console logging and reads the optional <c>Instrumentation</c> section.
        /// <c>MetricsListenUrl</c> enables Prometheus metrics and <c>LogsOTLPUrl</c> enables OTLP logs.
        /// </summary>
        /// <param name="serviceName">The OTLP service name and the application meter name.</param>
        /// <param name="configureMetrics">Configures additional meters and views when metrics are enabled.</param>
        public TBuilder AddFarsightInstrumentation(
            string serviceName,
            Action<MeterProviderBuilder>? configureMetrics = null
        )
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

            var instrumentation = builder.Configuration
                .GetSection(InstrumentationConfiguration.SECTION_NAME)
                .Get<InstrumentationConfiguration>(static options => options.ErrorOnUnknownConfiguration = true);

            _ = builder.Logging.AddSimpleConsole(static options =>
            {
                options.UseUtcTimestamp = true;
                options.IncludeScopes = false;
                options.ColorBehavior = LoggerColorBehavior.Enabled;
            });

            string? metricsListenUrl = instrumentation?.MetricsListenUrl;
            if(!String.IsNullOrWhiteSpace(metricsListenUrl))
            {
                if(!IsMetricsListenUrl(metricsListenUrl))
                {
                    throw new InvalidOperationException(
                        "Instrumentation:MetricsListenUrl must be a valid HTTP(S) listener URL without user info, query, or fragment."
                    );
                }

                string listenPrefix = $"{metricsListenUrl.TrimEnd('/')}/";

                _ = builder.Services.AddOpenTelemetry()
                    .WithMetrics(metrics =>
                    {
                        _ = metrics
                            .AddMeter(serviceName)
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

            string? logsOtlpUrl = instrumentation?.LogsOTLPUrl;
            if(!String.IsNullOrWhiteSpace(logsOtlpUrl))
            {
                if(!Uri.TryCreate(logsOtlpUrl, UriKind.Absolute, out var otlpEndpoint) || !IsHttpUrl(otlpEndpoint))
                {
                    throw new InvalidOperationException("Instrumentation:LogsOTLPUrl must be a valid absolute HTTP(S) URL.");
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
