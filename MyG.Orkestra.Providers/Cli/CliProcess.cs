using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

namespace MyG.Orkestra.Providers.Cli;

/// <summary>Bir CLI'yi bulur (PATH, bilinen klasörler) ve satır satır çıktısını okuyarak çalıştırır.</summary>
public static class CliProcess
{
    /// <summary>
    /// Çalıştırılabilir dosyayı bulur. Windows'ta npm kurulumları .cmd kabuğu bırakır; doğrudan
    /// başlatılamadığı için cmd.exe üzerinden çağrılır (bkz. <see cref="CreateStartInfo"/>).
    /// </summary>
    public static string? Locate(string name, string? overridePath, IEnumerable<string>? extraCandidates = null)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
            return File.Exists(overridePath) ? Path.GetFullPath(overridePath) : null;

        var extensions = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat" } : new[] { "" };
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var dir in dirs)
        {
            foreach (var ext in extensions)
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim('"'), name + ext);
                    if (File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException) { /* PATH'te geçersiz karakterli girdi */ }
            }
        }

        foreach (var candidate in extraCandidates ?? [])
            if (File.Exists(candidate)) return candidate;

        return null;
    }

    public static ProcessStartInfo CreateStartInfo(string executable, IEnumerable<string> args, string workingDirectory)
    {
        // Çalışma klasörü yoksa Windows süreci "Dizin adı geçersiz" hatasıyla başlatmaz.
        Directory.CreateDirectory(workingDirectory);
        var isBatch = executable.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
                      || executable.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

        var psi = new ProcessStartInfo
        {
            FileName = isBatch ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : executable,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        if (isBatch)
        {
            // cmd /s /c "<komut satırı>": /s ile cmd yalnızca en dıştaki tırnakları atar, içtekiler korunur.
            var inner = string.Join(" ", new[] { executable }.Concat(args).Select(QuoteForCmd));
            psi.Arguments = $"/d /s /c \"{inner}\"";
        }
        else
        {
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);
        }
        return psi;
    }

    internal static string QuoteForCmd(string arg)
    {
        if (arg.Length == 0) return "\"\"";
        if (arg.IndexOfAny([' ', '\t', '&', '|', '<', '>', '^', '(', ')', ',', ';', '=']) < 0) return arg;
        return "\"" + arg.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>
    /// Süreci başlatır, stdin'e girdiyi yazar ve stdout satırlarını döndürür. İptal edilirse süreç ağacı
    /// sonlandırılır. Süreç sıfırdan farklı kodla biterse <see cref="CliExitException"/> fırlatılır.
    /// </summary>
    public static async IAsyncEnumerable<string> RunLinesAsync(ProcessStartInfo psi, string stdin,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var stderr = new StringBuilder();
        var lines = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) lines.Writer.TryComplete();
            else lines.Writer.TryWrite(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (stderr)
            {
                if (stderr.Length < 8000) stderr.AppendLine(e.Data);
            }
        };

        if (!process.Start())
            throw new InvalidOperationException($"{psi.FileName} başlatılamadı.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await using var registration = cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { /* zaten kapanmış */ }
        });

        try
        {
            await process.StandardInput.WriteAsync(stdin.AsMemory(), cancellationToken);
            await process.StandardInput.FlushAsync(cancellationToken);
        }
        catch (IOException)
        {
            // Süreç girdiyi okumadan kapandı; nedenini stderr/çıkış kodu söyler.
        }
        finally
        {
            try { process.StandardInput.Close(); } catch (IOException) { }
        }

        await foreach (var line in lines.Reader.ReadAllAsync(cancellationToken))
            yield return line;

        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0)
        {
            string err;
            lock (stderr) err = stderr.ToString().Trim();
            throw new CliExitException(process.ExitCode, err);
        }
    }
}

public sealed class CliExitException(int exitCode, string stderr)
    : Exception(string.IsNullOrWhiteSpace(stderr) ? $"CLI {exitCode} koduyla kapandı." : $"CLI {exitCode} koduyla kapandı: {Shorten(stderr)}")
{
    public int ExitCode { get; } = exitCode;
    public string StdErr { get; } = stderr;

    private static string Shorten(string text) => text.Length > 600 ? text[^600..] : text;
}
