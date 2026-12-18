using System.Text.Json;
using System.Text.Json.Serialization;
using VmsTerm.Core.Input;
using VmsTerm.Core.Terminal;

namespace VmsTerm.Core.Config;

public enum Protocol { Ssh, Telnet }

public sealed class ConnectionProfile
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;
    public Protocol Protocol { get; set; } = Protocol.Ssh;
    public string User { get; set; } = "";
    public string TerminalType { get; set; } = "vt420";

    public string DisplayName => string.IsNullOrEmpty(User) ? Host : $"{User}@{Host}";

    public ConnectionProfile Clone() => (ConnectionProfile)MemberwiseClone();
}

/// <summary>Farbschema. Gespeichert wird der Name; neue Werte nur hinten anfügen.</summary>
public enum ColorScheme
{
    WhiteOnBlack, GreenOnBlack, AmberOnBlack, BlackOnWhite,
    Campbell, SolarizedDark, SolarizedLight, Dracula, Nord, GruvboxDark, OneDark, Monokai, TomorrowNight, WhiteOnBlue,
}

public sealed class AppSettings
{
    public List<ConnectionProfile> RecentConnections { get; set; } = new();
    public List<KeyBinding>? KeyBindings { get; set; }

    public string FontFamily { get; set; } = "Consolas";
    public ColorScheme Colors { get; set; } = ColorScheme.WhiteOnBlack;
    /// <summary>Farbige Darstellung von fett, unterstrichen, invers und Cursor.</summary>
    public Highlights Highlights { get; set; } = new();
    public int Rows { get; set; } = 24;
    public int ScrollbackLines { get; set; } = 5000;
    /// <summary>Gelöschte Bildschirme (z. B. alte Masken) im Scrollback behalten.</summary>
    public bool ScrollbackOnErase { get; set; } = true;
    /// <summary>Von Masken übrig gebliebene Attribute (z. B. invers) am Prompt zurücksetzen.</summary>
    public bool ResetAttributesAtPrompt { get; set; } = true;
    public bool CopyOnSelect { get; set; } = true;
    public bool RightClickPastes { get; set; } = true;
    public bool BlinkingCursor { get; set; } = true;
    /// <summary>Pause in ms zwischen Blöcken beim Einfügen (Schutz vor Überlauf des VMS-Typeahead-Puffers).</summary>
    public int PasteDelayMs { get; set; } = 15;
    public int PasteChunkSize { get; set; } = 64;

    /// <summary>Bekannte SSH-Host-Schlüssel: "host:port" → SHA256-Fingerprint.</summary>
    public Dictionary<string, string> KnownHosts { get; set; } = new();

    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    [JsonIgnore]
    public KeyMap KeyMap { get; set; } = KeyMap.CreateDefault();

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VmsTerm", "settings.json");

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        AppSettings s;
        try
        {
            s = Read(path) ?? Normalize(new AppSettings());
        }
        catch (Exception)
        {
            // Defekte Datei: mit Standardwerten weitermachen, Datei sichern
            try { File.Copy(path, path + ".defekt", overwrite: true); } catch { /* egal */ }
            s = Normalize(new AppSettings());
        }
        return s;
    }

    /// <summary>Liest die Datei; null, wenn es sie nicht gibt. Defekte oder gesperrte Dateien lösen eine Ausnahme aus.</summary>
    private static AppSettings? Read(string path) => Locked(() =>
        File.Exists(path) && JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) is { } s
            ? Normalize(s)
            : null);

    private static AppSettings Normalize(AppSettings s)
    {
        s.RecentConnections ??= new();
        s.KnownHosts ??= new();
        s.KeyMap = KeyMap.FromBindings(s.KeyBindings);
        s.Highlights ??= new Highlights();
        s.Rows = Math.Clamp(s.Rows, 6, 72);
        s.ScrollbackLines = Math.Clamp(s.ScrollbackLines, 0, 100000);
        return s;
    }

    /// <summary>
    /// Der zuletzt gespeicherte Stand, auch wenn ihn ein anderes VmsTerm-Fenster geschrieben hat.
    /// Lässt sich die Datei nicht lesen, gelten die eigenen Werte.
    /// </summary>
    public AppSettings LoadCurrent(string? path = null)
    {
        try { return Read(path ?? DefaultPath) ?? this; }
        catch (Exception) { return this; }
    }

    /// <summary>Übernimmt Verbindungen und Host-Schlüssel, die andere Fenster inzwischen gespeichert haben.</summary>
    public void RefreshConnections(string? path = null)
    {
        var current = LoadCurrent(path);
        RecentConnections = current.RecentConnections;
        KnownHosts = current.KnownHosts;
    }

    /// <summary>
    /// Ändert diese Einstellungen und trägt dieselbe Änderung in die Datei ein. Alles andere in der Datei bleibt,
    /// wie es ist, damit sich mehrere gleichzeitig laufende Fenster nicht gegenseitig überschreiben.
    /// </summary>
    public void Update(Action<AppSettings> change, string? path = null)
    {
        path ??= DefaultPath;
        change(this);
        Locked(() =>
        {
            AppSettings target;
            // Nur bei fehlender oder defekter Datei den eigenen Stand schreiben. Ist sie bloß gesperrt,
            // schlägt das Speichern fehl, statt fremde Änderungen zu verwerfen.
            try { target = Read(path) ?? this; }
            catch (JsonException) { target = this; }
            if (!ReferenceEquals(target, this)) change(target);
            target.Save(path);
            return true;
        });
    }

    /// <summary>Führt einen Dateizugriff aus, während kein anderes VmsTerm-Fenster zugreift.</summary>
    private static T Locked<T>(Func<T> action)
    {
        using var mutex = new Mutex(false, "VmsTerm.settings");
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(5)))
                throw new IOException("Die Einstellungsdatei wird gerade von einem anderen VmsTerm-Fenster benutzt.");
        }
        catch (AbandonedMutexException) { /* anderes Fenster abgestürzt; die Sperre gehört jetzt uns */ }
        try { return action(); }
        finally { mutex.ReleaseMutex(); }
    }

    public void Save(string? path = null) => Locked(() =>
    {
        path ??= DefaultPath;
        KeyBindings = KeyMap.Bindings.ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
        File.Move(tmp, path, overwrite: true);
        return true;
    });

    public void AddRecent(ConnectionProfile p)
    {
        RecentConnections.RemoveAll(r =>
            string.Equals(r.Host, p.Host, StringComparison.OrdinalIgnoreCase) &&
            r.Port == p.Port && r.Protocol == p.Protocol &&
            string.Equals(r.User, p.User, StringComparison.OrdinalIgnoreCase));
        RecentConnections.Insert(0, p.Clone());
        if (RecentConnections.Count > 15) RecentConnections.RemoveRange(15, RecentConnections.Count - 15);
    }
}
