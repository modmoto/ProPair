using System.Collections.Concurrent;
using ProPair.Domain.GameSystems;
using QuestPDF.Infrastructure;

namespace ProPair.Adapters.Pdf;

/// <summary>The army icons embedded in this assembly, each loaded once and shared by all documents.</summary>
internal static class ArmyIcons
{
    private static readonly ConcurrentDictionary<string, Image?> Images = new();

    public static Image? Find(Army army) => army.Icon is { } icon ? Images.GetOrAdd(icon, Load) : null;

    private static Image? Load(string icon)
    {
        var assembly = typeof(ArmyIcons).Assembly;
        // the folder separator in the resource name depends on the machine that built it
        var name = assembly.GetManifestResourceNames().FirstOrDefault(n => n.Replace('\\', '/') == $"armies/{icon}");
        if (name is null) return null;
        using var stream = assembly.GetManifestResourceStream(name)!;
        return Image.FromStream(stream);
    }
}
