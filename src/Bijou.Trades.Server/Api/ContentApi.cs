using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Bijou.Trades.Core;
using Bijou.Trades.Core.Content;
using Bijou.Trades.Core.Media;
using Bijou.Trades.Core.Publishing;
using Bijou.Trades.Core.Storage;

namespace Bijou.Trades.Server.Api;

/// <summary>Pages, content types, settings and media.</summary>
public static partial class ContentApi
{
    /// <summary>A page edit as JSON.</summary>
    public sealed record EditRequest(string? Id, string NewId, Dictionary<string, JsonElement> Fields, string? Body, string? BaseHash)
    {
        /// <summary>Converts to the core form.</summary>
        public PageEdit ToEdit() => new(Id, NewId, Fields.ToDictionary(f => f.Key, f => Yaml.FromJson(f.Value)), Body, BaseHash);
    }

    [GeneratedRegex("^[a-z][a-z0-9_-]{0,40}$")]
    private static partial Regex TypeName();

    [GeneratedRegex("^[a-z][a-zA-Z0-9_]{0,40}$")]
    private static partial Regex FieldName();

    [GeneratedRegex("^(?!(https?|mailto|tel|javascript|data)$)[a-z][a-z0-9-]{0,30}$")]
    private static partial Regex LinkName();

    private static readonly string[] BuiltInFields =
        ["title", "description", "url", "date", "updated", "author", "tags", "image", "type", "draft", "content", "field_list", "front_matter"];

