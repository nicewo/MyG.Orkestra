using System.Configuration;
using System.Data;
using System.Windows;

namespace MyG.Orkestra.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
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
            var root = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyGTech");
            var oldDir = System.IO.Path.Combine(root, "JARVIS");
            var newDir = System.IO.Path.Combine(root, "Orkestra");
            if (System.IO.Directory.Exists(oldDir) && !System.IO.Directory.Exists(newDir))
            {
                System.IO.Directory.Move(oldDir, newDir);
            }
        }
        catch
        {
            // Taşıma başarısız olursa uygulama yeni (boş) geçmişle açılır; eski klasör yerinde kalır.
        }
    }
}

