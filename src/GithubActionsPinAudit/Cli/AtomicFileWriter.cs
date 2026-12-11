using System.Text;

namespace GithubActionsPinAudit.Cli;

/// <summary>
/// Writes a text file so that readers never see a partial result: content goes to a temporary file in the same
/// directory and replaces the target only after the write completed.
/// </summary>
internal static class AtomicFileWriter
{
    /// <summary>
    /// Creates the parent directory if needed, runs <paramref name="write"/> against a UTF-8 (no BOM) writer for a
    /// temporary file and then moves it over <paramref name="path"/>. If <paramref name="write"/> throws, the existing
    /// file is left untouched and the temporary file is deleted.
    /// </summary>
    /// <exception cref="IOException">The parent directory cannot be created, or the path is an existing directory.</exception>
    public static void Write(string path, Action<TextWriter> write)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(write);

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
        var committed = false;
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                write(writer);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, fullPath, overwrite: true);
            committed = true;
        }
        finally
        {
            if (!committed && File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }
}
