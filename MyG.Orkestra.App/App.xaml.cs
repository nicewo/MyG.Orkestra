using System.IO;
using System.Windows;

namespace MyG.Orkestra.App;

public partial class App : Application
{
    /// <summary>
    /// Eski adla (MyG JARVIS) kalan sohbet geçmişini yeni klasöre bir kez taşır:
    /// %LOCALAPPDATA%\MyGTech\JARVIS → %LOCALAPPDATA%\MyGTech\Orkestra
    /// </summary>
    static App()
    {
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyGTech");
            var oldDir = Path.Combine(root, "JARVIS");
            var newDir = Path.Combine(root, "Orkestra");
            if (Directory.Exists(oldDir) && !Directory.Exists(newDir))
                Directory.Move(oldDir, newDir);
        }
        catch (IOException)
        {
            // Taşıma başarısız olursa uygulama yeni (boş) geçmişle açılır; eski klasör yerinde kalır.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
