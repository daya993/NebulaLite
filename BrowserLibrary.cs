using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Web.WebView2.Core;

namespace NebulaLite;

/// <summary>Persistent local browser library: history, encrypted credentials, autofill profiles and downloads.</summary>
internal sealed class BrowserLibrary
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _historyPath;
    private readonly string _passwordPath;
    private readonly string _autofillPath;
    private readonly string _downloadsPath;

    public List<BrowserHistoryEntry> History { get; private set; } = new();
    public List<BrowserCredential> Credentials { get; private set; } = new();
    public List<AutofillProfile> AutofillProfiles { get; private set; } = new();
    public List<BrowserDownload> Downloads { get; private set; } = new();

    public BrowserLibrary(string appFolder)
    {
        Directory.CreateDirectory(appFolder);
        _historyPath = Path.Combine(appFolder, "history.json");
        _passwordPath = Path.Combine(appFolder, "passwords.vault");
        _autofillPath = Path.Combine(appFolder, "autofill.vault");
        _downloadsPath = Path.Combine(appFolder, "downloads.json");
        History = ReadJson(_historyPath, new List<BrowserHistoryEntry>());
        Credentials = ReadProtectedJson(_passwordPath, new List<BrowserCredential>());
        AutofillProfiles = ReadProtectedJson(_autofillPath, new List<AutofillProfile>());
        Downloads = ReadJson(_downloadsPath, new List<BrowserDownload>());

        // Operations cannot survive the browser process. Keep their records, but
        // mark previously active downloads as interrupted when the app restarts.
        foreach (var download in Downloads)
        {
            download.Operation = null;
            if (download.CancelledByUser && download.State == "Descargando")
                download.State = "Cancelada";
            else if (download.State is "Descargando" or "Pausada")
                download.State = "Interrumpida";
        }
        SaveDownloads();
    }

    public void AddHistory(string url, string title)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return;

        var now = DateTimeOffset.Now;
        var latest = History.FirstOrDefault(x => string.Equals(x.Url, url, StringComparison.OrdinalIgnoreCase)
            && now - x.VisitedAt < TimeSpan.FromSeconds(8));
        if (latest is not null)
        {
            if (!string.IsNullOrWhiteSpace(title)) latest.Title = title;
            latest.VisitedAt = now;
        }
        else
        {
            History.Insert(0, new BrowserHistoryEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Url = url,
                Title = string.IsNullOrWhiteSpace(title) ? uri.Host : title,
                VisitedAt = now
            });
        }
        if (History.Count > 10000) History.RemoveRange(10000, History.Count - 10000);
        SaveHistory();
    }

    public void RemoveHistory(string id)
    {
        History.RemoveAll(x => x.Id == id);
        SaveHistory();
    }

    public void ClearHistory()
    {
        History.Clear();
        SaveHistory();
    }

    public void SaveHistory() => WriteJson(_historyPath, History);

    public int MergeImportedHistory(IEnumerable<BrowserHistoryEntry> importedEntries)
    {
        var existingKeys = new HashSet<string>(History.Select(CreateHistoryKey), StringComparer.Ordinal);
        var imported = 0;
        foreach (var entry in importedEntries)
        {
            if (!Uri.TryCreate(entry.Url, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) continue;

            entry.Id = string.IsNullOrWhiteSpace(entry.Id) ? Guid.NewGuid().ToString("N") : entry.Id;
            if (string.IsNullOrWhiteSpace(entry.Title)) entry.Title = uri.Host;
            var key = CreateHistoryKey(entry);
            if (!existingKeys.Add(key)) continue;
            History.Add(entry);
            imported++;
        }

        History = History.OrderByDescending(x => x.VisitedAt).Take(10000).ToList();
        SaveHistory();
        return imported;
    }

    private static string CreateHistoryKey(BrowserHistoryEntry entry)
        => entry.Url.TrimEnd('/') + "|" + entry.VisitedAt.ToUniversalTime().ToUnixTimeMilliseconds().ToString();

    public void StoreCredential(string origin, string username, string password)
    {
        var normalized = NormalizeOrigin(origin);
        username = username?.Trim() ?? string.Empty;
        if (normalized.Length == 0 || string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
            throw new ArgumentException("El sitio, usuario y contraseña son obligatorios.");

        var existing = Credentials.FirstOrDefault(x =>
            string.Equals(x.Origin, normalized, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Username, username, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            existing = new BrowserCredential { Id = Guid.NewGuid().ToString("N"), Origin = normalized, Username = username.Trim() };
            Credentials.Insert(0, existing);
        }
        existing.Password = password;
        existing.UpdatedAt = DateTimeOffset.Now;
        SaveCredentials();
    }

    public string ReadPassword(BrowserCredential credential) => credential.Password;

    public List<BrowserCredential> FindCredentials(string url)
    {
        var origin = NormalizeOrigin(url);
        return Credentials.Where(x => string.Equals(x.Origin, origin, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public void RemoveCredential(string id)
    {
        Credentials.RemoveAll(x => x.Id == id);
        SaveCredentials();
    }

    public void SaveCredentials() => WriteProtectedJson(_passwordPath, Credentials);

    public void SaveAutofillProfiles() => WriteProtectedJson(_autofillPath, AutofillProfiles);

    public void AddOrUpdateAutofillProfile(AutofillProfile profile)
    {
        if (new[] { profile.Name, profile.Email, profile.Phone, profile.Address, profile.City, profile.Region, profile.PostalCode, profile.Country }
            .All(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Añade al menos un dato de contacto o dirección.");

        if (string.IsNullOrWhiteSpace(profile.Id)) profile.Id = Guid.NewGuid().ToString("N");
        var existingIndex = AutofillProfiles.FindIndex(x => x.Id == profile.Id);
        if (existingIndex >= 0) AutofillProfiles[existingIndex] = profile;
        else AutofillProfiles.Insert(0, profile);
        SaveAutofillProfiles();
    }

    public void RemoveAutofillProfile(string id)
    {
        AutofillProfiles.RemoveAll(x => x.Id == id);
        SaveAutofillProfiles();
    }

    public BrowserDownload AddDownload(CoreWebView2DownloadOperation operation)
    {
        var path = operation.ResultFilePath ?? string.Empty;
        var entry = new BrowserDownload
        {
            Id = Guid.NewGuid().ToString("N"),
            FileName = Path.GetFileName(path),
            Url = operation.Uri ?? string.Empty,
            FilePath = path,
            StartedAt = DateTimeOffset.Now,
            State = "Descargando",
            Operation = operation
        };
        if (string.IsNullOrWhiteSpace(entry.FileName)) entry.FileName = "Descarga";
        UpdateDownload(entry, persist: false);
        Downloads.Insert(0, entry);
        if (Downloads.Count > 1000) Downloads.RemoveRange(1000, Downloads.Count - 1000);
        SaveDownloads();
        return entry;
    }

    public void UpdateDownload(BrowserDownload entry, bool persist = true)
    {
        var operation = entry.Operation;
        if (operation is not null)
        {
            try
            {
                entry.BytesReceived = Math.Max(0, operation.BytesReceived);
                var total = operation.TotalBytesToReceive.GetValueOrDefault();
                entry.TotalBytes = total > (ulong)long.MaxValue ? long.MaxValue : (long)total;
                entry.FilePath = string.IsNullOrWhiteSpace(operation.ResultFilePath) ? entry.FilePath : operation.ResultFilePath;
                entry.FileName = string.IsNullOrWhiteSpace(entry.FilePath) ? entry.FileName : Path.GetFileName(entry.FilePath);
                entry.State = operation.State switch
                {
                    CoreWebView2DownloadState.Completed => "Completada",
                    CoreWebView2DownloadState.Interrupted => entry.CancelledByUser ? "Cancelada" : (operation.CanResume ? "Pausada" : "Interrumpida"),
                    _ => "Descargando"
                };
                if (operation.State == CoreWebView2DownloadState.InProgress) entry.FinishedAt = null;
                else if (operation.State == CoreWebView2DownloadState.Completed || operation.State == CoreWebView2DownloadState.Interrupted)
                    entry.FinishedAt = DateTimeOffset.Now;
            }
            catch (Exception ex) { CrashLogger.Warning("DOWNLOADS", "Could not refresh download state: " + ex.Message); }
        }
        if (persist) SaveDownloads();
    }

    public void RemoveDownload(string id)
    {
        Downloads.RemoveAll(x => x.Id == id);
        SaveDownloads();
    }

    public void ClearDownloads()
    {
        Downloads.RemoveAll(entry =>
        {
            if (entry.Operation is null) return true;
            try
            {
                var state = entry.Operation.State;
                return entry.State == "Cancelada"
                    || state == CoreWebView2DownloadState.Completed
                    || (state == CoreWebView2DownloadState.Interrupted && !entry.Operation.CanResume);
            }
            catch
            {
                return entry.State is not ("Descargando" or "Pausada");
            }
        });
        SaveDownloads();
    }

    public void SaveDownloads() => WriteJson(_downloadsPath, Downloads);

    public static string NormalizeOrigin(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return string.Empty;
        return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }

    private static T ReadJson<T>(string path, T fallback)
    {
        try
        {
            if (!File.Exists(path)) return fallback;
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? fallback;
        }
        catch (Exception ex)
        {
            CrashLogger.Error("LIBRARY", $"Could not read {Path.GetFileName(path)}: {ex.Message}");
            return fallback;
        }
    }

    private static void WriteJson<T>(string path, T value)
    {
        try { File.WriteAllText(path, JsonSerializer.Serialize(value, JsonOptions)); }
        catch (Exception ex) { CrashLogger.Error("LIBRARY", $"Could not write {Path.GetFileName(path)}: {ex.Message}"); }
    }

    private static T ReadProtectedJson<T>(string path, T fallback)
    {
        try
        {
            if (!File.Exists(path)) return fallback;
            var protectedBytes = Convert.FromBase64String(File.ReadAllText(path));
            var clearBytes = Dpapi.Unprotect(protectedBytes);
            try { return JsonSerializer.Deserialize<T>(Encoding.UTF8.GetString(clearBytes)) ?? fallback; }
            finally { CryptographicOperations.ZeroMemory(clearBytes); }
        }
        catch (Exception ex)
        {
            CrashLogger.Error("LIBRARY", $"Could not decrypt {Path.GetFileName(path)} for the current Windows user: {ex.Message}");
            return fallback;
        }
    }

    private static void WriteProtectedJson<T>(string path, T value)
    {
        try
        {
            var clear = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, JsonOptions));
            try
            {
                var protectedBytes = Dpapi.Protect(clear);
                File.WriteAllText(path, Convert.ToBase64String(protectedBytes));
            }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        catch (Exception ex)
        {
            CrashLogger.Error("LIBRARY", $"Could not protect {Path.GetFileName(path)}: {ex.Message}");
            throw;
        }
    }
}

internal sealed class BrowserHistoryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Url { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTimeOffset VisitedAt { get; set; } = DateTimeOffset.Now;
}

internal sealed class BrowserCredential
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Origin { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
}

internal sealed class AutofillProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
}

internal sealed class BrowserDownload
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FileName { get; set; } = "Descarga";
    public string Url { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset? FinishedAt { get; set; }
    public string State { get; set; } = "Descargando";
    public long BytesReceived { get; set; }
    public long TotalBytes { get; set; }
    public bool CancelledByUser { get; set; }
    [JsonIgnore] public CoreWebView2DownloadOperation? Operation { get; set; }

    public int ProgressPercent => TotalBytes > 0 ? (int)Math.Clamp(BytesReceived * 100d / TotalBytes, 0, 100) : 0;
}

internal static class Dpapi
{
    private const int CryptProtectUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Length;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob input, string? description, IntPtr optionalEntropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DataBlob input, IntPtr description, IntPtr optionalEntropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static byte[] Protect(byte[] clear) => Transform(clear, protect: true);
    public static byte[] Unprotect(byte[] encrypted) => Transform(encrypted, protect: false);

    private static byte[] Transform(byte[] source, bool protect)
    {
        var input = new DataBlob { Length = source.Length, Data = Marshal.AllocHGlobal(source.Length) };
        DataBlob output = default;
        try
        {
            Marshal.Copy(source, 0, input.Data, source.Length);
            var success = protect
                ? CryptProtectData(ref input, "NebulaLite local vault", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output);
            if (!success) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            var result = new byte[output.Length];
            if (output.Length > 0) Marshal.Copy(output.Data, result, 0, output.Length);
            return result;
        }
        finally
        {
            if (input.Data != IntPtr.Zero)
            {
                for (var i = 0; i < input.Length; i++) Marshal.WriteByte(input.Data, i, 0);
                Marshal.FreeHGlobal(input.Data);
            }
            if (output.Data != IntPtr.Zero)
            {
                if (!protect)
                    for (var i = 0; i < output.Length; i++) Marshal.WriteByte(output.Data, i, 0);
                LocalFree(output.Data);
            }
        }
    }
}
