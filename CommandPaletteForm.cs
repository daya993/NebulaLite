using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NebulaLite;

internal sealed class CommandPaletteEntry
{
    public CommandPaletteEntry(string title, string subtitle, string keywords, Action execute)
    {
        Title = title;
        Subtitle = subtitle;
        Keywords = keywords;
        Execute = execute;
    }

    public string Title { get; }
    public string Subtitle { get; }
    public string Keywords { get; }
    public Action Execute { get; }
    public string SearchText => $"{Title} {Subtitle} {Keywords}";
}

/// <summary>A lightweight Spotlight-style command and tab switcher.</summary>
internal sealed class CommandPaletteForm : Form
{
    private readonly IReadOnlyList<CommandPaletteEntry> _commands;
    private readonly List<CommandPaletteEntry> _filtered = new();
    private readonly TextBox _query = new();
    private readonly ListBox _results = new();
    private readonly Color _background;
    private readonly Color _surface;
    private readonly Color _accent;
    private readonly Color _foreground;
    private readonly Color _muted;

    public CommandPaletteEntry? SelectedCommand { get; private set; }

    public CommandPaletteForm(IReadOnlyList<CommandPaletteEntry> commands,
        Color background, Color surface, Color accent, Color foreground, Color muted)
    {
        _commands = commands;
        _background = background;
        _surface = surface;
        _accent = accent;
        _foreground = foreground;
        _muted = muted;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        KeyPreview = true;
        ClientSize = new Size(760, 600);
        MinimumSize = new Size(600, 460);
        BackColor = _background;
        Font = new Font("Segoe UI", 9.25f);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(1),
            BackColor = _background,
            Margin = Padding.Empty
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = _background, Padding = new Padding(26, 0, 20, 0) };
        header.Paint += (_, e) =>
        {
            if (header.Width < 2 || header.Height < 2) return;
            using var glow = new LinearGradientBrush(header.ClientRectangle,
                Color.FromArgb(34, _accent), Color.FromArgb(0, _accent), 0f);
            e.Graphics.FillRectangle(glow, header.ClientRectangle);
            using var rule = new Pen(Color.FromArgb(45, _muted));
            e.Graphics.DrawLine(rule, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        header.MouseDown += DragWindow;
        var mark = new Label
        {
            Text = "✦", Dock = DockStyle.Left, Width = 30,
            ForeColor = _accent, BackColor = Color.Transparent,
            Font = new Font("Segoe UI Symbol", 17f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var title = new Label
        {
            Text = "NÉBULA  /  PALETA DE COMANDOS",
            Dock = DockStyle.Fill,
            ForeColor = _foreground,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9.4f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var hint = new Label
        {
            Text = "ESC",
            Dock = DockStyle.Right,
            Width = 42,
            ForeColor = _muted,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        };
        header.Controls.Add(title);
        header.Controls.Add(hint);
        header.Controls.Add(mark);
        root.Controls.Add(header, 0, 0);

        var searchHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _surface,
            Margin = new Padding(24, 4, 24, 12),
            Padding = new Padding(16, 5, 14, 5)
        };
        void ApplySearchRegion()
        {
            if (searchHost.Width < 4 || searchHost.Height < 4) return;
            var oldRegion = searchHost.Region;
            using var path = RoundedPath(new Rectangle(0, 0, searchHost.Width, searchHost.Height), 16);
            searchHost.Region = new Region(path);
            oldRegion?.Dispose();
        }
        searchHost.Resize += (_, _) => ApplySearchRegion();
        searchHost.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var fill = new SolidBrush(_surface);
            using var pen = new Pen(Color.FromArgb(130, _accent), 1f);
            using var outer = RoundedPath(new Rectangle(0, 0, searchHost.Width - 1, searchHost.Height - 1), 16);
            e.Graphics.FillPath(fill, outer);
            using var path = RoundedPath(new Rectangle(0, 0, searchHost.Width - 1, searchHost.Height - 1), 16);
            e.Graphics.DrawPath(pen, path);
        };
        var searchGlyph = new Label
        {
            Text = "⌕", Dock = DockStyle.Left, Width = 28,
            ForeColor = _accent, BackColor = Color.Transparent,
            Font = new Font("Segoe UI Symbol", 17f),
            TextAlign = ContentAlignment.MiddleCenter
        };
        _query.Dock = DockStyle.Fill;
        _query.BorderStyle = BorderStyle.None;
        _query.BackColor = _surface;
        _query.ForeColor = _foreground;
        _query.Font = new Font("Segoe UI", 12f);
        _query.PlaceholderText = "Buscar comandos, pestañas o marcadores…";
        _query.Margin = Padding.Empty;
        _query.TextChanged += (_, _) => RefreshResults();
        searchHost.Controls.Add(_query);
        searchHost.Controls.Add(searchGlyph);
        ApplySearchRegion();
        root.Controls.Add(searchHost, 0, 1);

        var listHost = new Panel { Dock = DockStyle.Fill, BackColor = _background, Padding = new Padding(20, 0, 20, 4) };
        _results.Dock = DockStyle.Fill;
        _results.BorderStyle = BorderStyle.None;
        _results.DrawMode = DrawMode.OwnerDrawFixed;
        _results.ItemHeight = 68;
        _results.IntegralHeight = false;
        _results.BackColor = _background;
        _results.ForeColor = _foreground;
        _results.Font = new Font("Segoe UI", 9f);
        _results.HorizontalScrollbar = false;
        _results.DrawItem += DrawResult;
        _results.MouseDoubleClick += (_, _) => AcceptSelection();
        listHost.Controls.Add(_results);
        root.Controls.Add(listHost, 0, 2);

        var footer = new Panel { Dock = DockStyle.Fill, BackColor = _background, Padding = new Padding(26, 0, 26, 0) };
        var footerLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Color.FromArgb(45, _muted) };
        var footerText = new Label
        {
            Text = "↑ ↓  Navegar     ENTER  Abrir     ESC  Cerrar",
            Dock = DockStyle.Fill,
            ForeColor = _muted,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8f),
            TextAlign = ContentAlignment.MiddleLeft
        };
        footer.Controls.Add(footerText);
        footer.Controls.Add(footerLine);
        root.Controls.Add(footer, 0, 3);

        KeyDown += PaletteKeyDown;
        Shown += (_, _) => { _query.Focus(); RefreshResults(); };
        Resize += (_, _) => ApplyRoundedRegion();
        ApplyRoundedRegion();
    }

