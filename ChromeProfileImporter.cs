using System.Runtime.InteropServices;
using System.Text.Json;

namespace NebulaLite;

internal sealed record ChromeProfileInfo(
    string DisplayName,
    string DirectoryPath,
    bool HasBookmarks,
    bool HasHistory,
    bool HasAutofill,
    bool HasPasswords,
    bool HasPreferences);

internal sealed record ChromeImportResult(
    int BookmarksImported,
    int HistoryImported,
    int AutofillImported,
    int DuplicatesSkipped,
    bool PasswordDatabaseDetected,
    bool BasicSettingsImported);

/// <summary>
/// Imports data from the local Chrome profile. When Chrome Sync is enabled, its
/// downloaded local profile is the supported migration source for a third-party browser.
/// It intentionally does not decrypt Chrome's protected Login Data database.
/// </summary>
internal static class ChromeProfileImporter
{
    private static readonly string[] UserDataRoots =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "User Data"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome Beta", "User Data"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome SxS", "User Data")
    ];

    public static IReadOnlyList<ChromeProfileInfo> DiscoverProfiles()
    {
        var profiles = new List<ChromeProfileInfo>();
        foreach (var root in UserDataRoots.Where(Directory.Exists))
        {
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                var folderName = Path.GetFileName(directory);
                if (!(string.Equals(folderName, "Default", StringComparison.OrdinalIgnoreCase)
                    || folderName.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)
                    || folderName.StartsWith("Guest Profile", StringComparison.OrdinalIgnoreCase)
                    || folderName.StartsWith("System Profile", StringComparison.OrdinalIgnoreCase)))
                    continue;

                var bookmarks = File.Exists(Path.Combine(directory, "Bookmarks"));
                var history = File.Exists(Path.Combine(directory, "History"));
                var autofill = File.Exists(Path.Combine(directory, "Web Data"));
                var passwords = File.Exists(Path.Combine(directory, "Login Data"));
                var preferences = File.Exists(Path.Combine(directory, "Preferences"));
                if (!bookmarks && !history && !autofill && !passwords && !preferences) continue;

                var displayName = ReadProfileName(directory) ?? folderName;
                profiles.Add(new ChromeProfileInfo(displayName, directory, bookmarks, history, autofill, passwords, preferences));
            }
        }

        return profiles
            .OrderBy(p => p.DisplayName.Equals("Default", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static ChromeImportResult Import(
        ChromeProfileInfo profile,
        BrowserLibrary library,
        IList<BookmarkItem> bookmarks,
        BrowserSettings settings,
        bool importBookmarks,
        bool importHistory,
        bool importAutofill,
        bool importSettings)
    {
        var bookmarkCount = 0;
        var historyCount = 0;
        var autofillCount = 0;
        var duplicates = 0;
        var settingsImported = false;

        if (importSettings && profile.HasPreferences)
            settingsImported = ImportBasicSettings(Path.Combine(profile.DirectoryPath, "Preferences"), settings);

        if (importBookmarks && profile.HasBookmarks)
        {
            var importedBookmarks = ReadBookmarks(Path.Combine(profile.DirectoryPath, "Bookmarks"));
            foreach (var bookmark in importedBookmarks)
            {
                var exists = bookmarks.Any(existing =>
                    string.Equals(existing.Url, bookmark.Url, StringComparison.OrdinalIgnoreCase));
                if (exists) { duplicates++; continue; }
                bookmarks.Add(bookmark);
                bookmarkCount++;
            }
        }

        if (importHistory && profile.HasHistory)
        {
            var entries = ReadHistory(Path.Combine(profile.DirectoryPath, "History"));
            historyCount = library.MergeImportedHistory(entries);
            duplicates += Math.Max(0, entries.Count - historyCount);
        }

        if (importAutofill && profile.HasAutofill)
        {
            foreach (var autofill in ReadAutofillProfiles(Path.Combine(profile.DirectoryPath, "Web Data")))
            {
                var existing = library.AutofillProfiles.FirstOrDefault(x =>
                    (!string.IsNullOrWhiteSpace(autofill.Email) && string.Equals(x.Email, autofill.Email, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrWhiteSpace(autofill.Phone) && string.Equals(x.Phone, autofill.Phone, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrWhiteSpace(autofill.Name) && !string.IsNullOrWhiteSpace(x.Name)
                        && string.Equals(x.Name, autofill.Name, StringComparison.OrdinalIgnoreCase)
                        && (string.IsNullOrWhiteSpace(autofill.Address) || string.Equals(x.Address, autofill.Address, StringComparison.OrdinalIgnoreCase)))
                    || (!string.IsNullOrWhiteSpace(autofill.Address) && !string.IsNullOrWhiteSpace(autofill.City)
                        && string.Equals(x.Address, autofill.Address, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(x.City, autofill.City, StringComparison.OrdinalIgnoreCase)));
                if (existing is not null) { duplicates++; continue; }
                library.AddOrUpdateAutofillProfile(autofill);
                autofillCount++;
            }
        }

        return new ChromeImportResult(bookmarkCount, historyCount, autofillCount, duplicates, profile.HasPasswords, settingsImported);
    }

    private static bool ImportBasicSettings(string preferencesPath, BrowserSettings settings)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(preferencesPath));
            var root = document.RootElement;
            var changed = false;

            if (root.TryGetProperty("homepage", out var homepageValue)
                && homepageValue.ValueKind == JsonValueKind.String)
            {
                var homepage = homepageValue.GetString();
                if (Uri.TryCreate(homepage, UriKind.Absolute, out var homepageUri)
                    && homepageUri.Scheme is "http" or "https")
                {
                    settings.HomePage = homepageUri.AbsoluteUri;
                    changed = true;
                }
            }

            if (TryGetPath(root, out var searchUrl, "default_search_provider_data", "template_url_data", "url"))
            {
                var candidate = searchUrl.ToLowerInvariant();
                var engine = candidate.Contains("google.", StringComparison.Ordinal) ? "Google"
                    : candidate.Contains("bing.com", StringComparison.Ordinal) ? "Bing"
                    : candidate.Contains("duckduckgo.com", StringComparison.Ordinal) ? "DuckDuckGo"
                    : candidate.Contains("search.brave.com", StringComparison.Ordinal) ? "Brave Search"
                    : null;
                if (engine is not null)
                {
                    settings.SearchEngine = engine;
                    changed = true;
                }
            }
            return changed;
        }
        catch { return false; }
    }

    private static bool TryGetPath(JsonElement root, out string value, params string[] path)
    {
        var current = root;
        foreach (var segment in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out var next))
            {
                value = string.Empty;
                return false;
            }
            current = next;
        }
        value = current.ValueKind == JsonValueKind.String ? current.GetString() ?? string.Empty : string.Empty;
        return value.Length > 0;
    }

    private static string? ReadProfileName(string profileDirectory)
    {
        try
        {
            var path = Path.Combine(profileDirectory, "Preferences");
            if (!File.Exists(path)) return null;
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (TryGetNestedString(document.RootElement, "profile", "name") is { Length: > 0 } name)
                return name;
        }
        catch { }
        return null;
    }

    private static string? TryGetNestedString(JsonElement element, string parent, string child)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(parent, out var nested)) return null;
        return nested.ValueKind == JsonValueKind.Object && nested.TryGetProperty(child, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static List<BookmarkItem> ReadBookmarks(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var result = new List<BookmarkItem>();
        if (!document.RootElement.TryGetProperty("roots", out var roots)) return result;
        foreach (var root in roots.EnumerateObject())
        {
            var rootName = root.Name.ToLowerInvariant() switch
            {
                "bookmark_bar" => "Barra de marcadores",
                "other" => "Otros marcadores",
                "synced" => "Marcadores sincronizados",
                _ => root.Name
            };
            ReadBookmarkNode(root.Value, result, rootName);
        }
        return result;
    }

    private static void ReadBookmarkNode(JsonElement node, List<BookmarkItem> output, string folderPath)
    {
        if (node.ValueKind != JsonValueKind.Object) return;
        var type = GetJsonString(node, "type");
        if (string.Equals(type, "url", StringComparison.OrdinalIgnoreCase))
        {
            var url = GetJsonString(node, "url");
            var title = GetJsonString(node, "name");
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri)
                && uri.Scheme is "http" or "https")
                output.Add(new BookmarkItem
                {
                    Title = string.IsNullOrWhiteSpace(title) ? uri.Host : title,
                    Url = uri.AbsoluteUri,
                    Folder = folderPath
                });
            return;
        }

        var folderName = GetJsonString(node, "name");
        var isChromeRootFolder = folderName.Equals("Bookmarks bar", StringComparison.OrdinalIgnoreCase)
            || folderName.Equals("Other bookmarks", StringComparison.OrdinalIgnoreCase)
            || folderName.Equals("Mobile bookmarks", StringComparison.OrdinalIgnoreCase);
        var nextFolder = isChromeRootFolder || string.IsNullOrWhiteSpace(folderName)
            ? folderPath
            : (string.IsNullOrWhiteSpace(folderPath) ? folderName : folderPath + " / " + folderName);
        if (node.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            foreach (var child in children.EnumerateArray()) ReadBookmarkNode(child, output, nextFolder);
    }

    private static string GetJsonString(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty : string.Empty;

    private static List<BrowserHistoryEntry> ReadHistory(string path)
    {
        using var db = SqliteSnapshot.Open(path);
        var result = new List<BrowserHistoryEntry>();
        using var statement = db.Prepare("SELECT url, title, last_visit_time FROM urls WHERE url LIKE 'http%' ORDER BY last_visit_time DESC LIMIT 20000;");
        while (statement.Read())
        {
            var url = statement.Text(0);
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) continue;
            var chromiumTime = statement.Int64(2);
            if (chromiumTime <= 0) continue;
            DateTimeOffset visited;
            try { visited = DateTimeOffset.FromFileTime(checked(chromiumTime * 10)); }
            catch (ArgumentOutOfRangeException) { continue; }
            catch (OverflowException) { continue; }

            var title = statement.Text(1);
            result.Add(new BrowserHistoryEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Url = url,
                Title = string.IsNullOrWhiteSpace(title) ? uri.Host : title,
                VisitedAt = visited
            });
        }
        return result;
    }

    private static List<AutofillProfile> ReadAutofillProfiles(string path)
    {
        using var db = SqliteSnapshot.Open(path);
        var tables = db.GetTableNames();

        // Chrome has used several Web Data schemas over time. Older releases
        // stored one row per profile; current releases normalize values into
        // address metadata + type-token tables. Select the schema that exists
        // instead of assuming that autofill_profiles is always present.
        if (tables.Contains("autofill_profiles"))
            return ReadLegacyAutofillProfiles(db, tables);

        var normalized = new Dictionary<string, AutofillProfile>(StringComparer.OrdinalIgnoreCase);
        if (tables.Contains("addresses") && tables.Contains("address_type_tokens"))
        {
            ReadNormalizedAutofillProfiles(db, "addresses", "address_type_tokens", normalized);
        }
        else
        {
            // Transitional Chromium schemas kept local and Google-account
            // profiles in separate tables before they were consolidated.
            if (tables.Contains("local_addresses") && tables.Contains("local_addresses_type_tokens"))
                ReadNormalizedAutofillProfiles(db, "local_addresses", "local_addresses_type_tokens", normalized);
            if (tables.Contains("contact_info") && tables.Contains("contact_info_type_tokens"))
                ReadNormalizedAutofillProfiles(db, "contact_info", "contact_info_type_tokens", normalized);
        }

        return normalized.Values
            .Where(p => new[] { p.Name, p.Email, p.Phone, p.Address, p.City, p.Region, p.PostalCode, p.Country }
                .Any(v => !string.IsNullOrWhiteSpace(v)))
            .ToList();
    }

    private static List<AutofillProfile> ReadLegacyAutofillProfiles(SqliteSnapshot db, HashSet<string> tables)
    {
        var result = new List<AutofillProfile>();
        using var statement = db.Prepare("SELECT * FROM autofill_profiles;");
        var columns = Enumerable.Range(0, statement.ColumnCount)
            .ToDictionary(statement.ColumnName, i => i, StringComparer.OrdinalIgnoreCase);
        var phones = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var emails = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (tables.Contains("autofill_profile_phones"))
            ReadLegacyAuxiliaryValues(db, "autofill_profile_phones", "number", phones);
        if (tables.Contains("autofill_profile_emails"))
            ReadLegacyAuxiliaryValues(db, "autofill_profile_emails", "email", emails);

        if (tables.Contains("autofill_profile_names"))
        {
            using var nameStatement = db.Prepare("SELECT * FROM autofill_profile_names;");
            var nameColumns = Enumerable.Range(0, nameStatement.ColumnCount)
                .ToDictionary(nameStatement.ColumnName, i => i, StringComparer.OrdinalIgnoreCase);
            while (nameStatement.Read())
            {
                var guid = nameColumns.TryGetValue("guid", out var guidIndex) ? nameStatement.Text(guidIndex) : string.Empty;
                if (string.IsNullOrWhiteSpace(guid)) continue;
                string Value(params string[] candidates)
                {
                    foreach (var candidate in candidates)
                        if (nameColumns.TryGetValue(candidate, out var index) && !string.IsNullOrWhiteSpace(nameStatement.Text(index)))
                            return nameStatement.Text(index);
                    return string.Empty;
                }
                var fullName = Value("full_name", "name_full");
                if (string.IsNullOrWhiteSpace(fullName))
                    fullName = string.Join(" ", new[] { Value("first_name"), Value("middle_name"), Value("last_name") }.Where(x => !string.IsNullOrWhiteSpace(x)));
                if (!string.IsNullOrWhiteSpace(fullName)) names[guid] = fullName;
            }
        }

        string Read(params string[] candidates)
        {
            foreach (var candidate in candidates)
                if (columns.TryGetValue(candidate, out var index) && !string.IsNullOrWhiteSpace(statement.Text(index)))
                    return statement.Text(index);
            return string.Empty;
        }

        while (statement.Read())
        {
            var profile = new AutofillProfile
            {
                Name = Read("full_name", "name_full"),
                Email = Read("email_address", "email"),
                Phone = Read("phone_number", "phone_home_whole_number"),
                Address = Read("street_address", "address_home_street_address"),
                City = Read("city", "address_home_city"),
                Region = Read("state", "region", "address_home_state"),
                PostalCode = Read("zipcode", "postal_code", "address_home_zip"),
                Country = Read("country_code", "country", "address_home_country")
            };
            var guid = columns.TryGetValue("guid", out var guidIndex) ? statement.Text(guidIndex) : string.Empty;
            if (string.IsNullOrWhiteSpace(profile.Name) && names.TryGetValue(guid, out var storedName)) profile.Name = storedName;
            if (string.IsNullOrWhiteSpace(profile.Phone) && phones.TryGetValue(guid, out var storedPhone)) profile.Phone = storedPhone;
            if (string.IsNullOrWhiteSpace(profile.Email) && emails.TryGetValue(guid, out var storedEmail)) profile.Email = storedEmail;
            if (new[] { profile.Name, profile.Email, profile.Phone, profile.Address, profile.City }.All(string.IsNullOrWhiteSpace)) continue;
            result.Add(profile);
        }
        return result;
    }

    private static void ReadLegacyAuxiliaryValues(SqliteSnapshot db, string table, string valueColumn, Dictionary<string, string> output)
    {
        using var statement = db.Prepare($"SELECT guid, {valueColumn} FROM {table};");
        while (statement.Read())
        {
            var guid = statement.Text(0);
            var value = statement.Text(1);
            if (!string.IsNullOrWhiteSpace(guid) && !string.IsNullOrWhiteSpace(value) && !output.ContainsKey(guid))
                output[guid] = value;
        }
    }

    private static void ReadNormalizedAutofillProfiles(
        SqliteSnapshot db,
        string metadataTable,
        string tokensTable,
        Dictionary<string, AutofillProfile> output)
    {
        var fieldsByGuid = new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
        using (var metadata = db.Prepare($"SELECT guid FROM {metadataTable} WHERE guid IS NOT NULL AND guid <> '';"))
        {
            while (metadata.Read())
            {
                var guid = metadata.Text(0);
                if (!string.IsNullOrWhiteSpace(guid) && !fieldsByGuid.ContainsKey(guid))
                    fieldsByGuid[guid] = new Dictionary<int, string>();
            }
        }

        using (var tokens = db.Prepare($"SELECT guid, type, value FROM {tokensTable} WHERE guid IS NOT NULL;"))
        {
            while (tokens.Read())
            {
                var guid = tokens.Text(0);
                var type = checked((int)tokens.Int64(1));
                var value = tokens.Text(2);
                if (string.IsNullOrWhiteSpace(value) || !fieldsByGuid.TryGetValue(guid, out var fields)) continue;
                if (!fields.ContainsKey(type)) fields[type] = value;
            }
        }

        foreach (var (guid, fields) in fieldsByGuid)
        {
            string Get(int type) => fields.TryGetValue(type, out var value) ? value : string.Empty;
            var name = Get(7);
            if (string.IsNullOrWhiteSpace(name))
                name = string.Join(" ", new[] { Get(3), Get(4), Get(5) }.Where(x => !string.IsNullOrWhiteSpace(x)));

            var phone = Get(14);
            if (string.IsNullOrWhiteSpace(phone)) phone = Get(13);
            if (string.IsNullOrWhiteSpace(phone))
            {
                var number = Get(10);
                var area = Get(11);
                var countryCode = Get(12);
                phone = string.Join(" ", new[]
                {
                    string.IsNullOrWhiteSpace(countryCode) ? string.Empty : (countryCode.StartsWith('+') ? countryCode : "+" + countryCode),
                    area,
                    number
                }.Where(x => !string.IsNullOrWhiteSpace(x)));
            }

            var address = Get(77);
            if (string.IsNullOrWhiteSpace(address))
                address = string.Join("\n", new[] { Get(30), Get(31) }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (string.IsNullOrWhiteSpace(address))
            {
                var street = string.Join(" ", new[] { Get(104), Get(103) }.Where(x => !string.IsNullOrWhiteSpace(x)));
                address = string.Join(" ", new[] { street, Get(105), Get(32) }.Where(x => !string.IsNullOrWhiteSpace(x)));
            }

            var profile = new AutofillProfile
            {
                Name = name,
                Email = Get(9),
                Phone = phone,
                Address = address,
                City = Get(33),
                Region = Get(34),
                PostalCode = Get(35),
                Country = Get(36)
            };
            if (new[] { profile.Name, profile.Email, profile.Phone, profile.Address, profile.City, profile.Region, profile.PostalCode, profile.Country }
                .Any(v => !string.IsNullOrWhiteSpace(v)))
                output[guid] = profile;
        }
    }

    private sealed class SqliteSnapshot : IDisposable
    {
        private const int SqliteOpenReadOnly = 0x00000001;
        private readonly string _snapshotPath;
        private IntPtr _database;

        private SqliteSnapshot(string snapshotPath, IntPtr database)
        {
            _snapshotPath = snapshotPath;
            _database = database;
        }

        public static SqliteSnapshot Open(string sourcePath)
        {
            if (!File.Exists(sourcePath)) throw new FileNotFoundException("No se encontró la base de datos del perfil de Chrome.", sourcePath);
            var snapshotPath = Path.Combine(Path.GetTempPath(), "NebulaChromeImport-" + Guid.NewGuid().ToString("N") + ".db");
            try
            {
                CopySharedFile(sourcePath, snapshotPath);
                CopySharedFile(sourcePath + "-wal", snapshotPath + "-wal", required: false);
                CopySharedFile(sourcePath + "-shm", snapshotPath + "-shm", required: false);
                var result = sqlite3_open_v2(snapshotPath, out var database, SqliteOpenReadOnly, IntPtr.Zero);
                if (result != 0)
                {
                    var message = database == IntPtr.Zero ? "No se pudo abrir la base de datos SQLite." : Utf8(sqlite3_errmsg(database));
                    if (database != IntPtr.Zero) sqlite3_close(database);
                    throw new InvalidDataException("No se pudo leer el perfil de Chrome: " + message);
                }
                return new SqliteSnapshot(snapshotPath, database);
            }
            catch
            {
                TryDelete(snapshotPath);
                TryDelete(snapshotPath + "-wal");
                TryDelete(snapshotPath + "-shm");
                throw;
            }
        }

        public Statement Prepare(string sql)
        {
            var result = sqlite3_prepare_v2(_database, sql, -1, out var statement, IntPtr.Zero);
            if (result != 0) throw new InvalidDataException("No se pudo consultar la base de datos de Chrome: " + Utf8(sqlite3_errmsg(_database)));
            return new Statement(statement);
        }

        public HashSet<string> GetTableNames()
        {
            var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using var statement = Prepare("SELECT name FROM sqlite_master WHERE type = 'table';");
            while (statement.Read())
            {
                var name = statement.Text(0);
                if (!string.IsNullOrWhiteSpace(name)) tables.Add(name);
            }
            return tables;
        }

        public void Dispose()
        {
            if (_database != IntPtr.Zero) { sqlite3_close(_database); _database = IntPtr.Zero; }
            TryDelete(_snapshotPath);
            TryDelete(_snapshotPath + "-wal");
            TryDelete(_snapshotPath + "-shm");
        }

        private static void CopySharedFile(string source, string destination, bool required = true)
        {
            if (!File.Exists(source))
            {
                if (required) throw new FileNotFoundException("No se encontró el archivo de perfil de Chrome.", source);
                return;
            }
            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
            input.CopyTo(output);
            output.Flush(true);
        }

        private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string filename, out IntPtr database, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        private static extern int sqlite3_prepare_v2(IntPtr database, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int bytes, out IntPtr statement, IntPtr tail);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr database);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_errmsg(IntPtr database);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern long sqlite3_column_int64(IntPtr statement, int column);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_count(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_name(IntPtr statement, int column);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr statement);

        internal sealed class Statement : IDisposable
        {
            private const int SqliteRow = 100;
            private const int SqliteDone = 101;
            private IntPtr _statement;

            internal Statement(IntPtr statement) => _statement = statement;
            public int ColumnCount => sqlite3_column_count(_statement);
            public string ColumnName(int index) => Utf8(sqlite3_column_name(_statement, index));
            public string Text(int index) => Utf8(sqlite3_column_text(_statement, index));
            public long Int64(int index) => sqlite3_column_int64(_statement, index);

            public bool Read()
            {
                var result = sqlite3_step(_statement);
                if (result == SqliteRow) return true;
                if (result == SqliteDone) return false;
                throw new InvalidDataException("Error al leer la base de datos de Chrome (SQLite " + result + ").");
            }

            public void Dispose()
            {
                if (_statement != IntPtr.Zero) { sqlite3_finalize(_statement); _statement = IntPtr.Zero; }
            }
        }

        private static string Utf8(IntPtr pointer) => pointer == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(pointer) ?? string.Empty;
    }
}
