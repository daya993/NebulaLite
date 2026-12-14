using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace NebulaLite;

/// <summary>
/// Imports and exports Google-supported data formats. Google does not expose a
/// public API for third-party browsers to sync Password Manager credentials or
/// Chrome history directly, so this bridge uses Google CSV and Takeout exports.
/// </summary>
internal static class GoogleDataBridge
{
    public static int ImportPasswordsCsv(BrowserLibrary library, string path, out int skipped)
    {
        skipped = 0;
        using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        using var rows = ParseCsv(reader).GetEnumerator();
        if (!rows.MoveNext()) throw new InvalidDataException("El CSV está vacío.");

        var headers = rows.Current.Select((value, index) =>
            (Name: value.Trim().TrimStart('\uFEFF').ToLowerInvariant(), Index: index))
            .GroupBy(x => x.Name)
            .ToDictionary(x => x.Key, x => x.First().Index);

        if (!headers.TryGetValue("url", out var urlIndex)
            || !headers.TryGetValue("username", out var usernameIndex)
            || !headers.TryGetValue("password", out var passwordIndex))
            throw new InvalidDataException("El archivo debe incluir las columnas url, username y password.");

        var imported = 0;
        while (rows.MoveNext())
        {
            var row = rows.Current;
            var url = GetColumn(row, urlIndex).Trim();
            var username = GetColumn(row, usernameIndex).Trim();
            var password = GetColumn(row, passwordIndex);
            var origin = BrowserLibrary.NormalizeOrigin(url);
            if (origin.Length == 0 && !string.IsNullOrWhiteSpace(url)
                && !url.Contains("://", StringComparison.Ordinal))
                origin = BrowserLibrary.NormalizeOrigin("https://" + url);

            if (origin.Length == 0 || username.Length == 0 || password.Length == 0)
            {
                skipped++;
                continue;
            }

            library.StoreCredential(origin, username, password);
            imported++;
        }

        return imported;
    }

