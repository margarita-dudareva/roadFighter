using Avalonia.Controls;
using Avalonia.Input;

namespace RoadFighter.Client;

public sealed partial class LobbyWindow : Window
{
    public LobbyWindow()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
    }

    // Esc закрывает полноэкранное окно, пока в нём нет кнопки «Выход».
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Close();
    }
}
