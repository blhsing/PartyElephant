// Placeholder for PartyElephant.exe in "-ServerOnly" installer builds (tools\build.ps1 -ServerOnly), used only until
// the Godot export exists. Compiled by build.ps1 with the .NET Framework compiler that ships with Windows
// (C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe), so it needs no extra runtime.
//
// It does NOT start the server or the hotspot. It shows where it is installed, whether the server is there, and the
// network setup status reported by the server (`PartyElephant.Server.exe --pe-net-setup status`, read-only, no
// elevation). It closes on WM_CLOSE like the real game, so the installer's "close the running game" path can be
// tested with it.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Party Elephant (installer test stub)")]
[assembly: System.Reflection.AssemblyProduct("Party Elephant")]
[assembly: System.Reflection.AssemblyCompany("Ben Hsing")]

internal static class StubGame
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new StubForm());
    }
}

internal sealed class StubForm : Form
{
    private readonly TextBox _box;

    public StubForm()
    {
        bool zh = Thread.CurrentThread.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        Text = zh ? "派對大象 Party Elephant（安裝程式測試用暫代程式）" : "派對大象 Party Elephant (installer test stub)";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        ClientSize = new Size(760, 460);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft JhengHei UI", 10f);

        var header = new Label
        {
            Dock = DockStyle.Top, Height = 64, Padding = new Padding(12, 8, 12, 0),
            BackColor = Color.FromArgb(150, 32, 92), ForeColor = Color.White,
            Text = zh
                ? "這是測試版安裝程式的暫代遊戲：真正的 Godot 遊戲尚未匯出。\r\n不會啟動伺服器或熱點。"
                : "This is the placeholder game of a test installer build: the Godot game was not exported yet.\r\nIt does not start the server or the hotspot.",
        };
        _box = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
            Font = new Font("Consolas", 9.5f), WordWrap = false,
        };
        var close = new Button { Text = zh ? "關閉" : "Close", Dock = DockStyle.Bottom, Height = 36 };
        close.Click += (s, e) => Close();
        Controls.Add(_box);
        Controls.Add(close);
        Controls.Add(header);
        Shown += (s, e) => ShowStatus();
    }

    private void ShowStatus()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string server = Path.Combine(dir, "server", "PartyElephant.Server.exe");
        string text = "Folder: " + dir + "\r\n" +
                      "Server: " + server + (File.Exists(server) ? "  (present)" : "  (MISSING)") + "\r\n\r\n";
        if (File.Exists(server))
        {
            try
            {
                var psi = new ProcessStartInfo(server, "--pe-net-setup status")
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(server),
                };
                using (var p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(30000)) output += "\r\n(timed out)";
                    text += "PartyElephant.Server.exe --pe-net-setup status  (exit " +
                            (p.HasExited ? p.ExitCode.ToString() : "?") + ")\r\n" + output.Replace("\n", "\r\n").Replace("\r\r", "\r");
                }
            }
            catch (Exception ex) { text += "Could not run the server: " + ex.Message; }
        }
        _box.Text = text;
        _box.SelectionStart = 0;
    }
}
