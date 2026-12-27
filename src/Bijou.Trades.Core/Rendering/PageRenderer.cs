using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bijou.Trades.Core.Content;
using Fluid;
using Fluid.Values;

namespace Bijou.Trades.Core.Rendering;

/// <summary>Produces the HTML and Markdown versions of pages from one site state.</summary>
public sealed partial class PageRenderer
{
    /// <summary>
    /// Opens the editor for people who are signed in. It is the same for everyone, so pages stay cacheable. The cookie
    /// it reads is only a hint; the server checks the real session.
    /// </summary>
    public const string BootScript =
        """<script>(function(){try{if(self!==top||!/(^|; )cms=1/.test(document.cookie))return;var e="/_cms/edit"+location.pathname;if(!sessionStorage.cmsVisitor)return location.replace(e+"?auto");addEventListener("DOMContentLoaded",function(){var a=document.createElement("a");a.href=e;a.textContent="Edit";a.id="cms-edit";a.style.cssText="position:fixed;left:1rem;bottom:1rem;z-index:2147483647;padding:.6rem 1rem;border-radius:.4rem;background:#111;color:#fff;font:600 14px system-ui;text-decoration:none";a.onclick=function(){sessionStorage.removeItem("cmsVisitor")};document.body.append(a)})}catch(_){}})()</script>""";

    private static readonly string[] CommonFields =
        ["title", "description", "image", "date", "updated", "author", "tags", "type", "draft"];

    private readonly SiteState _state;
    private readonly MarkdownRenderer _markdown;
    private readonly Lazy<FluidValue> _htmlCollections;
    private readonly Lazy<FluidValue> _markdownCollections;

    /// <summary>Creates a renderer for a state.</summary>
    public PageRenderer(SiteState state)
    {
        _state = state;
        _markdown = new MarkdownRenderer(state);
        _htmlCollections = new(() => Collections(false));
        _markdownCollections = new(() => Collections(true));
    }

    [GeneratedRegex(@"[ \t]+\n")]
    private static partial Regex TrailingSpace();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ManyBlankLines();

    /// <summary>How many numbered pages a page publishes. More than one only for long lists.</summary>
    public int PageCount(Page page)
    {
        var (items, size) = ListOf(page);
        return items is null ? 1 : Math.Max(1, (int)Math.Ceiling(items.Count / (double)size));
    }

    /// <summary>Public path of one numbered page.</summary>
    public static string NumberedUrl(string url, int number) => number <= 1 ? url : $"{(url == "/" ? "" : url)}/page/{number}";

    /// <summary>Renders the full HTML document.</summary>
    public async Task<string> HtmlAsync(Page page, int number = 1, bool preview = false)
    {
        var body = new Raw(_markdown.ToHtml(page.Body, preview));
        var context = Context(page, number, body, markdown: false);
        if (preview)
        {
            context.AmbientValues["preview"] = true;
        }

        var content = await _state.Theme.For(page.Type, "html").RenderAsync(context, HtmlEncoder.Default);
        Set(context, "content", new Raw(content));
        Set(context, "head", new Raw(Head(page, number, preview)));
        return await _state.Theme.Layout.RenderAsync(context, HtmlEncoder.Default);
    }

    /// <summary>Renders the public Markdown document.</summary>
    public async Task<string> MarkdownAsync(Page page, int number = 1)
    {
        // Templates leave stray blank lines. Bodies are swapped in after tidying so code blocks keep theirs.
        var held = new List<string>();
        Raw Hold(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return new Raw("");
            }

            held.Add(text);
            return new Raw($"\u0001{held.Count - 1}\u0002");
        }

        var context = Context(page, number, Hold(_markdown.ToPublicMarkdown(page.Body)), markdown: true, Hold);
        var text = await _state.Theme.For(page.Type, "md").RenderAsync(context, MarkdownText.Encoder.Instance);
        text = ManyBlankLines().Replace(TrailingSpace().Replace(text, "\n"), "\n\n").Trim() + "\n";
        for (var i = 0; i < held.Count; i++)
        {
            text = text.Replace($"\u0001{i}\u0002", held[i]);
        }

