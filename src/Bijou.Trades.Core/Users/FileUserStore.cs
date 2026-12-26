using System.Text.Json;
using Bijou.Trades.Core.Storage;
using Microsoft.AspNetCore.Identity;

namespace Bijou.Trades.Core.Users;

/// <summary>Keeps accounts in one owner-only JSON file, in place of Identity's usual database.</summary>
public sealed class FileUserStore(CmsPaths paths) :
    IUserPasswordStore<CmsUser>, IUserSecurityStampStore<CmsUser>, IUserLockoutStore<CmsUser>, IQueryableUserStore<CmsUser>
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly Lock _gate = new();
    private Dictionary<string, CmsUser>? _users;
    private DateTime _readAt;

    /// <summary>All accounts. Callers get copies, so nothing changes without a save.</summary>
    public IQueryable<CmsUser> Users
    {
        get
        {
            lock (_gate)
            {
                return All().Values.Select(u => u with { }).ToList().AsQueryable();
            }
        }
    }

    /// <inheritdoc/>
    public Task<IdentityResult> CreateAsync(CmsUser user, CancellationToken cancellationToken) => Change(users =>
        users.Values.Any(u => u.NormalizedUserName == user.NormalizedUserName) ? "That name is already used." : Store(users, user));

    /// <inheritdoc/>
    public Task<IdentityResult> UpdateAsync(CmsUser user, CancellationToken cancellationToken) => Change(users =>
    {
        if (!users.TryGetValue(user.Id, out var stored) || stored.ConcurrencyStamp != user.ConcurrencyStamp)
        {
            return "This account was changed at the same time. Try again.";
        }

        if (stored.Role == CmsUser.Admin && user.Role != CmsUser.Admin && LastAdmin(users))
        {
            return "The site needs at least one admin.";
        }

        return Store(users, user);
    });

    /// <inheritdoc/>
    public Task<IdentityResult> DeleteAsync(CmsUser user, CancellationToken cancellationToken) => Change(users =>
    {
        if (users.GetValueOrDefault(user.Id)?.Role == CmsUser.Admin && LastAdmin(users))
        {
            return "The site needs at least one admin.";
        }

        users.Remove(user.Id);
        return null;
    });

    /// <inheritdoc/>
    public Task<CmsUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) => Find(u => u.Id == userId);

    /// <inheritdoc/>
    public Task<CmsUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        Find(u => u.NormalizedUserName == normalizedUserName);

    /// <inheritdoc/>
    public Task<string> GetUserIdAsync(CmsUser user, CancellationToken cancellationToken) => Task.FromResult(user.Id);

    /// <inheritdoc/>
    public Task<string?> GetUserNameAsync(CmsUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.UserName);

    /// <inheritdoc/>
    public Task<string?> GetNormalizedUserNameAsync(CmsUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.NormalizedUserName);

    /// <inheritdoc/>
    public Task<string?> GetPasswordHashAsync(CmsUser user, CancellationToken cancellationToken) => Task.FromResult(user.PasswordHash);

    /// <inheritdoc/>
    public Task<bool> HasPasswordAsync(CmsUser user, CancellationToken cancellationToken) => Task.FromResult(user.PasswordHash is not null);

    /// <inheritdoc/>
    public Task<string?> GetSecurityStampAsync(CmsUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.SecurityStamp);

    /// <inheritdoc/>
    public Task<DateTimeOffset?> GetLockoutEndDateAsync(CmsUser user, CancellationToken cancellationToken) => Task.FromResult(user.LockoutEnd);

    /// <inheritdoc/>
    public Task<int> GetAccessFailedCountAsync(CmsUser user, CancellationToken cancellationToken) => Task.FromResult(user.AccessFailedCount);

    /// <inheritdoc/>
    public Task<bool> GetLockoutEnabledAsync(CmsUser user, CancellationToken cancellationToken) => Task.FromResult(true);

    /// <inheritdoc/>
    public Task SetUserNameAsync(CmsUser user, string? userName, CancellationToken cancellationToken) => Set(() => user.UserName = userName ?? "");

    /// <inheritdoc/>
    public Task SetNormalizedUserNameAsync(CmsUser user, string? normalizedName, CancellationToken cancellationToken) =>
        Set(() => user.NormalizedUserName = normalizedName ?? "");

    /// <inheritdoc/>
    public Task SetPasswordHashAsync(CmsUser user, string? passwordHash, CancellationToken cancellationToken) => Set(() => user.PasswordHash = passwordHash);

    /// <inheritdoc/>
    public Task SetSecurityStampAsync(CmsUser user, string stamp, CancellationToken cancellationToken) => Set(() => user.SecurityStamp = stamp);

    /// <inheritdoc/>
    public Task SetLockoutEndDateAsync(CmsUser user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken) => Set(() => user.LockoutEnd = lockoutEnd);

    /// <inheritdoc/>
    public Task<int> IncrementAccessFailedCountAsync(CmsUser user, CancellationToken cancellationToken) => Task.FromResult(++user.AccessFailedCount);

    /// <inheritdoc/>
    public Task ResetAccessFailedCountAsync(CmsUser user, CancellationToken cancellationToken) => Set(() => user.AccessFailedCount = 0);

    /// <inheritdoc/>
    public Task SetLockoutEnabledAsync(CmsUser user, bool enabled, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    private static Task Set(Action change)
    {
        change();
        return Task.CompletedTask;
    }

    private static bool LastAdmin(Dictionary<string, CmsUser> users) => users.Values.Count(u => u.Role == CmsUser.Admin) <= 1;

    private static string? Store(Dictionary<string, CmsUser> users, CmsUser user)
    {
        user.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        users[user.Id] = user with { };
        return null;
    }

    private Task<CmsUser?> Find(Func<CmsUser, bool> match)
    {
        lock (_gate)
        {
            return Task.FromResult(All().Values.FirstOrDefault(match) is { } user ? user with { } : null);
        }
    }

    private Task<IdentityResult> Change(Func<Dictionary<string, CmsUser>, string?> change)
    {
        lock (_gate)
        {
            // Work on a copy so a failed write leaves memory matching the file.
            var next = new Dictionary<string, CmsUser>(All());
            if (change(next) is { } problem)
            {
                return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "Store", Description = problem }));
            }

            AtomicFile.Write(paths.Users, JsonSerializer.Serialize(next.Values, Json), ownerOnly: true);
            _users = next;
            _readAt = File.GetLastWriteTimeUtc(paths.Users);
            return Task.FromResult(IdentityResult.Success);
        }
    }

    // The file is re-read when it changes, so reset-password works while the site is running.
    private Dictionary<string, CmsUser> All()
    {
        var written = File.GetLastWriteTimeUtc(paths.Users);
        if (_users is null || written != _readAt)
        {
            _users = File.Exists(paths.Users)
                ? JsonSerializer.Deserialize<List<CmsUser>>(File.ReadAllText(paths.Users))!.ToDictionary(u => u.Id)
                : [];
            _readAt = written;
        }

        return _users;
    }
}
