using Microsoft.Extensions.DependencyInjection;
using P2Pulse.Core.Abstractions;

namespace P2Pulse.Collectors;

public static class DependencyInjection
{
    /// <summary>
    /// Регистрирует все публичные реализации <see cref="IP2PCollector"/> из этой сборки.
    /// Новому коллектору достаточно существовать в P2Pulse.Collectors — Worker и ядро
    /// не знают конкретных классов бирж.
    /// </summary>
    public static IServiceCollection AddP2PCollectors(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var collectorTypes = typeof(DependencyInjection).Assembly.DefinedTypes
            .Where(static type =>
                type is { IsClass: true, IsAbstract: false, IsPublic: true, ContainsGenericParameters: false }
                && typeof(IP2PCollector).IsAssignableFrom(type));

        foreach (var collectorType in collectorTypes)
        {
            services.AddSingleton(typeof(IP2PCollector), collectorType);
        }

        return services;
    }
}
