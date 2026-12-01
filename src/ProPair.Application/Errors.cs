using ProPair.Domain.Preparations;

namespace ProPair.Application;

public sealed class NotFoundException(string what) : Exception($"{what} not found.");

public sealed class ForbiddenException(string message) : Exception(message)
{
    /// <summary>The preparation does not exist or the caller may not see it – deliberately the same answer.</summary>
    public static ForbiddenException NoAccess() => new("You need the team's link or a sign-in with access.");

    /// <summary>Marks refusals a guest runs into: they may be here, but not do this.</summary>
    public const string MembersOnlyCode = "membersOnly";

    public static ForbiddenException MembersOnly() => new("Sign in and accept the invite to pair.") { Code = MembersOnlyCode };

    public static ForbiddenException AdminsOnly() => new(Preparation.AdminsOnly);

    /// <summary>Null: no access at all (or nothing the app has to tell apart).</summary>
    public string? Code { get; init; }
}

/// <summary>The request contradicts what is already there.</summary>
public sealed class ConflictException(string message) : Exception(message);
