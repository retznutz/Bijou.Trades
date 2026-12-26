using System.Text;
using Bijou.Trades.Core;
using Bijou.Trades.Core.Content;
using Bijou.Trades.Core.Delivery;
using Bijou.Trades.Core.Rendering;
using Bijou.Trades.Core.Storage;

namespace Bijou.Trades.Tests;

public class ContentTests
{
    [Fact]
    public void Patch_keeps_comments_unknown_keys_and_untouched_text()
    {
        const string yaml = "# top\ntitle: Old\nmystery:   {a: 1,  b: [x]}   # odd spacing\nversion: 1.10\nid: 007\ntags: [a, b]\n";
        var patched = Yaml.Patch(yaml, new Dictionary<string, object?> { ["title"] = "New: #1", ["added"] = true });
        Assert.Contains("# top\n", patched);
        Assert.Contains("mystery:   {a: 1,  b: [x]}   # odd spacing\nversion: 1.10\nid: 007\ntags: [a, b]\n", patched);
        var values = Yaml.ReadMap(patched);
        Assert.Equal("New: #1", values["title"]);
        Assert.Equal(true, values["added"]);
        Assert.Equal("1.10", Page.AsText(values["version"]));
        Assert.Equal("007", values["id"]);
    }

    [Fact]
    public void Switched_off_and_emptied_settings_are_written_down()
    {
        var yaml = Yaml.Patch("name: Test\n", new Dictionary<string, object?>
        {
            ["ai"] = new Dictionary<string, object?> { ["serveMarkdownToBots"] = false, ["bots"] = new List<object?>() }
        });
        var config = Yaml.Read<SiteConfig>(yaml);
        Assert.False(config.Ai.ServeMarkdownToBots);
        Assert.Empty(config.Ai.Bots);
    }

    [Fact]
    public void Content_types_keep_their_settings()
    {
        var type = new ContentType { Label = "T", Fields = [new() { Name = "a", Label = "A", Ai = false, Required = true, Kind = "select", Options = ["x"] }, new() { Name = "b" }] };
        var read = Yaml.Read<ContentType>(Yaml.Write(type));
        Assert.Equal((false, true, "select", "WebPage"), (read.Fields[0].Ai, read.Fields[0].Required, read.Fields[0].Kind, read.Schema));
        Assert.Equal((true, "text"), (read.Fields[1].Ai, read.Fields[1].Kind));
    }

    [Theory]
    [InlineData("true")]
    [InlineData("007")]
    [InlineData("12")]
    [InlineData("null")]
    [InlineData("~")]
    [InlineData("a: b")]
    [InlineData("- x")]
    [InlineData("# x")]
    [InlineData("line one\nline two\n\n  indented")]
    [InlineData(" padded ")]
    [InlineData("\"quoted\" 'both'")]
    [InlineData("2026-12-01")]
    public void Text_survives_yaml(string text)
    {
        var yaml = Yaml.Patch("", new Dictionary<string, object?> { ["v"] = text });
        Assert.Equal(text, Yaml.ReadMap(yaml)["v"]);
    }

