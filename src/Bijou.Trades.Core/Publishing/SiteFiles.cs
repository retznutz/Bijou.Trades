using System.Text;
using Bijou.Trades.Core.Content;
using Bijou.Trades.Core.Rendering;

namespace Bijou.Trades.Core.Publishing;

/// <summary>Builds every published file from a site state.</summary>
public static class SiteFiles
{
    /// <summary>Both formats of one page, including the numbered pages of a list.</summary>
    public static async Task<Dictionary<string, byte[]>> ForPageAsync(PageRenderer renderer, Page page)
    {
        var files = new Dictionary<string, byte[]>();
        for (var n = 1; n <= renderer.PageCount(page); n++)
        {
            var url = PageRenderer.NumberedUrl(page.Url, n);
            files[OutputStore.HtmlName(url)] = Encoding.UTF8.GetBytes(await renderer.HtmlAsync(page, n));
            files[Page.MarkdownUrlOf(url)[1..]] = Encoding.UTF8.GetBytes(await renderer.MarkdownAsync(page, n));
        }

        return files;
    }

    /// <summary>The whole site.</summary>
    public static async Task<Dictionary<string, byte[]>> AllAsync(SiteState state)
    {
        var renderer = new PageRenderer(state);
        var pages = state.Pages.Values.Where(p => !p.Draft).ToList();
        var rendered = new Dictionary<string, byte[]>[pages.Count];
        await Parallel.ForAsync(0, pages.Count, async (i, _) => rendered[i] = await ForPageAsync(renderer, pages[i]));

        var files = new Dictionary<string, byte[]>();
        foreach (var (name, bytes) in rendered.SelectMany(r => r))
        {
            files.TryAdd(name, bytes);
        }

        foreach (var (name, bytes) in state.Theme.Assets)
        {
            files["assets/" + name] = bytes;
        }

        // The not-found page is published but isn't a place to send anyone.
        pages.RemoveAll(p => p.Id == "404");
        files["sitemap.xml"] = Encoding.UTF8.GetBytes(Sitemap(state, pages));
        files["robots.txt"] = Encoding.UTF8.GetBytes(Robots(state));
        files["llms.txt"] = Encoding.UTF8.GetBytes(LlmsTxt(state, pages));
        return files;
    }

    private static string Sitemap(SiteState state, List<Page> pages)
    {
        var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
        foreach (var page in pages)
        {
            xml.Append("<url><loc>").Append(System.Security.SecurityElement.Escape(state.Config.BaseUrl + page.Url)).Append("</loc>");
            if (DateTime.TryParse(page.Updated, System.Globalization.CultureInfo.InvariantCulture, out var updated))
            {
                xml.Append("<lastmod>").Append(updated.ToString("yyyy-MM-dd")).Append("</lastmod>");
            }

            xml.Append("</url>\n");
        }

        return xml.Append("</urlset>\n").ToString();
    }

    private static string Robots(SiteState state)
    {
        var text = new StringBuilder("User-agent: *\nDisallow: /_cms/\n");
        foreach (var bot in state.Config.Ai.Blocked.Select(OneLine).Where(b => b.Length > 0))
        {
            text.Append($"\nUser-agent: {bot}\nDisallow: /\n");
        }

        return text.Append($"\nSitemap: {state.Config.BaseUrl}/sitemap.xml\n").ToString();
    }

    private static string LlmsTxt(SiteState state, List<Page> pages)
    {
        var text = new StringBuilder($"# {MarkdownText.Escape(OneLine(state.Config.Name))}\n");
        if (state.Config.Description.Length > 0)
        {
            text.Append($"\n> {MarkdownText.Escape(OneLine(state.Config.Description))}\n");
        }

        text.Append("\nEvery page is available as Markdown at its address plus .md.\n");
        foreach (var group in pages.GroupBy(p => p.Type))
        {
            text.Append($"\n## {MarkdownText.Escape(state.Types.GetValueOrDefault(group.Key)?.Label ?? group.Key)}\n\n");
            foreach (var page in group.OrderByDescending(p => p.Date, StringComparer.Ordinal).ThenBy(p => p.Url, StringComparer.Ordinal))
            {
                text.Append($"- [{MarkdownText.Escape(OneLine(page.Title))}]({state.Config.BaseUrl}{page.MarkdownUrl})");
                text.Append(page.Description.Length > 0 ? $": {MarkdownText.Escape(OneLine(page.Description))}\n" : "\n");
            }
        }

        return text.ToString();
    }

    private static string OneLine(string text) => string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