    public static IReadOnlyList<string> ExportPasswordsCsv(BrowserLibrary library, string path)
    {
        const int googleImportLimit = 3000;
        var credentials = library.Credentials
            .OrderBy(x => x.Origin, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var outputPaths = new List<string>();
        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        var baseName = Path.GetFileNameWithoutExtension(path);

        for (var offset = 0; offset < credentials.Count; offset += googleImportLimit)
        {
            var part = offset / googleImportLimit;
            var outputPath = part == 0
                ? path
                : Path.Combine(directory, $"{baseName}-parte{part + 1:00}.csv");
            if (part > 0 && File.Exists(outputPath))
                throw new IOException($"Ya existe el archivo {Path.GetFileName(outputPath)}. Elige otro nombre o elimina ese archivo antes de exportar.");
            using var writer = new StreamWriter(outputPath, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.WriteLine("url,username,password");
            foreach (var credential in credentials.Skip(offset).Take(googleImportLimit))
            {
                writer.Write(QuoteCsv(credential.Origin));
                writer.Write(',');
                writer.Write(QuoteCsv(credential.Username));
                writer.Write(',');
                writer.WriteLine(QuoteCsv(library.ReadPassword(credential)));
            }
            outputPaths.Add(outputPath);
        }

        return outputPaths;
    }

    public static int ImportHistory(string path, BrowserLibrary library)
    {
        var importedEntries = new List<BrowserHistoryEntry>();
        if (string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = ZipFile.OpenRead(path);
            var candidates = archive.Entries.Where(entry =>
            {
                var normalized = entry.FullName.Replace('\\', '/');
                return normalized.EndsWith("/Chrome/BrowserHistory.json", StringComparison.OrdinalIgnoreCase)
                    || normalized.Equals("Chrome/BrowserHistory.json", StringComparison.OrdinalIgnoreCase)
                    || normalized.EndsWith("/My Activity/Chrome/MyActivity.json", StringComparison.OrdinalIgnoreCase)
                    || normalized.Equals("My Activity/Chrome/MyActivity.json", StringComparison.OrdinalIgnoreCase);
            }).ToList();

            if (candidates.Count == 0)
                throw new InvalidDataException("No se encontró Chrome/BrowserHistory.json ni My Activity/Chrome/MyActivity.json en el archivo Takeout.");

            foreach (var entry in candidates)
            {
                using var stream = entry.Open();
                using var document = JsonDocument.Parse(stream);
                ReadHistoryDocument(document.RootElement, importedEntries);
            }
        }
        else
        {
            using var stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream);
            ReadHistoryDocument(document.RootElement, importedEntries);
        }

        return library.MergeImportedHistory(importedEntries);
    }

    private static void ReadHistoryDocument(JsonElement root, List<BrowserHistoryEntry> output)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray()) AddHistoryItem(item, output);
            return;
        }

        if (root.ValueKind != JsonValueKind.Object) return;
        foreach (var property in root.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in property.Value.EnumerateArray()) AddHistoryItem(item, output);
        }
    }

    private static void AddHistoryItem(JsonElement item, List<BrowserHistoryEntry> output)
    {
        if (item.ValueKind != JsonValueKind.Object) return;
        var url = ReadString(item, "url");
        if (string.IsNullOrWhiteSpace(url)) url = ReadString(item, "titleUrl");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return;
        if (!TryReadVisitedAt(item, out var visitedAt)) return;

        var title = ReadString(item, "title");
        if (string.IsNullOrWhiteSpace(title)
            || title.StartsWith("Visited ", StringComparison.OrdinalIgnoreCase)
            || string.Equals(title, url, StringComparison.OrdinalIgnoreCase))
            title = uri.Host;

        output.Add(new BrowserHistoryEntry
        {
            Id = Guid.NewGuid().ToString("N"),
            Url = url,
            Title = title,
            VisitedAt = visitedAt
        });
    }

    private static bool TryReadVisitedAt(JsonElement item, out DateTimeOffset visitedAt)
    {
        visitedAt = default;
        foreach (var name in new[] { "time_usec", "timeUsec", "timestamp", "time", "date" })
        {
            if (!TryGetProperty(item, name, out var value)) continue;
            if (value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString()?.Trim();
                if (string.IsNullOrEmpty(text)) continue;
                if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numeric)
                    && TryUnixTimestamp(numeric, name, out visitedAt)) return true;
                if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out visitedAt)) return true;
            }
            else if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
                && TryUnixTimestamp(number, name, out visitedAt)) return true;
        }
        return false;
    }

    private static bool TryUnixTimestamp(long value, string sourceName, out DateTimeOffset result)
    {
        result = default;
        try
        {
            long milliseconds;
            if (sourceName.Contains("usec", StringComparison.OrdinalIgnoreCase) || value > 100_000_000_000_000L)
                milliseconds = value / 1000;
            else if (value > 100_000_000_000L)
                milliseconds = value;
            else
                milliseconds = checked(value * 1000);
            result = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
            return true;
        }
        catch (ArgumentOutOfRangeException) { return false; }
        catch (OverflowException) { return false; }
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static string ReadString(JsonElement element, string name)
    {
        if (!TryGetProperty(element, name, out var value)) return string.Empty;
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
    }

    private static string GetColumn(IReadOnlyList<string> row, int index)
        => index >= 0 && index < row.Count ? row[index] : string.Empty;

    private static string QuoteCsv(string value)
        => "\"" + (value ?? string.Empty).Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static IEnumerable<List<string>> ParseCsv(TextReader reader)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        int read;
        while ((read = reader.Read()) != -1)
        {
            var c = (char)read;
            if (quoted)
            {
                if (c == '"')
                {
                    if (reader.Peek() == '"')
                    {
                        reader.Read();
                        field.Append('"');
                    }
                    else quoted = false;
                }
                else field.Append(c);
                continue;
            }

            if (c == '"' && field.Length == 0) quoted = true;
            else if (c == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && reader.Peek() == '\n') reader.Read();
                fields.Add(field.ToString());
                field.Clear();
                yield return fields;
                fields = new List<string>();
            }
            else field.Append(c);
        }

        if (fields.Count > 0 || field.Length > 0)
        {
            fields.Add(field.ToString());
            yield return fields;
        }
    }
}
