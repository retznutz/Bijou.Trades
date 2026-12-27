using System.Collections.Immutable;
using System.IO.Compression;
using Bijou.Trades.Core.Content;
using Bijou.Trades.Core.Storage;

namespace Bijou.Trades.Core.Publishing;

/// <summary>A published file held in memory, already compressed.</summary>
public sealed record OutputFile(string ContentType, string Hash, byte[] Plain, byte[]? Gzip, byte[]? Brotli)
{
    /// <summary>
    /// Picks the smallest form a client accepts. Each form has its own ETag, so a cached copy of one is never confirmed
    /// as current for another.
    /// </summary>
    public (byte[] Bytes, string? Encoding, string ETag) Choose(string? acceptEncoding)
    {
        var accept = acceptEncoding ?? "";
        return Brotli is not null && Accepts(accept, "br") ? (Brotli, "br", $"\"{Hash}-br\"")
            : Gzip is not null && Accepts(accept, "gzip") ? (Gzip, "gzip", $"\"{Hash}-gz\"")
            : (Plain, null, $"\"{Hash}\"");
    }

    private static bool Accepts(string header, string name) => header.Split(',').Any(part =>
    {
        var pieces = part.Split(';', StringSplitOptions.TrimEntries);
        return pieces[0].Trim().Equals(name, StringComparison.OrdinalIgnoreCase)
            && !pieces.Skip(1).Any(p => p is "q=0" or "q=0.0" or "q=0.00" or "q=0.000");
    });
}

/// <summary>The generated site: files on disk and the same files in memory.</summary>
public sealed class OutputStore(CmsPaths paths)
{
    private static readonly Dictionary<string, string> Types = new()
    {
        [".html"] = "text/html; charset=utf-8",
        [".md"] = "text/markdown; charset=utf-8",
        [".txt"] = "text/plain; charset=utf-8",
        [".xml"] = "application/xml; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".webp"] = "image/webp",
        [".ico"] = "image/x-icon",
        [".woff2"] = "font/woff2",
        [".woff"] = "font/woff",
        [".mp4"] = "video/mp4",
        [".webm"] = "video/webm"
    };

    private volatile ImmutableDictionary<string, OutputFile> _files = ImmutableDictionary<string, OutputFile>.Empty;

    /// <summary>Number of published files.</summary>
    public int Count => _files.Count;

    /// <summary>Finds a file by its path in the output folder.</summary>
    public OutputFile? Find(string name) => _files.GetValueOrDefault(name);

    /// <summary>File name for a public page path.</summary>
    public static string HtmlName(string url) => url == "/" ? "index.html" : url[1..] + ".html";

    /// <summary>Loads what an earlier run published.</summary>
    public void Load()
    {
        // Compressed copies are rebuilt from the plain file, so a crash between writes can't leave a mismatched pair.
        _files = Directory.EnumerateFiles(paths.Output, "*", SearchOption.AllDirectories)
            .Select(f => (Full: f, Name: Path.GetRelativePath(paths.Output, f).Replace('\\', '/')))
            .Where(f => !f.Name.StartsWith("media/") && Types.ContainsKey(Path.GetExtension(f.Name)))
            .AsParallel()
            .Select(f => KeyValuePair.Create(f.Name, Create(f.Name, File.ReadAllBytes(f.Full))))
            .ToImmutableDictionary();
    }

    /// <summary>Adds or replaces files. Unchanged files are not touched.</summary>
    public void Put(IReadOnlyDictionary<string, byte[]> files) => Commit(files, _ => true);

    /// <summary>Makes the output match a full set of files, except for removed names the caller wants to keep.</summary>
    public int Commit(IReadOnlyDictionary<string, byte[]> files, Func<string, bool> keep)
    {
        var current = _files;
        var changed = files.AsParallel()
            .Where(f => current.GetValueOrDefault(f.Key)?.Hash != Page.HashOf(f.Value))
            .Select(f =>
            {
                var file = Create(f.Key, f.Value);
                var path = SafePath.Resolve(paths.Output, f.Key);
                AtomicFile.Write(path, file.Plain);
                WriteOrDelete(path + ".gz", file.Gzip);
                WriteOrDelete(path + ".br", file.Brotli);
                return KeyValuePair.Create(f.Key, file);
            })
            .ToList();
        var removed = current.Keys.Where(k => !files.ContainsKey(k) && !keep(k)).ToList();

        // Visitors move to the new set in one step.
        _files = current.SetItems(changed).RemoveRange(removed);
        foreach (var name in removed)
        {
            var path = SafePath.Resolve(paths.Output, name);
            File.Delete(path);
            File.Delete(path + ".gz");
            File.Delete(path + ".br");
        }

        return changed.Count + removed.Count;
    }

    /// <summary>Takes files off the site.</summary>
    public void Remove(Func<string, bool> match) => Commit(ImmutableDictionary<string, byte[]>.Empty, name => !match(name));

    private static OutputFile Create(string name, byte[] bytes)
    {
        var type = Types.GetValueOrDefault(Path.GetExtension(name).ToLowerInvariant(), "application/octet-stream");
        var compress = bytes.Length > 500 && (type.Contains("charset") || type.Contains("svg"));
        return new OutputFile(type, Page.HashOf(bytes), bytes,
            compress ? Compress(bytes, s => new GZipStream(s, CompressionLevel.Optimal)) : null,
            compress ? Compress(bytes, s => new BrotliStream(s, CompressionLevel.Optimal)) : null);
    }

    private static byte[] Compress(byte[] bytes, Func<Stream, Stream> wrap)
    {
        using var buffer = new MemoryStream();
        using (var stream = wrap(buffer))
        {
            stream.Write(bytes);
        }

        return buffer.ToArray();
    }

    private static void WriteOrDelete(string path, byte[]? bytes)
    {
        if (bytes is null)
        {
            File.Delete(path);
        }
        else
        {
            AtomicFile.Write(path, bytes);
        }
    }
}
