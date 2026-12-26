using Bijou.Trades.Core.Storage;

namespace Bijou.Trades.Server;

/// <summary>Gives a new installation something to look at.</summary>
public static class StarterSite
{
    /// <summary>Copies the starter when the site folder has no settings and no content.</summary>
    public static void CopyIfEmpty(CmsPaths paths, string starter)
    {
        if (File.Exists(paths.Config) || Directory.EnumerateFiles(paths.Content, "*", SearchOption.AllDirectories).Any() || !Directory.Exists(starter))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(starter, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(paths.Site, Path.GetRelativePath(starter, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: false);
        }
    }
}
