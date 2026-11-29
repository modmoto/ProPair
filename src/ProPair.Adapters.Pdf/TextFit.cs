namespace ProPair.Adapters.Pdf;

/// <summary>
/// Rough height of wrapped text, to pick font sizes and page breaks up front.
/// The pages additionally scale to fit, so an estimate that is slightly off never breaks the layout.
/// </summary>
internal static class TextFit
{
    private const float AverageCharWidth = .5f; // Lato, in em
    private const float LineHeight = 1.2f;

    public static float Height(IEnumerable<string> paragraphs, float fontSize, float width, float spacing = 0)
    {
        var charsPerLine = Math.Max(1, width / (fontSize * AverageCharWidth));
        return paragraphs
            .SelectMany(p => p.Split('\n'))
            .Sum(line => Math.Max(1, MathF.Ceiling(line.Length / charsPerLine)) * fontSize * LineHeight + spacing);
    }
}
