using System.Globalization;

namespace RoadFighter.Shared.Messages;

/// <summary>Номер скина совпадает с номером ресурса машины в лобби и заезде.</summary>
public static class CarSkins
{
    public const byte Starter = 1;
    public const byte Count = 15;
    public const int Price = 1000;

    public static bool IsValid(byte number) => number is >= Starter and <= Count;
    public static byte OrStarter(byte number) => IsValid(number) ? number : Starter;

    public static string CodeFor(byte number) =>
        number == Starter ? ItemCodes.StarterSkin : "skin" + number.ToString(CultureInfo.InvariantCulture);

    public static byte NumberFor(string? code)
    {
        if (code == ItemCodes.StarterSkin)
            return Starter;

        return code is not null && code.StartsWith("skin", StringComparison.Ordinal)
            && byte.TryParse(code.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && IsValid(number) && code == CodeFor(number) ? number : (byte)0;
    }

    public static byte EquippedNumber(IEnumerable<InventoryItemInfo> items) =>
        OrStarter(items.Where(item => item.Type == ItemType.Skin && item.Equipped && item.Quantity > 0)
            .Select(item => NumberFor(item.Code)).FirstOrDefault(IsValid));
}
