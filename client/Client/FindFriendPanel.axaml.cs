using Avalonia.Controls;
using Avalonia.Input;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>Колонка «Найти друга»: поле поиска (ник или id) и найденный игрок с кнопкой «добавить в друзья».</summary>
public sealed partial class FindFriendPanel : UserControl
{
    private string? _foundLogin;

    public FindFriendPanel()
    {
        InitializeComponent();
        SearchButton.PointerPressed += (_, _) => Search();
        Query.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                Search();
        };
        AddButton.Click += (_, _) =>
        {
            if (_foundLogin is not null)
                AddFriendRequested?.Invoke(_foundLogin);
        };
    }

    /// <summary>Игрок ввёл запрос (ник или id) и нажал Enter или лупу.</summary>
    public event Action<string>? SearchRequested;

    /// <summary>Нажата «добавить в друзья» у найденного игрока; аргумент — ник.</summary>
    public event Action<string>? AddFriendRequested;

    /// <summary>Показывает найденного игрока. Если он уже друг, кнопки нет.</summary>
    public void ShowFound(PlayerFoundMessage player)
    {
        _foundLogin = player.Login;
        ResultName.Text = player.Login;
        AddButton.IsVisible = !player.IsFriend;
        Message.IsVisible = false;
        Result.IsVisible = true;
    }

    /// <summary>Показывает текст вместо результата, например «Пользователь не найден».</summary>
    public void ShowMessage(string text)
    {
        _foundLogin = null;
        Result.IsVisible = false;
        Message.Text = text;
        Message.IsVisible = true;
    }

    private void Search()
    {
        var query = Query.Text?.Trim() ?? string.Empty;
        if (query.Length == 0)
        {
            ShowMessage("Введите ник или id игрока.");
            return;
        }

        SearchRequested?.Invoke(query);
    }
}
