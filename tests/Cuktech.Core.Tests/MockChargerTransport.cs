using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Cuktech.Core.Device;
using Cuktech.Core.Protocol;

namespace Cuktech.Core.Client;

/// <summary>
/// Full-protocol simulated CUKTECH 10 Ultra BLE peripheral for UI development,
/// Mode C layout transition testing, and end-to-end encrypted protocol tests.
/// </summary>
public sealed class MockChargerTransport : IBleTransport
{
    public const string DefaultMockToken = "00112233445566778899aabb";

    private readonly byte[] _token;
    private readonly ConcurrentDictionary<Guid, Action<byte[]>> _notifyCallbacks = new();
    private readonly ParcelAssembler _authAssembler = new();
    private readonly ParcelAssembler _specAssembler = new();
    private readonly Random _rng = new();

    private byte[]? _appRand;
    private byte[]? _devRand;
    private MscCipher? _deviceCipher;
    private CancellationTokenSource? _telemetryCts;

    private bool _connected;
    private byte _portCtrlMask = 0b1111;
    private byte _delayMask;
    private readonly ushort[] _delayMinutes = new ushort[4];
    private SceneMode _sceneMode = SceneMode.AiSmart;
    private ScreenTimeout _screenTimeout = ScreenTimeout.Min5;
    private ScreenLanguage _screenLang = ScreenLanguage.Chinese;
    private bool _usbAAlwaysOn;
    private bool _screenOffIdle = true;
    private bool _screenDirLock;
    private uint _protocolCtlExtend = ChargerCodecs.EncodeProtocolCtlExtend(new ExtendedProtocolSwitches());

    // Simulated port loads (can be cycled or toggled to test Mode C transitions)
    private int _simTick;
    private readonly bool _dynamicScenario;

    public bool IsConnected => _connected;
    public string? ResolvedAddress => "AA:BB:CC:DD:EE:FF";
    public event Action? Disconnected;

    public MockChargerTransport(string tokenHex = DefaultMockToken, bool dynamicScenario = true)
    {
        _token = MiBleCrypto.ParseTokenHex(tokenHex);
        _dynamicScenario = dynamicScenario;
    }

    public Task ConnectAsync(CancellationToken ct = default)
    {
        _connected = true;
        return Task.CompletedTask;
    }

    public Task DisconnectAsync(CancellationToken ct = default)
    {
        bool wasConnected = _connected;
        _connected = false;
        _telemetryCts?.Cancel();
        _telemetryCts?.Dispose();
        _telemetryCts = null;
        _deviceCipher?.Dispose();
        _deviceCipher = null;
        if (wasConnected) Disconnected?.Invoke();
        return Task.CompletedTask;
    }

    public Task<byte[]> ReadGattCharAsync(Guid charUuid, CancellationToken ct = default)
    {
        if (charUuid == ChargerConstants.CharFirmware)
            return Task.FromResult(Encoding.UTF8.GetBytes("2.1.2_0045"));
        return Task.FromResult(Array.Empty<byte>());
    }

    public Task StartNotifyAsync(Guid charUuid, Action<byte[]> callback, CancellationToken ct = default)
    {
        _notifyCallbacks[charUuid] = callback;
        return Task.CompletedTask;
    }

    public Task StopNotifyAsync(Guid charUuid, CancellationToken ct = default)
    {
        _notifyCallbacks.TryRemove(charUuid, out _);
        return Task.CompletedTask;
    }

    private void Notify(Guid charUuid, byte[] data)
    {
        if (_notifyCallbacks.TryGetValue(charUuid, out var cb))
            cb(data);
    }

    private async Task SendParcelToClientAsync(Guid charUuid, byte dataType, byte[] payload)
    {
        var frames = ParcelProtocol.SplitFrames(payload);
        Notify(charUuid, ParcelProtocol.EncodeCmdStart(dataType, (ushort)frames.Count));
        await Task.Delay(10).ConfigureAwait(false);
        foreach (var f in frames)
        {
            Notify(charUuid, f);
            await Task.Delay(5).ConfigureAwait(false);
        }
    }

