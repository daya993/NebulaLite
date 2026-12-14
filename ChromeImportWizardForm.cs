namespace NebulaLite;

/// <summary>Compact profile and data-type selection wizard for importing Chrome data.</summary>
internal sealed class ChromeImportWizardForm : Form
{
    private readonly IReadOnlyList<ChromeProfileInfo> _profiles;
    private readonly Color _accent;
    private readonly Color _text;
    private readonly Color _muted;
    private readonly Color _surface;
    private readonly Color _raised;
    private readonly ComboBox _profilePicker = new();
    private readonly CheckBox _bookmarks = new();
    private readonly CheckBox _history = new();
    private readonly CheckBox _autofill = new();
    private readonly CheckBox _settings = new();
    private readonly Label _profileDetails = new();

    public ChromeImportWizardForm(IReadOnlyList<ChromeProfileInfo> profiles, bool light, Color accent, Color text, Color muted)
    {
        _profiles = profiles;
        _accent = accent;
        _text = text;
        _muted = muted;
        _surface = light ? Color.FromArgb(248, 248, 252) : Color.FromArgb(12, 13, 20);
        _raised = light ? Color.White : Color.FromArgb(25, 26, 39);

        Text = "Importar datos de Chrome";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(620, 720);
        MinimumSize = new Size(620, 720);
        BackColor = _surface;
        ForeColor = _text;

        BuildUi();
        UpdateProfileDetails();
    }

    public ChromeProfileInfo? SelectedProfile => _profilePicker.SelectedItem as ChromeProfileInfo;
    public bool ImportBookmarks => _bookmarks.Checked;
    public bool ImportHistory => _history.Checked;
    public bool ImportAutofill => _autofill.Checked;
    public bool ImportSettings => _settings.Checked;