    private void RefreshResults()
    {
        var query = _query.Text.Trim();
        IEnumerable<CommandPaletteEntry> results = _commands;
        if (query.Length > 0)
            results = results.Where(item => item.SearchText.Contains(query, StringComparison.OrdinalIgnoreCase));

        _filtered.Clear();
        _filtered.AddRange(results.Take(80));
        _results.BeginUpdate();
        _results.Items.Clear();
        foreach (var item in _filtered) _results.Items.Add(item.Title);
        if (_filtered.Count == 0) _results.Items.Add("Sin resultados");
        _results.EndUpdate();
        if (_results.Items.Count > 0) _results.SelectedIndex = 0;
        _results.Invalidate();
    }

    private void DrawResult(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var g = e.Graphics;
        if (e.Index >= _filtered.Count)
        {
            using var emptyFont = new Font("Segoe UI", 9f);
            TextRenderer.DrawText(g, "No hay coincidencias. Prueba otra búsqueda.", emptyFont, e.Bounds,
                _muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            return;
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        var bounds = Rectangle.Inflate(e.Bounds, -4, -3);
        if (selected)
        {
            using var path = RoundedPath(bounds, 13);
            using var fill = new SolidBrush(Color.FromArgb(42, _accent));
            g.FillPath(fill, path);
            using var edge = new Pen(Color.FromArgb(75, _accent), 1f);
            g.DrawPath(edge, path);
        }

        var entry = _filtered[e.Index];
        var marker = new Rectangle(bounds.X + 12, bounds.Y + 15, 30, 30);
        using (var markerPath = RoundedPath(marker, 9))
        using (var markerBrush = new SolidBrush(Color.FromArgb(38, _accent)))
            g.FillPath(markerBrush, markerPath);
        using (var glyphFont = new Font("Segoe UI Symbol", 12f, FontStyle.Bold))
            TextRenderer.DrawText(g, "↗", glyphFont, marker, _accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        var textRect = new Rectangle(bounds.X + 54, bounds.Y + 7, bounds.Width - 68, 24);
        using (var titleFont = new Font("Segoe UI", 9.8f, selected ? FontStyle.Bold : FontStyle.Regular))
            TextRenderer.DrawText(g, entry.Title, titleFont, textRect, _foreground,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        var subRect = new Rectangle(bounds.X + 54, bounds.Y + 31, bounds.Width - 68, 20);
        using (var subtitleFont = new Font("Segoe UI", 8.2f))
            TextRenderer.DrawText(g, entry.Subtitle, subtitleFont, subRect, _muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    private void PaletteKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.SuppressKeyPress = true;
            DialogResult = DialogResult.Cancel;
            Close();
        }
        else if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            AcceptSelection();
        }
        else if (e.KeyCode == Keys.Down)
        {
            e.SuppressKeyPress = true;
            if (_filtered.Count > 0) _results.SelectedIndex = Math.Min(_filtered.Count - 1, Math.Max(0, _results.SelectedIndex) + 1);
        }
        else if (e.KeyCode == Keys.Up)
        {
            e.SuppressKeyPress = true;
            if (_filtered.Count > 0) _results.SelectedIndex = Math.Max(0, _results.SelectedIndex - 1);
        }
    }

    private void AcceptSelection()
    {
        var index = _results.SelectedIndex;
        if (index < 0 || index >= _filtered.Count) return;
        SelectedCommand = _filtered[index];
        DialogResult = DialogResult.OK;
        Close();
    }

    private void ApplyRoundedRegion()
    {
        if (Width < 4 || Height < 4) return;
        using var path = RoundedPath(new Rectangle(0, 0, Width, Height), 18);
        var previous = Region;
        Region = new Region(path);
        previous?.Dispose();
    }

    private static GraphicsPath RoundedPath(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private void DragWindow(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero);
    }

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
