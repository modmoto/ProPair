using ProPair.Domain.GameSystems;

namespace ProPair.Adapters.NewRecruit.Api;

public static class NewRecruitSystems
{
    public static readonly IReadOnlyDictionary<string, long> Ids = new Dictionary<string, long>
    {
        [GameSystem.NinthAge.Id] = 736602462, // The 9th Age 3rd Edition
        [GameSystem.Warhammer40k.Id] = 827374861, // 11th Edition
    };
}
