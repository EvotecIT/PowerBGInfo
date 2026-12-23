using System;
using System.Globalization;
using System.IO;

namespace PowerBGInfo.Cli;

/// <summary>
/// Writes what a run did to a text file, for scheduled tasks whose output nobody sees. The file is limited in size,
/// and a log that cannot be written never stops the wallpaper.
/// </summary>
internal sealed class RunLog {
    private const long MaximumBytes = 1024 * 1024;
    private readonly string _path;
    private bool _available = true;

    public RunLog(string path) {
        _path = Path.GetFullPath(path);
        try {
            // A drive root has no parent; writing to it then fails like any other folder.
            if (Path.GetDirectoryName(_path) is { } directory) Directory.CreateDirectory(directory);
            // One earlier file is kept, so a problem from the last days can still be looked up.
            if (File.Exists(_path) && new FileInfo(_path).Length > MaximumBytes) File.Move(_path, _path + ".old", overwrite: true);
        } catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) {
            Disable(problem);
        }
    }

    public void Write(string message) {
        if (!_available) return;
        var time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        try {
            File.AppendAllText(_path, $"{time} [{Environment.ProcessId}] {message}{Environment.NewLine}");
        } catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) {
            Disable(problem);
        }
    }

    private void Disable(Exception problem) {
        _available = false;
        Console.Error.WriteLine("Warning: The log file cannot be written: " + problem.Message);
    }
}
