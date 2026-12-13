using Velopack;

namespace MyG.Orkestra.App;

/// <summary>
/// Giriş noktası: önce Velopack kurulum/güncelleme/kaldırma kancaları (bu durumlarda program açılmadan çıkar), sonra WPF.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main()
    {
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