    public async Task WriteGattCharAsync(Guid charUuid, byte[] data, bool withResponse = false, CancellationToken ct = default)
    {
        if (charUuid == ChargerConstants.CharAuthCtrl)
        {
            if (data.Length >= 1 && data[0] == 0x24)
            {
                _authAssembler.Reset();
                _appRand = null;
                _devRand = null;
            }
            return;
        }

        if (charUuid == ChargerConstants.CharAuthData)
        {
            // Ignore ACKs from client
            if (data.Length >= 4 && data[0] == 0 && data[1] == 0 && data[2] is 0x01 or 0x03)
                return;

            var (ack, parcel) = _authAssembler.Feed(data);
            if (ack is not null) Notify(charUuid, ack);
            if (parcel is not null)
                _ = Task.Run(() => HandleAuthParcelAsync(parcel));
            return;
        }

        if (charUuid == ChargerConstants.CharSpecCmd)
        {
            if (data.Length >= 4 && data[0] == 0 && data[1] == 0 && data[2] is 0x01 or 0x03)
                return;

            var (ack, parcel) = _specAssembler.Feed(data);
            if (ack is not null) Notify(charUuid, ack);
            if (parcel is not null)
                _ = Task.Run(() => HandleSpecParcelAsync(parcel));
            return;
        }

        // 001B ACKs from client ignored
        await Task.CompletedTask;
    }

    private async Task HandleAuthParcelAsync(ReceivedParcel parcel)
    {
        if (parcel.DataType == 0x0B) // app_rand
        {
            _appRand = parcel.Payload;
            _devRand = new byte[16];
            RandomNumberGenerator.Fill(_devRand);

            var keys = MiBleCrypto.DeriveSessionKeys(_token, _appRand, _devRand);
            // Device side swaps keys: device encrypts with DevKey/DevIv, decrypts with AppKey/AppIv
            var deviceKeys = new SessionKeys(
                DevKey: keys.AppKey,
                AppKey: keys.DevKey,
                DevIv: keys.AppIv,
                AppIv: keys.DevIv,
                Extra: keys.Extra);
            _deviceCipher?.Dispose();
            _deviceCipher = new MscCipher(deviceKeys, 0);

            var devConfirm = MiBleCrypto.ComputeDevConfirm(keys.DevKey, _devRand, _appRand);
            await SendParcelToClientAsync(ChargerConstants.CharAuthData, 0x0D, _devRand).ConfigureAwait(false);
            await Task.Delay(15).ConfigureAwait(false);
            await SendParcelToClientAsync(ChargerConstants.CharAuthData, 0x0C, devConfirm).ConfigureAwait(false);
        }
        else if (parcel.DataType == 0x0A && _appRand is not null && _devRand is not null) // app_confirm
        {
            var keys = MiBleCrypto.DeriveSessionKeys(_token, _appRand, _devRand);
            var expected = MiBleCrypto.ComputeAppConfirm(keys.AppKey, _appRand, _devRand);
            bool ok = CryptographicOperations.FixedTimeEquals(expected, parcel.Payload);
            Notify(ChargerConstants.CharAuthCtrl, ok ? [0x21, 0x00, 0x00, 0x00] : [0x23, 0x00, 0x00, 0x00]);
        }
    }

    private async Task HandleSpecParcelAsync(ReceivedParcel parcel)
    {
        var cipher = _deviceCipher;
        if (cipher is null) return;

        var plain = cipher.DecryptFromDevice(parcel.Payload);
        var req = SpecV2.DecodeFrame(plain);

        byte[] rspPlain;
        switch (req.Opcode)
        {
            case SpecOpcode.ProtocolExchange:
                rspPlain = SpecV2.EncodeProtocolExchange(req.Tid, 2);
                break;

            case SpecOpcode.GetProperties:
            {
                var props = new List<PropertyValue>();
                // Parse read requests from raw payload
                var body = req.RawPayload ?? [];
                if (body.Length >= 1)
                {
                    int count = body[0];
                    int offset = 1;
                    for (int i = 0; i < count && offset + 3 <= body.Length; i++)
                    {
                        byte siid = body[offset];
                        ushort piid = BitConverter.ToUInt16(body, offset + 1);
                        offset += 3;
                        props.Add(ReadProperty(siid, piid));
                    }
                }
                rspPlain = SpecV2.EncodeGetPropertiesRsp(req.Tid, props, 2);
                break;
            }

            case SpecOpcode.SetProperties:
            {
                var results = new List<PropertyValue>();
                var body = req.RawPayload ?? [];
                if (body.Length >= 1)
                {
                    int count = body[0];
                    int offset = 1;
                    for (int i = 0; i < count && offset + 5 <= body.Length; i++)
                    {
                        byte siid = body[offset];
                        ushort piid = BitConverter.ToUInt16(body, offset + 1);
                        ushort typeLen = BitConverter.ToUInt16(body, offset + 3);
                        offset += 5;
                        var vtype = (SpecValueType)((typeLen >> 12) & 0x0F);
                        int vlen = typeLen & 0x0FFF;
                        var val = SpecV2.DecodeValue(vtype, body.AsSpan(offset, vlen));
                        offset += vlen;
                        short code = WriteProperty(siid, piid, val);
                        results.Add(new PropertyValue(siid, piid, code));
                    }
                }
                rspPlain = SpecV2.EncodeSetPropertiesRsp(req.Tid, results, 2);
                break;
            }

            case SpecOpcode.Action:
                _sceneMode = SceneMode.AiSmart;
                _portCtrlMask = 0b1111;
                _delayMask = 0;
                Array.Clear(_delayMinutes);
                _usbAAlwaysOn = false;
                rspPlain = SpecV2.EncodeActionRsp(req.Tid, 0, 2);
                break;

            default:
                return;
        }

        var encrypted = cipher.EncryptToDevice(rspPlain);
        await SendParcelToClientAsync(ChargerConstants.CharSpecCmd, 0x00, encrypted).ConfigureAwait(false);
    }

