namespace ProPair.Application;

public sealed class NotFoundException(string what) : Exception($"{what} not found.");

public sealed class ForbiddenException(string message) : Exception(message)
{
    /// <summary>The preparation does not exist or the caller may not see it – deliberately the same answer.</summary>
    public static ForbiddenException NoAccess() => new("You need the team's link or a sign-in with access.");

    public static ForbiddenException ReadOnly() => new("Read-only link.");
}

/// <summary>The request contradicts what is already there.</summary>
public sealed class ConflictException(string message) : Exception(message);
