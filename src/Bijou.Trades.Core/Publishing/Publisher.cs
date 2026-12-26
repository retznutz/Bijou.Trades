using System.Text;
using Bijou.Trades.Core.Content;
using Bijou.Trades.Core.Media;
using Bijou.Trades.Core.Rendering;
using Bijou.Trades.Core.Storage;
using Microsoft.Extensions.Logging;

namespace Bijou.Trades.Core.Publishing;

/// <summary>Told to open editors when the site changes.</summary>
/// <param name="Source">"editor" for saves in the CMS, "disk" for files changed outside it.</param>
/// <param name="PageIds">Pages that were added, changed or removed.</param>
public sealed record SiteChanged(string Source, IReadOnlyList<string> PageIds);

/// <summary>A page as sent by the editor.</summary>
/// <param name="Id">The page being saved, or null for a new one.</param>
/// <param name="NewId">The id it should have after saving.</param>
/// <param name="Fields">Front matter values. A null value removes the key; keys left out are kept.</param>
/// <param name="Body">Markdown body, or null when it was not edited.</param>
/// <param name="BaseHash">Hash of the version the editor opened.</param>
public sealed record PageEdit(string? Id, string NewId, IReadOnlyDictionary<string, object?> Fields, string? Body, string? BaseHash);

/// <summary>Owns the site state. Every change to source files goes through here and ends up published.</summary>
public sealed class Publisher(CmsPaths paths, MediaLibrary media, OutputStore output, ILogger<Publisher> logger, string? baseUrl = null) : IDisposable
{
    private const int KeptRevisions = 20;

    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0);
    private readonly CancellationTokenSource _stop = new();
    private volatile SiteState? _state;
    private volatile SiteState? _published;
    private FileSystemWatcher? _watcher;
    private Timer? _settle;

    /// <summary>The site as it is now.</summary>
    public SiteState State => _state ?? throw new InvalidOperationException("The publisher has not started.");

    /// <summary>True when nothing is waiting to be published.</summary>
    public bool Idle => ReferenceEquals(_state, _published);

    /// <summary>Raised after a change is saved.</summary>
    public event Action<SiteChanged>? Changed;

    /// <summary>Loads the site. An earlier build is served at once and refreshed in the background.</summary>
    public async Task StartAsync(bool watch = true)
    {
        output.Load();
        _state = SiteState.Load(paths, media, baseUrl, null);
        Report(_state);
        if (output.Count == 0)
        {
            await PublishAllAsync();
        }

        _ = Task.Run(LoopAsync);
        Wake();
        if (watch)
        {
            _settle = new Timer(_ => _ = OnDiskChangeAsync());
            _watcher = new FileSystemWatcher(paths.Site) { IncludeSubdirectories = true };
            FileSystemEventHandler changed = (_, _) => _settle.Change(250, Timeout.Infinite);
            _watcher.Changed += changed;
            _watcher.Created += changed;
            _watcher.Deleted += changed;
            _watcher.Renamed += (_, _) => _settle.Change(250, Timeout.Infinite);
            _watcher.Error += (_, _) => _settle.Change(250, Timeout.Infinite);
            _watcher.EnableRaisingEvents = true;
        }
    }

    /// <summary>Applies an edit without saving it, for the live preview.</summary>
    public async Task<string> PreviewAsync(PageEdit edit)
    {
        var state = State;
        var page = Compose(state, edit);
        return await new PageRenderer(state.With(page, edit.Id)).HtmlAsync(page, preview: true);
    }

    /// <summary>Saves a page and publishes it. The page itself is live on return; lists and menus follow.</summary>
    public async Task<Page> SaveAsync(PageEdit edit)
    {
        Page page;
        await _lock.WaitAsync();
        try
        {
            var state = State;
            var old = edit.Id is null ? null : state.Pages.GetValueOrDefault(edit.Id) ?? throw new CmsException(CmsError.NotFound, "This page was deleted.");
            var path = SafePath.Resolve(paths.Content, edit.NewId + ".md");
            if (old?.Id != edit.NewId)
            {
                if (!SafePath.IsPageId(edit.NewId))
                {
                    throw new CmsException(CmsError.Invalid, "Use lowercase letters, numbers and dashes. An address can't start with _cms, media or assets.", "id");
                }

                var url = Page.UrlOf(edit.NewId);
                if (File.Exists(path) || (state.AtUrl(url) is { } taken && taken.Id != old?.Id))
                {
                    throw new CmsException(CmsError.Conflict, $"There is already a page at {url}.", "id");
                }
            }

            if (old is not null)
            {
                var oldPath = SafePath.Resolve(paths.Content, old.Id + ".md");
                // The disk is checked, not memory, so an edit made in a text editor a moment ago isn't lost.
                if (!File.Exists(oldPath) || Page.HashOf(await File.ReadAllBytesAsync(oldPath)) != edit.BaseHash)
                {
                    throw new CmsException(CmsError.Conflict, "This page was changed by someone else since you opened it.");
                }
            }

            page = Compose(state, edit, stamp: true);
            Validate(state, page);
            KeepRevision(old);
            AtomicFile.Write(path, SourceOf(page));
            var next = state.With(page, old is not null && old.Id != page.Id ? old.Id : null);
            if (old is not null && old.Id != page.Id)
            {
                File.Delete(SafePath.Resolve(paths.Content, old.Id + ".md"));
                Unpublish(old);
                Redirect(old.Url, page.Url);
                next = SiteState.Load(paths, media, baseUrl, next);
                page = next.Pages[page.Id];
            }

            _state = next;
            if (page.Draft)
            {
                Unpublish(page);
            }
            else
            {
                output.Put(await SiteFiles.ForPageAsync(new PageRenderer(next), page));
            }
        }
        finally
        {
            _lock.Release();
        }

        Wake();
        Changed?.Invoke(new SiteChanged("editor", edit.Id is null || edit.Id == page.Id ? [page.Id] : [edit.Id, page.Id]));
        return page;
    }

    /// <summary>Deletes a page, keeping a copy with the revisions.</summary>
    public async Task DeleteAsync(string id, string? baseHash)
    {
        await _lock.WaitAsync();
        try
        {
            var page = State.Pages.GetValueOrDefault(id) ?? throw new CmsException(CmsError.NotFound, "This page was already deleted.");
            if (page.Hash != baseHash)
            {
                throw new CmsException(CmsError.Conflict, "This page was changed by someone else since you opened it.");
            }

            KeepRevision(page);
            File.Delete(SafePath.Resolve(paths.Content, id + ".md"));
            Unpublish(page);
            _state = State.With(null, id);
        }
        finally
        {
            _lock.Release();
        }

        Wake();
        Changed?.Invoke(new SiteChanged("editor", [id]));
    }

    /// <summary>Changes types, settings or media, then reloads and republishes.</summary>
    public async Task ChangeAsync(Action<SiteState> write)
    {
        await _lock.WaitAsync();
        try
        {
            write(State);
            _state = SiteState.Load(paths, media, baseUrl, State);
        }
        finally
        {
            _lock.Release();
        }

        Wake();
        Changed?.Invoke(new SiteChanged("editor", []));
    }

    /// <summary>Updates keys in site.yml, leaving comments and unknown keys alone.</summary>
    public void PatchConfig(IReadOnlyDictionary<string, object?> values)
    {
        var current = File.Exists(paths.Config) ? File.ReadAllText(paths.Config).Replace("\r\n", "\n") : "";
        AtomicFile.Write(paths.Config, Yaml.Patch(current, values));
    }

    /// <summary>Waits until everything saved so far is published.</summary>
    public async Task WhenIdleAsync()
    {
        while (!Idle)
        {
            await Task.Delay(5);
        }
    }

    /// <summary>Checks the disk now instead of waiting for the watcher.</summary>
    public async Task<bool> OnDiskChangeAsync()
    {
        try
        {
            List<string> ids;
            await _lock.WaitAsync();
            try
            {
                var before = State;
                var after = SiteState.Load(paths, media, baseUrl, before);
                // The CMS's own saves also wake the watcher. Identical files mean there is nothing to do.
                if (after.SameFiles(before))
                {
                    return false;
                }

                ids = [.. before.Pages.Keys.Union(after.Pages.Keys).Where(id =>
                    before.Pages.GetValueOrDefault(id)?.Hash != after.Pages.GetValueOrDefault(id)?.Hash)];
                Report(after);
                _state = after;
            }
            finally
            {
                _lock.Release();
            }

            Wake();
            Changed?.Invoke(new SiteChanged("disk", ids));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A file is still being copied in. Look again shortly.
            logger.LogDebug(e, "Site folder is busy");
            _settle?.Change(500, Timeout.Infinite);
            return false;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _stop.Cancel();
        _watcher?.Dispose();
        _settle?.Dispose();
    }

    private static string SourceOf(Page page) => $"---\n{page.FrontMatter}---\n{page.Body}";

    private static Page Compose(SiteState state, PageEdit edit, bool stamp = false)
    {
        var old = edit.Id is null ? null : state.Pages.GetValueOrDefault(edit.Id);
        old ??= new Page { Id = edit.NewId, FrontMatter = "", Body = "", Fields = [], Hash = "" };
        var fields = new Dictionary<string, object?>(edit.Fields);
        if (stamp)
        {
            fields["updated"] = DateTime.Now.ToString("yyyy-MM-dd");
        }

        return Page.Parse(edit.NewId, Encoding.UTF8.GetBytes(old.With(fields, edit.Body)));
    }

    private static void Validate(SiteState state, Page page)
    {
        if (page.Text("title").Trim().Length == 0)
        {
            throw new CmsException(CmsError.Invalid, "Add a title.", "title");
        }

        if (!state.Types.TryGetValue(page.Type, out var type))
        {
            throw new CmsException(CmsError.Invalid, $"There is no content type called '{page.Type}'.", "type");
        }

        if (page.Draft)
        {
            return;
        }

        var missing = type.Fields.FirstOrDefault(f => f.Required && page.Fields.GetValueOrDefault(f.Name) is null or "" or List<object?> { Count: 0 });
        if (missing is not null)
        {
            throw new CmsException(CmsError.Invalid, $"{missing.Label} is required before publishing.", missing.Name);
        }
    }

    private void KeepRevision(Page? page)
    {
        if (page is null)
        {
            return;
        }

        var folder = SafePath.Resolve(paths.Revisions, page.Id);
        Directory.CreateDirectory(folder);
        File.Copy(SafePath.Resolve(paths.Content, page.Id + ".md"), Path.Combine(folder, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.md"), overwrite: true);
        foreach (var old in Directory.GetFiles(folder, "*.md").OrderDescending().Skip(KeptRevisions))
        {
            File.Delete(old);
        }
    }

    private void Redirect(string from, string to)
    {
        var redirects = State.Config.Redirects.Where(r => r.Key != to)
            .ToDictionary(r => r.Key, r => (object?)(r.Value == from ? to : r.Value));
        redirects[from] = to;
        PatchConfig(new Dictionary<string, object?> { ["redirects"] = redirects });
    }

    private void Unpublish(Page page)
    {
        var bare = page.Url == "/" ? "index" : page.Url[1..];
        var numbered = page.Url == "/" ? "page/" : bare + "/page/";
        output.Remove(name => name == bare + ".html" || name == bare + ".md"
            || (page.Text("collection").Length > 0 && name.StartsWith(numbered)));
    }

    private void Wake() => _wake.Release();

    private async Task LoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await _wake.WaitAsync(_stop.Token);
                await PublishAllAsync();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Publishing failed. The previous version stays online.");
                await Task.Delay(1000);
                Wake();
            }
        }
    }

    private async Task PublishAllAsync()
    {
        var state = State;
        if (ReferenceEquals(state, _published))
        {
            return;
        }

        Parallel.ForEach(state.Media.Values, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, item =>
        {
            try
            {
                media.Prepare(item);
            }
            catch (Exception e) when (e is NetVips.VipsException or IOException)
            {
                logger.LogWarning("Could not prepare media/{Path}: {Reason}", item.Path, e.Message.Split('\n')[0]);
            }
        });

        var files = await SiteFiles.AllAsync(state);
        var kept = state.Broken.Select(id => Page.UrlOf(id)).SelectMany(u => new[] { OutputStore.HtmlName(u), Page.MarkdownUrlOf(u)[1..] }).ToHashSet();
        await _lock.WaitAsync();
        try
        {
            // A save finished while this was rendering. Its own wake-up will publish the newer state.
            if (!ReferenceEquals(state, _state))
            {
                Wake();
                return;
            }

            var count = output.Commit(files, kept.Contains);
            media.RemoveStale(state.Media);
            _published = state;
            logger.LogInformation("Published {Changed} changed files of {Total}", count, files.Count);
        }
        finally
        {
            _lock.Release();
        }
    }

    private void Report(SiteState state)
    {
        foreach (var problem in state.Problems)
        {
            logger.LogWarning("{Problem}", problem);
        }
    }
}
