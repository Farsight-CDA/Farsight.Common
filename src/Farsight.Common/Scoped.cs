using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Farsight.Common;

/// <summary>
/// Base type for generated application services with one instance per dependency injection scope.
/// </summary>
/// <param name="provider">The service provider for the current scope.</param>
/// <param name="logger">The logger for this service.</param>
/// <param name="lifetime">The host application lifetime controller.</param>
public abstract class Scoped(IServiceProvider provider, ILogger logger, IHostApplicationLifetime lifetime)
{
    /// <summary>
    /// The service provider for resolving dependencies within the current scope.
    /// </summary>
    protected readonly IServiceProvider _provider = provider;

    /// <summary>
    /// The logger associated with this service.
    /// </summary>
    protected readonly ILogger _logger = logger;

    /// <summary>
    /// The application lifetime used to coordinate shutdown.
    /// </summary>
    protected readonly IHostApplicationLifetime _lifetime = lifetime;
}
