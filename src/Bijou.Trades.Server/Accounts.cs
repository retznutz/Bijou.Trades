using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Bijou.Trades.Core.Storage;
using Bijou.Trades.Core.Users;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Bijou.Trades.Server;

/// <summary>Sign-in setup.</summary>
public static class Accounts
{
    /// <summary>Policy for actions only admins may take.</summary>
    public const string AdminOnly = "AdminOnly";

    /// <summary>Readable by scripts and worth nothing to an attacker. It tells pages to offer the editor.</summary>
    public const string HintCookie = "cms";

    /// <summary>Registers accounts, sessions and policies.</summary>
    public static void AddAccounts(this IServiceCollection services, CmsPaths paths, bool development)
    {
        services.AddSingleton<FileUserStore>();
        services.AddSingleton<IUserStore<CmsUser>>(s => s.GetRequiredService<FileUserStore>());
        services.AddSingleton<SetupCode>();
        services.AddDataProtection().SetApplicationName("Cms").PersistKeysToFileSystem(new DirectoryInfo(paths.Keys));

        services.AddIdentityCore<CmsUser>(options =>
            {
                // Length beats forced symbols, which push people toward predictable passwords.
                options.Password.RequiredLength = 12;
                options.Password.RequiredUniqueChars = 5;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 8;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
            })
            .AddSignInManager()
            .AddClaimsPrincipalFactory<RoleClaims>()
            .AddDefaultTokenProviders();
        services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);
        // Checked on every request, so a password or role change ends other sessions at once. The lookup is in memory.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "cms_session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromDays(7);
            options.SlidingExpiration = true;
            options.Events.OnRedirectToLogin = c => Refuse(c.HttpContext, 401);
            options.Events.OnRedirectToAccessDenied = c => Refuse(c.HttpContext, 403);
        });
        services.AddAuthorizationBuilder().AddPolicy(AdminOnly, p => p.RequireClaim(ClaimTypes.Role, CmsUser.Admin));
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-Token";
            options.Cookie.Name = "cms_csrf";
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        });
    }

    /// <summary>Sets or clears the editor hint.</summary>
    public static void SetHint(HttpContext context, bool signedIn)
    {
        var options = new CookieOptions { Path = "/", SameSite = SameSiteMode.Lax, Secure = context.Request.IsHttps, MaxAge = TimeSpan.FromDays(7) };
        if (signedIn)
        {
            context.Response.Cookies.Append(HintCookie, "1", options);
        }
        else if (context.Request.Cookies.ContainsKey(HintCookie))
        {
            context.Response.Cookies.Delete(HintCookie, options);
        }
    }

    /// <summary>Handles "reset-password NAME" from the command line.</summary>
    public static async Task<int> ResetPasswordAsync(IServiceProvider services, string name)
    {
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<CmsUser>>();
        if (await users.FindByNameAsync(name) is not { } user)
        {
            Console.Error.WriteLine($"There is no account called '{name}'.");
            return 1;
        }

        Console.Write("New password: ");
        var result = await SetPasswordAsync(users, user, Console.ReadLine() ?? "");
        Console.WriteLine(result.Succeeded ? "Password changed." : string.Join(' ', result.Errors.Select(e => e.Description)));
        return result.Succeeded ? 0 : 1;
    }

    /// <summary>Checks and sets a password, ends the user's sessions and lifts any lock.</summary>
    public static async Task<IdentityResult> SetPasswordAsync(UserManager<CmsUser> users, CmsUser user, string password)
    {
        foreach (var validator in users.PasswordValidators)
        {
            var check = await validator.ValidateAsync(users, user, password);
            if (!check.Succeeded)
            {
                return check;
            }
        }

        user.PasswordHash = users.PasswordHasher.HashPassword(user, password);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        return await users.UpdateAsync(user);
    }

    private static Task Refuse(HttpContext context, int status)
    {
        context.Response.StatusCode = status;
        return Task.CompletedTask;
    }

    private sealed class RoleClaims(UserManager<CmsUser> users, IOptions<IdentityOptions> options)
        : UserClaimsPrincipalFactory<CmsUser>(users, options)
    {
        protected override async Task<ClaimsIdentity> GenerateClaimsAsync(CmsUser user)
        {
            var identity = await base.GenerateClaimsAsync(user);
            identity.AddClaim(new Claim(ClaimTypes.Role, user.Role));
            return identity;
        }
    }
}

/// <summary>One-time code that proves whoever creates the first admin can read the server log.</summary>
public sealed class SetupCode(FileUserStore store, IConfiguration configuration)
{
    /// <summary>The code for this run. Cms:SetupCode can fix it for unattended installs.</summary>
    public string Value { get; } = configuration["Cms:SetupCode"] is { Length: >= 12 } chosen
        ? chosen.ToUpperInvariant()
        : RandomNumberGenerator.GetString("ABCDEFGHJKMNPQRSTUVWXYZ23456789", 16);

    /// <summary>True until an account exists.</summary>
    public bool Needed => !store.Users.Any();

    /// <summary>Compares in constant time.</summary>
    public bool Matches(string? code) => CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(Encoding.UTF8.GetBytes((code ?? "").Trim().ToUpperInvariant())), SHA256.HashData(Encoding.UTF8.GetBytes(Value)));
}
