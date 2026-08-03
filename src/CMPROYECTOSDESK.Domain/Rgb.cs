namespace CMPROYECTOSDESK.Domain;

/// <summary>Color sin canal alfa. Existe para poder razonar sobre contraste sin depender de WPF.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb White => new(0xFF, 0xFF, 0xFF);

    public static Rgb Black => new(0x00, 0x00, 0x00);

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";
}
