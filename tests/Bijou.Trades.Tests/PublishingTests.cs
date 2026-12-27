using System.Net;
using System.Text.RegularExpressions;
using Bijou.Trades.Core;
using Bijou.Trades.Core.Content;
using Bijou.Trades.Server;

namespace Bijou.Trades.Tests;

public partial class PublishingTests
{
    [Fact]
    public async Task Save_publishes_both_formats_and_keeps_unknown_keys()
    {
        using var site = new TestSite();
        site.Write("content/about.md", "---\ntitle: About\ncustom: keep me # note\n---\n\nOld  text.\n");
        await site.StartAsync();
        await site.SaveAsync("about", "about", new { title = "C# & [x]: 1" });
        Assert.Contains("custom: keep me # note\n", site.Read("content/about.md"));
        Assert.EndsWith("---\n\nOld  text.\n", site.Read("content/about.md"));
        Assert.Contains("<h1>C# &amp; [x]: 1</h1>", site.Published("about.html"));
        var markdown = site.Published("about.md")!;
        Assert.Contains(@"# C# & \[x\]: 1", markdown);
        Assert.Equal("C# & [x]: 1", Page.Parse("x", System.Text.Encoding.UTF8.GetBytes(markdown)).Title);
        Assert.DoesNotContain("custom", markdown);
    }

    [Fact]
    public async Task Stale_save_is_refused_even_when_the_file_changed_on_disk()
    {
        using var site = new TestSite();
        site.Write("content/a.md", "---\ntitle: A\n---\n");
        await site.StartAsync();
        var opened = site.Publisher.State.Pages["a"].Hash;
        site.Write("content/a.md", "---\ntitle: Theirs\n---\n");
        var error = await Assert.ThrowsAsync<CmsException>(() => site.SaveAsync("a", "a", new { title = "Mine" }, hash: opened));
        Assert.Equal(CmsError.Conflict, error.Error);
        Assert.Contains("Theirs", site.Read("content/a.md"));
    }

    [Fact]
    public async Task Drafts_leave_no_trace_on_the_public_site()
    {
        using var site = new TestSite();
        site.Write("content/secret.md", "---\ntitle: Zebra plan\ndraft: true\n---\nHidden\n");
        site.Write("content/open.md", "---\ntitle: Open\n---\nHello\n");
        site.Write("content/all.md", "---\ntitle: All\ntype: list\ncollection: page\n---\n");
        await site.StartAsync();
        AssertNowhere(site, "Zebra");
        await site.SaveAsync("secret", "secret", new { draft = false });
        Assert.NotNull(site.Published("secret.md"));
        Assert.Contains("Zebra", site.Published("all.html"));
        await site.SaveAsync("secret", "secret", new { draft = true });
        AssertNowhere(site, "Zebra");
        Assert.False(File.Exists(Path.Combine(site.Paths.Output, "secret.html.br")));
    }

    [Fact]
    public async Task Fields_marked_not_for_ai_stay_out_of_markdown()
    {
        using var site = new TestSite();
        site.Write("types/product.yml", "label: Product\nfields:\n  - name: price\n    label: Price\n    kind: number\n  - name: colour\n    label: Colour\n    ai: false\n");
        site.Write("content/x.md", "---\ntitle: X\ntype: product\nprice: 9.50\ncolour: mauve\n---\n");
        await site.StartAsync();
        Assert.Contains("mauve", site.Published("x.html"));
        Assert.Contains("9.50", site.Published("x.html"));
        Assert.DoesNotContain("mauve", site.Published("x.md"));
        Assert.Contains("**Price:** 9.50", site.Published("x.md"));
    }

    [Fact]
    public async Task Renaming_moves_the_page_and_leaves_a_redirect()
    {
        using var site = new TestSite();
        site.Write("content/one.md", "---\ntitle: One\n---\n");
        await site.StartAsync();
        await site.SaveAsync("one", "two", new { });
        await site.SaveAsync("two", "three", new { });
        Assert.Null(site.Published("one.html"));
        Assert.Null(site.Published("two.md"));
        Assert.NotNull(site.Published("three.html"));
        Assert.Equal("/three", site.Publisher.State.Config.Redirects["/one"]);
        Assert.Equal("/three", site.Publisher.State.Config.Redirects["/two"]);
        await site.SaveAsync("three", "one", new { });
        Assert.False(site.Publisher.State.Config.Redirects.ContainsKey("/one"));
        Assert.Contains("name: Test", site.Read("site.yml"));
    }