    [Theory]
    [InlineData("---\ntitle: A\n---\nBody\n", "A", "Body\n")]
    [InlineData("---\n---\nBody", "x", "Body")]
    [InlineData("No front matter\n\n---\n\nmore", "x", "No front matter\n\n---\n\nmore")]
    [InlineData("---\r\ntitle: A\r\n---\r\nBody\r\n", "A", "Body\n")]
    [InlineData("---\ntitle: A\n---", "A", "")]
    [InlineData("", "x", "")]
    public void Files_split_into_front_matter_and_body(string text, string title, string body)
    {
        var page = Page.Parse("x", Encoding.UTF8.GetBytes(text));
        Assert.Equal(title, page.Title);
        Assert.Equal(body, page.Body);
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a/../../x")]
    [InlineData("/etc/passwd")]
    [InlineData("a\\..\\x")]
    [InlineData("a//b")]
    [InlineData(".hidden")]
    [InlineData("a/.git/config")]
    [InlineData("a\0b")]
    [InlineData("C:x")]
    [InlineData("")]
    public void Unsafe_paths_are_refused(string path) =>
        Assert.Throws<CmsException>(() => SafePath.Resolve(Path.GetTempPath(), path));

    [Theory]
    [InlineData("about", true)]
    [InlineData("articles/a-b_2", true)]
    [InlineData("_cms/x", false)]
    [InlineData("media", false)]
    [InlineData("assets/x", false)]
    [InlineData("About", false)]
    [InlineData("a.md", false)]
    [InlineData("a/", false)]
    public void Page_ids_are_checked(string id, bool valid) => Assert.Equal(valid, SafePath.IsPageId(id));

    [Theory]
    [InlineData(null, false)]
    [InlineData("*/*", false)]
    [InlineData("text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8", false)]
    [InlineData("text/markdown", true)]
    [InlineData("text/markdown, text/html, */*", true)]
    [InlineData("text/html, text/markdown", false)]
    [InlineData("text/html;q=0.9, text/markdown", true)]
    [InlineData("text/markdown;q=0.5, text/html;q=0.8", false)]
    [InlineData("text/markdown;q=0", false)]
    [InlineData("text/markdown;q=0.5, */*", false)]
    [InlineData("text/markdown;q=junk", false)]
    [InlineData("TEXT/MARKDOWN; Q=1.0", true)]
    public void Accept_header_decides(string? accept, bool markdown) => Assert.Equal(markdown, FormatNegotiator.PrefersMarkdown(accept));

    [Fact]
    public void Bot_list_can_be_switched_off_and_never_covers_search_engines()
    {
        var on = new AiSettings();
        var off = new AiSettings { ServeMarkdownToBots = false };
        var greedy = new AiSettings { Bots = ["Googlebot", "bingbot", "Mozilla"] };
        Assert.True(FormatNegotiator.WantsMarkdown("*/*", "Mozilla/5.0; compatible; GPTBot/1.3", on));
        Assert.False(FormatNegotiator.WantsMarkdown("*/*", "Mozilla/5.0; compatible; GPTBot/1.3", off));
        Assert.True(FormatNegotiator.WantsMarkdown("text/markdown", "GPTBot", off));
        Assert.False(FormatNegotiator.WantsMarkdown("text/markdown", "Mozilla/5.0 (compatible; Googlebot/2.1)", greedy));
        Assert.False(FormatNegotiator.WantsMarkdown("*/*", "Mozilla/5.0 (compatible; bingbot/2.0)", greedy));
    }

    [Theory]
    [InlineData("C# & F# [guide]: *all* <b> of a_b")]
    [InlineData("# Not a heading")]
    [InlineData("1. Not a list")]
    [InlineData("- Not a bullet")]
    [InlineData("&amp; stays, AT&T too")]
    [InlineData("back\\slash `tick` ~~no~~ | pipe")]
    public void Escaped_text_renders_as_written(string text)
    {
        var html = Markdig.Markdown.ToHtml(MarkdownText.Escape(text));
        Assert.StartsWith("<p>", html);
        Assert.Equal(text, System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(html, "<[^>]+>", "")).Trim());
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JaVaScRiPt:alert(1)")]
    [InlineData("java\tscript:alert(1)")]
    [InlineData(" javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("vbscript:x")]
    public void Script_addresses_are_removed(string url) => Assert.Equal("#", MarkdownRenderer.SafeUrl(url));

    [Theory]
    [InlineData("/about")]
    [InlineData("https://example.com/a:b")]
    [InlineData("a/b:c")]
    [InlineData("#part")]
    [InlineData("mailto:a@example.com")]
    public void Ordinary_addresses_are_kept(string url) => Assert.Equal(url, MarkdownRenderer.SafeUrl(url));
}
