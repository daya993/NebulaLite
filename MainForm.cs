using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Diagnostics;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Web;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Net.Http;

namespace NebulaLite;

internal sealed class MainForm : Form
{
    private const string InternalHome = "nebula://inicio";
    private readonly string? _startupUrl;
    private static readonly HttpClient GoogleAvatarHttp = new() { Timeout = TimeSpan.FromSeconds(7) };
    private const string GoogleAvatarProbeScript = """
        (() => {
          const host = location.hostname.toLowerCase();
          if (!(host === 'google.com' || host.endsWith('.google.com') || host === 'youtube.com' || host.endsWith('.youtube.com'))) return null;
          const accountRoot = document.querySelector(
            'a[aria-label*="Google Account" i],a[aria-label*="Cuenta de Google" i],button[aria-label*="Google Account" i],button[aria-label*="Cuenta de Google" i],a.gb_A,button#gb1'
          );
          const selectors = [
            'img.gb_Ia', 'a.gb_A img',
            'a[aria-label*="Google Account" i] img', 'a[aria-label*="Cuenta de Google" i] img',
            'button[aria-label*="Google Account" i] img', 'button[aria-label*="Cuenta de Google" i] img',
            'ytd-topbar-menu-button-renderer img#img', 'ytd-masthead #avatar img',
            'img[data-profile-picture]'
          ];
          const candidates = [];
          if (accountRoot) {
            if (accountRoot.tagName === 'IMG') candidates.push(accountRoot);
            candidates.push(...accountRoot.querySelectorAll('img'));
          }
          for (const node of document.querySelectorAll('[data-profile-picture]')) {
            if (node.tagName === 'IMG') candidates.push(node);
            candidates.push(...node.querySelectorAll('img'));
          }
          for (const selector of selectors) candidates.push(...document.querySelectorAll(selector));
          const seen = new Set();
          for (const img of candidates) {
            if (!img || seen.has(img)) continue;
            seen.add(img);
            const raw = img.currentSrc || img.src || img.getAttribute('src') || '';
            let u;
            try { u = new URL(raw, location.href); } catch (_) { continue; }
            const trusted = u.protocol === 'https:' && (u.hostname === 'googleusercontent.com' || u.hostname.endsWith('.googleusercontent.com') || u.hostname === 'ggpht.com' || u.hostname.endsWith('.ggpht.com'));
            if (!trusted) continue;
            const rect = img.getBoundingClientRect();
            if (rect.width < 16 || rect.height < 16 || rect.width > 240 || rect.height > 240) continue;
            let label = (accountRoot?.getAttribute('aria-label') || accountRoot?.getAttribute('title') || img.alt || '').trim();
            label = label.replace(/[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}/ig, '').replace(/Google Account|Cuenta de Google/ig, '').replace(/[:·–-]+/g, ' ').trim();
            return { picture: u.href, name: label.slice(0, 48) };
          }
          return null;
        })()
        """;

    private static bool TryStartUiTimer(System.Windows.Forms.Timer timer)
    {
        try
        {
            if (!timer.Enabled) timer.Start();
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1158)
        {
            try { timer.Stop(); } catch { }
            return false;
        }
        catch (ObjectDisposedException) { return false; }
    }
    private const string CredentialCaptureScript = """
        (() => {
          if (window.__nebulaCredentialCaptureInstalled) return;
          window.__nebulaCredentialCaptureInstalled = true;
          const capture = (form) => {
            try {
              if (!form || !form.querySelector) return;
              const password = form.querySelector('input[type="password"]');
              if (!password || !password.value) return;
              const candidates = Array.from(form.querySelectorAll('input:not([type="password"]):not([type="hidden"]):not([type="submit"]):not([type="button"])'));
              const user = candidates.find(x => /^(username|email|nickname)$/i.test(x.autocomplete || '') || /user|email|login|account/i.test((x.name || '') + ' ' + (x.id || '') + ' ' + (x.type || '')))
                || candidates.find(x => x.type === 'email')
                || candidates.find(x => x.type === 'text');
              if (!user || !user.value) return;
              if (!window.chrome || !window.chrome.webview) return;
              window.chrome.webview.postMessage(JSON.stringify({
                type: 'nebula-credential', origin: location.origin, url: location.href,
                username: String(user.value).slice(0, 320), password: String(password.value).slice(0, 2048)
              }));
            } catch (_) { }
          };
          document.addEventListener('submit', event => capture(event.target), true);
          document.addEventListener('click', event => {
            const button = event.target && event.target.closest ? event.target.closest('button:not([type]),button[type="submit"],input[type="submit"]') : null;
            if (button && button.form) capture(button.form);
          }, true);
        })();
        """;

    private readonly string _appFolder;
    private readonly string _settingsPath;
    private readonly string _sessionPath;
    private readonly string _googleAvatarPath;
    private Image? _googleAvatarImage;
    private string? _googleAvatarDataUri;
    private string? _googleAvatarName;
    private string? _lastGoogleAvatarUrl;
    private bool _googleAvatarRefreshRunning;
    private readonly string _userDataFolder;
    private readonly BrowserLibrary _library;
    private readonly Dictionary<string, DateTime> _credentialPromptTimes = new(StringComparer.OrdinalIgnoreCase);
    private BrowserSettings _settings;
    private CoreWebView2Environment? _environment;
    private WebView2 _web = new();
    private WebView2? _floatingWeb;
    private Form? _floatingPlayerForm;
    private ToolTip? _floatingPlayerToolTip;
    private Panel? _floatingViewHost;
    private BrowserTab? _floatingTab;
    private readonly FlowLayoutPanel _tabBar = new();
    private TableLayoutPanel? _rootLayout;
    private Control? _tabsHeader;
    private Control? _statusPanel;
    private int _chromeTabHeight = 46;
    private int _chromeNavHeight = 60;
    private bool _youtubeFullScreen;
    private bool _chromeHidden;
    private readonly Panel _bodyPanel = new();
    private readonly Panel _sidebarPanel = new();
    private readonly Panel _sidebarHeader = new();
    private readonly ChromeIconButton _sidebarPinButton = new();
    private readonly ChromeIconButton _sidebarCloseButton = new();
    private readonly System.Windows.Forms.Timer _sidebarHoverTimer = new() { Interval = 16 };
    private int _sidebarCurrentWidth;
    private int _sidebarTargetWidth;
    private bool _sidebarDismissedUntilEdge = true;
    private const int SidebarExpandedWidth = 246;
    private readonly TableLayoutPanel _sidebarLayout = new();
    private readonly FlowLayoutPanel _sidebarFooter = new();
    private readonly Label _sidebarTitle = new();
    private readonly Panel _contentPanel = new();
    private readonly TableLayoutPanel _navPanel = new();
    private readonly Label _brand = new();
    private readonly TextBox _address = new();
    private readonly ChromeAddressPanel _addressContainer = new();
    private readonly Label _addressIcon = new();
    private readonly Label _status = new();
    private readonly ChromeIconButton _back = new();
    private readonly ChromeIconButton _forward = new();
    private readonly ChromeIconButton _reload = new();
    private readonly ChromeIconButton _home = new();
    private readonly ChromeIconButton _bookmark = new();
    private readonly ChromeIconButton _downloads = new();
    private readonly ChromeIconButton _libraryButton = new();
    private readonly ChromeIconButton _settingsButton = new();
    private readonly ChromeIconButton _floatVideoButton = new();
    private readonly ChromeIconButton _profileButton = new();
    private readonly ChromeIconButton _newTab = new();
    private readonly ChromeIconButton _layoutButton = new();
    private readonly ChromeIconButton _menuButton = new();
    private readonly ChromeIconButton _minimizeButton = new();
    private readonly ChromeIconButton _maximizeButton = new();
    private readonly ChromeIconButton _closeWindowButton = new();
    private readonly List<BrowserTab> _tabs = new();
    private BrowserTab? _activeTab;
    private bool _webReady;
    private bool _isHomePage;
    private bool _fullScreen;
    // Guards against re-entrant tab switches and floating-player reattachment.
    private bool _isReturningFloatingPlayer;
    private bool _tabSwitchInProgress;
    private int _rendererUnresponsiveSignals;
    private bool _browserProcessFailureNotified;
    private bool _applyingSiteZoom;
    private bool _siteNavigationPending;
    private string _currentZoomSite = string.Empty;
    private readonly System.Windows.Forms.Timer _zoomSaveTimer = new() { Interval = 650 };
    private FormBorderStyle _previousBorderStyle;
    private FormWindowState _previousWindowState;

    public MainForm(string? startupUrl = null)
    {
        _startupUrl = startupUrl;
        _appFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NebulaLite");
        _settingsPath = Path.Combine(_appFolder, "settings.json");
        _sessionPath = Path.Combine(_appFolder, "session.json");
        _googleAvatarPath = Path.Combine(_appFolder, "google-avatar.png");
        _userDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NebulaLite", "WebView2");
        Directory.CreateDirectory(_appFolder);
        Directory.CreateDirectory(_userDataFolder);
        _settings = BrowserSettings.Load(_settingsPath);
        _library = new BrowserLibrary(_appFolder);

        Text = "Nébula Lite 1.8.9";
        FormBorderStyle = FormBorderStyle.None;
        MinimumSize = new Size(820, 560);
        Size = new Size(1360, 860);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        KeyPreview = true;
        FormClosing += OnFormClosing;
        _zoomSaveTimer.Tick += (_, _) =>
        {
            _zoomSaveTimer.Stop();
            SaveSettings();
        };
        FormClosed += (_, _) =>
        {
            _sidebarHoverTimer.Dispose();
            _zoomSaveTimer.Stop();
            _zoomSaveTimer.Dispose();
        };
        Resize += async (_, _) => await UpdateMainViewMemoryStateAsync();
        Deactivate += (_, _) =>
        {
            if (!_settings.SidebarPinned)
            {
                _sidebarDismissedUntilEdge = true;
                _sidebarTargetWidth = 0;
            }
        };
        KeyDown += OnMainKeyDown;

        BuildInterface();
        LoadCachedGoogleAvatar();
        ApplyTheme();
        Shown += async (_, _) =>
        {
            await InitializeBrowserAsync();
            if (_webReady && !string.IsNullOrWhiteSpace(_startupUrl))
                NavigateTo(_startupUrl);
        };
    }

