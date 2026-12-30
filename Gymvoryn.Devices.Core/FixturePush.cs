namespace Gymvoryn.Devices.Core;

public sealed record FixturePush(Guid Device, string Serial, string Firmware, string Kind,
    Scan[] Records, Guid? Command = null);
public sealed record FixtureReceipt(string State, Guid? Command = null, string? Action = null);
public interface IFixtureInbox
{
    Task<FixtureReceipt> Receive(FixturePush packet, ReadOnlyMemory<byte> credential, CancellationToken token);
}
