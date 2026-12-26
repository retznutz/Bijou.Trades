using System.Text;

namespace Bijou.Trades.Core.Storage;

/// <summary>Writes files so a reader or a crash never sees half of one.</summary>
public static class AtomicFile
{
    /// <summary>Writes text as UTF-8 without a byte order mark.</summary>
    public static void Write(string path, string text, bool ownerOnly = false) =>
        Write(path, Encoding.UTF8.GetBytes(text), ownerOnly);

    /// <summary>Writes to a temporary neighbour, then renames over the target.</summary>
    public static void Write(string path, byte[] bytes, bool ownerOnly = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (ownerOnly && !OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(temp, options))
            {
                stream.Write(bytes);
                // Accounts must survive a power cut; generated output can be rebuilt.
                stream.Flush(flushToDisk: ownerOnly);
            }

            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
