using Bijou.Trades.Core;
using Bijou.Trades.Core.Content;
using Bijou.Trades.Core.Delivery;
using Bijou.Trades.Core.Media;
using Bijou.Trades.Core.Publishing;
using Bijou.Trades.Core.Storage;

namespace Bijou.Trades.Server;

/// <summary>Serves the published site. It only chooses between files that already exist.</summary>
public sealed class PublicSiteMiddleware(RequestDelegate next, OutputStore output, Publisher publisher, CmsPaths paths)
{
    private const string Year = "public, max-age=31536000, immutable";
    private const string Recheck = "public, no-cache";

    /// <summary>Handles a request, passing editor and API addresses on.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var path = request.Path.Value ?? "/";
        if (path == "/_cms" || path.StartsWith("/_cms/"))
        {
            await next(context);
            return;
        }

        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers.ContentSecurityPolicy = "frame-ancestors 'self'";
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            headers.Allow = "GET, HEAD";
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return;
        }

        if (path.StartsWith("/media/"))
        {
            await MediaAsync(context, path[7..]);
            return;
        }

        if (path.Length > 1 && path.EndsWith('/'))
        {
            Redirect(context, path.TrimEnd('/') is { Length: > 0 } trimmed ? trimmed : "/");
            return;
        }

        var html = output.Find(OutputStore.HtmlName(path));
        if (html is not null && path != "/index")
        {
            var config = publisher.State.Config;
            var markdownUrl = Page.MarkdownUrlOf(path);
            headers.Vary = "Accept, Accept-Encoding";
            if (FormatNegotiator.WantsMarkdown(request.Headers.Accept, request.Headers.UserAgent, config.Ai)
                && output.Find(markdownUrl[1..]) is { } markdown)
            {
                headers.Link = Canonical(config, path);
                await SendAsync(context, markdown, Recheck);
                return;
            }

            headers.Link = $"<{markdownUrl}>; rel=\"alternate\"; type=\"text/markdown\", </llms.txt>; rel=\"describedby\"";
            await SendAsync(context, html, Recheck);
            return;
        }

        // Pages are only reachable at their clean address, never as .html.
        if (!path.EndsWith(".html") && output.Find(path[1..]) is { } file)
        {
            headers.Vary = "Accept-Encoding";
            if (path.EndsWith(".md"))
            {
                headers.Link = Canonical(publisher.State.Config, path == "/index.md" ? "/" : path[..^3]);
            }

            await SendAsync(context, file, path.StartsWith("/assets/") && request.Query.ContainsKey("v") ? Year : Recheck);
            return;
        }

        if (Moved(path) is { } target)
        {
            Redirect(context, target);
            return;
        }

        headers.Vary = "Accept-Encoding";
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        if (output.Find("404.html") is { } missing)
        {
            await SendAsync(context, missing, "no-store");
        }
        else
        {
            await context.Response.WriteAsync("Page not found");
        }
    }

    private static string Canonical(SiteConfig config, string path) => $"<{config.BaseUrl}{path}>; rel=\"canonical\"";

    private static void Redirect(HttpContext context, string target)
    {
        // One leading slash only, so a crafted path like //evil.example can't send people to another site.
        var local = target.StartsWith('/') ? "/" + target.TrimStart('/', '\\') : target;
        context.Response.Headers.CacheControl = "public, max-age=300";
        context.Response.Redirect(
            Uri.IsWellFormedUriString(local, UriKind.Absolute) ? local : new PathString(local).ToUriComponent() + context.Request.QueryString, permanent: true);
    }

    private string? Moved(string path)
    {
        var markdown = path.EndsWith(".md");
        var bare = path == "/index.md" || path is "/index" or "/index.html" ? "/" : markdown ? path[..^3] : path.EndsWith(".html") ? path[..^5] : path;
        if (publisher.State.Config.Redirects.GetValueOrDefault(bare) is { Length: > 0 } target)
        {
            return markdown && target.StartsWith('/') ? Page.MarkdownUrlOf(target) : target;
        }

        var lower = bare.ToLowerInvariant();
        return lower != path && output.Find(OutputStore.HtmlName(lower)) is not null
            ? markdown ? Page.MarkdownUrlOf(lower) : lower
            : null;
    }

    private static async Task SendAsync(HttpContext context, OutputFile file, string cacheControl)
    {
        var (bytes, encoding, etag) = file.Choose(context.Request.Headers.AcceptEncoding);
        var response = context.Response;
        response.Headers.CacheControl = cacheControl;
        if (file.ContentType.StartsWith("video/"))
        {
            // Safari only plays video from servers that send it in parts.
            await Results.Bytes(bytes, file.ContentType, enableRangeProcessing: true, entityTag: new(etag)).ExecuteAsync(context);
            return;
        }

        response.Headers.ETag = etag;
        if (response.StatusCode == StatusCodes.Status200OK && context.Request.Headers.IfNoneMatch
                .SelectMany(v => (v ?? "").Split(',', StringSplitOptions.TrimEntries))
                .Any(v => v == etag || v == "W/" + etag || v == "*"))
        {
            response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        response.ContentType = file.ContentType;
        response.ContentLength = bytes.Length;
        if (encoding is not null)
        {
            response.Headers.ContentEncoding = encoding;
        }

        if (!HttpMethods.IsHead(context.Request.Method))
        {
            await response.Body.WriteAsync(bytes, context.RequestAborted);
        }
    }

    private async Task MediaAsync(HttpContext context, string path)
    {
        var type = MediaLibrary.ContentTypes.GetValueOrDefault(Path.GetExtension(path).ToLowerInvariant());
        string? full = null;
        try
        {
            full = type is null ? null : SafePath.Resolve(paths.OutputMedia, path);
        }
        catch (CmsException)
        {
            // Treated as missing, the same as any other wrong address.
        }

        var file = full is null ? null : new FileInfo(full);
        if (file is not { Exists: true })
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.Headers.CacheControl = context.Request.Query.ContainsKey("v") ? Year : Recheck;
        await Results.File(full!, type, lastModified: file.LastWriteTimeUtc, enableRangeProcessing: true,
            entityTag: new($"\"{file.LastWriteTimeUtc.Ticks:x}-{file.Length:x}\"")).ExecuteAsync(context);
    }
}
