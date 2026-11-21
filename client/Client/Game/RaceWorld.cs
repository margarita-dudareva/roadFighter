namespace RoadFighter.Client.Game;

/// <summary>
/// Мир одного заезда: трасса (с seed заезда), поток машин и грязь. Общий для физики (PlayerRace) и отрисовки.
/// Размеры спрайтов передаёт TrafficRenderer — у всех клиентов картинки одни и те же, значит и хитбоксы тоже.
/// </summary>
public sealed class RaceWorld
{
    public RaceWorld(TrackConfig config, TrafficSpriteInfo[] trafficSprites, int mudWidth, int mudHeight)
    {
        Config = config;
        Traffic = new TrafficSpawner(config, trafficSprites);
        Mud = new MudSpawner(config, mudWidth, mudHeight);
    }

    public TrackConfig Config { get; }
    public TrafficSpawner Traffic { get; }
    public MudSpawner Mud { get; }
}
