using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

const string ui = "languages/VNRevival.Atlyss.Ui.dll";
const string engine = "loader/Localyssation.dll";
const string worker = "languages/VNRevival.Atlyss.Update.exe";
const string marker = "languages/release-update.json";
const string newFile = "languages/ru/new.yml";
const string removed = "languages/ru/old.yml";
var root = args.Length == 0 ? Directory.CreateTempSubdirectory("atlyss-updater-test-").FullName
    : Directory.CreateDirectory(Path.Combine(Path.GetFullPath(args[0]), "atlyss-updater-test-" + Guid.NewGuid())).FullName;
if (OperatingSystem.IsMacOS() && root.StartsWith("/var/", StringComparison.Ordinal))
    root = "/private" + root;
try
{
    var plugins = Path.Combine(root, "BepInEx", "plugins");
    // r2modman can place both components inside a package- or author-named directory.
    var languages = Path.Combine(plugins, "VNRevival-ATLYSS_Localization", "Languages");
    var loader = Path.Combine(plugins, "VNRevival-ATLYSS_Localization", "Engine");
    var game = Path.Combine(root, "ATLYSS_Data");
    var layout = new Updater.Layout(plugins, languages, loader, game);
    var originalFiles = new Dictionary<string, string> { [ui] = "old-ui", [engine] = "old-loader", [worker] = "worker", [removed] = "old" };
    var newFiles = new Dictionary<string, string> { [ui] = "new-ui", [engine] = "new-loader", [worker] = "worker", [newFile] = "new" };
    var settings = Path.Combine(root, "BepInEx", "config", "localyssation.cfg");
    var save = Path.Combine(root, "Saves", "character");
    var mod = Path.Combine(plugins, "Homebrewery", "custom.json");
    foreach (var file in new[] { settings, save, mod }) Put(file, "user owned");
    Put(layout.GameAssembly, "game build");
    foreach (var (name, contents) in originalFiles) Put(layout.Target(name), contents);
    var gameHash = Hash("game build");
    Put(layout.Target(marker), Inventory("0.1.2", gameHash, originalFiles));
    var installed = Updater.ReadMarker(File.ReadAllBytes(layout.Target(marker)));

    if (!OperatingSystem.IsWindows())
    {
        var redirected = Path.Combine(languages, "redirected");
        Directory.CreateSymbolicLink(redirected, Path.GetDirectoryName(settings)!);
        Expect<IOException>(() => layout.Target("languages/redirected/localyssation.cfg"), "filesystem link");
        Directory.Delete(redirected);
    }

    using (var invalid = Package(newFiles, gameHash, tamper: true))
        Expect<InvalidDataException>(() => Updater.Stage(invalid, layout, installed, new Version(0, 1, 3)), "checksum");
    using (var incompatible = Package(newFiles, Hash("another game build")))
        Check(Updater.Stage(incompatible, layout, installed, new Version(0, 1, 3)) == null, "different game build declined");
    Expect<InvalidDataException>(() => Updater.ValidatePath("languages/../config/test"), "Unsafe update file path");
    Expect<InvalidDataException>(() => Updater.ValidatePath("languages/aux.dll"), "Unsafe update file path");

    using var valid = Package(newFiles, gameHash);
    var staged = Updater.Stage(valid, layout, installed, new Version(0, 1, 3))!;
    Check(staged != null, "fixture update staged");
    Check(File.ReadAllText(layout.Target(ui)) == "old-ui", "download staging leaves the live plugin untouched");
    Put(layout.Target(newFile), "local file");
    Expect<IOException>(() => Updater.Install(layout, installed, staged!), "changed outside VN Revival");
    Check(File.ReadAllText(layout.Target(newFile)) == "local file", "local file collision is untouched");
    File.Delete(layout.Target(newFile));

    Expect<IOException>(() => Updater.Install(layout, installed, staged!,
        () => throw new IOException("injected interruption")), "injected interruption");
    Check(originalFiles.All(entry => File.ReadAllText(layout.Target(entry.Key)) == entry.Value), "rollback restored the exact original files");
    Check(!File.Exists(layout.Target(newFile)) && !File.Exists(layout.Journal), "rollback removed partial additions and the journal");
    Check(Updater.ReadMarker(File.ReadAllBytes(layout.Target(marker))).Version == installed.Version, "rollback kept the old version");

    var retry = Updater.Stage(valid, layout, installed, new Version(0, 1, 3))!;
    Updater.Install(layout, installed, retry);
    Check(newFiles.All(entry => File.ReadAllText(layout.Target(entry.Key)) == entry.Value), "retry installed every new file");
    Check(!File.Exists(layout.Target(removed)) && !File.Exists(layout.Journal), "obsolete owned file and journal removed");
    Check(Updater.ReadMarker(File.ReadAllBytes(layout.Target(marker))).Version == new Version(0, 1, 3), "release marker committed last");
    Check(new[] { settings, save, mod }.All(path => File.ReadAllText(path) == "user owned"), "settings, save and another plugin preserved");
    Console.WriteLine("ATLYSS update tests passed.");
}
finally
{
    Directory.Delete(root, true);
}

static void Check(bool condition, string assertion)
{
    if (!condition) throw new InvalidOperationException(assertion);
}

static void Expect<T>(Action action, string expectedMessage) where T : Exception
{
    try { action(); }
    catch (T error) when (error.Message.Contains(expectedMessage, StringComparison.Ordinal)) { return; }
    throw new InvalidOperationException("Expected " + expectedMessage);
}

static void Put(string path, string text)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
}

static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

static string Inventory(string version, string gameHash, Dictionary<string, string> files) => JsonSerializer.Serialize(new
{
    schemaVersion = 1, version, gameAssemblySha256 = gameHash, files = files.ToDictionary(row => row.Key, row => Hash(row.Value)),
});

static ZipArchive Package(Dictionary<string, string> files, string gameHash, bool tamper = false)
{
    var data = new MemoryStream();
    using (var archive = new ZipArchive(data, ZipArchiveMode.Create, true))
    {
        foreach (var (name, content) in files)
        {
            var component = name.StartsWith("languages/") ? "Languages" : "Localyssation";
            var file = name[(name.IndexOf('/') + 1)..];
            using var writer = new StreamWriter(archive.CreateEntry($"BepInEx/plugins/VNRevival.ATLYSS.{component}/{file}").Open());
            writer.Write(tamper ? "modified" : content);
        }
        using var markerWriter = new StreamWriter(archive.CreateEntry("BepInEx/plugins/VNRevival.ATLYSS.Languages/release-update.json").Open());
        markerWriter.Write(Inventory("0.1.3", gameHash, files));
    }
    return new ZipArchive(data, ZipArchiveMode.Read);
}
