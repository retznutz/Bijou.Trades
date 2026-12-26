using Bijou.Trades.Core.Media;
using Bijou.Trades.Core.Rendering;
using Bijou.Trades.Core.Storage;
using YamlDotNet.Core;

namespace Bijou.Trades.Core.Content;

/// <summary>An unchanging picture of the whole site folder. Every edit produces a new one.</summary>
public sealed class SiteState
{
    /// <summary>Site settings.</summary>
    public required SiteConfig Config { get; init; }

    /// <summary>Content types by name.</summary>
    public required IReadOnlyDictionary<string, ContentType> Types { get; init; }

    /// <summary>Pages by id.</summary>
    public required IReadOnlyDictionary<string, Page> Pages { get; init; }

    /// <summary>Media by path.</summary>
    public required IReadOnlyDictionary<string, MediaItem> Media { get; init; }

    /// <summary>Templates and theme assets.</summary>
    public required Theme Theme { get; init; }

    /// <summary>Things the author should fix.</summary>
    public required IReadOnlyList<string> Problems { get; init; }

    /// <summary>Ids of files that could not be read. Their last published version stays up.</summary>
    public required IReadOnlySet<string> Broken { get; init; }

    /// <summary>Hash of every source file, used to tell real changes from noise.</summary>
    public required IReadOnlyDictionary<string, string> Files { get; init; }

    /// <summary>Finds the page at a public path.</summary>
    public Page? AtUrl(string url) => _byUrl.Value.GetValueOrDefault(url);

    /// <summary>The definition a page uses, falling back to a plain page.</summary>
    public ContentType TypeOf(Page page) =>
        Types.GetValueOrDefault(page.Type) ?? new ContentType { Name = page.Type, Label = page.Type };

    /// <summary>Published pages of a type, newest first, then by title.</summary>
    public IEnumerable<Page> Collection(string type) => Pages.Values
        .Where(p => p.Type == type && !p.Draft)
        .OrderByDescending(p => p.Date, StringComparer.Ordinal)
        .ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase);

    private readonly Lazy<Dictionary<string, Page>> _byUrl;

    /// <summary>Creates an empty shell for the initializers.</summary>
    public SiteState() => _byUrl = new(() => Pages!.Values.DistinctBy(p => p.Url).ToDictionary(p => p.Url));

    /// <summary>Copies the state with one page added, replaced or removed.</summary>
    public SiteState With(Page? add, string? remove = null)
    {
        var pages = new SortedDictionary<string, Page>(Pages.ToDictionary(), StringComparer.Ordinal);
        var files = new Dictionary<string, string>(Files);
        if (remove is not null)
        {
            pages.Remove(remove);
            files.Remove($"content/{remove}.md");
        }

        if (add is not null)
        {
            pages[add.Id] = add;
            files[$"content/{add.Id}.md"] = add.Hash;
        }

        return new SiteState
        {
            Config = Config, Types = Types, Pages = pages, Media = Media, Theme = Theme, Problems = Problems,
            Broken = Broken.Where(id => id != remove && id != add?.Id).ToHashSet(), Files = files
        };
    }

    /// <summary>Reads the site folder. A file with a mistake keeps its previous version, so a typo never unpublishes a page.</summary>
    public static SiteState Load(CmsPaths paths, MediaLibrary library, string? baseUrl, SiteState? previous)
    {
        var problems = new List<string>();
        var broken = new HashSet<string>();
        var files = new Dictionary<string, string>();

        byte[] Read(string root, string file, string prefix)
        {
            var bytes = File.ReadAllBytes(file);
            files[prefix + Relative(root, file)] = Page.HashOf(bytes);
            return bytes;
        }

        T? Try<T>(string name, Func<T> read) where T : class
        {
            try
            {
                return read();
            }
            catch (Exception e) when (e is YamlException or CmsException or ArgumentException or IOException)
            {
                problems.Add($"{name}: {e.Message.Split('\n')[0]}");
                return null;
            }
        }

        var config = File.Exists(paths.Config)
            ? Try("site.yml", () => Yaml.Read<SiteConfig>(System.Text.Encoding.UTF8.GetString(Read(paths.Site, paths.Config, ""))))
              ?? previous?.Config ?? new SiteConfig()
            : new SiteConfig();
        if (!string.IsNullOrWhiteSpace(baseUrl))
        {
            config.BaseUrl = baseUrl;
        }

        config.BaseUrl = config.BaseUrl.TrimEnd('/');

        var types = new SortedDictionary<string, ContentType>(StringComparer.Ordinal);
        foreach (var file in SourceFiles(paths.Types, "*.yml"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var type = Try($"types/{name}.yml", () => Yaml.Read<ContentType>(System.Text.Encoding.UTF8.GetString(Read(paths.Types, file, "types/"))))
                ?? previous?.Types.GetValueOrDefault(name);
            if (type is not null)
            {
                type.Name = name;
                type.Label = type.Label.Length > 0 ? type.Label : name;
                types[name] = type;
            }
        }

        var pages = new SortedDictionary<string, Page>(StringComparer.Ordinal);
        var urls = new Dictionary<string, string>();
        foreach (var file in SourceFiles(paths.Content, "*.md"))
        {
            var id = Relative(paths.Content, file)[..^3];
            if (!SafePath.IsPageId(id.ToLowerInvariant()))
            {
                problems.Add($"content/{id}.md: use only letters, numbers, dashes and underscores in names, and avoid _cms, media and assets.");
                continue;
            }

            var page = Try($"content/{id}.md", () => Page.Parse(id, Read(paths.Content, file, "content/")));
            if (page is null)
            {
                broken.Add(id);
                page = previous?.Pages.GetValueOrDefault(id);
            }

            if (page is null)
            {
                continue;
            }

            if (!urls.TryAdd(page.Url, id))
            {
                problems.Add($"content/{id}.md: {page.Url} is already used by content/{urls[page.Url]}.md, so this file is ignored.");
                continue;
            }

            if (!types.ContainsKey(page.Type))
            {
                problems.Add($"content/{id}.md: there is no content type called '{page.Type}'.");
            }

            pages[id] = page;
        }

        var media = library.Load(problems);
        foreach (var item in media.Values)
        {
            files["media/" + item.Path] = item.Version + Yaml.Write(item.Details);
        }

        var theme = Theme.Load(paths.Theme, problems, (file) => Read(paths.Theme, file, "theme/"));
        return new SiteState
        {
            Config = config, Types = types, Pages = pages, Media = media, Theme = theme,
            Problems = problems, Broken = broken, Files = files
        };
    }

    /// <summary>True when both states came from identical files.</summary>
    public bool SameFiles(SiteState other) =>
        Files.Count == other.Files.Count && Files.All(f => other.Files.TryGetValue(f.Key, out var hash) && hash == f.Value);

    private static IEnumerable<string> SourceFiles(string root, string pattern) =>
        Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
            .Where(f => !Relative(root, f).Split('/').Any(s => s.StartsWith('.')))
            .Order(StringComparer.Ordinal);

    private static string Relative(string root, string file) => Path.GetRelativePath(root, file).Replace('\\', '/');
}
