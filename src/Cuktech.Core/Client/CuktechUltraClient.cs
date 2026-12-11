using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;
using Cuktech.Core.Device;
using Cuktech.Core.Protocol;

namespace Cuktech.Core.Client;

public sealed class CuktechUltraClient : IAsyncDisposable
{
    private static readonly byte[] AuthCmdLoginStart = [0x24, 0x00, 0x00, 0x00];
    private const byte AuthRspLoginOkPrefix = 0x21;

    private const byte ParcelTypeSpec = 0x00;
    private const byte ParcelTypeAppConfirm = 0x0A;
    private const byte ParcelTypeAppRand = 0x0B;
    private const byte ParcelTypeDevConfirm = 0x0C;
    private const byte ParcelTypeDevRand = 0x0D;

    private readonly IBleTransport _transport;
    private readonly byte[] _token;
    private readonly int _dmtu;
    private readonly TimeSpan _requestTimeout;

    private MscCipher? _cipher;
    private int _specVersion = 2;
    private int _tid;

    private Channel<byte[]> _authCtrlQueue = Channel.CreateUnbounded<byte[]>();
    private ParcelChannel? _authChannel;
    private ParcelChannel? _specCmdChannel;
    private ParcelChannel? _specNotifyChannel;

    private readonly ConcurrentDictionary<ushort, TaskCompletionSource<SpecFrame>> _pending = new();
    private readonly SemaphoreSlim _specLock = new(1, 1);

    public ChargerState State { get; } = new();
    public bool IsConnected => _transport.IsConnected && _cipher is not null;

    public event Action<ChargerStateSnapshot>? StateChanged;
    public event Action? ConnectionLost;

    public CuktechUltraClient(
        IBleTransport transport,
        string tokenHex,
        int dmtu = ParcelProtocol.DefaultDmtu,
        TimeSpan? requestTimeout = null)
    {
        _transport = transport;
        _token = MiBleCrypto.ParseTokenHex(tokenHex);
        _dmtu = dmtu;
        _requestTimeout = requestTimeout ?? TimeSpan.FromSeconds(10);
        _transport.Disconnected += HandleTransportDisconnected;
    }

    private void HandleTransportDisconnected()
    {
        State.Connected = false;
        CancelAllPending();
        EmitState();
        ConnectionLost?.Invoke();
    }

    private ushort NextTid()
    {
        int next = Interlocked.Increment(ref _tid);
        return (ushort)(((next - 1) % 0xFFFE) + 1);
    }

    private void EmitState()
    {
        StateChanged?.Invoke(State.Snapshot());
    }

    private void CancelAllPending()
    {
        foreach (var kv in _pending)
        {
            if (_pending.TryRemove(kv.Key, out var tcs))
                tcs.TrySetCanceled();
        }
    }

