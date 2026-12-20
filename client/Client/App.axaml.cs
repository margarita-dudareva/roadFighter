using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace RoadFighter.Client;

/// <summary>
/// Приложение Avalonia: при запуске открывает главное окно <see cref="LobbyWindow"/> — в нём сначала вход, потом лобби.
/// </summary>
public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new LobbyWindow();

        base.OnFrameworkInitializationCompleted();
    }
}
