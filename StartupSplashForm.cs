using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NebulaLite;

/// <summary>
/// A short, self-contained startup splash. It uses native GDI+ drawing so the
/// intro does not need to initialize WebView2, load remote assets, or block the
/// browser's asynchronous startup work.
/// </summary>
internal sealed class StartupSplashForm : Form
{
    private const int IntroDurationMs = 2380;
    private readonly System.Windows.Forms.Timer _frameTimer = new() { Interval = 16 };
    private readonly Stopwatch _clock = new();
    private readonly Color _accent = Color.FromArgb(164, 132, 255);
    private Action? _completed;
    private bool _finishing;

    private static readonly (float X, float Y, float Size, float Phase)[] Stars =
    {
        (0.12f, 0.18f, 1.7f, 0.2f), (0.22f, 0.31f, 1.2f, 1.1f),
        (0.79f, 0.19f, 1.6f, 2.0f), (0.88f, 0.34f, 1.1f, 0.8f),
        (0.16f, 0.72f, 1.2f, 2.5f), (0.82f, 0.75f, 1.8f, 1.6f),
        (0.68f, 0.12f, 1.0f, 0.5f), (0.31f, 0.82f, 1.4f, 2.9f),
        (0.92f, 0.62f, 1.0f, 1.9f), (0.08f, 0.48f, 1.0f, 0.3f),
        (0.43f, 0.13f, 1.1f, 2.2f), (0.57f, 0.84f, 1.3f, 0.9f)
    };

