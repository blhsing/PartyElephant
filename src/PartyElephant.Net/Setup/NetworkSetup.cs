using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;

namespace PartyElephant.Net.Setup;

/// <summary>One action of the elevated setup, printable for dry runs.</summary>
public sealed record SetupAction(string Description, string? Command = null);

/// <summary>Parameters of the elevated setup (passed on the command line to the elevated process).</summary>
/// <param name="Program">Executable the firewall rules are scoped to (the server exe). Having an allow rule for the
/// program also stops Windows from showing its "allow access?" prompt, whose Cancel would add overriding block
/// rules. Null = rules apply to any program (ports + hotspot subnet only).</param>
public sealed record SetupParameters(string Address, int PortalPort, int UdpFirst, int UdpLast, int MaxClients, string StateDir,
    string? Program = null)
{
    public static SetupParameters From(NetworkOptions o) =>
        new(o.HotspotAddress, o.PortalPort, o.WebRtcUdpPortFirst, o.WebRtcUdpPortLast, o.SetupMaxClients, o.SetupStateDirectory,
            o.SetupFirewallProgram is "any" ? null : o.SetupFirewallProgram ?? Environment.ProcessPath);

    public string Subnet
    {
        get
        {
            var parts = Address.Split('.');
            return $"{parts[0]}.{parts[1]}.{parts[2]}.0/24";
        }
    }

    public string PortalRuleName => $"PartyElephant - captive portal (TCP {PortalPort})";
    public string WebRtcRuleName => $"PartyElephant - WebRTC (UDP {UdpFirst}-{UdpLast})";
}

/// <summary>
/// The one-time elevated setup: hosts.ics probe entries, inbound firewall rules for the hotspot subnet and,
/// optionally, the Mobile Hotspot peer limit. Records what it added in <see cref="SetupState"/>; uninstall
/// removes exactly that. Every step can be listed without running it (dry run).
/// </summary>
public static class NetworkSetup
{
    public const string IcsSettingsKey = @"SYSTEM\CurrentControlSet\Services\icssvc\Settings";
    public const string MaxPeersValue = "WifiMaxPeers";
    public const string FirewallRulePrefix = "PartyElephant - ";

    /// <summary>WebRTC rule remote scope: the subnets of all local interfaces, i.e. the game hotspot AND the upstream
    /// link (provider phone's hotspot, USB/Bluetooth tether), so the provider phone reaches the laptop directly.
    /// Still limited to the server exe and the UDP range. The portal rule stays on the game hotspot subnet only.</summary>
    public const string WebRtcRemote = "LocalSubnet";

    /// <summary>Setup version: 2 = WebRTC rule on LocalSubnet and no Windows/Firefox probe names in hosts.ics
    /// (1 = first version). A lower recorded version reports SetupDone=false and net.problem.setupOutdated.</summary>
    public const int CurrentSetupVersion = 2;

    public static bool IsElevated()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>True when setup ran and hosts.ics still has the exact current probe block.</summary>
    public static bool IsInstalled(NetworkOptions o)
    {
        var state = SetupState.Load(o.SetupStateDirectory);
        if (state is null) return false;
        var block = HostsIcsFile.ExtractBlock(HostsIcsFile.ReadOrNull());
        return block is not null && block == HostsIcsFile.BuildBlock(o.HotspotAddress) &&
               state.HostsIcsBlockHash == HostsIcsFile.BlockHash(block) &&
               state.FirewallScopeVersion >= CurrentSetupVersion;   // older install: run setup again (repair)
    }

    // ---------------------------------------------------------------- plan

    public static IReadOnlyList<SetupAction> PlanInstall(SetupParameters p)
    {
        var block = HostsIcsFile.BuildBlock(p.Address);
        var existing = HostsIcsFile.ReadOrNull();
        var actions = new List<SetupAction>();
        if (existing is not null && !File.Exists(HostsIcsFile.BackupPath))
            actions.Add(new($"Back up existing {HostsIcsFile.FilePath} to {HostsIcsFile.BackupPath}"));
        actions.Add(new($"Write {CaptiveProbes.Hosts.Count} probe entries → {p.Address} into {HostsIcsFile.FilePath} " +
                        $"({(existing is null ? "new file" : "marked block, rest of file kept")}):\n{block.TrimEnd()}"));
        foreach (var args in FirewallAddArgs(p))
            actions.Add(new("Firewall rule", "netsh " + Quote(args)));
        if (p.MaxClients > 0)
            actions.Add(new($@"Set HKLM\{IcsSettingsKey}\{MaxPeersValue} = {p.MaxClients} (DWORD; previous value recorded)"));
        actions.Add(new($"Record what was added in {SetupState.PathIn(p.StateDir)}"));
        return actions;
    }

