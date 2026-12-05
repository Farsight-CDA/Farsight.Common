using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Farsight.Common.Hosting;

/// <summary>
/// Extension methods for running Farsight hosts.
/// </summary>
public static class IHostExtensions
{
    extension(IHost host)
    {
        /// <summary>
        /// Runs the host, logging fatal exceptions before disposal (except <see cref="HostAbortedException"/>) and returning <c>0</c> or <c>-1</c>.
        /// </summary>
        public async Task<int> RunFarsightAsync(CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(host);

            var logger = host.Services.GetService<ILoggerFactory>()?.CreateLogger(typeof(IHostExtensions));

            try
            {
                await host.StartAsync(cancellationToken);
                await host.WaitForShutdownAsync(cancellationToken);
                return 0;
            }
            catch(Exception exception) when(exception is not HostAbortedException)
            {
                logger?.LogCritical(exception, "Application terminated unexpectedly.");
                return -1;
            }
            finally
            {
                if(host is IAsyncDisposable asyncDisposable)
                {
                    await asyncDisposable.DisposeAsync();
                }
                else
                {
                    host.Dispose();
                }
            }
        }
    }
}
