using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using Cuktech.Core.Client;
using Cuktech.Core.Device;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

namespace Cuktech.App.Ble;

public sealed class WinRtBleTransport : IBleTransport
{
    private readonly string? _targetMac;
    private readonly string? _targetAddress;
    private readonly TimeSpan _scanTimeout;

    private BluetoothLEDevice? _device;
    private GattDeviceService? _service;
    private readonly Dictionary<Guid, GattCharacteristic> _chars = new();
    private readonly ConcurrentDictionary<Guid, Windows.Foundation.TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs>> _notifyHandlers = new();

    public bool IsConnected => _device?.ConnectionStatus == BluetoothConnectionStatus.Connected;
    public string? ResolvedAddress { get; private set; }

    public event Action? Disconnected;

    public WinRtBleTransport(string? mac = null, string? bleAddress = null, TimeSpan? scanTimeout = null)
    {
        _targetMac = string.IsNullOrWhiteSpace(mac) ? null : ChargerCodecs.NormalizeMac(mac);
        _targetAddress = string.IsNullOrWhiteSpace(bleAddress) ? null : ChargerCodecs.NormalizeMac(bleAddress);
        _scanTimeout = scanTimeout ?? TimeSpan.FromSeconds(10);
    }

    public static async Task<IReadOnlyList<DiscoveredCharger>> ScanChargersAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        var found = new ConcurrentDictionary<ulong, DiscoveredCharger>();
        var watcher = new BluetoothLEAdvertisementWatcher
        {
            ScanningMode = BluetoothLEScanningMode.Active
        };

        watcher.Received += (_, args) =>
        {
            MiBeaconInfo? beacon = null;
            bool hasFe95Service = args.Advertisement.ServiceUuids.Contains(ChargerConstants.ServiceFe95);

            foreach (var section in args.Advertisement.DataSections)
            {
                // 0x16 = Service Data - 16-bit UUID
                if (section.DataType == 0x16 && section.Data.Length >= 2)
                {
                    var bytes = section.Data.ToArray();
                    if (bytes[0] == 0x95 && bytes[1] == 0xFE)
                    {
                        hasFe95Service = true;
                        beacon = ChargerCodecs.ParseMiBeaconFe95(bytes.AsSpan(2));
                    }
                }
            }

            string name = args.Advertisement.LocalName ?? "";
            bool nameMatch = name.Contains("cuktech", StringComparison.OrdinalIgnoreCase) ||
                             name.Contains("ad1204", StringComparison.OrdinalIgnoreCase) ||
                             name.Contains("njcuk", StringComparison.OrdinalIgnoreCase) ||
                             name.Contains("10 ultra", StringComparison.OrdinalIgnoreCase);

            if (!hasFe95Service && !nameMatch)
                return;

            string addrStr = ChargerCodecs.UInt64ToMac(args.BluetoothAddress);
            bool likely = (beacon?.Pdid == ChargerConstants.TargetPdid) || nameMatch;

            found.AddOrUpdate(
                args.BluetoothAddress,
                _ => new DiscoveredCharger(
                    addrStr,
                    string.IsNullOrWhiteSpace(name) ? "(unnamed 0xFE95)" : name,
                    args.RawSignalStrengthInDBm,
                    beacon?.Mac,
                    beacon?.Pdid,
                    likely),
                (_, old) => new DiscoveredCharger(
                    addrStr,
                    !string.IsNullOrWhiteSpace(name) ? name : old.Name,
                    args.RawSignalStrengthInDBm,
                    beacon?.Mac ?? old.Mac,
                    beacon?.Pdid ?? old.Pdid,
                    likely || old.LikelyCuktech10Ultra));
        };

        watcher.Start();
        try
        {
            await Task.Delay(timeout, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Return what we found so far if canceled? Rethrow if explicitly canceled
            if (ct.IsCancellationRequested) throw;
        }
        finally
        {
            watcher.Stop();
        }

        return found.Values
            .OrderByDescending(d => d.LikelyCuktech10Ultra)
            .ThenByDescending(d => d.Rssi)
            .ToList();
    }

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        await DisconnectAsync(ct).ConfigureAwait(false);

        ulong? directAddr = ChargerCodecs.MacToUInt64(_targetAddress) ?? ChargerCodecs.MacToUInt64(_targetMac);
        BluetoothLEDevice? device = null;

        // Fast path: direct connect via known Bluetooth MAC (works even if OS already caches/connects device)
        if (directAddr.HasValue)
        {
            device = await TryOpenDeviceAndServiceAsync(directAddr.Value, ct).ConfigureAwait(false);
            if (device is not null)
            {
                ResolvedAddress = ChargerCodecs.UInt64ToMac(directAddr.Value);
                AttachDevice(device);
                return;
            }
        }