    public static IReadOnlyList<SetupAction> PlanUninstall(SetupParameters p)
    {
        var state = SetupState.Load(p.StateDir);
        var actions = new List<SetupAction>
        {
            new($"Remove the PartyElephant block from {HostsIcsFile.FilePath}" +
                (state is { HostsIcsExistedBefore: false } ? " (delete the file if nothing else is left)" : "")),
        };
        var rules = state?.FirewallRules is { Count: > 0 } r ? r : [p.PortalRuleName, p.WebRtcRuleName];
        foreach (var name in rules)
            actions.Add(new("Delete firewall rule", "netsh " + Quote(FirewallDeleteArgs(name))));
        if (state is { MaxPeersApplied: true })
            actions.Add(new(state.MaxPeersHadValue
                ? $@"Restore HKLM\{IcsSettingsKey}\{MaxPeersValue} = {state.MaxPeersPrevious}"
                : $@"Delete HKLM\{IcsSettingsKey}\{MaxPeersValue}"));
        if (state?.HostsIcsBackup is { } b)
            actions.Add(new($"Delete the safety backup {b} (made by setup)"));
        actions.Add(new($"Delete {SetupState.PathIn(p.StateDir)}"));
        return actions;
    }

    public static IEnumerable<string[]> FirewallAddArgs(SetupParameters p)
    {
        string[] program = p.Program is { Length: > 0 } exe ? [$"program={exe}"] : [];
        yield return
        [
            "advfirewall", "firewall", "add", "rule", $"name={p.PortalRuleName}", "dir=in", "action=allow",
            "protocol=TCP", $"localport={p.PortalPort}", $"remoteip={p.Subnet}", "profile=any", "edge=no", .. program,
            "description=Party Elephant: phones on the game hotspot reach the captive portal (OS connectivity probes).",
        ];
        yield return
        [
            "advfirewall", "firewall", "add", "rule", $"name={p.WebRtcRuleName}", "dir=in", "action=allow",
            "protocol=UDP", $"localport={p.UdpFirst}-{p.UdpLast}", $"remoteip={WebRtcRemote}", "profile=any", "edge=no", .. program,
            "description=Party Elephant: direct WebRTC data channels from phones on the game hotspot and from the internet-provider phone on its own hotspot or tether (LocalSubnet).",
        ];
    }

    public static string[] FirewallDeleteArgs(string name) =>
        ["advfirewall", "firewall", "delete", "rule", $"name={name}"];

    // ---------------------------------------------------------------- apply (elevated)

