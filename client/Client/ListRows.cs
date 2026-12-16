using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RoadFighter.Client;

/// <summary>Общие элементы строк в списках игроков: кружок статуса, ник и серая кнопка действия.</summary>
internal static class ListRows
{
    public const double RowHeight = 43;

    private static readonly IBrush OnlineBrush = new SolidColorBrush(Color.Parse("#8CC77A"));
    private static readonly IBrush OfflineBrush = new SolidColorBrush(Color.Parse("#E88A99"));
    private static readonly IBrush ButtonBrush = new SolidColorBrush(Color.Parse("#D9D9D9"));

    /// <summary>Кружок статуса: зелёный — в сети, красный — нет.</summary>
    public static Ellipse StatusDot(bool online) => new()
    {
        Width = 16,
        Height = 16,
        Fill = online ? OnlineBrush : OfflineBrush,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Ник игрока; длинный обрезается многоточием.</summary>
    public static TextBlock PlayerName(string login, double fontSize = 32) => new()
    {
        Text = login,
        FontSize = fontSize,
        FontWeight = FontWeight.SemiBold,
        Foreground = Brushes.White,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 12, 0),
    };

    /// <summary>Серая кнопка в строке списка («добавить в команду», «да» и т. п.).</summary>
    public static Button ActionButton(string text, double width, double fontSize, Action onClick)
    {
        var button = new Button
        {
            Content = text,
            Width = width,
            Height = RowHeight,
            Padding = new Thickness(0),
            FontSize = fontSize,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.Black,
            Background = ButtonBrush,
            CornerRadius = new CornerRadius(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        button.Click += (_, _) => onClick();
        return button;
    }

    /// <summary>Кладёт элемент в колонку строки-сетки.</summary>
    public static T InColumn<T>(this T control, int column) where T : Control
    {
        Grid.SetColumn(control, column);
        return control;
    }
}