        // Discovery path: scan for MiBeacon 0xFE95 / matching MAC / PDID 26126
        ulong discoveredAddr = await ScanForTargetAddressAsync(ct).ConfigureAwait(false);
        device = await TryOpenDeviceAndServiceAsync(discoveredAddr, ct).ConfigureAwait(false);
        if (device is null)
        {
            throw new IOException(
                $"已掃描到裝置 ({ChargerCodecs.UInt64ToMac(discoveredAddr)})，但無法建立 GATT 0xFE95 連線。" +
                "請確認充電器未被手機米家 App 或小米中樞佔用，或斷電 3 秒後再重試。");
        }

        ResolvedAddress = ChargerCodecs.UInt64ToMac(discoveredAddr);
        AttachDevice(device);
    }

    private void AttachDevice(BluetoothLEDevice device)
    {
        _device = device;
        _device.ConnectionStatusChanged += OnConnectionStatusChanged;
    }

    private void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
        {
            Disconnected?.Invoke();
        }
    }

    private async Task<BluetoothLEDevice?> TryOpenDeviceAndServiceAsync(ulong btAddress, CancellationToken ct)
    {
        BluetoothLEDevice? dev = null;
        try
        {
            dev = await BluetoothLEDevice.FromBluetoothAddressAsync(btAddress).AsTask(ct).ConfigureAwait(false);
            if (dev is null) return null;

            var svcResult = await dev.GetGattServicesForUuidAsync(ChargerConstants.ServiceFe95, BluetoothCacheMode.Uncached)
                .AsTask(ct).ConfigureAwait(false);

            if (svcResult.Status != GattCommunicationStatus.Success || svcResult.Services.Count == 0)
            {
                svcResult = await dev.GetGattServicesForUuidAsync(ChargerConstants.ServiceFe95, BluetoothCacheMode.Cached)
                    .AsTask(ct).ConfigureAwait(false);
            }

            if (svcResult.Status != GattCommunicationStatus.Success || svcResult.Services.Count == 0)
            {
                dev.Dispose();
                return null;
            }

            var service = svcResult.Services[0];
            var charsResult = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached)
                .AsTask(ct).ConfigureAwait(false);

            if (charsResult.Status != GattCommunicationStatus.Success || charsResult.Characteristics.Count == 0)
            {
                charsResult = await service.GetCharacteristicsAsync(BluetoothCacheMode.Cached)
                    .AsTask(ct).ConfigureAwait(false);
            }

            if (charsResult.Status != GattCommunicationStatus.Success)
            {
                service.Dispose();
                dev.Dispose();
                return null;
            }

            _service = service;
            _chars.Clear();
            foreach (var ch in charsResult.Characteristics)
            {
                _chars[ch.Uuid] = ch;
            }

            if (!_chars.ContainsKey(ChargerConstants.CharAuthCtrl) ||
                !_chars.ContainsKey(ChargerConstants.CharAuthData) ||
                !_chars.ContainsKey(ChargerConstants.CharSpecCmd) ||
                !_chars.ContainsKey(ChargerConstants.CharSpecNotify))
            {
                service.Dispose();
                _service = null;
                _chars.Clear();
                dev.Dispose();
                return null;
            }

            return dev;
        }
        catch
        {
            _service?.Dispose();
            _service = null;
            _chars.Clear();
            dev?.Dispose();
            return null;
        }
    }

    private async Task<ulong> ScanForTargetAddressAsync(CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<ulong>(TaskCreationOptions.RunContinuationsAsynchronously);
        ulong? fallbackAddr = null;

        var watcher = new BluetoothLEAdvertisementWatcher
        {
            ScanningMode = BluetoothLEScanningMode.Active
        };

        watcher.Received += (_, args) =>
        {
            if (tcs.Task.IsCompleted) return;

            string addrStr = ChargerCodecs.UInt64ToMac(args.BluetoothAddress);
            if (_targetAddress is not null && addrStr.Equals(_targetAddress, StringComparison.OrdinalIgnoreCase))
            {
                tcs.TrySetResult(args.BluetoothAddress);
                return;
            }

            MiBeaconInfo? beacon = null;
            foreach (var section in args.Advertisement.DataSections)
            {
                if (section.DataType == 0x16 && section.Data.Length >= 2)
                {
                    var bytes = section.Data.ToArray();
                    if (bytes[0] == 0x95 && bytes[1] == 0xFE)
                        beacon = ChargerCodecs.ParseMiBeaconFe95(bytes.AsSpan(2));
                }
            }

            if (_targetMac is not null)
            {
                if (addrStr.Equals(_targetMac, StringComparison.OrdinalIgnoreCase))
                {
                    tcs.TrySetResult(args.BluetoothAddress);
                    return;
                }
                if (beacon?.Mac is not null && ChargerCodecs.NormalizeMac(beacon.Mac).Equals(_targetMac, StringComparison.OrdinalIgnoreCase))
                {
                    tcs.TrySetResult(args.BluetoothAddress);
                    return;
                }
            }

            string name = args.Advertisement.LocalName ?? "";
            if (beacon?.Pdid == ChargerConstants.TargetPdid ||
                name.Contains("ad1204", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("cuktech", StringComparison.OrdinalIgnoreCase))
            {
                fallbackAddr = args.BluetoothAddress;
                if (_targetMac is null && _targetAddress is null)
                    tcs.TrySetResult(args.BluetoothAddress);
            }
        };

        watcher.Start();
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_scanTimeout);
            using var reg = timeoutCts.Token.Register(() => tcs.TrySetCanceled());
            try
            {
                return await tcs.Task.ConfigureAwait(false);
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                if (fallbackAddr.HasValue)
                    return fallbackAddr.Value;

                throw new IOException(
                    $"在 {_scanTimeout.TotalSeconds:0} 秒內未掃描到 CUKTECH 10 Ultra ({_targetMac ?? _targetAddress ?? "自動"})。" +
                    "請確認已開啟 Windows 藍牙、充電器在附近且未被手機米家或小愛音箱中樞佔用連線。");
            }
        }
        finally
        {
            watcher.Stop();
        }
    }

    private GattCharacteristic GetChar(Guid uuid)
    {
        if (!_chars.TryGetValue(uuid, out var ch))
            throw new IOException($"GATT characteristic {uuid} not found.");
        return ch;
    }

    public async Task<byte[]> ReadGattCharAsync(Guid charUuid, CancellationToken ct = default)
    {
        var ch = GetChar(charUuid);
        var res = await ch.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(ct).ConfigureAwait(false);
        if (res.Status != GattCommunicationStatus.Success)
            throw new IOException($"Failed reading GATT {charUuid}: {res.Status}");
        return res.Value.ToArray();
    }

    public async Task WriteGattCharAsync(Guid charUuid, byte[] data, bool withResponse = false, CancellationToken ct = default)
    {
        var ch = GetChar(charUuid);
        var props = ch.CharacteristicProperties;
        var option = withResponse ? GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse;

        if (!withResponse &&
            !props.HasFlag(GattCharacteristicProperties.WriteWithoutResponse) &&
            props.HasFlag(GattCharacteristicProperties.Write))
        {
            option = GattWriteOption.WriteWithResponse;
        }
        else if (withResponse &&
                 !props.HasFlag(GattCharacteristicProperties.Write) &&
                 props.HasFlag(GattCharacteristicProperties.WriteWithoutResponse))
        {
            option = GattWriteOption.WriteWithoutResponse;
        }

        var buffer = data.AsBuffer();
        var status = await ch.WriteValueAsync(buffer, option).AsTask(ct).ConfigureAwait(false);
        if (status != GattCommunicationStatus.Success)
            throw new IOException($"Failed writing GATT {charUuid}: {status}");
    }

    public async Task StartNotifyAsync(Guid charUuid, Action<byte[]> callback, CancellationToken ct = default)
    {
        var ch = GetChar(charUuid);
        await StopNotifyAsync(charUuid, ct).ConfigureAwait(false);

        Windows.Foundation.TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> handler = (_, args) =>
        {
            var bytes = args.CharacteristicValue.ToArray();
            callback(bytes);
        };

        ch.ValueChanged += handler;
        _notifyHandlers[charUuid] = handler;

        var cccd = ch.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify)
            ? GattClientCharacteristicConfigurationDescriptorValue.Notify
            : GattClientCharacteristicConfigurationDescriptorValue.Indicate;

        var status = await ch.WriteClientCharacteristicConfigurationDescriptorAsync(cccd)
            .AsTask(ct).ConfigureAwait(false);

        if (status != GattCommunicationStatus.Success)
        {
            ch.ValueChanged -= handler;
            _notifyHandlers.TryRemove(charUuid, out _);
            throw new IOException($"Failed subscribing GATT notify {charUuid}: {status}");
        }
    }

    public async Task StopNotifyAsync(Guid charUuid, CancellationToken ct = default)
    {
        if (_notifyHandlers.TryRemove(charUuid, out var handler) && _chars.TryGetValue(charUuid, out var ch))
        {
            ch.ValueChanged -= handler;
            try
            {
                await ch.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.None).AsTask(ct).ConfigureAwait(false);
            }
            catch
            {
                // Ignore if already disconnected
            }
        }
    }

    public async Task DisconnectAsync(CancellationToken ct = default)
    {
        foreach (var uuid in _notifyHandlers.Keys.ToList())
        {
            await StopNotifyAsync(uuid, ct).ConfigureAwait(false);
        }

        _chars.Clear();

        if (_service is not null)
        {
            _service.Dispose();
            _service = null;
        }

        if (_device is not null)
        {
            _device.ConnectionStatusChanged -= OnConnectionStatusChanged;
            _device.Dispose();
            _device = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync().ConfigureAwait(false);
    }
}