    public static void Install(SetupParameters p, TextWriter log)
    {
        RequireElevation();
        var prior = SetupState.Load(p.StateDir);
        var state = new SetupState { InstalledUtc = DateTime.UtcNow, Address = p.Address };
        if (!Directory.Exists(p.StateDir)) { Directory.CreateDirectory(p.StateDir); state.StateDirCreated = true; }
        else state.StateDirCreated = prior?.StateDirCreated ?? false;

        // hosts.ics
        var existing = HostsIcsFile.ReadOrNull();
        state.HostsIcsExistedBefore = prior?.HostsIcsExistedBefore ?? existing is not null;
        state.HostsIcsBackup = prior?.HostsIcsBackup;
        if (existing is not null && prior is null && HostsIcsFile.ExtractBlock(existing) is null)
        {
            if (!File.Exists(HostsIcsFile.BackupPath))
            {
                File.Copy(HostsIcsFile.FilePath, HostsIcsFile.BackupPath);
                state.HostsIcsBackup = HostsIcsFile.BackupPath;
                log.WriteLine($"Backed up {HostsIcsFile.FilePath} → {HostsIcsFile.BackupPath}");
            }
        }
        var block = HostsIcsFile.BuildBlock(p.Address);
        File.WriteAllText(HostsIcsFile.FilePath, HostsIcsFile.WithBlock(existing, block), new System.Text.UTF8Encoding(false));
        state.HostsIcsBlockHash = HostsIcsFile.BlockHash(block);
        log.WriteLine($"Wrote {CaptiveProbes.Hosts.Count} probe entries to {HostsIcsFile.FilePath}");

        // firewall: replace our own rules of the same name (idempotent), then add
        foreach (var name in (prior?.FirewallRules ?? []).Concat([p.PortalRuleName, p.WebRtcRuleName]).Distinct())
            RunNetsh(FirewallDeleteArgs(name), log, ignoreFailure: true);
        foreach (var args in FirewallAddArgs(p))
            RunNetsh(args, log, ignoreFailure: false);
        state.FirewallRules = [p.PortalRuleName, p.WebRtcRuleName];
        state.FirewallScopeVersion = CurrentSetupVersion;
        state.WebRtcRemote = WebRtcRemote;
        state.PortalRemote = p.Subnet;

        // optional: Mobile Hotspot peer limit
        if (prior is { MaxPeersApplied: true })
        {
            state.MaxPeersApplied = true;
            state.MaxPeersHadValue = prior.MaxPeersHadValue;
            state.MaxPeersPrevious = prior.MaxPeersPrevious;
            state.MaxPeersValue = prior.MaxPeersValue;
        }
        if (p.MaxClients > 0)
        {
            using var key = Registry.LocalMachine.CreateSubKey(IcsSettingsKey, writable: true);
            if (!state.MaxPeersApplied)
            {
                var old = key.GetValue(MaxPeersValue);
                state.MaxPeersHadValue = old is int;
                state.MaxPeersPrevious = old is int i ? i : 0;
            }
            key.SetValue(MaxPeersValue, p.MaxClients, RegistryValueKind.DWord);
            state.MaxPeersApplied = true;
            state.MaxPeersValue = p.MaxClients;
            log.WriteLine($"Set {MaxPeersValue} = {p.MaxClients}");
        }

        state.Save(p.StateDir);
        log.WriteLine($"Recorded setup in {SetupState.PathIn(p.StateDir)}");
    }

    public static void Uninstall(SetupParameters p, TextWriter log)
    {
        RequireElevation();
        var state = SetupState.Load(p.StateDir);

        // hosts.ics: remove exactly our block
        var content = HostsIcsFile.ReadOrNull();
        if (content is not null && HostsIcsFile.ExtractBlock(content) is not null)
        {
            var rest = HostsIcsFile.WithoutBlock(content);
            var existedBefore = state?.HostsIcsExistedBefore ?? true;
            if (!existedBefore && string.IsNullOrWhiteSpace(rest))
            {
                File.Delete(HostsIcsFile.FilePath);
                log.WriteLine($"Deleted {HostsIcsFile.FilePath} (it did not exist before setup)");
            }
            else
            {
                File.WriteAllText(HostsIcsFile.FilePath, rest, new System.Text.UTF8Encoding(false));
                log.WriteLine($"Removed the PartyElephant block from {HostsIcsFile.FilePath}");
            }
        }
        // The backup was a safety copy only: restoring means removing our block, which keeps the lines Windows
        // ICS wrote since (it maintains DHCP-lease names in this file). Our block is gone now, so the backup goes too.
        if (state?.HostsIcsBackup is { } backup && File.Exists(backup) &&
            HostsIcsFile.ExtractBlock(HostsIcsFile.ReadOrNull()) is null)
        {
            File.Delete(backup);
            log.WriteLine($"Deleted backup {backup}");
        }

        // firewall: our rules only (recorded names, else the default names)
        var rules = state?.FirewallRules is { Count: > 0 } r ? r : [p.PortalRuleName, p.WebRtcRuleName];
        foreach (var name in rules.Where(n => n.StartsWith(FirewallRulePrefix, StringComparison.Ordinal)))
            RunNetsh(FirewallDeleteArgs(name), log, ignoreFailure: true);

        if (state is { MaxPeersApplied: true })
        {
            using var key = Registry.LocalMachine.OpenSubKey(IcsSettingsKey, writable: true);
            if (key is not null)
            {
                if (state.MaxPeersHadValue) key.SetValue(MaxPeersValue, state.MaxPeersPrevious, RegistryValueKind.DWord);
                else key.DeleteValue(MaxPeersValue, throwOnMissingValue: false);
                log.WriteLine($"Restored {MaxPeersValue}");
            }
        }

        var statePath = SetupState.PathIn(p.StateDir);
        if (File.Exists(statePath)) File.Delete(statePath);
        if (state is { StateDirCreated: true } && Directory.Exists(p.StateDir) &&
            !Directory.EnumerateFileSystemEntries(p.StateDir).Any())
        {
            Directory.Delete(p.StateDir);
            log.WriteLine($"Deleted empty folder {p.StateDir}");
        }
        log.WriteLine("Uninstall complete");
    }


