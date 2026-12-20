using Avalonia.Controls;

namespace RoadFighter.Client;

/// <summary>Плашка «Ищем соперника» с управлением: видна, пока идёт быстрый поиск (<see cref="LobbyPresenter.SearchingChanged"/>).</summary>
public sealed partial class ControlsHintPanel : UserControl
{
    public ControlsHintPanel() => InitializeComponent();
}
