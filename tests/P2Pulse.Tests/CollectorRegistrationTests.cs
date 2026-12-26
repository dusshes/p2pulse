using Microsoft.Extensions.DependencyInjection;
using P2Pulse.Collectors;
using P2Pulse.Collectors.Bybit;
using P2Pulse.Collectors.Htx;
using P2Pulse.Collectors.Mexc;
using P2Pulse.Collectors.Okx;
using P2Pulse.Core.Abstractions;

namespace P2Pulse.Tests;

public sealed class CollectorRegistrationTests
{
    [Fact]
    public void AddP2PCollectors_DiscoversAllCollectorsWithoutExplicitRegistration()
    {
        var services = new ServiceCollection();
        services.AddP2PCollectors();

        var descriptors = services.Where(descriptor => descriptor.ServiceType == typeof(IP2PCollector)).ToArray();
        var implementationTypes = descriptors
            .Select(descriptor => descriptor.ImplementationType)
            .OrderBy(type => type?.Name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            new[]
            {
                typeof(BybitP2PCollector),
                typeof(HtxP2PCollector),
                typeof(MexcP2PCollector),
                typeof(OkxP2PCollector),
            }.OrderBy(type => type.Name, StringComparer.Ordinal).ToArray(),
            implementationTypes);
    }
}
