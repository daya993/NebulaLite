using System.Diagnostics;
using System.Drawing.Drawing2D;
using Microsoft.Web.WebView2.Core;

namespace NebulaLite;

/// <summary>Unified browser library for history, downloads, saved passwords and autofill profiles.</summary>
internal sealed class BrowserLibraryForm : Form
{
    private enum LibrarySection { History, Bookmarks, Downloads, Passwords, Autofill, Google }

    private readonly BrowserLibrary _library;
    private readonly Func<IReadOnlyList<BrowserDownload>> _getDownloads;
    private readonly Action<string> _navigate;
    private readonly List<BookmarkItem> _bookmarks;
    private readonly BrowserSettings _settings;
    private readonly Action _saveBookmarks;
    private readonly bool _light;
    private readonly bool _animations;
    private readonly Color _window;
    private readonly Color _sidebar;
    private readonly Color _card;
    private readonly Color _raised;
    private readonly Color _text;
    private readonly Color _muted;
    private readonly Color _line;
    private readonly Color _accent;
    private readonly Panel _content = new();
    private readonly FlowLayoutPanel _items = new();
    private readonly TextBox _search = new();
    private readonly Label _title = new();
    private readonly Label _subtitle = new();
    private readonly Label _count = new();
    private readonly Button _add = new();
    private readonly Button _clear = new();
    private readonly List<LibraryNavButton> _navButtons = new();
    private readonly System.Windows.Forms.Timer _downloadTimer = new() { Interval = 650 };
    private const int PageSize = 18;
    private static readonly Font NavRegularFont = new("Segoe UI", 9.1f, FontStyle.Regular);
    private static readonly Font NavSelectedFont = new("Segoe UI", 9.1f, FontStyle.Bold);
    private LibrarySection _section = LibrarySection.History;
    private int _pageIndex;
    private bool _building;
    private bool _suppressSearchEvent;

