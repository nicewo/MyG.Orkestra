using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using MyG.Orkestra.Providers.Cli;

namespace MyG.Orkestra.Tests;

public class CodexSetupTests : IDisposable
{
    private const string Registry = "https://registry.test";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ork-setup-" + Guid.NewGuid().ToString("N"));

    public CodexSetupTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static byte[] Tarball(params (string Name, string Content)[] files)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gz, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)) };
                tar.WriteEntry(entry);
            }
        }
        return ms.ToArray();
    }

    private static byte[] CodexPackage(string version) => Tarball(
        ("package/package.json", "{}"),
        ("package/vendor/x86_64-pc-windows-msvc/codex-package.json",
            $$"""{"layoutVersion":1,"version":"{{version}}","entrypoint":"bin/codex.exe","resourcesDir":"codex-resources","pathDir":"codex-path"}"""),
        ("package/vendor/x86_64-pc-windows-msvc/bin/codex.exe", "fake-exe " + version),
        ("package/vendor/x86_64-pc-windows-msvc/codex-path/rg.exe", "rg"));

    private static string Integrity(byte[] data) => "sha512-" + Convert.ToBase64String(SHA512.HashData(data));

    private sealed class FakeRegistry(Func<string, HttpResponseMessage> handler) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            return Task.FromResult(handler(request.RequestUri!.ToString()));
        }
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    private static HttpResponseMessage Bytes(byte[] data) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };

    private (CodexSetup Setup, FakeRegistry Registry) Create(string version, byte[] package, string? integrity = null)
    {
        var tag = CodexSetup.PlatformTag;
        var full = $"{version}-{tag}";
        var tarUrl = $"{Registry}/@openai/codex/-/codex-{full}.tgz";
        var fake = new FakeRegistry(url => url == $"{Registry}/@openai/codex/{tag}"
            ? Json($$$"""{"name":"@openai/codex","version":"{{{full}}}","dist":{"tarball":"{{{tarUrl}}}","integrity":"{{{integrity ?? Integrity(package)}}}"}}""")
            : url == tarUrl ? Bytes(package) : new HttpResponseMessage(HttpStatusCode.NotFound));
        return (new CodexSetup(new HttpClient(fake), Registry, Path.Combine(_dir, "codex")), fake);
    }

    [Fact]
    public async Task Paket_indirilir_dogrulanir_ve_acilir()
    {
        var (setup, registry) = Create("0.177.4", CodexPackage("0.177.4"));
        var messages = new List<string>();
        await setup.InstallAsync(new SyncProgress(messages.Add), TestContext.Current.CancellationToken);

        Assert.NotNull(setup.ManagedExecutable);
        Assert.Equal("fake-exe 0.177.4", File.ReadAllText(setup.ManagedExecutable!));
        Assert.EndsWith(Path.Combine("bin", "codex.exe"), setup.ManagedExecutable);
        Assert.Equal($"0.177.4-{CodexSetup.PlatformTag}", setup.ManagedVersion);
        Assert.Contains(messages, m => m.Contains("SHA-512"));
        Assert.Empty(Directory.GetFiles(setup.InstallRoot, "*.tgz"));
        Assert.Equal(2, registry.Requests.Count);
    }

    [Fact]
    public async Task Butunluk_uyusmazsa_kurulmaz()
    {
        var (setup, _) = Create("0.177.4", CodexPackage("0.177.4"), integrity: Integrity(Encoding.UTF8.GetBytes("baska")));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => setup.InstallAsync(new SyncProgress(_ => { }), TestContext.Current.CancellationToken));
        Assert.Contains("SHA-512", ex.Message);
        Assert.Null(setup.ManagedExecutable);
        Assert.Empty(Directory.GetDirectories(setup.InstallRoot));
    }

    [Fact]
    public async Task Guvensiz_yol_reddedilir()
    {
        var evil = Tarball(("package/vendor/x86_64-pc-windows-msvc/../../../kacak.txt", "x"),
            ("package/vendor/x86_64-pc-windows-msvc/codex-package.json", "{}"));
        var (setup, _) = Create("0.1.0", evil);
        await Assert.ThrowsAsync<InvalidOperationException>(() => setup.InstallAsync(new SyncProgress(_ => { }), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(_dir, "kacak.txt")));
        Assert.Null(setup.ManagedExecutable);
    }

    [Fact]
    public async Task Yeni_surum_yanina_kurulur_eskisi_silinir()
    {
        var root = Path.Combine(_dir, "codex");
        var (first, _) = Create("0.177.4", CodexPackage("0.177.4"));
        await first.InstallAsync(new SyncProgress(_ => { }), TestContext.Current.CancellationToken);

        var (second, _) = Create("0.178.0", CodexPackage("0.178.0"));
        var (available, latest) = await second.CheckForUpdateAsync(TestContext.Current.CancellationToken);
        Assert.True(available);
        Assert.Equal($"0.178.0-{CodexSetup.PlatformTag}", latest);

        await second.InstallAsync(new SyncProgress(_ => { }), TestContext.Current.CancellationToken);
        Assert.Equal("fake-exe 0.178.0", File.ReadAllText(second.ManagedExecutable!));
        Assert.False(Directory.Exists(Path.Combine(root, $"0.177.4-{CodexSetup.PlatformTag}")));

        // Aynı sürüm tekrar kurulmaz (indirme yapılmaz).
        var (again, registry) = Create("0.178.0", CodexPackage("0.178.0"));
        await again.InstallAsync(new SyncProgress(_ => { }), TestContext.Current.CancellationToken);
        Assert.Single(registry.Requests);
    }

    [Fact]
    public async Task Yabanci_indirme_adresi_reddedilir()
    {
        var package = CodexPackage("0.1.0");
        var fake = new FakeRegistry(url => url.EndsWith("/" + CodexSetup.PlatformTag)
            ? Json($$$"""{"version":"0.1.0-{{{CodexSetup.PlatformTag}}}","dist":{"tarball":"https://kotu.example/codex.tgz","integrity":"{{{Integrity(package)}}}"}}""")
            : Bytes(package));
        var setup = new CodexSetup(new HttpClient(fake), Registry, Path.Combine(_dir, "codex"));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => setup.InstallAsync(new SyncProgress(_ => { }), TestContext.Current.CancellationToken));
        Assert.Contains("Beklenmeyen indirme adresi", ex.Message);
    }

    /// <summary>Progress&lt;T&gt; olayları başka iş parçacığına atar; testte sıralı toplamak için.</summary>
    private sealed class SyncProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }
}

public class ClaudeSetupTests
{
    [Theory]
    [InlineData("""{"loggedIn": true, "authMethod": "claude.ai"}""", true)]
    [InlineData("""{ "loggedIn": false, "authMethod": "none" }""", false)]
    [InlineData("Warning: x\n{\"loggedIn\": true}\n", true)]
    [InlineData("Logged in", null)]
    public void Giris_durumu_okunur(string output, bool? expected) =>
        Assert.Equal(expected, ClaudeSetup.ParseLoggedIn(output));
}