    [Fact]
    public async Task Taken_and_reserved_addresses_are_refused()
    {
        using var site = new TestSite();
        site.Write("content/a.md", "---\ntitle: A\n---\n");
        site.Write("content/docs/index.md", "---\ntitle: Docs\n---\n");
        await site.StartAsync();
        foreach (var id in new[] { "a", "docs", "_cms/x", "media/x", "../x", "A" })
        {
            await Assert.ThrowsAsync<CmsException>(() => site.SaveAsync(null, id, new { title = "New" }));
        }
    }

    [Fact]
    public async Task Long_lists_are_split_into_numbered_pages()
    {
        using var site = new TestSite();
        for (var i = 1; i <= 5; i++)
        {
            site.Write($"content/p{i}.md", $"---\ntitle: Item {i}\ndate: 2026-01-0{i}\n---\n");
        }

        site.Write("content/all.md", "---\ntitle: All\ntype: list\ncollection: page\npaginate: 2\n---\n");
        await site.StartAsync();
        Assert.Contains("Item 5", site.Published("all.html"));
        Assert.DoesNotContain("Item 3", site.Published("all.html"));
        Assert.Contains("Item 1", site.Published("all/page/3.md"));
        Assert.Contains("https://example.com/all/page/2.md", site.Published("all.md"));
        await site.Publisher.DeleteAsync("p1", site.Publisher.State.Pages["p1"].Hash);
        await site.Publisher.WhenIdleAsync();
        Assert.Null(site.Published("all/page/3.md"));
    }

    [Fact]
    public async Task Own_saves_do_not_count_as_changes_on_disk_and_outside_edits_do()
    {
        using var site = new TestSite();
        site.Write("content/a.md", "---\ntitle: A\n---\n");
        await site.StartAsync();
        await site.SaveAsync("a", "a", new { title = "B" }, "Text");
        await site.SaveAsync(null, "new", new { title = "New" });
        Assert.False(await site.Publisher.OnDiskChangeAsync());
        site.Write("content/a.md", "---\ntitle: Outside\n---\n");
        Assert.True(await site.Publisher.OnDiskChangeAsync());
        await site.Publisher.WhenIdleAsync();
        Assert.Contains("Outside", site.Published("a.md"));
    }

    [Fact]
    public async Task The_watcher_notices_files_edited_outside()
    {
        using var site = new TestSite();
        site.Write("content/a.md", "---\ntitle: A\n---\n");
        await site.StartAsync(watch: true);
        site.Write("content/b.md", "---\ntitle: B\n---\n");
        for (var i = 0; i < 100 && site.Published("b.html") is null; i++)
        {
            await Task.Delay(50);
        }

        Assert.NotNull(site.Published("b.html"));
    }

    [Fact]
    public async Task A_broken_file_keeps_its_last_published_version()
    {
        using var site = new TestSite();
        site.Write("content/a.md", "---\ntitle: Good\n---\n");
        await site.StartAsync();
        site.Write("content/a.md", "---\ntitle: \"unclosed\nx: [\n---\n");
        await site.Publisher.OnDiskChangeAsync();
        await site.Publisher.WhenIdleAsync();
        Assert.Contains("Good", site.Published("a.html"));
        Assert.Contains(site.Publisher.State.Problems, p => p.StartsWith("content/a.md"));

        // Also after a restart, when no good copy is in memory.
        using var again = new Core.Publishing.Publisher(site.Paths, site.Media, site.Output, Microsoft.Extensions.Logging.Abstractions.NullLogger<Core.Publishing.Publisher>.Instance);
        await again.StartAsync(watch: false);
        await again.WhenIdleAsync();
        Assert.Contains("Good", site.Published("a.html"));
    }

