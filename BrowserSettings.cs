using System.Text.Json;

namespace NebulaLite;

public sealed class BrowserSettings
{
    public string Theme { get; set; } = "Oscuro";
    public string Accent { get; set; } = "#9B83FF";
    public string SearchEngine { get; set; } = "DuckDuckGo";
    public string HomePage { get; set; } = "nebula://inicio";
    public int Zoom { get; set; } = 100;
    // Persistent per-site zoom percentages, keyed by normalized host (e.g. youtube.com = 80).
    public Dictionary<string, int> SiteZooms { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool CompactMode { get; set; } = true;
    // Lightweight interface motion: hover transitions, tab feedback and page entrance.
    public bool EnableAnimations { get; set; } = true;
    // Shows a short branded splash screen before the browser window is revealed.
    public bool ShowStartupAnimation { get; set; } = true;
    public bool VerticalTabs { get; set; } = true;
    // When false, the vertical tab drawer auto-hides and opens on left-edge hover.
    public bool SidebarPinned { get; set; } = false;
    // Automatically detach a video with audible playback when switching away from its tab.
    public bool AutoPictureInPictureOnTabSwitch { get; set; } = true;
    // Keep each visited tab in its own live WebView2 instance. This preserves page state but uses more RAM.
    public bool KeepTabsLoaded { get; set; } = true;
    public int LayoutVersion { get; set; } = 0;
    public bool RestoreSession { get; set; } = true;
    public bool EnableDevTools { get; set; } = true;
    public bool EnableAutofill { get; set; } = true;
    public bool SavePasswords { get; set; } = false;
    public string CustomCss { get; set; } = "";
    public List<BookmarkItem> Bookmarks { get; set; } = new();

    public static BrowserSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<BrowserSettings>(File.ReadAllText(path)) ?? new BrowserSettings();
                loaded.Bookmarks ??= new List<BookmarkItem>();
                var normalizedSiteZooms = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (loaded.SiteZooms is not null)
                {
                    foreach (var pair in loaded.SiteZooms)
                    {
                        if (!string.IsNullOrWhiteSpace(pair.Key))
                            normalizedSiteZooms[pair.Key.Trim()] = Math.Clamp(pair.Value, 50, 200);
                    }
                }
                loaded.SiteZooms = normalizedSiteZooms;
                if (loaded.LayoutVersion < 2)
                {
                    loaded.VerticalTabs = true;
                    loaded.LayoutVersion = 2;
                }
                if (string.IsNullOrWhiteSpace(loaded.Accent)) loaded.Accent = "#9B83FF";
                loaded.Zoom = Math.Clamp(loaded.Zoom, 50, 200);
                if (loaded.Theme is not ("Oscuro" or "Claro" or "Sistema")) loaded.Theme = "Oscuro";
                if (loaded.SearchEngine is not ("DuckDuckGo" or "Google" or "Bing" or "Brave Search")) loaded.SearchEngine = "DuckDuckGo";
                return loaded;
            }
        }
        catch { }
        return new BrowserSettings();
    }

    public void Save(string path)
    {
        LayoutVersion = 5;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    public BrowserSettings Clone() => new()
    {
        Theme = Theme,
        Accent = Accent,
        SearchEngine = SearchEngine,
        HomePage = HomePage,
        Zoom = Zoom,
        SiteZooms = new Dictionary<string, int>(SiteZooms ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase),
        CompactMode = CompactMode,
        EnableAnimations = EnableAnimations,
        ShowStartupAnimation = ShowStartupAnimation,
        VerticalTabs = VerticalTabs,
        LayoutVersion = LayoutVersion,
        SidebarPinned = SidebarPinned,
        AutoPictureInPictureOnTabSwitch = AutoPictureInPictureOnTabSwitch,
        KeepTabsLoaded = KeepTabsLoaded,
        RestoreSession = RestoreSession,
        EnableDevTools = EnableDevTools,
        EnableAutofill = EnableAutofill,
        SavePasswords = SavePasswords,
        CustomCss = CustomCss,
        Bookmarks = Bookmarks.Select(x => new BookmarkItem { Title = x.Title, Url = x.Url, Folder = x.Folder }).ToList()
    };
}

public sealed class BookmarkItem
{
    public string Title { get; set; } = "Sitio";
    public string Url { get; set; } = "https://example.com";
    public string Folder { get; set; } = string.Empty;
}

public sealed class SessionData
{
    public List<SavedTab> Tabs { get; set; } = new();
    public int ActiveIndex { get; set; }
}

public sealed class SavedTab
{
    public string Url { get; set; } = "nebula://inicio";
    public string Title { get; set; } = "Nueva pestaña";
    public List<string> History { get; set; } = new();
    public int HistoryIndex { get; set; } = -1;
}
