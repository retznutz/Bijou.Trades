namespace Bijou.Trades.Core.Users;

/// <summary>An account.</summary>
public sealed record CmsUser
{
    /// <summary>Role that can do everything.</summary>
    public const string Admin = "Admin";

    /// <summary>Role that can edit pages and media.</summary>
    public const string Editor = "Editor";

    /// <summary>Permanent id.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Sign-in name.</summary>
    public string UserName { get; set; } = "";

    /// <summary>Sign-in name in the form used for lookups.</summary>
    public string NormalizedUserName { get; set; } = "";

    /// <summary>Admin or Editor.</summary>
    public string Role { get; set; } = Editor;

    /// <summary>Salted password hash.</summary>
    public string? PasswordHash { get; set; }

    /// <summary>Changes when existing sessions must end.</summary>
    public string SecurityStamp { get; set; } = "";

    /// <summary>Changes on every save.</summary>
    public string ConcurrencyStamp { get; set; } = "";

    /// <summary>Failed sign-ins since the last success.</summary>
    public int AccessFailedCount { get; set; }

    /// <summary>When a temporary lock ends.</summary>
    public DateTimeOffset? LockoutEnd { get; set; }
}
