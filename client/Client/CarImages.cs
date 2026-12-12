using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Боковые картинки для лобби и магазина и спрайты для гонки по номеру скина.
/// </summary>
public static class CarImages
{
    public static Bitmap Lobby(byte number = CarSkins.Starter)
    {
        using var stream = AssetLoader.Open(new Uri(AssetUri("lobby", $"skin{CarSkins.OrStarter(number)}_side.png")));
        return new Bitmap(stream);
    }

    /// <summary>Путь к спрайту машины для гонки (игровое поле само обрезает и масштабирует картинку).</summary>
    public static string GameUri(byte number) => AssetUri("game", $"skin{CarSkins.OrStarter(number)}_above.png");

    private static string AssetUri(string folder, string file) => $"avares://RoadFighter.Client/Assets/Cars/{folder}/{file}";
}
