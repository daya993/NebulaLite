using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NebulaLite;

/// <summary>
/// Nébula's native preferences shell. The form deliberately uses a small set of
/// reusable surfaces, spacing rules and owner-drawn controls so every page feels
/// like part of one product instead of a collection of WinForms dialogs.
/// </summary>
internal sealed class SettingsForm : Form
{
    private readonly BrowserSettings _settings;
    private readonly bool _light;
    private readonly Color _windowBg;
    private readonly Color _sidebarBg;
    private readonly Color _cardBg;
    private readonly Color _raisedBg;
    private readonly Color _textColor;
    private readonly Color _mutedColor;
    private readonly Color _lineColor;
    private Color _accentColor;

    private readonly Panel _contentHost = new();
    private readonly List<SettingsNavButton> _navigation = new();
    private readonly List<Panel> _pages = new();
    private readonly System.Windows.Forms.Timer _pageTransitionTimer = new() { Interval = 15 };
    private Panel? _transitionPage;
    private int _pageTransitionStep;

    private readonly ComboBox _theme = new();
    private readonly ModernSelect _search = new();
    private readonly ModernSelect _layout = new();
    private readonly TextBox _home = new();
    private readonly ModernStepper _zoom = new();
    private readonly ModernToggle _compact = new();
    private readonly ModernToggle _animations = new();
    private readonly ModernToggle _startupAnimation = new();
    private readonly ModernToggle _restore = new();
    private readonly ModernToggle _autoPictureInPicture = new();
    private readonly ModernToggle _keepTabsLoaded = new();
    private readonly ModernToggle _devTools = new();
    private readonly ModernToggle _autofill = new();
    private readonly ModernToggle _passwords = new();
    private readonly ModernToggle _sidebarPinned = new();
    private readonly TextBox _css = new();
    private ThemeSelectorControl? _themeSelector;
    private BrandMark? _brandMark;
    private Panel? _header;
    private PillButton? _saveButton;
    private PillButton? _hexButton;

    public SettingsForm(BrowserSettings settings)
    {
        _settings = settings.Clone();
        _light = _settings.Theme == "Claro" || (_settings.Theme == "Sistema" && IsWindowsLightTheme());
        _windowBg = _light ? Color.FromArgb(248, 248, 252) : Color.FromArgb(12, 13, 20);
        _sidebarBg = _light ? Color.FromArgb(241, 240, 248) : Color.FromArgb(18, 19, 30);
        _cardBg = _light ? Color.White : Color.FromArgb(25, 26, 39);
        _raisedBg = _light ? Color.FromArgb(246, 245, 251) : Color.FromArgb(34, 35, 50);
        _textColor = _light ? Color.FromArgb(32, 31, 47) : Color.FromArgb(244, 242, 251);
        _mutedColor = _light ? Color.FromArgb(103, 101, 122) : Color.FromArgb(158, 156, 178);
        _lineColor = _light ? Color.FromArgb(227, 225, 238) : Color.FromArgb(47, 48, 66);
        try { _accentColor = ColorTranslator.FromHtml(_settings.Accent); }
        catch { _accentColor = Color.FromArgb(155, 131, 255); }
        foreach (var toggle in new[] { _compact, _animations, _startupAnimation, _restore, _autoPictureInPicture, _keepTabsLoaded, _devTools, _autofill, _passwords, _sidebarPinned })
            toggle.AnimationsEnabled = _settings.EnableAnimations;

        Text = "Nébula · Configuración";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(1240, 850);
        MinimumSize = new Size(1040, 720);
        Font = new Font("Segoe UI", 9.25f);
        BackColor = _windowBg;
        ForeColor = _textColor;
        KeyPreview = true;
        _pageTransitionTimer.Tick += (_, _) =>
        {
            if (_transitionPage is null || _transitionPage.IsDisposed)
            {
                _pageTransitionTimer.Stop();
                _transitionPage = null;
                return;
            }
            _pageTransitionStep++;
            var progress = Math.Min(1f, _pageTransitionStep / 7f);
            var eased = 1f - (1f - progress) * (1f - progress);
            var left = 28 + (int)Math.Round(14 * (1f - eased));
            _transitionPage.Padding = new Padding(left, 22, 28, 18);
            if (progress >= 1f)
            {
                _transitionPage.Padding = new Padding(28, 22, 28, 18);
                _pageTransitionTimer.Stop();
                _transitionPage = null;
            }
        };
        FormClosed += (_, _) => _pageTransitionTimer.Dispose();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            if (e.Control && e.KeyCode == Keys.S) { e.SuppressKeyPress = true; SaveAndClose(this, EventArgs.Empty); }
        };

