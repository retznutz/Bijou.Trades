using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bijou.Trades.Core.Storage;
using Bijou.Trades.Core.Users;
using Bijou.Trades.Server;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Bijou.Trades.Tests;

public sealed class ServerTests : IDisposable
{
    private const string Password = "correct horse battery";
    private readonly string _root = Directory.CreateTempSubdirectory("cms-server-").FullName;
    private readonly WebApplicationFactory<Program> _app;

    public ServerTests() => _app = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseSetting("Cms:Root", _root).UseEnvironment("Development"));

    public void Dispose()
    {
        _app.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task Everything_but_the_front_door_needs_a_session()
    {
        var visitor = await ClientAsync();
        foreach (var path in new[] { "pages", "page?url=/", "types", "media", "users", "settings", "events" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync("/_cms/api/" + path)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsJsonAsync("/_cms/api/page", new { newId = "x", fields = new { } })).StatusCode);
    }

    [Fact]
    public async Task Setup_needs_the_code_and_works_once()
    {
        var client = await ClientAsync();
        var wrong = await client.PostAsJsonAsync("/_cms/api/setup", new { code = "GUESS", userName = "eve", password = Password });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        var weak = await SetupAsync(client, "short");
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SetupAsync(client)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SetupAsync(await ClientAsync())).StatusCode);

        var file = Path.Combine(_root, "data", "users.json");
        Assert.DoesNotContain(Password, File.ReadAllText(file));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }
    }

    [Fact]
    public async Task Writes_need_the_csrf_token()
    {
        var client = await ClientAsync();
        await SetupAsync(client);
        client.DefaultRequestHeaders.Remove("X-CSRF-Token");
        var response = await client.PostAsJsonAsync("/_cms/api/page", new { newId = "x", fields = new { title = "X" } });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/x")).StatusCode);
    }

    [Fact]
    public async Task Edit_preview_save_and_conflict()
    {
        var client = await ClientAsync();
        await SetupAsync(client);
        await RefreshAsync(client);
        var page = await client.GetFromJsonAsync<JsonElement>("/_cms/api/page?url=/about");
        var edit = new { id = "about", newId = "about", fields = new { title = "Changed" }, baseHash = page.GetProperty("hash").GetString() };
        var preview = await (await client.PostAsJsonAsync("/_cms/api/preview", edit)).Content.ReadAsStringAsync();
        Assert.Contains("data-cms-field=\"title\">Changed", preview);
        Assert.Contains("data-cms-line=", preview);
        Assert.DoesNotContain("cmsVisitor", preview);
        Assert.DoesNotContain("Changed", await client.GetStringAsync("/about"));

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/_cms/api/page", edit)).StatusCode);
        Assert.Contains("<h1>Changed</h1>", await client.GetStringAsync("/about"));
        Assert.Contains("# Changed", await client.GetStringAsync("/about.md"));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/_cms/api/page", edit)).StatusCode);
    }

    [Fact]
    public async Task Named_addresses_are_checked_and_saved()
    {
        var client = await ClientAsync();
        await SetupAsync(client);
        await RefreshAsync(client);
        var settings = (await client.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>("/_cms/api/settings"))!;
        async Task<HttpStatusCode> Save(string name, string address)
        {
            settings["links"] = new System.Text.Json.Nodes.JsonObject { [name] = address };
            return (await client.PutAsJsonAsync("/_cms/api/settings", settings)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.BadRequest, await Save("https", "https://a.example"));
        Assert.Equal(HttpStatusCode.BadRequest, await Save("shop", "javascript:alert(1)"));
        Assert.Equal(HttpStatusCode.BadRequest, await Save("shop", "a.example"));
        Assert.Equal(HttpStatusCode.NoContent, await Save("contact", "mailto:hello@a.example"));
        Assert.Equal(HttpStatusCode.NoContent, await Save("shop", "https://a.example"));
        settings = (await client.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>("/_cms/api/settings"))!;
        Assert.Equal("{\"shop\":\"https://a.example\"}", settings["links"]!.ToJsonString());
    }

    [Fact]
    public async Task Video_in_the_theme_is_sent_in_parts()
    {
        Directory.CreateDirectory(Path.Combine(_root, "site", "theme", "assets"));
        await File.WriteAllBytesAsync(Path.Combine(_root, "site", "theme", "assets", "clip.mp4"), [0, 1, 2, 3, 4, 5]);
        await File.WriteAllTextAsync(Path.Combine(_root, "site", "site.yml"), "name: Clips\n");
        var client = await ClientAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, "/assets/clip.mp4?v=1");
        request.Headers.Range = new(2, 3);
        var part = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal("video/mp4", part.Content.Headers.ContentType!.MediaType);
        Assert.Equal(new byte[] { 2, 3 }, await part.Content.ReadAsByteArrayAsync());
        Assert.Contains("immutable", part.Headers.CacheControl!.ToString());
        Assert.Equal(6, (await client.GetByteArrayAsync("/assets/clip.mp4")).Length);
    }

    [Fact]
    public async Task Later_pages_of_a_list_open_the_list_in_the_editor()
    {
        var client = await ClientAsync();
        await SetupAsync(client);
        var page = await client.GetFromJsonAsync<JsonElement>("/_cms/api/page?url=/articles/page/2");
        Assert.Equal("articles/index", page.GetProperty("id").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/_cms/api/page?url=/about/page/2")).StatusCode);
    }

    [Fact]
    public async Task Editors_cannot_administer_and_role_changes_end_sessions()
    {
        var admin = await ClientAsync();
        await SetupAsync(admin);
        await RefreshAsync(admin);
        var created = await (await admin.PostAsJsonAsync("/_cms/api/users", new { userName = "ed", role = "Editor", password = Password })).Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetString();

        var editor = await ClientAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await editor.PostAsJsonAsync("/_cms/api/login", new { userName = "ED", password = Password })).StatusCode);
        await RefreshAsync(editor);
        Assert.Equal(HttpStatusCode.OK, (await editor.GetAsync("/_cms/api/pages")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("/_cms/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PutAsJsonAsync("/_cms/api/types/x", new { label = "X" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/_cms/api/users/{id}", new { password = Password + "2" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await editor.GetAsync("/_cms/api/pages")).StatusCode);

        var me = (await admin.GetFromJsonAsync<JsonElement>("/_cms/api/session")).GetProperty("user").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync($"/_cms/api/users/{me}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/_cms/api/users/{me}", new { role = "Editor" })).StatusCode);
    }

    [Fact]
    public async Task Repeated_wrong_passwords_lock_the_account()
    {
        var client = await ClientAsync();
        await SetupAsync(client);
        var other = await ClientAsync();
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync("/_cms/api/login", new { userName = "admin", password = "wrong" + i })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync("/_cms/api/login", new { userName = "admin", password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await other.PostAsJsonAsync("/_cms/api/login", new { userName = "admin", password = Password })).StatusCode);
    }

    [Fact]
    public async Task Accounts_survive_many_writes_at_once()
    {
        var store = new FileUserStore(new CmsPaths(Path.Combine(_root, "s"), Path.Combine(_root, "d"), Path.Combine(_root, "o")));
        await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Task.Run(() =>
            store.CreateAsync(new CmsUser { UserName = $"u{i}", NormalizedUserName = $"U{i}", Role = CmsUser.Admin }, default))));
        Assert.Equal(40, new FileUserStore(new CmsPaths(Path.Combine(_root, "s"), Path.Combine(_root, "d"), Path.Combine(_root, "o"))).Users.Count());
    }

    [Fact]
    public async Task Format_follows_the_client_and_etags_do_not_cross()
    {
        var client = await ClientAsync();
        async Task<HttpResponseMessage> Get(string? accept, string? agent, string? etag = null, string path = "/about")
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (accept is not null) request.Headers.TryAddWithoutValidation("Accept", accept);
            if (agent is not null) request.Headers.TryAddWithoutValidation("User-Agent", agent);
            if (etag is not null) request.Headers.TryAddWithoutValidation("If-None-Match", etag);
            return await client.SendAsync(request);
        }

        const string browser = "text/html,application/xhtml+xml,*/*;q=0.8";
        var html = await Get(browser, null);
        Assert.Equal("text/html", html.Content.Headers.ContentType!.MediaType);
        Assert.Contains("Accept", html.Headers.Vary);
        Assert.Equal("text/markdown", (await Get("text/markdown", null)).Content.Headers.ContentType!.MediaType);
        Assert.Equal("text/html", (await Get("text/markdown", "Googlebot/2.1")).Content.Headers.ContentType!.MediaType);
        var bot = await Get(null, "GPTBot/1.3", html.Headers.ETag!.Tag);
        Assert.Equal((HttpStatusCode.OK, "text/markdown"), (bot.StatusCode, bot.Content.Headers.ContentType!.MediaType));
        Assert.Equal(HttpStatusCode.NotModified, (await Get(browser, null, html.Headers.ETag!.Tag)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Get(browser, null, bot.Headers.ETag!.Tag)).StatusCode);
        Assert.Contains("rel=\"canonical\"", (await Get(null, null, path: "/about.md")).Headers.GetValues("Link").Single());
    }

    private async Task<HttpClient> ClientAsync()
    {
        var client = _app.CreateClient(new() { AllowAutoRedirect = false });
        await RefreshAsync(client);
        return client;
    }

    private static async Task RefreshAsync(HttpClient client)
    {
        var session = await client.GetFromJsonAsync<JsonElement>("/_cms/api/session");
        client.DefaultRequestHeaders.Remove("X-CSRF-Token");
        client.DefaultRequestHeaders.Add("X-CSRF-Token", session.GetProperty("csrf").GetString());
    }

    private Task<HttpResponseMessage> SetupAsync(HttpClient client, string password = Password) => client.PostAsJsonAsync("/_cms/api/setup",
        new { code = _app.Services.GetRequiredService<SetupCode>().Value, userName = "admin", password });
}
