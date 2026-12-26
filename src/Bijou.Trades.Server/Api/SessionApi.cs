using System.Security.Claims;
using Bijou.Trades.Core;
using Bijou.Trades.Core.Users;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace Bijou.Trades.Server.Api;

/// <summary>Signing in, signing out and managing accounts.</summary>
public static class SessionApi
{
    /// <summary>Rate limit applied to anything that checks a secret.</summary>
    public const string SecretLimit = "secrets";

    // Checked when the name is unknown, so a wrong name takes as long as a wrong password.
    private static string? _decoyHash;

    /// <summary>Sign-in name and password.</summary>
    public sealed record Credentials(string UserName, string Password);

    /// <summary>First admin account.</summary>
    public sealed record SetupRequest(string Code, string UserName, string Password);

    /// <summary>Own password change.</summary>
    public sealed record PasswordChange(string Current, string Next);

    /// <summary>Account created or changed by an admin.</summary>
    public sealed record AccountEdit(string? UserName, string? Role, string? Password);

    /// <summary>Adds the endpoints.</summary>
    public static void Map(RouteGroupBuilder open, RouteGroupBuilder signedIn)
    {
        open.MapGet("/session", (HttpContext context, IAntiforgery antiforgery, SetupCode setup) =>
        {
            var known = context.User.Identity?.IsAuthenticated == true;
            Accounts.SetHint(context, known);
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new
            {
                user = known ? new { id = Id(context.User), userName = context.User.Identity!.Name, role = context.User.FindFirstValue(ClaimTypes.Role) } : null,
                setupNeeded = setup.Needed,
                csrf = antiforgery.GetAndStoreTokens(context).RequestToken
            });
        });

        open.MapPost("/setup", async (SetupRequest request, SetupCode setup, UserManager<CmsUser> users, SignInManager<CmsUser> signIn, HttpContext context) =>
        {
            if (!setup.Needed)
            {
                throw new CmsException(CmsError.Conflict, "This site already has an admin. Sign in instead.");
            }

            if (!setup.Matches(request.Code))
            {
                throw new CmsException(CmsError.Invalid, "That code doesn't match the one in the server log.", "code");
            }

            var user = new CmsUser { UserName = request.UserName.Trim(), Role = CmsUser.Admin };
            Check(await users.CreateAsync(user, request.Password));
            await signIn.SignInAsync(user, isPersistent: true);
            Accounts.SetHint(context, true);
            return Results.NoContent();
        }).RequireRateLimiting(SecretLimit);

        open.MapPost("/login", async (Credentials request, UserManager<CmsUser> users, SignInManager<CmsUser> signIn, HttpContext context) =>
        {
            var user = await users.FindByNameAsync(request.UserName.Trim());
            if (user is null)
            {
                var nobody = new CmsUser();
                users.PasswordHasher.VerifyHashedPassword(nobody, _decoyHash ??= users.PasswordHasher.HashPassword(nobody, Guid.NewGuid().ToString()), request.Password);
            }

            var result = user is null ? SignInResult.Failed : await signIn.PasswordSignInAsync(user, request.Password, isPersistent: true, lockoutOnFailure: true);
            if (!result.Succeeded)
            {
                throw new CmsException(CmsError.Invalid, "That name and password don't match, or the account is locked for a few minutes.");
            }

            Accounts.SetHint(context, true);
            return Results.NoContent();
        }).RequireRateLimiting(SecretLimit);

        open.MapPost("/logout", async (SignInManager<CmsUser> signIn, HttpContext context) =>
        {
            await signIn.SignOutAsync();
            Accounts.SetHint(context, false);
            return Results.NoContent();
        });

        signedIn.MapPost("/password", async (PasswordChange request, UserManager<CmsUser> users, SignInManager<CmsUser> signIn, HttpContext context) =>
        {
            var user = (await users.FindByIdAsync(Id(context.User)))!;
            if (!await users.CheckPasswordAsync(user, request.Current))
            {
                throw new CmsException(CmsError.Invalid, "Your current password doesn't match.", "current");
            }

            Check(await Accounts.SetPasswordAsync(users, user, request.Next));
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.NoContent();
        }).RequireRateLimiting(SecretLimit);

        var admin = signedIn.MapGroup("/users").RequireAuthorization(Accounts.AdminOnly);
        admin.MapGet("", (FileUserStore store) => store.Users.OrderBy(u => u.UserName)
            .Select(u => new { u.Id, u.UserName, u.Role, locked = u.LockoutEnd > DateTimeOffset.UtcNow }));
        admin.MapPost("", async (AccountEdit request, UserManager<CmsUser> users) =>
        {
            var user = new CmsUser { UserName = (request.UserName ?? "").Trim(), Role = Role(request.Role) };
            Check(await users.CreateAsync(user, request.Password ?? ""));
            return Results.Ok(new { user.Id });
        });
        admin.MapPut("/{id}", async (string id, AccountEdit request, UserManager<CmsUser> users) =>
        {
            var user = await users.FindByIdAsync(id) ?? throw new CmsException(CmsError.NotFound, "This account was deleted.");
            if (request.Role is not null && Role(request.Role) != user.Role)
            {
                user.Role = Role(request.Role);
                user.SecurityStamp = Guid.NewGuid().ToString("N");
            }

            Check(string.IsNullOrEmpty(request.Password) ? await users.UpdateAsync(user) : await Accounts.SetPasswordAsync(users, user, request.Password));
            return Results.NoContent();
        });
        admin.MapDelete("/{id}", async (string id, UserManager<CmsUser> users) =>
        {
            var user = await users.FindByIdAsync(id) ?? throw new CmsException(CmsError.NotFound, "This account was already deleted.");
            Check(await users.DeleteAsync(user));
            return Results.NoContent();
        });
    }

    private static string Id(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static string Role(string? role) => role is CmsUser.Admin or CmsUser.Editor
        ? role
        : throw new CmsException(CmsError.Invalid, "Choose Admin or Editor.", "role");

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            var error = result.Errors.First();
            throw new CmsException(CmsError.Invalid, error.Description, error.Code.StartsWith("Password") ? "password" : error.Code.Contains("UserName") ? "userName" : null);
        }
    }
}
