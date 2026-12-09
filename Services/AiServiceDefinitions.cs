namespace GoogleAccountManager.Services;

public sealed record AiServiceDefinition(string ServiceType, string DisplayName, string Url);

public static class AiServiceDefinitions
{
    public static IReadOnlyList<AiServiceDefinition> All { get; } = Array.AsReadOnly(new[]
    {
        new AiServiceDefinition("Dola", "Dola AI", "https://www.dola.com/chat/create-image"),
        new AiServiceDefinition("GoogleFlow", "Google Flow", "https://labs.google/fx/tools/flow")
    });

    public static AiServiceDefinition? Find(string? serviceType)
    {
        var value = serviceType?.Trim();
        return All.FirstOrDefault(service => string.Equals(service.ServiceType, value, StringComparison.OrdinalIgnoreCase));
    }

    public static string? NormalizeType(string? serviceType) => Find(serviceType)?.ServiceType;
}