    [Fact]
    public async Task Html_and_script_links_in_markdown_are_neutralised()
    {
        using var site = new TestSite();
        site.Write("content/a.md", "---\ntitle: <script>alert(1)</script>\ndescription: '</script><script>alert(2)</script>'\n---\n<script>alert(3)</script>\n\n[x](javascript:alert(4)) ![y](javascript:alert(5)) <javascript:alert(6)>\n\n[r]\n\n[r]: javascript:alert(7)\n");
        await site.StartAsync();
        var html = site.Published("a.html")!;
        Assert.DoesNotMatch(@"<script>alert", html);
        Assert.DoesNotContain("href=\"javascript", html);
        Assert.DoesNotContain("src=\"javascript", html);
        Assert.DoesNotContain("](javascript", site.Published("a.md"));
        Assert.DoesNotContain("]: javascript", site.Published("a.md"));
    }

    [Fact]
    public async Task Named_addresses_are_filled_in_everywhere()
    {
        using var site = new TestSite();
        const string settings = "name: Test\nbaseUrl: https://example.com\nmenu:\n  - label: Shop\n    url: shop:/\nlinks:\n  shop: ";
        site.Write("site.yml", settings + "https://one.example\n");
        site.Write("types/promo.yml", "label: Promo\nfields:\n  - name: target\n");
        site.Write("theme/layouts/base.html.liquid", "{% for m in site.menu %}<nav>{{ m.url }}</nav>{% endfor %}<main>{{ content }}</main>");
        site.Write("theme/types/promo.html.liquid", "<a href=\"{{ page.target | link }}\">Go</a>{{ page.content }}");
        site.Write("theme/types/promo.md.liquid", "[Go]({{ page.target | link }})\n\n{{ page.content }}");
        site.Write("content/a.md", "---\ntitle: A\ntype: promo\ntarget: shop:/cart_(new)?x=1&y=2\n---\n[b](shop:help) <shop:/x> [c](shop:) [d](/a) [e](other:/x)\n");
        await site.StartAsync();
        var html = site.Published("a.html")!;
        Assert.Contains("<nav>https://one.example/</nav>", html);
        Assert.Contains("href=\"https://one.example/cart_(new)?x=1&amp;y=2\"", html);
        Assert.Contains("href=\"https://one.example/help\"", html);
        Assert.Contains("href=\"https://one.example/x\"", html);
        Assert.Contains("href=\"https://one.example\"", html);
        Assert.Contains("href=\"#\"", html);
        var markdown = site.Published("a.md")!;
        Assert.Contains("[Go](https://one.example/cart_%28new%29?x=1&y=2)", markdown);
        Assert.Contains("[b](https://one.example/help) <https://one.example/x> [c](https://one.example) [d](https://example.com/a) [e](#)", markdown);

        site.Write("site.yml", settings + "https://two.example/\n");
        await site.Publisher.OnDiskChangeAsync();
        await site.Publisher.WhenIdleAsync();
        Assert.DoesNotContain("one.example", site.Published("a.html") + site.Published("a.md"));
        Assert.Contains("https://two.example/help", site.Published("a.md"));
    }

    [Fact]
    public async Task Starter_pages_say_the_same_in_both_formats()
    {
        using var site = new TestSite();
        File.Delete(site.Paths.Config);
        Directory.Delete(site.Paths.Types, recursive: true);
        StarterSite.CopyIfEmpty(site.Paths, TestSite.Starter);
        await site.StartAsync();
        Assert.Empty(site.Publisher.State.Problems);
        var pages = site.Publisher.State.Pages.Values.ToList();
        Assert.True(pages.Count >= 6);
        AssertSameContent(site);
    }

