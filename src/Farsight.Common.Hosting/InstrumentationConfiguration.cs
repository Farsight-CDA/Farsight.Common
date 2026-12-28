namespace Farsight.Common.Hosting;

internal sealed class InstrumentationConfiguration
{
    public const string SECTION_NAME = "Instrumentation";

    public string? MetricsListenUrl { get; set; }
    public string? LogsOTLPUrl { get; set; }
}
