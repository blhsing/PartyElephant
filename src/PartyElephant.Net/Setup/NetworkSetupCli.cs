namespace PartyElephant.Net.Setup;

/// <summary>
/// Command-line entry of the elevated setup, hosted by PartyElephant.Server.exe:
/// <code>PartyElephant.Server.exe --pe-net-setup install|uninstall|status|plan|restore-hotspot [--dry-run] [--address 192.168.137.1]
///     [--portal-port 80] [--udp 47810-47899] [--max-clients 0] [--state-dir DIR]</code>
/// <c>install</c>/<c>uninstall</c> need elevation (the game starts them with a UAC prompt); <c>--dry-run</c>,
/// <c>plan</c> and <c>status</c> do not and change nothing.
/// Program.cs calls <see cref="TryRun"/> first thing and exits with its code when it returns non-null.
/// </summary>
public static class NetworkSetupCli
{
    public const string Switch = "--pe-net-setup";

    public static int? TryRun(string[] args)
    {
        var i = Array.IndexOf(args, Switch);
        if (i < 0) return null;
        return Run(args[(i + 1)..], Console.Out);
    }

    public static int Run(string[] args, TextWriter output)
    {
        if (args.Length == 0) { output.WriteLine(Usage); return 2; }
        var verb = args[0].ToLowerInvariant();
        var o = new NetworkOptions();
        var dryRun = false;
        try
        {
            for (var k = 1; k < args.Length; k++)
            {
                string Next() => k + 1 < args.Length ? args[++k] : throw new ArgumentException($"{args[k]} needs a value");
                switch (args[k])
                {
                    case "--dry-run": dryRun = true; break;
                    case "--address": o.HotspotAddress = Next(); break;
                    case "--portal-port": o.PortalPort = int.Parse(Next()); break;
                    case "--max-clients": o.SetupMaxClients = int.Parse(Next()); break;
                    case "--state-dir": o.SetupStateDirectory = Next(); break;
                    case "--program": o.SetupFirewallProgram = Next(); break;
                    case "--udp":
                        var r = Next().Split('-');
                        o.WebRtcUdpPortFirst = int.Parse(r[0]);
                        o.WebRtcUdpPortLast = int.Parse(r.Length > 1 ? r[1] : r[0]);
                        break;
                    default: throw new ArgumentException($"Unknown option {args[k]}");
                }
            }
            if (!System.Net.IPAddress.TryParse(o.HotspotAddress, out _)) throw new ArgumentException("Bad --address");
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            output.WriteLine(ex.Message);
            output.WriteLine(Usage);
            return 2;
        }

        var p = SetupParameters.From(o);
        switch (verb)
        {
            case "status":
                output.WriteLine($"Elevated: {NetworkSetup.IsElevated()}");
                output.WriteLine($"Installed (current probe block present): {NetworkSetup.IsInstalled(o)}");
                output.WriteLine($"State file: {SetupState.PathIn(p.StateDir)} exists={File.Exists(SetupState.PathIn(p.StateDir))}");
                output.WriteLine($"hosts.ics: {HostsIcsFile.FilePath} exists={File.Exists(HostsIcsFile.FilePath)}");
                return 0;
            case "restore-hotspot":
                // Not elevated: puts the user's own Mobile Hotspot settings back after a killed game run.
                var backup = Hotspot.UserHotspotBackup.Load();
                if (backup is null) { output.WriteLine("Nothing to restore."); return 0; }
                if (dryRun)
                {
                    output.WriteLine($"DRY RUN — would restore SSID '{backup.Ssid}', band {backup.Band}, on={backup.WasOn}, " +
                                     $"idle timeout={backup.IdleTimeoutWasEnabled}");
                    return 0;
                }
                try
                {
                    Hotspot.UserHotspotBackup.RestoreAsync(o).GetAwaiter().GetResult();
                    output.WriteLine($"Restored the Mobile Hotspot settings (SSID '{backup.Ssid}').");
                    return 0;
                }
                catch (Exception ex) { output.WriteLine("FAILED: " + ex.Message); return 1; }
            case "plan":
                dryRun = true;
                goto case "install";
            case "install":
            case "uninstall":
                if (dryRun)
                {
                    output.WriteLine($"DRY RUN — {verb}, nothing is changed. Steps:");
                    foreach (var a in verb == "uninstall" ? NetworkSetup.PlanUninstall(p) : NetworkSetup.PlanInstall(p))
                        output.WriteLine("- " + a.Description + (a.Command is null ? "" : "\n    " + a.Command));
                    return 0;
                }
                if (!NetworkSetup.IsElevated())
                {
                    output.WriteLine("Must run elevated (the game starts this with a UAC prompt).");
                    return 3;
                }
                using (var log = OpenLog())
                {
                    var tee = new TeeWriter(log, output);
                    try
                    {
                        if (verb == "install") NetworkSetup.Install(p, tee); else NetworkSetup.Uninstall(p, tee);
                        return 0;
                    }
                    catch (Exception ex)
                    {
                        tee.WriteLine("FAILED: " + ex);
                        return 1;
                    }
                }
            default:
                output.WriteLine(Usage);
                return 2;
        }
    }

    public const string Usage =
        "Usage: --pe-net-setup install|uninstall|status|plan|restore-hotspot [--dry-run] [--address IP] [--portal-port N] " +
        "[--udp FIRST-LAST] [--max-clients N] [--state-dir DIR]";

    /// <summary>Setup log in %LOCALAPPDATA%\PartyElephant\logs (the elevated child runs as the same user).</summary>
    internal static StreamWriter OpenLog()
    {

        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PartyElephant", "logs");
        Directory.CreateDirectory(dir);
        var w = new StreamWriter(Path.Combine(dir, "network-setup.log"), append: true) { AutoFlush = true };
        w.WriteLine($"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===");
        return w;
    }

    private sealed class TeeWriter(TextWriter a, TextWriter b) : TextWriter
    {
        public override System.Text.Encoding Encoding => a.Encoding;
        public override void Write(char value) { a.Write(value); b.Write(value); }
        public override void WriteLine(string? value) { a.WriteLine(value); b.WriteLine(value); }
    }
}
