using KControl.Core.Input;

namespace KControl.Prototype;

/// <summary>Utilidades de consola compartidas por los modos del prototipo.</summary>
internal static class ConsoleUi
{
    public static ConsoleColor ColorFor(int deviceId) => (deviceId % 6) switch
    {
        1 => ConsoleColor.Cyan,
        2 => ConsoleColor.Magenta,
        3 => ConsoleColor.Green,
        4 => ConsoleColor.Yellow,
        5 => ConsoleColor.Blue,
        _ => ConsoleColor.White,
    };

    public static void WriteLine(ConsoleColor color, string text)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ForegroundColor = previous;
    }

    public static void Separator() => Console.WriteLine(new string('─', 60));

    public static void PrintKeyboards(IReadOnlyList<KeyboardDevice> keyboards)
    {
        Console.WriteLine($"Teclados detectados por Interception: {keyboards.Count}");
        foreach (var kb in keyboards)
        {
            WriteLine(ColorFor(kb.DeviceId), $"  Teclado {kb.DeviceId}: {kb.HardwareId}");
        }
        Console.WriteLine();
    }
}
