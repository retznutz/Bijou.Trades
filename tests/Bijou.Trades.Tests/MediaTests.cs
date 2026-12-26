using Bijou.Trades.Core;
using NetVips;

namespace Bijou.Trades.Tests;

public class MediaTests
{
    [Fact]
    public async Task Upload_makes_sizes_and_drops_location_data()
    {
        using var site = await new TestSite().StartAsync();
        using var plain = Image.Black(1200, 800, bands: 3).Copy(interpretation: Enums.Interpretation.Srgb);
        using var tagged = plain.Mutate(m =>
        {
            m.Set(GValue.GStrType, "exif-ifd3-GPSLatitude", "51/1 30/1 0/1");
            m.Set(GValue.GIntType, "orientation", 6);
        });
        var original = tagged.JpegsaveBuffer();
        using (var check = Image.NewFromBuffer(original))
        {
            Assert.Contains(check.GetFields(), f => f.Contains("GPSLatitude"));
        }

        var path = "";
        await site.Publisher.ChangeAsync(_ => path = site.Media.Store(original, "../../My Böat!.PNG"));
        await site.Publisher.WhenIdleAsync();
        Assert.Matches(@"^\d{4}/my-boat\.jpg$", path);
        var item = site.Publisher.State.Media[path];
        Assert.Equal((800, 1200), (item.Width, item.Height));
        foreach (var name in item.VariantWidths.Select(w => $"{path}.{w}.webp").Append(path))
        {
            using var published = Image.NewFromFile(Path.Combine(site.Paths.OutputMedia, name));
            Assert.DoesNotContain(published.GetFields(), f => f.Contains("GPS"));
            Assert.True(published.Height > published.Width, name);
        }

        await site.Publisher.ChangeAsync(_ => File.Delete(Path.Combine(site.Paths.Media, path)));
        await site.Publisher.WhenIdleAsync();
        Assert.Empty(Directory.GetFiles(site.Paths.OutputMedia, "*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>")]
    [InlineData("<html></html>")]
    [InlineData("GIF89a but not really")]
    [InlineData("")]
    public void Files_that_are_not_real_media_are_refused(string content)
    {
        using var site = new TestSite();
        Assert.Throws<CmsException>(() => site.Media.Store(System.Text.Encoding.UTF8.GetBytes(content), "photo.jpg"));
        Assert.Empty(Directory.GetFiles(site.Paths.Media, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Library_descriptions_reach_both_formats()
    {
        using var site = new TestSite();
        using (var image = Image.Black(600, 300, bands: 3))
        {
            image.Pngsave(Path.Combine(site.Paths.Media, "boat.png"));
        }

        site.Write("media/boat.png.yml", "alt: A red [boat]\ncaption: On the lake\ndescription: It leans left.\n");
        site.Write("content/a.md", "---\ntitle: A\nimage: /media/boat.png\n---\n![](/media/boat.png)\n\nInline ![own](/media/boat.png) here.\n\n![](/media/gone.png)\n");
        await site.StartAsync();
        var html = site.Published("a.html")!;
        Assert.Contains("alt=\"A red [boat]\"", html);
        Assert.Contains("<figcaption>On the lake", html);
        Assert.Contains("alt=\"own\"", html);
        Assert.Contains("boat.png.480.webp", html);
        var markdown = site.Published("a.md")!;
        Assert.Contains("![A red \\[boat\\]](https://example.com/media/boat.png)\n\n*On the lake*\n\nImage description: It leans left.", markdown);
        Assert.Contains("Inline ![own](https://example.com/media/boat.png) here.", markdown);
    }
}