        BuildShell();
        BuildPages();
        ShowPage(0);
        ApplyRoundedRegion(this, 18);
    }

    public BrowserSettings? Result { get; private set; }

    private void BuildShell()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = _lineColor,
            Margin = Padding.Empty,
            Padding = new Padding(1)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = _windowBg, Padding = new Padding(24, 0, 18, 0) };
        header.MouseDown += DragWindow;
        _header = header;
        header.Paint += (_, e) =>
        {
            if (header.Width < 4 || header.Height < 4) return;
            var area = new Rectangle(0, 0, header.Width, header.Height);
            using var glow = new LinearGradientBrush(area, Color.FromArgb(_light ? 40 : 54, _accentColor), Color.FromArgb(0, _accentColor), 0f);
            e.Graphics.FillRectangle(glow, area);
            using var pen = new Pen(_lineColor);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        var mark = new BrandMark(_accentColor) { Location = new Point(24, 18), Size = new Size(40, 40) };
        _brandMark = mark;
        var brand = new Label
        {
            Text = "NÉBULA", Location = new Point(76, 15), Size = new Size(150, 23),
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold), ForeColor = _textColor,
            TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent
        };
        var subtitle = new Label
        {
            Text = "PREFERENCIAS DEL NAVEGADOR", Location = new Point(77, 39), Size = new Size(260, 17),
            Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = _mutedColor,
            TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent
        };
        var close = MakeIconButton("×", "Cerrar configuración", _windowBg, _mutedColor, true);
        close.Size = new Size(36, 36);
        close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        close.Location = new Point(ClientSize.Width - 62, 20);
        close.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        header.Resize += (_, _) => { close.Location = new Point(header.ClientSize.Width - 56, 20); header.Invalidate(); };
        header.Controls.Add(mark);
        header.Controls.Add(brand);
        header.Controls.Add(subtitle);
        header.Controls.Add(close);
        close.BringToFront();
        root.Controls.Add(header, 0, 0);

        // Explicit grid cells prevent Dock=Fill/Dock=Left overlap and DPI-dependent Z-order issues.
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = _windowBg, Margin = Padding.Empty, Padding = Padding.Empty
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 264));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var sidebar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7,
            BackColor = _sidebarBg, Padding = new Padding(16, 20, 16, 14), Margin = Padding.Empty
        };
        sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        for (var row = 1; row <= 4; row++) sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        var sideTop = new Label
        {
            Text = "CONFIGURACIÓN", Dock = DockStyle.Fill,
            ForeColor = _mutedColor, Font = new Font("Segoe UI", 7.7f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0), BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        sidebar.Controls.Add(sideTop, 0, 0);
        AddNavigationButton(sidebar, "General", "⌂", "Navegación y comportamiento", 0);
        AddNavigationButton(sidebar, "Apariencia", "✧", "Colores y distribución", 1);
        AddNavigationButton(sidebar, "Privacidad", "◇", "Datos y permisos", 2);
        AddNavigationButton(sidebar, "CSS personalizado", "</>", "Estilos para páginas web", 3);

        var sideBottom = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(8, 9, 8, 0), Margin = Padding.Empty };
        sideBottom.Paint += (_, e) =>
        {
            using var pen = new Pen(_lineColor);
            e.Graphics.DrawLine(pen, 0, 0, sideBottom.ClientSize.Width, 0);
        };
        var version = new Label
        {
            Text = "NÉBULA LITE  ·  1.8.9\nChromium · WebView2",
            Dock = DockStyle.Fill, ForeColor = _mutedColor,
            Font = new Font("Segoe UI", 7.6f), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent
        };
        sideBottom.Controls.Add(version);
        sidebar.Controls.Add(sideBottom, 0, 6);

        _contentHost.Dock = DockStyle.Fill;
        _contentHost.BackColor = _windowBg;
        _contentHost.Margin = Padding.Empty;
        body.Controls.Add(sidebar, 0, 0);
        body.Controls.Add(_contentHost, 1, 0);
        root.Controls.Add(body, 0, 1);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = _windowBg, Padding = new Padding(28, 11, 28, 11), Margin = Padding.Empty
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(_lineColor);
            e.Graphics.DrawLine(pen, 0, 0, footer.ClientSize.Width, 0);
        };
        var hint = new Label
        {
            Text = "Los cambios se aplican al guardar  ·  Ctrl + S",
            Dock = DockStyle.Fill, ForeColor = _mutedColor,
            Font = new Font("Segoe UI", 8.2f), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, BackColor = Color.Transparent, Padding = Padding.Empty, Margin = Padding.Empty,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        var save = MakeActionButton("Guardar cambios", 150, _accentColor, BestTextColor(_accentColor), true);
        _saveButton = save;
        save.Margin = new Padding(8, 3, 0, 3);
        save.Click += SaveAndClose;
        var cancel = MakeActionButton("Cancelar", 104, _raisedBg, _textColor, false);
        cancel.Margin = new Padding(0, 3, 0, 3);
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        footer.Controls.Add(hint, 0, 0);
        footer.Controls.Add(actions, 1, 0);
        root.Controls.Add(footer, 0, 2);
    }

    private void AddThemeCard(Panel page, ThemeSelectorControl selector)
    {
        AddControlCard(page, CreateThemeCard(selector));
    }

    private void AddNavigationButton(Control sidebar, string title, string glyph, string subtitle, int index)
    {
        var button = new SettingsNavButton(title, glyph, subtitle, _sidebarBg, _textColor, _mutedColor, _accentColor, _settings.EnableAnimations)
        {
            Tag = index,
            Dock = DockStyle.Fill,
            Height = 62,
            Margin = new Padding(0, 4, 0, 4)
        };
        button.Click += (_, _) => ShowPage(index);
        if (sidebar is TableLayoutPanel grid) grid.Controls.Add(button, 0, index + 1);
        else sidebar.Controls.Add(button);
        _navigation.Add(button);
    }

    private void BuildPages()
    {
        var general = CreatePage("General", "Ajusta la forma en que Nébula navega y organiza tus sesiones.", "BÁSICOS");
        _search.SetItems("DuckDuckGo", "Google", "Bing", "Brave Search");
        _search.SelectedItem = _settings.SearchEngine;
        AddCard(general, "Buscador predeterminado", "Se utilizará cuando escribas una consulta en la barra de direcciones.", _search, "WEB");

        _home.Text = _settings.HomePage;
        AddCard(general, "Página de inicio", "Puedes usar nebula://inicio o introducir cualquier dirección web.", _home, "URL");

        _zoom.Minimum = 50; _zoom.Maximum = 200; _zoom.Increment = 5;
        _zoom.Value = Math.Clamp(_settings.Zoom, 50, 200);
        AddCard(general, "Zoom predeterminado", "Tamaño inicial del contenido de las páginas web.", _zoom, "%");
        AddDefaultBrowserCard(general);

        _restore.Text = "Restaurar pestañas al iniciar";
        _restore.Checked = _settings.RestoreSession;
        AddCheckCard(general, _restore, "Vuelve a abrir las páginas de tu última sesión.");
        _startupAnimation.Text = "Animación de inicio estilo Nébula";
        _startupAnimation.Checked = _settings.ShowStartupAnimation;
        AddCheckCard(general, _startupAnimation, "Muestra una introducción animada de unos segundos al abrir el navegador. Desactívala para entrar directamente.");
        _autoPictureInPicture.Text = "Picture-in-Picture automático";
        _autoPictureInPicture.Checked = _settings.AutoPictureInPictureOnTabSwitch;
        AddCheckCard(general, _autoPictureInPicture, "En el modo Ahorro de RAM, separa automáticamente un vídeo con sonido al cambiar de pestaña. En modo Mantener cargadas, el vídeo continúa en su pestaña de fondo.");
        _keepTabsLoaded.Text = "Mantener todas las pestañas cargadas";
        _keepTabsLoaded.Checked = _settings.KeepTabsLoaded;
        AddCheckCard(general, _keepTabsLoaded, "Conserva WhatsApp, YouTube y otras páginas vivas al cambiar de pestaña: mantiene su DOM, formularios, scroll y conexiones mientras Nébula está abierto. Está activado por defecto. Consume más RAM; cada pestaña recibe una vista Chromium al visitarla por primera vez. Al cerrar Nébula, la sesión restaura las direcciones, pero las páginas se vuelven a cargar.");
        AddInfoCard(general, "Modo de memoria", "Mantener cargadas (predeterminado): una vista Chromium por pestaña visitada; WhatsApp y otras apps web no se desmontan al cambiar de pestaña. Ahorro de RAM: reutiliza una sola vista, libera las inactivas y puede recargar sus páginas al volver. Más pestañas vivas significan más memoria utilizada.", "RAM");

        var appearance = CreatePage("Apariencia", "Personaliza el aspecto, los colores y el comportamiento visual de Nébula.", "PERSONALIZACIÓN");
        _theme.Items.AddRange(new object[] { "Oscuro", "Claro", "Sistema" });
        _theme.DropDownStyle = ComboBoxStyle.DropDownList;
        _theme.SelectedItem = _settings.Theme;
        var themeSelector = new ThemeSelectorControl(_settings.Theme, _accentColor, _cardBg, _raisedBg, _textColor, _mutedColor)
        {
            Dock = DockStyle.Fill,
            Width = 360,
            Height = 58,
            Margin = new Padding(0)
        };
        _themeSelector = themeSelector;
        themeSelector.SelectedThemeChanged += (_, _) => _theme.SelectedItem = themeSelector.SelectedTheme;
        AddThemeCard(appearance, themeSelector);

        var accentPalette = BuildAccentPaletteCard();
        AddControlCard(appearance, accentPalette);

        _layout.SetItems("Pestañas laterales", "Pestañas superiores");
        _layout.SelectedIndex = _settings.VerticalTabs ? 0 : 1;
        AddCard(appearance, "Diseño de pestañas", "Cambia la posición de la lista de pestañas. Puedes elegir una barra lateral o una fila superior.", _layout, "LAYOUT");

        _compact.Text = "Interfaz compacta";
        _compact.Checked = _settings.CompactMode;
        AddCheckCard(appearance, _compact, "Reduce la altura de las barras y el espacio entre controles para dar más superficie a las páginas.");
        _animations.Text = "Animaciones suaves de interfaz";
        _animations.Checked = _settings.EnableAnimations;
        _animations.CheckedChanged += (_, _) =>
        {
            foreach (var nav in _navigation) nav.AnimationsEnabled = _animations.Checked;
            foreach (var toggle in new[] { _compact, _startupAnimation, _restore, _autoPictureInPicture, _keepTabsLoaded, _devTools, _autofill, _passwords, _sidebarPinned })
                toggle.AnimationsEnabled = _animations.Checked;
            if (!_animations.Checked)
            {
                _pageTransitionTimer.Stop();
                if (_transitionPage is not null) _transitionPage.Padding = new Padding(28, 22, 28, 18);
                _transitionPage = null;
            }
        };
        AddCheckCard(appearance, _animations, "Activa transiciones discretas en pestañas, botones, paneles y cambios de sección. Desactívalas para una interfaz más inmediata.");
        _sidebarPinned.Text = "Mantener visible la barra lateral";
        _sidebarPinned.Checked = _settings.SidebarPinned;
        AddCheckCard(appearance, _sidebarPinned, "Mantén la lista de pestañas abierta. Si está desactivado, aparece al acercar el cursor al borde izquierdo.");
        AddInfoCard(appearance, "Personalización", "El tema controla las superficies y el contraste. El color de acento se aplica a indicadores, selección y controles activos.", "✦");

        var privacy = CreatePage("Privacidad", "Controla qué funciones puede utilizar el navegador.", "CONTROL Y DATOS");
        _autofill.Text = "Autocompletado de formularios";
        _autofill.Checked = _settings.EnableAutofill;
        AddCheckCard(privacy, _autofill, "Muestra una sugerencia en campos compatibles. Tú decides cuándo rellenar y los campos que ya tienen contenido nunca se sobrescriben.");
        _passwords.Text = "Guardar y autocompletar contraseñas";
        _passwords.Checked = _settings.SavePasswords;
        AddCheckCard(privacy, _passwords, "Pregunta antes de guardar o actualizar una clave y ofrece rellenarla cuando enfoques un campo de acceso. Las credenciales se cifran con DPAPI para tu cuenta de Windows.");
        _devTools.Text = "Herramientas de desarrollador";
        _devTools.Checked = _settings.EnableDevTools;
        AddCheckCard(privacy, _devTools, "Activa o desactiva las herramientas de Chromium con F12.");
        AddInfoCard(privacy, "Biblioteca del navegador", "Abre el botón de historial en la barra para administrar contraseñas, perfiles de autocompletado, historial y descargas.", "▤");
        AddInfoCard(privacy, "Protección de credenciales", "Las contraseñas y los perfiles de contacto se almacenan en archivos cifrados por Windows y vinculados a tu usuario. No se sincronizan con la nube.", "◇");
        AddInfoCard(privacy, "Datos locales", "Las cookies, sesiones y almacenamiento web se conservan en el perfil de WebView2 de este equipo.", "◈");
        AddInfoCard(privacy, "Telemetría", "La compilación desactiva la telemetría de .NET CLI. Nébula no incorpora SDK propio de analítica.", "✓");
        AddInfoCard(privacy, "Cuenta Google", "El inicio de sesión se conserva mediante las cookies del perfil local. No es la sincronización de Chrome.", "G");

        var advanced = CreatePage("CSS personalizado", "Aplica estilos propios a las páginas que visitas.", "AVANZADO");
        var editorCard = NewCard(390);
        var editorHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = Color.Transparent, Padding = new Padding(18, 0, 18, 0), Margin = Padding.Empty
        };
        editorHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        editorHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        var editorTitle = new Label { Text = "HOJA DE ESTILOS", Dock = DockStyle.Fill, ForeColor = _mutedColor, Font = new Font("Segoe UI", 8f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
        var editorHint = new Label { Text = "CSS · UTF-8", Dock = DockStyle.Fill, ForeColor = _mutedColor, Font = new Font("Cascadia Code", 7.5f), TextAlign = ContentAlignment.MiddleRight, Margin = Padding.Empty };
        editorHeader.Controls.Add(editorTitle, 0, 0);
        editorHeader.Controls.Add(editorHint, 1, 0);
        _css.Multiline = true;
        _css.ScrollBars = ScrollBars.Both;
        _css.WordWrap = false;
        _css.AcceptsTab = true;
        _css.Font = new Font("Cascadia Code", 9f);
        _css.Text = _settings.CustomCss;
        _css.Dock = DockStyle.Fill;
        _css.BackColor = _raisedBg;
        _css.ForeColor = _textColor;
        _css.BorderStyle = BorderStyle.None;
        _css.Margin = new Padding(0);
        var editorLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Color.Transparent, Padding = Padding.Empty, Margin = Padding.Empty
        };
        editorLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        editorLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        editorLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var editorSurface = new Panel { Dock = DockStyle.Fill, BackColor = _raisedBg, Padding = new Padding(16), Margin = new Padding(18, 0, 18, 18) };
        editorSurface.Controls.Add(_css);
        editorLayout.Controls.Add(editorHeader, 0, 0);
        editorLayout.Controls.Add(editorSurface, 0, 1);
        editorCard.Controls.Add(editorLayout);
        AddControlCard(advanced, editorCard);
        AddInfoCard(advanced, "Consejo", "Los estilos se inyectan después de cargar la página. Algunos sitios pueden limitar las modificaciones.", "</>");
    }

    private Panel CreatePage(string title, string subtitle, string category)
    {
        var page = new Panel
        {
            Dock = DockStyle.Fill, BackColor = _windowBg,
            Padding = new Padding(30, 24, 30, 20), Visible = false, Margin = Padding.Empty
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = _windowBg, Padding = Padding.Empty, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 126));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            BackColor = _windowBg, Padding = Padding.Empty, Margin = Padding.Empty
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var eyebrow = new Label
        {
            Text = category, Dock = DockStyle.Fill,
            ForeColor = _accentColor, Font = new Font("Segoe UI", 7.7f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent, Tag = "AccentForeground",
            Margin = Padding.Empty
        };
        var heading = new Label
        {
            Text = title, Dock = DockStyle.Fill,
            Font = new Font("Segoe UI Variable Display", 25f, FontStyle.Bold), ForeColor = _textColor,
            BackColor = Color.Transparent, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft
        };
        var description = new Label
        {
            Text = subtitle, Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.9f), ForeColor = _mutedColor,
            BackColor = Color.Transparent, Margin = new Padding(1, 4, 0, 0),
            AutoEllipsis = true
        };
        header.Controls.Add(eyebrow, 0, 0);
        header.Controls.Add(heading, 0, 1);
        header.Controls.Add(description, 0, 2);

        var list = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, BackColor = _windowBg,
            Padding = new Padding(0, 10, 18, 20), Margin = Padding.Empty
        };
        list.Resize += (_, _) => ResizeCards(list);
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(list, 0, 1);
        page.Controls.Add(layout);
        page.Tag = list;
        _contentHost.Controls.Add(page);
        _pages.Add(page);
        return page;
    }

    private static string GlyphFor(string title) => title switch
    {
        "Buscador predeterminado" => "\u2315",
        "Página de inicio" => "\u2302",
        "Zoom predeterminado" => "\u2295",
        "Restaurar pestañas al iniciar" => "\u21BB",
        "Picture-in-Picture automático" => "\u25A3",
        "Mantener todas las pestañas cargadas" => "\u26A1",
        "Diseño de pestañas" => "\u25A5",
        "Interfaz compacta" => "\u25A4",
        "Animaciones suaves de interfaz" => "\u2726",
        "Mantener visible la barra lateral" => "\u2630",
        "Autocompletado de formularios" => "\u270E",
        "Guardar contraseñas" => "\u26BF",
        "Herramientas de desarrollador" => "\u2318",
        _ => "\u2022"
    };

    private Control MakeChip(string glyph)
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(16, 16, 4, 0), Margin = Padding.Empty };
        var mark = new Label
        {
            Text = glyph, Dock = DockStyle.Top, Height = 36,
            BackColor = Blend(_cardBg, _accentColor, 0.16f), ForeColor = _accentColor,
            Font = glyph.Length > 1 ? new Font("Segoe UI", 7.5f, FontStyle.Bold) : new Font("Segoe UI Symbol", 11f, FontStyle.Regular),
            TextAlign = ContentAlignment.MiddleCenter, Tag = "AccentGlyph", Margin = Padding.Empty
        };
        ApplyRoundedRegion(mark, 11);
        host.Controls.Add(mark);
        return host;
    }

    private void AddCard(Panel page, string title, string description, Control input, string badge)
    {
        var card = NewCard(120);
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1,
            BackColor = Color.Transparent, Padding = Padding.Empty, Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 238));

        var left = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Color.Transparent, Padding = new Padding(4, 14, 10, 12), Margin = Padding.Empty
        };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var titleRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = Color.Transparent, Padding = Padding.Empty, Margin = Padding.Empty
        };
        titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
        var titleLabel = new Label
        {
            Text = title, Dock = DockStyle.Fill, ForeColor = _textColor,
            Font = new Font("Segoe UI Semibold", 10f), BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty, AutoEllipsis = true
        };
        var badgeLabel = new Label
        {
            Text = badge, Dock = DockStyle.Fill, ForeColor = _accentColor,
            Font = new Font("Segoe UI", 7f, FontStyle.Bold), BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleRight, Tag = "AccentForeground", Margin = Padding.Empty
        };
        titleRow.Controls.Add(titleLabel, 0, 0);
        titleRow.Controls.Add(badgeLabel, 1, 0);
        var descriptionLabel = new Label
        {
            Text = description, Dock = DockStyle.Fill, ForeColor = _mutedColor,
            Font = new Font("Segoe UI", 8.4f), BackColor = Color.Transparent,
            TextAlign = ContentAlignment.TopLeft, AutoEllipsis = false, Margin = new Padding(0, 2, 0, 0)
        };
        left.Controls.Add(titleRow, 0, 0);
        left.Controls.Add(descriptionLabel, 0, 1);

        var right = new Panel
        {
            Dock = DockStyle.Fill, BackColor = Color.Transparent,
            Padding = Padding.Empty, Margin = Padding.Empty
        };
        var host = CreateInputSurface(input);
        right.Controls.Add(host);
        void PlaceInput()
        {
            const int inputHeight = 42;
            host.SetBounds(6, Math.Max(6, (right.ClientSize.Height - inputHeight) / 2),
                Math.Max(60, right.ClientSize.Width - 6 - 18), inputHeight);
        }
        right.Resize += (_, _) => PlaceInput();
        grid.Controls.Add(MakeChip(GlyphFor(title)), 0, 0);
        grid.Controls.Add(left, 1, 0);
        grid.Controls.Add(right, 2, 0);
        card.Controls.Add(grid);
        AddControlCard(page, card);
        FitCardToText(card, descriptionLabel, 94, 58);
        PlaceInput();
    }

    private void AddCheckCard(Panel page, ModernToggle toggle, string description)
    {
        var card = NewCard(106);
        var glyph = GlyphFor(toggle.Text);
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1,
            BackColor = Color.Transparent, Padding = Padding.Empty, Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));

        var left = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Color.Transparent, Padding = new Padding(4, 13, 10, 10), Margin = Padding.Empty
        };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = new Label
        {
            Text = toggle.Text, Dock = DockStyle.Fill, ForeColor = _textColor,
            Font = new Font("Segoe UI Semibold", 9.8f), BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty, AutoEllipsis = true
        };
        var sub = new Label
        {
            Text = description, Dock = DockStyle.Fill, ForeColor = _mutedColor,
            Font = new Font("Segoe UI", 8.3f), BackColor = Color.Transparent,
            TextAlign = ContentAlignment.TopLeft, AutoEllipsis = false, Margin = new Padding(0, 2, 0, 0)
        };
        left.Controls.Add(title, 0, 0);
        left.Controls.Add(sub, 0, 1);

        toggle.Text = string.Empty;
        toggle.Dock = DockStyle.None;
        toggle.Size = new Size(50, 30);
        toggle.Anchor = AnchorStyles.None;
        toggle.Location = Point.Empty;
        toggle.AccentColor = _accentColor;
        toggle.OffColor = _light ? Color.FromArgb(211, 211, 224) : Color.FromArgb(66, 67, 84);
        var right = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty };
        right.Controls.Add(toggle);
        void AlignToggle()
        {
            toggle.Location = new Point(Math.Max(4, (right.ClientSize.Width - toggle.Width) / 2), Math.Max(4, (right.ClientSize.Height - toggle.Height) / 2));
        }
        right.Resize += (_, _) => AlignToggle();
        grid.Controls.Add(MakeChip(glyph), 0, 0);
        grid.Controls.Add(left, 1, 0);
        grid.Controls.Add(right, 2, 0);
        card.Controls.Add(grid);
        AddControlCard(page, card);
        FitCardToText(card, sub, 82, 58);
        AlignToggle();
    }

    private void AddDefaultBrowserCard(Panel page)
    {
        var card = NewCard(116);
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1,
            BackColor = Color.Transparent, Padding = Padding.Empty, Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Color.Transparent, Padding = new Padding(4, 14, 10, 10), Margin = Padding.Empty
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = new Label
        {
            Text = "Navegador predeterminado", Dock = DockStyle.Fill, ForeColor = _textColor,
            Font = new Font("Segoe UI Semibold", 9.8f), BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty
        };
        var description = new Label
        {
            Text = "Nébula se registra para enlaces HTTP/HTTPS y archivos .htm/.html. Abre la configuración y selecciónalo en Aplicaciones predeterminadas.",
            Dock = DockStyle.Fill, ForeColor = _mutedColor, Font = new Font("Segoe UI", 8.3f),
            BackColor = Color.Transparent, AutoEllipsis = false, Margin = new Padding(0, 2, 0, 0)
        };
        body.Controls.Add(title, 0, 0);
        body.Controls.Add(description, 0, 1);

        var openSettings = MakeActionButton("Elegir", 118, _raisedBg, _textColor, false);
        openSettings.Anchor = AnchorStyles.Right;
        openSettings.Margin = new Padding(0, 0, 14, 0);
        openSettings.Click += (_, _) =>
        {
            var settingsUri = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
                ? "ms-settings:defaultapps?registeredAppUser=Nebula%20Lite"
                : "ms-settings:defaultapps";
            try
            {
                Process.Start(new ProcessStartInfo(settingsUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "No se pudo abrir la configuración de aplicaciones predeterminadas de Windows.\n\n" + ex.Message,
                    "Nébula Lite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        grid.Controls.Add(MakeChip("◎"), 0, 0);
        grid.Controls.Add(body, 1, 0);
        grid.Controls.Add(openSettings, 2, 0);
        card.Controls.Add(grid);
        AddControlCard(page, card);
        FitCardToText(card, description, 116, 58);
    }

    private void AddInfoCard(Panel page, string title, string description, string glyph)
    {
        var card = NewCard(96);
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = Color.Transparent, Padding = Padding.Empty, Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Color.Transparent, Padding = new Padding(4, 14, 14, 10), Margin = Padding.Empty
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var head = new Label
        {
            Text = title, Dock = DockStyle.Fill, ForeColor = _textColor,
            Font = new Font("Segoe UI Semibold", 9.8f), BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty
        };
        var sub = new Label
        {
            Text = description, Dock = DockStyle.Fill, ForeColor = _mutedColor,
            Font = new Font("Segoe UI", 8.3f), BackColor = Color.Transparent,
            AutoEllipsis = false, Margin = new Padding(0, 2, 0, 0)
        };
        body.Controls.Add(head, 0, 0);
        body.Controls.Add(sub, 0, 1);
        grid.Controls.Add(MakeChip(glyph), 0, 0);
        grid.Controls.Add(body, 1, 0);
        card.Controls.Add(grid);
        AddControlCard(page, card);
        FitCardToText(card, sub, 80, 58);
    }

    private void FitCardToText(Control card, Label description, int minimumHeight, int extraHeight)
    {
        void Fit()
        {
            if (card.IsDisposed || description.IsDisposed || card.Width < 100) return;
            var available = Math.Max(220, description.ClientSize.Width - 2);
            var measured = TextRenderer.MeasureText(description.Text, description.Font,
                new Size(available, 1200), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
            var desired = Math.Max(minimumHeight, measured.Height + extraHeight);
            desired = Math.Min(desired, 340);
            if (card.Height != desired) card.Height = desired;
        }
        card.SizeChanged += (_, _) => Fit();
        description.SizeChanged += (_, _) => Fit();
        Fit();
    }

    private Panel CreateThemeCard(ThemeSelectorControl selector)
    {
        var card = NewCard(132);
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = Color.Transparent, Padding = Padding.Empty, Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 370));
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Color.Transparent, Padding = new Padding(18, 17, 12, 14), Margin = Padding.Empty
        };
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = new Label { Text = "Tema de la interfaz", Dock = DockStyle.Fill, ForeColor = _textColor, Font = new Font("Segoe UI", 9.6f, FontStyle.Bold), BackColor = Color.Transparent, Margin = Padding.Empty };
        var sub = new Label { Text = "Elige un aspecto fijo o deja que Nébula siga el tema de Windows.", Dock = DockStyle.Fill, ForeColor = _mutedColor, Font = new Font("Segoe UI", 8.2f), BackColor = Color.Transparent, Margin = Padding.Empty };
        body.Controls.Add(title, 0, 0);
        body.Controls.Add(sub, 0, 1);
        var selectorHost = new Panel { Dock = DockStyle.Fill, BackColor = _cardBg, Padding = new Padding(4, 27, 18, 24), Margin = Padding.Empty };
        selector.Dock = DockStyle.Fill;
        selector.Margin = Padding.Empty;
        selectorHost.Controls.Add(selector);
        grid.Controls.Add(body, 0, 0);
        grid.Controls.Add(selectorHost, 1, 0);
        card.Controls.Add(grid);
        FitCardToText(card, sub, 126, 24);
        return card;
    }

    private Panel BuildAccentPaletteCard()
    {
        var card = NewCard(132);
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = Color.Transparent, Padding = Padding.Empty, Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 372));
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Color.Transparent, Padding = new Padding(18, 17, 8, 12), Margin = Padding.Empty
        };
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = new Label { Text = "Color de acento", Dock = DockStyle.Fill, ForeColor = _textColor, Font = new Font("Segoe UI", 9.6f, FontStyle.Bold), BackColor = Color.Transparent, Margin = Padding.Empty };
        var sub = new Label { Text = "Personaliza los indicadores, la selección y los controles activos.", Dock = DockStyle.Fill, ForeColor = _mutedColor, Font = new Font("Segoe UI", 8.15f), BackColor = Color.Transparent, Margin = Padding.Empty };
        body.Controls.Add(title, 0, 0);
        body.Controls.Add(sub, 0, 1);

        var presets = new[]
        {
            Color.FromArgb(155, 131, 255), Color.FromArgb(190, 125, 255), Color.FromArgb(238, 120, 190),
            Color.FromArgb(255, 125, 135), Color.FromArgb(75, 190, 215), Color.FromArgb(70, 190, 160),
            Color.FromArgb(120, 205, 130), Color.FromArgb(245, 185, 92)
        };
        var palette = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true, BackColor = Color.Transparent,
            Padding = new Padding(8, 46, 8, 8), Margin = Padding.Empty
        };
        var swatches = new List<ColorSwatchButton>();
        foreach (var color in presets)
        {
            var swatch = new ColorSwatchButton(color, color.ToArgb() == _accentColor.ToArgb())
            {
                Size = new Size(30, 30), Margin = new Padding(2, 3, 2, 3), Cursor = Cursors.Hand,
                AccessibleName = $"Color {ColorTranslator.ToHtml(color)}"
            };
            swatches.Add(swatch);
            swatch.Click += (_, _) =>
            {
                foreach (var item in swatches) item.SetSelected(ReferenceEquals(item, swatch));
                SetAccentColor(color);
            };
            palette.Controls.Add(swatch);
        }
        var custom = new PillButton
        {
            Text = "HEX…", Size = new Size(64, 30), Margin = new Padding(4, 3, 0, 3),
            Primary = false, Accent = _accentColor, BorderColor = _lineColor,
            BackColor = _raisedBg, ForeColor = _textColor,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold), Cursor = Cursors.Hand
        };
        _hexButton = custom;
        custom.Click += (_, _) =>
        {
            using var picker = new AccentPickerForm(_accentColor, _windowBg, _cardBg, _textColor, _mutedColor);
            if (picker.ShowDialog(this) == DialogResult.OK)
            {
                SetAccentColor(picker.SelectedColor);
                foreach (var item in swatches) item.SetSelected(item.SwatchColor.ToArgb() == _accentColor.ToArgb());
            }
        };
        palette.Controls.Add(custom);
        grid.Controls.Add(body, 0, 0);
        grid.Controls.Add(palette, 1, 0);
        card.Controls.Add(grid);
        FitCardToText(card, sub, 132, 24);
        return card;
    }

    private void SetAccentColor(Color color)
    {
        _accentColor = color;
        foreach (var nav in _navigation) nav.SetPalette(_sidebarBg, _textColor, _mutedColor, color);
        foreach (var toggle in new[] { _compact, _animations, _startupAnimation, _restore, _autoPictureInPicture, _keepTabsLoaded, _devTools, _autofill, _passwords, _sidebarPinned })
        {
            toggle.AccentColor = color;
            toggle.Invalidate();
        }
        _themeSelector?.SetAccentColor(color);
        _brandMark?.SetAccentColor(color);
        _header?.Invalidate();
        _search.SetAccent(color);
        _layout.SetAccent(color);
        _zoom.SetAccent(color);
        if (_hexButton is not null) { _hexButton.Accent = color; _hexButton.Invalidate(); }
        if (_saveButton is not null)
        {
            _saveButton.Accent = color;
            _saveButton.ForeColor = BestTextColor(color);
            _saveButton.Invalidate();
        }
        RecolorAccentControls(this, color);
        foreach (var page in _pages) page.Invalidate(true);
    }

    private void RecolorAccentControls(Control parent, Color accent)
    {
        foreach (Control control in parent.Controls)
        {
            if (control.Tag is string tag)
            {
                if (tag == "AccentForeground" || tag == "AccentGlyph") control.ForeColor = accent;
                if (tag == "AccentGlyph") control.BackColor = Blend(_cardBg, accent, 0.15f);
            }
            if (control.HasChildren) RecolorAccentControls(control, accent);
        }
    }

    private Panel NewCard(int height)
    {
        var card = new SettingsSurface(_cardBg, _lineColor, 15)
        {
            Width = 820,
            Height = height,
            Margin = new Padding(0, 0, 0, 14),
            Padding = Padding.Empty,
            BackColor = _cardBg
        };
        return card;
    }

    private static void AddControlCard(Panel page, Control card)
    {
        if (page.Tag is FlowLayoutPanel list) list.Controls.Add(card);
    }

    private void ResizeCards(FlowLayoutPanel list)
    {
        // Reserve scrollbar width even before it appears; this prevents card-width
        // oscillation when the vertical scrollbar toggles visibility near the threshold.
        var width = Math.Max(320, list.ClientSize.Width - list.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 8);
        foreach (Control card in list.Controls)
            if (card.Width != width) card.Width = width;
    }

    private Control CreateInputSurface(Control input)
    {
        StyleInput(input);
        if (input is ModernSelect || input is ModernStepper)
        {
            input.Dock = DockStyle.None;
            return input;
        }
        var surface = new SettingsSurface(_raisedBg, _lineColor, 10)
        {
            BackColor = _raisedBg,
            Padding = new Padding(12, 12, 12, 0),
            Margin = Padding.Empty
        };
        input.Dock = DockStyle.Fill;
        surface.Controls.Add(input);
        return surface;
    }

    private void StyleInput(Control control)
    {
        control.Font = new Font("Segoe UI", 9f);
        control.BackColor = _raisedBg;
        control.ForeColor = _textColor;
        control.Margin = Padding.Empty;
        if (control is ComboBox combo)
        {
            combo.FlatStyle = FlatStyle.Flat;
            combo.DrawMode = DrawMode.OwnerDrawFixed;
            combo.ItemHeight = 27;
            combo.DrawItem += (_, e) =>
            {
                if (e.Index < 0 && string.IsNullOrEmpty(combo.Text)) return;
                e.DrawBackground();
                var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                var fill = selected ? Blend(_raisedBg, _accentColor, _light ? 0.20f : 0.22f) : _raisedBg;
                using var brush = new SolidBrush(fill);
                e.Graphics.FillRectangle(brush, e.Bounds);
                var value = e.Index >= 0 ? combo.Items[e.Index]?.ToString() ?? string.Empty : combo.Text;
                TextRenderer.DrawText(e.Graphics, value, combo.Font, Rectangle.Inflate(e.Bounds, -9, 0),
                    selected ? _accentColor : _textColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                e.DrawFocusRectangle();
            };
        }
        else if (control is TextBox text)
        {
            text.BorderStyle = BorderStyle.None;
            text.Margin = Padding.Empty;
            text.Padding = new Padding(2, 5, 2, 3);
        }
        else if (control is NumericUpDown numeric)
        {
            numeric.BorderStyle = BorderStyle.None;
            numeric.TextAlign = HorizontalAlignment.Center;
            numeric.Padding = new Padding(4);
        }
        else if (control is ModernSelect selectControl)
            selectControl.SetPalette(_raisedBg, _lineColor, _textColor, _mutedColor, _accentColor);
        else if (control is ModernStepper stepper)
            stepper.SetPalette(_raisedBg, _lineColor, _textColor, _mutedColor, _accentColor);
    }

    private void ShowPage(int index)
    {
        if (index < 0 || index >= _pages.Count) return;
        _pageTransitionTimer.Stop();
        _transitionPage = null;
        for (var i = 0; i < _pages.Count; i++)
        {
            var selected = i == index;
            _pages[i].Visible = selected;
            if (!selected) _pages[i].Padding = new Padding(28, 22, 28, 18);
        }
        for (var i = 0; i < _navigation.Count; i++) _navigation[i].SetSelected(i == index);

        var page = _pages[index];
        page.BringToFront();
        if (_animations.Checked && IsHandleCreated)
        {
            _transitionPage = page;
            _pageTransitionStep = 0;
            page.Padding = new Padding(42, 22, 28, 18);
            try { _pageTransitionTimer.Start(); }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1158) { page.Padding = new Padding(28, 22, 28, 18); }
            catch (ObjectDisposedException) { }
        }
        else page.Padding = new Padding(28, 22, 28, 18);
    }

    private void SaveAndClose(object? sender, EventArgs e)
    {
        _settings.Theme = _theme.SelectedItem?.ToString() ?? "Oscuro";
        _settings.SearchEngine = _search.SelectedItem?.ToString() ?? "DuckDuckGo";
        _settings.HomePage = string.IsNullOrWhiteSpace(_home.Text) ? "nebula://inicio" : _home.Text.Trim();
        _settings.Zoom = (int)_zoom.Value;
        _settings.RestoreSession = _restore.Checked;
        _settings.ShowStartupAnimation = _startupAnimation.Checked;
        _settings.AutoPictureInPictureOnTabSwitch = _autoPictureInPicture.Checked;
        _settings.KeepTabsLoaded = _keepTabsLoaded.Checked;
        _settings.CompactMode = _compact.Checked;
        _settings.EnableAnimations = _animations.Checked;
        _settings.VerticalTabs = _layout.SelectedIndex == 0;
        _settings.SidebarPinned = _sidebarPinned.Checked;
        _settings.LayoutVersion = 3;
        _settings.EnableDevTools = _devTools.Checked;
        _settings.EnableAutofill = _autofill.Checked;
        _settings.SavePasswords = _passwords.Checked;
        _settings.CustomCss = _css.Text;
        _settings.Accent = ColorTranslator.ToHtml(_accentColor);
        Result = _settings;
        DialogResult = DialogResult.OK;
        Close();
    }

    private PillButton MakeActionButton(string text, int width, Color back, Color fore, bool primary)
    {
        return new PillButton
        {
            Text = text,
            Width = width,
            Height = 44,
            Primary = primary,
            Accent = _accentColor,
            BorderColor = _lineColor,
            BackColor = back,
            ForeColor = fore,
            Font = new Font("Segoe UI Semibold", 9.5f),
            Cursor = Cursors.Hand
        };
    }

    private Button MakeIconButton(string text, string name, Color back, Color fore, bool isClose = false)
    {
        var button = new Button
        {
            Text = text,
            Width = 36,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = back,
            ForeColor = fore,
            UseVisualStyleBackColor = false,
            Font = new Font("Segoe UI", 16f),
            Cursor = Cursors.Hand,
            AccessibleName = name
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = isClose ? Color.FromArgb(125, 52, 64) : _raisedBg;
        ApplyRoundedRegion(button, 11);
        return button;
    }

    private static Color BestTextColor(Color fill) => (fill.R * 0.299 + fill.G * 0.587 + fill.B * 0.114) > 155 ? Color.FromArgb(24, 20, 35) : Color.White;
    private static Color Blend(Color a, Color b, float amount) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));

    private void DragWindow(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero);
    }

    protected override void WndProc(ref Message m)
    {
        const int WmNcHitTest = 0x0084;
        if (m.Msg == WmNcHitTest && WindowState == FormWindowState.Normal)
        {
            var p = PointToClient(Cursor.Position);
            const int edge = 7;
            var left = p.X <= edge;
            var right = p.X >= ClientSize.Width - edge;
            var top = p.Y <= edge;
            var bottom = p.Y >= ClientSize.Height - edge;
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

    private static void ApplyRoundedRegion(Control control, int radius)
    {
        void Apply()
        {
            if (control.Width < 4 || control.Height < 4) return;
            using var path = RoundedPath(new Rectangle(0, 0, control.Width, control.Height), radius);
            var next = new Region(path);
            var previous = control.Region;
            control.Region = next;
            previous?.Dispose();
        }
        Apply();
        control.SizeChanged += (_, _) => Apply();
    }

    private static GraphicsPath RoundedPath(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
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

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}

internal sealed class SettingsNavButton : Control
{
    private readonly string _title;
    private readonly string _glyph;
    private readonly string _subtitle;
    private Color _surface;
    private Color _text;
    private Color _muted;
    private Color _accent;
    private bool _selected;
    private bool _hover;
    private bool _animationsEnabled;
    private float _hoverProgress;
    private float _selectionProgress;
    private readonly System.Windows.Forms.Timer _motionTimer = new() { Interval = 15 };

    public SettingsNavButton(string title, string glyph, string subtitle, Color surface, Color text, Color muted, Color accent, bool animationsEnabled = true)
    {
        _title = title; _glyph = glyph; _subtitle = subtitle;
        _surface = surface; _text = text; _muted = muted; _accent = accent;
        _animationsEnabled = animationsEnabled;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _motionTimer.Tick += (_, _) =>
        {
            var targetHover = _hover ? 1f : 0f;
            var targetSelection = _selected ? 1f : 0f;
            _hoverProgress = Approach(_hoverProgress, targetHover, 0.30f);
            _selectionProgress = Approach(_selectionProgress, targetSelection, 0.28f);
            Invalidate();
            if (Math.Abs(_hoverProgress - targetHover) < 0.015f && Math.Abs(_selectionProgress - targetSelection) < 0.015f)
            {
                _hoverProgress = targetHover;
                _selectionProgress = targetSelection;
                _motionTimer.Stop();
                Invalidate();
            }
        };
    }

    private static float Approach(float value, float target, float amount)
        => Math.Abs(target - value) < 0.02f ? target : value + (target - value) * amount;

    private void StartMotion()
    {
        if (IsDisposed) return;
        if (!_animationsEnabled)
        {
            _hoverProgress = _hover ? 1f : 0f;
            _selectionProgress = _selected ? 1f : 0f;
            Invalidate();
            return;
        }
        if (!_motionTimer.Enabled)
        {
            try { _motionTimer.Start(); }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1158)
            {
                _animationsEnabled = false;
                _hoverProgress = _hover ? 1f : 0f;
                _selectionProgress = _selected ? 1f : 0f;
                Invalidate();
            }
            catch (ObjectDisposedException) { }
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AnimationsEnabled
    {
        get => _animationsEnabled;
        set
        {
            _animationsEnabled = value;
            if (!value)
            {
                _motionTimer.Stop();
                _hoverProgress = _hover ? 1f : 0f;
                _selectionProgress = _selected ? 1f : 0f;
            }
            Invalidate();
        }
    }

    public void SetPalette(Color surface, Color text, Color muted, Color accent)
    { _surface = surface; _text = text; _muted = muted; _accent = accent; Invalidate(); }
    public void SetSelected(bool selected) { _selected = selected; StartMotion(); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(1, 1, Width - 3, Height - 3);
        var hoverMix = _hoverProgress * 0.12f;
        var selectedMix = _selectionProgress * 0.22f;
        var fill = BlendMotion(_surface, _accent, selectedMix);
        fill = BlendMotion(fill, _text, hoverMix * (1f - _selectionProgress));
        using (var path = SettingsFormPath(bounds, 12))
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
        if (_selectionProgress > 0.015f)
        {
            var markerHeight = Math.Max(4, (int)((Height - 24) * _selectionProgress));
            using var accentBrush = new SolidBrush(Color.FromArgb((int)(255 * _selectionProgress), _accent));
            using var accentPath = SettingsFormPath(new Rectangle(2, (Height - markerHeight) / 2, 3, markerHeight), 2);
            g.FillPath(accentBrush, accentPath);
        }
        var iconBox = new Rectangle(15, (Height - 28) / 2, 28, 28);
        using (var iconBrush = new SolidBrush(_selected ? Color.FromArgb(44, _accent) : Color.FromArgb(18, _text)))
        using (var iconPath = SettingsFormPath(iconBox, 9)) g.FillPath(iconBrush, iconPath);
        using var glyphFont = new Font("Segoe UI Symbol", 10f, FontStyle.Bold);
        using var titleFont = new Font("Segoe UI", 9.1f, _selected ? FontStyle.Bold : FontStyle.Regular);
        using var subtitleFont = new Font("Segoe UI", 7.2f);
        TextRenderer.DrawText(g, _glyph, glyphFont, iconBox, _selected ? _accent : _muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var titleRect = new Rectangle(53, 10, Width - 66, 22);
        TextRenderer.DrawText(g, _title, titleFont, titleRect,
            _selected ? _text : _muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _subtitle, subtitleFont, new Rectangle(53, 31, Width - 66, 16), _muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; StartMotion(); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; StartMotion(); Invalidate(); }
    protected override void Dispose(bool disposing) { if (disposing) _motionTimer.Dispose(); base.Dispose(disposing); }

    private static Color BlendMotion(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    private static GraphicsPath SettingsFormPath(Rectangle r, int radius)
    {
        var path = new GraphicsPath(); var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path;
    }
}

internal sealed class ThemeSelectorControl : Control
{
    private static readonly string[] Themes = { "Oscuro", "Claro", "Sistema" };
    private static readonly string[] Glyphs = { "◐", "☼", "▣" };
    private string _selectedTheme;
    private Color _accent;
    private readonly Color _card;
    private readonly Color _raised;
    private readonly Color _text;
    private readonly Color _muted;

    public event EventHandler? SelectedThemeChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            var normalized = Themes.Contains(value) ? value : "Oscuro";
            if (_selectedTheme == normalized) return;
            _selectedTheme = normalized;
            Invalidate();
            SelectedThemeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ThemeSelectorControl(string selected, Color accent, Color card, Color raised, Color text, Color muted)
    {
        _selectedTheme = Themes.Contains(selected) ? selected : "Oscuro";
        _accent = Color.FromArgb(255, accent.R, accent.G, accent.B);
        _card = Color.FromArgb(255, card.R, card.G, card.B);
        _raised = Color.FromArgb(255, raised.R, raised.G, raised.B);
        _text = Color.FromArgb(255, text.R, text.G, text.B);
        _muted = Color.FromArgb(255, muted.R, muted.G, muted.B);
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        TabStop = true;
        // Keep a fully opaque BackColor. The previous transparent assignment could
        // throw during form construction and make the settings window disappear.
        SetStyle(ControlStyles.SupportsTransparentBackColor, false);
        BackColor = Color.FromArgb(255, card.R, card.G, card.B);
        AccessibleRole = AccessibleRole.RadioButton;
        AccessibleName = "Tema de la interfaz";
        AccessibleDescription = "Selecciona el tema oscuro, claro o del sistema.";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var gap = 5;
        var segmentWidth = Math.Max(80, (Width - 8 - gap * 2) / 3);
        var group = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
        using (var groupPath = CreateRoundedPath(group, 13))
        using (var groupFill = new SolidBrush(_card))
        using (var groupBorder = new Pen(Color.FromArgb(35, _text), 1f))
        {
            g.FillPath(groupFill, groupPath);
            g.DrawPath(groupBorder, groupPath);
        }
        for (var i = 0; i < Themes.Length; i++)
        {
            var rect = new Rectangle(4 + i * (segmentWidth + gap), 4, segmentWidth, Math.Max(40, Height - 8));
            var selected = Themes[i] == _selectedTheme;
            using var path = CreateRoundedPath(rect, 10);
            using var fill = new SolidBrush(selected ? Color.FromArgb(48, _accent) : _raised);
            using var border = new Pen(selected ? Color.FromArgb(145, _accent) : Color.FromArgb(24, _text), 1f);
            g.FillPath(fill, path);
            g.DrawPath(border, path);
            var dot = new Rectangle(rect.Left + 12, rect.Top + (rect.Height - 18) / 2, 18, 18);
            DrawThemeDot(g, dot, i, selected);
            var textRect = new Rectangle(rect.Left + 38, rect.Top + 4, rect.Width - 42, rect.Height - 8);
            TextRenderer.DrawText(g, Themes[i], Font, textRect, selected ? _text : _muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
        if (Focused)
        {
            using var focusPen = new Pen(Color.FromArgb(190, _accent), 1.5f);
            using var focusPath = CreateRoundedPath(new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3)), 13);
            g.DrawPath(focusPen, focusPath);
        }
    }

    private void DrawThemeDot(Graphics g, Rectangle dot, int index, bool selected)
    {
        var dark = Color.FromArgb(24, 25, 38);
        var light = Color.FromArgb(250, 250, 253);
        if (index == 0) { using var b = new SolidBrush(dark); g.FillEllipse(b, dot); }
        else if (index == 1) { using var b = new SolidBrush(light); g.FillEllipse(b, dot); }
        else
        {
            using var l = new SolidBrush(light);
            using var d = new SolidBrush(dark);
            g.FillPie(l, dot, 90, 180);
            g.FillPie(d, dot, 270, 180);
        }
        using var ring = new Pen(selected ? _accent : Color.FromArgb(110, _muted), selected ? 2f : 1f);
        g.DrawEllipse(ring, dot);
    }

    public void SetAccentColor(Color color)
    {
        _accent = color;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        var gap = 5;
        var segmentWidth = Math.Max(80, (Width - 8 - gap * 2) / 3);
        var index = Math.Clamp((e.X - 4) / Math.Max(1, segmentWidth + gap), 0, 2);
        SelectedTheme = Themes[index];
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var index = Array.IndexOf(Themes, _selectedTheme);
        if (e.KeyCode is Keys.Left or Keys.Right)
        {
            index = Math.Clamp(index + (e.KeyCode == Keys.Right ? 1 : -1), 0, 2);
            SelectedTheme = Themes[index];
            e.Handled = true;
        }
    }

    private static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class ModernToggle : CheckBox
{
    private float _position;
    private bool _positionInitialized;
    private bool _animationsEnabled = true;
    private readonly System.Windows.Forms.Timer _motionTimer = new() { Interval = 15 };
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AnimationsEnabled
    {
        get => _animationsEnabled;
        set
        {
            _animationsEnabled = value;
            if (!value)
            {
                _motionTimer.Stop();
                _position = Checked ? 1f : 0f;
                _positionInitialized = true;
            }
            Invalidate();
        }
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color AccentColor { get; set; } = Color.FromArgb(155, 131, 255);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color OffColor { get; set; } = Color.FromArgb(67, 68, 86);

    public ModernToggle()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = false; Text = string.Empty; Cursor = Cursors.Hand; BackColor = Color.Transparent; TabStop = true;
        _motionTimer.Tick += (_, _) =>
        {
            var target = Checked ? 1f : 0f;
            _position += (target - _position) * 0.34f;
            if (Math.Abs(target - _position) < 0.015f) { _position = target; _motionTimer.Stop(); }
            Invalidate();
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(UiUtil.EffectiveBack(this));
        var track = new Rectangle(3, 4, Math.Max(42, Width - 7), Math.Max(22, Height - 8));
        var radius = track.Height / 2;
        using var path = new GraphicsPath();
        path.AddArc(track.Left, track.Top, radius * 2, radius * 2, 90, 180);
        path.AddArc(track.Right - radius * 2, track.Top, radius * 2, radius * 2, 270, 180);
        path.CloseFigure();
        if (!_positionInitialized) { _position = Checked ? 1f : 0f; _positionInitialized = true; }
        using var fill = new SolidBrush(BlendToggle(OffColor, AccentColor, _position));
        g.FillPath(fill, path);
        var knob = track.Height - 6;
        var x = (int)Math.Round(track.Left + 3 + (track.Right - knob - 3 - (track.Left + 3)) * _position);
        using (var shadow = new SolidBrush(Color.FromArgb(35, 0, 0, 0))) g.FillEllipse(shadow, x + 1, track.Top + 4, knob, knob);
        using var knobBrush = new SolidBrush(Color.White);
        g.FillEllipse(knobBrush, x, track.Top + 3, knob, knob);
        if (Focused)
        {
            using var focus = new Pen(Color.FromArgb(155, AccentColor), 1f);
            g.DrawPath(focus, path);
        }
    }
    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        if (!_positionInitialized) { _position = Checked ? 1f : 0f; _positionInitialized = true; }
        if (_animationsEnabled)
        {
            if (!_motionTimer.Enabled)
            {
                try { _motionTimer.Start(); }
                catch (Win32Exception ex) when (ex.NativeErrorCode == 1158)
                {
                    _animationsEnabled = false;
                    _position = Checked ? 1f : 0f;
                }
                catch (ObjectDisposedException) { }
            }
        }
        else _position = Checked ? 1f : 0f;
        Invalidate();
    }
    protected override void Dispose(bool disposing) { if (disposing) _motionTimer.Dispose(); base.Dispose(disposing); }
    private static Color BlendToggle(Color a, Color b, float t)
        => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
}

internal sealed class SettingsSurface : Panel
{
    private readonly Color _fill;
    private readonly Color _border;
    private readonly int _radius;
    public SettingsSurface(Color fill, Color border, int radius)
    {
        _fill = fill; _border = border; _radius = radius;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = fill;
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(UiUtil.EffectiveBack(this));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width < 4 || rect.Height < 4) return;
        using var path = RoundedPath(rect, _radius);
        var top = Color.FromArgb(Math.Min(255, _fill.R + 7), Math.Min(255, _fill.G + 7), Math.Min(255, _fill.B + 9));
        using var brush = new LinearGradientBrush(rect, top, _fill, 90f);
        using var pen = new Pen(_border, 1f);
        e.Graphics.FillPath(brush, path);
        e.Graphics.DrawPath(pen, path);
    }
    protected override void OnPaint(PaintEventArgs e) => base.OnPaint(e);
    private static GraphicsPath RoundedPath(Rectangle r, int radius)
    {
        var p = new GraphicsPath(); var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
}

internal sealed class BrandMark : Control
{
    private Color _accent;
    public BrandMark(Color accent) { _accent = accent; DoubleBuffered = true; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
    public void SetAccentColor(Color accent) { _accent = accent; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        using var path = new GraphicsPath();
        const int d = 13;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90); path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90); path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90); path.CloseFigure();
        using var brush = new SolidBrush(Color.FromArgb(42, _accent));
        using var pen = new Pen(Color.FromArgb(95, _accent));
        e.Graphics.FillPath(brush, path); e.Graphics.DrawPath(pen, path);
        using var font = new Font("Segoe UI Symbol", 16f, FontStyle.Bold);
        TextRenderer.DrawText(e.Graphics, "✦", font, rect, _accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

internal sealed class AccentPickerForm : Form
{
    private readonly TextBox _hex = new();
    private readonly Panel _preview = new();
    private readonly Color _background;
    private readonly Color _card;
    private readonly Color _text;
    private readonly Color _muted;
    private Color _selected;
    private readonly List<ColorSwatchButton> _swatches = new();

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color SelectedColor => _selected;

    private static readonly Color[] Presets =
    {
        Color.FromArgb(155, 131, 255), Color.FromArgb(125, 97, 230), Color.FromArgb(190, 125, 255), Color.FromArgb(238, 120, 190),
        Color.FromArgb(255, 105, 130), Color.FromArgb(255, 145, 105), Color.FromArgb(245, 185, 92), Color.FromArgb(220, 205, 105),
        Color.FromArgb(120, 205, 130), Color.FromArgb(70, 190, 160), Color.FromArgb(75, 190, 215), Color.FromArgb(90, 155, 245),
        Color.FromArgb(90, 120, 230), Color.FromArgb(115, 105, 200), Color.FromArgb(165, 165, 185), Color.FromArgb(235, 235, 245)
    };

    public AccentPickerForm(Color initial, Color background, Color card, Color text, Color muted)
    {
        _selected = initial; _background = background; _card = card; _text = text; _muted = muted;
        Text = "Color de acento";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        ClientSize = new Size(520, 570);
        MinimumSize = new Size(460, 520);
        BackColor = _background;
        KeyPreview = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            BackColor = _background, Padding = new Padding(1), Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        Controls.Add(root);

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = _background, Padding = new Padding(24, 0, 18, 0), Margin = Padding.Empty
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46));
        header.MouseDown += DragWindow;
        var heading = new Label { Text = "Color de acento", Dock = DockStyle.Fill, ForeColor = _text, Font = new Font("Segoe UI", 12f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent, Margin = Padding.Empty };
        var close = MakeButton("×", 38, 38, _card, _muted);
        close.Dock = DockStyle.Fill;
        close.Margin = new Padding(4, 12, 0, 12);
        close.Font = new Font("Segoe UI", 16f);
        close.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        header.Controls.Add(heading, 0, 0);
        header.Controls.Add(close, 1, 0);
        root.Controls.Add(header, 0, 0);

        var body = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, BackColor = _background, Padding = new Padding(22, 12, 22, 18),
            Margin = Padding.Empty
        };
        root.Controls.Add(body, 0, 1);

        var previewCard = new SettingsSurface(_card, Color.FromArgb(55, 130, 125, 160), 14)
        {
            Width = 450, Height = 82, Margin = new Padding(0, 0, 0, 16), Padding = new Padding(16, 10, 16, 10), BackColor = _card
        };
        var previewLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Color.Transparent, Padding = Padding.Empty, Margin = Padding.Empty
        };
        previewLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        previewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        previewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var previewLabel = new Label { Text = "VISTA PREVIA", Dock = DockStyle.Fill, ForeColor = _muted, Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), BackColor = Color.Transparent, Margin = Padding.Empty };
        _preview.Dock = DockStyle.Fill;
        _preview.BackColor = _selected;
        ApplyRoundedRegion(_preview, 10);
        previewLayout.Controls.Add(previewLabel, 0, 0);
        previewLayout.Controls.Add(_preview, 0, 1);
        previewCard.Controls.Add(previewLayout);
        body.Controls.Add(previewCard);

        var presetTitle = new Label { Text = "PALETAS", Width = 440, Height = 22, Margin = new Padding(0, 0, 0, 6), ForeColor = _muted, Font = new Font("Segoe UI", 7.7f, FontStyle.Bold), BackColor = Color.Transparent };
        body.Controls.Add(presetTitle);
        var swatches = new FlowLayoutPanel
        {
            Width = 450, Height = 142, FlowDirection = FlowDirection.LeftToRight, WrapContents = true,
            BackColor = Color.Transparent, Padding = new Padding(0), Margin = new Padding(0, 0, 0, 12)
        };
        ColorSwatchButton? current = null;
        foreach (var color in Presets)
        {
            var swatch = new ColorSwatchButton(color, _selected.ToArgb() == color.ToArgb())
            {
                Size = new Size(38, 38), Margin = new Padding(4, 4, 8, 4), Cursor = Cursors.Hand,
                AccessibleName = $"Color {ColorTranslator.ToHtml(color)}"
            };
            if (_selected.ToArgb() == color.ToArgb()) current = swatch;
            _swatches.Add(swatch);
            swatch.Click += (_, _) =>
            {
                current?.SetSelected(false);
                current = swatch;
                swatch.SetSelected(true);
                SetColor(color);
            };
            swatches.Controls.Add(swatch);
        }
        body.Controls.Add(swatches);

        var hexTitle = new Label { Text = "CÓDIGO HEX", Width = 440, Height = 20, Margin = new Padding(0, 0, 0, 6), ForeColor = _muted, Font = new Font("Segoe UI", 7.7f, FontStyle.Bold), BackColor = Color.Transparent };
        body.Controls.Add(hexTitle);
        var hexRow = new TableLayoutPanel
        {
            Width = 450, Height = 44, ColumnCount = 2, RowCount = 1,
            BackColor = Color.Transparent, Margin = Padding.Empty, Padding = Padding.Empty
        };
        hexRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 176));
        hexRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var inputSurface = new SettingsSurface(_card, Color.FromArgb(55, 130, 125, 160), 10)
        {
            Dock = DockStyle.Fill, Padding = new Padding(10, 7, 10, 6), BackColor = _card, Margin = new Padding(0, 0, 12, 0)
        };
        _hex.Text = ColorTranslator.ToHtml(initial).ToUpperInvariant();
        _hex.Dock = DockStyle.Fill; _hex.BackColor = _card; _hex.ForeColor = _text; _hex.BorderStyle = BorderStyle.None; _hex.Font = new Font("Cascadia Code", 10f);
        _hex.TextChanged += (_, _) =>
        {
            try { _selected = ColorTranslator.FromHtml(_hex.Text.Trim()); _preview.BackColor = _selected; }
            catch { }
        };
        inputSurface.Controls.Add(_hex);
        var hint = new Label { Text = "Introduce un valor HEX como #9B83FF", Dock = DockStyle.Fill, ForeColor = _muted, Font = new Font("Segoe UI", 8.2f), TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent, Margin = Padding.Empty };
        hexRow.Controls.Add(inputSurface, 0, 0);
        hexRow.Controls.Add(hint, 1, 0);
        body.Controls.Add(hexRow);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = _background, Padding = new Padding(22, 10, 22, 10), Margin = Padding.Empty
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 258));
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(45, 130, 125, 160));
            e.Graphics.DrawLine(pen, 0, 0, footer.ClientSize.Width, 0);
        };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty, Padding = Padding.Empty };
        var cancel = MakeButton("Cancelar", 102, 42, _card, _text);
        cancel.Margin = new Padding(0, 2, 0, 2);
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var apply = MakeButton("Aplicar color", 138, 42, initial, BestTextColor(initial));
        apply.Margin = new Padding(0, 2, 10, 2);
        apply.Click += (_, _) =>
        {
            try { _selected = ColorTranslator.FromHtml(_hex.Text.Trim()); DialogResult = DialogResult.OK; Close(); }
            catch { _hex.Focus(); }
        };
        actions.Controls.Add(cancel);
        actions.Controls.Add(apply);
        footer.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty }, 0, 0);
        footer.Controls.Add(actions, 1, 0);
        root.Controls.Add(footer, 0, 2);

        Resize += (_, _) =>
        {
            var width = Math.Max(360, ClientSize.Width - 70);
            previewCard.Width = width;
            presetTitle.Width = width;
            swatches.Width = width;
            hexTitle.Width = width;
            hexRow.Width = width;
            hint.Width = Math.Max(120, width - 190);
        };
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); }
        };
        ApplyRoundedRegion(this, 16);
    }

    private void SetColor(Color color)
    {
        _selected = color;
        _preview.BackColor = color;
        _hex.Text = ColorTranslator.ToHtml(color).ToUpperInvariant();
    }

    private static Color BestTextColor(Color fill) => (fill.R * 0.299 + fill.G * 0.587 + fill.B * 0.114) > 155 ? Color.FromArgb(24, 20, 35) : Color.White;

    private static Button MakeButton(string label, int width, int height, Color back, Color fore)
    {
        var button = new Button { Text = label, Width = width, Height = height, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, UseVisualStyleBackColor = false, Cursor = Cursors.Hand, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.08f);
        ApplyRoundedRegion(button, 11);
        return button;
    }

    private void DragWindow(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero);
    }

    private static void ApplyRoundedRegion(Control control, int radius)
    {
        void Apply()
        {
            if (control.Width < 4 || control.Height < 4) return;
            using var path = new GraphicsPath();
            var rect = new Rectangle(0, 0, control.Width, control.Height);
            var d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            var previous = control.Region;
            control.Region = new Region(path);
            previous?.Dispose();
        }
        Apply();
        control.SizeChanged += (_, _) => Apply();
    }

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}

