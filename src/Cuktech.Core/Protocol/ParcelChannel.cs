using System.Buffers.Binary;
using System.Threading.Channels;

namespace Cuktech.Core.Protocol;

public sealed class ParcelException : Exception
{
    public ParcelException(string message) : base(message) { }
}

public sealed record ReceivedParcel(byte DataType, byte[] Payload);

public static class ParcelProtocol
{
    public const int DefaultDmtu = 18; // 18B payload + 2B seq = 20B (ATT MTU 23 safe)

    public static readonly byte[] AckSuccess = [0x00, 0x00, 0x01, 0x00];
    public static readonly byte[] AckReady = [0x00, 0x00, 0x01, 0x01];
    public static readonly byte[] AckBusy = [0x00, 0x00, 0x01, 0x02];
    public static readonly byte[] AckTimeout = [0x00, 0x00, 0x01, 0x03];
    public static readonly byte[] AckCancel = [0x00, 0x00, 0x01, 0x04];
    public static readonly byte[] AckRetransmitPrefix = [0x00, 0x00, 0x01, 0x05];

    public static readonly byte[] AckSingleSuccess = [0x00, 0x00, 0x03, 0x00];
    public static readonly byte[] AckSingleBusy = [0x00, 0x00, 0x03, 0x02];

    public static byte[] EncodeCmdStart(byte dataType, ushort totalFrames)
    {
        if (totalFrames < 1)
            throw new ArgumentOutOfRangeException(nameof(totalFrames), "totalFrames must be >= 1");

        var buf = new byte[6];
        buf[0] = 0x00;
        buf[1] = 0x00;
        buf[2] = 0x00;
        buf[3] = dataType;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(4, 2), totalFrames);
        return buf;
    }

    public static byte[] EncodeSinglePack(byte dataType, ReadOnlySpan<byte> payload)
    {
        var buf = new byte[4 + payload.Length];
        buf[0] = 0x00;
        buf[1] = 0x00;
        buf[2] = 0x02;
        buf[3] = dataType;
        payload.CopyTo(buf.AsSpan(4));
        return buf;
    }

    public static List<byte[]> SplitFrames(ReadOnlySpan<byte> payload, int dmtu = DefaultDmtu)
    {
        if (dmtu < 1)
            throw new ArgumentOutOfRangeException(nameof(dmtu), "dmtu must be >= 1");

        var frames = new List<byte[]>();
        if (payload.IsEmpty)
        {
            var emptyFrame = new byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(emptyFrame, 1);
            frames.Add(emptyFrame);
            return frames;
        }

        ushort seq = 1;
        for (int offset = 0; offset < payload.Length; offset += dmtu)
        {
            int chunkLen = Math.Min(dmtu, payload.Length - offset);
            var frame = new byte[2 + chunkLen];
            BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(0, 2), seq++);
            payload.Slice(offset, chunkLen).CopyTo(frame.AsSpan(2));
            frames.Add(frame);
        }

        return frames;
    }
}

public sealed class ParcelAssembler
{
    private readonly object _lock = new();
    private bool _active;
    private byte _dataType;
    private ushort _expectedFrames;
    private readonly Dictionary<ushort, byte[]> _chunks = new();

    public void Reset()
    {
        lock (_lock)
        {
            _active = false;
            _dataType = 0;
            _expectedFrames = 0;
            _chunks.Clear();
        }
    }

