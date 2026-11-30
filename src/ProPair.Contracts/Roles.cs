namespace ProPair.Contracts;

/// <summary>
/// Roles the identity provider gives in the claim "role". One place for server (policies) and app (what to show).
/// </summary>
public static class Roles
{
    /// <summary>ProPair admins: New Recruit sync, job dashboard, captain quiz.</summary>
    public const string Admin = "admin-pro-pair";
}
