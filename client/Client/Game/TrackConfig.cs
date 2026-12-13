using RoadFighter.Shared.Game;

namespace RoadFighter.Client.Game;

/// <summary>Геометрия, оформление и seed, с которыми клиент запускает заезд.</summary>
public sealed class TrackConfig
{
    // Размеры экрана, кусков и машины — общие с сервером
    public const int ScreenWidth = RaceRules.ScreenWidth;
    public const int ScreenHeight = RaceRules.ScreenHeight;
    public const int HalfWidth = RaceRules.HalfWidth;
    public const int PieceWidth = RaceRules.PieceWidth;
    public const int PieceHeight = RaceRules.PieceHeight;
    public const int CarScreenY = RaceRules.CarScreenY;
    public const int CarWidth = RaceRules.CarWidth;
    public const int CarHeight = RaceRules.CarHeight;

    public required TrackLayout Layout { get; init; }
    public required TrackAppearance Appearance { get; init; }

    public int TrackPieces => Layout.TrackPieces;
    public string Theme => Appearance.Theme;
    public string TrackTexture => Appearance.TrackTexture;

    /// <summary>Seed заезда — от сервера (RaceStarted). Из него строится и декор, поэтому у всех он одинаковый.</summary>
    public int Seed { get; init; } = 12345;

    public string TextureFor(int piece)
    {
        if (piece == 0) return Appearance.StartTexture;
        if (!Layout.HasWolfChase && piece == TrackPieces - 1) return Appearance.FinishTexture;
        return TrackTexture;
    }
}
