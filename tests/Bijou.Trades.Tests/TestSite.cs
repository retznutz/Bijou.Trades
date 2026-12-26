using Bijou.Trades.Core.Content;
using Bijou.Trades.Core.Media;
using Bijou.Trades.Core.Publishing;
using Bijou.Trades.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bijou.Trades.Tests;

/// <summary>A throwaway site in a temporary folder.</summary>
public sealed class TestSite : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cms-test-").FullName;

    public TestSite()
    {
        Paths = new CmsPaths(Path.Combine(_root, "site"), Path.Combine(_root, "data"), Path.Combine(_root, "output"));
        Output = new OutputStore(Paths);
        Media = new MediaLibrary(Paths);
        Publisher = new Publisher(Paths, Media, Output, NullLogger<Publisher>.Instance);
        Write("site.yml", "name: Test\nbaseUrl: https://example.com\n");
        Write("types/page.yml", "label: Page\n");
        Write("types/list.yml", "label: List\nfields:\n  - name: collection\n  - name: paginate\n    kind: number\n");
    }

    public CmsPaths Paths { get; }
    public OutputStore Output { get; }
    public MediaLibrary Media { get; }
    public Publisher Publisher { get; }

    public static string Starter => Path.Combine(AppContext.BaseDirectory, "starter");

    public void Write(string name, string text) => AtomicFile.Write(Path.Combine(Paths.Site, name), text);

    public string Read(string name) => File.ReadAllText(Path.Combine(Paths.Site, name));

    public string? Published(string name) => Output.Find(name) is { } file ? System.Text.Encoding.UTF8.GetString(file.Plain) : null;

    public async Task<TestSite> StartAsync(bool watch = false)
    {
        await Publisher.StartAsync(watch);
        await Publisher.WhenIdleAsync();
        return this;
    }

    public async Task<Page> SaveAsync(string? id, string newId, object fields, string? body = null, string? hash = null)
    {
        var values = System.Text.Json.JsonSerializer.SerializeToElement(fields).EnumerateObject().ToDictionary(p => p.Name, p => Yaml.FromJson(p.Value));
        var page = await Publisher.SaveAsync(new PageEdit(id, newId, values, body, hash ?? (id is null ? null : Publisher.State.Pages[id].Hash)));
        await Publisher.WhenIdleAsync();
        return page;
    }

    public void Dispose()
    {
        Publisher.Dispose();
        Directory.Delete(_root, recursive: true);
    }
}