    public (byte[]? AckToSend, ReceivedParcel? CompletedParcel) Feed(ReadOnlySpan<byte> packet)
    {
        lock (_lock)
        {
            if (packet.Length < 2)
                throw new ParcelException($"Incoming parcel packet too short: {Convert.ToHexString(packet)}");

            ushort seq = BinaryPrimitives.ReadUInt16LittleEndian(packet);

            if (seq == 0)
            {
                if (packet.Length < 4)
                    throw new ParcelException($"Control packet too short: {Convert.ToHexString(packet)}");

                byte cmd = packet[2];
                if (cmd == 0x00)
                {
                    if (packet.Length < 6)
                        throw new ParcelException($"Multi-pack start header too short: {Convert.ToHexString(packet)}");

                    _dataType = packet[3];
                    _expectedFrames = BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(4, 2));
                    _chunks.Clear();
                    _active = _expectedFrames > 0;
                    if (!_active)
                    {
                        return (ParcelProtocol.AckSuccess, new ReceivedParcel(_dataType, []));
                    }
                    return (ParcelProtocol.AckReady, null);
                }

                if (cmd == 0x02)
                {
                    byte dataType = packet[3];
                    byte[] payload = packet.Slice(4).ToArray();
                    ResetInternal();
                    return (ParcelProtocol.AckSingleSuccess, new ReceivedParcel(dataType, payload));
                }

                // 0x01 / 0x03 are ACKs for outbound writes
                return (null, null);
            }

            if (!_active)
                return (null, null);

            _chunks[seq] = packet.Slice(2).ToArray();
            if (_chunks.Count >= _expectedFrames)
            {
                for (ushort i = 1; i <= _expectedFrames; i++)
                {
                    if (!_chunks.ContainsKey(i))
                    {
                        var retransmit = new byte[6];
                        ParcelProtocol.AckRetransmitPrefix.CopyTo(retransmit, 0);
                        BinaryPrimitives.WriteUInt16LittleEndian(retransmit.AsSpan(4, 2), i);
                        return (retransmit, null);
                    }
                }

                int totalLen = 0;
                for (ushort i = 1; i <= _expectedFrames; i++)
                    totalLen += _chunks[i].Length;

                var data = new byte[totalLen];
                int pos = 0;
                for (ushort i = 1; i <= _expectedFrames; i++)
                {
                    var chunk = _chunks[i];
                    Buffer.BlockCopy(chunk, 0, data, pos, chunk.Length);
                    pos += chunk.Length;
                }

                var completed = new ReceivedParcel(_dataType, data);
                ResetInternal();
                return (ParcelProtocol.AckSuccess, completed);
            }

            return (null, null);
        }
    }

    private void ResetInternal()
    {
        _active = false;
        _dataType = 0;
        _expectedFrames = 0;
        _chunks.Clear();
    }
}

public sealed class ParcelChannel
{
    private readonly string _name;
    private readonly Func<byte[], CancellationToken, Task> _writeAsync;
    private readonly int _dmtu;
    private readonly TimeSpan _ackTimeout;
    private readonly Func<ReceivedParcel, Task>? _onParcel;

    private readonly ParcelAssembler _assembler = new();
    private readonly Channel<ReceivedParcel> _rxQueue = Channel.CreateUnbounded<ReceivedParcel>();
    private readonly Channel<byte[]> _ackQueue = Channel.CreateUnbounded<byte[]>();
    private readonly SemaphoreSlim _txLock = new(1, 1);

    public ParcelChannel(
        string name,
        Func<byte[], CancellationToken, Task> writeAsync,
        int dmtu = ParcelProtocol.DefaultDmtu,
        TimeSpan? ackTimeout = null,
        Func<ReceivedParcel, Task>? onParcel = null)
    {
        _name = name;
        _writeAsync = writeAsync;
        _dmtu = dmtu;
        _ackTimeout = ackTimeout ?? TimeSpan.FromSeconds(8);
        _onParcel = onParcel;
    }

    public async Task HandleNotificationAsync(byte[] raw, CancellationToken ct = default)
    {
        if (raw.Length >= 4 && raw[0] == 0x00 && raw[1] == 0x00 && raw[2] is 0x01 or 0x03)
        {
            await _ackQueue.Writer.WriteAsync(raw, ct).ConfigureAwait(false);
            return;
        }

        var (ackToSend, parcel) = _assembler.Feed(raw);
        if (ackToSend is not null)
        {
            try
            {
                await _writeAsync(ackToSend, ct).ConfigureAwait(false);
            }
            catch
            {
                // Best-effort ACK write
            }
        }

        if (parcel is not null)
        {
            if (_onParcel is not null)
            {
                await _onParcel(parcel).ConfigureAwait(false);
            }
            else
            {
                await _rxQueue.Writer.WriteAsync(parcel, ct).ConfigureAwait(false);
            }
        }
    }

