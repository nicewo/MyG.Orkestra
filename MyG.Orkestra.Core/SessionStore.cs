using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyG.Orkestra.Core;

/// <summary>
/// Sohbet geçmişini (chats.json) okur/yazar. Bozuk dosya asla üzerine yazılmaz: önce
/// chats.corrupt-&lt;tarih&gt;.json adıyla kenara alınır, kullanıcıya uyarı döner.
/// </summary>
public sealed class SessionStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string FilePath { get; }

    public SessionStore(string filePath) => FilePath = filePath;

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyGTech", "Orkestra");

    public static SessionStore CreateDefault() => new(Path.Combine(DefaultDirectory, "chats.json"));

    /// <summary>Oturumları yükler. Warning doluysa kullanıcıya gösterilmelidir.</summary>
    public (List<OrkSession> Sessions, string? Warning) Load()
    {
        if (!File.Exists(FilePath))
            return ([], null);

        try
        {
            var json = File.ReadAllText(FilePath);
            if (string.IsNullOrWhiteSpace(json))
                return ([], null);

            var sessions = JsonSerializer.Deserialize<List<OrkSession>>(json, JsonOptions) ?? [];
            sessions.RemoveAll(s => s is null);
            foreach (var session in sessions)
            {
                session.Messages ??= [];
                session.Messages.RemoveAll(m => m is null);
                foreach (var message in session.Messages)
                    message.Normalize();
            }
            return (sessions, null);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            var backup = BackupCorruptFile();
            return ([], $"Sohbet geçmişi okunamadı ({ex.Message}). Dosya silinmedi, şuraya yedeklendi:\n{backup}");
        }
    }

    public void Save(IEnumerable<OrkSession> sessions)
    {
        var json = JsonSerializer.Serialize(sessions, JsonOptions);
        AtomicFile.WriteAllText(FilePath, json);
    }

    private string BackupCorruptFile()
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        var backup = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(FilePath)}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        File.Move(FilePath, backup, overwrite: true);
        return backup;
    }
}
