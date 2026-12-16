using System.Text.RegularExpressions;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Tests;

/// <summary>
/// Протокол в коде совпадает с документом <c>docs/messages.md</c>: те же коды пакетов с теми же именами,
/// те же коды ошибок и та же версия. Если тест упал — протокол поменяли, а документ нет (или наоборот).
/// </summary>
public sealed class ProtocolDocumentationTests
{
    private static readonly Lazy<string> Document = new(() => File.ReadAllText(FindDocument()));

    [Fact]
    public void Document_DescribesCurrentProtocolVersion()
    {
        var title = Document.Value.Split('\n')[0];
        Assert.Contains($"(v{ProtocolConstants.Version})", title);
    }

    [Fact]
    public void EveryPacketType_IsDocumentedWithSameCodeAndName()
    {
        var documented = DocumentedPackets();
        var missing = Enum.GetValues<PacketType>()
            .Where(type => !documented.TryGetValue((ushort)type, out var name) || name != type.ToString())
            .Select(type => $"0x{(ushort)type:X4} {type}")
            .ToList();

        Assert.True(missing.Count == 0, "Нет в docs/messages.md (или там другое имя): " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryDocumentedPacket_ExistsInCode()
    {
        var extra = DocumentedPackets()
            .Where(p => !Enum.IsDefined(typeof(PacketType), p.Key))
            .Select(p => $"0x{p.Key:X4} {p.Value}")
            .ToList();

        Assert.True(extra.Count == 0, "Описаны в docs/messages.md, но нет в PacketType: " + string.Join(", ", extra));
    }

    [Fact]
    public void ErrorCodes_MatchDocument()
    {
        var documented = DocumentedErrorCodes();
        var inCode = Enum.GetValues<ErrorCode>().ToDictionary(code => (ushort)code, code => code.ToString());

        var missing = inCode.Where(c => !documented.TryGetValue(c.Key, out var name) || name != c.Value)
            .Select(c => $"{c.Key} {c.Value}");
        var extra = documented.Where(c => !inCode.ContainsKey(c.Key)).Select(c => $"{c.Key} {c.Value}");

        Assert.Empty(missing);
        Assert.Empty(extra);
    }

    /// <summary>Строки таблиц вида <c>| `0x0001` | `Hello` | …</c>.</summary>
    private static Dictionary<ushort, string> DocumentedPackets() =>
        Regex.Matches(Document.Value, @"^\|\s*`0x(?<code>[0-9A-Fa-f]{4})`\s*\|\s*`(?<name>\w+)`", RegexOptions.Multiline)
            .ToDictionary(m => Convert.ToUInt16(m.Groups["code"].Value, 16), m => m.Groups["name"].Value);

    /// <summary>Таблица «Коды ошибок»: в каждой строке две пары «код | `Имя`».</summary>
    private static Dictionary<ushort, string> DocumentedErrorCodes()
    {
        var start = Document.Value.IndexOf("## Коды ошибок", StringComparison.Ordinal);
        Assert.True(start >= 0, "В docs/messages.md нет раздела «Коды ошибок».");
        var next = Document.Value.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        var section = next < 0 ? Document.Value[start..] : Document.Value[start..next];

        return Regex.Matches(section, @"\|\s*(?<code>\d+)\s*\|\s*`(?<name>\w+)`")
            .ToDictionary(m => ushort.Parse(m.Groups["code"].Value), m => m.Groups["name"].Value);
    }

    /// <summary>Ищет docs/messages.md, поднимаясь от папки сборки тестов к корню репозитория.</summary>
    private static string FindDocument()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "docs", "messages.md");
            if (File.Exists(path))
                return path;
        }

        throw new FileNotFoundException("Не найден docs/messages.md выше папки " + AppContext.BaseDirectory);
    }
}