internal sealed class ColorSwatchButton : Button
{
    private readonly Color _swatch;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color SwatchColor => _swatch;
    private bool _selected;
    private bool _hover;
    public ColorSwatchButton(Color color, bool selected)
    {
        _swatch = color; _selected = selected; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; TabStop = false;
        BackColor = SystemColors.Control; UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    public void SetSelected(bool selected) { _selected = selected; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(UiUtil.EffectiveBack(this));
        var rect = new Rectangle(2, 2, Width - 5, Height - 5);
        using var path = new GraphicsPath(); path.AddEllipse(rect);
        using var fill = new SolidBrush(_swatch); g.FillPath(fill, path);
        using var border = new Pen(_selected ? Color.White : Color.FromArgb(_hover ? 170 : 75, Color.White), _selected ? 2.2f : 1f); g.DrawPath(border, path);
        if (_selected)
        {
            using var checkFont = new Font("Segoe UI", 10f, FontStyle.Bold);
            TextRenderer.DrawText(g, "✓", checkFont, rect, BestTextColor(_swatch), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    private static Color BestTextColor(Color fill) => (fill.R * 0.299 + fill.G * 0.587 + fill.B * 0.114) > 155 ? Color.FromArgb(24, 20, 35) : Color.White;
}

internal sealed class PillButton : Button
{
    private bool _hover;
    private bool _down;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Primary { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = Color.FromArgb(155, 131, 255);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get; set; } = Color.FromArgb(60, 60, 80);

    public PillButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs mevent) { base.OnMouseDown(mevent); _down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs mevent) { base.OnMouseUp(mevent); _down = false; Invalidate(); }

    private Color EffectiveParentColor()
    {
        for (Control? c = Parent; c is not null; c = c.Parent)
            if (c.BackColor.A == 255) return c.BackColor;
        return Color.Black;
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(EffectiveParentColor());
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width < 8 || rect.Height < 8) return;
        var d = Math.Min(24, Math.Min(rect.Width, rect.Height));
        using var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        if (Primary)
        {
            var from = _down ? ControlPaint.Dark(Accent, 0.05f) : ControlPaint.Light(Accent, _hover ? 0.28f : 0.14f);
            var to = _down ? ControlPaint.Dark(Accent, 0.18f) : ControlPaint.Dark(Accent, _hover ? 0.02f : 0.10f);
            using var brush = new LinearGradientBrush(rect, from, to, 90f);
            g.FillPath(brush, path);
        }
        else
        {
            var fill = _hover ? Color.FromArgb(
                Math.Clamp(BackColor.R + (Accent.R - BackColor.R) / 9, 0, 255),
                Math.Clamp(BackColor.G + (Accent.G - BackColor.G) / 9, 0, 255),
                Math.Clamp(BackColor.B + (Accent.B - BackColor.B) / 9, 0, 255)) : BackColor;
            using var brush = new SolidBrush(fill);
            using var pen = new Pen(_hover ? Color.FromArgb(150, Accent) : BorderColor, 1f);
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Text, Font, rect, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

internal static class UiUtil
{
    public static Color EffectiveBack(Control control)
    {
        for (Control? c = control.Parent; c is not null; c = c.Parent)
            if (c.BackColor.A == 255) return c.BackColor;
        return SystemColors.Control;
    }

    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Max(2, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>Custom dropdown: a rounded field with a chevron that opens a styled popup list.</summary>
internal sealed class ModernSelect : Control
{
    private readonly List<string> _items = new();
    private int _selectedIndex = -1;
    private bool _hover;
    private bool _open;
    private long _closedAt;
    private Color _fill = Color.FromArgb(34, 35, 49);
    private Color _border = Color.FromArgb(49, 49, 66);
    private Color _text = Color.White;
    private Color _muted = Color.Gray;
    private Color _accent = Color.FromArgb(155, 131, 255);

    public event EventHandler? SelectedIndexChanged;

    public ModernSelect()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 42;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            var next = _items.Count == 0 ? -1 : Math.Clamp(value, -1, _items.Count - 1);
            if (next == _selectedIndex) return;
            _selectedIndex = next;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? SelectedItem
    {
        get => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;
        set
        {
            var index = value is null ? -1 : _items.IndexOf(value);
            SelectedIndex = index >= 0 ? index : (_items.Count > 0 ? 0 : -1);
        }
    }

    public void SetItems(params string[] items)
    {
        _items.Clear();
        _items.AddRange(items);
        _selectedIndex = _items.Count > 0 ? 0 : -1;
        Invalidate();
    }

    public void SetPalette(Color fill, Color border, Color text, Color muted, Color accent)
    {
        _fill = fill; _border = border; _text = text; _muted = muted; _accent = accent;
        Invalidate();
    }

    public void SetAccent(Color accent) { _accent = accent; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(UiUtil.EffectiveBack(this));
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width < 24 || rect.Height < 24) return;
        using var path = UiUtil.Rounded(rect, 10);
        var fill = _hover || _open ? UiUtil.Mix(_fill, _accent, 0.07f) : _fill;
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
        var borderColor = _open || Focused ? _accent : (_hover ? Color.FromArgb(150, _accent) : _border);
        using (var pen = new Pen(borderColor, 1f)) g.DrawPath(pen, path);
        var textRect = new Rectangle(14, 0, Width - 14 - 38, Height);
        TextRenderer.DrawText(g, SelectedItem ?? string.Empty, Font, textRect, _text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        var cx = Width - 22;
        var cy = Height / 2;
        var dir = _open ? -1 : 1;
        using var chevron = new Pen(_hover || _open ? _accent : _muted, 1.8f)
        { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(chevron, new[] { new Point(cx - 4, cy - 2 * dir), new Point(cx, cy + 2 * dir), new Point(cx + 4, cy - 2 * dir) });
    }

    private void OpenPopup()
    {
        if (_items.Count == 0 || _open || IsDisposed) return;
        if (Environment.TickCount64 - _closedAt < 250) return;
        var owner = FindForm();
        var popup = new SelectPopup(_items.ToArray(), _selectedIndex, Width, _fill, _border, _text, _muted, _accent, Font,
            index => SelectedIndex = index);
        var location = PointToScreen(new Point(0, Height + 6));
        var work = Screen.FromControl(this).WorkingArea;
        if (location.Y + popup.Height > work.Bottom) location = PointToScreen(new Point(0, -popup.Height - 6));
        popup.Location = location;
        _open = true;
        Invalidate();
        popup.FormClosed += (_, _) =>
        {
            _open = false;
            _closedAt = Environment.TickCount64;
            if (!IsDisposed) Invalidate();
        };
        if (owner is not null) popup.Show(owner); else popup.Show();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        OpenPopup();
    }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space or Keys.F4) { OpenPopup(); e.Handled = true; }
        else if (e.KeyCode == Keys.Down) { SelectedIndex = _selectedIndex + 1; e.Handled = true; }
        else if (e.KeyCode == Keys.Up) { SelectedIndex = _selectedIndex - 1; e.Handled = true; }
    }
}

internal sealed class SelectPopup : Form
{
    private readonly string[] _items;
    private readonly int _selected;
    private readonly Color _bg;
    private readonly Color _border;
    private readonly Color _text;
    private readonly Color _accent;
    private readonly Action<int> _pick;
    private readonly int _itemHeight;
    private readonly int _pad;
    private int _hot;

    public SelectPopup(string[] items, int selected, int width, Color fill, Color border, Color text, Color muted, Color accent, Font font, Action<int> pick)
    {
        _items = items; _selected = selected; _hot = selected;
        _border = border; _text = text; _accent = accent; _pick = pick;
        _bg = UiUtil.Mix(fill, text, 0.035f);
        var scale = DeviceDpi / 96f;
        _itemHeight = (int)Math.Round(36 * scale);
        _pad = (int)Math.Round(6 * scale);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        DoubleBuffered = true;
        BackColor = _bg;
        Font = font;
        ClientSize = new Size(width, items.Length * _itemHeight + _pad * 2);
        using (var path = UiUtil.Rounded(new Rectangle(0, 0, Width, Height), 12))
            Region = new Region(path);
        Deactivate += (_, _) => Close();
    }

    private int IndexAt(Point p)
    {
        if (p.Y < _pad) return -1;
        var index = (p.Y - _pad) / _itemHeight;
        return index >= 0 && index < _items.Length ? index : -1;
    }

    private void Commit(int index)
    {
        _pick(index);
        Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(_bg);
        using (var frame = new Pen(Color.FromArgb(210, _border), 1f))
        using (var framePath = UiUtil.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), 12))
            g.DrawPath(frame, framePath);
        for (var i = 0; i < _items.Length; i++)
        {
            var row = new Rectangle(_pad, _pad + i * _itemHeight, Width - _pad * 2, _itemHeight - 2);
            var isSelected = i == _selected;
            if (isSelected || i == _hot)
            {
                using var rowPath = UiUtil.Rounded(row, 8);
                using var rowFill = new SolidBrush(UiUtil.Mix(_bg, _accent, isSelected ? 0.20f : 0.10f));
                g.FillPath(rowFill, rowPath);
            }
            var textRect = new Rectangle(row.Left + 12, row.Top, row.Width - 44, row.Height);
            TextRenderer.DrawText(g, _items[i], Font, textRect, isSelected ? _accent : _text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (isSelected)
            {
                var cx = row.Right - 20;
                var cy = row.Top + row.Height / 2;
                using var check = new Pen(_accent, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(check, new[] { new Point(cx - 5, cy), new Point(cx - 1, cy + 4), new Point(cx + 6, cy - 4) });
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var index = IndexAt(e.Location);
        if (index != _hot) { _hot = index; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = -1;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var index = IndexAt(e.Location);
        if (e.Button == MouseButtons.Left && index >= 0) Commit(index);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
        else if (e.KeyCode == Keys.Down) { _hot = Math.Min(_items.Length - 1, _hot + 1); Invalidate(); e.Handled = true; }
        else if (e.KeyCode == Keys.Up) { _hot = Math.Max(0, _hot - 1); Invalidate(); e.Handled = true; }
        else if (e.KeyCode == Keys.Enter && _hot >= 0) { Commit(_hot); e.Handled = true; }
    }
}

/// <summary>Custom numeric stepper with − / + buttons (replaces the stock NumericUpDown spinner).</summary>
internal sealed class ModernStepper : Control
{
    private int _value = 100;
    private int _minimum;
    private int _maximum = 1000;
    private int _increment = 1;
    private int _hotButton;
    private int _pressed;
    private readonly System.Windows.Forms.Timer _repeat = new() { Interval = 380 };
    private Color _fill = Color.FromArgb(34, 35, 49);
    private Color _border = Color.FromArgb(49, 49, 66);
    private Color _text = Color.White;
    private Color _muted = Color.Gray;
    private Color _accent = Color.FromArgb(155, 131, 255);

    public event EventHandler? ValueChanged;

    public ModernStepper()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 42;
        _repeat.Tick += (_, _) =>
        {
            _repeat.Interval = 60;
            Step(_pressed == 1 ? -1 : 1);
        };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum { get => _minimum; set { _minimum = value; Value = _value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum { get => _maximum; set { _maximum = value; Value = _value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Increment { get => _increment; set => _increment = Math.Max(1, value); }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            var next = Math.Max(_minimum, Math.Min(_maximum, value));
            if (next == _value) return;
            _value = next;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetPalette(Color fill, Color border, Color text, Color muted, Color accent)
    {
        _fill = fill; _border = border; _text = text; _muted = muted; _accent = accent;
        Invalidate();
    }

    public void SetAccent(Color accent) { _accent = accent; Invalidate(); }

    private void Step(int direction) => Value = _value + direction * _increment;

    private Rectangle MinusRect => new(5, 5, Math.Max(10, Height - 10), Math.Max(10, Height - 10));
    private Rectangle PlusRect => new(Width - 5 - Math.Max(10, Height - 10), 5, Math.Max(10, Height - 10), Math.Max(10, Height - 10));

    private int HitButton(Point p) => MinusRect.Contains(p) ? 1 : PlusRect.Contains(p) ? 2 : 0;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(UiUtil.EffectiveBack(this));
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width < 80 || rect.Height < 24) return;
        using (var path = UiUtil.Rounded(rect, 10))
        {
            using var brush = new SolidBrush(_fill);
            using var pen = new Pen(Focused ? _accent : _border, 1f);
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }
        DrawButton(g, MinusRect, 1, false);
        DrawButton(g, PlusRect, 2, true);
        using var valueFont = new Font("Segoe UI Semibold", 10.5f);
        var middle = new Rectangle(MinusRect.Right, 0, PlusRect.Left - MinusRect.Right, Height);
        TextRenderer.DrawText(g, _value + "%", valueFont, middle, _text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private void DrawButton(Graphics g, Rectangle bounds, int id, bool plus)
    {
        var enabled = plus ? _value < _maximum : _value > _minimum;
        var hot = enabled && _hotButton == id;
        var fillColor = hot ? UiUtil.Mix(_fill, _accent, _pressed == id ? 0.40f : 0.24f) : UiUtil.Mix(_fill, _text, 0.07f);
        using (var path = UiUtil.Rounded(bounds, 8))
        using (var brush = new SolidBrush(fillColor))
            g.FillPath(brush, path);
        using var symbol = new Pen(!enabled ? Color.FromArgb(90, _muted) : (hot ? _accent : _text), 1.8f)
        { StartCap = LineCap.Round, EndCap = LineCap.Round };
        var cx = bounds.Left + bounds.Width / 2;
        var cy = bounds.Top + bounds.Height / 2;
        g.DrawLine(symbol, cx - 5, cy, cx + 5, cy);
        if (plus) g.DrawLine(symbol, cx, cy - 5, cx, cy + 5);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = HitButton(e.Location);
        if (hit != _hotButton) { _hotButton = hit; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hotButton = 0; _pressed = 0; _repeat.Stop();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        _pressed = HitButton(e.Location);
        if (_pressed == 0) return;
        Step(_pressed == 1 ? -1 : 1);
        _repeat.Interval = 380;
        try { _repeat.Start(); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1158) { /* Single-step still works without key-repeat animation. */ }
        catch (ObjectDisposedException) { }
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _pressed = 0; _repeat.Stop();
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Step(e.Delta > 0 ? 1 : -1);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down or Keys.Left or Keys.Right || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Up or Keys.Right) { Step(1); e.Handled = true; }
        else if (e.KeyCode is Keys.Down or Keys.Left) { Step(-1); e.Handled = true; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _repeat.Dispose();
        base.Dispose(disposing);
    }
}
