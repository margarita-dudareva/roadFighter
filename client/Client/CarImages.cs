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

    /// <summary>
    /// Почти все спрайты скинов нарисованы носом вниз и при загрузке разворачиваются.
    /// Скины 13–15 нарисованы носом вверх (сзади фонари и мотор) — их разворачивать не нужно.
    /// </summary>
    public static bool GameSpriteFacesUp(byte number) => CarSkins.OrStarter(number) is 13 or 14 or 15;

    private static string AssetUri(string folder, string file) => $"avares://RoadFighter.Client/Assets/Cars/{folder}/{file}";
}