    private void BuildInterface()
    {
        // A compact, frameless shell inspired by modern WebView2 browsers.
        // The default layout is a real tab sidebar; users can switch back to top tabs.
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.FromArgb(11, 12, 19)
        };
        _rootLayout = root;
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, _chromeTabHeight));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, _chromeNavHeight));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var tabsHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 5, 12, 5),
            ColumnCount = 9,
            RowCount = 1,
            BackColor = Color.FromArgb(18, 19, 29),
            Margin = Padding.Empty
        };
        _tabsHeader = tabsHeader;
        tabsHeader.Paint += (_, e) =>
        {
            if (tabsHeader.Width < 2 || tabsHeader.Height < 2) return;
            var light = IsLightTheme;
            var top = light ? Color.FromArgb(249, 248, 253) : Color.FromArgb(23, 24, 36);
            var bottom = light ? Color.FromArgb(241, 240, 248) : Color.FromArgb(17, 18, 28);
            using var gradient = new LinearGradientBrush(tabsHeader.ClientRectangle, top, bottom, 90f);
            e.Graphics.FillRectangle(gradient, tabsHeader.ClientRectangle);
            using var line = new Pen(light ? Color.FromArgb(224, 222, 236) : Color.FromArgb(42, 42, 59));
            e.Graphics.DrawLine(line, 0, tabsHeader.Height - 1, tabsHeader.Width, tabsHeader.Height - 1);
            using var accent = new Pen(Color.FromArgb(light ? 24 : 34, GetAccentColor()), 1f);
            e.Graphics.DrawLine(accent, 18, 1, Math.Min(tabsHeader.Width - 18, 230), 1);
        };
        tabsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 154));
        tabsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 2; i <= 7; i++) tabsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 38));
        tabsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
        tabsHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _brand.Text = "✦  NÉBULA";
        _brand.Dock = DockStyle.Fill;
        _brand.TextAlign = ContentAlignment.MiddleLeft;
        _brand.Font = new Font("Segoe UI Variable Display", 12.2f, FontStyle.Bold);
        _brand.Margin = new Padding(1, 0, 0, 0);
        _brand.Cursor = Cursors.SizeAll;
        _brand.MouseDown += BeginWindowDrag;
        _brand.MouseDoubleClick += (_, _) => ToggleMaximize();
        tabsHeader.Controls.Add(_brand, 0, 0);

        _tabBar.Dock = DockStyle.Fill;
        _tabBar.WrapContents = false;
        _tabBar.AutoScroll = true;
        _tabBar.FlowDirection = FlowDirection.LeftToRight;
        _tabBar.Padding = new Padding(5, 2, 5, 2);
        _tabBar.Margin = Padding.Empty;
        _tabBar.MouseDown += BeginWindowDrag;
        _tabBar.MouseDoubleClick += (_, _) => ToggleMaximize();
        tabsHeader.Controls.Add(_tabBar, 1, 0);

        ConfigureNavButton(_newTab, "Plus", "Nueva pestaña");
        _newTab.Click += (_, _) => AddTab(InternalHome, "Nueva pestaña", true);
        tabsHeader.Controls.Add(_newTab, 2, 0);

        ConfigureNavButton(_layoutButton, "Sidebar", "Cambiar diseño de pestañas");
        _layoutButton.Click += (_, _) => SetVerticalTabs(!_settings.VerticalTabs);
        tabsHeader.Controls.Add(_layoutButton, 3, 0);

        ConfigureNavButton(_profileButton, "Google", "Cuenta de Google");
        _profileButton.Click += (_, _) => ShowGoogleMenu();
        tabsHeader.Controls.Add(_profileButton, 4, 0);

        ConfigureNavButton(_menuButton, "Menu", "Menú de Nébula");
        _menuButton.Click += (_, _) => ShowAppMenu();
        tabsHeader.Controls.Add(_menuButton, 5, 0);

        ConfigureNavButton(_minimizeButton, "Minimize", "Minimizar");
        _minimizeButton.IsWindowControl = true;
        _minimizeButton.Click += (_, _) => WindowState = FormWindowState.Minimized;
        tabsHeader.Controls.Add(_minimizeButton, 6, 0);

        ConfigureNavButton(_maximizeButton, "Maximize", "Maximizar / restaurar");
        _maximizeButton.IsWindowControl = true;
        _maximizeButton.Click += (_, _) => ToggleMaximize();
        tabsHeader.Controls.Add(_maximizeButton, 7, 0);

        ConfigureNavButton(_closeWindowButton, "Close", "Cerrar Nébula");
        _closeWindowButton.IsWindowControl = true;
        _closeWindowButton.Click += (_, _) => Close();
        tabsHeader.Controls.Add(_closeWindowButton, 8, 0);
        tabsHeader.MouseDown += BeginWindowDrag;
        tabsHeader.MouseDoubleClick += (_, _) => ToggleMaximize();
        root.Controls.Add(tabsHeader, 0, 0);

        _navPanel.Dock = DockStyle.Fill;
        _navPanel.Padding = new Padding(18, 9, 18, 9);
        _navPanel.Paint += (_, e) =>
        {
            if (_navPanel.Width < 500 || _navPanel.Height < 2) return;
            var separator = IsLightTheme ? Color.FromArgb(226, 224, 237) : Color.FromArgb(39, 40, 56);
            using var line = new Pen(separator, 1f);
            e.Graphics.DrawLine(line, 0, _navPanel.Height - 1, _navPanel.Width, _navPanel.Height - 1);
            // Quiet dividers keep navigation controls visually distinct from the address field.
            var leftX = 178;
            var rightX = _navPanel.ClientSize.Width - 226;
            using var vertical = new Pen(Color.FromArgb(IsLightTheme ? 170 : 125, separator), 1f);
            e.Graphics.DrawLine(vertical, leftX, 13, leftX, _navPanel.Height - 13);
            e.Graphics.DrawLine(vertical, rightX, 13, rightX, _navPanel.Height - 13);
        };
        _navPanel.Margin = Padding.Empty;
        _navPanel.ColumnCount = 3;
        _navPanel.RowCount = 1;
        _navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 178));
        _navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _navPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 226));
        _navPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        ConfigureNavButton(_back, "Back", "Atrás (Alt+←)");
        ConfigureNavButton(_forward, "Forward", "Adelante (Alt+→)");
        ConfigureNavButton(_reload, "Reload", "Recargar (Ctrl+R)");
        ConfigureNavButton(_home, "Home", "Inicio");
        _back.Click += (_, _) => GoBack();
        _forward.Click += (_, _) => GoForward();
        _reload.Click += (_, _) => { if (_webReady && !_isHomePage) _web.CoreWebView2.Reload(); else ShowHome(); };
        _home.Click += (_, _) => GoHome();

        var navButtonsLeft = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = Padding.Empty, Padding = new Padding(0, 1, 0, 0),
            BackColor = Color.Transparent
        };
        navButtonsLeft.Controls.AddRange(new Control[] { _back, _forward, _reload, _home });
        _navPanel.Controls.Add(navButtonsLeft, 0, 0);

        _address.Dock = DockStyle.Fill;
        _address.BorderStyle = BorderStyle.None;
        _address.PlaceholderText = "Buscar o escribir una dirección web";
        _address.Font = new Font("Segoe UI", 10.2f);
        _address.Margin = new Padding(0, 2, 0, 0);
        _address.KeyDown += AddressKeyDown;
        _address.GotFocus += (_, _) => { _addressContainer.IsFocused = true; _addressIcon.Text = "⌕"; _addressContainer.Invalidate(); };
        _address.LostFocus += (_, _) => { _addressContainer.IsFocused = false; UpdateAddressSecurityIcon(); _addressContainer.Invalidate(); };
        _address.DoubleClick += (_, _) => _address.SelectAll();
        // Keep the address-bar edit menu visually consistent with every other
        // Nébula popup instead of exposing the default white WinForms menu.
        var addressMenu = new ContextMenuStrip();
        StyleMenu(addressMenu);
        AddMenuItem(addressMenu, "✂   Cortar", "Ctrl+X", () => _address.Cut());
        AddMenuItem(addressMenu, "▢   Copiar", "Ctrl+C", () => _address.Copy());
        AddMenuItem(addressMenu, "▣   Pegar", "Ctrl+V", () => _address.Paste());
        addressMenu.Items.Add(new ToolStripSeparator());
        AddMenuItem(addressMenu, "Seleccionar todo", "Ctrl+A", () => _address.SelectAll());
        _address.ContextMenuStrip = addressMenu;
        _addressIcon.Text = "⌕";
        _addressIcon.Dock = DockStyle.Left;
        _addressIcon.Width = 30;
        _addressIcon.TextAlign = ContentAlignment.MiddleCenter;
        _addressIcon.Font = new Font("Segoe UI Symbol", 15f, FontStyle.Regular);
        _addressIcon.Margin = new Padding(0, 0, 3, 0);
        _addressContainer.Dock = DockStyle.Fill;
        _addressContainer.Margin = new Padding(12, 2, 12, 2);
        _addressContainer.Padding = new Padding(14, 7, 16, 7);
        _addressContainer.Controls.Add(_address);
        _addressContainer.Controls.Add(_addressIcon);
        _navPanel.Controls.Add(_addressContainer, 1, 0);

        ConfigureNavButton(_bookmark, "Bookmark", "Guardar página / marcadores");
        ConfigureNavButton(_downloads, "Download", "Administrar descargas");
        ConfigureNavButton(_libraryButton, "History", "Historial y biblioteca del navegador");
        ConfigureNavButton(_settingsButton, "Settings", "Configuración");
        ConfigureNavButton(_floatVideoButton, "FloatVideo", "Abrir reproductor flotante (mantener el video mientras navegas)");
        _floatVideoButton.Click += async (_, _) => await OpenFloatingVideoAsync();
        _bookmark.Click += (_, _) => ShowBookmarksMenu();
        _downloads.Click += (_, _) => OpenBrowserLibrary("Descargas");
        _libraryButton.Click += (_, _) => OpenBrowserLibrary("Historial");
        _settingsButton.Click += (_, _) => OpenSettings();
        var navButtonsRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft,
            Margin = Padding.Empty, Padding = new Padding(0, 1, 0, 0),
            BackColor = Color.Transparent
        };
        navButtonsRight.Controls.AddRange(new Control[] { _settingsButton, _downloads, _libraryButton, _bookmark, _floatVideoButton });
        _navPanel.Controls.Add(navButtonsRight, 2, 0);
        root.Controls.Add(_navPanel, 0, 1);

        _bodyPanel.Dock = DockStyle.Fill;
        _bodyPanel.Margin = Padding.Empty;
        _bodyPanel.Padding = Padding.Empty;

        // The tab sidebar is an overlay drawer: when hidden it does not consume
        // browser viewport width. The left-edge hover timer reveals it on demand.
        _sidebarPanel.Dock = DockStyle.None;
        _sidebarPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
        _sidebarPanel.Location = Point.Empty;
        _sidebarPanel.Size = new Size(SidebarExpandedWidth, _bodyPanel.ClientSize.Height);
        _sidebarPanel.Width = 1;
        _sidebarPanel.Visible = false;
        _sidebarPanel.Padding = Padding.Empty;
        _sidebarLayout.Dock = DockStyle.Fill;
        _sidebarLayout.ColumnCount = 1;
        _sidebarLayout.RowCount = 3;
        _sidebarLayout.Padding = new Padding(10, 8, 10, 9);
        _sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        _sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        _sidebarHeader.Dock = DockStyle.Fill;
        _sidebarHeader.Margin = Padding.Empty;
        _sidebarHeader.Padding = new Padding(0);
        _sidebarTitle.Text = "PESTAÑAS";
        _sidebarTitle.Dock = DockStyle.Fill;
        _sidebarTitle.TextAlign = ContentAlignment.MiddleLeft;
        _sidebarTitle.Font = new Font("Segoe UI", 8.1f, FontStyle.Bold);
        _sidebarTitle.Padding = new Padding(10, 0, 72, 0);
        _sidebarHeader.Controls.Add(_sidebarTitle);
        ConfigureNavButton(_sidebarPinButton, "Pin", "Fijar barra de pestañas");
        _sidebarPinButton.Size = new Size(30, 30);
        _sidebarPinButton.Margin = Padding.Empty;
        _sidebarPinButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _sidebarPinButton.Location = new Point(SidebarExpandedWidth - 68, 6);
        _sidebarPinButton.Click += (_, _) => ToggleSidebarPin();
        _sidebarHeader.Controls.Add(_sidebarPinButton);
        ConfigureNavButton(_sidebarCloseButton, "Close", "Ocultar barra de pestañas");
        _sidebarCloseButton.Size = new Size(30, 30);
        _sidebarCloseButton.Margin = Padding.Empty;
        _sidebarCloseButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _sidebarCloseButton.Location = new Point(SidebarExpandedWidth - 36, 6);
        _sidebarCloseButton.Click += (_, _) => HideSidebarDrawer();
        _sidebarHeader.Controls.Add(_sidebarCloseButton);
        _sidebarHeader.Resize += (_, _) =>
        {
            _sidebarPinButton.Location = new Point(Math.Max(0, _sidebarHeader.ClientSize.Width - 66), 6);
            _sidebarCloseButton.Location = new Point(Math.Max(0, _sidebarHeader.ClientSize.Width - 34), 6);
        };
        _sidebarFooter.Dock = DockStyle.Fill;
        _sidebarFooter.WrapContents = false;
        _sidebarFooter.FlowDirection = FlowDirection.LeftToRight;
        _sidebarFooter.Padding = new Padding(0, 7, 0, 0);
        _sidebarFooter.Margin = Padding.Empty;
        _sidebarLayout.Controls.Add(_sidebarHeader, 0, 0);
        _sidebarLayout.Controls.Add(_tabBar, 0, 1);
        _sidebarLayout.Controls.Add(_sidebarFooter, 0, 2);
        _sidebarPanel.Controls.Add(_sidebarLayout);
        _sidebarPanel.Paint += (_, e) =>
        {
            using var separator = new Pen(IsLightTheme ? Color.FromArgb(224, 223, 234) : Color.FromArgb(41, 41, 55));
            e.Graphics.DrawLine(separator, _sidebarPanel.Width - 1, 0, _sidebarPanel.Width - 1, _sidebarPanel.Height);
        };

        _contentPanel.Dock = DockStyle.Fill;
        _contentPanel.Margin = Padding.Empty;
        _web.Dock = DockStyle.Fill;
        _web.DefaultBackgroundColor = Color.White;
        _contentPanel.Controls.Add(_web);
        _bodyPanel.Controls.Add(_contentPanel);
        _bodyPanel.Controls.Add(_sidebarPanel);
        _sidebarPanel.BringToFront();
        _bodyPanel.Resize += (_, _) =>
        {
            _sidebarPanel.Height = _bodyPanel.ClientSize.Height;
            if (_sidebarCurrentWidth > 0) _sidebarPanel.Width = _sidebarCurrentWidth;
        };
        root.Controls.Add(_bodyPanel, 0, 2);

        // Status text is kept internally for diagnostics, but the old bottom status
        // strip is intentionally removed to give the webpage the full client height.
        _status.Text = "Nébula Lite";
        _statusPanel = null;

        var tips = new ToolTip
        {
            AutoPopDelay = 5000,
            InitialDelay = 450,
            ReshowDelay = 90,
            BackColor = IsLightTheme ? Color.FromArgb(250, 249, 253) : Color.FromArgb(29, 28, 42),
            ForeColor = GetForegroundColor(),
            ShowAlways = true
        };
        _tabBar.Tag = tips;
        tips.SetToolTip(_profileButton, "Cuenta de Google · iniciar sesión y administrar cuenta");
        tips.SetToolTip(_bookmark, "Marcadores (Ctrl+D)");
        tips.SetToolTip(_floatVideoButton, "Separar el vídeo actual en un mini-reproductor");
        tips.SetToolTip(_newTab, "Nueva pestaña (Ctrl+T)");
        tips.SetToolTip(_layoutButton, "Cambiar diseño de pestañas");
        tips.SetToolTip(_menuButton, "Menú de Nébula");
        tips.SetToolTip(_closeWindowButton, "Cerrar Nébula");
        tips.SetToolTip(_sidebarCloseButton, "Ocultar barra lateral hasta volver al borde izquierdo");
        tips.SetToolTip(_back, "Volver a la página anterior");
        tips.SetToolTip(_forward, "Avanzar a la página siguiente");
        tips.SetToolTip(_reload, "Recargar página");
        tips.SetToolTip(_home, "Abrir página de inicio");
        tips.SetToolTip(_downloads, "Administrar descargas (Ctrl+J)");
        tips.SetToolTip(_libraryButton, "Historial y biblioteca (Ctrl+H)");
        tips.SetToolTip(_settingsButton, "Abrir preferencias de Nébula");
        tips.SetToolTip(_minimizeButton, "Minimizar ventana");
        tips.SetToolTip(_maximizeButton, "Maximizar o restaurar ventana");
        ApplyWindowLayout();
        _sidebarHoverTimer.Tick += SidebarHoverTimerTick;
        TryStartUiTimer(_sidebarHoverTimer);
        Resize += (_, _) => { if (!_settings.VerticalTabs) BuildTabButtons(); };
    }

    private static void ConfigureNavButton(ChromeIconButton button, string icon, string tooltip)
    {
        button.IconName = icon;
        button.AccessibleName = tooltip;
        button.Size = new Size(36, 36);
        button.Margin = new Padding(2, 0, 2, 0);
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.Transparent;
        button.FlatAppearance.MouseDownBackColor = Color.Transparent;
        button.Cursor = Cursors.Hand;
        button.TabStop = false;
        button.UseVisualStyleBackColor = false;
        button.BackColor = Color.Transparent;
        // Configuration is often applied before the control is parented. Once
        // attached, ChromeIconButton resolves the real opaque ancestor surface.
        button.Invalidate();
    }

    private void ApplyWindowLayout()
    {
        if (_tabsHeader is not TableLayoutPanel header) return;
        var vertical = _settings.VerticalTabs;
        _chromeTabHeight = vertical ? 42 : 58;
        _chromeNavHeight = vertical ? 58 : 60;
        _rootLayout!.RowStyles[0].Height = _chromeTabHeight;
        _rootLayout.RowStyles[1].Height = _chromeNavHeight;
        header.SuspendLayout();
        _sidebarLayout.SuspendLayout();
        _sidebarFooter.SuspendLayout();
        if (vertical)
        {
            // Sidebar mode: compact brand strip, a full-height tab list and tool dock.
            if (_tabBar.Parent != _sidebarLayout)
            {
                _tabBar.Parent?.Controls.Remove(_tabBar);
                _sidebarLayout.Controls.Add(_tabBar, 0, 1);
            }
            foreach (var button in new[] { _newTab, _layoutButton, _profileButton, _menuButton })
            {
                button.Parent?.Controls.Remove(button);
                button.Size = new Size(34, 34);
                button.Margin = new Padding(3, 0, 3, 0);
                _sidebarFooter.Controls.Add(button);
            }
            header.ColumnStyles[0].Width = 236;
            header.ColumnStyles[1].Width = 100;
            for (var i = 2; i <= 5; i++) header.ColumnStyles[i].Width = 0;
            header.ColumnStyles[6].Width = 38;
            header.ColumnStyles[7].Width = 38;
            header.ColumnStyles[8].Width = 42;
            header.Padding = new Padding(14, 2, 10, 2);
            header.RowStyles[0].Height = 42;
            _brand.Text = "✦  NÉBULA";
            _brand.Font = new Font("Segoe UI Variable Display", 12f, FontStyle.Bold);
            _tabBar.Dock = DockStyle.Fill;
            _tabBar.FlowDirection = FlowDirection.TopDown;
            _tabBar.WrapContents = false;
            _tabBar.AutoScroll = true;
            _tabBar.Padding = new Padding(0, 3, 0, 0);
            _sidebarTitle.Text = "TUS PESTAÑAS";
            _sidebarFooter.Visible = true;
            _sidebarCurrentWidth = _settings.SidebarPinned ? SidebarExpandedWidth : 0;
            _sidebarTargetWidth = _sidebarCurrentWidth;
            _sidebarDismissedUntilEdge = !_settings.SidebarPinned;
            _sidebarPanel.Width = Math.Max(1, _sidebarCurrentWidth);
            _sidebarPanel.Height = _bodyPanel.ClientSize.Height;
            _sidebarPanel.Visible = _settings.SidebarPinned;
            if (_sidebarPanel.Visible) _sidebarPanel.BringToFront();
            UpdateSidebarPinAppearance();
            _sidebarFooter.BackColor = IsLightTheme ? Color.FromArgb(235, 234, 244) : Color.FromArgb(23, 24, 36);
            _layoutButton.IconName = "TabsTop";
            _layoutButton.AccessibleName = "Cambiar a pestañas superiores";
        }
        else
        {
            if (_tabBar.Parent != header)
            {
                _tabBar.Parent?.Controls.Remove(_tabBar);
                header.Controls.Add(_tabBar, 1, 0);
            }
            foreach (var button in new[] { _newTab, _layoutButton, _profileButton, _menuButton })
            {
                button.Parent?.Controls.Remove(button);
                button.Size = new Size(34, 34);
                button.Margin = new Padding(2, 0, 2, 0);
                var column = button == _newTab ? 2 : button == _layoutButton ? 3 : button == _profileButton ? 4 : 5;
                header.Controls.Add(button, column, 0);
            }
            header.ColumnStyles[0].Width = 142;
            header.ColumnStyles[1].Width = 100;
            for (var i = 2; i <= 7; i++) header.ColumnStyles[i].Width = 38;
            header.ColumnStyles[8].Width = 42;
            header.Padding = new Padding(14, 5, 10, 5);
            header.RowStyles[0].Height = 58;
            _brand.Text = "✦  NÉBULA";
            _brand.Font = new Font("Segoe UI Variable Display", 12.2f, FontStyle.Bold);
            _tabBar.Dock = DockStyle.Fill;
            _tabBar.FlowDirection = FlowDirection.LeftToRight;
            _tabBar.WrapContents = false;
            _tabBar.Padding = new Padding(5, 2, 5, 2);
            _sidebarPanel.Visible = false;
            _sidebarCurrentWidth = 0;
            _sidebarTargetWidth = 0;
            _sidebarDismissedUntilEdge = true;
            _sidebarPanel.Width = 1;
            _sidebarFooter.Visible = false;
            _layoutButton.IconName = "Sidebar";
            _layoutButton.AccessibleName = "Cambiar a pestañas laterales";
        }
        _sidebarFooter.ResumeLayout();
        _sidebarLayout.ResumeLayout();
        header.ResumeLayout();
        BuildTabButtons();
        _rootLayout?.PerformLayout();
    }

    private void SidebarHoverTimerTick(object? sender, EventArgs e)
    {
        if (!_settings.VerticalTabs || _chromeHidden || !Visible || WindowState == FormWindowState.Minimized)
            return;

        if (!ContainsFocus && !_settings.SidebarPinned)
        {
            _sidebarTargetWidth = 0;
        }
        else
        {
            var point = PointToClient(Cursor.Position);
            var insideWindow = ClientRectangle.Contains(point);
            var atLeftEdge = insideWindow && point.X <= 6;
            var bodyPoint = _bodyPanel.PointToClient(Cursor.Position);
            var bodyBounds = _bodyPanel.RectangleToScreen(_bodyPanel.ClientRectangle);
            // Treat the full drawer width as its hover zone, including while it animates.
            var overDrawerArea = bodyBounds.Contains(Cursor.Position) && bodyPoint.X >= 0 && bodyPoint.X < SidebarExpandedWidth;

            if (_settings.SidebarPinned)
                _sidebarTargetWidth = SidebarExpandedWidth;
            else if (atLeftEdge)
            {
                _sidebarDismissedUntilEdge = false;
                _sidebarTargetWidth = SidebarExpandedWidth;
            }
            else if (_sidebarDismissedUntilEdge || !overDrawerArea)
            {
                _sidebarTargetWidth = 0;
                _sidebarDismissedUntilEdge = true;
            }
        }

        if (_sidebarCurrentWidth == _sidebarTargetWidth)
        {
            _sidebarHoverTimer.Interval = 48; // poll less often while the drawer is idle
            return;
        }
        _sidebarHoverTimer.Interval = _settings.EnableAnimations ? 16 : 48;

        var delta = _sidebarTargetWidth - _sidebarCurrentWidth;
        if (!_settings.EnableAnimations)
        {
            _sidebarCurrentWidth = _sidebarTargetWidth;
        }
        else
        {
            // Ease-out drawer motion: fast at the beginning, then gently settles.
            // The timer only updates the drawer while it is moving.
            var step = Math.Max(1, (int)Math.Ceiling(Math.Abs(delta) * 0.36));
            _sidebarCurrentWidth += Math.Sign(delta) * Math.Min(step, Math.Abs(delta));
        }
        _sidebarPanel.Width = Math.Max(1, _sidebarCurrentWidth);
        _sidebarPanel.Height = _bodyPanel.ClientSize.Height;
        _sidebarPanel.Visible = _sidebarCurrentWidth > 0;
        if (_sidebarPanel.Visible) _sidebarPanel.BringToFront();
        if (_sidebarCurrentWidth == _sidebarTargetWidth)
        {
            BuildTabButtons();
            _sidebarHoverTimer.Interval = 48;
        }
    }

    private void ToggleSidebarPin()
    {
        _settings.SidebarPinned = !_settings.SidebarPinned;
        _sidebarDismissedUntilEdge = false;
        _sidebarTargetWidth = SidebarExpandedWidth;
        if (_settings.SidebarPinned)
        {
            _sidebarCurrentWidth = SidebarExpandedWidth;
            _sidebarPanel.Width = SidebarExpandedWidth;
            _sidebarPanel.Height = _bodyPanel.ClientSize.Height;
            _sidebarPanel.Visible = true;
            _sidebarPanel.BringToFront();
        }
        SaveSettings();
        UpdateSidebarPinAppearance();
        BuildTabButtons();
    }

    private void HideSidebarDrawer()
    {
        _settings.SidebarPinned = false;
        _sidebarDismissedUntilEdge = true;
        _sidebarTargetWidth = 0;
        SaveSettings();
        UpdateSidebarPinAppearance();
    }

    private void UpdateSidebarPinAppearance()
    {
        _sidebarPinButton.IconName = "Pin";
        _sidebarPinButton.ForeColor = _settings.SidebarPinned ? GetAccentColor() : GetMutedColor();
        _sidebarPinButton.AccessibleName = _settings.SidebarPinned ? "Desfijar barra de pestañas" : "Fijar barra de pestañas";
        var tips = _tabBar.Tag as ToolTip;
        tips?.SetToolTip(_sidebarPinButton, _sidebarPinButton.AccessibleName);
    }

    private void SetVerticalTabs(bool enabled)
    {
        _settings.VerticalTabs = enabled;
        SaveSettings();
        ApplyWindowLayout();
        ApplyTheme();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        _maximizeButton.IconName = WindowState == FormWindowState.Maximized ? "Restore" : "Maximize";
    }

    private void BeginWindowDrag(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || WindowState == FormWindowState.Maximized) return;
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero);
    }

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);

    protected override void WndProc(ref Message m)
    {
        const int WmNcHitTest = 0x0084;
        if (m.Msg == WmNcHitTest && WindowState == FormWindowState.Normal && !_chromeHidden)
        {
            const int grip = 8;
            var p = PointToClient(Cursor.Position);
            var left = p.X <= grip;
            var right = p.X >= ClientSize.Width - grip;
            var top = p.Y <= grip;
            var bottom = p.Y >= ClientSize.Height - grip;
            if (top && left) { m.Result = (IntPtr)13; return; }
            if (top && right) { m.Result = (IntPtr)14; return; }
            if (bottom && left) { m.Result = (IntPtr)16; return; }
            if (bottom && right) { m.Result = (IntPtr)17; return; }
            if (left) { m.Result = (IntPtr)10; return; }
            if (right) { m.Result = (IntPtr)11; return; }
            if (top) { m.Result = (IntPtr)12; return; }
            if (bottom) { m.Result = (IntPtr)15; return; }
        }
        base.WndProc(ref m);
    }

    private async Task InitializeBrowserAsync()
    {
        try
        {
            _status.Text = "Iniciando motor Chromium…";
            // Conservative graphics profile for older/unstable drivers:
            // keep the GPU process and hardware video-decode path available, but
            // avoid GPU-based page compositing (the path that triggered crashes).
            // --disable-gpu is the full software fallback; --gpu-hardware opts into
            // the normal Chromium GPU compositor for diagnostic comparisons.
            var launchArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();
            // The user verified that full software rendering is stable on this PC,
            // while the intermediate --disable-gpu-compositing mode still hangs.
            // Make the known-stable mode the default. Hardware acceleration is opt-in
            // only for controlled comparison via --gpu-hardware.
            var forceHardwareGpu = launchArgs.Any(arg => string.Equals(arg, "--gpu-hardware", StringComparison.OrdinalIgnoreCase));
            string? browserArguments = forceHardwareGpu ? null : "--disable-gpu";
            CoreWebView2EnvironmentOptions? environmentOptions = null;
            if (!string.IsNullOrWhiteSpace(browserArguments))
            {
                environmentOptions = new CoreWebView2EnvironmentOptions
                {
                    AdditionalBrowserArguments = browserArguments
                };
            }
            CrashLogger.Info("WEBVIEW2_GRAPHICS", forceHardwareGpu
                ? "WebView2 graphics mode: full hardware acceleration requested (--gpu-hardware)."
                : "WebView2 graphics mode: default full software fallback (--disable-gpu); selected after GPU-compositing mode remained unstable.");
            _environment = await CoreWebView2Environment.CreateAsync(null, _userDataFolder, environmentOptions);
            CrashLogger.Info("WEBVIEW2", $"Runtime initialized; browserVersion={_environment.BrowserVersionString}; graphicsMode={(forceHardwareGpu ? "hardware" : "software") }.");
            await InitializeMainWebViewAsync(_web);
            _webReady = true;
            RestoreOrCreateTabs();
            UpdateNavigationButtons();
            _status.Text = _settings.KeepTabsLoaded ? "Listo · pestañas visitadas conservan su vista" : "Listo · ahorro de RAM activo";
        }
        catch (Exception ex)
        {
            CrashLogger.Error("STARTUP", "WebView2 initialization failed: " + ex);
            _status.Text = "No se pudo iniciar WebView2";
            var message = "Nébula Lite necesita el Runtime de Microsoft Edge WebView2 para mostrar páginas web.\n\nInstala el Evergreen WebView2 Runtime y vuelve a abrir el navegador.\n\nDetalle: " + ex.Message;
            MessageBox.Show(this, message, "Falta WebView2 Runtime", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task InitializeMainWebViewAsync(WebView2 view)
    {
        if (_environment is null) throw new InvalidOperationException("El entorno Chromium no está inicializado.");
        await view.EnsureCoreWebView2Async(_environment);
        var core = view.CoreWebView2;

        // A single shared WebView2 environment keeps browser processes/profile shared.
        view.KeyDown += WebKeyDown;
        view.ZoomFactorChanged += MainWebZoomFactorChanged;
        view.ZoomFactor = _settings.Zoom / 100.0;
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.AreBrowserAcceleratorKeysEnabled = true;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = true;
        core.Settings.IsBuiltInErrorPageEnabled = true;
        core.Settings.AreDevToolsEnabled = _settings.EnableDevTools;
        // Nébula provides its own local library and form injection so users can
        // review saved entries in one place instead of relying on Edge's hidden UI.
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;

        core.ProcessFailed += CoreProcessFailed;
        core.ContainsFullScreenElementChanged += CoreContainsFullScreenElementChanged;
        core.NavigationStarting += CoreNavigationStarting;
        core.NavigationCompleted += CoreNavigationCompleted;
        core.SourceChanged += CoreSourceChanged;
        core.DocumentTitleChanged += CoreDocumentTitleChanged;
        core.FaviconChanged += CoreFaviconChanged;
        core.HistoryChanged += CoreHistoryChanged;
        core.NewWindowRequested += CoreNewWindowRequested;
        core.DownloadStarting += CoreDownloadStarting;
        core.WebMessageReceived += CoreWebMessageReceived;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(CredentialCaptureScript);
    }

    private void DetachMainWebViewEvents(WebView2 view)
    {
        view.KeyDown -= WebKeyDown;
        view.ZoomFactorChanged -= MainWebZoomFactorChanged;
        if (view.CoreWebView2 is not { } core) return;
        core.ProcessFailed -= CoreProcessFailed;
        core.ContainsFullScreenElementChanged -= CoreContainsFullScreenElementChanged;
        core.NavigationStarting -= CoreNavigationStarting;
        core.NavigationCompleted -= CoreNavigationCompleted;
        core.SourceChanged -= CoreSourceChanged;
        core.DocumentTitleChanged -= CoreDocumentTitleChanged;
        core.FaviconChanged -= CoreFaviconChanged;
        core.HistoryChanged -= CoreHistoryChanged;
        core.NewWindowRequested -= CoreNewWindowRequested;
        core.DownloadStarting -= CoreDownloadStarting;
        core.WebMessageReceived -= CoreWebMessageReceived;
    }

    private void CoreProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        var kind = e.ProcessFailedKind.ToString();
        var reason = e.Reason.ToString();
        CrashLogger.Error("WEBVIEW2_PROCESS", $"ProcessFailed kind={kind}; reason={reason}; description={e.ProcessDescription}");

        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed) return;
                switch (kind)
                {
                    case "GpuProcessExited":
                        // WebView2 normally recreates the GPU process automatically.
                        _status.Text = "El proceso gráfico de Chromium se está recuperando…";
                        break;

                    case "RenderProcessUnresponsive":
                        _rendererUnresponsiveSignals++;
                        _status.Text = _rendererUnresponsiveSignals >= 2
                            ? "La página no responde. Prueba Ctrl+R cuando se recupere."
                            : "La página está tardando en responder…";
                        break;

                    case "RenderProcessExited":
                        _rendererUnresponsiveSignals = 0;
                        _status.Text = "El contenido de la pestaña se cerró inesperadamente; intentando recargar…";
                        if (sender is CoreWebView2 failedCore && FindTabForCore(failedCore) is { } failedTab)
                        {
                            failedTab.HasLoadedContent = false;
                            failedTab.IsNavigating = true;
                            failedTab.SuppressHistoryForCurrentNavigation = true;
                            try { failedCore.Reload(); }
                            catch (Exception ex)
                            {
                                failedTab.IsNavigating = false;
                                failedTab.SuppressHistoryForCurrentNavigation = false;
                                CrashLogger.Error("RECOVERY", "Renderer reload failed: " + ex);
                            }
                        }
                        break;

                    case "BrowserProcessExited":
                        _webReady = false;
                        _status.Text = "El motor Chromium se cerró. Guarda tu trabajo y reinicia Nébula.";
                        if (!_browserProcessFailureNotified)
                        {
                            _browserProcessFailureNotified = true;
                            MessageBox.Show(this,
                                "El proceso principal de WebView2 se cerró inesperadamente. Nébula ha guardado un registro en %APPDATA%\\NebulaLite\\diagnostics.log.\n\nCierra y vuelve a abrir el navegador. Si vuelve a ocurrir, comparte ese registro.",
                                "Error del motor Chromium", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        break;

                    default:
                        _status.Text = "Se detectó un fallo recuperable en un proceso de Chromium.";
                        break;
                }
            }));
        }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
    }

    private static string GetZoomSiteKey(string? address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return string.Empty;

        var host = uri.IdnHost.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        return uri.IsDefaultPort ? host : $"{host}:{uri.Port}";
    }

    private void QueueZoomSettingsSave()
    {
        try
        {
            _zoomSaveTimer.Stop();
            TryStartUiTimer(_zoomSaveTimer);
        }
        catch (ObjectDisposedException) { }
    }

    private void RememberCurrentSiteZoom()
    {
        if (string.IsNullOrWhiteSpace(_currentZoomSite) || _web.IsDisposed) return;
        var percent = Math.Clamp((int)Math.Round(_web.ZoomFactor * 100.0), 50, 200);
        _settings.SiteZooms[_currentZoomSite] = percent;
        QueueZoomSettingsSave();
    }

    private void ApplySiteZoom(string? address) => ApplySiteZoomForView(_web, address, true);

    private void ApplySiteZoomForView(WebView2 view, string? address, bool updateActiveSite)
    {
        if (view.IsDisposed) return;
        var site = GetZoomSiteKey(address);
        if (updateActiveSite) _currentZoomSite = site;
        var percent = !string.IsNullOrEmpty(site) && _settings.SiteZooms.TryGetValue(site, out var savedZoom)
            ? Math.Clamp(savedZoom, 50, 200)
            : Math.Clamp(_settings.Zoom, 50, 200);
        _applyingSiteZoom = true;
        try { view.ZoomFactor = percent / 100.0; }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException ex) { CrashLogger.Warning("ZOOM", "Could not apply per-site zoom: " + ex.Message); }
        finally { _applyingSiteZoom = false; }
    }

    private void MainWebZoomFactorChanged(object? sender, EventArgs e)
    {
        if (_applyingSiteZoom || !_webReady || sender is not WebView2 view || view.IsDisposed)
            return;
        var tab = _tabs.FirstOrDefault(item => ReferenceEquals(item.WebView, view));
        if (tab is null) return;
        var site = GetZoomSiteKey(view.CoreWebView2?.Source);
        if (string.IsNullOrEmpty(site)) return;
        if (tab == _activeTab)
        {
            if (_siteNavigationPending) return;
            _currentZoomSite = site;
        }
        var percent = Math.Clamp((int)Math.Round(view.ZoomFactor * 100.0), 50, 200);
        if (_settings.SiteZooms.TryGetValue(site, out var current) && current == percent) return;
        _settings.SiteZooms[site] = percent;
        QueueZoomSettingsSave();
    }

    private void CoreSourceChanged(object? sender, CoreWebView2SourceChangedEventArgs e)
    {
        if (!_webReady || sender is not CoreWebView2 core) return;
        var tab = FindTabForCore(core);
        if (tab is null) return;
        if (!string.IsNullOrWhiteSpace(core.Source) && core.Source != "about:blank") tab.Url = core.Source;
        if (tab == _activeTab) UpdateAddressFromWeb();
    }

    private void CoreDocumentTitleChanged(object? sender, object e)
    {
        if (!_webReady || sender is not CoreWebView2 core) return;
        var tab = FindTabForCore(core);
        if (tab is null) return;
        if (!string.IsNullOrWhiteSpace(core.DocumentTitle)) tab.Title = core.DocumentTitle;
        if (tab == _activeTab) UpdateActiveTitle(core.DocumentTitle);
        else if (IsHandleCreated) BeginInvoke(new Action(BuildTabButtons));
    }

    private void CoreHistoryChanged(object? sender, object e)
    {
        if (!_webReady || sender is not CoreWebView2 core) return;
        if (FindTabForCore(core) == _activeTab) UpdateNavigationButtons();
    }

    private void RestoreOrCreateTabs()
    {
        if (_settings.RestoreSession && File.Exists(_sessionPath))
        {
            try
            {
                var session = JsonSerializer.Deserialize<SessionData>(File.ReadAllText(_sessionPath));
                if (session?.Tabs is { Count: > 0 })
                {
                    foreach (var saved in session.Tabs.Take(20))
                    {
                        var tab = new BrowserTab(saved.Url, saved.Title);
                        tab.History = saved.History ?? new List<string>();
                        tab.HistoryIndex = saved.HistoryIndex;
                        _tabs.Add(tab);
                    }
                    BuildTabButtons();
                    var index = Math.Clamp(session.ActiveIndex, 0, _tabs.Count - 1);
                    SelectTab(_tabs[index]);
                    return;
                }
            }
            catch { }
        }
        AddTab(InternalHome, "Nueva pestaña", true);
    }

    private void AddTab(string url, string title, bool select)
    {
        var tab = new BrowserTab(url, title);
        _tabs.Add(tab);
        if (select || _activeTab is null) SelectTab(tab);
        else BuildTabButtons();
    }

    private void CloseTab(BrowserTab tab)
    {
        if (tab == _floatingTab) CloseFloatingPlayer();
        if (_tabs.Count == 1)
        {
            tab.Favicon?.Dispose();
            tab.Favicon = null;
            tab.Url = InternalHome;
            tab.Title = "Nueva pestaña";
            tab.History.Clear();
            tab.HistoryIndex = -1;
            if (tab == _activeTab) ShowHome();
            BuildTabButtons();
            SaveSession();
            return;
        }

        var index = _tabs.IndexOf(tab);
        var closingView = tab.WebView;
        _tabs.Remove(tab);
        tab.Favicon?.Dispose();
        tab.Favicon = null;
        if (tab == _activeTab)
        {
            var next = _tabs[Math.Clamp(index - 1, 0, _tabs.Count - 1)];
            tab.WebView = null;
            SelectTab(next, allowAutoPictureInPicture: false);
            if (_settings.KeepTabsLoaded) _ = DisposeClosedTabViewWhenSafeAsync(closingView);
        }
        else
        {
            tab.WebView = null;
            if (closingView is not null) DisposeTabWebView(closingView);
            BuildTabButtons();
        }
        SaveSession();
    }

    private async Task DisposeClosedTabViewWhenSafeAsync(WebView2? closingView)
    {
        if (closingView is null) return;
        while ((_tabSwitchInProgress || _isReturningFloatingPlayer) && !IsDisposed) await Task.Delay(25);
        if (!ReferenceEquals(closingView, _web) && !ReferenceEquals(closingView, _floatingWeb))
            DisposeTabWebView(closingView);
    }

    private void DisposeTabWebView(WebView2? view)
    {
        if (view is null || view.IsDisposed || ReferenceEquals(view, _web) || ReferenceEquals(view, _floatingWeb)) return;
        try
        {
            DetachMainWebViewEvents(view);
            view.Parent?.Controls.Remove(view);
            view.Dispose();
        }
        catch (Exception ex) { CrashLogger.Warning("TABS", "Could not dispose an inactive tab view: " + ex.Message); }
    }

    private BrowserTab? FindTabForCore(CoreWebView2? core)
    {
        if (core is null) return null;
        foreach (var tab in _tabs)
            if (tab.WebView?.CoreWebView2 == core) return tab;
        return _floatingWeb?.CoreWebView2 == core ? _floatingTab : null;
    }

    private void ApplyTabRetentionMode(bool wasKeepLoaded, bool keepLoaded)
    {
        if (!_webReady || wasKeepLoaded == keepLoaded) return;
        if (keepLoaded)
        {
            if (_activeTab is not null) _activeTab.WebView = _web;
            foreach (var tab in _tabs)
            {
                if (tab == _activeTab || tab == _floatingTab) continue;
                // In RAM-saver mode inactive pages no longer have a live view. Clear
                // their former loaded flag so the new per-tab view performs navigation.
                if (tab.WebView is null || tab.WebView.IsDisposed)
                {
                    tab.HasLoadedContent = false;
                    tab.IsNavigating = false;
                    tab.SuppressHistoryForCurrentNavigation = false;
                }
            }
            if (_floatingTab is not null && _floatingWeb is { IsDisposed: false })
                _floatingTab.WebView = _floatingWeb;
            _status.Text = "Pestañas cargadas: las páginas visitadas conservarán su estado";
            return;
        }

        foreach (var tab in _tabs)
        {
            if (tab == _activeTab || tab == _floatingTab) continue;
            var view = tab.WebView;
            tab.WebView = null;
            if (view is not null) DisposeTabWebView(view);
            tab.HasLoadedContent = false;
            tab.IsNavigating = false;
            tab.SuppressHistoryForCurrentNavigation = false;
        }
        if (_activeTab is not null) _activeTab.WebView = _web;
        _status.Text = "Ahorro de RAM: se reutiliza una sola vista de navegación";
    }

    private async Task UpdateMainViewMemoryStateAsync()
    {
        // The media WebView is intentionally kept alive and visible in its mini-player.
        // Only the ordinary browsing view may be suspended while the main window is minimized.
        if (_settings.KeepTabsLoaded) return; // Keep background web apps alive; do not suspend their hidden views.
        if (_floatingWeb is null || !_webReady || _web.IsDisposed || _web.CoreWebView2 is null) return;
        try
        {
            if (WindowState == FormWindowState.Minimized)
            {
                _web.Visible = false;
                await _web.CoreWebView2.TrySuspendAsync();
            }
            else if (!_web.Visible)
            {
                _web.Visible = true;
            }
        }
        catch { /* Best-effort only; never suspend the detached playing media view. */ }
    }

    private async Task<bool> IsVideoPlayingAsync(bool requireSound)
    {
        if (!_webReady || _web.IsDisposed || _web.CoreWebView2 is null) return false;
        const string script = """
        (() => {
          const roots = [document];
          const seen = new Set();
          const videos = [];
          while (roots.length) {
            const root = roots.pop();
            if (!root || seen.has(root)) continue;
            seen.add(root);
            let elements = [];
            try { elements = root.querySelectorAll('*'); } catch { continue; }
            for (const element of elements) {
              if (element.tagName === 'VIDEO') videos.push(element);
              if (element.shadowRoot) roots.push(element.shadowRoot);
            }
          }
          return videos.some(v => !v.paused && !v.ended && v.readyState >= 2 && v.videoWidth > 0 && v.videoHeight > 0 && !v.disablePictureInPicture && (REQUIRE_SOUND ? !v.muted && v.volume > 0 : true));
        })()
        """;
        var safeScript = script.Replace("REQUIRE_SOUND", requireSound ? "true" : "false", StringComparison.Ordinal);
        try
        {
            var result = await _web.CoreWebView2.ExecuteScriptAsync(safeScript);
            return string.Equals(result, "true", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private async Task<bool> DetachActiveVideoToMiniPlayerAsync(bool requireSound)
    {
        if (_floatingPlayerForm is not null || !_webReady || _activeTab is null || _activeTab.Url == InternalHome)
            return false;

        if (!await IsVideoPlayingAsync(requireSound)) return false;

        RememberCurrentSiteZoom();
        var mediaView = _web;
        var mediaTab = _activeTab;
        WebView2? nextView = null;
        Form? miniForm = null;
        var eventsDetached = false;
        try
        {
            await ApplyFloatingPlayerStyleAsync(mediaView);

            // The original WebView (and therefore the original YouTube media element,
            // audio stream, cookies and playback position) is moved into the mini-player.
            // A fresh lightweight WebView becomes the one normal browsing surface.
            nextView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.Black,
                Visible = false
            };
            _contentPanel.Controls.Add(nextView);
            await InitializeMainWebViewAsync(nextView);

            var workArea = Screen.FromControl(this).WorkingArea;
            miniForm = CreateFloatingPlayerForm(mediaTab, mediaView, out var viewHost);
            miniForm.Location = new Point(
                Math.Max(workArea.Left + 12, workArea.Right - 520 - 24),
                Math.Max(workArea.Top + 12, workArea.Bottom - 330 - 24));

            DetachMainWebViewEvents(mediaView);
            eventsDetached = true;
            _contentPanel.Controls.Remove(mediaView);
            mediaView.Dock = DockStyle.Fill;
            viewHost.Controls.Add(mediaView);

            _floatingWeb = mediaView;
            _floatingViewHost = viewHost;
            _floatingTab = mediaTab;
            mediaTab.IsFloatingVideo = true;
            _floatingPlayerForm = miniForm;
            miniForm.FormClosed += FloatingPlayerFormClosed;

            _web = nextView;
            _currentZoomSite = string.Empty;
            _siteNavigationPending = false;
            nextView.Visible = true;
            nextView.BringToFront();
            miniForm.Show();
            mediaView.Visible = true;
            mediaView.BringToFront();
            mediaView.Refresh();
            // Reapply after the native control has a real window parent and final bounds.
            await Task.Delay(160);
            if (!mediaView.IsDisposed && mediaView.CoreWebView2 is not null)
                await ApplyFloatingPlayerStyleAsync(mediaView);
            BuildTabButtons();
            return true;
        }
        catch (Exception ex)
        {
            if (miniForm is not null)
            {
                miniForm.FormClosed -= FloatingPlayerFormClosed;
                if (!mediaView.IsDisposed) mediaView.Parent?.Controls.Remove(mediaView);
                if (!miniForm.IsDisposed) { miniForm.Close(); miniForm.Dispose(); }
            }
            if (nextView is not null)
            {
                DetachMainWebViewEvents(nextView);
                nextView.Parent?.Controls.Remove(nextView);
                nextView.Dispose();
            }
            _floatingWeb = null;
            _floatingViewHost = null;
            _floatingPlayerForm = null;
            _floatingTab = null;
            try { await RemoveFloatingPlayerStyleAsync(mediaView); } catch { }
            if (!mediaView.IsDisposed)
            {
                mediaView.Parent?.Controls.Remove(mediaView);
                _contentPanel.Controls.Add(mediaView);
                mediaView.Dock = DockStyle.Fill;
                _web = mediaView;
                if (eventsDetached)
                {
                    await InitializeMainWebViewAsync(mediaView);
                    ApplySiteZoom(mediaView.CoreWebView2?.Source);
                }
            }
            mediaTab.IsFloatingVideo = false;
            _activeTab = mediaTab;
            _webReady = true;
            _status.Text = "No se pudo abrir el mini-reproductor";
            Debug.WriteLine("Nébula mini-player: " + ex);
            return false;
        }
    }

    private async Task OpenFloatingVideoAsync()
    {
        if (_floatingPlayerForm is not null)
        {
            _floatingPlayerForm.Activate();
            return;
        }
        if (_activeTab is null || !await DetachActiveVideoToMiniPlayerAsync(requireSound: false))
        {
            _status.Text = "Reproduce primero un vídeo para abrir el mini-reproductor";
            return;
        }

        var newTab = new BrowserTab(InternalHome, "Nueva pestaña");
        _tabs.Add(newTab);
        SelectTab(newTab);
    }

    private async Task ApplyFloatingPlayerStyleAsync(WebView2 view)
    {
        if (view.IsDisposed || view.CoreWebView2 is null) return;
        const string script = """
        (() => {
          const styleId = '__nebula_mini_player_css__';
          const css = `
            :host { background:#080810 !important; color-scheme:dark !important; }
            html, body { margin:0!important; padding:0!important; width:100%!important; height:100%!important; overflow:hidden!important; background:#080810!important; }
            ytd-masthead, #masthead-container, #secondary, #below, #related, #comments, ytd-comments,
            #chat-container, #panels, #footer, #chips-wrapper, ytd-mini-guide-renderer,
            ytd-watch-next-secondary-results-renderer, ytd-reel-shelf-renderer { display:none!important; }
            ytd-app, ytd-watch-flexy, ytd-player, #columns, #primary, #player, #player-container-outer,
            #player-container-inner, #movie_player, .html5-video-player {
              display:block!important; width:100vw!important; height:100vh!important;
              min-height:100vh!important; max-height:100vh!important; max-width:100vw!important;
              margin:0!important; padding:0!important; background:#000!important;
            }
            ytd-watch-flexy, #movie_player, .html5-video-player { position:fixed!important; inset:0!important; overflow:hidden!important; }
            #primary { max-width:100vw!important; min-width:100vw!important; }
            .html5-video-container { position:absolute!important; inset:0!important; width:100%!important; height:100%!important; background:#000!important; }
            video { position:absolute!important; inset:0!important; width:100%!important; height:100%!important;
              max-width:100%!important; max-height:100%!important; object-fit:contain!important; background:#000!important; }
            .ytp-chrome-top, .ytp-chrome-bottom, .ytp-gradient-top, .ytp-gradient-bottom,
            .ytp-popup, .ytp-tooltip { z-index:2147483000!important; }
          `;
          const roots = [document];
          const seen = new Set();
          while (roots.length) {
            const root = roots.pop();
            if (!root || seen.has(root)) continue;
            seen.add(root);
            try {
              let style = root.querySelector('style[data-nebula-mini="1"]');
              if (!style) {
                style = document.createElement('style');
                style.dataset.nebulaMini = '1';
                (root.head || root).appendChild(style);
              }
              style.textContent = css;
              for (const element of root.querySelectorAll('*')) {
                if (element.shadowRoot) roots.push(element.shadowRoot);
              }
            } catch (_) {}
          }
          document.documentElement.dataset.nebulaMiniPlayer = '1';
          document.documentElement.style.setProperty('background', '#080810', 'important');
          document.body?.style.setProperty('background', '#080810', 'important');
          return true;
        })();
        """;
        try { await view.CoreWebView2.ExecuteScriptAsync(script); } catch { }
        // Keep the page's current zoom while detached; resetting to 100% would
        // mutate the site's saved zoom and can reflow the media page unexpectedly.
    }

    private async Task RemoveFloatingPlayerStyleAsync(WebView2 view)
    {
        if (view.IsDisposed || view.CoreWebView2 is null) return;
        const string script = """
        (() => {
          const roots = [document];
          const seen = new Set();
          while (roots.length) {
            const root = roots.pop();
            if (!root || seen.has(root)) continue;
            seen.add(root);
            try {
              root.querySelectorAll('style[data-nebula-mini="1"]').forEach(style => style.remove());
              for (const element of root.querySelectorAll('*')) if (element.shadowRoot) roots.push(element.shadowRoot);
            } catch (_) {}
          }
          delete document.documentElement.dataset.nebulaMiniPlayer;
          document.documentElement.style.removeProperty('background');
          document.body?.style.removeProperty('background');
          return true;
        })();
        """;
        try { await view.CoreWebView2.ExecuteScriptAsync(script); } catch { }
    }

    private Form CreateFloatingPlayerForm(BrowserTab tab, WebView2 mediaView, out Panel viewHost)
    {
        var surface = Color.FromArgb(13, 13, 20);
        var chrome = Color.FromArgb(25, 23, 37);
        var footerColor = Color.FromArgb(31, 28, 45);
        var accent = GetAccentColor();
        var form = new Form
        {
            Text = "Nébula · Reproductor",
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Size = new Size(560, 360),
            MinimumSize = new Size(360, 250),
            TopMost = true,
            ShowInTaskbar = false,
            BackColor = surface,
            Padding = new Padding(1),
            KeyPreview = true
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

        // Compact title strip: drag the player from anywhere in this row.
        var header = new Panel { Dock = DockStyle.Fill, BackColor = chrome, Margin = Padding.Empty, Padding = new Padding(12, 0, 10, 0) };
        var brandDot = new Label
        {
            Text = "✦", AutoSize = false, TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI Symbol", 12f, FontStyle.Bold), ForeColor = accent,
            Location = new Point(2, 7), Size = new Size(26, 27)
        };
        var title = new Label
        {
            Text = string.IsNullOrWhiteSpace(tab.Title) ? "Reproduciendo vídeo" : ShortTitle(tab.Title),
            AutoEllipsis = true, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = Color.FromArgb(239, 235, 248),
            Location = new Point(34, 4), Size = new Size(440, 34),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        header.Controls.Add(brandDot);
        header.Controls.Add(title);

        // The controls live in a dedicated footer instead of being squeezed beside the title.
        // This makes them consistently visible even on a narrow floating window.
        var footer = new Panel { Dock = DockStyle.Fill, BackColor = footerColor, Margin = Padding.Empty, Padding = new Padding(8, 4, 8, 4) };
        var leftControls = new FlowLayoutPanel
        {
            Dock = DockStyle.Left, Width = 84, Height = 40,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false,
            BackColor = Color.Transparent, Margin = Padding.Empty, Padding = Padding.Empty
        };
        var rightControls = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, Width = 84, Height = 40,
            FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
            BackColor = Color.Transparent, Margin = Padding.Empty, Padding = Padding.Empty
        };
        var stateLabel = new Label
        {
            Text = "REPRODUCIENDO", Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(164, 157, 185),
            Padding = new Padding(10, 0, 0, 0)
        };

        ChromeIconButton MakeMiniButton(string icon, string tip)
        {
            var button = new ChromeIconButton
            {
                IconName = icon,
                Size = new Size(34, 34),
                Margin = new Padding(3, 1, 3, 1),
                BackColor = footerColor,
                ForeColor = Color.FromArgb(226, 221, 240),
                AccentColor = accent,
                HoverColor = Color.FromArgb(61, 52, 82),
                IsWindowControl = false,
                AccessibleName = tip,
                TabStop = false,
                Cursor = Cursors.Hand
            };
            _floatingPlayerToolTip ??= new ToolTip { InitialDelay = 350, ReshowDelay = 100, AutoPopDelay = 5000, ShowAlways = true };
            _floatingPlayerToolTip.SetToolTip(button, tip);
            return button;
        }

        var playButton = MakeMiniButton("Pause", "Pausar vídeo");
        var muteButton = MakeMiniButton("Volume", "Silenciar vídeo");
        var returnButton = MakeMiniButton("ReturnTab", "Volver a la pestaña original");
        var closeButton = MakeMiniButton("Close", "Cerrar reproductor y volver a la pestaña");
        leftControls.Controls.Add(playButton);
        leftControls.Controls.Add(muteButton);
        rightControls.Controls.Add(closeButton);
        rightControls.Controls.Add(returnButton);
        footer.Controls.Add(stateLabel);
        footer.Controls.Add(rightControls);
        footer.Controls.Add(leftControls);

        async Task<string> RunVideoScriptAsync(string script)
        {
            if (mediaView.IsDisposed || mediaView.CoreWebView2 is null) return "none";
            try { return (await mediaView.CoreWebView2.ExecuteScriptAsync(script)).Trim('"'); }
            catch { return "none"; }
        }

        const string togglePlaybackScript = "(() => { const roots=[document], seen=new Set(), videos=[]; while(roots.length){const r=roots.pop();if(!r||seen.has(r))continue;seen.add(r);try{for(const e of r.querySelectorAll('*')){if(e.tagName==='VIDEO')videos.push(e);if(e.shadowRoot)roots.push(e.shadowRoot);}}catch(_){}} const v=videos.find(x=>!x.ended);if(!v)return 'none';if(v.paused){v.play();return 'playing';}v.pause();return 'paused'; })()";
        const string toggleMuteScript = "(() => { const roots=[document], seen=new Set(), videos=[]; while(roots.length){const r=roots.pop();if(!r||seen.has(r))continue;seen.add(r);try{for(const e of r.querySelectorAll('*')){if(e.tagName==='VIDEO')videos.push(e);if(e.shadowRoot)roots.push(e.shadowRoot);}}catch(_){}} const v=videos.find(x=>!x.ended);if(!v)return 'none';v.muted=!v.muted;return v.muted?'muted':'sound'; })()";
        const string pauseScript = "(() => { const roots=[document], seen=new Set(), videos=[]; while(roots.length){const r=roots.pop();if(!r||seen.has(r))continue;seen.add(r);try{for(const e of r.querySelectorAll('*')){if(e.tagName==='VIDEO')videos.push(e);if(e.shadowRoot)roots.push(e.shadowRoot);}}catch(_){}} const v=videos.find(x=>!x.ended);if(v){v.pause();return 'paused';}return 'none'; })()";

        playButton.Click += async (_, _) =>
        {
            var state = await RunVideoScriptAsync(togglePlaybackScript);
            if (state == "playing") { playButton.IconName = "Pause"; _floatingPlayerToolTip?.SetToolTip(playButton, "Pausar vídeo"); stateLabel.Text = "REPRODUCIENDO"; }
            else if (state == "paused") { playButton.IconName = "Play"; _floatingPlayerToolTip?.SetToolTip(playButton, "Reproducir vídeo"); stateLabel.Text = "EN PAUSA"; }
            playButton.Invalidate();
        };
        muteButton.Click += async (_, _) =>
        {
            var state = await RunVideoScriptAsync(toggleMuteScript);
            if (state == "muted") { muteButton.IconName = "Mute"; _floatingPlayerToolTip?.SetToolTip(muteButton, "Activar sonido"); }
            else if (state == "sound") { muteButton.IconName = "Volume"; _floatingPlayerToolTip?.SetToolTip(muteButton, "Silenciar vídeo"); }
            muteButton.Invalidate();
        };
        returnButton.Click += async (_, _) => await ReturnFloatingVideoToTabAsync();
        closeButton.Click += async (_, _) =>
        {
            // Closing the popout returns the still-loaded page to its original tab,
            // but pauses playback so closing the window has an unambiguous effect.
            await RunVideoScriptAsync(pauseScript);
            await ReturnFloatingVideoToTabAsync();
        };

        viewHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black, Margin = Padding.Empty, Padding = Padding.Empty };
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(viewHost, 0, 1);
        layout.Controls.Add(footer, 0, 2);
        form.Controls.Add(layout);

        void DragWindow(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(form.Handle, 0x00A1, (IntPtr)2, IntPtr.Zero);
        }
        header.MouseDown += DragWindow;
        title.MouseDown += DragWindow;
        brandDot.MouseDown += DragWindow;
        header.Resize += (_, _) => title.Width = Math.Max(80, header.ClientSize.Width - 48);
        form.Shown += async (_, _) =>
        {
            ApplyFloatingPlayerRegion(form);
            var state = await RunVideoScriptAsync("(() => {const v=[...document.querySelectorAll('video')].find(x=>!x.ended);return v?(v.paused?'paused':(v.muted?'muted':'playing')):'none';})()");
            if (state == "paused") { playButton.IconName = "Play"; stateLabel.Text = "EN PAUSA"; }
            if (state == "muted") { muteButton.IconName = "Mute"; }
            playButton.Invalidate(); muteButton.Invalidate();
        };
        form.Resize += (_, _) => ApplyFloatingPlayerRegion(form);
        form.FormClosed += (_, _) => { if (!IsDisposed) BuildTabButtons(); };
        form.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; _ = ReturnFloatingVideoToTabAsync(); } };
        return form;
    }

    private static void ApplyFloatingPlayerRegion(Form form)
    {
        if (form.IsDisposed || !form.IsHandleCreated || form.Width < 40 || form.Height < 40) return;
        var region = CreateRoundRectRgn(0, 0, form.Width + 1, form.Height + 1, 18, 18);
        if (region != IntPtr.Zero && SetWindowRgn(form.Handle, region, true) == 0)
            DeleteObject(region);
    }

    private async Task ReturnFloatingVideoToTabAsync()
    {
        // Snapshot nullable fields before the guard. This keeps the references stable
        // throughout the async operation and avoids nullable-flow warnings.
        var mediaView = _floatingWeb;
        var mediaTab = _floatingTab;
        var miniForm = _floatingPlayerForm;
        if (mediaView is null || mediaTab is null || miniForm is null || _isReturningFloatingPlayer)
            return;

        _isReturningFloatingPlayer = true;
        var browsingView = _web;
        try
        {
            await RemoveFloatingPlayerStyleAsync(mediaView);
            var browsingTab = _activeTab;
            if (_settings.KeepTabsLoaded)
            {
                // Keep the page that was opened while the video floated. It becomes a
                // hidden live tab and is restored instantly when selected again.
                if (browsingTab is not null) browsingTab.WebView = browsingView;
                browsingView.Visible = false;
            }
            else
            {
                if (browsingTab is not null) browsingTab.WebView = null;
                DetachMainWebViewEvents(browsingView);
                browsingView.Parent?.Controls.Remove(browsingView);
                browsingView.Dispose();
            }

            miniForm.FormClosed -= FloatingPlayerFormClosed;
            _floatingViewHost?.Controls.Remove(mediaView);
            _floatingViewHost?.Parent?.Controls.Remove(_floatingViewHost);
            _floatingViewHost = null;
            _contentPanel.Controls.Add(mediaView);
            mediaView.Dock = DockStyle.Fill;

            _floatingWeb = null;
            _floatingTab = null;
            _floatingPlayerForm = null;
            mediaTab.IsFloatingVideo = false;
            _web = mediaView;
            mediaTab.WebView = mediaView;
            _activeTab = mediaTab;
            await InitializeMainWebViewAsync(mediaView);
            _webReady = true;

            if (!miniForm.IsDisposed) { miniForm.Close(); miniForm.Dispose(); }
            var currentSource = mediaView.CoreWebView2?.Source;
            ApplySiteZoom(currentSource);
            if (!string.IsNullOrWhiteSpace(currentSource) && currentSource != "about:blank") mediaTab.Url = currentSource;
            if (!string.IsNullOrWhiteSpace(mediaView.CoreWebView2?.DocumentTitle)) mediaTab.Title = mediaView.CoreWebView2.DocumentTitle;
            _isHomePage = mediaTab.Url == InternalHome;
            _address.Text = mediaTab.Url;
            UpdateAddressSecurityIcon();
            UpdateNavigationButtons();
            BuildTabButtons();
            SaveSession();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Nébula return from mini-player: " + ex);
            _status.Text = "No se pudo devolver el vídeo a su pestaña";
        }
        finally { _isReturningFloatingPlayer = false; }
    }

    private void FloatingPlayerFormClosed(object? sender, FormClosedEventArgs e)
    {
        if (_isReturningFloatingPlayer) return;
        if (_floatingTab is not null)
        {
            _floatingTab.IsFloatingVideo = false;
            if (_floatingWeb is { } floatingView && _floatingTab.WebView == floatingView)
            {
                _floatingTab.WebView = null;
                _floatingTab.HasLoadedContent = false;
            }
            if (_floatingWeb?.CoreWebView2 is { } core && !string.IsNullOrWhiteSpace(core.Source) && core.Source != "about:blank")
            {
                _floatingTab.Url = core.Source;
                if (!string.IsNullOrWhiteSpace(core.DocumentTitle)) _floatingTab.Title = core.DocumentTitle;
            }
        }
        var oldWeb = _floatingWeb;
        _floatingWeb = null;
        _floatingViewHost = null;
        _floatingTab = null;
        _floatingPlayerForm = null;
        oldWeb?.Dispose();
        if (!IsDisposed)
        {
            BuildTabButtons();
            SaveSession();
        }
    }

    private void CloseFloatingPlayer()
    {
        if (_floatingPlayerForm is not null)
        {
            _floatingPlayerForm.Close();
            return;
        }
        var closingFloatingView = _floatingWeb;
        _floatingWeb?.Dispose();
        _floatingWeb = null;
        if (_floatingTab is not null)
        {
            _floatingTab.IsFloatingVideo = false;
            if (_floatingTab.WebView == closingFloatingView)
            {
                _floatingTab.WebView = null;
                _floatingTab.HasLoadedContent = false;
            }
        }
        _floatingTab = null;
        BuildTabButtons();
    }

    private async void SelectTab(BrowserTab tab, bool allowAutoPictureInPicture = true)
    {
        if (_tabSwitchInProgress) return;
        if (tab == _floatingTab && _floatingPlayerForm is not null)
        {
            await ReturnFloatingVideoToTabAsync();
            return;
        }
        if (!_webReady)
        {
            _activeTab = tab;
            tab.AnimateSelection = _settings.EnableAnimations;
            BuildTabButtons();
            return;
        }
        if (_activeTab == tab && (!_settings.KeepTabsLoaded || ReferenceEquals(tab.WebView, _web)))
        {
            BuildTabButtons();
            return;
        }

        _tabSwitchInProgress = true;
        var previousTab = _activeTab;
        try
        {
            if (previousTab is not null && previousTab != _floatingTab && !_web.IsDisposed)
            {
                RememberCurrentSiteZoom();
                if (_settings.KeepTabsLoaded)
                {
                    previousTab.WebView = _web;
                }
                else
                {
                    previousTab.WebView = null;
                    previousTab.HasLoadedContent = false;
                    previousTab.IsNavigating = false;
                    previousTab.SuppressHistoryForCurrentNavigation = false;
                }
            }

            // In keep-loaded mode, normal tab switching leaves the page running in its
            // own hidden WebView. Audio/video and live web-app sessions are not detached
            // or navigated away. Automatic PiP remains available in the RAM-saver mode.
            if (!_settings.KeepTabsLoaded && allowAutoPictureInPicture && _floatingPlayerForm is null &&
                previousTab is not null && _settings.AutoPictureInPictureOnTabSwitch)
                await DetachActiveVideoToMiniPlayerAsync(requireSound: true);

            _activeTab = tab;
            tab.AnimateSelection = _settings.EnableAnimations;

            if (_settings.KeepTabsLoaded)
            {
                if (tab.WebView is null || tab.WebView.IsDisposed || tab.WebView.CoreWebView2 is null)
                {
                    tab.HasLoadedContent = false;
                    tab.IsNavigating = false;
                    tab.SuppressHistoryForCurrentNavigation = false;
                    WebView2 view;
                    // On initial startup, or immediately after manually detaching a
                    // video, the current view is an unused browsing surface we can adopt.
                    if (previousTab is null || previousTab == _floatingTab || !_tabs.Contains(previousTab))
                    {
                        view = _web;
                    }
                    else
                    {
                        view = new WebView2
                        {
                            Dock = DockStyle.Fill,
                            DefaultBackgroundColor = Color.White,
                            Visible = false
                        };
                        _contentPanel.Controls.Add(view);
                        tab.WebView = view;
                        try
                        {
                            await InitializeMainWebViewAsync(view);
                        }
                        catch
                        {
                            tab.WebView = null;
                            DisposeTabWebView(view);
                            throw;
                        }
                    }
                    tab.WebView = view;
                }

                var targetView = tab.WebView!;
                if (!ReferenceEquals(_web, targetView))
                {
                    if (!_web.IsDisposed && !ReferenceEquals(_web, _floatingWeb)) _web.Visible = false;
                    _web = targetView;
                }
                if (_web.Parent != _contentPanel)
                {
                    _web.Parent?.Controls.Remove(_web);
                    _contentPanel.Controls.Add(_web);
                }
                _web.Dock = DockStyle.Fill;
                foreach (var other in _tabs)
                {
                    if (other != tab && other.WebView is { IsDisposed: false } otherView && !ReferenceEquals(otherView, _floatingWeb))
                        otherView.Visible = false;
                }
                _web.Visible = true;
                _web.BringToFront();
                _webReady = true;
            }
            else
            {
                foreach (var other in _tabs)
                {
                    if (other == tab || other == _floatingTab || other.WebView is null) continue;
                    var oldView = other.WebView;
                    other.WebView = null;
                    other.HasLoadedContent = false;
                    other.IsNavigating = false;
                    other.SuppressHistoryForCurrentNavigation = false;
                    DisposeTabWebView(oldView);
                }
                tab.WebView = _web;
                _web.Visible = true;
                _web.BringToFront();
            }

            BuildTabButtons();
            if (tab.Url == InternalHome || string.IsNullOrWhiteSpace(tab.Url))
            {
                if (_settings.KeepTabsLoaded && (tab.HasLoadedContent || tab.IsNavigating))
                {
                    _isHomePage = true;
                    _address.Text = InternalHome;
                    _status.Text = tab.IsNavigating ? "Abriendo nueva pestaña…" : "Página de inicio";
                    UpdateNavigationButtons();
                }
                else ShowHome();
                return;
            }

            // Pull the live URL/title back from this tab's own WebView before updating
            // the browser chrome. This is important for SPAs such as WhatsApp Web.
            var liveSource = _web.CoreWebView2?.Source;
            if (_settings.KeepTabsLoaded && (tab.HasLoadedContent || tab.IsNavigating))
            {
                if (!string.IsNullOrWhiteSpace(liveSource) && liveSource != "about:blank") tab.Url = liveSource;
                if (!string.IsNullOrWhiteSpace(_web.CoreWebView2?.DocumentTitle)) tab.Title = _web.CoreWebView2.DocumentTitle;
                _isHomePage = false;
                _address.Text = tab.Url;
                _currentZoomSite = GetZoomSiteKey(liveSource);
                UpdateAddressSecurityIcon();
                UpdateNavigationButtons();
                _status.Text = tab.IsNavigating ? "La pestaña sigue cargando en segundo plano…" : "Pestaña restaurada en memoria";
                BuildTabButtons();
                return;
            }

            _isHomePage = false;
            tab.SuppressHistoryForCurrentNavigation = true;
            tab.IsNavigating = true;
            _address.Text = tab.Url;
            _status.Text = "Cargando pestaña…";
            try { _web.CoreWebView2.Navigate(tab.Url); }
            catch { tab.IsNavigating = false; tab.SuppressHistoryForCurrentNavigation = false; ShowHome(); }
        }
        catch (Exception ex)
        {
            CrashLogger.Error("TABS", "Could not activate tab: " + ex);
            if (previousTab is not null && _tabs.Contains(previousTab))
            {
                _activeTab = previousTab;
                if (previousTab.WebView is { IsDisposed: false } previousView) _web = previousView;
                _web.Visible = true;
                _web.BringToFront();
                _address.Text = previousTab.Url;
                _isHomePage = previousTab.Url == InternalHome;
            }
            _status.Text = "No se pudo abrir esa pestaña; se conservó la anterior";
            BuildTabButtons();
        }
        finally { _tabSwitchInProgress = false; }
    }

    private void ShowHome()
    {
        if (!_webReady) return;
        _activeTab ??= _tabs.FirstOrDefault();
        if (_activeTab is null) return;
        var configured = _settings.HomePage.Trim();
        if (!string.Equals(configured, InternalHome, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(configured))
        {
            NavigateTo(configured);
            return;
        }

        RememberCurrentSiteZoom();
        _currentZoomSite = string.Empty;
        _siteNavigationPending = false;
        _applyingSiteZoom = true;
        try { _web.ZoomFactor = Math.Clamp(_settings.Zoom, 50, 200) / 100.0; }
        finally { _applyingSiteZoom = false; }
        _isHomePage = true;
        _activeTab.IsNavigating = true;
        _activeTab.SuppressHistoryForCurrentNavigation = true;
        _activeTab.Url = InternalHome;
        _activeTab.Title = "Nueva pestaña";
        _address.Text = InternalHome;
        _web.CoreWebView2.NavigateToString(BuildHomeHtml());
        _activeTab.HasLoadedContent = true;
        _status.Text = "Página de inicio · Nébula Lite";
        BuildTabButtons();
        UpdateNavigationButtons();
    }

    private string BuildHomeHtml()
    {
        var accent = HttpUtility.HtmlAttributeEncode(_settings.Accent);
        var searchUrl = HttpUtility.JavaScriptStringEncode(GetSearchBase());
        var light = IsLightTheme;
        var pageBg = light ? "#f4f3f9" : "#101018";
        var pageText = light ? "#282638" : "#f3f0fb";
        var pageMuted = light ? "#777487" : "#a19caf";
        var pagePanel = light ? "#ffffff" : "#1c1b29";
        var pagePanel2 = light ? "#eeedf5" : "#242333";
        var accentSoft = light ? "#e7e0ff" : "#332a4d";
        var motionClass = _settings.EnableAnimations ? "" : "no-motion";
        var googleAvatarMarkup = BuildGoogleAvatarMarkup();
        var bookmarks = _settings.Bookmarks.Take(12).Select(b =>
        {
            var host = Uri.TryCreate(b.Url, UriKind.Absolute, out var uri) ? uri.Host.Replace("www.", "") : "Marcador";
            var glyph = string.IsNullOrWhiteSpace(host) ? "↗" : host[..1].ToUpperInvariant();
            return $"<a class='tile' href='{HttpUtility.HtmlAttributeEncode(b.Url)}'><span class='tile-icon'>{HttpUtility.HtmlEncode(glyph)}</span><span class='tile-title'>{HttpUtility.HtmlEncode(b.Title)}</span><span class='tile-host'>{HttpUtility.HtmlEncode(host)}</span></a>";
        });
        var tiles = string.Join("\n", bookmarks);
        if (string.IsNullOrWhiteSpace(tiles))
        {
            tiles = "<a class='tile' href='https://www.youtube.com'><span class='tile-icon yt'>▶</span><span class='tile-title'>YouTube</span><span class='tile-host'>youtube.com</span></a>" +
                    "<a class='tile' href='https://github.com'><span class='tile-icon gh'>⌘</span><span class='tile-title'>GitHub</span><span class='tile-host'>github.com</span></a>" +
                    "<a class='tile' href='https://www.wikipedia.org'><span class='tile-icon wiki'>W</span><span class='tile-title'>Wikipedia</span><span class='tile-host'>wikipedia.org</span></a>" +
                    "<a class='tile' href='https://www.reddit.com'><span class='tile-icon reddit'>●</span><span class='tile-title'>Reddit</span><span class='tile-host'>reddit.com</span></a>" +
                    "<a class='tile' href='https://mail.google.com'><span class='tile-icon gmail'>M</span><span class='tile-title'>Gmail</span><span class='tile-host'>mail.google.com</span></a>";
        }

        return $$$"""
<!doctype html>
<html lang="es">
<head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Nueva pestaña · Nébula</title>
<style>
:root{--accent:{{{accent}}};--bg:{{{pageBg}}};--panel:{{{pagePanel}}};--panel2:{{{pagePanel2}}};--text:{{{pageText}}};--muted:{{{pageMuted}}};--soft:{{{accentSoft}}}}
*{box-sizing:border-box}html{min-height:100%;scrollbar-color:var(--soft) transparent}body{margin:0;min-height:100vh;background:radial-gradient(ellipse at 74% -8%,color-mix(in srgb,var(--accent) 23%,transparent),transparent 38%),radial-gradient(ellipse at 3% 58%,color-mix(in srgb,var(--accent) 10%,transparent),transparent 32%),linear-gradient(145deg,var(--bg),color-mix(in srgb,var(--bg) 90%,var(--accent)));color:var(--text);font-family:Segoe UI,Arial,sans-serif;display:flex;align-items:center;justify-content:center;padding:42px 28px}
.shell{width:min(1120px,96vw);margin:auto}.topline{display:flex;justify-content:space-between;align-items:center;margin-bottom:58px;animation:nebula-enter .42s cubic-bezier(.16,1,.3,1) both}.brand{display:flex;gap:11px;align-items:center;color:var(--accent);font-size:13px;font-weight:800;letter-spacing:4px}.brand-mark{width:36px;height:36px;display:grid;place-items:center;background:linear-gradient(145deg,color-mix(in srgb,var(--accent) 30%,var(--panel)),var(--soft));border:1px solid color-mix(in srgb,var(--accent) 42%,transparent);border-radius:13px;font-size:18px;box-shadow:0 8px 24px color-mix(in srgb,var(--accent) 12%,transparent)}.date{font-size:11px;color:var(--muted);letter-spacing:.3px}.hero{max-width:790px;margin:0 auto;text-align:center;animation:nebula-enter .48s .035s cubic-bezier(.16,1,.3,1) both}.eyebrow{font-size:11px;letter-spacing:3px;text-transform:uppercase;color:var(--accent);font-weight:750}.title{font-size:clamp(42px,6.4vw,74px);font-weight:680;letter-spacing:-4px;line-height:1.02;margin:17px 0 13px}.subtitle{color:var(--muted);font-size:15px;margin:0 0 34px;letter-spacing:.1px}.search{display:flex;align-items:center;gap:12px;background:linear-gradient(145deg,color-mix(in srgb,var(--panel) 96%,var(--accent)),var(--panel));border:1px solid color-mix(in srgb,var(--text) 13%,transparent);border-radius:22px;padding:10px 11px 10px 19px;box-shadow:0 24px 70px #0003, inset 0 1px 0 #ffffff0a;max-width:790px;margin:auto;transition:.2s}.search:focus-within{border-color:color-mix(in srgb,var(--accent) 70%,transparent);box-shadow:0 0 0 4px color-mix(in srgb,var(--accent) 13%,transparent),0 22px 64px #0003}.search{animation:nebula-enter .48s .08s cubic-bezier(.16,1,.3,1) both}.search-icon{font-size:20px;color:var(--accent)}.search input{flex:1;min-width:0;background:transparent;border:0;outline:0;color:var(--text);font-size:15px;padding:12px 2px}.search input::placeholder{color:var(--muted)}.search button{border:0;border-radius:13px;background:var(--accent);color:#15121f;font-weight:750;padding:0 21px;height:43px;cursor:pointer;transition:.15s}.search button:hover{filter:brightness(1.08);transform:translateY(-1px)}.section-head{display:flex;justify-content:space-between;align-items:center;margin:54px 0 18px;animation:nebula-enter .42s .11s cubic-bezier(.16,1,.3,1) both}.section-title{font-size:13px;font-weight:700;letter-spacing:.5px}.section-hint{color:var(--muted);font-size:11px}.tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:12px}.tile{min-width:0;min-height:92px;text-decoration:none;color:var(--text);background:linear-gradient(145deg,color-mix(in srgb,var(--panel) 97%,var(--accent)),var(--panel));border:1px solid color-mix(in srgb,var(--text) 10%,transparent);border-radius:19px;padding:17px;display:grid;grid-template-columns:40px minmax(0,1fr);grid-template-rows:1fr 1fr;column-gap:12px;align-items:center;transition:.18s;box-shadow:0 7px 22px #0001}.tile:hover{transform:translateY(-4px);border-color:color-mix(in srgb,var(--accent) 64%,transparent);box-shadow:0 17px 38px #0003,0 0 0 3px color-mix(in srgb,var(--accent) 8%,transparent)}.tile:active{transform:translateY(-1px) scale(.985)}.tiles .tile{animation:nebula-tile .42s cubic-bezier(.16,1,.3,1) both}.tiles .tile:nth-child(1){animation-delay:.04s}.tiles .tile:nth-child(2){animation-delay:.075s}.tiles .tile:nth-child(3){animation-delay:.11s}.tiles .tile:nth-child(4){animation-delay:.145s}.tiles .tile:nth-child(5){animation-delay:.18s}.tiles .tile:nth-child(6){animation-delay:.215s}.tiles .tile:nth-child(7){animation-delay:.25s}.tiles .tile:nth-child(8){animation-delay:.285s}.tiles .tile:nth-child(9){animation-delay:.32s}.tiles .tile:nth-child(10){animation-delay:.355s}.tiles .tile:nth-child(11){animation-delay:.39s}.tiles .tile:nth-child(12){animation-delay:.425s}.tile-icon{grid-row:1/3;width:40px;height:40px;border-radius:13px;background:var(--soft);display:grid;place-items:center;color:var(--accent);font-size:18px;font-weight:800}.tile-icon.yt{background:#ffeded;color:#e33142}.tile-icon.gh{background:#292936;color:#fff}.tile-icon.wiki{background:#e8e8ef;color:#424252}.tile-icon.reddit{background:#fff0e8;color:#ff5d19}.tile-icon.gmail{background:#fcebea;color:#d94b43}.tile-title{font-size:12px;font-weight:700;align-self:end;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}.tile-host{font-size:10px;color:var(--muted);align-self:start;margin-top:3px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}.bottom{display:flex;align-items:center;justify-content:space-between;gap:15px;margin-top:48px;color:var(--muted);font-size:10px;animation:nebula-enter .42s .2s cubic-bezier(.16,1,.3,1) both}.account{display:inline-flex;align-items:center;gap:8px;padding:9px 13px;border-radius:30px;border:1px solid color-mix(in srgb,var(--text) 13%,transparent);color:var(--text);text-decoration:none;background:var(--panel);font-size:11px;transition:.15s}.account:hover{border-color:var(--accent);color:var(--accent);transform:translateY(-1px)}.account-avatar{display:inline-grid;place-items:center;width:25px;height:25px;flex:0 0 25px;border-radius:50%;object-fit:cover;overflow:hidden;border:1px solid color-mix(in srgb,var(--text) 15%,transparent);box-shadow:0 2px 7px #0002}.account-avatar-fallback{background:#4285f4;color:white;font-size:13px;font-weight:800;border:0}.account-avatar-host{display:inline-flex;align-items:center;justify-content:center;width:25px;height:25px}
@keyframes nebula-enter{from{opacity:0;transform:translateY(11px)}to{opacity:1;transform:translateY(0)}}@keyframes nebula-tile{from{opacity:0;transform:translateY(9px) scale(.985)}to{opacity:1;transform:translateY(0) scale(1)}}
.search button:active{transform:scale(.97)}
.no-motion *{animation:none!important;transition:none!important;scroll-behavior:auto!important}
@media(prefers-reduced-motion:reduce){*,*::before,*::after{animation:none!important;transition:none!important;scroll-behavior:auto!important}}
@media(max-width:620px){body{padding:26px 16px}.topline{margin-bottom:48px}.title{letter-spacing:-2px}.bottom{flex-direction:column;align-items:flex-start}.tiles{grid-template-columns:repeat(2,minmax(0,1fr))} }
</style>
</head>
<body class="{{{motionClass}}}"><div class="shell"><div class="topline"><div class="brand"><span class="brand-mark">✦</span> NÉBULA</div><div class="date" id="clock">TU ESPACIO EN LA WEB</div></div>
<main class="hero"><div class="eyebrow">Tu navegador · Tu espacio</div><div class="title">¿Qué exploramos<br>hoy?</div><p class="subtitle">Una web más tuya, desde el primer clic.</p>
<form class="search" onsubmit="event.preventDefault();const q=document.getElementById('q').value.trim();if(q)location.href='{{{searchUrl}}}'+encodeURIComponent(q);"><span class="search-icon">⌕</span><input id="q" name="q" autofocus autocomplete="off" placeholder="Buscar o escribir una dirección web…"><button type="submit">Buscar ↗</button></form></main>
<div class="section-head"><span class="section-title">Accesos rápidos</span><span class="section-hint">Tus sitios favoritos, a un clic</span></div><div class="tiles">{{{tiles}}}</div>
<div class="bottom"><span>NÉBULA LITE · CHROMIUM · TU ESPACIO EN LA WEB</span><a class="account" href="https://accounts.google.com/"><span class='account-avatar-host' id='google-avatar-host'>{{{googleAvatarMarkup}}}</span> <span>Cuenta de Google</span></a></div></div>
<script>const c=document.getElementById('clock');function tick(){const d=new Date();const h=d.getHours();const greet=h<12?'BUENOS DÍAS':h<19?'BUENAS TARDES':'BUENAS NOCHES';c.textContent=greet+'  ·  '+d.toLocaleDateString('es-EC',{weekday:'long',day:'numeric',month:'long'}).toUpperCase()}tick();</script>
</body></html>
""";
    }

    private static string GetSearchBase(string engine) => engine switch
    {
        "Google" => "https://www.google.com/search?q=",
        "Bing" => "https://www.bing.com/search?q=",
        "Brave Search" => "https://search.brave.com/search?q=",
        _ => "https://duckduckgo.com/?q="
    };

    private string GetSearchBase() => GetSearchBase(_settings.SearchEngine);

    private void NavigateTo(string input)
    {
        if (!_webReady || _activeTab is null) return;
        var text = input.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;
        string destination;
        if (Uri.TryCreate(text, UriKind.Absolute, out var absolute) && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps || absolute.Scheme == Uri.UriSchemeFile))
        {
            destination = absolute.ToString();
        }
        else if (!text.Contains(' ') && text.Contains('.') && !text.StartsWith("nebula://", StringComparison.OrdinalIgnoreCase))
        {
            destination = "https://" + text;
        }
        else
        {
            destination = GetSearchBase() + Uri.EscapeDataString(text);
        }

        _isHomePage = false;
        if (_activeTab is not null)
        {
            _activeTab.SuppressHistoryForCurrentNavigation = false;
            _activeTab.IsNavigating = true;
            _activeTab.HasLoadedContent = false;
        }
        try
        {
            _web.CoreWebView2.Navigate(destination);
            _status.Text = "Navegando…";
        }
        catch (Exception ex)
        {
            if (_activeTab is not null)
            {
                _activeTab.IsNavigating = false;
                _activeTab.SuppressHistoryForCurrentNavigation = false;
                _activeTab.HasLoadedContent = _web.CoreWebView2?.Source is { Length: > 0 } currentSource && currentSource != "about:blank";
            }
            MessageBox.Show(this, "No se pudo abrir la dirección.\n\n" + ex.Message, "Navegación", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void AddressKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter) return;
        e.SuppressKeyPress = true;
        NavigateTo(_address.Text);
        _web.Focus();
    }

    // YouTube and other HTML5 players raise this when their own fullscreen player opens.
    // Hide all browser chrome (tabs, address bar and status strip), leaving only the video.
    private void CoreContainsFullScreenElementChanged(object? sender, object e)
    {
        if (!_webReady || sender != _web.CoreWebView2) return;
        var isFull = _web.CoreWebView2.ContainsFullScreenElement;
        if (InvokeRequired) { BeginInvoke(new Action(() => SetPageFullScreen(isFull))); return; }
        SetPageFullScreen(isFull);
    }

    private void SetPageFullScreen(bool enabled)
    {
        _youtubeFullScreen = enabled;
        UpdateChromeVisibility();
        if (enabled) _web.Focus();
    }

    private void UpdateChromeVisibility()
    {
        var hidden = _youtubeFullScreen || _fullScreen;
        if (_chromeHidden == hidden || _rootLayout is null) return;
        _chromeHidden = hidden;
        if (hidden)
        {
            _previousBorderStyle = FormBorderStyle;
            _previousWindowState = WindowState;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            _rootLayout.RowStyles[0].Height = 0;
            _rootLayout.RowStyles[1].Height = 0;
            _tabsHeader?.Hide();
            _navPanel.Hide();
            _statusPanel?.Hide();
            _sidebarPanel.Hide();
        }
        else
        {
            _rootLayout.RowStyles[0].Height = _chromeTabHeight;
            _rootLayout.RowStyles[1].Height = _chromeNavHeight;
            _tabsHeader?.Show();
            _navPanel.Show();
            _statusPanel?.Show();
            _sidebarCurrentWidth = _settings.VerticalTabs && _settings.SidebarPinned ? SidebarExpandedWidth : 0;
            _sidebarTargetWidth = _sidebarCurrentWidth;
            _sidebarDismissedUntilEdge = !_settings.SidebarPinned;
            _sidebarPanel.Width = Math.Max(1, _sidebarCurrentWidth);
            _sidebarPanel.Visible = _settings.VerticalTabs && _settings.SidebarPinned;
            FormBorderStyle = _previousBorderStyle;
            WindowState = _previousWindowState;
        }
        _rootLayout.PerformLayout();
    }

    private void CoreNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!_webReady || sender is not CoreWebView2 core) return;
        var tab = FindTabForCore(core);
        if (tab is null || string.IsNullOrWhiteSpace(e.Uri) || e.Uri == "about:blank") return;
        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var navigationUri) && (navigationUri.Scheme == "http" || navigationUri.Scheme == "https"))
            CrashLogger.Info("NAVIGATION", $"Start host={navigationUri.Host}; tabCount={_tabs.Count}; redirected={e.IsRedirected}.");
        var isActive = tab == _activeTab;
        if (isActive)
        {
            RememberCurrentSiteZoom();
            _siteNavigationPending = true;
            _isHomePage = false;
        }
        if (!tab.SuppressHistoryForCurrentNavigation && !e.IsRedirected && Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) &&
            (uri.Scheme == "http" || uri.Scheme == "https"))
            RecordHistory(tab, e.Uri);
        tab.Url = e.Uri;
        tab.IsNavigating = true;
        tab.HasLoadedContent = false;
        if (!IsHandleCreated) return;
        BeginInvoke(new Action(() =>
        {
            if (tab == _activeTab && !_isHomePage) _address.Text = tab.Url;
            BuildTabButtons();
        }));
    }

    private void CoreNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!_webReady || sender is not CoreWebView2 core) return;
        var tab = FindTabForCore(core);
        if (tab is null) return;
        var isActive = tab == _activeTab;
        tab.IsNavigating = false;
        tab.SuppressHistoryForCurrentNavigation = false;
        tab.HasLoadedContent = true;
        var source = core.Source;
        if (!e.IsSuccess)
        {
            var failedHost = Uri.TryCreate(source, UriKind.Absolute, out var failedUri) ? failedUri.Host : "unknown";
            CrashLogger.Error("NAVIGATION", $"Load failed host={failedHost}; webError={e.WebErrorStatus}; openTabs={_tabs.Count}.");
        }
        else
        {
            var completedHost = Uri.TryCreate(source, UriKind.Absolute, out var completedUri) ? completedUri.Host : "internal";
            CrashLogger.Debug("NAVIGATION", $"Load completed host={completedHost}; openTabs={_tabs.Count}.");
            if (IsGoogleIdentityPage(source)) _ = TryCaptureGoogleAvatarAsync(core, source);
        }
        if (!string.IsNullOrWhiteSpace(source) && source != "about:blank") tab.Url = source;
        if (!string.IsNullOrWhiteSpace(core.DocumentTitle)) tab.Title = core.DocumentTitle;
        if (tab.WebView is { IsDisposed: false } view) ApplySiteZoomForView(view, source, isActive);

        if (tab.WebView is { IsDisposed: false } cssView && tab.Url != InternalHome)
            _ = ApplyCustomCssToViewAsync(cssView);

        if (e.IsSuccess && tab.Url != InternalHome)
        {
            _library.AddHistory(tab.Url, tab.Title);
            var autofillView = tab.WebView is { IsDisposed: false } liveView ? liveView : (isActive ? _web : null);
            if (autofillView is not null) _ = ApplyBrowserAutofillAsync(autofillView);
        }

        if (isActive)
        {
            _siteNavigationPending = false;
            _rendererUnresponsiveSignals = 0;
            if (!_isHomePage)
            {
                _address.Text = tab.Url;
                UpdateAddressSecurityIcon();
            }
            _status.Text = e.IsSuccess ? "Listo" : "No se pudo cargar la página";
            UpdateNavigationButtons();
        }
        if (IsHandleCreated) BeginInvoke(new Action(BuildTabButtons));
    }

    private async void CoreFaviconChanged(object? sender, object e)
    {
        if (!_webReady || sender is not CoreWebView2 core) return;
        var tab = FindTabForCore(core);
        if (tab is null) return;
        var sourceAtStart = core.Source;
        try
        {
            using var stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            Image? nextIcon = null;
            if (stream is not null)
            {
                using var memory = new MemoryStream();
                await stream.CopyToAsync(memory);
                if (memory.Length > 0)
                {
                    memory.Position = 0;
                    using var sourceImage = Image.FromStream(memory);
                    nextIcon = new Bitmap(sourceImage);
                }
            }
            if (IsDisposed || !_tabs.Contains(tab) || core.Source != sourceAtStart)
            {
                nextIcon?.Dispose();
                return;
            }
            tab.Favicon?.Dispose();
            tab.Favicon = nextIcon;
            if (IsHandleCreated) BeginInvoke(new Action(BuildTabButtons));
        }
        catch { }
    }

    private void CoreNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        if (sender is not CoreWebView2 core || FindTabForCore(core) is null) return;
        e.Handled = true;
        if (!string.IsNullOrWhiteSpace(e.Uri))
            BeginInvoke(new Action(() => AddTab(e.Uri, "Nueva pestaña", true)));
    }

    private void CoreDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        if (sender is not CoreWebView2 core || FindTabForCore(core) is null) return;
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(downloads);
        if (string.IsNullOrWhiteSpace(e.ResultFilePath))
        {
            var suggested = "descarga";
            try
            {
                if (Uri.TryCreate(e.DownloadOperation.Uri, UriKind.Absolute, out var source))
                    suggested = Path.GetFileName(source.LocalPath);
            }
            catch { }
            if (string.IsNullOrWhiteSpace(suggested)) suggested = "descarga";
            var invalidFileNameChars = Path.GetInvalidFileNameChars();
            suggested = string.Concat(suggested.Select(ch => invalidFileNameChars.Contains(ch) ? '_' : ch));
            if (string.IsNullOrWhiteSpace(suggested)) suggested = "descarga";
            var candidate = Path.Combine(downloads, suggested);
            var name = Path.GetFileNameWithoutExtension(candidate);
            var extension = Path.GetExtension(candidate);
            var index = 2;
            while (File.Exists(candidate) || _library.Downloads.Any(x =>
                string.Equals(x.FilePath, candidate, StringComparison.OrdinalIgnoreCase)
                && (x.State is "Descargando" or "Pausada" or "Interrumpida")))
                candidate = Path.Combine(downloads, $"{name} ({index++}){extension}");
            e.ResultFilePath = candidate;
        }

        var entry = _library.AddDownload(e.DownloadOperation);
        var downloadHost = Uri.TryCreate(e.DownloadOperation.Uri, UriKind.Absolute, out var downloadUri) ? downloadUri.Host : "unknown";
        CrashLogger.Info("DOWNLOAD", $"Download started host={downloadHost}; extension={Path.GetExtension(entry.FileName)}.");
        _status.Text = "Descargando: " + entry.FileName;
        e.DownloadOperation.BytesReceivedChanged += (_, _) =>
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(() => _library.UpdateDownload(entry, persist: false))); }
            catch { }
        };
        e.DownloadOperation.StateChanged += (_, _) =>
        {
            try
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(() =>
                {
                    _library.UpdateDownload(entry);
                    _status.Text = entry.State switch
                    {
                        "Completada" => "Descarga completada · " + entry.FileName,
                        "Pausada" => "Descarga pausada · " + entry.FileName,
                        "Cancelada" => "Descarga cancelada · " + entry.FileName,
                        "Interrumpida" => "Descarga interrumpida · " + entry.FileName,
                        _ => "Descargando: " + entry.FileName
                    };
                }));
            }
            catch { }
        };
    }

    private void CoreWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!_settings.SavePasswords || sender is not CoreWebView2 core) return;
        try
        {
            var raw = e.TryGetWebMessageAsString();
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (!root.TryGetProperty("type", out var type) || type.GetString() != "nebula-credential") return;
            var origin = BrowserLibrary.NormalizeOrigin(root.GetProperty("origin").GetString() ?? string.Empty);
            var sourceOrigin = BrowserLibrary.NormalizeOrigin(e.Source);
            var username = root.GetProperty("username").GetString() ?? string.Empty;
            var password = root.GetProperty("password").GetString() ?? string.Empty;
            if (origin.Length == 0 || !string.Equals(origin, sourceOrigin, StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password)) return;

            var promptKey = origin + "|" + username;
            if (_credentialPromptTimes.TryGetValue(promptKey, out var lastPrompt) && DateTime.Now - lastPrompt < TimeSpan.FromSeconds(25)) return;
            _credentialPromptTimes[promptKey] = DateTime.Now;

            if (!IsHandleCreated || IsDisposed) return;
            BeginInvoke(new Action(async () =>
            {
                if (IsDisposed || !_settings.SavePasswords) return;
                var exists = _library.Credentials.Any(x => string.Equals(x.Origin, origin, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(x.Username, username, StringComparison.OrdinalIgnoreCase));
                var host = Uri.TryCreate(origin, UriKind.Absolute, out var parsed) ? parsed.Host : origin;
                var answer = MessageBox.Show(this,
                    $"¿Deseas {(exists ? "actualizar" : "guardar")} esta contraseña?\n\nSitio: {host}\nUsuario: {username}\n\nLa clave se protegerá con el cifrado de Windows.",
                    "Nébula · Gestor de contraseñas", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return;
                try
                {
                    _library.StoreCredential(origin, username, password);
                    var view = EnumerateLiveWebViews().FirstOrDefault(v => v.CoreWebView2 == core);
                    if (view is not null) await ApplyBrowserAutofillAsync(view);
                    _status.Text = "Contraseña guardada de forma protegida";
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "No se pudo proteger la contraseña.\n\n" + ex.Message, "Gestor de contraseñas", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }));
        }
        catch (Exception ex) { CrashLogger.Warning("PASSWORDS", "Could not process a submitted login form: " + ex.Message); }
    }

    private async Task ApplyBrowserAutofillAsync(WebView2 view)
    {
        if (view.IsDisposed || view.CoreWebView2 is not { } core || string.IsNullOrWhiteSpace(core.Source)) return;
        var origin = BrowserLibrary.NormalizeOrigin(core.Source);
        if (origin.Length == 0) return;
        var credentials = _settings.SavePasswords
            ? _library.FindCredentials(origin).Select(x => (object)new { username = x.Username, password = x.Password }).ToList()
            : new List<object>();
        var profiles = _settings.EnableAutofill
            ? _library.AutofillProfiles.Select(x => (object)new
            {
                name = x.Name, email = x.Email, phone = x.Phone, address = x.Address,
                city = x.City, region = x.Region, postalCode = x.PostalCode, country = x.Country
            }).ToList()
            : new List<object>();
        var payload = JsonSerializer.Serialize(new { origin, credentials, profiles });
        var script = $$"""
            (() => {
              const data = {{payload}};
              if (location.origin !== data.origin) return;
              if (window.__nebulaAutofillState) {
                window.__nebulaAutofillState.update(data);
                return;
              }
              let currentData = data;
              const getProfile = (index = 0) => currentData.profiles[index] || null;
              const hasCredentials = () => currentData.credentials.length > 0;
              const hasProfile = () => currentData.profiles.some(profile => profile && Object.values(profile).some(Boolean));
              if (!hasCredentials() && !hasProfile()) return;
              const keyOf = el => ((el.autocomplete || '') + ' ' + (el.name || '') + ' ' + (el.id || '') + ' ' + (el.placeholder || '') + ' ' + (el.getAttribute('aria-label') || '')).toLowerCase();
              const visible = el => !!(el.offsetWidth || el.offsetHeight || el.getClientRects().length);
              const fields = () => Array.from(document.querySelectorAll('input,textarea,select')).filter(el => !el.disabled && !el.readOnly && el.type !== 'hidden' && visible(el));
              const profileMappings = [
                [/name|given-name|full.?name/, 'name'], [/email/, 'email'], [/tel|phone/, 'phone'],
                [/street-address|address|address-line/, 'address'], [/address-level2|city/, 'city'],
                [/address-level1|state|province|region/, 'region'], [/postal|zip/, 'postalCode'], [/country/, 'country']
              ];
              const setValue = (el, value) => {
                if (!el || !value || el.value) return;
                const proto = el instanceof HTMLTextAreaElement ? HTMLTextAreaElement.prototype
                  : el instanceof HTMLSelectElement ? HTMLSelectElement.prototype : HTMLInputElement.prototype;
                const descriptor = Object.getOwnPropertyDescriptor(proto, 'value');
                if (descriptor && descriptor.set) descriptor.set.call(el, value); else el.value = value;
                el.dispatchEvent(new Event('input', { bubbles: true }));
                el.dispatchEvent(new Event('change', { bubbles: true }));
              };
              const container = document.createElement('div');
              container.setAttribute('aria-label', 'Autocompletado de Nébula');
              Object.assign(container.style, {
                position: 'fixed', right: '18px', bottom: '18px', zIndex: '2147483647',
                display: 'none', padding: '9px', borderRadius: '12px',
                background: '#171824', border: '1px solid #55566d',
                boxShadow: '0 8px 28px rgba(0,0,0,.38)', font: '13px Segoe UI, sans-serif',
                gap: '7px', alignItems: 'center'
              });
              const recordSelect = document.createElement('select');
              Object.assign(recordSelect.style, {
                display: 'none', maxWidth: '190px', padding: '8px', borderRadius: '7px',
                background: '#28293a', color: '#fff', border: '1px solid #55566d', font: '12px Segoe UI, sans-serif'
              });
              const fillButton = document.createElement('button');
              fillButton.type = 'button';
              Object.assign(fillButton.style, {
                border: '0', borderRadius: '8px', padding: '10px 14px',
                color: '#fff', background: '#7770e8', font: '600 13px Segoe UI, sans-serif', cursor: 'pointer'
              });
              const shadow = container.attachShadow({ mode: 'closed' });
              shadow.append(recordSelect, fillButton);
              (document.body || document.documentElement).appendChild(container);
              let mode = '';
              let focused = null;
              let passwordTarget = null;
              const showPrompt = (kind, element, passwordField = null) => {
                mode = kind; focused = element; passwordTarget = passwordField;
                recordSelect.replaceChildren();
                const records = kind === 'password' ? currentData.credentials : currentData.profiles;
                if (records.length > 1) {
                  records.forEach((record, index) => {
                    const option = document.createElement('option');
                    option.value = String(index);
                    option.textContent = kind === 'password' ? (record.username || `Cuenta ${index + 1}`) : (record.name || `Perfil ${index + 1}`);
                    recordSelect.appendChild(option);
                  });
                  recordSelect.style.display = 'block';
                } else recordSelect.style.display = 'none';
                fillButton.textContent = kind === 'password' ? '🔐  Rellenar credenciales' : '✦  Completar con Nébula';
                container.style.display = 'flex';
              };
              document.addEventListener('focusin', event => {
                const element = event.target;
                if (!(element instanceof HTMLElement) || !element.matches('input,textarea,select')) return;
                const formFields = fields();
                const passwords = formFields.filter(el => el instanceof HTMLInputElement && el.type === 'password');
                const sameFormPasswords = passwords.filter(field => !element.form || field.form === element.form);
                const isLoginField = /username|email|user|login|account/.test(keyOf(element)) || element.type === 'email';
                if (hasCredentials() && (passwords.includes(element) || (isLoginField && sameFormPasswords.length))) {
                  showPrompt('password', element, passwords.includes(element) ? element : sameFormPasswords[0]);
                  return;
                }
                const profileMatches = currentData.profiles.some(profile =>
                  profileMappings.some(([pattern, key]) => profile[key] && pattern.test(keyOf(element))));
                if (hasProfile() && profileMatches) { showPrompt('profile', element); return; }
                container.style.display = 'none';
                mode = ''; focused = null; passwordTarget = null;
              }, true);
              document.addEventListener('focusout', event => {
                if (event.target === focused) setTimeout(() => {
                  if (!container.matches(':hover') && !container.contains(document.activeElement)) container.style.display = 'none';
                }, 160);
              }, true);
              fillButton.addEventListener('mousedown', event => event.preventDefault());
              fillButton.addEventListener('click', event => {
                if (!event.isTrusted) return;
                if (mode === 'password' && hasCredentials()) {
                  const credentials = currentData.credentials;
                  const selectedIndex = Math.max(0, Math.min(credentials.length - 1, Number(recordSelect.value) || 0));
                  const credential = credentials[selectedIndex];
                  const targetPassword = passwordTarget || (focused instanceof HTMLInputElement && focused.type === 'password' ? focused : null);
                  const form = targetPassword && targetPassword.form;
                  const candidates = fields().filter(el => !form || el.form === form);
                  const user = candidates.find(el => el !== targetPassword && /username|email|user|login|account/.test(keyOf(el)))
                    || candidates.find(el => el instanceof HTMLInputElement && el.type === 'email')
                    || candidates.find(el => el instanceof HTMLInputElement && el.type === 'text');
                  setValue(user, credential.username);
                  setValue(targetPassword, credential.password);
                } else if (mode === 'profile' && hasProfile()) {
                  const selectedIndex = Math.max(0, Math.min(currentData.profiles.length - 1, Number(recordSelect.value) || 0));
                  const profile = getProfile(selectedIndex);
                  const candidates = fields();
                  for (const field of candidates) {
                    if (field instanceof HTMLInputElement && field.type === 'password') continue;
                    const key = keyOf(field);
                    const match = profileMappings.find(([pattern, name]) => profile[name] && pattern.test(key));
                    if (match) setValue(field, profile[match[1]]);
                  }
                }
                container.style.display = 'none';
                mode = ''; focused = null; passwordTarget = null;
              });
              window.__nebulaAutofillState = {
                update(nextData) {
                  currentData = nextData;
                  if (!hasCredentials() && !hasProfile()) {
                    container.style.display = 'none';
                    mode = ''; focused = null; passwordTarget = null;
                  }
                }
              };
            })();
            """;
        try { await core.ExecuteScriptAsync(script); }
        catch (Exception ex) { CrashLogger.Warning("AUTOFILL", "Could not apply autofill script: " + ex.Message); }
    }

    private static void RecordHistory(BrowserTab tab, string url)
    {
        if (tab.HistoryIndex >= 0 && tab.HistoryIndex < tab.History.Count && tab.History[tab.HistoryIndex] == url)
            return;
        if (tab.HistoryIndex < tab.History.Count - 1 && tab.HistoryIndex >= 0)
            tab.History.RemoveRange(tab.HistoryIndex + 1, tab.History.Count - tab.HistoryIndex - 1);
        if (tab.History.Count == 0 || tab.History[^1] != url)
        {
            tab.History.Add(url);
            if (tab.History.Count > 80) tab.History.RemoveAt(0);
        }
        tab.HistoryIndex = tab.History.Count - 1;
    }

    private void GoBack()
    {
        if (_activeTab is null || _activeTab.HistoryIndex <= 0) return;
        _activeTab.HistoryIndex--;
        NavigateHistoryEntry(_activeTab.History[_activeTab.HistoryIndex]);
    }

    private void GoForward()
    {
        if (_activeTab is null || _activeTab.HistoryIndex >= _activeTab.History.Count - 1) return;
        _activeTab.HistoryIndex++;
        NavigateHistoryEntry(_activeTab.History[_activeTab.HistoryIndex]);
    }

    private void NavigateHistoryEntry(string url)
    {
        _isHomePage = false;
        if (_activeTab is not null)
        {
            _activeTab.Url = url;
            _activeTab.SuppressHistoryForCurrentNavigation = true;
            _activeTab.IsNavigating = true;
            _activeTab.HasLoadedContent = false;
        }
        _address.Text = url;
        try { _web.CoreWebView2.Navigate(url); }
        catch (Exception ex)
        {
            if (_activeTab is not null)
            {
                _activeTab.IsNavigating = false;
                _activeTab.SuppressHistoryForCurrentNavigation = false;
                _activeTab.HasLoadedContent = _web.CoreWebView2?.Source is { Length: > 0 } currentSource && currentSource != "about:blank";
            }
            CrashLogger.Error("NAVIGATION", "History navigation failed: " + ex.Message);
        }
        UpdateNavigationButtons();
    }

    private void UpdateNavigationButtons()
    {
        if (InvokeRequired) { BeginInvoke(new Action(UpdateNavigationButtons)); return; }
        _back.Enabled = _activeTab is not null && _activeTab.HistoryIndex > 0;
        _forward.Enabled = _activeTab is not null && _activeTab.HistoryIndex >= 0 && _activeTab.HistoryIndex < _activeTab.History.Count - 1;
        _reload.Enabled = _webReady;
    }

    private void UpdateAddressFromWeb()
    {
        if (_isHomePage || _activeTab is null) return;
        var source = _web.CoreWebView2?.Source;
        if (!string.IsNullOrWhiteSpace(source) && source != "about:blank")
        {
            _activeTab.Url = source;
            _address.Text = source;
            UpdateAddressSecurityIcon();
        }
    }

    private void UpdateAddressSecurityIcon()
    {
        if (_address.Focused) { _addressIcon.Text = "⌕"; return; }
        if (_activeTab?.Url == InternalHome) { _addressIcon.Text = "✦"; return; }
        if (Uri.TryCreate(_activeTab?.Url, UriKind.Absolute, out var uri))
            _addressIcon.Text = uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "🔒" : "ⓘ";
        else _addressIcon.Text = "⌕";
    }

    private void UpdateActiveTitle(string? title)
    {
        if (_activeTab is null || _isHomePage) return;
        if (!string.IsNullOrWhiteSpace(title)) _activeTab.Title = title;
        BuildTabButtons();
    }

    private async void ApplyCustomCssAsync()
    {
        if (!_webReady || _isHomePage) return;
        await ApplyCustomCssToViewAsync(_web);
    }

    private async Task ApplyCustomCssToViewAsync(WebView2 view)
    {
        if (!_webReady || view.IsDisposed || view.CoreWebView2 is null || string.IsNullOrWhiteSpace(_settings.CustomCss)) return;
        try
        {
            var css = JsonSerializer.Serialize(_settings.CustomCss);
            var script = "(()=>{let s=document.getElementById('__nebula_custom_css__');if(!s){s=document.createElement('style');s.id='__nebula_custom_css__';document.documentElement.appendChild(s);}s.textContent=" + css + ";})();";
            await view.CoreWebView2.ExecuteScriptAsync(script);
        }
        catch { }
    }

    private void BuildTabButtons()
    {
        if (_tabBar.IsDisposed) return;
        _tabBar.SuspendLayout();
        foreach (Control oldTab in _tabBar.Controls) oldTab.Dispose();
        _tabBar.Controls.Clear();

        var vertical = _settings.VerticalTabs;
        var availableWidth = Math.Max(0, _tabBar.ClientSize.Width - 16);
        var countForFit = Math.Max(1, Math.Min(_tabs.Count, 5));
        var fittedWidth = countForFit > 0 ? (availableWidth / countForFit) - 7 : 196;
        var preferredWidth = _settings.CompactMode ? 204 : 232;
        var tabWidth = vertical ? Math.Max(190, _sidebarPanel.ClientSize.Width - 25) :
            (_tabs.Count <= 1 ? preferredWidth : Math.Clamp(fittedWidth, 148, preferredWidth));
        var tabHeight = vertical ? (_settings.CompactMode ? 44 : 50) : (_settings.CompactMode ? 40 : 45);

        foreach (var tab in _tabs)
        {
            var active = tab == _activeTab;
            var accent = GetAccentColor();
            var panel = GetPanelColor();
            var idleSurface = IsLightTheme
                ? Color.FromArgb(238, 238, 246)
                : Color.FromArgb(24, 25, 35);
            var activeSurface = BlendColors(panel, accent, IsLightTheme ? 0.16f : 0.20f);

            var item = new NebulaTabItem(
                tab.IsFloatingVideo ? "◉ " + ShortTitle(tab.Title) : ShortTitle(tab.Title),
                GetTabGlyph(tab),
                tab.Favicon,
                active,
                tabWidth,
                tabHeight,
                panel,
                idleSurface,
                activeSurface,
                GetForegroundColor(),
                GetMutedColor(),
                accent,
                vertical,
                _settings.EnableAnimations,
                tab.AnimateSelection)
            {
                Tag = tab,
                Margin = vertical ? new Padding(2, 3, 2, 5) : new Padding(3, 2, 8, 2),
                ContextMenuStrip = CreateTabContextMenu(tab)
            };
            item.Selected += (_, _) => SelectTab(tab);
            item.CloseRequested += (_, _) => CloseTab(tab);

            var tips = _tabBar.Tag as ToolTip;
            tips?.SetToolTip(item, tab.Title + "\n" + tab.Url + "\nClic derecho para más opciones");
            _tabBar.Controls.Add(item);
            tab.AnimateSelection = false;
        }

        _tabBar.ResumeLayout();
    }

    private ContextMenuStrip CreateTabContextMenu(BrowserTab tab)
    {
        var tabMenu = new ContextMenuStrip();
        StyleMenu(tabMenu);
        var reload = new ToolStripMenuItem("⟳   Recargar pestaña") { Enabled = tab.WebView?.CoreWebView2 is not null };
        reload.Click += (_, _) => { if (tab.WebView?.CoreWebView2 is { } core) core.Reload(); };
        var isMuted = tab.WebView?.CoreWebView2?.IsMuted ?? false;
        var mute = new ToolStripMenuItem(isMuted ? "◖   Activar sonido" : "◖   Silenciar pestaña") { Enabled = tab.WebView?.CoreWebView2 is not null };
        mute.Click += (_, _) =>
        {
            if (tab.WebView?.CoreWebView2 is { } core)
            {
                core.IsMuted = !core.IsMuted;
                BuildTabButtons();
            }
        };
        var duplicate = new ToolStripMenuItem("⧉   Duplicar pestaña");
        duplicate.Click += (_, _) => AddTab(tab.Url, tab.Title, true);
        var copyAddress = new ToolStripMenuItem("↗   Copiar dirección");
        copyAddress.Click += (_, _) => { if (tab.Url != InternalHome) Clipboard.SetText(tab.Url); };
        var closeOthers = new ToolStripMenuItem("⊟   Cerrar las otras pestañas");
        closeOthers.Click += (_, _) =>
        {
            var removedTabs = _tabs.Where(existing => existing != tab).ToList();
            var removedActiveView = removedTabs.FirstOrDefault(existing => existing == _activeTab)?.WebView;
            if (_floatingTab is not null && _floatingTab != tab) CloseFloatingPlayer();
            foreach (var removed in removedTabs)
            {
                removed.Favicon?.Dispose();
                if (removed.WebView is { } removedView && !ReferenceEquals(removedView, _web)) DisposeTabWebView(removedView);
                removed.WebView = null;
            }
            _tabs.RemoveAll(existing => existing != tab);
            SelectTab(tab);
            if (_settings.KeepTabsLoaded && removedActiveView is not null)
                _ = DisposeClosedTabViewWhenSafeAsync(removedActiveView);
            BuildTabButtons();
            SaveSession();
        };
        var closeCurrent = new ToolStripMenuItem("×   Cerrar pestaña");
        closeCurrent.Click += (_, _) => CloseTab(tab);
        tabMenu.Items.Add(reload);
        tabMenu.Items.Add(mute);
        tabMenu.Items.Add(new ToolStripSeparator());
        tabMenu.Items.Add(duplicate);
        tabMenu.Items.Add(copyAddress);
        tabMenu.Items.Add(new ToolStripSeparator());
        tabMenu.Items.Add(closeOthers);
        tabMenu.Items.Add(closeCurrent);
        return tabMenu;
    }

    private static Color BlendColors(Color baseColor, Color accent, float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        return Color.FromArgb(
            (int)(baseColor.R + (accent.R - baseColor.R) * amount),
            (int)(baseColor.G + (accent.G - baseColor.G) * amount),
            (int)(baseColor.B + (accent.B - baseColor.B) * amount));
    }

    private static string ShortTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "Nueva pestaña";
        title = title.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return title.Length > 22 ? title[..21] + "…" : title;
    }

    private void ShowGoogleMenu()
    {
        var menu = new ContextMenuStrip();
        StyleMenu(menu);
        var accountLabel = string.IsNullOrWhiteSpace(_googleAvatarName) ? "Cuenta de Google" : _googleAvatarName;
        var signIn = new ToolStripMenuItem(accountLabel + " · Cambiar cuenta / iniciar sesión");
        if (_googleAvatarImage is not null)
        {
            signIn.Image = new Bitmap(_googleAvatarImage);
            signIn.ImageScaling = ToolStripItemImageScaling.SizeToFit;
        }
        signIn.Click += (_, _) => AddTab("https://accounts.google.com/", "Cuenta de Google", true);
        var account = new ToolStripMenuItem("Administrar cuenta");
        account.Click += (_, _) => AddTab("https://myaccount.google.com/", "Mi cuenta de Google", true);
        var gmail = new ToolStripMenuItem("✉   Gmail");
        gmail.Click += (_, _) => AddTab("https://mail.google.com/", "Gmail", true);
        var drive = new ToolStripMenuItem("▣   Google Drive");
        drive.Click += (_, _) => AddTab("https://drive.google.com/", "Google Drive", true);
        var refresh = new ToolStripMenuItem("↻   Actualizar foto de perfil");
        refresh.Click += (_, _) => AddTab("https://www.google.com/", "Google", true);
        menu.Items.Add(signIn);
        menu.Items.Add(account);
        menu.Items.Add(refresh);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(gmail);
        menu.Items.Add(drive);
        menu.Show(_profileButton, new Point(0, _profileButton.Height));
    }

    private static bool IsGoogleIdentityPage(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;
        var host = uri.Host.ToLowerInvariant();
        return host == "google.com" || host.EndsWith(".google.com", StringComparison.Ordinal)
            || host == "youtube.com" || host.EndsWith(".youtube.com", StringComparison.Ordinal);
    }

    private static bool IsTrustedGoogleAvatarUri(string? value, out Uri? result)
    {
        result = null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;
        var host = uri.Host.ToLowerInvariant();
        var trusted = host == "googleusercontent.com" || host.EndsWith(".googleusercontent.com", StringComparison.Ordinal)
            || host == "ggpht.com" || host.EndsWith(".ggpht.com", StringComparison.Ordinal);
        if (!trusted) return false;
        result = uri;
        return true;
    }

    private void LoadCachedGoogleAvatar()
    {
        try
        {
            if (!File.Exists(_googleAvatarPath)) return;
            using var stream = File.OpenRead(_googleAvatarPath);
            using var image = Image.FromStream(stream);
            _googleAvatarImage = new Bitmap(image);
            using var output = new MemoryStream();
            _googleAvatarImage.Save(output, System.Drawing.Imaging.ImageFormat.Png);
            _googleAvatarDataUri = "data:image/png;base64," + Convert.ToBase64String(output.ToArray());
            _profileButton.SetProfileAvatar(_googleAvatarImage);
            _profileButton.AccessibleName = "Cuenta de Google · " + (_googleAvatarName ?? "perfil conectado");
            CrashLogger.Info("GOOGLE_PROFILE", "Loaded cached Google profile avatar.");
        }
        catch (Exception ex)
        {
            CrashLogger.Warning("GOOGLE_PROFILE", "Cached profile avatar could not be loaded: " + ex.Message);
            try { File.Delete(_googleAvatarPath); } catch { }
        }
    }

    private async Task TryCaptureGoogleAvatarAsync(CoreWebView2 core, string source)
    {
        if (_googleAvatarRefreshRunning || !IsGoogleIdentityPage(source) || IsDisposed) return;
        _googleAvatarRefreshRunning = true;
        try
        {
            // Google pages sometimes inject the account header after the first load event.
            await Task.Delay(550);
            if (IsDisposed || !IsGoogleIdentityPage(core.Source) || !string.Equals(core.Source, source, StringComparison.OrdinalIgnoreCase)) return;
            var result = await core.ExecuteScriptAsync(GoogleAvatarProbeScript);
            if (string.IsNullOrWhiteSpace(result) || result == "null") return;
            using var document = JsonDocument.Parse(result);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("picture", out var pictureElement)) return;
            var pictureText = pictureElement.GetString();
            if (!IsTrustedGoogleAvatarUri(pictureText, out var pictureUri) || pictureUri is null) return;
            if (string.Equals(_lastGoogleAvatarUrl, pictureUri.AbsoluteUri, StringComparison.Ordinal)) return;

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(7));
            using var response = await GoogleAvatarHttp.GetAsync(pictureUri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!IsTrustedGoogleAvatarUri(response.RequestMessage?.RequestUri?.AbsoluteUri, out _))
            {
                CrashLogger.Warning("GOOGLE_PROFILE", "Google avatar request redirected to an untrusted image host.");
                return;
            }
            if (!response.IsSuccessStatusCode)
            {
                CrashLogger.Warning("GOOGLE_PROFILE", $"Google avatar download returned HTTP {(int)response.StatusCode}.");
                return;
            }
            var contentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            if (!contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                CrashLogger.Warning("GOOGLE_PROFILE", "Google avatar URL did not return an image content type.");
                return;
            }
            if (response.Content.Headers.ContentLength is > 2_500_000)
            {
                CrashLogger.Warning("GOOGLE_PROFILE", "Google avatar image was larger than the 2.5 MiB safety limit.");
                return;
            }
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int read;
            while ((read = await input.ReadAsync(chunk.AsMemory(0, chunk.Length), timeout.Token)) > 0)
            {
                if (buffer.Length + read > 2_500_000)
                {
                    CrashLogger.Warning("GOOGLE_PROFILE", "Google avatar stream exceeded the 2.5 MiB safety limit.");
                    return;
                }
                await buffer.WriteAsync(chunk.AsMemory(0, read), timeout.Token);
            }
            if (IsDisposed || !string.Equals(core.Source, source, StringComparison.OrdinalIgnoreCase))
            {
                CrashLogger.Debug("GOOGLE_PROFILE", "Discarded an avatar result because the browser navigated away before it could be applied.");
                return;
            }
            buffer.Position = 0;
            using var sourceImage = Image.FromStream(buffer, useEmbeddedColorManagement: false, validateImageData: true);
            var side = Math.Min(sourceImage.Width, sourceImage.Height);
            if (side < 16 || side > 2048) return;
            var crop = new Rectangle((sourceImage.Width - side) / 2, (sourceImage.Height - side) / 2, side, side);
            using var normalized = new Bitmap(128, 128, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(normalized))
            {
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                graphics.DrawImage(sourceImage, new Rectangle(0, 0, 128, 128), crop, GraphicsUnit.Pixel);
            }
            using var png = new MemoryStream();
            normalized.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            var pngBytes = png.ToArray();
            if (IsDisposed || !string.Equals(core.Source, source, StringComparison.OrdinalIgnoreCase)) return;
            await File.WriteAllBytesAsync(_googleAvatarPath, pngBytes, timeout.Token);
            if (IsDisposed || !string.Equals(core.Source, source, StringComparison.OrdinalIgnoreCase)) return;

            var label = root.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            _lastGoogleAvatarUrl = pictureUri.AbsoluteUri;
            ApplyGoogleAvatar(pngBytes, label);
            CrashLogger.Info("GOOGLE_PROFILE", "Google profile avatar refreshed from a signed-in Google page and cached locally.");
        }
        catch (OperationCanceledException) { CrashLogger.Warning("GOOGLE_PROFILE", "Timed out while refreshing Google profile avatar."); }
        catch (Exception ex) { CrashLogger.Warning("GOOGLE_PROFILE", "Could not detect or cache Google profile avatar: " + ex.Message); }
        finally { _googleAvatarRefreshRunning = false; }
    }

    private void ApplyGoogleAvatar(byte[] pngBytes, string? label)
    {
        try
        {
            using var stream = new MemoryStream(pngBytes);
            using var decoded = Image.FromStream(stream);
            var replacement = new Bitmap(decoded);
            var previous = _googleAvatarImage;
            _googleAvatarImage = replacement;
            previous?.Dispose();
            _googleAvatarName = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
            using var output = new MemoryStream();
            replacement.Save(output, System.Drawing.Imaging.ImageFormat.Png);
            _googleAvatarDataUri = "data:image/png;base64," + Convert.ToBase64String(output.ToArray());
            _profileButton.SetProfileAvatar(replacement);
            _profileButton.AccessibleName = "Cuenta de Google" + (string.IsNullOrWhiteSpace(_googleAvatarName) ? string.Empty : " · " + _googleAvatarName);
            var tips = _tabBar.Tag as ToolTip;
            tips?.SetToolTip(_profileButton, string.IsNullOrWhiteSpace(_googleAvatarName) ? "Cuenta de Google" : "Cuenta de Google · " + _googleAvatarName);
            if (_isHomePage) _ = UpdateHomeGoogleAvatarAsync();
        }
        catch (Exception ex) { CrashLogger.Warning("GOOGLE_PROFILE", "Could not apply Google profile avatar to browser chrome: " + ex.Message); }
    }

    private string BuildGoogleAvatarMarkup()
    {
        if (!string.IsNullOrWhiteSpace(_googleAvatarDataUri))
        {
            var safeUri = HttpUtility.HtmlAttributeEncode(_googleAvatarDataUri);
            return $"<img class='account-avatar' src='{safeUri}' alt='Foto de perfil de Google'>";
        }
        return "<span class='account-avatar account-avatar-fallback'>G</span>";
    }

    private async Task UpdateHomeGoogleAvatarAsync()
    {
        try
        {
            if (!_webReady || !_isHomePage || _web.CoreWebView2 is null) return;
            var markup = JsonSerializer.Serialize(BuildGoogleAvatarMarkup());
            await _web.CoreWebView2.ExecuteScriptAsync("(()=>{const host=document.getElementById('google-avatar-host');if(host)host.innerHTML=" + markup + ";})()");
        }
        catch (Exception ex) { CrashLogger.Debug("GOOGLE_PROFILE", "Home page avatar refresh deferred: " + ex.Message); }
    }

    private static string GetTabGlyph(BrowserTab tab)
    {
        if (tab.IsFloatingVideo) return "◉";
        if (tab.Url == InternalHome) return "✦";
        if (Uri.TryCreate(tab.Url, UriKind.Absolute, out var uri))
        {
            var host = uri.Host.Replace("www.", "", StringComparison.OrdinalIgnoreCase);
            if (host.Contains("google", StringComparison.OrdinalIgnoreCase)) return "G";
            if (host.Contains("youtube", StringComparison.OrdinalIgnoreCase)) return "▶";
            if (host.Contains("github", StringComparison.OrdinalIgnoreCase)) return "⌘";
            if (host.Contains("reddit", StringComparison.OrdinalIgnoreCase)) return "●";
            if (host.Contains("wikipedia", StringComparison.OrdinalIgnoreCase)) return "W";
            if (host.Length > 0) return host[..1].ToUpperInvariant();
        }
        return "◉";
    }

    private void ShowBookmarksMenu()
    {
        var menu = new ContextMenuStrip();
        StyleMenu(menu);
        var add = new ToolStripMenuItem("＋   Guardar página actual");
        add.Click += (_, _) => AddCurrentBookmark();
        menu.Items.Add(add);
        menu.Items.Add(new ToolStripSeparator());
        if (_settings.Bookmarks.Count == 0)
        {
            menu.Items.Add(new ToolStripMenuItem("Todavía no hay marcadores") { Enabled = false });
        }
        else
        {
            foreach (var bookmark in _settings.Bookmarks)
            {
                var label = string.IsNullOrWhiteSpace(bookmark.Folder) ? bookmark.Title : bookmark.Folder + "   ›   " + bookmark.Title;
                var item = new ToolStripMenuItem(label);
                item.ToolTipText = bookmark.Url;
                item.Click += (_, _) => { if (_activeTab is not null) NavigateTo(bookmark.Url); };
                menu.Items.Add(item);
            }
        }
        menu.Items.Add(new ToolStripSeparator());
        var clear = new ToolStripMenuItem("×   Eliminar todos los marcadores");
        clear.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "¿Eliminar todos los marcadores?", "Marcadores", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _settings.Bookmarks.Clear();
                SaveSettings();
            }
        };
        menu.Items.Add(clear);
        menu.Show(_bookmark, new Point(0, _bookmark.Height));
    }

    private void AddCurrentBookmark()
    {
        if (_activeTab is null || _activeTab.Url == InternalHome || !Uri.TryCreate(_activeTab.Url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
        {
            MessageBox.Show(this, "Abre una página web antes de guardarla.", "Marcadores", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_settings.Bookmarks.Any(b => string.Equals(b.Url, _activeTab.Url, StringComparison.OrdinalIgnoreCase)))
        {
            _status.Text = "Ese sitio ya está en tus marcadores";
            return;
        }
        _settings.Bookmarks.Add(new BookmarkItem { Title = string.IsNullOrWhiteSpace(_activeTab.Title) ? uri.Host : _activeTab.Title, Url = _activeTab.Url });
        SaveSettings();
        _status.Text = "Marcador guardado";
    }

    private void OpenDownloadsFolder() => OpenBrowserLibrary("Descargas");

    private void OpenBrowserLibrary(string section = "Historial")
    {
        using var dialog = new BrowserLibraryForm(_library, () => _library.Downloads, NavigateTo,
            _settings.Bookmarks, _settings, SaveSettings, IsLightTheme, GetAccentColor(), GetForegroundColor(), GetMutedColor(), _settings.EnableAnimations, section);
        dialog.ShowDialog(this);
        foreach (var view in EnumerateLiveWebViews()) _ = ApplyBrowserAutofillAsync(view);
    }

    private IEnumerable<WebView2> EnumerateLiveWebViews()
    {
        var seen = new HashSet<WebView2>();
        if (_webReady && !_web.IsDisposed && seen.Add(_web)) yield return _web;
        foreach (var tab in _tabs)
        {
            if (tab.WebView is { IsDisposed: false } view && seen.Add(view)) yield return view;
        }
        if (_floatingWeb is { IsDisposed: false } floatingView && seen.Add(floatingView)) yield return floatingView;
    }

    private void OpenSettings()
    {
        using var dialog = new SettingsForm(_settings);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result is null) return;
        var previousKeepTabsLoaded = _settings.KeepTabsLoaded;
        if (_settings.RestoreSession) SaveSession();
        _settings = dialog.Result;
        ApplyTabRetentionMode(previousKeepTabsLoaded, _settings.KeepTabsLoaded);
        SaveSettings();
        ApplyWindowLayout();
        ApplyTheme();
        if (_webReady)
        {
            foreach (var view in EnumerateLiveWebViews())
            {
                if (view.CoreWebView2 is not { } core) continue;
                core.Settings.AreDevToolsEnabled = _settings.EnableDevTools;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                if (!ReferenceEquals(view, _web))
                {
                    var tab = _tabs.FirstOrDefault(item => ReferenceEquals(item.WebView, view));
                    if (tab is not null && tab.Url != InternalHome) _ = ApplyCustomCssToViewAsync(view);
                }
                _ = ApplyBrowserAutofillAsync(view);
            }
            if (_web.CoreWebView2 is { } activeCore) ApplySiteZoom(activeCore.Source);
            if (_isHomePage) ShowHome(); else ApplyCustomCssAsync();
        }
        BuildTabButtons();
        _status.Text = "Preferencias guardadas";
    }

    private void ApplyTheme()
    {
        var isLight = IsLightTheme;
        var bg = isLight ? Color.FromArgb(247, 247, 251) : Color.FromArgb(11, 12, 19);
        var panel = isLight ? Color.FromArgb(239, 238, 247) : Color.FromArgb(19, 20, 31);
        var header = isLight ? Color.FromArgb(246, 245, 251) : Color.FromArgb(18, 19, 29);
        var fg = isLight ? Color.FromArgb(35, 34, 50) : Color.FromArgb(244, 242, 251);
        var muted = isLight ? Color.FromArgb(105, 103, 124) : Color.FromArgb(159, 157, 178);
        var addressSurface = isLight ? Color.White : Color.FromArgb(29, 30, 44);
        BackColor = bg;
        ForeColor = fg;
        if (_rootLayout is not null) _rootLayout.BackColor = bg;
        if (_navPanel.Parent is Control navParent) navParent.BackColor = header;
        _navPanel.BackColor = header;
        foreach (Control child in _navPanel.Controls) child.BackColor = header;
        if (_tabsHeader is not null) _tabsHeader.BackColor = header;
        _brand.ForeColor = GetAccentColor();
        _brand.BackColor = header;
        _bodyPanel.BackColor = bg;
        _sidebarPanel.BackColor = panel;
        _sidebarLayout.BackColor = panel;
        _sidebarHeader.BackColor = panel;
        _sidebarFooter.BackColor = isLight ? Color.FromArgb(235, 234, 244) : Color.FromArgb(23, 24, 36);
        _sidebarTitle.ForeColor = muted;
        _sidebarTitle.BackColor = panel;
        foreach (var sideButton in new[] { _sidebarPinButton, _sidebarCloseButton })
        {
            sideButton.BackColor = panel;
            sideButton.ForeColor = muted;
            sideButton.HoverColor = isLight ? Color.FromArgb(218, 216, 231) : Color.FromArgb(49, 48, 65);
            sideButton.AccentColor = GetAccentColor();
        }
        UpdateSidebarPinAppearance();
        _contentPanel.BackColor = bg;
        if (_statusPanel is not null) _statusPanel.BackColor = header;
        _status.ForeColor = muted;
        _status.BackColor = header;
        _tabBar.BackColor = _settings.VerticalTabs ? panel : header;
        _addressContainer.SurfaceColor = addressSurface;
        _addressContainer.OutlineColor = isLight ? Color.FromArgb(224, 222, 234) : Color.FromArgb(61, 61, 78);
        _addressContainer.FocusColor = GetAccentColor();
        _addressContainer.AnimationsEnabled = _settings.EnableAnimations;
        _addressContainer.Invalidate();
        _address.BackColor = addressSurface;
        _address.ForeColor = fg;
        _addressIcon.ForeColor = muted;
        _addressIcon.BackColor = addressSurface;

        foreach (var button in new[] { _back, _forward, _reload, _home, _bookmark, _downloads, _libraryButton, _settingsButton,
                     _profileButton, _newTab, _layoutButton, _menuButton, _minimizeButton, _maximizeButton, _closeWindowButton,
                     _floatVideoButton, _sidebarPinButton, _sidebarCloseButton })
        {
            button.BackColor = header;
            button.ForeColor = fg;
            button.AnimationsEnabled = _settings.EnableAnimations;
            button.AccentColor = GetAccentColor();
            button.HoverColor = isLight ? Color.FromArgb(229, 228, 239) : Color.FromArgb(43, 43, 59);
        }
        _newTab.ForeColor = GetAccentColor();
        _profileButton.ForeColor = GetAccentColor();
        if (_settings.VerticalTabs)
        {
            foreach (var button in new[] { _newTab, _profileButton, _layoutButton, _menuButton }) button.BackColor = _sidebarFooter.BackColor;
        }
        _sidebarPanel.Invalidate();
        _profileButton.BackColor = _settings.VerticalTabs ? _sidebarFooter.BackColor : panel;
        _layoutButton.BackColor = _settings.VerticalTabs ? _sidebarFooter.BackColor : header;
        _menuButton.BackColor = _settings.VerticalTabs ? _sidebarFooter.BackColor : header;
        _newTab.BackColor = _settings.VerticalTabs ? _sidebarFooter.BackColor : header;
        _closeWindowButton.HoverColor = Color.FromArgb(190, 54, 70);
        _closeWindowButton.ForeColor = isLight ? Color.FromArgb(50, 44, 58) : fg;
        BuildTabButtons();
    }

    private static bool IsWindowsLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return Convert.ToInt32(key?.GetValue("AppsUseLightTheme", 0)) != 0;
        }
        catch { return false; }
    }

    private Color GetAccentColor()
    {
        try { return ColorTranslator.FromHtml(_settings.Accent); }
        catch { return Color.MediumPurple; }
    }

    private bool IsLightTheme => _settings.Theme == "Claro" || (_settings.Theme == "Sistema" && IsWindowsLightTheme());
    private Color GetPanelColor() => IsLightTheme ? Color.FromArgb(228, 228, 237) : Color.FromArgb(33, 33, 45);
    private Color GetForegroundColor() => IsLightTheme ? Color.FromArgb(35, 35, 48) : Color.FromArgb(236, 235, 246);
    private Color GetMutedColor() => IsLightTheme ? Color.FromArgb(94, 94, 112) : Color.FromArgb(164, 162, 181);

    private void SaveSettings()
    {
        try { _settings.Save(_settingsPath); }
        catch (Exception ex)
        {
            CrashLogger.Error("SETTINGS", "Could not save browser settings: " + ex);
            MessageBox.Show(this, "No se pudieron guardar los ajustes.\n" + ex.Message, "Nébula Lite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SaveSession()
    {
        try
        {
            if (!_settings.RestoreSession) { if (File.Exists(_sessionPath)) File.Delete(_sessionPath); return; }
            if (_webReady)
            {
                foreach (var tab in _tabs)
                {
                    var view = tab.WebView;
                    if (view is null || view.IsDisposed || view.CoreWebView2 is null) continue;
                    var source = view.CoreWebView2.Source;
                    if (!string.IsNullOrWhiteSpace(source) && source != "about:blank") tab.Url = source;
                    if (!string.IsNullOrWhiteSpace(view.CoreWebView2.DocumentTitle)) tab.Title = view.CoreWebView2.DocumentTitle;
                }
            }
            if (_activeTab is not null && _webReady && !_isHomePage)
            {
                var source = _web.CoreWebView2.Source;
                if (!string.IsNullOrWhiteSpace(source) && source != "about:blank") _activeTab.Url = source;
            }
            if (_floatingTab is not null && _floatingWeb?.CoreWebView2 is { } floatingCore)
            {
                if (!string.IsNullOrWhiteSpace(floatingCore.Source) && floatingCore.Source != "about:blank")
                    _floatingTab.Url = floatingCore.Source;
                if (!string.IsNullOrWhiteSpace(floatingCore.DocumentTitle))
                    _floatingTab.Title = floatingCore.DocumentTitle;
            }
            var session = new SessionData
            {
                ActiveIndex = Math.Max(0, _tabs.IndexOf(_activeTab!)),
                Tabs = _tabs.Select(t => new SavedTab { Url = t.Url, Title = t.Title, History = t.History, HistoryIndex = t.HistoryIndex }).ToList()
            };
            File.WriteAllText(_sessionPath, JsonSerializer.Serialize(session, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { CrashLogger.Error("SESSION", "Could not save browser session: " + ex); }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        CrashLogger.Info("APP", $"Closing browser; openTabs={_tabs.Count}.");
        RememberCurrentSiteZoom();
        _zoomSaveTimer.Stop();
        SaveSession();
        foreach (var download in _library.Downloads) _library.UpdateDownload(download, persist: false);
        _library.SaveDownloads();
        _library.SaveHistory();
        SaveSettings();
        if (_floatingPlayerForm is not null) _floatingPlayerForm.Close();
        foreach (var tab in _tabs) { tab.Favicon?.Dispose(); tab.Favicon = null; }
        _googleAvatarImage?.Dispose();
        _googleAvatarImage = null;
    }

    private void GoHome()
    {
        if (_activeTab is null) return;
        _activeTab.History.Clear();
        _activeTab.HistoryIndex = -1;
        if (_settings.HomePage == InternalHome) ShowHome(); else NavigateTo(_settings.HomePage);
    }

    private void WebKeyDown(object? sender, KeyEventArgs e)
    {
        var key = e.KeyCode;
        var ctrl = e.Control;
        var alt = e.Alt;
        var shift = e.Shift;
        var handled =
            (ctrl && (key == Keys.T || key == Keys.W || key == Keys.L || key == Keys.D || key == Keys.R || key == Keys.K || key == Keys.Tab || key == Keys.H || key == Keys.J)) ||
            (alt && (key == Keys.Left || key == Keys.Right)) ||
            key == Keys.F11 ||
            (key == Keys.F12 && _settings.EnableDevTools);

        if (!handled) return;

        // Suppress the WebView2 default action before queuing host work.
        // WebView2's key handler runs synchronously with its browser process.
        e.Handled = true;
        e.SuppressKeyPress = true;

        BeginInvoke(new Action(() =>
        {
            if (IsDisposed) return;

            if (ctrl && key == Keys.T) AddTab(InternalHome, "Nueva pestaña", true);
            else if (ctrl && key == Keys.W) { if (_activeTab is not null) CloseTab(_activeTab); }
            else if (ctrl && key == Keys.L) { _address.Focus(); _address.SelectAll(); }
            else if (ctrl && key == Keys.D) AddCurrentBookmark();
            else if (ctrl && key == Keys.R) { if (_isHomePage) ShowHome(); else if (_webReady) _web.CoreWebView2.Reload(); }
            else if (ctrl && key == Keys.K) ShowCommandPalette();
            else if (ctrl && key == Keys.H) OpenBrowserLibrary("Historial");
            else if (ctrl && key == Keys.J) OpenBrowserLibrary("Descargas");
            else if (ctrl && key == Keys.Tab) SelectAdjacentTab(shift ? -1 : 1);
            else if (alt && key == Keys.Left) GoBack();
            else if (alt && key == Keys.Right) GoForward();
            else if (key == Keys.F11) ToggleFullScreen();
            else if (key == Keys.F12 && _settings.EnableDevTools && _webReady) _web.CoreWebView2.OpenDevToolsWindow();
        }));
    }

    private void OnMainKeyDown(object? sender, KeyEventArgs e)
    {
        // When the page has focus, let WebView2.KeyDown handle browser shortcuts.
        // This avoids processing the same shortcut both at the form and browser-control levels.
        if (_web.ContainsFocus) return;

        if (e.Control && e.KeyCode == Keys.T) { e.SuppressKeyPress = true; AddTab(InternalHome, "Nueva pestaña", true); }
        else if (e.Control && e.KeyCode == Keys.W) { e.SuppressKeyPress = true; if (_activeTab is not null) CloseTab(_activeTab); }
        else if (e.Control && e.KeyCode == Keys.L) { e.SuppressKeyPress = true; _address.Focus(); _address.SelectAll(); }
        else if (e.Control && e.KeyCode == Keys.D) { e.SuppressKeyPress = true; AddCurrentBookmark(); }
        else if (e.Control && e.KeyCode == Keys.R) { e.SuppressKeyPress = true; if (_isHomePage) ShowHome(); else if (_webReady) _web.CoreWebView2.Reload(); }
        else if (e.Control && e.KeyCode == Keys.K) { e.SuppressKeyPress = true; ShowCommandPalette(); }
        else if (e.Control && e.KeyCode == Keys.H) { e.SuppressKeyPress = true; OpenBrowserLibrary("Historial"); }
        else if (e.Control && e.KeyCode == Keys.J) { e.SuppressKeyPress = true; OpenBrowserLibrary("Descargas"); }
        else if (e.Control && e.KeyCode == Keys.Tab) { e.SuppressKeyPress = true; SelectAdjacentTab(e.Shift ? -1 : 1); }
        else if (e.KeyCode == Keys.F11) { e.SuppressKeyPress = true; ToggleFullScreen(); }
        else if (e.KeyCode == Keys.F12 && _settings.EnableDevTools && _webReady) { e.SuppressKeyPress = true; _web.CoreWebView2.OpenDevToolsWindow(); }
        else if (e.Alt && e.KeyCode == Keys.Left) { e.SuppressKeyPress = true; GoBack(); }
        else if (e.Alt && e.KeyCode == Keys.Right) { e.SuppressKeyPress = true; GoForward(); }
    }

    private void ToggleFullScreen()
    {
        _fullScreen = !_fullScreen;
        UpdateChromeVisibility();
    }

    private void ShowAppMenu()
    {
        var menu = new ContextMenuStrip();
        StyleMenu(menu);
        AddMenuItem(menu, "⌕   Paleta de comandos", "Ctrl+K", ShowCommandPalette);
        AddMenuItem(menu, "＋   Nueva pestaña", "Ctrl+T", () => AddTab(InternalHome, "Nueva pestaña", true));
        menu.Items.Add(BuildQuickSetupMenu());
        menu.Items.Add(new ToolStripSeparator());
        AddMenuItem(menu, "☆   Marcadores", "Ctrl+D", ShowBookmarksMenu);
        AddMenuItem(menu, "◷   Historial", "Ctrl+H", () => OpenBrowserLibrary("Historial"));
        AddMenuItem(menu, "↓   Descargas", "Ctrl+J", () => OpenBrowserLibrary("Descargas"));
        AddMenuItem(menu, "◇   Administrar contraseñas", "", () => OpenBrowserLibrary("Contraseñas"));
        AddMenuItem(menu, "▤   Autocompletar", "", () => OpenBrowserLibrary("Autocompletar"));
        AddMenuItem(menu, "▣   Separar vídeo", "", () => _ = OpenFloatingVideoAsync());
        menu.Items.Add(new ToolStripSeparator());
        AddMenuItem(menu, "⚙   Configuración completa", "Ctrl+,", OpenSettings);
        AddMenuItem(menu, "⛶   " + (_fullScreen ? "Salir de pantalla completa" : "Pantalla completa"), "F11", ToggleFullScreen);
        menu.Items.Add(new ToolStripSeparator());
        AddMenuItem(menu, "▤   Abrir carpeta de registros", "", CrashLogger.OpenFolder);
        AddMenuItem(menu, "×   Cerrar Nébula", "Alt+F4", Close);
        menu.Show(_menuButton, new Point(0, _menuButton.Height));
    }

    private ToolStripMenuItem BuildQuickSetupMenu()
    {
        var quick = new ToolStripMenuItem("✧   Configuración rápida");
        var theme = new ToolStripMenuItem("Tema");
        foreach (var name in new[] { "Oscuro", "Claro", "Sistema" })
        {
            var option = new ToolStripMenuItem(name) { Checked = _settings.Theme == name, CheckOnClick = false };
            option.Click += (_, _) => ApplyQuickSettings(() => _settings.Theme = name);
            theme.DropDownItems.Add(option);
        }
        quick.DropDownItems.Add(theme);

        var layout = new ToolStripMenuItem("Diseño de pestañas");
        var vertical = new ToolStripMenuItem("Pestañas laterales") { Checked = _settings.VerticalTabs };
        vertical.Click += (_, _) => ApplyQuickSettings(() => _settings.VerticalTabs = true, refreshLayout: true);
        var horizontal = new ToolStripMenuItem("Pestañas superiores") { Checked = !_settings.VerticalTabs };
        horizontal.Click += (_, _) => ApplyQuickSettings(() => _settings.VerticalTabs = false, refreshLayout: true);
        layout.DropDownItems.Add(vertical);
        layout.DropDownItems.Add(horizontal);
        quick.DropDownItems.Add(layout);

        quick.DropDownItems.Add(new ToolStripSeparator());
        quick.DropDownItems.Add(CreateQuickToggle("Interfaz compacta", _settings.CompactMode, () => _settings.CompactMode = !_settings.CompactMode, refreshLayout: true));
        quick.DropDownItems.Add(CreateQuickToggle("Animaciones suaves", _settings.EnableAnimations, () => _settings.EnableAnimations = !_settings.EnableAnimations, refreshLayout: false));
        quick.DropDownItems.Add(CreateQuickToggle("Mantener pestañas cargadas", _settings.KeepTabsLoaded, () => _settings.KeepTabsLoaded = !_settings.KeepTabsLoaded, refreshLayout: false, applyRetention: true));
        quick.DropDownItems.Add(CreateQuickToggle("Fijar barra lateral", _settings.SidebarPinned, () => _settings.SidebarPinned = !_settings.SidebarPinned, refreshLayout: true));
        return quick;
    }

    private ToolStripMenuItem CreateQuickToggle(string title, bool current, Action toggle, bool refreshLayout, bool applyRetention = false)
    {
        var item = new ToolStripMenuItem(title) { Checked = current, CheckOnClick = false };
        item.Click += (_, _) => ApplyQuickSettings(toggle, refreshLayout, applyRetention);
        return item;
    }

    private void ApplyQuickSettings(Action change, bool refreshLayout = false, bool applyRetention = false)
    {
        var wasKeepLoaded = _settings.KeepTabsLoaded;
        change();
        if (applyRetention && wasKeepLoaded != _settings.KeepTabsLoaded)
            ApplyTabRetentionMode(wasKeepLoaded, _settings.KeepTabsLoaded);
        SaveSettings();
        if (refreshLayout) ApplyWindowLayout();
        ApplyTheme();
    }

    private void ShowCommandPalette()
    {
        var commands = new List<CommandPaletteEntry>
        {
            new("Nueva pestaña", "Abrir una página nueva", "Pestañas · nueva abrir", () => AddTab(InternalHome, "Nueva pestaña", true)),
            new("Recargar pestaña actual", "Volver a cargar la página", "Página · actualizar reload", () => { if (_isHomePage) ShowHome(); else if (_activeTab?.WebView?.CoreWebView2 is { } core) core.Reload(); }),
            new("Página anterior", "Volver en el historial", "Navegación · atrás back", GoBack),
            new("Página siguiente", "Avanzar en el historial", "Navegación · adelante forward", GoForward),
            new("Marcadores", "Abrir tu lista de marcadores", "Biblioteca · favoritos bookmarks", ShowBookmarksMenu),
            new("Historial", "Ver y buscar páginas visitadas", "Biblioteca · history visitas", () => OpenBrowserLibrary("Historial")),
            new("Descargas", "Administrar archivos y transferencias", "Biblioteca · downloads archivos", () => OpenBrowserLibrary("Descargas")),
            new("Contraseñas", "Ver credenciales guardadas", "Biblioteca · passwords claves", () => OpenBrowserLibrary("Contraseñas")),
            new("Autocompletar", "Administrar perfiles de formularios", "Biblioteca · autofill perfiles", () => OpenBrowserLibrary("Autocompletar")),
            new("Configuración", "Personalizar Nébula", "Preferencias · ajustes settings", OpenSettings),
            new("Cambiar diseño de pestañas", "Alternar pestañas laterales y superiores", "Interfaz · layout sidebar vertical horizontal", () => SetVerticalTabs(!_settings.VerticalTabs)),
            new("Fijar o liberar barra lateral", "Cambiar el comportamiento de la barra", "Interfaz · sidebar pin", () => ApplyQuickSettings(() => _settings.SidebarPinned = !_settings.SidebarPinned, refreshLayout: true)),
            new("Alternar animaciones", "Activar o desactivar movimiento de interfaz", "Interfaz · motion animaciones", () => ApplyQuickSettings(() => _settings.EnableAnimations = !_settings.EnableAnimations)),
            new("Pantalla completa", "Ocultar la interfaz del navegador", "Ventana · fullscreen pantalla", ToggleFullScreen),
            new("Cuenta de Google", "Abrir la cuenta de Google", "Google cuenta perfil", () => AddTab("https://accounts.google.com/", "Cuenta de Google", true))
        };

        foreach (var tab in _tabs.ToList())
        {
            var captured = tab;
            commands.Add(new CommandPaletteEntry(captured.Title, captured.Url, "Pestañas abiertas · " + captured.Url, () => SelectTab(captured)));
        }
        foreach (var bookmark in _settings.Bookmarks.ToList())
        {
            var captured = bookmark;
            commands.Add(new CommandPaletteEntry(captured.Title, captured.Url, "Marcadores · " + captured.Url, () => NavigateTo(captured.Url)));
        }

        using var palette = new CommandPaletteForm(commands, GetPanelColor(), IsLightTheme ? Color.White : Color.FromArgb(27, 27, 39),
            GetAccentColor(), GetForegroundColor(), GetMutedColor());
        if (palette.ShowDialog(this) == DialogResult.OK && palette.SelectedCommand is { } selected)
        {
            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed) selected.Execute();
            }));
        }
    }

    private void SelectAdjacentTab(int direction)
    {
        if (_tabs.Count < 2 || _activeTab is null) return;
        var index = _tabs.IndexOf(_activeTab);
        if (index < 0) index = 0;
        var next = (index + direction + _tabs.Count) % _tabs.Count;
        SelectTab(_tabs[next]);
    }

    private void StyleMenu(ContextMenuStrip menu)
    {
        menu.BackColor = IsLightTheme ? Color.FromArgb(251, 250, 254) : Color.FromArgb(25, 25, 36);
        menu.ForeColor = GetForegroundColor();
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = true;
        menu.Padding = new Padding(5, 7, 5, 7);
        menu.Font = new Font("Segoe UI", 9.1f);
        menu.DropShadowEnabled = true;
        menu.Renderer = new NebulaMenuRenderer(IsLightTheme, GetAccentColor(), GetForegroundColor(), GetMutedColor());
        menu.ItemAdded += (_, args) =>
        {
            var item = args.Item;
            item.ForeColor = GetForegroundColor();
            item.Font = new Font("Segoe UI", 9.1f);
            if (item is ToolStripSeparator)
            {
                item.Margin = new Padding(12, 4, 12, 4);
                item.Padding = new Padding(0);
                item.AutoSize = false;
                item.Height = 1;
            }
            else
            {
                item.Margin = new Padding(4, 2, 4, 2);
                item.Padding = new Padding(12, 8, 12, 8);
                if (item is ToolStripMenuItem menuItem) menuItem.BackColor = menu.BackColor;
            }
        };
    }

    private static void AddMenuItem(ContextMenuStrip menu, string text, string shortcut, Action action)
    {
        var item = new ToolStripMenuItem(text) { ShortcutKeyDisplayString = shortcut };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private sealed class NebulaTabItem : Control
    {
        private readonly string _title;
        private readonly string _glyph;
        private readonly Image? _favicon;
        private readonly bool _active;
        private readonly Color _barColor;
        private readonly Color _idleSurface;
        private readonly Color _activeSurface;
        private readonly Color _foreground;
        private readonly Color _muted;
        private readonly Color _accent;
        private readonly bool _vertical;
        private bool _hovered;
        private bool _closeHovered;
        private bool _pressed;
        private float _hoverProgress;
        private float _closeProgress;
        private float _activeProgress;
        private float _pressProgress;
        private readonly System.Windows.Forms.Timer _motionTimer = new() { Interval = 15 };
        // May be disabled at runtime when Windows cannot allocate a timer/window handle.
        private bool _animationsEnabled;

        public event EventHandler? Selected;
        public event EventHandler? CloseRequested;

        public NebulaTabItem(string title, string glyph, Image? favicon, bool active, int width, int height,
            Color barColor, Color idleSurface, Color activeSurface,
            Color foreground, Color muted, Color accent, bool vertical = false, bool animationsEnabled = true, bool animateActive = false)
        {
            _title = title;
            _glyph = glyph;
            _favicon = favicon;
            _active = active;
            _barColor = barColor;
            _idleSurface = idleSurface;
            _activeSurface = activeSurface;
            _foreground = foreground;
            _muted = muted;
            _accent = accent;
            _vertical = vertical;
            _animationsEnabled = animationsEnabled;
            _activeProgress = active && !animateActive ? 1f : 0f;
            Width = width;
            Height = height;
            MinimumSize = new Size(vertical ? 190 : 142, height);
            BackColor = barColor;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _motionTimer.Tick += (_, _) =>
            {
                var hoverTarget = _hovered ? 1f : 0f;
                var closeTarget = _closeHovered ? 1f : (_hovered ? 0.42f : (_active ? 0.30f : 0f));
                var activeTarget = _active ? 1f : 0f;
                var pressTarget = _pressed ? 1f : 0f;
                _hoverProgress += (hoverTarget - _hoverProgress) * 0.34f;
                _closeProgress += (closeTarget - _closeProgress) * 0.32f;
                _activeProgress += (activeTarget - _activeProgress) * 0.28f;
                _pressProgress += (pressTarget - _pressProgress) * 0.42f;
                if (Math.Abs(hoverTarget - _hoverProgress) < 0.018f && Math.Abs(closeTarget - _closeProgress) < 0.018f && Math.Abs(activeTarget - _activeProgress) < 0.018f && Math.Abs(pressTarget - _pressProgress) < 0.018f)
                {
                    _hoverProgress = hoverTarget;
                    _closeProgress = closeTarget;
                    _activeProgress = activeTarget;
                    _pressProgress = pressTarget;
                    _motionTimer.Stop();
                }
                Invalidate();
            };
            if (_animationsEnabled && animateActive && !MainForm.TryStartUiTimer(_motionTimer))
                _animationsEnabled = false;
        }

        private void StartMotion()
        {
            if (IsDisposed) return;
            if (!_animationsEnabled)
            {
                _hoverProgress = _hovered ? 1f : 0f;
                _closeProgress = _closeHovered ? 1f : (_hovered ? 0.42f : (_active ? 0.30f : 0f));
                _activeProgress = _active ? 1f : 0f;
                _pressProgress = _pressed ? 1f : 0f;
                Invalidate();
                return;
            }
            if (!MainForm.TryStartUiTimer(_motionTimer))
            {
                _animationsEnabled = false;
                _hoverProgress = _hovered ? 1f : 0f;
                _closeProgress = _closeHovered ? 1f : (_hovered ? 0.42f : (_active ? 0.30f : 0f));
                _activeProgress = _active ? 1f : 0f;
                _pressProgress = _pressed ? 1f : 0f;
                Invalidate();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? _barColor);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            var pressInset = (int)Math.Round(_pressProgress * 1.2f);
            var bounds = new Rectangle(2 + pressInset, 2 + pressInset, Math.Max(1, Width - 5 - pressInset * 2), Math.Max(1, Height - 5 - pressInset * 2));
            var idle = BlendColors(_barColor, _idleSurface, 0.42f);
            var idleSurface = BlendColors(idle, _barColor, 0.22f);
            var baseSurface = _active ? BlendColors(idleSurface, _activeSurface, _activeProgress) : idleSurface;
            var hoverSurface = BlendColors(baseSurface, _accent, 0.19f);
            var surface = BlendColors(baseSurface, hoverSurface, _hoverProgress);
            using (var path = RoundedPath(bounds, 14))
            using (var brush = new SolidBrush(surface)) g.FillPath(brush, path);
            if (_active && _activeProgress > 0.02f)
            {
                using var edge = new Pen(Color.FromArgb((int)(112 * _activeProgress), _accent), 1f);
                using var edgePath = RoundedPath(bounds, 14);
                g.DrawPath(edge, edgePath);
            }

            var iconSize = 18;
            var iconX = 12;
            var iconBounds = new Rectangle(iconX, (Height - iconSize) / 2, iconSize, iconSize);
            if (_favicon is not null)
            {
                using var clip = RoundedPath(iconBounds, 5);
                var oldClip = g.Clip;
                g.SetClip(clip);
                g.DrawImage(_favicon, iconBounds);
                g.Clip = oldClip;
            }
            else
            {
                var iconFill = BlendColors(surface, _accent, _active ? 0.48f : 0.18f);
                using (var iconBrush = new SolidBrush(iconFill))
                using (var iconPath = RoundedPath(iconBounds, 6)) g.FillPath(iconBrush, iconPath);
                using var glyphFont = new Font("Segoe UI Symbol", 8.5f, FontStyle.Bold);
                TextRenderer.DrawText(g, _glyph, glyphFont, iconBounds, _active ? Color.White : _accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            var textLeft = _vertical ? 38 : 39;
            var closeWidth = 27;
            var textBounds = new Rectangle(textLeft, 1, Math.Max(8, Width - textLeft - closeWidth - 5), Height - 3);
            using (var titleFont = new Font("Segoe UI", 9.35f, _active ? FontStyle.Bold : FontStyle.Regular))
                TextRenderer.DrawText(g, _title, titleFont, textBounds, _active ? _foreground : _muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            var closeBounds = new Rectangle(Width - 30, (Height - 22) / 2, 21, 21);
            if (_closeProgress > 0.015f)
            {
                if (_closeHovered)
                {
                    using var closeBrush = new SolidBrush(Color.FromArgb((int)(205 * _closeProgress), 220, 72, 90));
                    g.FillEllipse(closeBrush, closeBounds);
                }
                using var closeFont = new Font("Segoe UI", 10.5f, FontStyle.Regular);
                var closeColor = _closeHovered ? Color.White : (_active ? _foreground : _muted);
                closeColor = Color.FromArgb((int)(255 * _closeProgress), closeColor);
                TextRenderer.DrawText(g, "×", closeFont, closeBounds, closeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            if (_active && _vertical && _activeProgress > 0.02f)
            {
                var markerHeight = Math.Max(3, (int)((Height - 23) * _activeProgress));
                using var pen = new Pen(Color.FromArgb((int)(255 * _activeProgress), _accent), 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(pen, 4, (Height - markerHeight) / 2, 4, (Height + markerHeight) / 2);
            }
            else if (_active && _activeProgress > 0.02f)
            {
                using var pen = new Pen(Color.FromArgb((int)(255 * _activeProgress), _accent), 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                var indicatorWidth = Math.Max(4, (int)((Width - 36) * _activeProgress));
                var indicatorLeft = (Width - indicatorWidth) / 2;
                g.DrawLine(pen, indicatorLeft, Height - 2, indicatorLeft + indicatorWidth, Height - 2);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!_hovered) { _hovered = true; StartMotion(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var closeNow = e.X >= Width - 34;
            if (!_hovered || _closeHovered != closeNow) { _hovered = true; _closeHovered = closeNow; StartMotion(); Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            _closeHovered = false;
            _pressed = false;
            StartMotion();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) return;
            if (e.Button != MouseButtons.Left) return;
            _pressed = true;
            StartMotion();
            if (e.X >= Width - 35) CloseRequested?.Invoke(this, EventArgs.Empty);
            else Selected?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_pressed) { _pressed = false; StartMotion(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _motionTimer.Dispose();
                ContextMenuStrip?.Dispose();
            }
            base.Dispose(disposing);
        }

        private static GraphicsPath RoundedPath(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    private sealed class ChromeIconButton : Button
    {
        // These values are consumed by the owner-drawn renderer. They must
        // invalidate the control when changed; auto-properties left stale pixels
        // on screen until the next hover event forced a repaint.
        private string _iconName = "Menu";
        private Color _accentColor = Color.MediumPurple;
        private Color _hoverColor = Color.FromArgb(48, 47, 62);
        private bool _isWindowControl;
        private Image? _profileAvatar;
        private bool _hover;
        private bool _pressed;
        private float _hoverProgress;
        private readonly System.Windows.Forms.Timer _motionTimer = new() { Interval = 15 };
        private bool _animationsEnabled = true;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool AnimationsEnabled
        {
            get => _animationsEnabled;
            set { _animationsEnabled = value; if (!value) { _motionTimer.Stop(); _hoverProgress = _hover ? 1f : 0f; } InvalidateVisual(); }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string IconName
        {
            get => _iconName;
            set
            {
                var next = string.IsNullOrWhiteSpace(value) ? "Menu" : value;
                if (string.Equals(_iconName, next, StringComparison.Ordinal)) return;
                _iconName = next;
                InvalidateVisual();
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color AccentColor
        {
            get => _accentColor;
            set { if (_accentColor == value) return; _accentColor = value; InvalidateVisual(); }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color HoverColor
        {
            get => _hoverColor;
            set { if (_hoverColor == value) return; _hoverColor = value; InvalidateVisual(); }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool IsWindowControl
        {
            get => _isWindowControl;
            set { if (_isWindowControl == value) return; _isWindowControl = value; InvalidateVisual(); }
        }

        public void SetProfileAvatar(Image? image)
        {
            Image? replacement = null;
            try { if (image is not null) replacement = new Bitmap(image); }
            catch { replacement = null; }
            var previous = _profileAvatar;
            _profileAvatar = replacement;
            previous?.Dispose();
            InvalidateVisual();
        }

        public ChromeIconButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            FlatAppearance.MouseOverBackColor = Color.Transparent;
            FlatAppearance.MouseDownBackColor = Color.Transparent;
            Text = string.Empty;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            _motionTimer.Tick += (_, _) =>
            {
                var target = _hover ? 1f : 0f;
                _hoverProgress += (target - _hoverProgress) * 0.34f;
                if (Math.Abs(target - _hoverProgress) < 0.018f)
                {
                    _hoverProgress = target;
                    _motionTimer.Stop();
                }
                Invalidate();
            };
        }

        private void StartHoverMotion()
        {
            if (IsDisposed) return;
            if (!_animationsEnabled) { _hoverProgress = _hover ? 1f : 0f; Invalidate(); return; }
            if (!MainForm.TryStartUiTimer(_motionTimer))
            {
                _animationsEnabled = false;
                _hoverProgress = _hover ? 1f : 0f;
                InvalidateVisual();
            }
        }

        private Color ResolveSurfaceColor()
        {
            // Walk the complete ancestor chain. Some buttons live in transparent
            // FlowLayoutPanels nested inside transparent panels; checking only the
            // parent/grandparent could clear them with Color.Transparent and leave
            // old glyphs visible underneath.
            if (!BackColor.IsEmpty && BackColor.A > 0 && BackColor != Color.Transparent)
                return BackColor;

            for (Control? ancestor = Parent; ancestor is not null; ancestor = ancestor.Parent)
            {
                var candidate = ancestor.BackColor;
                if (!candidate.IsEmpty && candidate.A > 0 && candidate != Color.Transparent)
                    return candidate;
            }

            return SystemColors.Control;
        }

        private void InvalidateVisual()
        {
            if (IsDisposed) return;
            if (IsHandleCreated) Invalidate();
            Parent?.Invalidate(Bounds);
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            InvalidateVisual();
        }

        protected override void OnParentBackColorChanged(EventArgs e)
        {
            base.OnParentBackColorChanged(e);
            InvalidateVisual();
        }

        protected override void OnBackColorChanged(EventArgs e)
        {
            base.OnBackColorChanged(e);
            InvalidateVisual();
        }

        protected override void OnForeColorChanged(EventArgs e)
        {
            base.OnForeColorChanged(e);
            InvalidateVisual();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            InvalidateVisual();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using var background = new SolidBrush(ResolveSurfaceColor());
            e.Graphics.FillRectangle(background, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            // Fully repaint the button on every paint pass. This avoids artifacts
            // when controls are reparented between the top bar and sidebar footer.
            using (var background = new SolidBrush(ResolveSurfaceColor()))
                g.FillRectangle(background, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(1, 1, Width - 3, Height - 3);
            var hover = IconName == "Close" ? Color.FromArgb(190, 205, 47, 63) : HoverColor;
            var motionAmount = _pressed ? Math.Max(0.45f, _hoverProgress) : _hoverProgress;
            if (motionAmount > 0.008f)
            {
                using var path = RoundedPath(r, IsWindowControl ? 10 : 12);
                var blendAmount = Math.Clamp(motionAmount * (_pressed ? 0.78f : 0.42f), 0f, 1f);
                using var brush = new SolidBrush(Blend(ResolveSurfaceColor(), hover, blendAmount));
                g.FillPath(brush, path);
            }
            var color = !Enabled ? Color.FromArgb(100, ForeColor) : (IconName == "Google" ? Color.FromArgb(66, 133, 244) : ForeColor);
            using var pen = new Pen(color, 1.45f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            var cx = Width / 2f;
            var cy = Height / 2f;
            // 34–36 px click target with a restrained 14–17 px icon.
            var s = Math.Min(Width, Height) * 0.175f * (1f + (_hoverProgress * 0.035f) - (_pressed ? 0.025f : 0f));
            switch (IconName)
            {
                case "Back": g.DrawLine(pen, cx + s, cy, cx - s, cy); g.DrawLine(pen, cx - s, cy, cx + 1, cy - s); g.DrawLine(pen, cx - s, cy, cx + 1, cy + s); break;
                case "Forward": g.DrawLine(pen, cx - s, cy, cx + s, cy); g.DrawLine(pen, cx + s, cy, cx - 1, cy - s); g.DrawLine(pen, cx + s, cy, cx - 1, cy + s); break;
                case "Reload": g.DrawArc(pen, cx - s - 2, cy - s - 2, (s + 2) * 2, (s + 2) * 2, 40, 285); g.DrawLine(pen, cx + s + 1, cy - s - 2, cx + s + 1, cy - 1); g.DrawLine(pen, cx + s + 1, cy - s - 2, cx + s - 4, cy - s - 1); break;
                case "Home": g.DrawLine(pen, cx - s - 2, cy - 1, cx, cy - s - 3); g.DrawLine(pen, cx, cy - s - 3, cx + s + 2, cy - 1); g.DrawLine(pen, cx - s + 1, cy - 2, cx - s + 1, cy + s + 3); g.DrawLine(pen, cx + s - 1, cy - 2, cx + s - 1, cy + s + 3); g.DrawLine(pen, cx - s + 1, cy + s + 3, cx + s - 1, cy + s + 3); g.DrawRectangle(pen, cx - 2.5f, cy + 2, 5, s); break;
                case "Bookmark":
                    using (var path = new GraphicsPath()) { path.AddPolygon(new[] { new PointF(cx, cy - s - 3), new PointF(cx + s + 2, cy - s + 1), new PointF(cx + s + 2, cy + s + 3), new PointF(cx, cy + s + 1), new PointF(cx - s - 2, cy + s + 3), new PointF(cx - s - 2, cy - s + 1) }); g.DrawPath(pen, path); } break;
                case "Download": g.DrawLine(pen, cx, cy - s - 3, cx, cy + 3); g.DrawLine(pen, cx, cy + 3, cx - 4, cy - 1); g.DrawLine(pen, cx, cy + 3, cx + 4, cy - 1); g.DrawLine(pen, cx - s - 3, cy + s + 3, cx + s + 3, cy + s + 3); g.DrawLine(pen, cx - s - 3, cy + s + 3, cx - s - 3, cy + s); g.DrawLine(pen, cx + s + 3, cy + s + 3, cx + s + 3, cy + s); break;
                case "History": g.DrawArc(pen, cx - s - 2, cy - s - 2, (s + 2) * 2, (s + 2) * 2, 42, 290); g.DrawLine(pen, cx, cy - s + 1, cx, cy); g.DrawLine(pen, cx, cy, cx + s - 1, cy + 2); g.DrawLine(pen, cx - s - 3, cy - s - 1, cx - s - 3, cy - 1); g.DrawLine(pen, cx - s - 3, cy - s - 1, cx - 2, cy - s - 1); break;
                case "Settings": g.DrawEllipse(pen, cx - s, cy - s, s * 2, s * 2); g.DrawEllipse(pen, cx - 2.2f, cy - 2.2f, 4.4f, 4.4f); for (int i = 0; i < 8; i++) { var a = i * Math.PI / 4; g.DrawLine(pen, cx + (float)Math.Cos(a) * (s + 1), cy + (float)Math.Sin(a) * (s + 1), cx + (float)Math.Cos(a) * (s + 3), cy + (float)Math.Sin(a) * (s + 3)); } break;
                case "Google":
                    if (_profileAvatar is not null)
                    {
                        var avatarSize = Math.Max(18, Math.Min(Width, Height) - 12);
                        var avatarBounds = new Rectangle((Width - avatarSize) / 2, (Height - avatarSize) / 2, avatarSize, avatarSize);
                        using var avatarClip = new GraphicsPath();
                        avatarClip.AddEllipse(avatarBounds);
                        var previousClip = g.Clip;
                        g.SetClip(avatarClip);
                        g.DrawImage(_profileAvatar, avatarBounds);
                        g.Clip = previousClip;
                        using var avatarBorder = new Pen(Color.FromArgb(150, ForeColor), 0.9f);
                        g.DrawEllipse(avatarBorder, avatarBounds);
                    }
                    else
                    {
                        using var f = new Font("Segoe UI", 10f, FontStyle.Bold);
                        using var b = new SolidBrush(AccentColor);
                        g.DrawString("G", f, b, cx - 9, cy - 10);
                    }
                    break;
                case "Plus": g.DrawLine(pen, cx - s, cy, cx + s, cy); g.DrawLine(pen, cx, cy - s, cx, cy + s); break;
                case "Sidebar": g.DrawRectangle(pen, cx - s - 4, cy - s - 4, (s + 4) * 2, (s + 4) * 2); g.DrawLine(pen, cx - 2, cy - s - 3, cx - 2, cy + s + 3); break;
                case "Pin":
                    g.DrawLine(pen, cx, cy - s - 4, cx, cy + s + 5);
                    g.DrawLine(pen, cx - s - 3, cy - s + 1, cx + s + 3, cy - s + 1);
                    g.DrawLine(pen, cx - s - 3, cy - s + 1, cx - 1, cy + 1);
                    g.DrawLine(pen, cx + s + 3, cy - s + 1, cx + 1, cy + 1);
                    break;
                case "TabsTop": g.DrawLine(pen, cx - s - 6, cy - s - 3, cx + s + 6, cy - s - 3); g.DrawLine(pen, cx - s - 6, cy - s + 2, cx + s + 6, cy - s + 2); g.DrawRectangle(pen, cx - s - 6, cy - 2, (s + 6) * 2, s + 8); break;
                case "FloatVideo":
                    using (var pipPath = new GraphicsPath())
                    {
                        var pipRect = new RectangleF(cx - s - 3, cy - s + 1, (s + 3) * 2, (s + 2) * 2);
                        pipPath.AddArc(pipRect.X, pipRect.Y, 5, 5, 180, 90);
                        pipPath.AddArc(pipRect.Right - 5, pipRect.Y, 5, 5, 270, 90);
                        pipPath.AddArc(pipRect.Right - 5, pipRect.Bottom - 5, 5, 5, 0, 90);
                        pipPath.AddArc(pipRect.X, pipRect.Bottom - 5, 5, 5, 90, 90);
                        pipPath.CloseFigure();
                        g.DrawPath(pen, pipPath);
                    }
                    using (var play = new SolidBrush(color))
                    {
                        var points = new[] { new PointF(cx - 2.2f, cy - 3.5f), new PointF(cx + 3.2f, cy), new PointF(cx - 2.2f, cy + 3.5f) };
                        g.FillPolygon(play, points);
                    }
                    break;
                case "Menu": using (var dotBrush = new SolidBrush(color)) for (int i = -1; i <= 1; i++) g.FillEllipse(dotBrush, cx - 1.7f, cy + i * 6 - 1.7f, 3.4f, 3.4f); break;
                case "Minimize": g.DrawLine(pen, cx - s, cy + 2, cx + s, cy + 2); break;
                case "Maximize": g.DrawRectangle(pen, cx - s - 1, cy - s - 1, (s + 1) * 2, (s + 1) * 2); break;
                case "Restore": g.DrawRectangle(pen, cx - s + 2, cy - s - 3, s * 2, s * 2); g.DrawRectangle(pen, cx - s - 3, cy - s + 2, s * 2, s * 2); break;
                case "Close": g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s); g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s); break;
                case "ReturnTab":
                    g.DrawRectangle(pen, cx - s - 4, cy - s - 3, (s + 4) * 2, (s + 3) * 2);
                    g.DrawLine(pen, cx + s + 1, cy, cx - 1, cy);
                    g.DrawLine(pen, cx - 1, cy, cx + 3, cy - 4);
                    g.DrawLine(pen, cx - 1, cy, cx + 3, cy + 4);
                    break;
                case "Play":
                    using (var playBrush = new SolidBrush(color))
                        g.FillPolygon(playBrush, new[] { new PointF(cx - s, cy - s - 1), new PointF(cx + s, cy), new PointF(cx - s, cy + s + 1) });
                    break;
                case "Pause":
                    using (var pauseBrush = new SolidBrush(color))
                    {
                        g.FillRectangle(pauseBrush, cx - s, cy - s, 2.4f, s * 2);
                        g.FillRectangle(pauseBrush, cx + 2, cy - s, 2.4f, s * 2);
                    }
                    break;
                case "Volume":
                    g.DrawPolygon(pen, new[] { new PointF(cx - s - 1, cy - 3), new PointF(cx - 2, cy - 3), new PointF(cx + 2, cy - 6), new PointF(cx + 2, cy + 6), new PointF(cx - 2, cy + 3), new PointF(cx - s - 1, cy + 3) });
                    g.DrawArc(pen, cx, cy - 7, 12, 14, -55, 110);
                    break;
                case "Mute":
                    g.DrawPolygon(pen, new[] { new PointF(cx - s - 1, cy - 3), new PointF(cx - 2, cy - 3), new PointF(cx + 2, cy - 6), new PointF(cx + 2, cy + 6), new PointF(cx - 2, cy + 3), new PointF(cx - s - 1, cy + 3) });
                    g.DrawLine(pen, cx + 4, cy - 4, cx + 9, cy + 4);
                    g.DrawLine(pen, cx + 9, cy - 4, cx + 4, cy + 4);
                    break;
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; StartHoverMotion(); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _pressed = false; StartHoverMotion(); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = e.Button == MouseButtons.Left; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _motionTimer.Dispose();
                _profileAvatar?.Dispose();
                _profileAvatar = null;
            }
            base.Dispose(disposing);
        }

        private static Color Blend(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R-a.R)*t), (int)(a.G + (b.G-a.G)*t), (int)(a.B + (b.B-a.B)*t));
        private static GraphicsPath RoundedPath(Rectangle r, int radius)
        {
            var path = new GraphicsPath(); var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path;
        }
    }

    private sealed class ChromeAddressPanel : Panel
    {
        private bool _isFocused;
        private bool _animationsEnabled = true;
        private float _focusProgress;
        private readonly System.Windows.Forms.Timer _motionTimer = new() { Interval = 15 };

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color SurfaceColor { get; set; } = Color.FromArgb(31, 32, 44);
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color OutlineColor { get; set; } = Color.FromArgb(60, 60, 75);
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color FocusColor { get; set; } = Color.MediumPurple;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool AnimationsEnabled
        {
            get => _animationsEnabled;
            set
            {
                _animationsEnabled = value;
                if (!value) { _motionTimer.Stop(); _focusProgress = _isFocused ? 1f : 0f; }
                Invalidate();
            }
        }
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool IsFocused
        {
            get => _isFocused;
            set
            {
                if (_isFocused == value) return;
                _isFocused = value;
                if (!_animationsEnabled) { _focusProgress = value ? 1f : 0f; Invalidate(); return; }
                if (!MainForm.TryStartUiTimer(_motionTimer))
                {
                    _animationsEnabled = false;
                    _focusProgress = _isFocused ? 1f : 0f;
                    Invalidate();
                }
            }
        }

        public ChromeAddressPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _motionTimer.Tick += (_, _) =>
            {
                var target = _isFocused ? 1f : 0f;
                _focusProgress += (target - _focusProgress) * 0.30f;
                if (Math.Abs(target - _focusProgress) < 0.015f)
                {
                    _focusProgress = target;
                    _motionTimer.Stop();
                }
                Invalidate();
            };
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? Color.Transparent);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(1, 1, Width - 3, Height - 3);
            using var path = RoundedPath(r, 16);
            var fill = Blend(SurfaceColor, FocusColor, 0.045f * _focusProgress);
            using var brush = new SolidBrush(fill);
            var outline = Blend(OutlineColor, FocusColor, _focusProgress);
            using var pen = new Pen(Color.FromArgb((int)(105 + 100 * _focusProgress), outline), 0.9f + 0.6f * _focusProgress);
            e.Graphics.FillPath(brush, path);
            e.Graphics.DrawPath(pen, path);
            if (_focusProgress > 0.02f)
            {
                using var glowPen = new Pen(Color.FromArgb((int)(24 * _focusProgress), FocusColor), 3.5f);
                e.Graphics.DrawPath(glowPen, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _motionTimer.Dispose();
            base.Dispose(disposing);
        }

        private static Color Blend(Color a, Color b, float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return Color.FromArgb((int)(a.R + (b.R-a.R)*t), (int)(a.G + (b.G-a.G)*t), (int)(a.B + (b.B-a.B)*t));
        }
        private static GraphicsPath RoundedPath(Rectangle r, int radius)
        {
            var path = new GraphicsPath(); var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path;
        }
    }

    private sealed class NebulaMenuColorTable : ProfessionalColorTable
    {
        private readonly bool _light;
        private readonly Color _accent;
        public NebulaMenuColorTable(bool light, Color accent) { _light = light; _accent = accent; }
        public override Color ToolStripDropDownBackground => _light ? Color.FromArgb(251, 250, 254) : Color.FromArgb(25, 25, 36);
        public override Color ImageMarginGradientBegin => ToolStripDropDownBackground;
        public override Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
        public override Color ImageMarginGradientEnd => ToolStripDropDownBackground;
        public override Color MenuBorder => _light ? Color.FromArgb(228, 226, 238) : Color.FromArgb(54, 53, 70);
        public override Color MenuItemSelected => Color.FromArgb(_light ? 31 : 45, _accent);
        public override Color MenuItemBorder => Color.Transparent;
        public override Color SeparatorDark => _light ? Color.FromArgb(226, 224, 235) : Color.FromArgb(58, 57, 73);
    }

    private sealed class NebulaMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly bool _light;
        private readonly Color _accent;
        private readonly Color _foreground;
        private readonly Color _muted;
        public NebulaMenuRenderer(bool light, Color accent, Color foreground, Color muted)
            : base(new NebulaMenuColorTable(light, accent))
        { _light = light; _accent = accent; _foreground = foreground; _muted = muted; RoundedEdges = true; }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled || e.Item is ToolStripSeparator) return;
            if (!e.Item.Selected && !e.Item.Pressed) return;
            var r = Rectangle.Inflate(e.Item.ContentRectangle, -4, -2);
            r.X += 1; r.Width = Math.Max(1, r.Width - 2);
            if (r.Width <= 0 || r.Height <= 0) return;
            var fill = e.Item.Pressed
                ? Color.FromArgb(_light ? 54 : 72, _accent)
                : Color.FromArgb(_light ? 31 : 44, _accent);
            using var path = RoundedMenuPath(r, 8);
            using var brush = new SolidBrush(fill);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var y = e.Item.ContentRectangle.Top + e.Item.ContentRectangle.Height / 2;
            using var pen = new Pen(_light ? Color.FromArgb(228, 226, 237) : Color.FromArgb(57, 56, 72));
            e.Graphics.DrawLine(pen, 13, y, e.ToolStrip.Width - 13, y);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(_light ? Color.FromArgb(251, 250, 254) : Color.FromArgb(25, 25, 36));
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        private static GraphicsPath RoundedMenuPath(Rectangle r, int radius)
        {
            var path = new GraphicsPath(); var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path;
        }
    }

    private sealed class BrowserTab
    {
        public BrowserTab(string url, string title) { Url = url; Title = title; }
        public string Url { get; set; }
        public string Title { get; set; }
        public Image? Favicon { get; set; }
        public List<string> History { get; set; } = new();
        public int HistoryIndex { get; set; } = -1;
        public bool IsFloatingVideo { get; set; }
        public bool AnimateSelection { get; set; }
        public bool HasLoadedContent { get; set; }
        public bool IsNavigating { get; set; }
        public bool SuppressHistoryForCurrentNavigation { get; set; }
        public WebView2? WebView { get; set; }
    }
}
