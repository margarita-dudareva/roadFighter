using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>Панель чата команды в лобби: история сообщений комнаты и строка ввода.</summary>
public sealed partial class RoomChatPanel : UserControl
{
    private static readonly IBrush NoticeBrush = new SolidColorBrush(Color.Parse("#FFABAD"));

    private RoomChat? _chat;

    public RoomChatPanel()
    {
        InitializeComponent();
        SendButton.Click += (_, _) => SendInput();
        Input.KeyDown += OnInputKeyDown;
    }

    public void Attach(RoomChat chat)
    {
        _chat = chat;
        chat.MessageAdded += AddLine;
        chat.NoticeShown += AddNotice;
        chat.Cleared += () => Lines.Children.Clear();
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SendInput();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            // Esc не должен долетать до окна (там он закрывает экран), только убираем фокус со строки
            TopLevel.GetTopLevel(this)?.FocusManager?.ClearFocus();
            e.Handled = true;
        }
    }

    private void SendInput()
    {
        if (string.IsNullOrWhiteSpace(Input.Text))
            return;
        _chat?.Send(Input.Text);
        Input.Text = string.Empty;
    }

    private void AddLine(RoomChatBroadcastMessage message)
    {
        var mine = string.Equals(message.SenderLogin, _chat?.MyLogin, StringComparison.CurrentCultureIgnoreCase);
        Append(new TextBlock
        {
            FontSize = 24,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            Inlines = new InlineCollection
            {
                new Run($"{message.SenderLogin}: ")
                {
                    FontWeight = FontWeight.Bold,
                    Foreground = mine ? new SolidColorBrush(Color.Parse("#B4E6A7")) : Brushes.White,
                },
                new Run(message.Text),
            },
        });
    }

    private void AddNotice(string text) =>
        Append(new TextBlock { Text = text, FontSize = 22, FontStyle = FontStyle.Italic, Foreground = NoticeBrush, TextWrapping = TextWrapping.Wrap });

    private void Append(TextBlock line)
    {
        Lines.Children.Add(line);
        if (Lines.Children.Count > RoomChat.HistorySize)
            Lines.Children.RemoveAt(0);
        // прокрутить после разметки новой строки, иначе её высота ещё неизвестна
        Dispatcher.UIThread.Post(Scroll.ScrollToEnd, DispatcherPriority.Background);
    }
}