    public async Task<ReceivedParcel> ReceiveAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            return await _rxQueue.Reader.ReadAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"[{_name}] Timed out waiting for parcel.");
        }
    }

    public async Task SendAsync(byte dataType, byte[] payload, bool singlePack = false, CancellationToken ct = default)
    {
        await _txLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Flush stale ACKs
            while (_ackQueue.Reader.TryRead(out _)) { }

            if (singlePack && payload.Length <= _dmtu - 2)
            {
                var pkt = ParcelProtocol.EncodeSinglePack(dataType, payload);
                await _writeAsync(pkt, ct).ConfigureAwait(false);
                var singleAck = await WaitAckAsync(ct).ConfigureAwait(false);
                if (singleAck.SequenceEqual(ParcelProtocol.AckSingleSuccess))
                    return;
                if (singleAck.SequenceEqual(ParcelProtocol.AckSingleBusy))
                    throw new ParcelException($"[{_name}] Device busy on single-pack write.");
                throw new ParcelException($"[{_name}] Unexpected single-pack ACK: {Convert.ToHexString(singleAck)}");
            }

            var frames = ParcelProtocol.SplitFrames(payload, _dmtu);
            var cmd = ParcelProtocol.EncodeCmdStart(dataType, (ushort)frames.Count);
            await _writeAsync(cmd, ct).ConfigureAwait(false);

            var readyAck = await WaitAckAsync(ct).ConfigureAwait(false);
            if (!readyAck.SequenceEqual(ParcelProtocol.AckReady))
                throw new ParcelException($"[{_name}] Expected READY (00000101), got {Convert.ToHexString(readyAck)}");

            int startIdx = 0;
            int retries = 0;
            while (true)
            {
                for (int i = startIdx; i < frames.Count; i++)
                {
                    await _writeAsync(frames[i], ct).ConfigureAwait(false);
                    await Task.Delay(8, ct).ConfigureAwait(false);
                }

                var doneAck = await WaitAckAsync(ct).ConfigureAwait(false);
                if (doneAck.SequenceEqual(ParcelProtocol.AckSuccess))
                    return;

                if (doneAck.Length >= 6 &&
                    doneAck.AsSpan(0, 4).SequenceEqual(ParcelProtocol.AckRetransmitPrefix))
                {
                    retries++;
                    if (retries > 3)
                        throw new ParcelException($"[{_name}] Exceeded max retransmit attempts.");

                    ushort reqSeq = BinaryPrimitives.ReadUInt16LittleEndian(doneAck.AsSpan(4, 2));
                    startIdx = Math.Max(0, reqSeq - 1);
                    continue;
                }

                if (doneAck.SequenceEqual(ParcelProtocol.AckBusy))
                    throw new ParcelException($"[{_name}] Multi-write failed: device busy.");
                if (doneAck.SequenceEqual(ParcelProtocol.AckTimeout))
                    throw new ParcelException($"[{_name}] Multi-write failed: device timeout.");
                if (doneAck.SequenceEqual(ParcelProtocol.AckCancel))
                    throw new ParcelException($"[{_name}] Multi-write failed: canceled.");

                throw new ParcelException($"[{_name}] Unexpected completion ACK: {Convert.ToHexString(doneAck)}");
            }
        }
        finally
        {
            _txLock.Release();
        }
    }

    private async Task<byte[]> WaitAckAsync(CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_ackTimeout);
        try
        {
            return await _ackQueue.Reader.ReadAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"[{_name}] Timed out waiting for parcel ACK.");
        }
    }
}
