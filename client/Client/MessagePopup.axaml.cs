using Avalonia.Controls;

namespace RoadFighter.Client;

/// <summary>Всплывающее предупреждение поверх экрана: текст и кнопка «ок» (или клик по затемнению).</summary>
public sealed partial class MessagePopup : UserControl
{
    public MessagePopup()
    {
        InitializeComponent();
        OkButton.Click += (_, _) => IsVisible = false;
        Backdrop.PointerPressed += (_, _) => IsVisible = false;
    }

    public void Show(string text)
    {
        Message.Text = text;
        IsVisible = true;
    }
}
