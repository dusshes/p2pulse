using Microsoft.Extensions.DependencyInjection;
using P2Pulse.Collectors;
using P2Pulse.Collectors.Bybit;
using P2Pulse.Core.Abstractions;

namespace P2Pulse.Tests;

public sealed class CollectorRegistrationTests
{
    [Fact]
    public void AddP2PCollectors_DiscoversBybitCollectorWithoutExplicitRegistration()
    {
        var services = new ServiceCollection();
        services.AddP2PCollectors();

        var descriptors = services.Where(descriptor => descriptor.ServiceType == typeof(IP2PCollector)).ToArray();
        var descriptor = Assert.Single(descriptors);

        Assert.Equal(typeof(BybitP2PCollector), descriptor.ImplementationType);
    }
}
