using System.Text;

namespace MyG.Orkestra.Core;

/// <summary>
/// Dosyayı önce geçici dosyaya yazıp sonra yerine koyar. Yazma sırasında elektrik kesilse veya
/// uygulama çökse bile eski dosya bozulmadan kalır.
/// </summary>
public static class AtomicFile
{
    public static void WriteAllText(string path, string content)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(content);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch { /* geçici dosya bir sonraki açılışta önemsiz */ }
            }
        }
    }
}
