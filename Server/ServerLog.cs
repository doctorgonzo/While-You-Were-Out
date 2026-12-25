using System.Text;

namespace WhileYouWereOut.Server;

/// <summary>
/// What the server's window says about the server itself, kept in a file beside the database, so there's something to read after it's gone.
/// It never has who's who in it: only the lines that are shown when the window doesn't say either. One that closed the way it should
/// ends by saying so, and one without that line was stopped by something else. (Issue 117)
/// </summary>
public sealed class ServerLog : IDisposable
{
    const string Ending = "closed properly";
    const int Kept = 30, KeptDays = 30;
    const long Most = 5_000_000; // bytes. Something that goes wrong a thousand times a second shouldn't fill the disk

    readonly object _gate = new();
    readonly FileStream _file;
    readonly Timer _alive;
    bool _closed;

    ServerLog(FileStream file)
    {
        _file = file;
        // The file's own time is when the server was last known to be up.
        _alive = new Timer(_ => StillHere(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    /// <summary>Starts a new one, and clears out the old. before is what became of the last server, if it didn't close the way it should. Null if the disk won't have it.</summary>
    public static ServerLog? Open(string folder, DateTime now, out string? before)
    {
        before = null;
        try
        {
            Directory.CreateDirectory(folder);
            var old = Directory.GetFiles(folder, "*.log").OrderByDescending(f => f, StringComparer.Ordinal).ToList();
            if (old.Count > 0) before = WhatHappened(old[0]);
            foreach (string gone in old.Where((f, i) => i >= Kept - 1 || now - File.GetLastWriteTime(f) > TimeSpan.FromDays(KeptDays)))
            {
                try
                {
                    File.Delete(gone);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Somebody's reading it. It goes next time.
                }
            }
            return new ServerLog(new FileStream(Path.Combine(folder, $"{now:yyyy-MM-dd HH.mm.ss.fff}.log"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null; // the server does without
        }
    }

    static string? WhatHappened(string path)
    {
        string last = "";
        using (var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
            while (reader.ReadLine() is { } line)
                if (line.Length > 0) last = line;
        if (last.EndsWith(Ending)) return null;
        return $"the last server never closed properly. It was up until about {File.GetLastWriteTime(path):yyyy-MM-dd HH:mm}, and the last it said is in {path}";
    }

    public void Write(string line)
    {
        lock (_gate)
        {
            if (_closed || _file.Length > Most) return;
            Put(line);
        }
    }

    void Put(string line)
    {
        try
        {
            _file.Write(Encoding.UTF8.GetBytes(line + "\n"));
            _file.Flush();
        }
        catch (IOException)
        {
            // The disk's full. The window still has it.
        }
    }

    void StillHere()
    {
        lock (_gate)
        {
            if (_closed) return;
            try
            {
                File.SetLastWriteTime(_file.SafeFileHandle, DateTime.Now);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // It's only so it's known when, if this goes wrong.
            }
        }
    }

    /// <summary>The last line, which is how the next one knows this one meant to stop.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_closed) return;
            _closed = true;
            Put($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} | SYS   | {Ending}");
            _alive.Dispose();
            _file.Dispose();
        }
    }
}
