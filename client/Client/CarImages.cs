using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Картинки машин игрока по коду предмета из инвентаря. Файлы лежат в assets/categories/player:
/// <c>lobby</c> — то, что видно в лобби и магазине, <c>game</c> — спрайт для самой гонки.
/// Новую машину добавляют сюда: код предмета → имя файла.
/// </summary>
public static class CarImages
{
    private static readonly Dictionary<string, (string Lobby, string Game)> Files = new()
    {
        [ItemCodes.StarterCar] = ("7f94971f-e563-4111-9b71-6dae208df840.png", "b2ed86c3-caf0-4fce-a0f8-4a6ba8751bee.png"),
    };

    /// <summary>Картинка машины для лобби. Неизвестный код — стартовая машина.</summary>
    public static Bitmap Lobby(string code) => Load("lobby", Resolve(code).Lobby);

    /// <summary>Спрайт машины для гонки. Неизвестный код — стартовая машина.</summary>
    public static Bitmap Game(string code) => Load("game", Resolve(code).Game);

    /// <summary>Путь к спрайту машины для гонки (игровое поле само обрезает и масштабирует картинку).</summary>
    public static string GameUri(string code) => AssetUri("game", Resolve(code).Game);

    private static (string Lobby, string Game) Resolve(string code) =>
        Files.TryGetValue(code, out var files) ? files : Files[ItemCodes.StarterCar];

    private static Bitmap Load(string folder, string file) => new(AssetLoader.Open(new Uri(AssetUri(folder, file))));

    private static string AssetUri(string folder, string file) => $"avares://RoadFighter.Client/Assets/Cars/{folder}/{file}";
}
