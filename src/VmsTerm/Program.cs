using VmsTerm.Core.Config;

namespace VmsTerm;

internal static class Program
{
    /// <summary>
    /// Aufruf:  VmsTerm.exe [benutzer@]host [-telnet] [-port N] [-term vt420]
    /// Ohne Argumente erscheint der Verbindungsdialog.
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show("Unerwarteter Fehler:\n\n" + e.Exception, "VmsTerm", MessageBoxButtons.OK, MessageBoxIcon.Error);

        var settings = AppSettings.Load();
        Application.Run(new MainForm(settings, ParseArgs(args)));
    }

    private static ConnectionProfile? ParseArgs(string[] args)
    {
        if (args.Length == 0) return null;
        var p = new ConnectionProfile();
        bool portSet = false;
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            switch (a.ToLowerInvariant())
            {
                case "-telnet" or "/telnet": p.Protocol = Protocol.Telnet; break;
                case "-ssh" or "/ssh": p.Protocol = Protocol.Ssh; break;
                case "-port" or "/port" when i + 1 < args.Length:
                    if (int.TryParse(args[++i], out var port)) { p.Port = port; portSet = true; }
                    break;
                case "-term" or "/term" when i + 1 < args.Length: p.TerminalType = args[++i]; break;
                case "-user" or "/user" when i + 1 < args.Length: p.User = args[++i]; break;
                default:
                    int at = a.IndexOf('@');
                    if (at > 0) { p.User = a[..at]; p.Host = a[(at + 1)..]; }
                    else p.Host = a;
                    break;
            }
        }
        if (!portSet) p.Port = p.Protocol == Protocol.Telnet ? 23 : 22;
        return string.IsNullOrEmpty(p.Host) ? null : p;
    }
}
