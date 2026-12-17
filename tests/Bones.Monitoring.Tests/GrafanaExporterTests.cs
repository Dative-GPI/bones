using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

using Bones.Monitoring.Core;

using Xunit;

namespace Bones.Monitoring.Tests
{
    /// <summary>
    /// Construit réellement les providers avec les exportateurs OTLP : un décalage de versions
    /// entre OpenTelemetry et ses exportateurs fait échouer ici (TypeLoadException / MissingMethodException)
    /// au lieu de faire planter les applications au démarrage.
    /// </summary>
    public class GrafanaExporterTests
    {
        [Fact]
        public void PrometheusExporterBuildsMeterProvider()
        {
            using var provider = Sdk.CreateMeterProviderBuilder()
                .AddMeter("bones.tests")
                .AddPrometheusExporter("http://localhost:9090", "/api/v1/otlp/v1/metrics")
                .Build();

            Assert.NotNull(provider);
        }

        [Fact]
        public void PrometheusHttpListenerBuildsMeterProvider()
        {
            using var provider = Sdk.CreateMeterProviderBuilder()
                .AddMeter("bones.tests")
                .AddPrometheusHttpListener("http://localhost:19464/")
                .Build();

            Assert.NotNull(provider);
        }

        [Fact]
        public void TempoExporterBuildsTracerProvider()
        {
            using var provider = Sdk.CreateTracerProviderBuilder()
                .AddSource("bones.tests")
                .AddTempoExporter("http://localhost:4317?token=dGVzdA==")
                .Build();

            Assert.NotNull(provider);
        }
    }
}
