using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace WhileYouWereOut.Server;

/// <summary>
/// Works out the address to give your friends. On the same network, that's this PC's own address. For anyone further
/// away it starts Cloudflare's tunnel program, which comes in the same folder as the server. A quick tunnel needs no
/// account, and gets a new address every time it starts. The tunnel never outlives the server, however the server ends.
/// </summary>
public static partial class Tunnel
{
    static Process? _running;
    static nint _job;

    /// <summary>The addresses on this PC that other computers on the same network can use.</summary>
    public static List<string> Nearby(int port)
    {
        var found = new List<string>();
        try
        {
            foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var details = card.GetIPProperties();
                if (details.GatewayAddresses.Count == 0) continue; // not one that leads anywhere
                foreach (var address in details.UnicastAddresses)
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address.Address)) found.Add($"http://{address.Address}:{port}");
            }
        }
        catch (NetworkInformationException)
        {
        }
        return found;
    }

    /// <summary>
    /// Starts a quick tunnel to this server, and says its address once there is one. If the tunnel dies it's started
    /// again, with whatever new address that gets. False if the tunnel program isn't here.
    /// </summary>
    public static bool Open(string folder, string scratch, int port, Action<string> found, Action lost, CancellationToken stopping)
    {
        string? program = new[] { Path.Combine(folder, "cloudflared.exe"), Path.Combine(folder, "cloudflared") }.FirstOrDefault(File.Exists) ?? OnPath("cloudflared.exe") ?? OnPath("cloudflared");
        if (program == null) return false;
        // Somebody who already uses Cloudflare has settings of their own for it, which would send this tunnel somewhere else. It gets empty ones.
        string settings = Path.Combine(scratch, "tunnel.yml");
        try
        {
            Directory.CreateDirectory(scratch);
            File.WriteAllText(settings, "# Empty on purpose. The server starts its tunnel with this, so no other Cloudflare settings on this PC get in the way.\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        stopping.Register(Close);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Close();
        return Start(program, settings, port, found, lost, stopping);
    }

    static bool Start(string program, string settings, int port, Action<string> found, Action lost, CancellationToken stopping)
    {
        try
        {
            var start = new ProcessStartInfo(program) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string word in new[] { "tunnel", "--config", settings, "--no-autoupdate", "--url", $"http://localhost:{port}" }) start.ArgumentList.Add(word);
            var tunnel = Process.Start(start);
            if (tunnel == null) return false;
            _running = tunnel;
            TieTo(tunnel);
            bool said = false;
            void Read(object _, DataReceivedEventArgs line)
            {
                if (said || line.Data == null || Address().Match(line.Data) is not { Success: true } match) return;
                said = true;
                found(match.Value);
            }
            tunnel.ErrorDataReceived += Read;
            tunnel.OutputDataReceived += Read;
            tunnel.Exited += async (_, _) =>
            {
                if (stopping.IsCancellationRequested) return;
                lost();
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(15), stopping);
                    while (!Start(program, settings, port, found, lost, stopping))
                    {
                        Terminal.Say("WARN", "address     the tunnel wouldn't start. Trying again in a minute", Shade.Warn);
                        await Task.Delay(TimeSpan.FromMinutes(1), stopping);
                    }
                }
                catch (OperationCanceledException)
                {
                }
            };
            tunnel.EnableRaisingEvents = true; // last, or it could be gone already with nobody told
            tunnel.BeginErrorReadLine();
            tunnel.BeginOutputReadLine();
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return false;
        }
    }

    static void Close()
    {
        try
        {
            if (_running is { HasExited: false } tunnel) tunnel.Kill();
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }

    /// <summary>
    /// Has Windows end the tunnel when the server goes, even if the server's killed with no chance to tidy up. Otherwise a
    /// closed server would leave its address open, pointing at nothing.
    /// </summary>
    static void TieTo(Process tunnel)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            if (_job == 0)
            {
                _job = CreateJobObject(0, null);
                var limits = new ExtendedLimits { Basic = new BasicLimits { LimitFlags = 0x2000 } }; // kill on job close
                int size = Marshal.SizeOf<ExtendedLimits>();
                nint copy = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(limits, copy, false);
                    SetInformationJobObject(_job, 9, copy, (uint)size);
                }
                finally
                {
                    Marshal.FreeHGlobal(copy);
                }
            }
            AssignProcessToJobObject(_job, tunnel.Handle);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or EntryPointNotFoundException)
        {
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IoCounters
    {
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadTransfers, WriteTransfers, OtherTransfers;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateJobObject(nint security, string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(nint job, int kind, nint info, uint length);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(nint job, nint process);

    static string? OnPath(string name) => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(folder => Path.Combine(folder.Trim('"'), name)).FirstOrDefault(File.Exists);

    [GeneratedRegex(@"https://[a-z0-9-]+\.trycloudflare\.com")] private static partial Regex Address();
}
