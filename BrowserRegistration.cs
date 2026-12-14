using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;

namespace NebulaLite;

/// <summary>
/// Registers this unpackaged Win32 browser for the current Windows user.
/// Windows still requires the user to choose it in Settings before it becomes
/// the default browser; this class deliberately never writes UserChoice.
/// </summary>
internal static class BrowserRegistration
{
    private const string StartMenuInternetPath = @"Software\Clients\StartMenuInternet\NebulaLite";
    private const string CapabilitiesPath = StartMenuInternetPath + @"\Capabilities";
    private const string UrlProgId = "NebulaLiteURL";
    private const string HtmlProgId = "NebulaLiteHTML";
    private const uint ShcneAssocChanged = 0x08000000;
    private const uint ShcnfIdList = 0x0000;

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    public static void RegisterForCurrentUser()
    {
        if (!OperatingSystem.IsWindows()) return;

        try
        {
            var executablePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
                throw new InvalidOperationException("No se pudo determinar la ruta del ejecutable de Nébula.");

            executablePath = Path.GetFullPath(executablePath);
            var quotedExecutable = Quote(executablePath);

            using (var app = Registry.CurrentUser.CreateSubKey(StartMenuInternetPath, writable: true))
            {
                if (app is null) throw new InvalidOperationException("No se pudo crear el registro de Nébula.");
                app.SetValue("", "Nebula Lite", RegistryValueKind.String);

                using (var command = app.CreateSubKey(@"shell\open\command", writable: true))
                    command?.SetValue("", quotedExecutable, RegistryValueKind.String);

                using (var icon = app.CreateSubKey("DefaultIcon", writable: true))
                    icon?.SetValue("", $"{Quote(executablePath)},0", RegistryValueKind.String);

                using var capabilities = app.CreateSubKey("Capabilities", writable: true);
                if (capabilities is null) throw new InvalidOperationException("No se pudieron registrar las capacidades del navegador.");
                capabilities.SetValue("ApplicationName", "Nebula Lite", RegistryValueKind.String);
                capabilities.SetValue("ApplicationDescription",
                    "Navegador web Nebula Lite basado en Microsoft Edge WebView2.", RegistryValueKind.String);
                capabilities.SetValue("ApplicationIcon", $"{Quote(executablePath)},0", RegistryValueKind.String);

                using (var fileAssociations = capabilities.CreateSubKey("FileAssociations", writable: true))
                {
                    fileAssociations?.SetValue(".htm", HtmlProgId, RegistryValueKind.String);
                    fileAssociations?.SetValue(".html", HtmlProgId, RegistryValueKind.String);
                }

                using (var urlAssociations = capabilities.CreateSubKey("URLAssociations", writable: true))
                {
                    urlAssociations?.SetValue("http", UrlProgId, RegistryValueKind.String);
                    urlAssociations?.SetValue("https", UrlProgId, RegistryValueKind.String);
                }
            }

            RegisterProgId(UrlProgId, "Nebula Lite URL", executablePath, isUrl: true);
            RegisterProgId(HtmlProgId, "Nebula Lite HTML Document", executablePath, isUrl: false);
            RegisterOpenWith(".htm", HtmlProgId);
            RegisterOpenWith(".html", HtmlProgId);

            using (var registeredApplications = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications", writable: true))
                registeredApplications?.SetValue("Nebula Lite", CapabilitiesPath, RegistryValueKind.String);

            using (var appPaths = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\App Paths\NebulaLite.exe", writable: true))
            {
                appPaths?.SetValue("", executablePath, RegistryValueKind.String);
                appPaths?.SetValue("Path", Path.GetDirectoryName(executablePath) ?? "", RegistryValueKind.String);
            }

            SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
            CrashLogger.Info("DEFAULT_BROWSER", "Registered Nebula Lite for the current user (HTTP, HTTPS, HTM, HTML). Windows remains responsible for the user's default-app choice.");
        }
        catch (Exception ex)
        {
            CrashLogger.Warning("DEFAULT_BROWSER", "Could not register browser capabilities: " + ex);
        }
    }

    public static string? GetStartupTarget(IEnumerable<string> arguments)
    {
        foreach (var rawArgument in arguments)
        {
            var argument = rawArgument.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(argument) ||
                argument.StartsWith("--", StringComparison.Ordinal))
                continue;

            if (Uri.TryCreate(argument, UriKind.Absolute, out var uri) &&
                (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                 uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                 uri.Scheme.Equals(Uri.UriSchemeFile, StringComparison.OrdinalIgnoreCase)))
                return uri.AbsoluteUri;

            if (File.Exists(argument))
            {
                var extension = Path.GetExtension(argument);
                if (extension.Equals(".htm", StringComparison.OrdinalIgnoreCase) ||
                    extension.Equals(".html", StringComparison.OrdinalIgnoreCase))
                    return new Uri(Path.GetFullPath(argument)).AbsoluteUri;
            }
        }

        return null;
    }

    private static void RegisterProgId(string progId, string description, string executablePath, bool isUrl)
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{progId}", writable: true);
        if (key is null) throw new InvalidOperationException($"No se pudo registrar {progId}.");

        key.SetValue("", description, RegistryValueKind.String);
        using (var icon = key.CreateSubKey("DefaultIcon", writable: true))
            icon?.SetValue("", $"{Quote(executablePath)},0", RegistryValueKind.String);

        if (isUrl)
        {
            using var protocol = key.CreateSubKey("URL Protocol", writable: true);
            protocol?.SetValue("", "", RegistryValueKind.String);
        }

        using var command = key.CreateSubKey(@"shell\open\command", writable: true);
        command?.SetValue("", $"{Quote(executablePath)} \"%1\"", RegistryValueKind.String);
    }

    private static void RegisterOpenWith(string extension, string progId)
    {
        using var openWith = Registry.CurrentUser.CreateSubKey(
            $@"Software\Classes\{extension}\OpenWithProgids", writable: true);
        openWith?.SetValue(progId, "", RegistryValueKind.String);
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";
}