    private static void RequireElevation()
    {
        if (!IsElevated()) throw new UnauthorizedAccessException("Network setup must run elevated");
    }

    private static void RunNetsh(string[] args, TextWriter log, bool ignoreFailure)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var proc = Process.Start(psi)!;
        var output = proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        log.WriteLine($"netsh {Quote(args)} → {proc.ExitCode} {output.Trim()}");
        if (proc.ExitCode != 0 && !ignoreFailure)
            throw new InvalidOperationException($"netsh failed ({proc.ExitCode}): {output.Trim()}");
    }

    public static string Quote(IEnumerable<string> args) =>
        string.Join(' ', args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));

    // ---------------------------------------------------------------- elevation

    /// <summary>Command line arguments for the elevated child (after any dll path).</summary>
    public static List<string> ChildArgs(string verb, SetupParameters p) =>
    [
        NetworkSetupCli.Switch, verb,
        "--address", p.Address, "--portal-port", p.PortalPort.ToString(),
        "--udp", $"{p.UdpFirst}-{p.UdpLast}", "--max-clients", p.MaxClients.ToString(),
        "--state-dir", p.StateDir,
        "--program", p.Program ?? "any",
    ];

    /// <summary>(file, args) to start the elevated setup with: this exe, or dotnet + entry dll.</summary>
    public static (string File, List<string> Args) ElevatedCommand(NetworkOptions o, string verb)
    {
        var args = ChildArgs(verb, SetupParameters.From(o));
        var exe = o.SetupExecutable ?? Environment.ProcessPath ?? throw new InvalidOperationException("No process path");
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase) &&
            System.Reflection.Assembly.GetEntryAssembly()?.Location is { Length: > 0 } dll)
            args.Insert(0, dll);
        return (exe, args);
    }

    /// <summary>Starts the setup elevated (UAC prompt) and waits. Returns false if the user declined or the
    /// setup failed. Runs in-process if already elevated.</summary>
    public static async Task<bool> RunElevatedAsync(NetworkOptions o, string verb, CancellationToken ct)
    {
        if (IsElevated())
        {
            var p = SetupParameters.From(o);
            using var log = NetworkSetupCli.OpenLog();
            try
            {
                if (verb == "uninstall") Uninstall(p, log); else Install(p, log);
                return true;
            }
            catch (Exception ex) { log.WriteLine(ex.ToString()); return false; }
        }

        var (file, args) = ElevatedCommand(o, verb);
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            Arguments = string.Join(' ', args.Select(QuoteArg)),
        };
        try
        {
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            await proc.WaitForExitAsync(ct);
            return proc.ExitCode == 0;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED: user said no to UAC
        {
            return false;
        }
    }

    /// <summary>Windows command-line quoting (CommandLineToArgvW rules).</summary>
    public static string QuoteArg(string a)
    {
        if (a.Length > 0 && a.IndexOfAny([' ', '\t', '"']) < 0) return a;
        var sb = new System.Text.StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in a)
        {
            if (c == '\\') { backslashes++; continue; }
            if (c == '"') { sb.Append('\\', backslashes * 2 + 1).Append('"'); backslashes = 0; continue; }
            sb.Append('\\', backslashes).Append(c); backslashes = 0;
        }
        sb.Append('\\', backslashes * 2).Append('"');
        return sb.ToString();
    }
}