        return text.TrimEnd() + "\n";
    }

    private TemplateContext Context(Page page, int number, Raw body, bool markdown, Func<string, Raw>? hold = null)
    {
        var context = new TemplateContext(_state.Theme.Options);
        var model = Summary(page, markdown);
        var type = _state.TypeOf(page);
        foreach (var (key, value) in Fields(type.Fields, page.Fields, markdown, hold))
        {
            model.TryAdd(key, value);
        }

        model["type"] = page.Type;
        model["content"] = body;
        model["field_list"] = FieldList(type.Fields, page.Fields, markdown, hold);
        if (markdown)
        {
            model["front_matter"] = new Raw(FrontMatter(page, number));
        }

        context.AmbientValues[Theme.LinkKey] = (Func<string, FluidValue>)(url => LinkValue(url, markdown));
        Set(context, "page", model);
        Set(context, "site", new Dictionary<string, object?>
        {
            ["name"] = _state.Config.Name,
            ["description"] = _state.Config.Description,
            ["url"] = _state.Config.BaseUrl,
            ["language"] = _state.Config.Language,
            ["menu"] = _state.Config.Menu.Select(m => (object?)new Dictionary<string, object?>
            {
                ["label"] = m.Label,
                ["url"] = _markdown.Link(m.Url),
                ["current"] = m.Url == page.Url || (m.Url != "/" && page.Url.StartsWith(m.Url + "/"))
            }).ToList(),
            ["links"] = _state.Config.Links.ToDictionary(l => l.Key, l => (object?)MarkdownRenderer.SafeUrl(l.Value))
        });
        context.SetValue("collections", (markdown ? _markdownCollections : _htmlCollections).Value);

        if (ListOf(page) is { Items: { } items, Size: var size })
        {
            object Link(int n)
            {
                var url = NumberedUrl(page.Url, n);
                return markdown ? new Raw(_state.Config.BaseUrl + Page.MarkdownUrlOf(url)) : url;
            }

            var total = PageCount(page);
            Set(context, "paginator", new Dictionary<string, object?>
            {
                ["items"] = items.Skip((number - 1) * size).Take(size).Select(p => (object?)Summary(p, markdown)).ToList(),
                ["page"] = number,
                ["pages"] = total,
                ["total"] = items.Count,
                ["previous_url"] = number > 1 ? Link(number - 1) : null,
                ["next_url"] = number < total ? Link(number + 1) : null
            });
        }

        return context;
    }

    // Markdown links leave the site, so they are absolute, and brackets or spaces would end them early.
    private FluidValue LinkValue(string url, bool markdown)
    {
        var target = _markdown.Link(url)!;
        return markdown
            ? StringValue.Create(string.Concat(_markdown.Absolute(target).Select(c => c is '(' or ')' or '<' or '>' or <= ' ' ? Uri.HexEscape(c) : $"{c}")), false)
            : StringValue.Create(target);
    }

    private void Set(TemplateContext context, string name, object value) =>
        context.SetValue(name, FluidValue.Create(value, _state.Theme.Options));

    private (List<Page>? Items, int Size) ListOf(Page page)
    {
        var type = page.Text("collection");
        if (type.Length == 0)
        {
            return (null, 1);
        }

        var tag = page.Text("tag");
        var items = _state.Collection(type).Where(p => p.Id != page.Id && (tag.Length == 0 || p.Tags.Contains(tag))).ToList();
        var size = page.Fields.GetValueOrDefault("paginate") is long and > 0 and <= 1000 and var n ? (int)n : 1000;
        return (items, size);
    }

    private FluidValue Collections(bool markdown) => FluidValue.Create(
        _state.Types.Keys.ToDictionary(t => t, t => (object?)_state.Collection(t).Select(p => (object?)Summary(p, markdown)).ToList()),
        _state.Theme.Options);

    private Dictionary<string, object?> Summary(Page page, bool markdown) => new()
    {
        ["title"] = page.Title,
        ["description"] = page.Description,
        ["url"] = markdown ? new Raw(_state.Config.BaseUrl + page.MarkdownUrl) : page.Url,
        ["date"] = page.Date,
        ["updated"] = page.Updated,
        ["author"] = page.Text("author"),
        ["tags"] = page.Tags.Select(t => (object?)t).ToList(),
        ["image"] = ImageModel(page.Text("image"), markdown)
    };

    private Dictionary<string, object?> Fields(
        List<FieldDefinition> definitions, IReadOnlyDictionary<string, object?> values, bool markdown, Func<string, Raw>? hold) =>
        definitions.Where(d => !markdown || d.Ai).DistinctBy(d => d.Name)
            .ToDictionary(d => d.Name, d => Value(d, values.GetValueOrDefault(d.Name), markdown, hold));

    private List<object?> FieldList(
        List<FieldDefinition> definitions, IReadOnlyDictionary<string, object?> values, bool markdown, Func<string, Raw>? hold) =>
        [.. definitions.Where(d => (!markdown || d.Ai) && !CommonFields.Contains(d.Name))
            .Select(d => (Definition: d, Value: Value(d, values.GetValueOrDefault(d.Name), markdown, hold)))
            .Where(f => f.Value is not null and not "" and not List<object?> { Count: 0 })
            .Select(f => (object?)new Dictionary<string, object?>
            {
                ["name"] = f.Definition.Name,
                ["label"] = f.Definition.Label.Length > 0 ? f.Definition.Label : f.Definition.Name,
                ["kind"] = f.Definition.Kind,
                // Shown as typed, so 9.50 doesn't become 9.5. Templates that calculate use the field itself.
                ["value"] = f.Definition.Kind == "number" ? Page.AsText(f.Value) : f.Value
            })];

    private object? Value(FieldDefinition field, object? value, bool markdown, Func<string, Raw>? hold)
    {
        switch (field.Kind)
        {
            case "markdown":
                var text = Page.AsText(value);
                return text.Length == 0 ? null : markdown ? hold!(_markdown.ToPublicMarkdown(text)) : new Raw(_markdown.ToHtml(text));
            case "image":
                return ImageModel(Page.AsText(value), markdown);
            case "reference":
                return _state.Pages.GetValueOrDefault(Page.AsText(value)) is { Draft: false } target ? Summary(target, markdown) : null;
            case "toggle":
                return value is true;
            case "number":
                return value is long or decimal ? value : null;
            case "tags":
                return value is List<object?> list ? list.Select(v => (object?)Page.AsText(v)).ToList() : null;
            case "group":
                return value is not List<object?> entries ? null : entries.OfType<Dictionary<string, object?>>().Select(e =>
                {
                    var model = Fields(field.Fields, e, markdown, hold);
                    model["field_list"] = FieldList(field.Fields, e, markdown, hold);
                    return (object?)model;
                }).ToList();
            default:
                return Page.AsText(value);
        }
    }

    private Dictionary<string, object?>? ImageModel(string url, bool markdown)
    {
        if (MarkdownRenderer.Media(_state, url) is { } item)
        {
            var details = item.Details;
            var absolute = _state.Config.BaseUrl + item.Url;
            var alt = ImageHtml.AltFor(item, null);
            var lines = new[]
            {
                $"![{MarkdownText.Escape(alt)}]({absolute})",
                details.Caption.Length > 0 ? $"*{MarkdownText.Escape(details.Caption)}*" : "",
                details.Description.Length > 0 ? $"Image description: {MarkdownText.Escape(details.Description)}" : ""
            };
            return new()
            {
                ["url"] = markdown ? new Raw(absolute) : item.VersionedUrl,
                ["alt"] = alt,
                ["caption"] = details.Caption,
                ["description"] = details.Description,
                ["width"] = item.Width,
                ["height"] = item.Height,
                ["srcset"] = markdown ? null : ImageHtml.SrcSet(item),
                ["img"] = markdown ? null : new Raw(ImageHtml.Img(item)),
                ["figure"] = markdown ? null : new Raw(ImageHtml.Figure(item, eager: true)),
                ["markdown"] = markdown ? new Raw(string.Join("\n\n", lines.Where(l => l.Length > 0))) : null
            };
        }

        if (!url.StartsWith("https://") && !url.StartsWith("http://"))
        {
            return null;
        }

        var html = new Raw($"<img src=\"{WebUtility.HtmlEncode(url)}\" alt=\"\" loading=\"lazy\">");
        return new()
        {
            ["url"] = url, ["alt"] = "", ["caption"] = "", ["description"] = "",
            ["img"] = html, ["figure"] = html, ["markdown"] = new Raw($"![]({url})")
        };
    }

    private string FrontMatter(Page page, int number)
    {
        var image = MarkdownRenderer.Media(_state, page.Text("image"));
        var values = new Dictionary<string, object?>
        {
            ["title"] = page.Title,
            ["description"] = page.Description,
            ["url"] = _state.Config.BaseUrl + NumberedUrl(page.Url, number),
            ["type"] = page.Type,
            ["language"] = _state.Config.Language,
            ["author"] = page.Text("author"),
            ["published"] = page.Date,
            ["updated"] = page.Updated,
            ["tags"] = page.Tags.ToList(),
            ["image"] = image is null ? null : _state.Config.BaseUrl + image.Url
        };
        return $"---\n{Yaml.Write(values.Where(v => v.Value is not null and not "" and not List<string> { Count: 0 }).ToDictionary())}---\n";
    }

    private string Head(Page page, int number, bool preview)
    {
        static string E(string text) => WebUtility.HtmlEncode(text);
        var config = _state.Config;
        var url = NumberedUrl(page.Url, number);
        var canonical = config.BaseUrl + url;
        var type = _state.TypeOf(page);
        var title = page.Url == "/" ? config.Name == page.Title ? page.Title : $"{config.Name} – {page.Title}" : $"{page.Title} – {config.Name}";
        title = number > 1 ? $"{title} (page {number})" : title;
        var image = MarkdownRenderer.Media(_state, page.Text("image"));

        var head = new StringBuilder("<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
        head.Append($"<title>{E(title)}</title>\n");
        void Meta(string attribute, string name, string value)
        {
            if (value.Length > 0)
            {
                head.Append($"<meta {attribute}=\"{name}\" content=\"{E(value)}\">\n");
            }
        }

        Meta("name", "description", page.Description);
        head.Append($"<link rel=\"canonical\" href=\"{E(canonical)}\">\n");
        head.Append($"<link rel=\"alternate\" type=\"text/markdown\" href=\"{E(Page.MarkdownUrlOf(url))}\">\n");
        Meta("property", "og:title", page.Title);
        Meta("property", "og:description", page.Description);
        Meta("property", "og:url", canonical);
        Meta("property", "og:site_name", config.Name);
        Meta("property", "og:type", type.Schema.EndsWith("Article") || type.Schema == "BlogPosting" ? "article" : "website");
        if (image is not null)
        {
            Meta("property", "og:image", config.BaseUrl + image.Url);
            Meta("property", "og:image:alt", image.Details.Alt);
            Meta("name", "twitter:card", "summary_large_image");
        }

        var data = new Dictionary<string, object?>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = type.Schema,
            ["headline"] = page.Title,
            ["description"] = page.Description,
            ["url"] = canonical,
            ["inLanguage"] = config.Language,
            ["datePublished"] = page.Date,
            ["dateModified"] = page.Updated,
            ["keywords"] = string.Join(", ", page.Tags),
            ["image"] = image is null ? null : config.BaseUrl + image.Url,
            ["author"] = page.Text("author") is { Length: > 0 } author
                ? new Dictionary<string, object?> { ["@type"] = "Person", ["name"] = author }
                : null,
            ["publisher"] = new Dictionary<string, object?> { ["@type"] = "Organization", ["name"] = config.Name, ["url"] = config.BaseUrl }
        };
        // The default JSON encoder writes < as \u003C, so content can't close the script tag.
        var json = JsonSerializer.Serialize(data.Where(d => d.Value is not null and not "").ToDictionary());
        head.Append($"<script type=\"application/ld+json\">{json}</script>\n");
        return preview ? head.ToString() : head.Append(BootScript).Append('\n').ToString();
    }
}
