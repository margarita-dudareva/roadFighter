using Avalonia.Controls;

namespace RoadFighter.Client;

/// <summary>Всплывающее окно «Ник хочет играть с вами. Да / Нет» — приглашение друга в комнату.</summary>
public sealed partial class GameInvitePopup : UserControl
{
    public GameInvitePopup()
    {
        InitializeComponent();
        YesButton.Click += (_, _) => Answered?.Invoke(true);
        NoButton.Click += (_, _) => Answered?.Invoke(false);
    }

    /// <summary>Игрок ответил: <c>true</c> — «да», <c>false</c> — «нет».</summary>
    public event Action<bool>? Answered;

    public void Show(string fromLogin)
    {
        Message.Text = $"{fromLogin} хочет играть с вами.\nПрисоединиться?";
        IsVisible = true;
    }
}
