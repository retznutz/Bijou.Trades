namespace Bijou.Trades.Core.Storage;

/// <summary>Where the site source, private data and generated output live.</summary>
public sealed class CmsPaths
{
    /// <summary>Creates the folder set, making the private data folder owner-only.</summary>
    public CmsPaths(string site, string data, string output)
    {
        Site = Path.GetFullPath(site);
        Data = Path.GetFullPath(data);
        Output = Path.GetFullPath(output);
        foreach (var folder in new[] { Content, Types, Media, Theme, Output, Revisions, Keys })
        {
            Directory.CreateDirectory(folder);
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Data, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Everything an author owns: content, types, media, theme.</summary>
    public string Site { get; }

    /// <summary>Accounts, keys and revisions. Never served.</summary>
    public string Data { get; }

    /// <summary>Generated files. Safe to delete.</summary>
    public string Output { get; }

    /// <summary>Site settings file.</summary>
    public string Config => Path.Combine(Site, "site.yml");

    /// <summary>Markdown source files.</summary>
    public string Content => Path.Combine(Site, "content");

    /// <summary>Content type definitions.</summary>
    public string Types => Path.Combine(Site, "types");

    /// <summary>Original media files with their description files.</summary>
    public string Media => Path.Combine(Site, "media");

    /// <summary>Templates and theme assets.</summary>
    public string Theme => Path.Combine(Site, "theme");

    /// <summary>Web-ready media.</summary>
    public string OutputMedia => Path.Combine(Output, "media");

    /// <summary>Earlier versions of saved pages.</summary>
    public string Revisions => Path.Combine(Data, "revisions");

    /// <summary>Session encryption keys.</summary>
    public string Keys => Path.Combine(Data, "keys");

    /// <summary>Accounts file.</summary>
    public string Users => Path.Combine(Data, "users.json");
}
