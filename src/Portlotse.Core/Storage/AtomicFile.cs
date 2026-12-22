namespace Portlotse.Core.Storage;

/// <summary>Writes files so that a crash leaves either the old or the new content, never a partial file.</summary>
public static class AtomicFile
{
    /// <summary>Creates the directory if necessary, writes a temporary file and moves it over <paramref name="path"/>.</summary>
    public static void WriteAllText(string path, string content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        var temporary = path + ".tmp";
        File.WriteAllText(temporary, content);
        File.Move(temporary, path, overwrite: true);
    }
}