    public StartupSplashForm()
    {
        Text = "Nébula Lite · Inicio";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        ShowIcon = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(580, 360);
        BackColor = Color.FromArgb(11, 10, 18);
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        using (var rounded = CreateRoundedPath(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), 22))
            Region = new Region(rounded);
        _frameTimer.Tick += (_, _) => AdvanceFrame();
        FormClosing += (_, _) =>
        {
            // Alt+F4 or an owner shutdown must never leave the browser hidden.
            if (_finishing) return;
            _finishing = true;
            try { _frameTimer.Stop(); } catch { }
            _clock.Stop();
            var callback = _completed;
            _completed = null;
            try { callback?.Invoke(); } catch { }
        };
        FormClosed += (_, _) =>
        {
            try { _frameTimer.Stop(); _frameTimer.Dispose(); } catch { }
            _clock.Stop();
        };
    }

    public void ShowFor(Form owner, Action completed)
    {
        _completed = completed;
        try
        {
            StartPosition = FormStartPosition.CenterParent;
            Opacity = 0;
            Show(owner);
            BringToFront();
            Activate();
            _clock.Restart();
            _frameTimer.Start();
            CrashLogger.Info("STARTUP_ANIMATION", "Nebula splash animation started.");
        }
        catch (Exception ex)
        {
            CrashLogger.Warning("STARTUP_ANIMATION", "Could not display splash; continuing without it: " + ex.Message);
            Complete();
        }
    }

    private void AdvanceFrame()
    {
        if (_finishing || IsDisposed) return;
        var elapsed = _clock.ElapsedMilliseconds;
        if (elapsed < 260)
        {
            var t = EaseOutCubic(elapsed / 260f);
            Opacity = Math.Clamp(t, 0, 1);
        }
        else if (elapsed < IntroDurationMs - 250)
        {
            Opacity = 1;
        }
        else
        {
            var t = Math.Clamp((elapsed - (IntroDurationMs - 250)) / 250f, 0, 1);
            Opacity = 1 - EaseInCubic(t);
        }

        Invalidate();
        if (elapsed >= IntroDurationMs) Complete();
    }

    private void Complete()
    {
        if (_finishing) return;
        _finishing = true;
        _clock.Stop();
        try { _frameTimer.Stop(); } catch { }
        var callback = _completed;
        _completed = null;
        try { if (!IsDisposed) Close(); } catch { }
        try { callback?.Invoke(); }
        catch (Exception ex) { CrashLogger.Warning("STARTUP_ANIMATION", "Could not reveal browser window cleanly: " + ex.Message); }
        CrashLogger.Info("STARTUP_ANIMATION", "Nebula splash animation completed.");
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        if (ClientSize.Width < 10 || ClientSize.Height < 10) return;
        var elapsed = _clock.ElapsedMilliseconds;
        var time = elapsed / 1000f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using (var background = new LinearGradientBrush(ClientRectangle,
                   Color.FromArgb(15, 13, 26), Color.FromArgb(9, 10, 17), 90f))
            g.FillRectangle(background, ClientRectangle);

        // Soft purple atmospheric glow behind the mark.
        var pulse = 0.88f + 0.12f * MathF.Sin(time * 2.8f);
        var glowRect = new RectangleF(ClientSize.Width / 2f - 175 * pulse, 8,
            350 * pulse, 280 * pulse);
        using (var glowPath = new GraphicsPath())
        {
            glowPath.AddEllipse(glowRect);
            using var glow = new PathGradientBrush(glowPath)
            {
                CenterColor = Color.FromArgb(54, _accent),
                SurroundColors = new[] { Color.FromArgb(0, _accent) }
            };
            g.FillEllipse(glow, glowRect);
        }

        // Quiet star particles add depth without making startup visually noisy.
        foreach (var star in Stars)
        {
            var twinkle = 0.22f + 0.45f * (0.5f + 0.5f * MathF.Sin(time * 2.1f + star.Phase));
            using var starBrush = new SolidBrush(Color.FromArgb((int)(255 * twinkle), 190, 176, 255));
            var x = star.X * ClientSize.Width;
            var y = star.Y * ClientSize.Height;
            g.FillEllipse(starBrush, x, y, star.Size, star.Size);
        }

        var appear = EaseOutBack(Math.Clamp(elapsed / 780f, 0, 1));
        var cx = ClientSize.Width / 2f;
        var cy = 119f;
        var logoSize = 66f * appear;
        if (logoSize > 1)
        {
            // Two orbital rings and an animated trace form a distinct Nebula mark.
            var ringAlpha = (int)(150 * Math.Clamp(appear, 0, 1));
            using (var ringPen = new Pen(Color.FromArgb(ringAlpha, 173, 145, 255), 1.15f))
            using (var ringDim = new Pen(Color.FromArgb(52, 173, 145, 255), 1f))
            {
                var ringRect = new RectangleF(cx - 51 * appear, cy - 51 * appear, 102 * appear, 102 * appear);
                g.DrawEllipse(ringDim, ringRect);
                var state = g.Save();
                g.TranslateTransform(cx, cy);
                g.RotateTransform(time * 52f);
                g.DrawArc(ringPen, -58 * appear, -35 * appear, 116 * appear, 70 * appear, 205, 245);
                g.Restore(state);
                using var tracePen = new Pen(Color.FromArgb(220, _accent), 2.2f);
                tracePen.StartCap = LineCap.Round;
                tracePen.EndCap = LineCap.Round;
                var traceSweep = Math.Min(300f, Math.Clamp(elapsed / 950f, 0, 1) * 330f);
                g.DrawArc(tracePen, cx - 46 * appear, cy - 46 * appear,
                    92 * appear, 92 * appear, -110 + time * 36f, traceSweep);
            }

            var markRect = new RectangleF(cx - logoSize / 2f, cy - logoSize / 2f, logoSize, logoSize);
            using (var markPath = CreateRoundedPath(Rectangle.Round(markRect), Math.Max(8, (int)(17 * appear))))
            using (var markFill = new LinearGradientBrush(markRect,
                       Color.FromArgb(65, 132, 103, 230), Color.FromArgb(22, 85, 66, 150), 135f))
            using (var markBorder = new Pen(Color.FromArgb(195, 173, 145, 255), 1.1f))
            {
                g.FillPath(markFill, markPath);
                g.DrawPath(markBorder, markPath);
            }

            var starScale = 0.78f + 0.08f * MathF.Sin(time * 3.2f);
            using var starFont = new Font("Segoe UI Symbol", 30f * appear * starScale, FontStyle.Regular, GraphicsUnit.Pixel);
            using var starBrush = new SolidBrush(Color.FromArgb(255, 223, 213, 255));
            using var starFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("✦", starFont, starBrush, new RectangleF(cx - 29 * appear, cy - 29 * appear,
                58 * appear, 58 * appear), starFormat);
        }

        var titleAlpha = (int)(255 * EaseOutCubic(Math.Clamp((elapsed - 360) / 560f, 0, 1)));
        if (titleAlpha > 0)
        {
            var slide = (1f - EaseOutCubic(Math.Clamp((elapsed - 360) / 560f, 0, 1))) * 9f;
            using var titleFont = new Font("Segoe UI Semibold", 20f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var titleBrush = new SolidBrush(Color.FromArgb(titleAlpha, 246, 242, 255));
            using var titleFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("N É B U L A", titleFont, titleBrush,
                new RectangleF(0, 192 + slide, ClientSize.Width, 35), titleFormat);

            var taglineAlpha = (int)(titleAlpha * Math.Clamp((elapsed - 750) / 520f, 0, 1));
            using var taglineFont = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Pixel);
            using var taglineBrush = new SolidBrush(Color.FromArgb(taglineAlpha, 169, 163, 190));
            g.DrawString("TU ESPACIO  ·  TU NAVEGADOR", taglineFont, taglineBrush,
                new RectangleF(0, 229 + slide * 0.35f, ClientSize.Width, 22), titleFormat);
        }

        // Minimal loading line with a soft glow and a short status caption.
        var barWidth = 164f;
        var barX = (ClientSize.Width - barWidth) / 2f;
        var barY = 292f;
        using (var track = new SolidBrush(Color.FromArgb(55, 144, 129, 183)))
            FillPill(g, track, new RectangleF(barX, barY, barWidth, 3));
        var progress = Math.Clamp(elapsed / (float)IntroDurationMs, 0, 1);
        var fillWidth = Math.Max(3, barWidth * progress);
        using (var fill = new LinearGradientBrush(new RectangleF(barX, barY, Math.Max(3, fillWidth), 3),
                   Color.FromArgb(115, 91, 205), Color.FromArgb(190, 157, 255), 0f))
            FillPill(g, fill, new RectangleF(barX, barY, fillWidth, 3));

        using var statusFont = new Font("Segoe UI", 7.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var statusBrush = new SolidBrush(Color.FromArgb(130, 173, 165, 195));
        using var statusFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("INICIANDO TU ESPACIO", statusFont, statusBrush,
            new RectangleF(0, 303, ClientSize.Width, 18), statusFormat);
    }

    private static void FillPill(Graphics g, Brush brush, RectangleF rect)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        using var path = new GraphicsPath();
        var d = Math.Min(rect.Height, rect.Width);
        path.AddArc(rect.X, rect.Y, d, d, 90, 180);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 180);
        path.CloseFigure();
        g.FillPath(brush, path);
    }

    private static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Max(2, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static float EaseOutCubic(float t) => 1f - MathF.Pow(1f - Math.Clamp(t, 0, 1), 3f);
    private static float EaseInCubic(float t) => MathF.Pow(Math.Clamp(t, 0, 1), 3f);
    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        var x = Math.Clamp(t, 0, 1) - 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
    }
}