    public BrowserLibraryForm(
        BrowserLibrary library,
        Func<IReadOnlyList<BrowserDownload>> getDownloads,
        Action<string> navigate,
        List<BookmarkItem> bookmarks,
        BrowserSettings settings,
        Action saveBookmarks,
        bool light,
        Color accent,
        Color text,
        Color muted,
        bool animations,
        string initialSection = "Historial")
    {
        _library = library;
        _getDownloads = getDownloads;
        _navigate = navigate;
        _bookmarks = bookmarks;
        _settings = settings;
        _saveBookmarks = saveBookmarks;
        _light = light;
        _animations = animations;
        _accent = accent;
        _text = text;
        _muted = muted;
        _window = light ? Color.FromArgb(248, 248, 252) : Color.FromArgb(12, 13, 20);
        _sidebar = light ? Color.FromArgb(241, 240, 248) : Color.FromArgb(18, 19, 30);
        _card = light ? Color.White : Color.FromArgb(25, 26, 39);
        _raised = light ? Color.FromArgb(246, 245, 251) : Color.FromArgb(34, 35, 50);
        _line = light ? Color.FromArgb(227, 225, 238) : Color.FromArgb(47, 48, 66);

        Text = "Nébula · Biblioteca 1.8.8";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1320, 880);
        MinimumSize = new Size(1080, 720);
        BackColor = _line;
        ForeColor = _text;
        KeyPreview = true;
        BuildShell();
        var initial = initialSection.ToLowerInvariant() switch
        {
            "marcadores" or "bookmarks" => LibrarySection.Bookmarks,
            "descargas" or "downloads" => LibrarySection.Downloads,
            "contraseñas" or "passwords" => LibrarySection.Passwords,
            "autocompletar" or "autofill" => LibrarySection.Autofill,
            "google" => LibrarySection.Google,
            _ => LibrarySection.History
        };
        _downloadTimer.Tick += (_, _) => RefreshDownloadRows();
        Shown += (_, _) =>
        {
            // Wait until WinForms has completed the first layout so cards use the
            // real available width instead of the zero-size constructor layout.
            SelectSection(initial);
            try { _downloadTimer.Start(); }
            catch (System.ComponentModel.Win32Exception) { /* Keep the library usable if Windows is temporarily out of USER handles. */ }
            catch (ObjectDisposedException) { }
        };
        FormClosed += (_, _) => _downloadTimer.Dispose();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            if (e.Control && e.KeyCode == Keys.F) { e.SuppressKeyPress = true; _search.Focus(); _search.SelectAll(); }
        };
        var regionHandle = CreateRoundRectRgn(0, 0, Width + 1, Height + 1, 18, 18);
        if (regionHandle != IntPtr.Zero)
        {
            try { Region = System.Drawing.Region.FromHrgn(regionHandle); }
            finally { DeleteObject(regionHandle); }
        }
    }

    private void BuildShell()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = _line, Padding = new Padding(1), Margin = Padding.Empty
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = _window, Padding = new Padding(26, 0, 22, 0), Margin = Padding.Empty };
        header.Paint += (_, e) =>
        {
            if (header.Width < 2 || header.Height < 2) return;
            using var gradient = new LinearGradientBrush(header.ClientRectangle, _card, _window, 90f);
            e.Graphics.FillRectangle(gradient, header.ClientRectangle);
            using var p = new Pen(_line);
            e.Graphics.DrawLine(p, 0, header.Height - 1, header.Width, header.Height - 1);
            using var glow = new Pen(Color.FromArgb(30, _accent), 1f);
            e.Graphics.DrawLine(glow, 24, 1, 220, 1);
        };
        var brand = new Label
        {
            Text = "✦   NÉBULA     /     BIBLIOTECA", AutoSize = false, Location = new Point(28, 0), Size = new Size(480, 78),
            TextAlign = ContentAlignment.MiddleLeft, ForeColor = _text, Font = new Font("Segoe UI Variable Display", 11.2f, FontStyle.Bold), BackColor = Color.Transparent
        };
        var close = MakeButton("×", false, true);
        close.Size = new Size(38, 38);
        close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        close.Location = new Point(header.ClientSize.Width - 58, 20);
        close.Click += (_, _) => Close();
        header.Resize += (_, _) => close.Location = new Point(header.ClientSize.Width - 58, 20);
        header.Controls.Add(brand);
        header.Controls.Add(close);
        root.Controls.Add(header, 0, 0);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = _window,
            Margin = Padding.Empty, Padding = Padding.Empty
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 246));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(body, 0, 1);

        var nav = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 9, BackColor = _sidebar,
            Padding = new Padding(14, 22, 14, 16), Margin = Padding.Empty
        };
        nav.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        for (var i = 0; i < 6; i++) nav.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        nav.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        nav.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        var navLabel = new Label
        {
            Text = "TU ESPACIO", Dock = DockStyle.Fill, ForeColor = _muted,
            Font = new Font("Segoe UI", 7.7f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 0, 0), BackColor = Color.Transparent
        };
        nav.Controls.Add(navLabel, 0, 0);
        AddNav(nav, "◷", "Historial", LibrarySection.History, 1);
        AddNav(nav, "☆", "Marcadores", LibrarySection.Bookmarks, 2);
        AddNav(nav, "↓", "Descargas", LibrarySection.Downloads, 3);
        AddNav(nav, "◇", "Contraseñas", LibrarySection.Passwords, 4);
        AddNav(nav, "▤", "Autocompletar", LibrarySection.Autofill, 5);
        AddNav(nav, "G", "Google", LibrarySection.Google, 6);
        var safety = new Label
        {
            Text = "✦  PRIVACIDAD\n\nTus datos permanecen en este equipo.\nContraseñas protegidas con Windows.", Dock = DockStyle.Fill,
            ForeColor = _muted, Font = new Font("Segoe UI", 8f), TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 7, 10, 4), BackColor = _card
        };
        SetRoundedRegion(safety, 13);
        nav.Controls.Add(safety, 0, 8);
        body.Controls.Add(nav, 0, 0);

        _content.Dock = DockStyle.Fill;
        _content.BackColor = _window;
        _content.Padding = new Padding(34, 30, 34, 28);
        body.Controls.Add(_content, 1, 0);

        var contentLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            BackColor = Color.Transparent, Margin = Padding.Empty, Padding = Padding.Empty
        };
        contentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 102));
        contentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        contentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _content.Controls.Add(contentLayout);

        var titleLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            BackColor = Color.Transparent, Margin = Padding.Empty, Padding = Padding.Empty
        };
        titleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        titleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        titleLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        titleLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _title.Dock = DockStyle.Fill;
        _title.Font = new Font("Segoe UI Variable Display", 25f, FontStyle.Bold);
        _title.ForeColor = _text;
        _title.TextAlign = ContentAlignment.MiddleLeft;
        _subtitle.Dock = DockStyle.Fill;
        _subtitle.Font = new Font("Segoe UI", 9f);
        _subtitle.ForeColor = _muted;
        _subtitle.TextAlign = ContentAlignment.MiddleLeft;
        _count.Dock = DockStyle.Fill;
        _count.ForeColor = _muted;
        _count.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
        _count.TextAlign = ContentAlignment.MiddleCenter;
        _count.BackColor = _raised;
        _count.Padding = new Padding(12, 0, 12, 0);
        _count.Margin = new Padding(10, 3, 0, 3);
        SetRoundedRegion(_count, 9);
        titleLayout.Controls.Add(_title, 0, 0);
        titleLayout.Controls.Add(_count, 1, 0);
        titleLayout.Controls.Add(_subtitle, 0, 1);
        titleLayout.SetColumnSpan(_subtitle, 2);
        contentLayout.Controls.Add(titleLayout, 0, 0);

        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Color.Transparent,
            Margin = new Padding(0, 3, 0, 9), Padding = Padding.Empty
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));

        var searchHost = new Panel
        {
            Dock = DockStyle.Fill, BackColor = _raised, Margin = new Padding(0, 6, 12, 6),
            Padding = Padding.Empty
        };
        SetRoundedRegion(searchHost, 14);
        searchHost.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = RoundedRect(new Rectangle(0, 0, searchHost.Width - 1, searchHost.Height - 1), 14);
            using var pen = new Pen(_search.Focused ? Color.FromArgb(165, _accent) : _line, _search.Focused ? 1.5f : 1f);
            e.Graphics.DrawPath(pen, path);
        };
        _search.GotFocus += (_, _) => searchHost.Invalidate();
        _search.LostFocus += (_, _) => searchHost.Invalidate();
        var searchIcon = new Label
        {
            Text = "⌕", Location = new Point(13, 0), Size = new Size(25, 40),
            Font = new Font("Segoe UI Symbol", 17f), ForeColor = _muted,
            TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.Transparent
        };
        _search.BorderStyle = BorderStyle.None;
        _search.Font = new Font("Segoe UI", 9.5f);
        _search.BackColor = _raised;
        _search.ForeColor = _text;
        _search.PlaceholderText = "Buscar en la biblioteca…  ·  Ctrl + F";
        _search.Location = new Point(43, 1);
        _search.Size = new Size(360, 38);
        _search.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
        searchHost.Resize += (_, _) => _search.Size = new Size(Math.Max(80, searchHost.ClientSize.Width - 54), searchHost.ClientSize.Height - 2);
        searchHost.Controls.Add(searchIcon);
        searchHost.Controls.Add(_search);
        _search.TextChanged += (_, _) =>
        {
            if (_suppressSearchEvent) return;
            _pageIndex = 0;
            RenderItems();
        };
        _add.Text = "＋   Añadir";
        _add.Height = 42;
        StyleToolbarButton(_add, true);
        _add.Click += (_, _) => AddCurrentItem();
        _clear.Text = "Limpiar";
        _clear.Height = 42;
        StyleToolbarButton(_clear, false);
        toolbar.Controls.Add(searchHost, 0, 0);
        toolbar.Controls.Add(_add, 1, 0);
        toolbar.Controls.Add(_clear, 2, 0);
        contentLayout.Controls.Add(toolbar, 0, 1);

        _items.Dock = DockStyle.Fill;
        _items.FlowDirection = FlowDirection.TopDown;
        _items.WrapContents = false;
        _items.AutoScroll = true;
        _items.Padding = new Padding(0, 4, 10, 8);
        _items.Margin = Padding.Empty;
        _items.BackColor = Color.Transparent;
        _items.SizeChanged += (_, _) =>
        {
            var targetWidth = Math.Max(500, _items.ClientSize.Width - 26);
            foreach (Control item in _items.Controls)
            {
                if (item is not FlowLayoutPanel) item.Width = targetWidth;
                else item.Width = Math.Max(540, _items.ClientSize.Width - 30);
            }
        };
        contentLayout.Controls.Add(_items, 0, 2);
    }

    private void AddNav(TableLayoutPanel host, string glyph, string label, LibrarySection section, int row)
    {
        var button = new LibraryNavButton(glyph, label, _sidebar, _text, _muted, _accent)
        {
            Tag = section, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4),
            Cursor = Cursors.Hand
        };
        button.Click += (_, _) => SelectSection(section);
        host.Controls.Add(button, 0, row);
        _navButtons.Add(button);
    }

    private void SelectSection(LibrarySection section)
    {
        _section = section;
        _pageIndex = 0;
        foreach (var button in _navButtons)
            button.SetSelected((LibrarySection)button.Tag! == section);
        if (_search.TextLength != 0)
        {
            _suppressSearchEvent = true;
            try { _search.Clear(); }
            finally { _suppressSearchEvent = false; }
        }
        switch (section)
        {
            case LibrarySection.History:
                _title.Text = "Historial";
                _subtitle.Text = "Páginas que has visitado en Nébula.";
                _add.Visible = false;
                _clear.Visible = true;
                _count.Text = $"{_library.History.Count:N0} visitas";
                break;
            case LibrarySection.Bookmarks:
                _title.Text = "Marcadores";
                _subtitle.Text = "Tus páginas guardadas y favoritas.";
                _add.Visible = false;
                _clear.Visible = false;
                _count.Text = $"{_bookmarks.Count:N0} guardados";
                break;
            case LibrarySection.Downloads:
                _title.Text = "Descargas";
                _subtitle.Text = "Supervisa, pausa, reanuda y administra tus archivos.";
                _add.Visible = false;
                _clear.Visible = true;
                _count.Text = $"{_getDownloads().Count:N0} archivos";
                break;
            case LibrarySection.Passwords:
                _title.Text = "Contraseñas";
                _subtitle.Text = "Credenciales guardadas para sitios concretos.";
                _add.Visible = true;
                _add.Text = "＋   Añadir clave";
                _clear.Visible = false;
                _count.Text = $"{_library.Credentials.Count:N0} guardadas";
                break;
            case LibrarySection.Autofill:
                _title.Text = "Autocompletar";
                _subtitle.Text = "Perfiles de contacto y dirección para formularios web.";
                _add.Visible = true;
                _add.Text = "＋   Nuevo perfil";
                _clear.Visible = false;
                _count.Text = $"{_library.AutofillProfiles.Count:N0} perfiles";
                break;
            case LibrarySection.Google:
                _title.Text = "Google";
                _subtitle.Text = "Trae a Nébula los datos de Chrome que ya están sincronizados en este equipo.";
                _add.Visible = false;
                _clear.Visible = false;
                _count.Text = "Importación y exportación";
                break;
        }
        RenderItems();
    }

    private void RenderItems()
    {
        if (_building || IsDisposed || _items.IsDisposed) return;
        _building = true;
        try
        {
            _items.SuspendLayout();
            foreach (Control existing in _items.Controls.Cast<Control>().ToArray())
            {
                _items.Controls.Remove(existing);
                existing.Dispose();
            }

            var query = _search.Text.Trim();
            switch (_section)
            {
                case LibrarySection.History:
                {
                    var historyItems = _library.History
                        .Where(x => Matches(query, x.Title, x.Url))
                        .OrderByDescending(x => x.VisitedAt)
                        .ToList();
                    foreach (var group in GetCurrentPage(historyItems).GroupBy(x => GetHistoryGroup(x.VisitedAt)))
                    {
                        _items.Controls.Add(CreateGroupHeader(group.Key));
                        foreach (var item in group) _items.Controls.Add(CreateHistoryCard(item));
                    }
                    AddPaginationControls(historyItems.Count);
                    _count.Text = $"{_library.History.Count:N0} visitas";
                    break;
                }
                case LibrarySection.Bookmarks:
                {
                    var filtered = _bookmarks.Where(x => Matches(query, x.Title, x.Url)).OrderBy(x => x.Title).ToList();
                    foreach (var item in GetCurrentPage(filtered)) _items.Controls.Add(CreateBookmarkCard(item));
                    AddPaginationControls(filtered.Count);
                    _count.Text = $"{_bookmarks.Count:N0} guardados";
                    break;
                }
                case LibrarySection.Downloads:
                {
                    var filtered = _getDownloads()
                        .Where(x => Matches(query, x.FileName, x.Url, x.FilePath))
                        .OrderByDescending(x => x.StartedAt)
                        .ToList();
                    foreach (var item in GetCurrentPage(filtered))
                        _items.Controls.Add(new DownloadCard(item, Math.Max(500, _items.ClientSize.Width - 26), _card, _raised, _line, _text, _muted, _accent,
                            RemoveDownload, RevealFile, RevealFolder));
                    AddPaginationControls(filtered.Count);
                    _count.Text = $"{_getDownloads().Count:N0} archivos";
                    break;
                }
                case LibrarySection.Passwords:
                {
                    var filtered = _library.Credentials
                        .Where(x => Matches(query, x.Origin, x.Username))
                        .OrderBy(x => x.Origin)
                        .ToList();
                    foreach (var item in GetCurrentPage(filtered)) _items.Controls.Add(CreateCredentialCard(item));
                    AddPaginationControls(filtered.Count);
                    _count.Text = $"{_library.Credentials.Count:N0} guardadas";
                    break;
                }
                case LibrarySection.Autofill:
                {
                    var filtered = _library.AutofillProfiles
                        .Where(x => Matches(query, x.Name, x.Email, x.Phone, x.Address, x.City, x.Country))
                        .ToList();
                    foreach (var item in GetCurrentPage(filtered)) _items.Controls.Add(CreateProfileCard(item));
                    AddPaginationControls(filtered.Count);
                    _count.Text = $"{_library.AutofillProfiles.Count:N0} perfiles";
                    break;
                }
                case LibrarySection.Google:
                    _items.Controls.Add(CreateGoogleIntegrationPanel());
                    break;
            }

            if (_items.Controls.Count == 0)
                _items.Controls.Add(CreateEmptyState());
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1158)
        {
            // Do not let a temporary Windows USER-object shortage close the library.
            // Pagination keeps the number of child HWNDs bounded; this is a final guard.
            foreach (Control existing in _items.Controls.Cast<Control>().ToArray())
            {
                _items.Controls.Remove(existing);
                existing.Dispose();
            }
            _title.Text = "Biblioteca en modo seguro";
            _subtitle.Text = "Windows limitó temporalmente la creación de controles. La biblioteca sigue abierta.";
            _count.Text = "Vista reducida";
        }
        finally
        {
            _items.ResumeLayout(true);
            _building = false;
        }
    }

    private List<T> GetCurrentPage<T>(IReadOnlyList<T> items)
    {
        var pageCount = Math.Max(1, (items.Count + PageSize - 1) / PageSize);
        _pageIndex = Math.Clamp(_pageIndex, 0, pageCount - 1);
        return items.Skip(_pageIndex * PageSize).Take(PageSize).ToList();
    }

    private void AddPaginationControls(int totalItems)
    {
        if (totalItems <= PageSize) return;
        var pageCount = (totalItems + PageSize - 1) / PageSize;
        var first = _pageIndex * PageSize + 1;
        var last = Math.Min(totalItems, first + PageSize - 1);
        var width = Math.Max(500, _items.ClientSize.Width - 26);
        var footer = new Panel
        {
            Width = width,
            Height = 52,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 7, 0, 8)
        };
        var footerFont = new Font("Segoe UI", 8.2f);
        var label = new Label
        {
            Text = $"Mostrando {first:N0}–{last:N0} de {totalItems:N0} · Página {_pageIndex + 1} de {pageCount}",
            Location = new Point(8, 0), Size = new Size(Math.Max(190, width - 218), 46),
            ForeColor = _muted, BackColor = Color.Transparent,
            Font = footerFont, TextAlign = ContentAlignment.MiddleLeft
        };
        label.Disposed += (_, _) => footerFont.Dispose();
        var previous = MakeSmallButton("‹ Anterior", false);
        previous.Size = new Size(94, 32);
        previous.Location = new Point(width - 204, 7);
        previous.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        previous.Enabled = _pageIndex > 0;
        previous.Click += (_, _) => { _pageIndex = Math.Max(0, _pageIndex - 1); RenderItems(); };
        var next = MakeSmallButton("Siguiente ›", true);
        next.Size = new Size(98, 32);
        next.Location = new Point(width - 102, 7);
        next.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        next.Enabled = _pageIndex < pageCount - 1;
        next.Click += (_, _) => { _pageIndex = Math.Min(pageCount - 1, _pageIndex + 1); RenderItems(); };
        footer.Controls.Add(label);
        footer.Controls.Add(previous);
        footer.Controls.Add(next);
        _items.Controls.Add(footer);
    }

    private Control CreateResourceWarningCard()
    {
        var card = NewItemCard(88);
        AddCardLabel(card, "La biblioteca ha limitado la vista para proteger la estabilidad.", 18, 12, card.Width - 36, 24, true);
        AddCardLabel(card, "Cierra otras ventanas o reduce los elementos mostrados y vuelve a intentarlo.", 18, 42, card.Width - 36, 20, false, _muted, 8.1f);
        return card;
    }

    private static Color BlendOpaque(Color background, Color foreground, float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        return Color.FromArgb(255,
            (int)Math.Round(background.R + (foreground.R - background.R) * amount),
            (int)Math.Round(background.G + (foreground.G - background.G) * amount),
            (int)Math.Round(background.B + (foreground.B - background.B) * amount));
    }

    private string GetHistoryGroup(DateTimeOffset visitedAt)
    {
        var day = visitedAt.ToLocalTime().Date;
        var today = DateTime.Today;
        if (day == today) return "HOY";
        if (day == today.AddDays(-1)) return "AYER";
        if (day >= today.AddDays(-7)) return "ESTA SEMANA";
        if (day.Year == today.Year && day.Month == today.Month) return "ESTE MES";
        return day.ToString("MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("es-ES")).ToUpperInvariant();
    }

    private Label CreateGroupHeader(string text)
    {
        var font = new Font("Segoe UI", 7.6f, FontStyle.Bold);
        var label = new Label
        {
            Text = text,
            Width = Math.Max(500, _items.ClientSize.Width - 26),
            Height = 25,
            Margin = new Padding(3, 12, 0, 1),
            ForeColor = _muted,
            BackColor = Color.Transparent,
            Font = font,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(5, 0, 0, 0)
        };
        label.Disposed += (_, _) => font.Dispose();
        return label;
    }

    private Control CreateBookmarkCard(BookmarkItem item)
    {
        var card = NewItemCard(82);
        var actionStart = card.Width - 142;
        AddCardLabel(card, string.IsNullOrWhiteSpace(item.Title) ? item.Url : item.Title, 16, 12, actionStart - 26, 22, true);
        AddCardLabel(card, item.Url, 16, 37, actionStart - 26, 17, false, _muted, 8.1f);
        if (!string.IsNullOrWhiteSpace(item.Folder))
            AddCardLabel(card, item.Folder, 16, 57, actionStart - 26, 15, false, _muted, 7.2f);
        var open = MakeSmallButton("Abrir", true);
        open.Location = new Point(card.Width - 130, 24);
        open.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        open.Click += (_, _) => { _navigate(item.Url); Close(); };
        var remove = MakeSmallButton("×", false);
        remove.Size = new Size(34, 34);
        remove.Location = new Point(card.Width - 48, 24);
        remove.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        remove.Click += (_, _) =>
        {
            _bookmarks.Remove(item);
            _saveBookmarks();
            RenderItems();
        };
        card.Controls.Add(open);
        card.Controls.Add(remove);
        return card;
    }

    private Control CreateHistoryCard(BrowserHistoryEntry item)
    {
        var card = NewItemCard(90);
        var actionStart = card.Width - 150;
        AddCardLabel(card, string.IsNullOrWhiteSpace(item.Title) ? item.Url : item.Title, 16, 12, actionStart - 26, 22, true);
        AddCardLabel(card, item.Url, 16, 39, actionStart - 26, 18, false, _muted, 8.1f);
        AddCardLabel(card, item.VisitedAt.ToLocalTime().ToString("dd MMM yyyy · HH:mm"), 16, 63, 260, 16, false, _muted, 7.8f);
        var open = MakeSmallButton("Abrir", true);
        open.Location = new Point(card.Width - 134, 26);
        open.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        open.Click += (_, _) => { _navigate(item.Url); Close(); };
        var remove = MakeSmallButton("×", false);
        remove.Size = new Size(34, 34);
        remove.Location = new Point(card.Width - 50, 26);
        remove.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        remove.Click += (_, _) => { _library.RemoveHistory(item.Id); RenderItems(); };
        card.Controls.Add(open);
        card.Controls.Add(remove);
        return card;
    }

    private Control CreateCredentialCard(BrowserCredential credential)
    {
        var card = NewItemCard(110);
        var host = Uri.TryCreate(credential.Origin, UriKind.Absolute, out var uri) ? uri.Host : credential.Origin;
        var buttonStart = card.Width - 340;
        AddCardLabel(card, host, 16, 10, Math.Max(200, buttonStart - 38), 21, true);
        AddCardLabel(card, credential.Username, 16, 36, Math.Max(220, buttonStart - 26), 18, false, _muted, 8.5f);
        AddCardLabel(card, "Actualizada " + credential.UpdatedAt.ToLocalTime().ToString("dd/MM/yyyy"), 16, 86, 220, 16, false, _muted, 7.6f);

        var secretFont = new Font("Segoe UI", 8.2f);
        var secret = new TextBox
        {
            Text = credential.Password, UseSystemPasswordChar = true, ReadOnly = true,
            BackColor = _raised, ForeColor = _text, BorderStyle = BorderStyle.FixedSingle,
            Font = secretFont, Location = new Point(16, 57), Size = new Size(Math.Max(150, buttonStart - 32), 25),
            Anchor = AnchorStyles.Top | AnchorStyles.Left
        };
        secret.Disposed += (_, _) => secretFont.Dispose();
        card.Controls.Add(secret);
        var reveal = MakeSmallButton("Mostrar", false);
        reveal.Size = new Size(74, 29);
        reveal.Location = new Point(card.Width - 340, 16);
        reveal.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        reveal.Click += (_, _) => { secret.UseSystemPasswordChar = !secret.UseSystemPasswordChar; reveal.Text = secret.UseSystemPasswordChar ? "Mostrar" : "Ocultar"; };
        var copy = MakeSmallButton("Copiar", false);
        copy.Size = new Size(68, 29);
        copy.Location = new Point(card.Width - 258, 16);
        copy.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(credential.Password); copy.Text = "Copiado"; }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Portapapeles", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        var edit = MakeSmallButton("Editar", true);
        edit.Size = new Size(68, 29);
        edit.Location = new Point(card.Width - 178, 16);
        edit.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        edit.Click += (_, _) =>
        {
            using var dialog = new PasswordEditorDialog(_light, _accent, _text, _muted, credential);
            if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } result)
            {
                try
                {
                    var changedKey = !string.Equals(result.Origin, credential.Origin, StringComparison.OrdinalIgnoreCase)
                        || !string.Equals(result.Username, credential.Username, StringComparison.OrdinalIgnoreCase);
                    _library.StoreCredential(result.Origin, result.Username, result.Password);
                    if (changedKey) _library.RemoveCredential(credential.Id);
                    RenderItems();
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Contraseñas", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        };
        var remove = MakeSmallButton("Eliminar", false, true);
        remove.Size = new Size(74, 29);
        remove.Location = new Point(card.Width - 98, 16);
        remove.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        remove.Click += (_, _) =>
        {
            if (MessageBox.Show(this, $"¿Eliminar la contraseña guardada para {host}?", "Contraseñas", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _library.RemoveCredential(credential.Id);
                RenderItems();
            }
        };
        card.Controls.AddRange(new Control[] { reveal, copy, edit, remove });
        return card;
    }

    private Control CreateProfileCard(AutofillProfile profile)
    {
        var card = NewItemCard(104);
        var labelWidth = Math.Max(220, card.Width - 220);
        AddCardLabel(card, string.IsNullOrWhiteSpace(profile.Name) ? "Perfil sin nombre" : profile.Name, 16, 12, labelWidth, 22, true);
        var detail = string.Join("   ·   ", new[] { profile.Email, profile.Phone, profile.City, profile.Country }.Where(x => !string.IsNullOrWhiteSpace(x)));
        AddCardLabel(card, string.IsNullOrWhiteSpace(detail) ? profile.Address : detail, 16, 43, labelWidth, 20, false, _muted, 8.2f);
        var address = string.Join(", ", new[] { profile.Address, profile.City, profile.Region, profile.PostalCode, profile.Country }.Where(x => !string.IsNullOrWhiteSpace(x)));
        AddCardLabel(card, address, 16, 70, labelWidth, 17, false, _muted, 7.7f);
        var edit = MakeSmallButton("Editar", true);
        edit.Location = new Point(card.Width - 174, 29);
        edit.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        edit.Click += (_, _) => EditProfile(profile);
        var remove = MakeSmallButton("Eliminar", false, true);
        remove.Location = new Point(card.Width - 94, 29);
        remove.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        remove.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "¿Eliminar este perfil de autocompletado?", "Autocompletar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _library.RemoveAutofillProfile(profile.Id);
                RenderItems();
            }
        };
        card.Controls.Add(edit);
        card.Controls.Add(remove);
        return card;
    }

    private Control CreateGoogleIntegrationPanel()
    {
        var width = Math.Max(540, _items.ClientSize.Width - 30);
        var stack = new FlowLayoutPanel
        {
            Width = width,
            Height = 650,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = false,
            BackColor = Color.Transparent,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };

        var hero = new Panel
        {
            Width = width - 8, Height = 174,
            BackColor = _card, Margin = new Padding(0, 0, 0, 14), Padding = new Padding(20)
        };
        SetRoundedRegion(hero, 16);
        hero.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var path = RoundedRect(new Rectangle(0, 0, hero.Width - 1, hero.Height - 1), 16);
            using var fill = new SolidBrush(_card);
            using var border = new Pen(_line);
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(border, path);
            using var accentBrush = new SolidBrush(Color.FromArgb(34, _accent));
            e.Graphics.FillEllipse(accentBrush, hero.Width - 116, -34, 148, 148);
        };
        AddCardLabel(hero, "Trae tu navegador contigo", 20, 18, hero.Width - 48, 30, true, _text, 15f);
        AddCardLabel(hero,
            "Importa marcadores, historial y datos de autocompletado desde el perfil de Chrome de este equipo. Si Chrome tiene la sincronización de Google activada, usa los datos que ya descargó.",
            22, 56, hero.Width - 52, 48, false, _muted, 8.8f);
        var importChrome = MakeSmallButton("Importar desde Chrome  →", true);
        importChrome.Size = new Size(190, 36);
        importChrome.Location = new Point(20, 118);
        importChrome.Click += (_, _) => ImportFromChrome();
        hero.Controls.Add(importChrome);
        stack.Controls.Add(hero);

        var info = new Panel { Width = width - 8, Height = 70, BackColor = _raised, Margin = new Padding(0, 0, 0, 14) };
        SetRoundedRegion(info, 12);
        info.Paint += (_, e) =>
        {
            using var path = RoundedRect(new Rectangle(0, 0, info.Width - 1, info.Height - 1), 12);
            using var pen = new Pen(Color.FromArgb(55, _accent));
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawPath(pen, path);
        };
        AddCardLabel(info, "Importación local y privada", 16, 10, info.Width - 32, 21, true, _text, 9.4f);
        AddCardLabel(info, "Nébula no inicia sesión en tu cuenta ni envía tus archivos a servidores. Los datos se procesan en tu PC.", 16, 34, info.Width - 32, 24, false, _muted, 8.0f);
        stack.Controls.Add(info);

        var passwords = CreateGoogleActionCard(
            "Contraseñas de Google Password Manager",
            "Exporta tus claves desde passwords.google.com y carga el CSV. Nébula las guarda después en su bóveda cifrada de Windows.",
            new[]
            {
                ("Importar CSV", (Action)ImportGooglePasswords),
                ("Exportar CSV", (Action)ExportGooglePasswords),
                ("Abrir Password Manager", (Action)(() => OpenExternalUrl("https://passwords.google.com/")))
            });
        passwords.Height = 142;
        stack.Controls.Add(passwords);

        var takeout = CreateGoogleActionCard(
            "Google Takeout",
            "Importa el historial exportado desde tu cuenta. Takeout también puede incluir otros datos de Chrome, aunque no todos los tipos tienen un formato que Nébula pueda migrar.",
            new[]
            {
                ("Importar historial", (Action)ImportGoogleHistory),
                ("Abrir Takeout", (Action)(() => OpenExternalUrl("https://takeout.google.com/settings/takeout/custom/chrome")))
            });
        takeout.Height = 142;
        stack.Controls.Add(takeout);

        var note = new Label
        {
            Text = "Límite importante: Google no ofrece a navegadores externos acceso a Chrome Sync. Las extensiones, sesiones, pagos y parte de los ajustes no se pueden transferir automáticamente. Para importar todo lo compatible, usa primero el perfil local de Chrome.",
            Width = width - 16, Height = 54, ForeColor = _muted,
            Font = new Font("Segoe UI", 7.9f), BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(2, 6, 0, 0)
        };
        stack.Controls.Add(note);
        return stack;
    }

    private Panel CreateGoogleActionCard(string heading, string detail, (string Text, Action Run)[] actions)
    {
        var card = new Panel
        {
            Width = Math.Max(520, _items.ClientSize.Width - 38), Height = 136,
            BackColor = _card, Margin = new Padding(0, 0, 0, 12), Padding = Padding.Empty
        };
        SetRoundedRegion(card, 13);
        card.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var path = RoundedRect(new Rectangle(0, 0, card.Width - 1, card.Height - 1), 13);
            using var fill = new SolidBrush(_card);
            using var border = new Pen(_line);
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(border, path);
        };
        AddCardLabel(card, heading, 18, 11, card.Width - 36, 24, true, _text, 10f);
        AddCardLabel(card, detail, 18, 39, card.Width - 36, 34, false, _muted, 8.1f);

        var actionPanel = new FlowLayoutPanel
        {
            Location = new Point(14, 82), Size = new Size(card.Width - 28, 42),
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false,
            BackColor = Color.Transparent, Margin = Padding.Empty, Padding = Padding.Empty
        };
        foreach (var action in actions)
        {
            var button = MakeSmallButton(action.Text, action.Text.StartsWith("Importar", StringComparison.OrdinalIgnoreCase));
            button.Size = new Size(Math.Clamp(action.Text.Length * 8 + 28, 116, 190), 32);
            button.Margin = new Padding(4, 0, 6, 0);
            button.Click += (_, _) => action.Run();
            actionPanel.Controls.Add(button);
        }
        card.Controls.Add(actionPanel);
        return card;
    }

    private void ImportFromChrome()
    {
        IReadOnlyList<ChromeProfileInfo> profiles;
        try { profiles = ChromeProfileImporter.DiscoverProfiles(); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudieron detectar los perfiles de Chrome.\n\n" + ex.Message, "Importar desde Chrome", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (profiles.Count == 0)
        {
            MessageBox.Show(this,
                "No se encontró un perfil local de Google Chrome.\n\nAbre Chrome, inicia sesión y activa la sincronización para que tus datos estén descargados en este equipo. Después vuelve a intentarlo.",
                "No se encontró Chrome", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var wizard = new ChromeImportWizardForm(profiles, _light, _accent, _text, _muted);
        if (wizard.ShowDialog(this) != DialogResult.OK || wizard.SelectedProfile is not { } profile) return;
        try
        {
            var result = ChromeProfileImporter.Import(profile, _library, _bookmarks, _settings,
                wizard.ImportBookmarks, wizard.ImportHistory, wizard.ImportAutofill, wizard.ImportSettings);
            _saveBookmarks();
            var settingsNote = result.BasicSettingsImported ? "\nAjustes básicos: buscador y/o página de inicio actualizados." : string.Empty;
            var passwordNote = result.PasswordDatabaseDetected
                ? "\n\nChrome también tiene contraseñas guardadas, pero su base de datos está protegida por Chrome. Para transferirlas, expórtalas desde Google Password Manager a CSV e impórtalas en la sección Contraseñas."
                : string.Empty;
            MessageBox.Show(this,
                $"Importación completada desde {profile.DisplayName}.\n\nMarcadores: {result.BookmarksImported:N0}\nHistorial: {result.HistoryImported:N0}\nPerfiles de autocompletado: {result.AutofillImported:N0}\nDuplicados omitidos: {result.DuplicatesSkipped:N0}{settingsNote}{passwordNote}",
                "Importar desde Chrome", MessageBoxButtons.OK, MessageBoxIcon.Information);
            RenderItems();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo completar la importación.\n\n" + ex.Message, "Importar desde Chrome", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ImportGooglePasswords()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Importar contraseñas de Google",
            Filter = "Archivo CSV (*.csv)|*.csv|Todos los archivos (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var imported = GoogleDataBridge.ImportPasswordsCsv(_library, dialog.FileName, out var skipped);
            MessageBox.Show(this,
                $"Importación terminada.\n\nContraseñas añadidas o actualizadas: {imported:N0}\nFilas omitidas: {skipped:N0}\n\nLas credenciales se guardaron en el almacén cifrado de Nébula. Elimina el CSV descargado de Google cuando termines: contiene contraseñas sin cifrar.",
                "Google Password Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
            if (_section == LibrarySection.Passwords) RenderItems();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo importar el CSV.\n\n" + ex.Message, "Google Password Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ExportGooglePasswords()
    {
        if (_library.Credentials.Count == 0)
        {
            MessageBox.Show(this, "No hay contraseñas guardadas para exportar.", "Google Password Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var warning = "El archivo CSV contendrá tus contraseñas en texto sin cifrar. Google lo necesita para importarlas.\n\nGuárdalo en un lugar seguro y elimínalo después de completar la importación en Google Password Manager.\n\n¿Continuar?";
        if (MessageBox.Show(this, warning, "Exportar contraseñas", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        using var dialog = new SaveFileDialog
        {
            Title = "Exportar contraseñas para Google",
            Filter = "Archivo CSV (*.csv)|*.csv",
            FileName = "NebulaPasswords-Google.csv",
            DefaultExt = "csv",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var files = GoogleDataBridge.ExportPasswordsCsv(_library, dialog.FileName);
            var fileSummary = files.Count == 1
                ? "Se creó un archivo CSV."
                : $"Se crearon {files.Count} archivos CSV de hasta 3000 contraseñas cada uno.";
            MessageBox.Show(this,
                $"{fileSummary} Entra en passwords.google.com → Configuración → Importar y carga cada archivo.\n\nDespués de importarlos, elimina los CSV porque contienen contraseñas sin cifrar.",
                "Google Password Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo exportar el CSV.\n\n" + ex.Message, "Google Password Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ImportGoogleHistory()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Importar historial de Google Takeout",
            Filter = "Google Takeout ZIP o JSON (*.zip;*.json)|*.zip;*.json|Archivo ZIP (*.zip)|*.zip|Archivo JSON (*.json)|*.json",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var imported = GoogleDataBridge.ImportHistory(dialog.FileName, _library);
            MessageBox.Show(this,
                $"Se importaron {imported:N0} visitas nuevas al historial de Nébula.\n\nLas visitas duplicadas se omitieron.",
                "Historial de Google", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo importar el historial.\n\n" + ex.Message, "Historial de Google", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static void OpenExternalUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Abrir Google", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private Panel CreateEmptyState()
    {
        var panel = new Panel { Width = Math.Max(500, _items.ClientSize.Width - 26), Height = 190, BackColor = _card, Margin = new Padding(0, 6, 0, 10) };
        SetRoundedRegion(panel, 15);
        panel.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var path = RoundedRect(new Rectangle(0, 0, panel.Width - 1, panel.Height - 1), 15);
            using var brush = new SolidBrush(_card);
            using var pen = new Pen(_line);
            e.Graphics.FillPath(brush, path);
            e.Graphics.DrawPath(pen, path);
        };
        var icon = new Label { Text = _section switch { LibrarySection.History => "◷", LibrarySection.Bookmarks => "☆", LibrarySection.Downloads => "↓", LibrarySection.Passwords => "◇", LibrarySection.Google => "G", _ => "▤" }, Dock = DockStyle.Top, Height = 64, TextAlign = ContentAlignment.BottomCenter, ForeColor = _accent, Font = new Font("Segoe UI Symbol", 24f), BackColor = Color.Transparent };
        var title = new Label { Text = _search.TextLength > 0 ? "No hay coincidencias" : _section switch { LibrarySection.History => "Todavía no hay historial", LibrarySection.Bookmarks => "Todavía no hay marcadores", LibrarySection.Downloads => "No hay descargas registradas", LibrarySection.Passwords => "No hay contraseñas guardadas", LibrarySection.Google => "Google", _ => "No hay perfiles de autocompletado" }, Dock = DockStyle.Top, Height = 34, TextAlign = ContentAlignment.MiddleCenter, ForeColor = _text, Font = new Font("Segoe UI", 10f, FontStyle.Bold), BackColor = Color.Transparent };
        var description = new Label { Text = _section switch { LibrarySection.History => "Las páginas que visites aparecerán aquí.", LibrarySection.Bookmarks => "Los sitios que guardes aparecerán en esta sección.", LibrarySection.Downloads => "Cuando descargues un archivo, podrás controlar su progreso desde esta ventana.", LibrarySection.Passwords => "Añade una clave o activa Guardar contraseñas en Configuración → Privacidad.", LibrarySection.Google => "Abre las herramientas de importación de Google.", _ => "Crea un perfil para completar automáticamente tus datos en formularios compatibles." }, Dock = DockStyle.Top, Height = 38, TextAlign = ContentAlignment.TopCenter, ForeColor = _muted, Font = new Font("Segoe UI", 8.2f), BackColor = Color.Transparent };
        panel.Controls.Add(description); panel.Controls.Add(title); panel.Controls.Add(icon);
        return panel;
    }

    private Panel NewItemCard(int height)
    {
        var card = new Panel
        {
            Width = Math.Max(500, _items.ClientSize.Width - 26), Height = height,
            BackColor = _card, Margin = new Padding(0, 3, 0, 7), Padding = new Padding(0)
        };
        var hovered = false;
        card.MouseEnter += (_, _) => { hovered = true; card.Invalidate(); };
        card.MouseLeave += (_, _) => { hovered = false; card.Invalidate(); };
        SetRoundedRegion(card, 16);
        card.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = RoundedRect(new Rectangle(0, 0, card.Width - 1, card.Height - 1), 16);
            using var fill = new SolidBrush(hovered ? BlendOpaque(_card, _accent, _light ? 0.025f : 0.055f) : _card);
            using var pen = new Pen(hovered ? Color.FromArgb(130, _accent) : _line, hovered ? 1.35f : 1f);
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(pen, path);
            using var accent = new SolidBrush(Color.FromArgb(hovered ? 230 : 160, _accent));
            using var accentPath = RoundedRect(new Rectangle(0, 16, 3, Math.Max(1, card.Height - 32)), 2);
            e.Graphics.FillPath(accent, accentPath);
        };
        return card;
    }

    private Label AddCardLabel(Control parent, string text, int x, int y, int width, int height, bool bold, Color? color = null, float size = 9.1f)
    {
        var font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        var label = new Label
        {
            Text = text, Location = new Point(x, y), Size = new Size(width, height),
            ForeColor = color ?? _text, Font = font,
            AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent
        };
        label.Disposed += (_, _) => font.Dispose();
        parent.Controls.Add(label);
        return label;
    }

    private void AddCurrentItem()
    {
        if (_section == LibrarySection.Passwords)
        {
            using var dialog = new PasswordEditorDialog(_light, _accent, _text, _muted, null);
            if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } result)
            {
                try { _library.StoreCredential(result.Origin, result.Username, result.Password); RenderItems(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Contraseñas", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }
        else if (_section == LibrarySection.Autofill)
        {
            using var dialog = new AutofillEditorDialog(_light, _accent, _text, _muted, null);
            if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } result)
            {
                try { _library.AddOrUpdateAutofillProfile(result); RenderItems(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Autocompletar", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }
    }

    private void EditProfile(AutofillProfile profile)
    {
        using var dialog = new AutofillEditorDialog(_light, _accent, _text, _muted, profile);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } result)
        {
            try { _library.AddOrUpdateAutofillProfile(result); RenderItems(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Autocompletar", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }

    private void ClearCurrentSection()
    {
        if (_section == LibrarySection.History)
        {
            if (MessageBox.Show(this, "¿Borrar todo el historial de navegación? Esta acción no se puede deshacer.", "Historial", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                _library.ClearHistory();
        }
        else if (_section == LibrarySection.Downloads)
        {
            if (MessageBox.Show(this, "Se quitarán de la lista las descargas finalizadas o interrumpidas. Los archivos no se borrarán del equipo.", "Descargas", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                _library.ClearDownloads();
        }
        RenderItems();
    }

    private void RemoveDownload(BrowserDownload item)
    {
        if (item.Operation is not null && item.Operation.State == CoreWebView2DownloadState.InProgress)
        {
            MessageBox.Show(this, "Pausa o cancela la descarga antes de quitarla de la lista.", "Descargas", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _library.RemoveDownload(item.Id);
        RenderItems();
    }

    private static bool Matches(string query, params string?[] values)
        => query.Length == 0 || values.Any(x => x?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);

    private void RevealFile(BrowserDownload item)
    {
        try
        {
            if (File.Exists(item.FilePath)) Process.Start(new ProcessStartInfo { FileName = item.FilePath, UseShellExecute = true });
            else MessageBox.Show(this, "El archivo todavía no existe o fue movido.", "Descargas", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Descargas", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void RevealFolder(BrowserDownload item)
    {
        try
        {
            var folder = Path.GetDirectoryName(item.FilePath);
            if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"/select,\"{item.FilePath}\"", UseShellExecute = true });
            else OpenDownloadsDirectory();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Descargas", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private static void OpenDownloadsDirectory()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
    }

    private void RefreshDownloadRows()
    {
        if (_section != LibrarySection.Downloads || IsDisposed || !Visible) return;
        foreach (var row in _items.Controls.OfType<DownloadCard>()) row.RefreshData();
        _count.Text = $"{_getDownloads().Count:N0} archivos";
    }

    private Button MakeButton(string text, bool primary, bool close = false)
    {
        var button = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, BackColor = close ? _window : (primary ? _accent : _raised),
            ForeColor = close ? _muted : (primary ? (_light ? Color.White : Color.FromArgb(24, 22, 35)) : _text),
            Font = new Font("Segoe UI", close ? 16f : 8.7f, FontStyle.Bold), Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false, Margin = Padding.Empty
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = close ? _raised : ControlPaint.Light(button.BackColor, _light ? 0.06f : 0.1f);
        SetRoundedRegion(button, close ? 10 : 9);
        return button;
    }

    private Button MakeSmallButton(string text, bool primary, bool danger = false)
    {
        var button = new Button
        {
            Text = text, Size = new Size(76, 31), FlatStyle = FlatStyle.Flat,
            BackColor = primary ? _accent : (danger ? (_light ? Color.FromArgb(251, 236, 239) : Color.FromArgb(64, 34, 45)) : _raised),
            ForeColor = primary ? (_light ? Color.White : Color.FromArgb(24, 22, 35)) : (danger ? Color.FromArgb(221, 119, 139) : _text),
            Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false, Margin = Padding.Empty
        };
        var ownedFont = button.Font;
        button.Disposed += (_, _) => ownedFont.Dispose();
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(button.BackColor, 0.08f);
        SetRoundedRegion(button, 8);
        return button;
    }

    private void StyleToolbarButton(Button button, bool primary)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = primary ? _accent : _raised;
        button.ForeColor = primary ? (_light ? Color.White : Color.FromArgb(24, 22, 35)) : _text;
        button.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
        button.UseVisualStyleBackColor = false;
        button.Margin = new Padding(0, 6, 9, 6);
        button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(button.BackColor, 0.06f);
        SetRoundedRegion(button, 12);
    }

    private static void SetRoundedRegion(Control control, int radius)
    {
        void ApplyRegion()
        {
            if (control.Width < 2 || control.Height < 2) return;
            using var path = RoundedRect(new Rectangle(0, 0, control.Width, control.Height), radius);
            var next = new Region(path);
            var previous = control.Region;
            control.Region = next;
            previous?.Dispose();
        }
        control.Resize += (_, _) => ApplyRegion();
        ApplyRegion();
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var diameter = Math.Max(1, radius * 2);
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    private sealed class DownloadCard : Panel
    {
        private readonly BrowserDownload _item;
        private readonly Color _card;
        private readonly Color _raised;
        private readonly Color _line;
        private readonly Color _text;
        private readonly Color _muted;
        private readonly Color _accent;
        private readonly Label _status;
        private readonly Label _size;
        private readonly ProgressBar _progress;
        private readonly Button _toggle;
        private readonly Button _open;
        private readonly Button _folder;
        private readonly Button _remove;
        private long _lastBytes;
        private DateTime _lastSample = DateTime.UtcNow;
        private double _bytesPerSecond;

        public DownloadCard(BrowserDownload item, int width, Color card, Color raised, Color line, Color text, Color muted, Color accent,
            Action<BrowserDownload> remove, Action<BrowserDownload> open, Action<BrowserDownload> folder)
        {
            _item = item; _card = card; _raised = raised; _line = line; _text = text; _muted = muted; _accent = accent;
            Width = width; Height = 112; BackColor = card; Margin = new Padding(0, 3, 0, 7);
            SetRoundedRegion(this, 11);
            Paint += (_, e) => { using var p = new Pen(_line); e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1); };
            var actionStart = Math.Max(300, Width - 202);
            var textWidth = Math.Max(220, actionStart - 28);
            var nameFont = new Font("Segoe UI", 9.2f, FontStyle.Bold);
            var statusFont = new Font("Segoe UI", 7.8f);
            var sizeFont = new Font("Segoe UI", 7.5f);
            var name = new Label { Text = item.FileName, Location = new Point(16, 9), Size = new Size(textWidth, 22), ForeColor = text, Font = nameFont, AutoEllipsis = true, BackColor = Color.Transparent };
            _status = new Label { Location = new Point(16, 35), Size = new Size(textWidth, 17), ForeColor = muted, Font = statusFont, AutoEllipsis = true, BackColor = Color.Transparent };
            _size = new Label { Location = new Point(16, 56), Size = new Size(textWidth, 16), ForeColor = muted, Font = sizeFont, AutoEllipsis = true, BackColor = Color.Transparent };
            name.Disposed += (_, _) => nameFont.Dispose();
            _status.Disposed += (_, _) => statusFont.Dispose();
            _size.Disposed += (_, _) => sizeFont.Dispose();
            _progress = new ProgressBar { Location = new Point(16, 79), Size = new Size(Math.Max(180, textWidth - 18), 9), Style = ProgressBarStyle.Continuous, Minimum = 0, Maximum = 100 };
            _toggle = Button("Pausar", raised, text, 74);
            _open = Button("Abrir", accent, Color.FromArgb(24, 22, 35), 64);
            _folder = Button("Carpeta", raised, text, 68);
            _remove = Button("Quitar", raised, text, 64);
            _toggle.Location = new Point(actionStart, 12); _open.Location = new Point(actionStart + 82, 12); _folder.Location = new Point(actionStart, 55); _remove.Location = new Point(actionStart + 82, 55);
            _toggle.Click += (_, _) => ToggleDownload();
            _open.Click += (_, _) => open(_item);
            _folder.Click += (_, _) => folder(_item);
            _remove.Click += (_, _) =>
            {
                var operation = _item.Operation;
                var canCancel = operation is not null && (operation.State == CoreWebView2DownloadState.InProgress
                    || (operation.State == CoreWebView2DownloadState.Interrupted && operation.CanResume));
                if (canCancel)
                {
                    if (MessageBox.Show(FindForm(), "¿Cancelar esta descarga? El archivo parcial se conservará en la carpeta de descargas.", "Descargas", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        try { _item.CancelledByUser = true; operation!.Cancel(); } catch { _item.CancelledByUser = false; }
                    }
                }
                else remove(_item);
            };
            Controls.AddRange(new Control[] { name, _status, _size, _progress, _toggle, _open, _folder, _remove });
            RefreshData();
        }

        private Button Button(string text, Color back, Color fore, int width)
        {
            var button = new Button { Text = text, Size = new Size(width, 31), FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, Font = new Font("Segoe UI", 7.7f, FontStyle.Bold), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
            var ownedFont = button.Font;
            button.Disposed += (_, _) => ownedFont.Dispose();
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        public void RefreshData()
        {
            var op = _item.Operation;
            if (op is not null)
            {
                try
                {
                    _item.BytesReceived = Math.Max(0, op.BytesReceived);
                    var total = op.TotalBytesToReceive.GetValueOrDefault();
                    _item.TotalBytes = total > (ulong)long.MaxValue ? long.MaxValue : (long)total;
                    _item.State = op.State switch
                    {
                        CoreWebView2DownloadState.Completed => "Completada",
                        CoreWebView2DownloadState.Interrupted => _item.CancelledByUser ? "Cancelada" : (op.CanResume ? "Pausada" : "Interrumpida"),
                        _ => "Descargando"
                    };
                }
                catch { }
            }
            var now = DateTime.UtcNow;
            var elapsed = Math.Max(0.1, (now - _lastSample).TotalSeconds);
            var delta = Math.Max(0, _item.BytesReceived - _lastBytes);
            if (delta > 0) _bytesPerSecond = delta / elapsed;
            _lastBytes = _item.BytesReceived;
            _lastSample = now;
            var percent = _item.TotalBytes > 0 ? (int)Math.Clamp(_item.BytesReceived * 100d / _item.TotalBytes, 0, 100) : 0;
            _progress.Value = percent;
            _progress.Visible = _item.State is "Descargando" or "Pausada" or "Interrumpida";
            _status.Text = _item.State + "   ·   " + (_item.Url.Length > 74 ? _item.Url[..74] + "…" : _item.Url);
            var transfer = _bytesPerSecond > 0 && _item.State == "Descargando"
                ? FormatBytes((long)_bytesPerSecond) + "/s" : string.Empty;
            var remaining = _item.State == "Descargando" && _bytesPerSecond > 0 && _item.TotalBytes > _item.BytesReceived
                ? "   ·   " + FormatDuration(TimeSpan.FromSeconds((_item.TotalBytes - _item.BytesReceived) / _bytesPerSecond)) : string.Empty;
            _size.Text = FormatBytes(_item.BytesReceived) + (_item.TotalBytes > 0 ? " de " + FormatBytes(_item.TotalBytes) + $"   ·   {percent}%" : " descargados")
                + (transfer.Length > 0 ? "   ·   " + transfer : string.Empty) + remaining
                + "   ·   " + _item.StartedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
            var active = op?.State == CoreWebView2DownloadState.InProgress;
            var canResume = op is not null && op.State == CoreWebView2DownloadState.Interrupted && op.CanResume;
            _toggle.Enabled = active || canResume;
            _toggle.Text = active ? "Pausar" : "Reanudar";
            _open.Enabled = _item.State == "Completada" && File.Exists(_item.FilePath);
            _folder.Enabled = !string.IsNullOrWhiteSpace(_item.FilePath);
            var canCancel = op is not null && (op.State == CoreWebView2DownloadState.InProgress
                || (op.State == CoreWebView2DownloadState.Interrupted && op.CanResume));
            _remove.Text = canCancel ? "Cancelar" : "Quitar";
        }

        private void ToggleDownload()
        {
            try
            {
                var op = _item.Operation;
                if (op is null) return;
                if (op.State == CoreWebView2DownloadState.InProgress) op.Pause();
                else if (op.State == CoreWebView2DownloadState.Interrupted && op.CanResume) op.Resume();
                RefreshData();
            }
            catch (Exception ex) { MessageBox.Show(FindForm(), ex.Message, "Descargas", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        private static string FormatDuration(TimeSpan duration)
        {
            if (duration.TotalDays >= 1) return $"{(int)duration.TotalDays} d restantes";
            if (duration.TotalHours >= 1) return $"{(int)duration.TotalHours} h restantes";
            if (duration.TotalMinutes >= 1) return $"{(int)duration.TotalMinutes} min restantes";
            return $"{Math.Max(1, (int)duration.TotalSeconds)} s restantes";
        }

        private static string FormatBytes(long bytes)
        {
            string[] units = ["B", "KB", "MB", "GB", "TB"];
            double value = Math.Max(0, bytes);
            var unit = 0;
            while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
            return value.ToString(unit == 0 ? "0" : "0.0") + " " + units[unit];
        }
    }

    private sealed class LibraryNavButton : Control
    {
        private readonly string _glyph;
        private readonly string _title;
        private readonly Color _surface;
        private readonly Color _text;
        private readonly Color _muted;
        private readonly Color _accent;
        private bool _selected;
        private bool _hovered;

        public LibraryNavButton(string glyph, string title, Color surface, Color text, Color muted, Color accent)
        {
            _glyph = glyph; _title = title; _surface = surface; _text = text; _muted = muted; _accent = accent;
            Height = 52;
            BackColor = surface;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = title;
            TabStop = true;
        }

        public void SetSelected(bool selected)
        {
            if (_selected == selected) return;
            _selected = selected;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(_surface);
            var bounds = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            if (_selected || _hovered)
            {
                var amount = _selected ? (_surface.GetBrightness() > 0.55f ? 0.11f : 0.19f) : 0.07f;
                var fillColor = Blend(_surface, _accent, amount);
                using var path = RoundedRect(bounds, 13);
                using var fill = new SolidBrush(fillColor);
                g.FillPath(fill, path);
                if (_selected)
                {
                    using var edge = new Pen(Color.FromArgb(60, _accent), 1f);
                    g.DrawPath(edge, path);
                }
            }
            if (_selected)
            {
                using var marker = new SolidBrush(_accent);
                using var markerPath = RoundedRect(new Rectangle(2, 12, 3, Height - 24), 2);
                g.FillPath(marker, markerPath);
            }
            if (Focused)
            {
                using var focusPen = new Pen(Color.FromArgb(150, _accent), 1f) { DashStyle = DashStyle.Dot };
                using var focusPath = RoundedRect(new Rectangle(4, 4, Math.Max(1, Width - 9), Math.Max(1, Height - 9)), 10);
                g.DrawPath(focusPen, focusPath);
            }
            var icon = new Rectangle(14, (Height - 30) / 2, 30, 30);
            using (var iconPath = RoundedRect(icon, 9))
            using (var iconFill = new SolidBrush(Color.FromArgb(_selected ? 48 : 24, _accent)))
                g.FillPath(iconFill, iconPath);
            using (var font = new Font("Segoe UI Symbol", _glyph == "G" ? 10.5f : 13f, FontStyle.Bold))
                TextRenderer.DrawText(g, _glyph, font, icon, _selected ? _accent : _muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            using (var titleFont = new Font("Segoe UI", 9.15f, _selected ? FontStyle.Bold : FontStyle.Regular))
                TextRenderer.DrawText(g, _title, titleFont, new Rectangle(56, 0, Math.Max(30, Width - 68), Height),
                    _selected ? _text : _muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                OnClick(EventArgs.Empty);
            }
        }

        private static Color Blend(Color a, Color b, float amount)
        {
            amount = Math.Clamp(amount, 0f, 1f);
            return Color.FromArgb((int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));
        }
        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90); path.CloseFigure();
            return path;
        }
    }

}

internal sealed class PasswordEditorDialog : Form
{
    private readonly TextBox _site = new();
    private readonly TextBox _username = new();
    private readonly TextBox _password = new();
    private readonly bool _light;
    private readonly Color _accent;
    private readonly Color _text;
    private readonly Color _muted;

    public PasswordEditorDialog(bool light, Color accent, Color text, Color muted, BrowserCredential? credential)
    {
        _light = light; _accent = accent; _text = text; _muted = muted;
        Text = "Guardar contraseña"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false; ClientSize = new Size(470, 350);
        BackColor = light ? Color.FromArgb(248, 247, 251) : Color.FromArgb(19, 20, 30); ForeColor = text;
        var title = new Label { Text = credential is null ? "Nueva contraseña" : "Editar contraseña", Location = new Point(24, 20), Size = new Size(400, 34), Font = new Font("Segoe UI", 15f, FontStyle.Bold), ForeColor = text };
        Controls.Add(title);
        AddField("Sitio web", _site, 68, credential?.Origin ?? "https://");
        AddField("Nombre de usuario o correo", _username, 132, credential?.Username ?? string.Empty);
        AddField("Contraseña", _password, 196, credential?.Password ?? string.Empty);
        _password.UseSystemPasswordChar = true;
        var show = new CheckBox { Text = "Mostrar contraseña", Location = new Point(26, 252), AutoSize = true, ForeColor = muted };
        show.CheckedChanged += (_, _) => _password.UseSystemPasswordChar = !show.Checked;
        Controls.Add(show);
        var cancel = MakeButton("Cancelar", false); cancel.Location = new Point(236, 298); cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var save = MakeButton("Guardar", true); save.Location = new Point(340, 298); save.Click += (_, _) => Save();
        Controls.Add(cancel); Controls.Add(save);
        AcceptButton = save; CancelButton = cancel;
    }

    public (string Origin, string Username, string Password)? Result { get; private set; }

    private void AddField(string label, TextBox box, int y, string value)
    {
        Controls.Add(new Label { Text = label, Location = new Point(26, y), Size = new Size(410, 18), ForeColor = _muted, Font = new Font("Segoe UI", 8f, FontStyle.Bold) });
        box.Text = value; box.Location = new Point(26, y + 21); box.Size = new Size(410, 30); box.Font = new Font("Segoe UI", 9f);
        box.BackColor = _light ? Color.White : Color.FromArgb(34, 35, 49); box.ForeColor = _text; box.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(box);
    }

    private void Save()
    {
        var site = _site.Text.Trim();
        if (!site.Contains("://", StringComparison.Ordinal)) site = "https://" + site;
        var origin = BrowserLibrary.NormalizeOrigin(site);
        if (origin.Length == 0 || string.IsNullOrWhiteSpace(_username.Text) || string.IsNullOrEmpty(_password.Text))
        {
            MessageBox.Show(this, "Introduce un sitio http/https, un usuario y una contraseña.", "Contraseñas", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Result = (origin, _username.Text.Trim(), _password.Text);
        DialogResult = DialogResult.OK;
        Close();
    }

    private Button MakeButton(string text, bool primary)
    {
        var button = new Button { Text = text, Size = new Size(96, 36), FlatStyle = FlatStyle.Flat, BackColor = primary ? _accent : (_light ? Color.FromArgb(235, 234, 242) : Color.FromArgb(38, 39, 53)), ForeColor = primary ? Color.White : _text, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }
}

internal sealed class AutofillEditorDialog : Form
{
    private readonly Dictionary<string, TextBox> _fields = new(StringComparer.Ordinal);
    private readonly bool _light;
    private readonly Color _accent;
    private readonly Color _text;
    private readonly Color _muted;
    private readonly AutofillProfile _profile;

    public AutofillEditorDialog(bool light, Color accent, Color text, Color muted, AutofillProfile? profile)
    {
        _light = light; _accent = accent; _text = text; _muted = muted;
        _profile = profile is null ? new AutofillProfile() : new AutofillProfile
        {
            Id = profile.Id, Name = profile.Name, Email = profile.Email, Phone = profile.Phone,
            Address = profile.Address, City = profile.City, Region = profile.Region, PostalCode = profile.PostalCode, Country = profile.Country
        };
        Text = "Perfil de autocompletado"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false; ClientSize = new Size(520, 600);
        BackColor = light ? Color.FromArgb(248, 247, 251) : Color.FromArgb(19, 20, 30); ForeColor = text;
        Controls.Add(new Label { Text = profile is null ? "Nuevo perfil" : "Editar perfil", Location = new Point(24, 18), Size = new Size(460, 34), Font = new Font("Segoe UI", 15f, FontStyle.Bold), ForeColor = text });
        AddField("Nombre completo", nameof(AutofillProfile.Name), _profile.Name, 68);
        AddField("Correo electrónico", nameof(AutofillProfile.Email), _profile.Email, 124);
        AddField("Teléfono", nameof(AutofillProfile.Phone), _profile.Phone, 180);
        AddField("Dirección", nameof(AutofillProfile.Address), _profile.Address, 236);
        AddField("Ciudad", nameof(AutofillProfile.City), _profile.City, 292);
        AddField("Provincia / región", nameof(AutofillProfile.Region), _profile.Region, 348);
        AddField("Código postal", nameof(AutofillProfile.PostalCode), _profile.PostalCode, 404);
        AddField("País", nameof(AutofillProfile.Country), _profile.Country, 460);
        var cancel = MakeButton("Cancelar", false); cancel.Location = new Point(250, 548); cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var save = MakeButton("Guardar perfil", true); save.Size = new Size(142, 36); save.Location = new Point(362, 548); save.Click += (_, _) => Save();
        Controls.Add(cancel); Controls.Add(save);
        AcceptButton = save; CancelButton = cancel;
    }

    public AutofillProfile? Result { get; private set; }

    private void AddField(string label, string key, string value, int y)
    {
        Controls.Add(new Label { Text = label, Location = new Point(26, y), Size = new Size(460, 17), ForeColor = _muted, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold) });
        var box = new TextBox { Text = value, Location = new Point(26, y + 19), Size = new Size(460, 29), Font = new Font("Segoe UI", 8.7f), BackColor = _light ? Color.White : Color.FromArgb(34, 35, 49), ForeColor = _text, BorderStyle = BorderStyle.FixedSingle };
        _fields[key] = box; Controls.Add(box);
    }

    private void Save()
    {
        _profile.Name = Value(nameof(AutofillProfile.Name)); _profile.Email = Value(nameof(AutofillProfile.Email));
        _profile.Phone = Value(nameof(AutofillProfile.Phone)); _profile.Address = Value(nameof(AutofillProfile.Address));
        _profile.City = Value(nameof(AutofillProfile.City)); _profile.Region = Value(nameof(AutofillProfile.Region));
        _profile.PostalCode = Value(nameof(AutofillProfile.PostalCode)); _profile.Country = Value(nameof(AutofillProfile.Country));
        if (new[] { _profile.Name, _profile.Email, _profile.Phone, _profile.Address, _profile.City, _profile.Region, _profile.PostalCode, _profile.Country }
            .All(string.IsNullOrWhiteSpace))
        {
            MessageBox.Show(this, "Añade al menos un dato de contacto o dirección.", "Autocompletar", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Result = _profile; DialogResult = DialogResult.OK; Close();
    }

    private string Value(string key) => _fields[key].Text.Trim();

    private Button MakeButton(string text, bool primary)
    {
        var button = new Button { Text = text, Size = new Size(96, 36), FlatStyle = FlatStyle.Flat, BackColor = primary ? _accent : (_light ? Color.FromArgb(235, 234, 242) : Color.FromArgb(38, 39, 53)), ForeColor = primary ? Color.White : _text, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
        button.FlatAppearance.BorderSize = 0; return button;
    }
}
