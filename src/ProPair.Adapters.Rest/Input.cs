using ProPair.Domain.Common;

namespace ProPair.Adapters.Rest;

/// <summary>JSON may leave out or null anything the request records declare as there: that is a bad request.</summary>
internal static class Input
{
    public static T Required<T>(T? value, string name) where T : class =>
        value ?? throw new DomainException($"'{name}' is missing.");

    /// <summary>A list that is there and has no empty entries.</summary>
    public static IEnumerable<T> Each<T>(IReadOnlyList<T?>? values, string name) where T : class =>
        Required(values, name).Select(v => Required(v, name));
}