    public async Task<ChargerStateSnapshot> ConnectAsync(bool fetchInitialState = true, CancellationToken ct = default)
    {
        await _transport.ConnectAsync(ct).ConfigureAwait(false);
        try
        {
            _authCtrlQueue = Channel.CreateUnbounded<byte[]>();
            _authChannel = new ParcelChannel(
                "0019",
                (data, token) => _transport.WriteGattCharAsync(ChargerConstants.CharAuthData, data, false, token),
                _dmtu,
                _requestTimeout);

            _specCmdChannel = new ParcelChannel(
                "001A",
                (data, token) => _transport.WriteGattCharAsync(ChargerConstants.CharSpecCmd, data, false, token),
                _dmtu,
                _requestTimeout,
                OnSpecParcelAsync);

            _specNotifyChannel = new ParcelChannel(
                "001B",
                (data, token) => _transport.WriteGattCharAsync(ChargerConstants.CharSpecNotify, data, false, token),
                _dmtu,
                _requestTimeout,
                OnSpecParcelAsync);

            // Step 1: Subscribe 0019 and 0010 notifications
            await _transport.StartNotifyAsync(
                ChargerConstants.CharAuthData,
                raw => _ = Task.Run(() => _authChannel.HandleNotificationAsync(raw)),
                ct).ConfigureAwait(false);

            await _transport.StartNotifyAsync(
                ChargerConstants.CharAuthCtrl,
                raw => _authCtrlQueue.Writer.TryWrite(raw),
                ct).ConfigureAwait(false);

            // Step 2: Optional firmware read on 0004
            try
            {
                var fwRaw = await _transport.ReadGattCharAsync(ChargerConstants.CharFirmware, ct).ConfigureAwait(false);
                var fwStr = Encoding.UTF8.GetString(fwRaw).Trim('\0', ' ', '\r', '\n');
                if (!string.IsNullOrEmpty(fwStr))
                {
                    State.FirmwareRevision = fwStr;
                    State.SpecV2Supported = ChargerCodecs.SupportsSpecV2(fwStr);
                }
            }
            catch
            {
                // Optional read
            }

            // Step 3: Standard Auth login handshake
            await PerformStandardAuthLoginAsync(ct).ConfigureAwait(false);

            // Step 4: Subscribe 001A and 001B notifications
            await _transport.StartNotifyAsync(
                ChargerConstants.CharSpecCmd,
                raw => _ = Task.Run(() => _specCmdChannel.HandleNotificationAsync(raw)),
                ct).ConfigureAwait(false);

            await _transport.StartNotifyAsync(
                ChargerConstants.CharSpecNotify,
                raw => _ = Task.Run(() => _specNotifyChannel.HandleNotificationAsync(raw)),
                ct).ConfigureAwait(false);

            // Step 5: MIoT-BLE Spec protocol_exchange (0xF0)
            await ExchangeProtocolVersionAsync(ct).ConfigureAwait(false);

            State.Connected = true;

            // Step 6: Send enter=2 (2.14) and load initial state
            if (fetchInitialState)
            {
                try
                {
                    await SendEnterAppAsync(ct).ConfigureAwait(false);
                }
                catch
                {
                    // Non-fatal
                }

                await RefreshAsync(ct).ConfigureAwait(false);
            }

            var snap = State.Snapshot();
            StateChanged?.Invoke(snap);
            return snap;
        }
        catch
        {
            await DisconnectAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task DisconnectAsync(CancellationToken ct = default)
    {
        State.Connected = false;
        CancelAllPending();

        _cipher?.Dispose();
        _cipher = null;

        Guid[] notifyChars =
        [
            ChargerConstants.CharSpecNotify,
            ChargerConstants.CharSpecCmd,
            ChargerConstants.CharAuthCtrl,
            ChargerConstants.CharAuthData
        ];

        foreach (var uuid in notifyChars)
        {
            try { await _transport.StopNotifyAsync(uuid, ct).ConfigureAwait(false); } catch { }
        }

        try { await _transport.DisconnectAsync(ct).ConfigureAwait(false); } catch { }
        EmitState();
    }

    private async Task PerformStandardAuthLoginAsync(CancellationToken ct)
    {
        if (_authChannel is null) throw new InvalidOperationException("Auth channel not initialized.");

        // 1. Write 24 00 00 00 to 0010
        await _transport.WriteGattCharAsync(ChargerConstants.CharAuthCtrl, AuthCmdLoginStart, false, ct).ConfigureAwait(false);

        // 2. Send 16B app_rand via 0019 (type 0x0B)
        var appRand = MiBleCrypto.GenerateAppRand();
        await _authChannel.SendAsync(ParcelTypeAppRand, appRand, false, ct).ConfigureAwait(false);

        // 3. Receive dev_rand (0x0D) and dev_confirm (0x0C) in either order
        byte[]? devRand = null;
        byte[]? devConfirm = null;
        var deadline = DateTimeOffset.UtcNow + _requestTimeout;
        while (devRand is null || devConfirm is null)
        {
            var remaining = deadline - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero)
                throw new TimeoutException("Timed out waiting for StandardAuth dev_rand/dev_confirm.");

            var parcel = await _authChannel.ReceiveAsync(remaining, ct).ConfigureAwait(false);
            if (parcel.DataType == ParcelTypeDevRand)
                devRand = parcel.Payload;
            else if (parcel.DataType == ParcelTypeDevConfirm)
                devConfirm = parcel.Payload;
        }

        // 4. Derive session keys & verify dev_confirm
        var keys = MiBleCrypto.DeriveSessionKeys(_token, appRand, devRand);
        if (!MiBleCrypto.VerifyDevConfirm(keys.DevKey, devRand, appRand, devConfirm))
        {
            throw new MiBleCryptoException(
                "StandardAuth 驗證失敗：設備確認 HMAC 不符。請確認使用的是 24 位十六進位 Token（非 32 位 BeaconKey）。");
        }

        // 5. Send app_confirm (0x0A)
        var appConfirm = MiBleCrypto.ComputeAppConfirm(keys.AppKey, appRand, devRand);
        await _authChannel.SendAsync(ParcelTypeAppConfirm, appConfirm, false, ct).ConfigureAwait(false);

        // 6. Wait for login result on 0010 (21 00 00 00)
        using var loginCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        loginCts.CancelAfter(_requestTimeout);
        byte[] result;
        try
        {
            result = await _authCtrlQueue.Reader.ReadAsync(loginCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("Timed out waiting for StandardAuth login result on 0010.");
        }

        if (result.Length == 0 || result[0] != AuthRspLoginOkPrefix)
            throw new MiBleCryptoException($"StandardAuth 登入被設備拒絕 (0010): {Convert.ToHexString(result)}");

        _cipher?.Dispose();
        _cipher = new MscCipher(keys, 0);
    }

    private Task OnSpecParcelAsync(ReceivedParcel parcel)
    {
        var cipher = _cipher;
        if (cipher is null) return Task.CompletedTask;

        byte[] plaintext;
        try
        {
            plaintext = cipher.DecryptFromDevice(parcel.Payload);
        }
        catch
        {
            return Task.CompletedTask;
        }

        SpecFrame frame;
        try
        {
            frame = SpecV2.DecodeFrame(plaintext);
        }
        catch
        {
            return Task.CompletedTask;
        }

        if (frame.Opcode == SpecOpcode.PropertiesChanged)
        {
            foreach (var prop in frame.Properties)
                State.ApplyProperty(prop);
            EmitState();
            return Task.CompletedTask;
        }

        if (frame.Opcode == SpecOpcode.EventOccured)
            return Task.CompletedTask;

        if (_pending.TryRemove(frame.Tid, out var tcs))
        {
            tcs.TrySetResult(frame);
        }
        else if (frame.Opcode == SpecOpcode.ProtocolExchange)
        {
            foreach (var kv in _pending)
            {
                if (_pending.TryRemove(kv.Key, out var pendingTcs))
                {
                    pendingTcs.TrySetResult(frame);
                    break;
                }
            }
        }

        return Task.CompletedTask;
    }

    private async Task<SpecFrame> SendSpecRequestAsync(byte[] frameBytes, ushort tid, CancellationToken ct)
    {
        if (_cipher is null || _specCmdChannel is null)
            throw new InvalidOperationException("Client is not connected.");

        await _specLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var tcs = new TaskCompletionSource<SpecFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[tid] = tcs;
            try
            {
                var encrypted = _cipher.EncryptToDevice(frameBytes);
                await _specCmdChannel.SendAsync(ParcelTypeSpec, encrypted, false, ct).ConfigureAwait(false);

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeoutCts.CancelAfter(_requestTimeout);
                using var reg = timeoutCts.Token.Register(() => tcs.TrySetCanceled());
                try
                {
                    return await tcs.Task.ConfigureAwait(false);
                }
                catch (TaskCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new TimeoutException($"Spec request tid={tid} timed out.");
                }
            }
            finally
            {
                _pending.TryRemove(tid, out _);
            }
        }
        finally
        {
            _specLock.Release();
        }
    }

    private async Task ExchangeProtocolVersionAsync(CancellationToken ct)
    {
        ushort tid = NextTid();
        var req = SpecV2.EncodeProtocolExchange(tid, 2);
        try
        {
            var rsp = await SendSpecRequestAsync(req, tid, ct).ConfigureAwait(false);
            if (rsp.Version >= 2)
                _specVersion = rsp.Version;
        }
        catch
        {
            _specVersion = 2;
        }
    }

    public async Task<IReadOnlyList<PropertyValue>> GetPropertiesAsync(IReadOnlyList<PropertyReadReq> reqs, CancellationToken ct = default)
    {
        var results = new List<PropertyValue>(reqs.Count);
        const int batchSize = 6;
        for (int i = 0; i < reqs.Count; i += batchSize)
        {
            var chunk = reqs.Skip(i).Take(batchSize).ToList();
            ushort tid = NextTid();
            var frame = SpecV2.EncodeGetProperties(tid, chunk, _specVersion);
            var rsp = await SendSpecRequestAsync(frame, tid, ct).ConfigureAwait(false);
            foreach (var prop in rsp.Properties)
            {
                State.ApplyProperty(prop);
                results.Add(prop);
            }
        }
        EmitState();
        return results;
    }

    public async Task<IReadOnlyList<PropertyValue>> SetPropertiesAsync(IReadOnlyList<PropertyWriteReq> reqs, CancellationToken ct = default)
    {
        ushort tid = NextTid();
        var frame = SpecV2.EncodeSetProperties(tid, reqs, _specVersion);
        var rsp = await SendSpecRequestAsync(frame, tid, ct).ConfigureAwait(false);

        var okKeys = rsp.Properties.Where(p => p.Code == 0).Select(p => (p.Siid, p.Piid)).ToHashSet();
        foreach (var req in reqs)
        {
            if (okKeys.Contains((req.Siid, req.Piid)))
            {
                State.ApplyProperty(new PropertyValue(req.Siid, req.Piid, 0, req.ValueType, req.Value));
            }
        }
        EmitState();
        return rsp.Properties;
    }

    public async Task<SpecFrame> DoActionAsync(byte siid, byte aiid, IReadOnlyList<ActionArg>? args = null, CancellationToken ct = default)
    {
        ushort tid = NextTid();
        var frame = SpecV2.EncodeAction(tid, siid, aiid, args, _specVersion);
        return await SendSpecRequestAsync(frame, tid, ct).ConfigureAwait(false);
    }

    public Task SendEnterAppAsync(CancellationToken ct = default)
        => SetPropertiesAsync([ChargerCodecs.BuildEnterAppWrite()], ct);

    public async Task<ChargerStateSnapshot> RefreshAsync(CancellationToken ct = default)
    {
        await GetPropertiesAsync(ChargerCodecs.BuildDeviceInfoReads(), ct).ConfigureAwait(false);
        await GetPropertiesAsync(ChargerCodecs.BuildTelemetryReads(), ct).ConfigureAwait(false);
        await GetPropertiesAsync(ChargerCodecs.BuildSettingsReads(State.SpecV2Supported), ct).ConfigureAwait(false);
        return State.Snapshot();
    }

    public async Task<ChargerStateSnapshot> RefreshTelemetryAsync(CancellationToken ct = default)
    {
        await GetPropertiesAsync(ChargerCodecs.BuildTelemetryReads(), ct).ConfigureAwait(false);
        return State.Snapshot();
    }

    public Task SetSceneModeAsync(SceneMode mode, CancellationToken ct = default)
        => SetPropertiesAsync([new PropertyWriteReq(ChargerConstants.SiidCharger, ChargerConstants.PiidSceneMode, SpecValueType.UInt8, (byte)mode)], ct);

    public Task SetPortEnabledAsync(string port, bool enabled, CancellationToken ct = default)
    {
        var name = port.Trim().ToLowerInvariant();
        if (!ChargerConstants.PortNames.Contains(name))
            throw new ArgumentException($"Unknown port: {port}");

        var snap = State.Snapshot();
        byte mask = ChargerCodecs.EncodePortMask(
            c1: name == "c1" ? enabled : snap.C1.Enabled,
            c2: name == "c2" ? enabled : snap.C2.Enabled,
            c3: name == "c3" ? enabled : snap.C3.Enabled,
            a: name == "a" ? enabled : snap.A.Enabled);

        return SetPropertiesAsync([new PropertyWriteReq(ChargerConstants.SiidCharger, ChargerConstants.PiidPortCtrl, SpecValueType.UInt8, mask)], ct);
    }

    public Task SetPortTimerAsync(string port, int minutes, CancellationToken ct = default)
    {
        var name = port.Trim().ToLowerInvariant();
        if (!ChargerConstants.PortNames.Contains(name))
            throw new ArgumentException($"Unknown port: {port}");
        if (minutes is < 0 or > 1440)
            throw new ArgumentOutOfRangeException(nameof(minutes), "Timer minutes must be 0..1440.");

        var snap = State.Snapshot();
        bool enable = minutes > 0;
        byte delayMask = ChargerCodecs.EncodePortMask(
            c1: name == "c1" ? enable : snap.C1.DelayEnabled,
            c2: name == "c2" ? enable : snap.C2.DelayEnabled,
            c3: name == "c3" ? enable : snap.C3.DelayEnabled,
            a: name == "a" ? enable : snap.A.DelayEnabled);

        ushort delayPiid = name switch
        {
            "c1" => ChargerConstants.PiidDelayTimeC1,
            "c2" => ChargerConstants.PiidDelayTimeC2,
            "c3" => ChargerConstants.PiidDelayTimeC3,
            "a" => ChargerConstants.PiidDelayTimeA,
            _ => throw new ArgumentException(port)
        };

        return SetPropertiesAsync(
        [
            new PropertyWriteReq(ChargerConstants.SiidCharger, ChargerConstants.PiidDelayDownSetting, SpecValueType.UInt8, delayMask),
            new PropertyWriteReq(ChargerConstants.SiidCharger, delayPiid, SpecValueType.UInt16, (ushort)minutes)
        ], ct);
    }

    public Task SetUsbAAlwaysOnAsync(bool enabled, CancellationToken ct = default)
        => SetPropertiesAsync([new PropertyWriteReq(ChargerConstants.SiidCharger, ChargerConstants.PiidUsbAAlwaysOn, SpecValueType.Bool, enabled)], ct);

    public Task SetScreenTimeoutAsync(ScreenTimeout timeout, CancellationToken ct = default)
        => SetPropertiesAsync([new PropertyWriteReq(ChargerConstants.SiidCharger, ChargerConstants.PiidScreenSaveTime, SpecValueType.UInt8, (byte)timeout)], ct);

    public Task SetScreenLanguageAsync(ScreenLanguage language, CancellationToken ct = default)
        => SetPropertiesAsync([new PropertyWriteReq(ChargerConstants.SiidCharger, ChargerConstants.PiidScreenLanguage, SpecValueType.UInt8, (byte)language)], ct);

    public Task SetScreenOffWhileIdleAsync(bool enabled, CancellationToken ct = default)
        => SetPropertiesAsync([new PropertyWriteReq(ChargerConstants.SiidCharger, ChargerConstants.PiidScreenOffWhileIdle, SpecValueType.UInt8, (byte)(enabled ? 1 : 0))], ct);

    public Task SetScreenDirectionLockAsync(bool locked, CancellationToken ct = default)
        => SetPropertiesAsync([new PropertyWriteReq(ChargerConstants.SiidCharger, ChargerConstants.PiidScreenDirectionLock, SpecValueType.UInt8, (byte)(locked ? 1 : 0))], ct);

    public Task SetProtocolSwitchesV1Async(LegacyProtocolSwitches switches, CancellationToken ct = default)
        => SetPropertiesAsync([new PropertyWriteReq(ChargerConstants.SiidCharger, ChargerConstants.PiidProtocolCtrl, SpecValueType.UInt8, ChargerCodecs.EncodeProtocolCtrlV1(switches))], ct);

    public Task SetProtocolSwitchesV2Async(ExtendedProtocolSwitches switches, CancellationToken ct = default)
        => SetPropertiesAsync([new PropertyWriteReq(ChargerConstants.SiidCharger, ChargerConstants.PiidProtocolCtlExtend, SpecValueType.UInt32, ChargerCodecs.EncodeProtocolCtlExtend(switches, State.ProtocolV2Raw))], ct);

    public async Task ResetSettingsAsync(CancellationToken ct = default)
    {
        await DoActionAsync(ChargerConstants.SiidCharger, ChargerConstants.AiidResetSetting, [], ct).ConfigureAwait(false);
        await RefreshAsync(ct).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        _transport.Disconnected -= HandleTransportDisconnected;
        await DisconnectAsync().ConfigureAwait(false);
        await _transport.DisposeAsync().ConfigureAwait(false);
        _specLock.Dispose();
    }
}
