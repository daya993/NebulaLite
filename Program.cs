using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace NebulaLite;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            CrashLogger.Error("WINFORMS", e.Exception.ToString());
            try
            {
                MessageBox.Show(
                    "Nébula encontró un error inesperado. Se guardó un registro para poder identificar la causa:\n\n" + CrashLogger.LogPath + "\n\nPuedes intentar continuar, pero si la ventana no responde, ciérrala y comparte el registro.",
                    "Nébula Lite · Error inesperado", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            CrashLogger.Fatal("UNHANDLED", e.ExceptionObject?.ToString() ?? "Unknown unhandled exception");

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            CrashLogger.Error("UNOBSERVED_TASK", e.Exception.ToString());
            e.SetObserved();
        };

        AppDomain.CurrentDomain.ProcessExit += (_, _) => CrashLogger.Info("APP", "ProcessExit received.");
        CrashLogger.Info("APP", $"Starting Nebula Lite {Assembly.GetExecutingAssembly().GetName().Version}; .NET {Environment.Version}; OS={Environment.OSVersion.Platform}; 64bitProcess={Environment.Is64BitProcess}; PID={Environment.ProcessId}.");
        CrashLogger.Info("LOGGING", $"Diagnostic logging enabled. Active log: {CrashLogger.LogPath}; max file size: {CrashLogger.MaxFileBytes / (1024 * 1024)} MiB; retained archives: {CrashLogger.MaxArchivedFiles}.");

        ApplicationConfiguration.Initialize();
        BrowserRegistration.RegisterForCurrentUser();
        var startupTarget = BrowserRegistration.GetStartupTarget(args);
        var mainForm = new MainForm(startupTarget);
        var settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NebulaLite", "settings.json");
        var showStartupAnimation = BrowserSettings.Load(settingsPath).ShowStartupAnimation;

        if (showStartupAnimation)
        {
            var splash = new StartupSplashForm();
            mainForm.Shown += (_, _) =>
            {
                try
                {
                    // Keep the browser hidden behind the intro while WebView2 begins
                    // its normal asynchronous initialization on the UI thread.
                    mainForm.Opacity = 0;
                    splash.ShowFor(mainForm, () =>
                    {
                        try
                        {
                            if (!mainForm.IsDisposed)
                            {
                                mainForm.Opacity = 1;
                                mainForm.Activate();
                            }
                        }
                        catch (Exception ex)
                        {
                            CrashLogger.Warning("STARTUP_ANIMATION", "Could not restore browser opacity: " + ex.Message);
                        }
                    });
                }
                catch (Exception ex)
                {
                    CrashLogger.Warning("STARTUP_ANIMATION", "Startup animation failed; showing browser normally: " + ex);
                    try { mainForm.Opacity = 1; } catch { }
                    try { splash.Dispose(); } catch { }
                }
            };
            mainForm.FormClosed += (_, _) =>
            {
                try { if (!splash.IsDisposed) splash.Dispose(); } catch { }
            };
        }

        Application.Run(mainForm);
    }
}

/// <summary>
/// Small, dependency-free diagnostics logger. It is deliberately fail-safe:
/// logging failures must never interrupt browser activity.
/// </summary>
internal static class CrashLogger
{
    private static readonly object Sync = new();
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NebulaLite");
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    public const long MaxFileBytes = 4L * 1024 * 1024;
    public const int MaxArchivedFiles = 10;
    public static string LogPath => Path.Combine(Folder, "diagnostics.log");
    public static string LogDirectory => Folder;

    // Compatibility entry point for existing call sites. New call sites should
    // prefer Info/Warning/Error so the log severity is explicit.
    public static void Write(string category, string details) => Append("INFO", category, details);
    public static void Debug(string category, string details) => Append("DEBUG", category, details);
    public static void Info(string category, string details) => Append("INFO", category, details);
    public static void Warning(string category, string details) => Append("WARN", category, details);
    public static void Error(string category, string details) => Append("ERROR", category, details);
    public static void Fatal(string category, string details) => Append("FATAL", category, details);

    public static void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            Process.Start(new ProcessStartInfo(Folder) { UseShellExecute = true });
        }
        catch (Exception ex) { Error("LOGGING", "Could not open diagnostics folder: " + ex.Message); }
    }

    private static void Append(string level, string category, string details)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var safeCategory = string.IsNullOrWhiteSpace(category) ? "GENERAL" : category.Trim().Replace(']', ')').Replace('[', '(');
            var safeDetails = Redact(details ?? string.Empty);
            if (safeDetails.Length > 64 * 1024) safeDetails = safeDetails[..(64 * 1024)] + " …[truncated]";
            var entry = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}] [{level}] [{safeCategory}] {safeDetails}{Environment.NewLine}{Environment.NewLine}";
            lock (Sync)
            {
                RotateIfNeeded(Encoding.UTF8.GetByteCount(entry));
                File.AppendAllText(LogPath, entry, Utf8NoBom);
                PruneArchives();
            }
        }
        catch { /* Diagnostics must never crash the browser. */ }
    }

    private static void RotateIfNeeded(long nextEntryBytes)
    {
        try
        {
            var info = new FileInfo(LogPath);
            if (!info.Exists || info.Length + nextEntryBytes <= MaxFileBytes) return;
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            var archive = Path.Combine(Folder, $"diagnostics-{stamp}.log");
            var suffix = 1;
            while (File.Exists(archive))
                archive = Path.Combine(Folder, $"diagnostics-{stamp}-{suffix++}.log");
            File.Move(LogPath, archive);
        }
        catch { /* Keep the active file writable even if archival fails. */ }
    }

    private static void PruneArchives()
    {
        try
        {
            var archives = new DirectoryInfo(Folder).GetFiles("diagnostics-*.log")
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ToArray();
            foreach (var old in archives.Skip(MaxArchivedFiles))
            {
                try { old.Delete(); } catch { }
            }
        }
        catch { }
    }

    private static string Redact(string value)
    {
        // Remove query strings/fragments from URLs and common secret-bearing fields.
        value = Regex.Replace(value, @"https?://[^\s""'<>]+", match =>
        {
            if (!Uri.TryCreate(match.Value, UriKind.Absolute, out var uri)) return "[url-redacted]";
            // Keep only the public origin/path; never leave credentials in URL authority.
            var port = uri.IsDefaultPort ? string.Empty : ":" + uri.Port;
            return $"{uri.Scheme}://{uri.Host}{port}{uri.AbsolutePath}";
        }, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        value = Regex.Replace(value,
            @"(?i)\b(password|passwd|access_token|refresh_token|id_token|authorization|client_secret)\b\s*[:=]\s*([^\s;,]+)",
            "$1=[redacted]", RegexOptions.CultureInvariant);
        return value;
    }
}
