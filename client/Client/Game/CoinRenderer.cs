using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoadFighter.Shared.Game;

namespace RoadFighter.Client.Game;

/// <summary>
/// Монеты на трассе (<see cref="RaceWorld.Coins"/>). Каждая половина экрана рисует монеты своей машины:
/// подобранные ею исчезают только у неё. Картинка — та же монета, что в лобби (assets/categories/money.png).
/// </summary>
internal sealed class CoinRenderer
{
    private readonly Bitmap _coin = SpriteLoader.LoadCropped(
        "avares://RoadFighter.Client/Assets/Lobby/money.png", new SpriteSize(RaceRules.CoinSize, RaceRules.CoinSize));

    public void Draw(DrawingContext context, int offsetX, float distance, IReadOnlyList<RaceCoin> coins, Func<int, bool> taken)
    {
        var from = distance - RaceRules.CoinSize;
        var to = distance + RaceRules.ScreenHeight;
        for (var i = 0; i < coins.Count; i++)
        {
            var coin = coins[i];
            if (coin.WorldY < from)
                continue;
            if (coin.WorldY > to)
                break; // монеты отсортированы по WorldY — дальше только выше экрана
            if (taken(i))
                continue;

            var top = Math.Floor(RaceRules.ScreenHeight + distance - coin.WorldY - RaceRules.CoinSize);
            var left = offsetX + coin.X - RaceRules.CoinSize / 2;
            context.DrawImage(_coin, new Rect(left, top, RaceRules.CoinSize, RaceRules.CoinSize));
        }
    }
}
