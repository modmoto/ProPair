using ProPair.Contracts;

namespace ProPair.Web.Services;

/// <summary>The rules flyout: one at a time, with the way back through the cards opened from each other.</summary>
public sealed class RuleFlyoutState
{
    private readonly Stack<string> _path = new();
    private IReadOnlyDictionary<string, RuleCardDto> _cards = new Dictionary<string, RuleCardDto>();

    public event Action? Changed;

    public RuleCardDto? Card => _path.TryPeek(out var key) ? _cards.GetValueOrDefault(key) : null;
    public bool CanGoBack => _path.Count > 1;
    public int Depth => _path.Count;

    public bool Has(string? key) => key is not null && _cards.ContainsKey(key);

    /// <summary>A term of a list was tapped.</summary>
    public void Open(ListRulesDto rules, string key)
    {
        _cards = rules.Cards;
        _path.Clear();
        Follow(key);
    }

    /// <summary>Something named on the open card was tapped.</summary>
    public void Follow(string key)
    {
        if (!_cards.ContainsKey(key)) return;
        _path.Push(key);
        Changed?.Invoke();
    }

    public void Back()
    {
        if (_path.TryPop(out _)) Changed?.Invoke();
    }

    public void Close()
    {
        if (_path.Count == 0) return;
        _path.Clear();
        Changed?.Invoke();
    }
}