    private (double V, double A, byte ProtoId, byte ProtoW, byte Status) GetSimulatedPort(int index)
    {
        bool enabled = (_portCtrlMask & (1 << index)) != 0;
        if (!enabled) return (0, 0, 0, 0, 0);

        // Cycle active port count every 8 seconds in dynamic demo mode so user can inspect Mode C transitions
        int phase = _dynamicScenario ? (_simTick / 8) % 5 : 2;
        double jitter = (_rng.NextDouble() - 0.5) * 0.2;

        return index switch
        {
            0 when phase >= 1 => (20.0, Math.Round(3.2 + jitter, 1), 7, 100, 1),  // C1: ~64W PD 100W
            1 when phase >= 2 => (9.0, Math.Round(2.1 + jitter, 1), 8, 33, 1),    // C2: ~18.9W PPS 33W
            2 when phase == 3 => (5.0, Math.Round(1.2 + jitter, 1), 1, 15, 1),    // C3: ~6.0W 5V
            2 when phase >= 4 => (5.0, Math.Round(2.0 + jitter, 1), 1, 15, 0x11), // C3+A shared 5V
            3 when phase >= 4 => (5.0, Math.Round(0.8 + jitter, 1), 6, 22, 1),    // A: ~4.0W SCP
            _ => (0.0, 0.0, 0, 0, 0)
        };
    }

    private PropertyValue ReadProperty(byte siid, ushort piid)
    {
        if (siid == ChargerConstants.SiidDeviceInfo)
        {
            return piid switch
            {
                1 => new(1, 1, 0, SpecValueType.String, "CUKTECH"),
                2 => new(1, 2, 0, SpecValueType.String, "njcuk.fitting.ad1204"),
                3 => new(1, 3, 0, SpecValueType.String, "MOCK-AD1204U-0001"),
                4 => new(1, 4, 0, SpecValueType.String, "2.1.2_0045"),
                _ => new(1, piid, -4001)
            };
        }

        if (siid == ChargerConstants.SiidCharger)
        {
            var p0 = GetSimulatedPort(0);
            var p1 = GetSimulatedPort(1);
            var p2 = GetSimulatedPort(2);
            var p3 = GetSimulatedPort(3);

            return piid switch
            {
                1 => new(2, 1, 0, SpecValueType.UInt32, ChargerCodecs.EncodePortInfo(p0.V, p0.A, p0.ProtoId, p0.Status)),
                2 => new(2, 2, 0, SpecValueType.UInt32, ChargerCodecs.EncodePortInfo(p1.V, p1.A, p1.ProtoId, p1.Status)),
                3 => new(2, 3, 0, SpecValueType.UInt32, ChargerCodecs.EncodePortInfo(p2.V, p2.A, p2.ProtoId, p2.Status)),
                4 => new(2, 4, 0, SpecValueType.UInt32, ChargerCodecs.EncodePortInfo(p3.V, p3.A, p3.ProtoId, p3.Status)),
                5 => new(2, 5, 0, SpecValueType.UInt8, (byte)_sceneMode),
                6 => new(2, 6, 0, SpecValueType.UInt8, (byte)_screenTimeout),
                7 => new(2, 7, 0, SpecValueType.UInt8, (byte)0b111),
                8 => new(2, 8, 0, SpecValueType.UInt8, _delayMask),
                9 => new(2, 9, 0, SpecValueType.UInt16, _delayMinutes[0]),
                10 => new(2, 10, 0, SpecValueType.UInt16, _delayMinutes[1]),
                11 => new(2, 11, 0, SpecValueType.UInt16, _delayMinutes[2]),
                12 => new(2, 12, 0, SpecValueType.UInt16, _delayMinutes[3]),
                13 => new(2, 13, 0, SpecValueType.UInt8, (byte)_screenLang),
                15 => new(2, 15, 0, SpecValueType.Bool, _usbAAlwaysOn),
                16 => new(2, 16, 0, SpecValueType.UInt8, _portCtrlMask),
                17 => new(2, 17, 0, SpecValueType.UInt32, ChargerCodecs.EncodeDualProtocol(p0.ProtoId, p0.ProtoW, p1.ProtoId, p1.ProtoW)),
                18 => new(2, 18, 0, SpecValueType.UInt32, ChargerCodecs.EncodeDualProtocol(p2.ProtoId, p2.ProtoW, p3.ProtoId, p3.ProtoW)),
                19 => new(2, 19, 0, SpecValueType.UInt8, (byte)(_screenOffIdle ? 1 : 0)),
                20 => new(2, 20, 0, SpecValueType.UInt8, (byte)(_screenDirLock ? 1 : 0)),
                21 => new(2, 21, 0, SpecValueType.UInt32, _protocolCtlExtend),
                _ => new(2, piid, -4001)
            };
        }

        return new(siid, piid, -4001);
    }

