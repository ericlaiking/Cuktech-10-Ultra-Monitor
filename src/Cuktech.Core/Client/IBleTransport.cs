namespace Cuktech.Core.Client;

public sealed record DiscoveredCharger(
    string Address,
    string Name,
    int Rssi,
    string? Mac,
    ushort? Pdid,
    bool LikelyCuktech10Ultra
);

public interface IBleTransport : IAsyncDisposable
{
    bool IsConnected { get; }
    string? ResolvedAddress { get; }

    event Action? Disconnected;

    Task ConnectAsync(CancellationToken ct = default);
    Task DisconnectAsync(CancellationToken ct = default);
    Task<byte[]> ReadGattCharAsync(Guid charUuid, CancellationToken ct = default);
    Task WriteGattCharAsync(Guid charUuid, byte[] data, bool withResponse = false, CancellationToken ct = default);
    Task StartNotifyAsync(Guid charUuid, Action<byte[]> callback, CancellationToken ct = default);
    Task StopNotifyAsync(Guid charUuid, CancellationToken ct = default);
}