    private void BuildUi()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 142, BackColor = _raised, Padding = new Padding(30, 22, 30, 18) };
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(30, _accent));
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        header.Controls.Add(new Label
        {
            Text = "Importar desde Google Chrome", Location = new Point(28, 19), Size = new Size(550, 40),
            Font = new Font("Segoe UI Variable Display", 18f, FontStyle.Bold), ForeColor = _text, BackColor = Color.Transparent
        });
        header.Controls.Add(new Label
        {
            Text = "Usa el perfil local de Chrome. Si la sincronización está activa, incluirá los datos que Chrome ya descargó en este equipo. Cierra Chrome antes de importar para una copia más consistente.",
            Location = new Point(30, 66), Size = new Size(550, 56), Font = new Font("Segoe UI", 9f),
            ForeColor = _muted, BackColor = Color.Transparent
        });
        Controls.Add(header);

        var profileTitle = MakeLabel("01  /  ELIGE UN PERFIL", 30, 164, 550, 22, true);
        Controls.Add(profileTitle);
        _profilePicker.DropDownStyle = ComboBoxStyle.DropDownList;
        _profilePicker.Location = new Point(30, 193);
        _profilePicker.Size = new Size(560, 38);
        _profilePicker.Font = new Font("Segoe UI", 9.5f);
        _profilePicker.BackColor = _raised;
        _profilePicker.ForeColor = _text;
        foreach (var profile in _profiles) _profilePicker.Items.Add(profile);
        _profilePicker.DisplayMember = nameof(ChromeProfileInfo.DisplayName);
        if (_profilePicker.Items.Count > 0) _profilePicker.SelectedIndex = 0;
        _profilePicker.SelectedIndexChanged += (_, _) => UpdateProfileDetails();
        Controls.Add(_profilePicker);

        _profileDetails.Location = new Point(32, 237);
        _profileDetails.Size = new Size(555, 34);
        _profileDetails.Font = new Font("Segoe UI", 8f);
        _profileDetails.ForeColor = _muted;
        Controls.Add(_profileDetails);

        Controls.Add(MakeLabel("02  /  QUÉ QUIERES IMPORTAR", 30, 282, 550, 22, true));
        AddDataCheck(_bookmarks, "Marcadores", "Favoritos y carpetas de Chrome.", 316, true);
        AddDataCheck(_history, "Historial", "Páginas visitadas y fechas de visita.", 382, true);
        AddDataCheck(_autofill, "Direcciones y autocompletado", "Nombre, correo, teléfono y dirección guardados.", 448, true);
        AddDataCheck(_settings, "Buscador y página de inicio", "Importa el buscador conocido y la página de inicio de Chrome.", 514, true);

        Controls.Add(new Label
        {
            Text = "Contraseñas: impórtalas aparte desde el CSV de Google Password Manager. Chrome protege su almacén y Nébula no extrae ni descifra esa base de datos. Pagos, extensiones y sesiones no se copian.",
            Location = new Point(32, 584), Size = new Size(555, 46), Font = new Font("Segoe UI", 7.8f),
            ForeColor = _muted, BackColor = Color.Transparent
        });

        var cancel = MakeButton("Cancelar", false);
        cancel.Location = new Point(374, 660);
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var import = MakeButton("Importar datos", true);
        import.Location = new Point(478, 660);
        import.Size = new Size(112, 38);
        import.Click += (_, _) => ConfirmSelection();
        Controls.Add(cancel);
        Controls.Add(import);
        AcceptButton = import;
        CancelButton = cancel;
    }

    private void AddDataCheck(CheckBox check, string title, string description, int y, bool enabled)
    {
        var card = new Panel { Location = new Point(30, y), Size = new Size(560, 58), BackColor = _raised };
        card.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            const int radius = 12; var d = radius * 2;
            path.AddArc(0, 0, d, d, 180, 90); path.AddArc(card.Width - d - 1, 0, d, d, 270, 90);
            path.AddArc(card.Width - d - 1, card.Height - d - 1, d, d, 0, 90); path.AddArc(0, card.Height - d - 1, d, d, 90, 90); path.CloseFigure();
            using var pen = new Pen(Color.FromArgb(55, _accent));
            using var fill = new SolidBrush(_raised);
            e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(pen, path);
        };
        using (var clipPath = new System.Drawing.Drawing2D.GraphicsPath())
        {
            const int radius = 12; var d = radius * 2;
            clipPath.AddArc(0, 0, d, d, 180, 90);
            clipPath.AddArc(card.Width - d - 1, 0, d, d, 270, 90);
            clipPath.AddArc(card.Width - d - 1, card.Height - d - 1, d, d, 0, 90);
            clipPath.AddArc(0, card.Height - d - 1, d, d, 90, 90);
            clipPath.CloseFigure();
            card.Region = new Region(clipPath);
        }
        check.Text = title;
        check.Checked = enabled;
        check.AutoSize = false;
        check.Location = new Point(14, 8);
        check.Size = new Size(300, 22);
        check.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
        check.ForeColor = _text;
        check.BackColor = Color.Transparent;
        check.Enabled = enabled;
        check.Cursor = Cursors.Hand;
        card.Controls.Add(check);
        card.Controls.Add(new Label
        {
            Text = description, Location = new Point(34, 31), Size = new Size(510, 18),
            Font = new Font("Segoe UI", 7.6f), ForeColor = _muted, BackColor = Color.Transparent
        });
        Controls.Add(card);
    }

    private void UpdateProfileDetails()
    {
        if (SelectedProfile is not { } profile) return;
        var available = new List<string>();
        if (profile.HasBookmarks) available.Add("marcadores");
        if (profile.HasHistory) available.Add("historial");
        if (profile.HasAutofill) available.Add("autocompletado");
        if (profile.HasPreferences) available.Add("ajustes básicos");
        _profileDetails.Text = available.Count == 0
            ? "No se detectaron datos compatibles en este perfil."
            : "Datos detectados: " + string.Join(" · ", available);
        _bookmarks.Enabled = profile.HasBookmarks;
        _history.Enabled = profile.HasHistory;
        _autofill.Enabled = profile.HasAutofill;
        _settings.Enabled = profile.HasPreferences;
        if (!profile.HasBookmarks) _bookmarks.Checked = false;
        if (!profile.HasHistory) _history.Checked = false;
        if (!profile.HasAutofill) _autofill.Checked = false;
        if (!profile.HasPreferences) _settings.Checked = false;
    }

    private void ConfirmSelection()
    {
        if (SelectedProfile is null)
        {
            MessageBox.Show(this, "Selecciona un perfil de Chrome.", "Importar desde Chrome", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!_bookmarks.Checked && !_history.Checked && !_autofill.Checked && !_settings.Checked)
        {
            MessageBox.Show(this, "Selecciona al menos un tipo de dato.", "Importar desde Chrome", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        DialogResult = DialogResult.OK;
        Close();
    }

    private Label MakeLabel(string value, int x, int y, int width, int height, bool strong)
        => new() { Text = value, Location = new Point(x, y), Size = new Size(width, height), ForeColor = _muted, Font = new Font("Segoe UI", strong ? 8f : 8.5f, strong ? FontStyle.Bold : FontStyle.Regular), BackColor = Color.Transparent };

    private Button MakeButton(string value, bool primary)
    {
        var button = new Button
        {
            Text = value, Location = Point.Empty, Size = new Size(96, 36), FlatStyle = FlatStyle.Flat,
            BackColor = primary ? _accent : _raised,
            ForeColor = primary ? Color.White : _text,
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold), Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }
}
