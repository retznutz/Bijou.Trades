using System.Threading.RateLimiting;
using Bijou.Trades.Core;
using Bijou.Trades.Core.Media;
using Bijou.Trades.Core.Publishing;
using Bijou.Trades.Core.Storage;
using Bijou.Trades.Server;
using Bijou.Trades.Server.Api;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.Configuration.GetSection("Cms");
var root = Path.GetFullPath(settings["Root"] is { Length: > 0 } configured ? configured : "site-root", builder.Environment.ContentRootPath);
var paths = new CmsPaths(
    settings["Site"] ?? Path.Combine(root, "site"),
    settings["Data"] ?? Path.Combine(root, "data"),
    settings["Output"] ?? Path.Combine(root, "output"));
var development = builder.Environment.IsDevelopment();

builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);
builder.Services.AddSingleton(paths);
builder.Services.AddSingleton<MediaLibrary>();
builder.Services.AddSingleton<OutputStore>();
builder.Services.AddSingleton(s => new Publisher(
    paths, s.GetRequiredService<MediaLibrary>(), s.GetRequiredService<OutputStore>(),
    s.GetRequiredService<ILogger<Publisher>>(), settings["BaseUrl"]));
builder.Services.AddAccounts(paths, development);
builder.Services.AddResponseCompression(o =>
{
    // Only the editor's own scripts and styles. Published pages are already compressed on disk.
    o.EnableForHttps = true;
    o.MimeTypes = ["text/javascript", "text/css"];
});
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(SessionApi.SecretLimit, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "", _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
if (args is ["reset-password", var account])
{
    return await Accounts.ResetPasswordAsync(app.Services, account);
}

StarterSite.CopyIfEmpty(paths, Path.Combine(AppContext.BaseDirectory, "starter"));
await app.Services.GetRequiredService<Publisher>().StartAsync();
if (app.Services.GetRequiredService<SetupCode>() is { Needed: true } setup)
{
    app.Logger.LogWarning("No accounts yet. Open /_cms/setup and enter this code: {Code}", setup.Value);
}

if (!development)
{
    if (Uri.TryCreate(app.Services.GetRequiredService<Publisher>().State.Config.BaseUrl, UriKind.Absolute, out var address) && address.IsLoopback)
    {
        app.Logger.LogWarning("The public address is {Address}, so sitemaps, canonical links and Markdown links point at this machine. Set it in Settings or with Cms__BaseUrl.", address);
    }

    app.UseHsts();
}

app.UseMiddleware<PublicSiteMiddleware>();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // Refusals such as a wrong password are part of normal use and would bury real errors in the log.
    SuppressDiagnosticsCallback = c => c.Exception is CmsException or BadHttpRequestException,
    ExceptionHandler = async context =>
    {
        var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        var (status, message, field) = error switch
        {
            CmsException e => (e.Error switch { CmsError.NotFound => 404, CmsError.Conflict => 409, _ => 400 }, e.Message, e.Field),
            BadHttpRequestException e => (e.StatusCode, "The request could not be read.", null),
            _ => (500, "Something went wrong on the server. The details are in its log.", null)
        };
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new { message, field });
    }
});
app.Use((context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "same-origin";
    // The preview shows the site's own theme, which may load fonts, styles and images from elsewhere.
    headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline' https:; "
        + "font-src 'self' https: data:; img-src * data: blob:; media-src *; frame-src 'self' https:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    return next();
});
app.UseResponseCompression();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl =
        c.Context.Request.Path.StartsWithSegments("/_cms/_nuxt") ? "public, max-age=31536000, immutable" : "no-cache"
});
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

var api = app.MapGroup("/_cms/api").AddEndpointFilter(async (context, next) =>
{
    if (!development && !context.HttpContext.Request.IsHttps)
    {
        return Results.Json(new { message = "The editor only works over HTTPS. If the site is behind a proxy that handles HTTPS, start it with ASPNETCORE_FORWARDEDHEADERS_ENABLED=true." }, statusCode: 400);
    }

    if (!HttpMethods.IsGet(context.HttpContext.Request.Method))
    {
        try
        {
            await context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.Json(new { message = "Your session has moved on. Reload the page and try again.", field = "csrf" }, statusCode: 400);
        }
    }

    return await next(context);
});
var signedIn = api.MapGroup("").RequireAuthorization();
SessionApi.Map(api, signedIn);
ContentApi.Map(signedIn);
api.MapFallback(() => Results.NotFound(new { message = "Unknown address." }));
app.MapFallbackToFile("/_cms/{**path:nonfile}", "_cms/index.html", new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache"
});

await app.RunAsync();
return 0;

/// <summary>Entry point, visible to the tests.</summary>
public partial class Program;
