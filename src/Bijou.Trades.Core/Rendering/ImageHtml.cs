using System.Net;
using System.Text;
using Bijou.Trades.Core.Media;

namespace Bijou.Trades.Core.Rendering;

/// <summary>The one place images become HTML, so every image is responsive and described.</summary>
public static class ImageHtml
{
    /// <summary>An img tag with sizes and WebP copies.</summary>
    public static string Img(MediaItem item, string? alt = null, bool eager = false)
    {
        var html = new StringBuilder("<img src=\"").Append(E(item.VersionedUrl)).Append('"');
        if (item.Resizable)
        {
            html.Append(" srcset=\"").Append(E(SrcSet(item))).Append("\" sizes=\"(min-width: 60rem) 60rem, 100vw\"");
        }

        if (item.Width > 0)
        {
            html.Append($" width=\"{item.Width}\" height=\"{item.Height}\"");
        }

        html.Append(" alt=\"").Append(E(AltFor(item, alt))).Append('"');
        return html.Append(eager ? " fetchpriority=\"high\">" : " loading=\"lazy\" decoding=\"async\">").ToString();
    }

    /// <summary>The WebP copies, for templates that write their own img tag.</summary>
    public static string SrcSet(MediaItem item) => string.Join(", ", item.VariantWidths.Select(w => $"{item.VariantUrl(w)} {w}w"));

    /// <summary>An image with its caption and long description.</summary>
    public static string Figure(MediaItem item, string? alt = null, string? caption = null, bool eager = false, string attributes = "")
    {
        var line = string.IsNullOrEmpty(caption) ? item.Details.Caption : caption;
        var html = new StringBuilder($"<figure{attributes}>").Append(Img(item, alt, eager));
        if (line.Length > 0 || item.Details.Description.Length > 0)
        {
            html.Append("<figcaption>").Append(E(line));
            if (item.Details.Description.Length > 0)
            {
                html.Append("<details><summary>Image description</summary><p>").Append(E(item.Details.Description)).Append("</p></details>");
            }

            html.Append("</figcaption>");
        }

        return html.Append("</figure>").ToString();
    }

    /// <summary>The alt text in effect: the page's own, else the library's.</summary>
    public static string AltFor(MediaItem item, string? alt) =>
        item.Details.Decorative ? "" : string.IsNullOrWhiteSpace(alt) ? item.Details.Alt : alt;

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