    [Fact]
    public async Task Built_in_templates_say_the_same_in_both_formats()
    {
        using var site = new TestSite();
        using (var image = NetVips.Image.Black(600, 300, bands: 3))
        {
            image.Pngsave(Path.Combine(site.Paths.Media, "boat.png"));
        }

        site.Write("media/boat.png.yml", "alt: A red [boat]\ncaption: On the *lake*\ndescription: It leans left.\n");
        var kinds = string.Join("", FieldDefinition.Kinds.Where(k => k != "group").Select(k => $"- name: {k}Field\n  label: The {k}\n  kind: {k}\n"));
        var nested = string.Join("", kinds.TrimEnd().Split('\n').Select(l => $"    {l}\n"));
        site.Write("types/all.yml", $"label: All\nfields:\n{kinds}- name: rows\n  label: Rows\n  kind: group\n  fields:\n{nested}");
        const string values = """
            textField: C# & <b> [x]
            textareaField: "Two\nlines_here"
            markdownField: "Some **bold** and [a link](/other)"
            numberField: 9.50
            toggleField: true
            dateField: 2026-02-03
            selectField: One
            tagsField: [red, blue]
            imageField: /media/boat.png
            referenceField: other
            """;
        var entry = string.Join("\n    ", values.Split('\n'));
        site.Write("content/x.md", $"---\ntitle: X & Y\ndescription: All kinds\nauthor: Ada\ndate: 2026-01-02\nimage: /media/boat.png\ntype: all\n{values}\nrows:\n  - {entry}\n  - textField: second\n---\n\nBody.\n");
        site.Write("content/other.md", "---\ntitle: Other\n---\nHi\n");
        site.Write("content/list.md", "---\ntitle: List\ntype: list\ncollection: page\n---\n");
        await site.StartAsync();
        Assert.Empty(site.Publisher.State.Problems);
        foreach (var expected in new[] { "9.50", "2026-02-03", "red, blue", "second", "It leans left." })
        {
            Assert.Contains(expected, site.Published("x.md"));
        }

        AssertSameContent(site);
    }

    private static void AssertSameContent(TestSite site)
    {
        foreach (var page in site.Publisher.State.Pages.Values)
        {
            var html = MainPart().Match(site.Published(page.Url == "/" ? "index.html" : page.Url[1..] + ".html")!).Value;
            var body = Page.Parse("x", System.Text.Encoding.UTF8.GetBytes(site.Published(page.MarkdownUrl[1..])!)).Body;
            var pipeline = Markdig.MarkdownExtensions.UsePipeTables(new Markdig.MarkdownPipelineBuilder()).Build();
            var markdown = Markdig.Markdown.ToHtml(body, pipeline);
            Assert.Equal(Words(html), Words(markdown));
            Assert.Equal(Links(html), Links(markdown));
            Assert.Equal(Alts(html), Alts(markdown));
        }
    }

    private static void AssertNowhere(TestSite site, string word)
    {
        foreach (var name in new[] { "secret.html", "secret.md" })
        {
            Assert.Null(site.Published(name));
        }

        foreach (var name in new[] { "all.html", "all.md", "sitemap.xml", "llms.txt" })
        {
            Assert.DoesNotContain(word, site.Published(name));
            Assert.DoesNotContain("secret", site.Published(name));
        }
    }

    private static List<string> Words(string html)
    {
        var text = Tag().Replace(Time().Replace(html, " $1 "), " ");
        return [.. Word().Matches(WebUtility.HtmlDecode(text)).Select(m => m.Value.ToLowerInvariant()).Order()];
    }

    // A reference points to .md in the Markdown version, so the ending and the site address don't count.
    private static List<string> Links(string html) => [.. Href().Matches(html)
        .Select(m => Regex.Replace(m.Groups[1].Value, @"^(http://localhost:5080|https://example\.com)|\.md$", "")).Select(l => l == "/index" ? "/" : l).Order()];

    private static List<string> Alts(string html) => [.. Alt().Matches(html).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).Order()];

    [GeneratedRegex("<main.*</main>", RegexOptions.Singleline)]
    private static partial Regex MainPart();

    [GeneratedRegex("<time datetime=\"([^\"]+)\"[^>]*>[^<]*</time>")]
    private static partial Regex Time();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();

    [GeneratedRegex("href=\"([^\"]+)\"")]
    private static partial Regex Href();

    [GeneratedRegex("alt=\"([^\"]*)\"")]
    private static partial Regex Alt();
}
