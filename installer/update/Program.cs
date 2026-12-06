using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

return await Updater.Run(args);

internal static class Updater
{
    private const string Origin = "https://vnrevival.fun";
    private const int ByteLimit = 96 * 1024 * 1024;
    private const string Marker = "languages/release-update.json";
    private const string Plugins = "BepInEx/plugins/VNRevival.ATLYSS.";

    internal static async Task<int> Run(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[0], out var pid))
            return 2;

        try
        {
            using var game = Process.GetProcessById(pid);
            var layout = new Layout(args[1], args[2], args[3], args[4]);
            Directory.CreateDirectory(layout.Cache);
            using var lease = new FileStream(Path.Combine(layout.Cache, "lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);

            if (File.Exists(layout.Journal))
            {
                await game.WaitForExitAsync();
                EnsureGameClosed();
                Recover(layout);
                return 0;
            }

            var installed = ReadMarker(File.ReadAllBytes(layout.Target(Marker)));
            if (installed.GameHash != Hash(layout.GameAssembly))
                return 0;

            var staged = await Download(layout, installed);
            if (staged == null)
                return 0;
            await game.WaitForExitAsync();
            EnsureGameClosed();
            Install(layout, installed, staged, beforeCommit: EnsureGameClosed);
            return 0;
        }
        catch (Exception error)
        {
            // The worker uses a private profile cache outside the plugin folders.
            try { File.AppendAllText("update.log", $"{DateTime.UtcNow:O} {error.Message}{Environment.NewLine}"); }
            catch (IOException) { }
            return 1;
        }
    }

    private static async Task<Release?> Download(Layout layout, Release installed)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromMinutes(3),
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("VNRevival-ATLYSS-Updater/1");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var response = await http.GetAsync(Origin + "/api/updates/atlyss/windows",
            HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await ReadBounded(response, 4096, timeout.Token));
        var remote = document.RootElement;
        var version = ReadVersion(remote.GetProperty("version").GetString());
        if (version <= installed.Version)
            return null;
        var filename = remote.GetProperty("filename").GetString() ?? "";
        var sha = ReadHash(remote.GetProperty("sha256").GetString());
        var size = remote.GetProperty("sizeBytes").GetInt32();
        if (!Regex.IsMatch(filename, @"\Aatlyss-windows-[a-f0-9]{12}(?:-[0-9]+)?\.zip\z")
            || !filename.StartsWith("atlyss-windows-" + sha[..12], StringComparison.Ordinal)
            || size <= 0 || size > ByteLimit)
            throw new InvalidDataException("Invalid ATLYSS update descriptor.");

        using var download = await http.GetAsync(Origin + "/api/mod-files/file/" + filename,
            HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        download.EnsureSuccessStatusCode();
        var bytes = await ReadBounded(download, size, timeout.Token);
        if (bytes.Length != size || HashBytes(bytes) != sha)
            throw new InvalidDataException("ATLYSS update checksum mismatch.");

        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        return Stage(archive, layout, installed, version);
    }

    internal static Release? Stage(ZipArchive archive, Layout layout, Release installed, Version version)
    {
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            if (!seen.Add(entry.FullName))
                throw new InvalidDataException("Duplicate update entry.");
            var name = entry.FullName;
            if (name.StartsWith(Plugins + "Languages/", StringComparison.Ordinal))
                entries.Add("languages/" + name[(Plugins.Length + "Languages/".Length)..], entry);
            else if (name.StartsWith(Plugins + "Localyssation/", StringComparison.Ordinal))
                entries.Add("loader/" + name[(Plugins.Length + "Localyssation/".Length)..], entry);
        }
        if (!entries.TryGetValue(Marker, out var markerEntry) || markerEntry.Length > 65536)
            throw new InvalidDataException("The archive has no supported update inventory.");
        var marker = ReadEntry(markerEntry);
        var staged = ReadMarker(marker);
        if (staged.Version != version)
            throw new InvalidDataException("The archive version differs from the update descriptor.");
        if (staged.GameHash != installed.GameHash || staged.GameHash != Hash(layout.GameAssembly))
            return null;
        if (entries.Count != staged.Files.Count + 1 || entries.Values.Sum(entry => entry.Length) > ByteLimit * 2L)
            throw new InvalidDataException("Invalid update archive inventory.");

        if (Directory.Exists(layout.Transaction))
            Directory.Delete(layout.Transaction, true);
        foreach (var (name, sha) in staged.Files)
        {
            if (!entries.TryGetValue(name, out var entry))
                throw new InvalidDataException("Missing update file: " + name);
            var destination = layout.Staged(name);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using (var input = entry.Open())
            using (var output = File.Create(destination))
            {
                CopyBounded(input, output, entry.Length);
                output.Flush(true);
            }
            if (Hash(destination) != sha)
                throw new InvalidDataException("Invalid update file checksum: " + name);
        }
        WriteDurable(layout.Staged(Marker), marker);
        return staged;
    }

    internal static void Install(Layout layout, Release installed, Release staged,
        Action? afterFile = null, Action? beforeCommit = null)
    {
        var changes = installed.Files.Keys.Union(staged.Files.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(name => installed.Files.GetValueOrDefault(name) != staged.Files.GetValueOrDefault(name))
            .Append(Marker).ToArray();
        if (ReadMarker(File.ReadAllBytes(layout.Target(Marker))).Version != installed.Version
            || Hash(layout.GameAssembly) != staged.GameHash)
            throw new IOException("The installation changed while the update was downloading.");
        foreach (var (name, hash) in installed.Files)
        {
            var target = layout.Target(name);
            if (!File.Exists(target) || Hash(target) != hash)
                throw new IOException("An update file was changed outside VN Revival: " + name);
        }
        foreach (var name in changes)
        {
            var target = layout.Target(name);
            if (name != Marker && !installed.Files.ContainsKey(name) && File.Exists(target))
                throw new IOException("An update file was changed outside VN Revival: " + name);
            if (File.Exists(target))
            {
                var backup = layout.Backup(name);
                Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                using var input = File.OpenRead(target);
                using var output = File.Create(backup);
                input.CopyTo(output);
                output.Flush(true);
            }
        }

        beforeCommit?.Invoke();
        var journal = new[] { staged.Version.ToString() }.Concat(changes);
        WriteDurable(layout.Journal + ".tmp", System.Text.Encoding.UTF8.GetBytes(string.Join('\n', journal)));
        File.Move(layout.Journal + ".tmp", layout.Journal);
        try
        {
            foreach (var name in changes)
            {
                var target = layout.Target(name);
                var source = layout.Staged(name);
                if (name == Marker || staged.Files.ContainsKey(name))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    Replace(source, target);
                }
                else
                    File.Delete(target);
                afterFile?.Invoke();
            }
        }
        finally
        {
            Recover(layout);
        }
    }

    internal static void Recover(Layout layout)
    {
        var entries = File.ReadAllLines(layout.Journal);
        var version = ReadVersion(entries[0]);
        if (ReadMarker(File.ReadAllBytes(layout.Target(Marker))).Version != version)
        {
            foreach (var name in entries.Skip(1).Reverse())
            {
                var target = layout.Target(name);
                var backup = layout.Backup(name);
                if (File.Exists(backup))
                {
                    var temporary = backup + ".restore";
                    File.Copy(backup, temporary, true);
                    Replace(temporary, target);
                }
                else
                    File.Delete(target);
            }
        }
        File.Delete(layout.Journal);
        Directory.Delete(layout.Transaction, true);
    }

    private static void EnsureGameClosed()
    {
        foreach (var process in Process.GetProcessesByName("ATLYSS"))
            using (process)
                if (!process.HasExited)
                    throw new IOException("ATLYSS is running. The update will retry later.");
    }

    private static void Replace(string source, string target)
    {
        if (File.Exists(target))
            File.Replace(source, target, null);
        else
            File.Move(source, target);
    }

    private static void WriteDurable(string path, byte[] content)
    {
        using var stream = File.Create(path);
        stream.Write(content);
        stream.Flush(true);
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using var input = entry.Open();
        using var output = new MemoryStream();
        CopyBounded(input, output, entry.Length);
        return output.ToArray();
    }

    private static void CopyBounded(Stream input, Stream output, long length)
    {
        var buffer = new byte[65536];
        int read;
        while ((read = input.Read(buffer)) != 0)
        {
            length -= read;
            if (length < 0) throw new InvalidDataException("Unexpected update entry size.");
            output.Write(buffer, 0, read);
        }
        if (length != 0) throw new InvalidDataException("Truncated update entry.");
    }

    private static async Task<byte[]> ReadBounded(HttpResponseMessage response, int limit, CancellationToken token)
    {
        if (response.Content.Headers.ContentLength > limit)
            throw new InvalidDataException("Update response exceeds its allowed size.");
        using var input = await response.Content.ReadAsStreamAsync(token);
        using var output = new MemoryStream();
        var buffer = new byte[65536];
        int read;
        while ((read = await input.ReadAsync(buffer, token)) != 0)
        {
            if (output.Length + read > limit) throw new InvalidDataException("Update response exceeds its allowed size.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    internal static Release ReadMarker(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes);
        var record = document.RootElement;
        if (record.GetProperty("schemaVersion").GetInt32() != 1)
            throw new InvalidDataException("Unsupported update inventory.");
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in record.GetProperty("files").EnumerateObject())
        {
            ValidatePath(property.Name);
            if (property.Name.Equals(Marker, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("An update inventory cannot own itself.");
            files.Add(property.Name, ReadHash(property.Value.GetString()));
        }
        if (!files.ContainsKey("languages/VNRevival.Atlyss.Ui.dll")
            || !files.ContainsKey("languages/VNRevival.Atlyss.Update.exe")
            || !files.ContainsKey("loader/Localyssation.dll"))
            throw new InvalidDataException("Incomplete ATLYSS plugin inventory.");
        return new Release(ReadVersion(record.GetProperty("version").GetString()),
            ReadHash(record.GetProperty("gameAssemblySha256").GetString()), files);
    }

    private static Version ReadVersion(string? value) => value != null
        && Regex.IsMatch(value, @"\A(0|[1-9][0-9]{0,5})(\.(0|[1-9][0-9]{0,5})){2}\z")
        ? Version.Parse(value) : throw new InvalidDataException("Invalid ATLYSS update version.");
    private static string ReadHash(string? value) => value != null && Regex.IsMatch(value, @"\A[a-f0-9]{64}\z")
        ? value : throw new InvalidDataException("Invalid ATLYSS update checksum.");
    private static string HashBytes(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static string Hash(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
    }

    internal static void ValidatePath(string name)
    {
        if (!Regex.IsMatch(name, @"\A(languages|loader)/[a-zA-Z0-9_][a-zA-Z0-9._-]*(/[a-zA-Z0-9_][a-zA-Z0-9._-]*)*\z")
            || name.Split('/').Any(part => part.EndsWith('.')
                || Regex.IsMatch(part.Split('.')[0], @"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z", RegexOptions.IgnoreCase)))
            throw new InvalidDataException("Unsafe update file path: " + name);
    }

    internal sealed record Release(Version Version, string GameHash, Dictionary<string, string> Files);

    internal sealed class Layout
    {
        private readonly string languages;
        private readonly string loader;
        public string Cache { get; }
        public string Transaction => Path.Combine(Cache, "transaction");
        public string Journal => Path.Combine(Transaction, "journal");
        public string GameAssembly { get; }

        internal Layout(string plugins, string languages, string loader, string gameData)
        {
            plugins = Path.TrimEndingDirectorySeparator(Path.GetFullPath(plugins));
            this.languages = Path.GetFullPath(languages);
            this.loader = Path.GetFullPath(loader);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!Path.GetFileName(plugins).Equals("plugins", comparison)
                || !this.languages.StartsWith(plugins + Path.DirectorySeparatorChar, comparison)
                || !this.loader.StartsWith(plugins + Path.DirectorySeparatorChar, comparison)
                || this.languages.Equals(this.loader, comparison)
                || this.languages.StartsWith(this.loader + Path.DirectorySeparatorChar, comparison)
                || this.loader.StartsWith(this.languages + Path.DirectorySeparatorChar, comparison))
                throw new InvalidDataException("The update components must be in one BepInEx profile.");
            Cache = Path.Combine(Path.GetDirectoryName(plugins)!, "cache", "VNRevival.ATLYSS.Update");
            GameAssembly = Path.Combine(Path.GetFullPath(gameData), "Managed", "Assembly-CSharp.dll");
            RejectLinks(Transaction);
        }

        internal string Target(string name)
        {
            ValidatePath(name);
            var root = name.StartsWith("languages/", StringComparison.Ordinal) ? languages : loader;
            var result = Path.Combine(root, name[(name.IndexOf('/') + 1)..].Replace('/', Path.DirectorySeparatorChar));
            RejectLinks(result);
            return result;
        }

        private static void RejectLinks(string path)
        {
            var root = Path.GetPathRoot(path);
            for (var current = path; current != null; current = Path.GetDirectoryName(current))
            {
                // Wine can expose a DOS drive root as a reparse point. The drive root is
                // already the path anchor, while any link below it can redirect writes.
                if (OperatingSystem.IsWindows() && root?.Length == 3 && root[1] == ':'
                    && current.Equals(root, StringComparison.OrdinalIgnoreCase))
                    break;
                if ((File.Exists(current) || Directory.Exists(current)) && File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("Update destination has a filesystem link: " + current);
            }
        }

        internal string Staged(string name) => Path.Combine(Transaction, "staged", name);
        internal string Backup(string name) => Path.Combine(Transaction, "backup", name);
    }
}
