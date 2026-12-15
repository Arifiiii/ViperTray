using System.Buffers.Binary;

namespace ViperTray;

internal readonly record struct RazerCommand(byte Class, byte Id, byte PayloadLength);

internal readonly record struct Dpi(int X, int Y)
{
    public const int Minimum = 100;
    public const int Maximum = 20_000;
    public bool IsValid => X is >= Minimum and <= Maximum && Y is >= Minimum and <= Maximum;
    public override string ToString() => X == Y ? $"{X}" : $"X {X} / Y {Y}";
}

internal static class RazerReport
{
    public const int Length = 91; // Report ID 0 followed by 90 vendor bytes.
    public static readonly RazerCommand Battery = new(0x07, 0x80, 2);
    public static readonly RazerCommand Charging = new(0x07, 0x84, 2);
    public static readonly RazerCommand GetDpi = new(0x04, 0x85, 7);
    public static readonly RazerCommand SetDpi = new(0x04, 0x05, 7);

    private const int PayloadOffset = 9;
    private const int ChecksumOffset = 89;

    public static byte[] Create(int length, byte transaction, RazerCommand command, Dpi? dpi = null)
    {
        var report = new byte[length];
        report[2] = transaction;
        report[6] = command.PayloadLength;
        report[7] = command.Class;
        report[8] = command.Id;

        if (dpi is Dpi value)
        {
            report[PayloadOffset] = 1; // The Viper's DPI write uses the variable storage selector.
            BinaryPrimitives.WriteUInt16BigEndian(report.AsSpan(PayloadOffset + 1), (ushort)value.X);
            BinaryPrimitives.WriteUInt16BigEndian(report.AsSpan(PayloadOffset + 3), (ushort)value.Y);
        }

        for (int index = 3; index < ChecksumOffset; index++)
            report[ChecksumOffset] ^= report[index];
        return report;
    }

    public static bool Matches(byte[] response, RazerCommand command, int minimumPayload) =>
        response.Length >= Length && response[0] == 0 && response[1] is 1 or 2
        && response[3] == 0 && response[4] == 0 && response[5] == 0
        && response[6] >= minimumPayload && response[6] <= 80
        && response[7] == command.Class && response[8] == command.Id;

    public static int ReadBattery(byte[] reply) => (reply[PayloadOffset + 1] * 100 + 127) / 255;

    public static bool? ReadCharging(byte[] reply) => reply[PayloadOffset + 1] switch
    {
        0 => false,
        1 => true,
        _ => null
    };

    public static Dpi ReadDpi(byte[] reply) => new(
        BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(PayloadOffset + 1)),
        BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(PayloadOffset + 3)));
}