    private short WriteProperty(byte siid, ushort piid, object? val)
    {
        if (siid != ChargerConstants.SiidCharger || val is null) return -4001;

        switch (piid)
        {
            case ChargerConstants.PiidSceneMode:
                _sceneMode = (SceneMode)Convert.ToByte(val);
                return 0;
            case ChargerConstants.PiidScreenSaveTime:
                _screenTimeout = (ScreenTimeout)Convert.ToByte(val);
                return 0;
            case ChargerConstants.PiidDelayDownSetting:
                _delayMask = Convert.ToByte(val);
                return 0;
            case ChargerConstants.PiidDelayTimeC1:
            case ChargerConstants.PiidDelayTimeC2:
            case ChargerConstants.PiidDelayTimeC3:
            case ChargerConstants.PiidDelayTimeA:
                _delayMinutes[piid - ChargerConstants.PiidDelayTimeC1] = Convert.ToUInt16(val);
                return 0;
            case ChargerConstants.PiidScreenLanguage:
                _screenLang = (ScreenLanguage)Convert.ToByte(val);
                return 0;
            case ChargerConstants.PiidEnter:
                StartTelemetryPushLoop();
                return 0;
            case ChargerConstants.PiidUsbAAlwaysOn:
                _usbAAlwaysOn = Convert.ToBoolean(val);
                return 0;
            case ChargerConstants.PiidPortCtrl:
                _portCtrlMask = Convert.ToByte(val);
                _ = Task.Run(PushTelemetryOnceAsync);
                return 0;
            case ChargerConstants.PiidScreenOffWhileIdle:
                _screenOffIdle = Convert.ToInt32(val) != 0;
                return 0;
            case ChargerConstants.PiidScreenDirectionLock:
                _screenDirLock = Convert.ToInt32(val) != 0;
                return 0;
            case ChargerConstants.PiidProtocolCtlExtend:
                _protocolCtlExtend = Convert.ToUInt32(val);
                return 0;
            default:
                return 0;
        }
    }

    private void StartTelemetryPushLoop()
    {
        if (!_dynamicScenario) return;
        _telemetryCts?.Cancel();
        _telemetryCts = new CancellationTokenSource();
        var ct = _telemetryCts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested && _connected)
            {
                await Task.Delay(1000, ct).ConfigureAwait(false);
                _simTick++;
                await PushTelemetryOnceAsync().ConfigureAwait(false);
            }
        }, ct);
    }

    private async Task PushTelemetryOnceAsync()
    {
        var cipher = _deviceCipher;
        if (cipher is null || !_connected) return;
        try
        {
            var props = new[]
            {
                ReadProperty(2, 1),
                ReadProperty(2, 2),
                ReadProperty(2, 3),
                ReadProperty(2, 4),
                ReadProperty(2, 17),
                ReadProperty(2, 18)
            };
            var frame = SpecV2.EncodePropertiesChanged(props, 2);
            var enc = cipher.EncryptToDevice(frame);
            await SendParcelToClientAsync(ChargerConstants.CharSpecNotify, 0x00, enc).ConfigureAwait(false);
        }
        catch
        {
            // Ignore shutdown races
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync().ConfigureAwait(false);
    }
}
