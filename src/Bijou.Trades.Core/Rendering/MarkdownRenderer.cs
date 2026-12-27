using System.Text;
using Bijou.Trades.Core.Content;
using Markdig;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Renderers.Html.Inlines;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bijou.Trades.Core.Rendering;

/// <summary>Turns page bodies into HTML, and into Markdown that stands on its own outside the site.</summary>
public sealed class MarkdownRenderer(SiteState state)
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseTaskLists()
        .UseAutoLinks()
        .UseFootnotes()
        .UseEmphasisExtras(Markdig.Extensions.EmphasisExtras.EmphasisExtraOptions.Strikethrough)
        .UseAutoIdentifiers(Markdig.Extensions.AutoIdentifiers.AutoIdentifierOptions.GitHub)
        .UsePreciseSourceLocation()
        .DisableHtml()
        .Build();

    /// <summary>Renders HTML. With line markers, the editor can tell which source line an element came from.</summary>
    public string ToHtml(string markdown, bool lineMarkers = false)
    {
        var document = Markdig.Markdown.Parse(markdown, Pipeline);
        foreach (var link in document.Descendants<LinkInline>())
        {
            if (!link.IsImage)
            {
                link.Url = Link(link.Url);
            }
        }

        foreach (var link in document.Descendants<AutolinkInline>())
        {
            link.Url = link.IsEmail ? link.Url : Link(link.Url)!;
        }

        if (lineMarkers)
        {
            foreach (var block in document)
            {
                block.GetAttributes().AddProperty("data-cms-line", (block.Line + 1).ToString());
            }
        }

        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        renderer.ObjectRenderers.ReplaceOrAdd<ParagraphRenderer>(new FigureRenderer(state));
        renderer.ObjectRenderers.ReplaceOrAdd<LinkInlineRenderer>(new ImageRenderer(state));
        renderer.Render(document);
        return writer.ToString();
    }

    /// <summary>
    /// Keeps the author's text and changes only what would break elsewhere: links become absolute, and images gain the
    /// alt text, caption and description from the media library.
    /// </summary>
    public string ToPublicMarkdown(string markdown)
    {
        var document = Markdig.Markdown.Parse(markdown, Pipeline);
        var edits = new List<(int Start, int Length, string Text)>();

        void ReplaceUrl(SourceSpan span, string? url)
        {
            if (!span.IsEmpty && url is not null)
            {
                var absolute = Absolute(Link(url)!);
                if (absolute != url)
                {
                    edits.Add((span.Start, span.Length, absolute));
                }
            }
        }

        foreach (var definition in document.Descendants<LinkReferenceDefinition>())
        {
            ReplaceUrl(definition.UrlSpan, definition.Url);
        }

        foreach (var link in document.Descendants<LinkInline>().Where(l => l.Reference is null && !l.IsAutoLink))
        {
            ReplaceUrl(link.UrlSpan, link.Url);
        }

        foreach (var link in document.Descendants<AutolinkInline>().Where(l => !l.IsEmail && Link(l.Url) != l.Url))
        {
            var target = Link(link.Url)!;
            edits.Add((link.Span.Start, link.Span.Length, target == "#" ? MarkdownText.Escape(link.Url) : $"<{target}>"));
        }

        foreach (var image in document.Descendants<LinkInline>().Where(l => l.IsImage))
        {
            if (Media(state, image.Url) is not { } item)
            {
                continue;
            }

            var own = TextOf(image);
            var alt = ImageHtml.AltFor(item, own);
            if (alt != own && image.Reference is null)
            {
                // The span between "![" and "](" holds the alt text, even when it is empty.
                var labelEnd = image.FirstChild is null ? image.Span.Start + 2 : image.LastChild!.Span.End + 1;
                edits.Add((image.Span.Start + 2, labelEnd - image.Span.Start - 2, MarkdownText.Escape(alt)));
            }

            var extra = string.Join("\n\n", new[]
            {
                string.IsNullOrEmpty(image.Title) && item.Details.Caption.Length > 0 && IsAlone(image) ? $"*{MarkdownText.Escape(item.Details.Caption)}*" : "",
                item.Details.Description.Length > 0 && IsAlone(image) ? $"Image description: {MarkdownText.Escape(item.Details.Description)}" : ""
            }.Where(t => t.Length > 0));
            if (extra.Length > 0)
            {
                edits.Add((image.Span.End + 1, 0, "\n\n" + extra));
            }
        }

        var result = new StringBuilder(markdown);
        foreach (var (start, length, text) in edits.OrderByDescending(e => e.Start))
        {
            result.Remove(start, length).Insert(start, text);
        }

        return result.ToString().Trim('\n');
    }

    /// <summary>Makes a site path absolute and leaves other addresses alone.</summary>
    public string Absolute(string url) => url.StartsWith('/') && !url.StartsWith("//") ? state.Config.BaseUrl + url : url;

    /// <summary>Fills in a named address from Settings and makes the result safe to link to.</summary>
    public string? Link(string? url) => url is null ? null : SafeUrl(state.Config.Expand(url));

    /// <summary>Replaces script and data addresses with a dead link.</summary>
    public static string? SafeUrl(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return url;
        }

        // Browsers ignore control characters and spaces inside a scheme, so they are ignored here too.
        var compact = string.Concat(url.Where(c => c > ' ' && !char.IsControl(c)));
        var colon = compact.IndexOf(':');
        var end = compact.IndexOfAny(['/', '?', '#']);
        if (colon < 0 || (end >= 0 && end < colon))
        {
            return url;
        }

        return compact[..colon].ToLowerInvariant() is "http" or "https" or "mailto" or "tel" ? url : "#";
    }

    /// <summary>Finds the library item an address points to.</summary>
    public static Media.MediaItem? Media(SiteState state, string? url) =>
        url is not null && url.StartsWith("/media/") ? state.Media.GetValueOrDefault(Uri.UnescapeDataString(url[7..].Split('?')[0])) : null;

    private static bool IsAlone(LinkInline image) =>
        image.Parent is { ParentBlock: ParagraphBlock } parent && parent.FirstChild == image && parent.LastChild == image;

    private static string TextOf(ContainerInline inline)
    {
        var text = new StringBuilder();
        foreach (var child in inline.Descendants<Inline>())
        {
            text.Append(child switch
            {
                LiteralInline literal => literal.Content.ToString(),
                CodeInline code => code.Content,
                HtmlEntityInline entity => entity.Transcoded.ToString(),
                _ => ""
            });
        }

        return text.ToString();
    }

    private sealed class FigureRenderer(SiteState state) : HtmlObjectRenderer<ParagraphBlock>
    {
        private readonly ParagraphRenderer _normal = new();

        protected override void Write(HtmlRenderer renderer, ParagraphBlock block)
        {
            if (block.Inline?.FirstChild is LinkInline { IsImage: true } image && IsAlone(image) && Media(state, image.Url) is { Width: > 0 } item)
            {
                var line = block.TryGetAttributes()?.Properties?.FirstOrDefault(p => p.Key == "data-cms-line").Value;
                renderer.WriteLine(ImageHtml.Figure(item, TextOf(image), image.Title, attributes: line is null ? "" : $" data-cms-line=\"{line}\""));
                return;
            }

            _normal.Write(renderer, block);
        }
    }

    private sealed class ImageRenderer(SiteState state) : LinkInlineRenderer
    {
        protected override void Write(HtmlRenderer renderer, LinkInline link)
        {
            if (link.IsImage && renderer.EnableHtmlForInline)
            {
                if (Media(state, link.Url) is { Width: > 0 } item)
                {
                    renderer.Write(ImageHtml.Img(item, TextOf(link)));
                    return;
                }

                link.Url = SafeUrl(link.Url);
            }

            base.Write(renderer, link);
        }
    }
}
