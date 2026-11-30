namespace ProPair.Domain.GameSystems;

/// <summary>Army of a game system, identified by a stable slug (e.g. "sylvan-elves").</summary>
/// <param name="Icon">
/// Image of the army as "{game system}/{file}" below the icon folder (src/ProPair.Web/wwwroot/img/armies):
/// a black symbol on transparent ground, so it can be inverted on dark ground. Null: only the short name is shown.
/// </param>
public sealed record Army(string Id, string Name, string Short, string? Icon = null);
