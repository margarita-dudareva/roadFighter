using Avalonia;

namespace RoadFighter.Client;

/// <summary>
/// Точка входа клиента: настраивает Avalonia и запускает приложение <see cref="App"/>.
/// </summary>
internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect();
}
