using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProPair.Domain.Common;

namespace ProPair.Domain.Melee;

public sealed record MeleeCombat(MeleeSide A, MeleeSide B)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { IgnoreReadOnlyProperties = true };

    public static MeleeCombat Of(MeleeSide a, MeleeSide b) => new(Normal(a, "A"), Normal(b, "B"));

    public string Key() => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        $"{typeof(MeleeCombat).Module.ModuleVersionId}\n{JsonSerializer.Serialize(this, Json)}")));

    public SpreadSampler Spread() => MeleeSimulation.Spread(A, B);

    public void Check()
    {
        if (!Fits(A) || !Fits(B)) throw new DomainException("This combat is too large to calculate.");
    }

    private static MeleeSide Normal(MeleeSide side, string name) => side with
    {
        Name = name,
        Units = side.Units?.Select(u => u?.Unit is null
            ? u!
            : u with
            {
                Width = u.Width ?? u.Unit.DefaultWidth,
                Weapons = u.Weapons is { Count: > 0 } picks ? picks.OrderBy(p => p.Row).ThenBy(p => p.Later).ToList() : null,
            }).ToList()!,
    };

    private static bool Fits(MeleeSide? side) => side?.Units is { Count: > 0 and <= 12 } units && units.All(u =>
        u?.Unit is { Name.Length: <= 100, Attacks.Count: <= 12, Rules.Count: <= 300, ModelRules.Count: <= 300 } unit
        && unit.Models is > 0 and <= 200 && unit.Hp is > 0 and <= 30 && unit.Height is >= 0 and <= 10
        && unit.Base.Width is >= 0 and <= 500 && unit.Base.Length is >= 0 and <= 500
        && u.Width is null or (> 0 and <= 200)
        && u.X is null or (>= -5000 and <= 5000) && u.File is null or (>= 0 and <= 200)
        && u.Weapons is null or { Count: <= 24 }
        && unit.Attacks.All(row => row is { Rules.Count: <= 60, Tags: not null } && row.Att is >= 0 and <= 30)
        && unit.Rules.Concat(unit.ModelRules).Concat(unit.Attacks.SelectMany(row => row.Rules))
            .All(rule => rule is { Name: not null, Args.Length: <= 200 } && rule.Bounded));
}
