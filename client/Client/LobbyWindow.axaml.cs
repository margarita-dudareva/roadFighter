using Avalonia.Controls;
using Avalonia.Input;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

public sealed partial class LobbyWindow : Window
{
    public LobbyWindow()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
        FriendsTitle.PointerPressed += (_, _) => ShowFriends(true);
        Friends.BackRequested += (_, _) => ShowFriends(false);

        // Пока нет подключения к серверу: RF_DEMO=1 заполняет «Друзья» и «Игроки онлайн» тестовыми данными, а поиск «находит» любого.
        if (Environment.GetEnvironmentVariable("RF_DEMO") == "1")
        {
            Friends.SetOnlinePlayers(Enumerable.Range(1, 40).Select(i => new OnlinePlayerInfo(i, $"Player{i}", i % 7 == 0)));
            Friends.SetFriends(Enumerable.Range(1, 30).Select(i => new FriendInfo(i, $"Friend{i}", i % 3 != 0, 0)));
            Friends.SearchRequested += query => Friends.ShowSearchResult(new PlayerFoundMessage(7, query, false, true));
        }
    }

    private void ShowFriends(bool visible)
    {
        Friends.IsVisible = visible;
        LobbyView.IsVisible = !visible;
    }

    // Esc: из вкладки — назад в лобби, из лобби — закрыть окно (пока нет кнопки «Выход»).
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        if (Friends.IsVisible)
            ShowFriends(false);
        else
            Close();
    }
}