    /// <summary>Adds the endpoints.</summary>
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/pages", (Publisher publisher) => new
        {
            pages = publisher.State.Pages.Values.Select(p => new { p.Id, p.Url, p.Type, p.Title, p.Draft, p.Date, p.Updated }),
            publisher.State.Problems
        });
        api.MapGet("/page", (string? id, string? url, Publisher publisher) =>
        {
            var page = id is not null ? publisher.State.Pages.GetValueOrDefault(id) : AtUrl(publisher.State, url ?? "/");
            return page is null ? throw new CmsException(CmsError.NotFound, "There is no page here yet.") : Results.Ok(Detail(page));
        });
        api.MapPost("/page", async (EditRequest request, Publisher publisher) => Detail(await publisher.SaveAsync(request.ToEdit())));
        api.MapDelete("/page", async (string id, string hash, Publisher publisher) =>
        {
            await publisher.DeleteAsync(id, hash);
            return Results.NoContent();
        });
        api.MapPost("/preview", async (EditRequest request, Publisher publisher) =>
            Results.Content(await publisher.PreviewAsync(request.ToEdit()), "text/plain; charset=utf-8"));
        api.MapGet("/events", (Publisher publisher, HttpContext context, IHostApplicationLifetime life) =>
        {
            // Open editors would otherwise hold up a restart until the shutdown timeout.
            var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, life.ApplicationStopping);
            context.Response.RegisterForDispose(stop);
            return TypedResults.ServerSentEvents(EventsAsync(publisher, stop.Token));
        });

        api.MapGet("/types", (Publisher publisher) => publisher.State.Types.Values);
        var admin = api.MapGroup("").RequireAuthorization(Accounts.AdminOnly);
        admin.MapPut("/types/{name}", async (string name, ContentType type, Publisher publisher, CmsPaths paths) =>
        {
            Check(name, type);
            await publisher.ChangeAsync(_ => AtomicFile.Write(SafePath.Resolve(paths.Types, name + ".yml"), Yaml.Write(type)));
            return Results.NoContent();
        });
        admin.MapDelete("/types/{name}", async (string name, Publisher publisher, CmsPaths paths) =>
        {
            await publisher.ChangeAsync(state =>
            {
                var used = state.Pages.Values.Count(p => p.Type == name);
                if (used > 0)
                {
                    throw new CmsException(CmsError.Conflict, $"{used} {(used == 1 ? "page uses" : "pages use")} this type. Change or delete them first.");
                }

                File.Delete(SafePath.Resolve(paths.Types, name + ".yml"));
            });
            return Results.NoContent();
        });

        admin.MapGet("/settings", (Publisher publisher) => publisher.State.Config);
        admin.MapPut("/settings", async (SiteConfig config, Publisher publisher) =>
        {
            Check(config);
            await publisher.ChangeAsync(_ => publisher.PatchConfig(new Dictionary<string, object?>
            {
                ["name"] = config.Name,
                ["description"] = config.Description,
                ["baseUrl"] = config.BaseUrl.TrimEnd('/'),
                ["language"] = config.Language,
                ["menu"] = config.Menu.Select(m => (object?)new Dictionary<string, object?> { ["label"] = m.Label, ["url"] = m.Url }).ToList(),
                ["ai"] = new Dictionary<string, object?>
                {
                    ["serveMarkdownToBots"] = config.Ai.ServeMarkdownToBots,
                    ["bots"] = config.Ai.Bots.Cast<object?>().ToList(),
                    ["blocked"] = config.Ai.Blocked.Cast<object?>().ToList()
                },
                ["redirects"] = config.Redirects.ToDictionary(r => r.Key, r => (object?)r.Value),
                ["links"] = config.Links.ToDictionary(l => l.Key, l => (object?)l.Value)
            }));
            return Results.NoContent();
        });

        api.MapGet("/media", (Publisher publisher) => publisher.State.Media.Values.OrderByDescending(m => m.Path, StringComparer.Ordinal).Select(Detail));
        api.MapPost("/media", async (string name, HttpRequest request, Publisher publisher, MediaLibrary media) =>
        {
            // Read with a limit rather than trusting the declared length.
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            for (int read; (read = await request.Body.ReadAsync(chunk)) > 0;)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MediaLibrary.MaxBytes)
                {
                    throw new CmsException(CmsError.Invalid, "Files can be up to 25 MB.");
                }
            }

            var path = "";
            await publisher.ChangeAsync(_ => path = media.Store(buffer.ToArray(), name));
            var item = publisher.State.Media[path];
            media.Prepare(item);
            return Detail(item);
        });
        api.MapPut("/media", async (string path, MediaDetails details, Publisher publisher, CmsPaths paths) =>
        {
            await publisher.ChangeAsync(state =>
            {
                Find(state, path);
                var file = SafePath.Resolve(paths.Media, path) + ".yml";
                var current = File.Exists(file) ? File.ReadAllText(file).Replace("\r\n", "\n") : "";
                AtomicFile.Write(file, Yaml.Patch(current, new Dictionary<string, object?>
                {
                    ["alt"] = Text(details.Alt),
                    ["caption"] = Text(details.Caption),
                    ["description"] = Text(details.Description),
                    ["decorative"] = details.Decorative ? true : null
                }));
            });
            return Detail(publisher.State.Media[path]);
        });
        api.MapGet("/media/usage", (string path, Publisher publisher) => Usage(publisher.State, path));
        api.MapDelete("/media", async (string path, bool? force, Publisher publisher, CmsPaths paths) =>
        {
            await publisher.ChangeAsync(state =>
            {
                Find(state, path);
                if (force != true && Usage(state, path).Any())
                {
                    throw new CmsException(CmsError.Conflict, "This file is used on a page.");
                }

                var file = SafePath.Resolve(paths.Media, path);
                File.Delete(file);
                File.Delete(file + ".yml");
            });
            return Results.NoContent();
        });
    }

    [GeneratedRegex("^(.*)/page/[0-9]+$")]
    private static partial Regex NumberedPage();

    // Page 2 of a long list is made from the same file as page 1.
    private static Page? AtUrl(SiteState state, string url) =>
        state.AtUrl(url) ?? (NumberedPage().Match(url) is { Success: true } match
            && state.AtUrl(match.Groups[1].Value is { Length: > 0 } list ? list : "/") is { } page
            && page.Text("collection").Length > 0 ? page : null);

    private static object Detail(Page page) => new { page.Id, page.Url, page.MarkdownUrl, page.Type, page.Fields, page.Body, page.Hash, page.Draft };

    private static object Detail(MediaItem item) => new
    {
        item.Path, item.Url, item.VersionedUrl, item.Size, item.Width, item.Height,
        thumbnail = item.Resizable ? item.VariantUrl(item.VariantWidths.First()) : item.Width > 0 ? item.VersionedUrl : null,
        item.Details.Alt, item.Details.Caption, item.Details.Description, item.Details.Decorative
    };

    private static object? Text(string text) => text.Trim() is { Length: > 0 } trimmed ? trimmed : null;

    private static MediaItem Find(SiteState state, string path) =>
        state.Media.GetValueOrDefault(path) ?? throw new CmsException(CmsError.NotFound, "This file was deleted.");

    private static IEnumerable<object> Usage(SiteState state, string path) => state.Pages.Values
        .Where(p => $"{p.FrontMatter}\n{p.Body}".Contains("/media/" + path, StringComparison.Ordinal))
        .Select(p => new { p.Id, p.Title, p.Url });

    private static void Check(string name, ContentType type)
    {
        if (!TypeName().IsMatch(name))
        {
            throw new CmsException(CmsError.Invalid, "Type names use lowercase letters, numbers and dashes, and start with a letter.", "name");
        }

        type.Folder = type.Folder.Trim('/');
        if (type.Folder.Length > 0 && !SafePath.IsPageId(type.Folder))
        {
            throw new CmsException(CmsError.Invalid, "The folder uses lowercase letters, numbers and dashes, and can't be _cms, media or assets.", "folder");
        }

        CheckFields(type.Fields, 0);
    }

    private static void CheckFields(List<FieldDefinition> fields, int depth)
    {
        foreach (var field in fields)
        {
            if (!FieldName().IsMatch(field.Name) || (depth == 0 && BuiltInFields.Contains(field.Name)))
            {
                throw new CmsException(CmsError.Invalid, $"'{field.Name}' can't be used as a field name. Use letters and numbers, starting with a lowercase letter, and avoid built-in names such as title.", "fields");
            }

            if (!FieldDefinition.Kinds.Contains(field.Kind) || (field.Kind == "group" && depth > 0))
            {
                throw new CmsException(CmsError.Invalid, $"'{field.Label}' has a kind that can't be used here.", "fields");
            }

            CheckFields(field.Fields, depth + 1);
        }

        if (fields.GroupBy(f => f.Name).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new CmsException(CmsError.Invalid, $"Two fields are called '{twice.Key}'.", "fields");
        }
    }

    private static void Check(SiteConfig config)
    {
        if (config.Name.Trim().Length == 0)
        {
            throw new CmsException(CmsError.Invalid, "Add a site name.", "name");
        }

        if (!Uri.TryCreate(config.BaseUrl, UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https") || address.AbsolutePath != "/")
        {
            throw new CmsException(CmsError.Invalid, "Enter the full address, such as https://example.com.", "baseUrl");
        }

        if (config.Redirects.Any(r => !r.Key.StartsWith('/') || r.Key == r.Value || r.Value.Length == 0))
        {
            throw new CmsException(CmsError.Invalid, "Each redirect needs an old path starting with / and a different new address.", "redirects");
        }

        if (config.Links.Any(l => !LinkName().IsMatch(l.Key)
            || !Uri.TryCreate(l.Value, UriKind.Absolute, out var target) || target.Scheme is not ("http" or "https" or "mailto")))
        {
            throw new CmsException(CmsError.Invalid, "Each address needs a short name in lowercase letters, such as shop, and a full address, such as https://shop.example.com or mailto:hello@example.com.", "links");
        }
    }

    private static async Task<bool> WaitAsync(ChannelReader<SiteChanged> reader, CancellationToken stop)
    {
        try
        {
            return await reader.WaitToReadAsync(stop);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static async IAsyncEnumerable<SiteChanged> EventsAsync(
        Publisher publisher, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken stop)
    {
        var channel = Channel.CreateBounded<SiteChanged>(new BoundedChannelOptions(50) { FullMode = BoundedChannelFullMode.DropOldest });
        void Send(SiteChanged change) => channel.Writer.TryWrite(change);
        publisher.Changed += Send;
        try
        {
            yield return new SiteChanged("hello", []);
            while (await WaitAsync(channel.Reader, stop))
            {
                while (channel.Reader.TryRead(out var change))
                {
                    yield return change;
                }
            }
        }
        finally
        {
            publisher.Changed -= Send;
        }
    }
}
