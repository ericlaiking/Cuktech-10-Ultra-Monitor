using System.Buffers.Binary;
using Cuktech.Core.Protocol;

namespace Cuktech.Core.Device;

public static class ChargerConstants
{
    public static readonly string[] TargetModels = ["njcuk.fitting.ad1204", "njcuk.fitting.1204e"];
    public const ushort TargetPdid = 26126; // 0x660E

    public static readonly Guid ServiceFe95 = Guid.Parse("0000fe95-0000-1000-8000-00805f9b34fb");
    public static readonly Guid CharFirmware = Guid.Parse("00000004-0000-1000-8000-00805f9b34fb");
    public static readonly Guid CharAuthCtrl = Guid.Parse("00000010-0000-1000-8000-00805f9b34fb");
    public static readonly Guid CharAuthData = Guid.Parse("00000019-0000-1000-8000-00805f9b34fb");
    public static readonly Guid CharSpecCmd = Guid.Parse("0000001a-0000-1000-8000-00805f9b34fb");
    public static readonly Guid CharSpecNotify = Guid.Parse("0000001b-0000-1000-8000-00805f9b34fb");

    public const byte SiidDeviceInfo = 1;
    public const byte SiidCharger = 2;

    public const ushort PiidManufacturer = 1;
    public const ushort PiidModel = 2;
    public const ushort PiidSerialNumber = 3;
    public const ushort PiidFirmwareRevision = 4;

    public const ushort PiidPortInfoC1 = 1;
    public const ushort PiidPortInfoC2 = 2;
    public const ushort PiidPortInfoC3 = 3;
    public const ushort PiidPortInfoA = 4;
    public const ushort PiidSceneMode = 5;
    public const ushort PiidScreenSaveTime = 6;
    public const ushort PiidProtocolCtrl = 7;
    public const ushort PiidDelayDownSetting = 8;
    public const ushort PiidDelayTimeC1 = 9;
    public const ushort PiidDelayTimeC2 = 10;
    public const ushort PiidDelayTimeC3 = 11;
    public const ushort PiidDelayTimeA = 12;
    public const ushort PiidScreenLanguage = 13;
    public const ushort PiidEnter = 14;
    public const ushort PiidUsbAAlwaysOn = 15;
    public const ushort PiidPortCtrl = 16;
    public const ushort PiidC1C2Protocol = 17;
    public const ushort PiidC3AProtocol = 18;
    public const ushort PiidScreenOffWhileIdle = 19;
    public const ushort PiidScreenDirectionLock = 20;
    public const ushort PiidProtocolCtlExtend = 21;

    public const byte AiidResetSetting = 1;

    public static readonly string[] PortNames = ["c1", "c2", "c3", "a"];
}

public enum SceneMode : byte
{
    AiSmart = 1,
    DigitalEco = 2,
    TurboSingle = 3,
    Balanced = 4
}

public enum ScreenTimeout : byte
{
    Min5 = 1,
    Min10 = 2,
    Min30 = 3,
    AlwaysOn = 4,
    Min1 = 5
}

public enum ScreenLanguage : byte
{
    English = 0,
    Chinese = 1
}

public sealed record PortTelemetry
{
    public string Port { get; init; } = "c1";
    public double VoltageV { get; set; }
    public double CurrentA { get; set; }
    public double PowerW { get; set; }
    public byte ProtocolRaw { get; set; }
    public byte Status { get; set; }
    public bool SharedC3A { get; set; }
    public string ProtocolName { get; set; } = "NONE";
    public int ProtocolPowerW { get; set; }
    public bool Enabled { get; set; } = true;
    public bool DelayEnabled { get; set; }
    public int DelayMinutes { get; set; }

    public bool IsActive => Status is 1 or 0x11 || PowerW > 0.05;
    public string DisplayName => Port.ToUpperInvariant();

    public PortTelemetry Copy() => this with { };
}

public sealed record LegacyProtocolSwitches(bool Scp = true, bool MiPps = true, bool Ufcs = true);

public sealed record ExtendedProtocolSwitches(
    bool C1Pd = true,
    bool C1Pps = true,
    bool C1Ufcs = true,
    bool C2Pd = true,
    bool C2Pps = true,
    bool C2Ufcs = true,
    bool C3Scp = true,
    bool C3Ufcs = true,
    bool AScp = true,
    bool AUfcs = true
);

public sealed record MiBeaconInfo(ushort FrameControl, ushort Pdid, byte FrameCounter, string? Mac);

public sealed class ChargerState
{
    private readonly object _sync = new();

    public string Manufacturer { get; set; } = "CUKTECH";
    public string Model { get; set; } = "njcuk.fitting.ad1204";
    public string SerialNumber { get; set; } = "";
    public string FirmwareRevision { get; set; } = "";
    public bool Connected { get; set; }
    public DateTimeOffset LastUpdated { get; set; } = DateTimeOffset.MinValue;

    public Dictionary<string, PortTelemetry> Ports { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["c1"] = new PortTelemetry { Port = "c1" },
        ["c2"] = new PortTelemetry { Port = "c2" },
        ["c3"] = new PortTelemetry { Port = "c3" },
        ["a"] = new PortTelemetry { Port = "a" }
    };

    public SceneMode SceneMode { get; set; } = SceneMode.AiSmart;
    public ScreenTimeout ScreenSaveTime { get; set; } = ScreenTimeout.Min5;
    public ScreenLanguage ScreenLanguage { get; set; } = ScreenLanguage.Chinese;
    public bool UsbAAlwaysOn { get; set; }
    public bool ScreenOffWhileIdle { get; set; }
    public bool ScreenDirectionLock { get; set; }
    public LegacyProtocolSwitches ProtocolV1 { get; set; } = new();
    public ExtendedProtocolSwitches ProtocolV2 { get; set; } = new();
    public uint ProtocolV2Raw { get; set; } = 0x03030F0Fu;
    public bool SpecV2Supported { get; set; } = true;

    public double TotalPowerW
    {
        get
        {
            lock (_sync)
            {
                return Math.Round(Ports.Values.Sum(p => p.PowerW), 1);
            }
        }
    }

    public ChargerStateSnapshot Snapshot()
    {
        lock (_sync)
        {
            var c1 = Ports["c1"].Copy();
            var c2 = Ports["c2"].Copy();
            var c3 = Ports["c3"].Copy();
            var a = Ports["a"].Copy();
            return new ChargerStateSnapshot(
                Manufacturer,
                Model,
                SerialNumber,
                FirmwareRevision,
                Connected,
                LastUpdated,
                c1, c2, c3, a,
                Math.Round(c1.PowerW + c2.PowerW + c3.PowerW + a.PowerW, 1),
                SceneMode,
                ScreenSaveTime,
                ScreenLanguage,
                UsbAAlwaysOn,
                ScreenOffWhileIdle,
                ScreenDirectionLock,
                ProtocolV1,
                ProtocolV2,
                ProtocolV2Raw,
                SpecV2Supported
            );
        }
    }

    public void ApplyProperty(PropertyValue prop)
    {
        if (prop.Code != 0 || prop.Value is null)
            return;

        lock (_sync)
        {
            LastUpdated = DateTimeOffset.Now;

            if (prop.Siid == ChargerConstants.SiidDeviceInfo)
            {
                switch (prop.Piid)
                {
                    case ChargerConstants.PiidManufacturer:
                        Manufacturer = prop.Value.ToString() ?? "";
                        break;
                    case ChargerConstants.PiidModel:
                        Model = prop.Value.ToString() ?? "";
                        break;
                    case ChargerConstants.PiidSerialNumber:
                        SerialNumber = prop.Value.ToString() ?? "";
                        break;
                    case ChargerConstants.PiidFirmwareRevision:
                        FirmwareRevision = prop.Value.ToString() ?? "";
                        SpecV2Supported = ChargerCodecs.SupportsSpecV2(FirmwareRevision);
                        break;
                }
                return;
            }

            if (prop.Siid != ChargerConstants.SiidCharger)
                return;

            switch (prop.Piid)
            {
                case ChargerConstants.PiidPortInfoC1:
                case ChargerConstants.PiidPortInfoC2:
                case ChargerConstants.PiidPortInfoC3:
                case ChargerConstants.PiidPortInfoA:
                {
                    string portName = ChargerConstants.PortNames[prop.Piid - 1];
                    var decoded = ChargerCodecs.DecodePortInfo(Convert.ToUInt32(prop.Value), portName);
                    var p = Ports[portName];
                    p.VoltageV = decoded.VoltageV;
                    p.CurrentA = decoded.CurrentA;
                    p.PowerW = decoded.PowerW;
                    p.ProtocolRaw = decoded.ProtocolRaw;
                    p.Status = decoded.Status;
                    p.SharedC3A = decoded.SharedC3A;
                    break;
                }
                case ChargerConstants.PiidSceneMode:
                    SceneMode = (SceneMode)Convert.ToByte(prop.Value);
                    break;
                case ChargerConstants.PiidScreenSaveTime:
                    ScreenSaveTime = (ScreenTimeout)Convert.ToByte(prop.Value);
                    break;
                case ChargerConstants.PiidProtocolCtrl:
                    ProtocolV1 = ChargerCodecs.DecodeProtocolCtrlV1(Convert.ToByte(prop.Value));
                    break;
                case ChargerConstants.PiidDelayDownSetting:
                {
                    var mask = ChargerCodecs.DecodePortMask(Convert.ToByte(prop.Value));
                    foreach (var kv in mask) Ports[kv.Key].DelayEnabled = kv.Value;
                    break;
                }
                case ChargerConstants.PiidDelayTimeC1:
                case ChargerConstants.PiidDelayTimeC2:
                case ChargerConstants.PiidDelayTimeC3:
                case ChargerConstants.PiidDelayTimeA:
                {
                    string portName = ChargerConstants.PortNames[prop.Piid - ChargerConstants.PiidDelayTimeC1];
                    Ports[portName].DelayMinutes = Convert.ToInt32(prop.Value);
                    break;
                }
                case ChargerConstants.PiidScreenLanguage:
                    ScreenLanguage = (ScreenLanguage)Convert.ToByte(prop.Value);
                    break;
                case ChargerConstants.PiidUsbAAlwaysOn:
                    UsbAAlwaysOn = Convert.ToBoolean(prop.Value);
                    break;
                case ChargerConstants.PiidPortCtrl:
                {
                    var mask = ChargerCodecs.DecodePortMask(Convert.ToByte(prop.Value));
                    foreach (var kv in mask) Ports[kv.Key].Enabled = kv.Value;
                    break;
                }
                case ChargerConstants.PiidC1C2Protocol:
                {
                    var (c1, c2) = ChargerCodecs.DecodeDualProtocol(Convert.ToUInt32(prop.Value));
                    Ports["c1"].ProtocolName = c1.ProtocolName;
                    Ports["c1"].ProtocolPowerW = c1.PowerW;
                    Ports["c2"].ProtocolName = c2.ProtocolName;
                    Ports["c2"].ProtocolPowerW = c2.PowerW;
                    break;
                }
                case ChargerConstants.PiidC3AProtocol:
                {
                    var (c3, a) = ChargerCodecs.DecodeDualProtocol(Convert.ToUInt32(prop.Value));
                    Ports["c3"].ProtocolName = c3.ProtocolName;
                    Ports["c3"].ProtocolPowerW = c3.PowerW;
                    Ports["a"].ProtocolName = a.ProtocolName;
                    Ports["a"].ProtocolPowerW = a.PowerW;
                    break;
                }
                case ChargerConstants.PiidScreenOffWhileIdle:
                    ScreenOffWhileIdle = Convert.ToInt32(prop.Value) != 0;
                    break;
                case ChargerConstants.PiidScreenDirectionLock:
                    ScreenDirectionLock = Convert.ToInt32(prop.Value) != 0;
                    break;
                case ChargerConstants.PiidProtocolCtlExtend:
                {
                    uint raw = Convert.ToUInt32(prop.Value);
                    ProtocolV2Raw = raw;
                    ProtocolV2 = ChargerCodecs.DecodeProtocolCtlExtend(raw);
                    break;
                }
            }
        }
    }
}

public sealed record ChargerStateSnapshot(
    string Manufacturer,
    string Model,
    string SerialNumber,
    string FirmwareRevision,
    bool Connected,
    DateTimeOffset LastUpdated,
    PortTelemetry C1,
    PortTelemetry C2,
    PortTelemetry C3,
    PortTelemetry A,
    double TotalPowerW,
    SceneMode SceneMode,
    ScreenTimeout ScreenSaveTime,
    ScreenLanguage ScreenLanguage,
    bool UsbAAlwaysOn,
    bool ScreenOffWhileIdle,
    bool ScreenDirectionLock,
    LegacyProtocolSwitches ProtocolV1,
    ExtendedProtocolSwitches ProtocolV2,
    uint ProtocolV2Raw,
    bool SpecV2Supported
)
{
    public IReadOnlyList<PortTelemetry> AllPorts => [C1, C2, C3, A];

    public PortTelemetry GetPort(string port) => port.ToLowerInvariant() switch
    {
        "c1" => C1,
        "c2" => C2,
        "c3" => C3,
        "a" => A,
        _ => throw new ArgumentException($"Unknown port: {port}")
    };
}

public readonly record struct DecodedPortInfo(
    double VoltageV,
    double CurrentA,
    double PowerW,
    byte ProtocolRaw,
    byte Status,
    bool SharedC3A
);

public static class ChargerCodecs
{
    public static string ProtocolIdToName(byte protocolId) => protocolId switch
    {
        0 => "NONE",
        1 or 2 => "5V",
        3 => "QC",
        4 => "AFC",
        5 => "FCP",
        6 => "SCP",
        7 => "PD",
        8 or 9 => "PPS",
        10 => "UFCS",
        _ => $"P{protocolId}"
    };

    public static string SceneModeLabel(SceneMode mode) => mode switch
    {
        SceneMode.AiSmart => "AI智能",
        SceneMode.DigitalEco => "數碼生態",
        SceneMode.TurboSingle => "極速單充",
        SceneMode.Balanced => "均衡輸出",
        _ => $"Mode {(int)mode}"
    };

    public static string ScreenTimeoutLabel(ScreenTimeout timeout) => timeout switch
    {
        ScreenTimeout.Min1 => "1 分鐘",
        ScreenTimeout.Min5 => "5 分鐘",
        ScreenTimeout.Min10 => "10 分鐘",
        ScreenTimeout.Min30 => "30 分鐘",
        ScreenTimeout.AlwaysOn => "常亮",
        _ => $"Code {(int)timeout}"
    };

    public static bool SupportsSpecV2(string? firmwareVersion)
    {
        if (string.IsNullOrWhiteSpace(firmwareVersion)) return true;
        try
        {
            var parts = firmwareVersion.Trim().Split('_');
            var nums = parts[0].Split('.').Select(int.Parse).ToArray();
            if (nums.Length < 3) return true;
            int build = parts.Length > 1 ? int.Parse(parts[1]) : 0;
            if (nums[0] != 2) return nums[0] > 2;
            if (nums[1] != 1) return nums[1] > 1;
            if (nums[2] != 2) return nums[2] > 2;
            return build >= 40;
        }
        catch
        {
            return true;
        }
    }

    public static DecodedPortInfo DecodePortInfo(uint raw, string port = "c1")
    {
        double voltageV = Math.Round(((raw >> 24) & 0xFF) / 10.0, 1);
        double currentA = Math.Round(((raw >> 16) & 0xFF) / 10.0, 1);
        byte protocolRaw = (byte)((raw >> 8) & 0xFF);
        byte status = (byte)(raw & 0xFF);
        double powerW = Math.Round(voltageV * currentA, 1);
        bool sharedC3A = port.Equals("c3", StringComparison.OrdinalIgnoreCase) && status == 0x11;
        return new DecodedPortInfo(voltageV, currentA, powerW, protocolRaw, status, sharedC3A);
    }

    public static uint EncodePortInfo(double voltageV, double currentA, byte protocolRaw, byte status)
    {
        uint v = (uint)Math.Clamp((int)Math.Round(voltageV * 10.0), 0, 255);
        uint i = (uint)Math.Clamp((int)Math.Round(currentA * 10.0), 0, 255);
        return (v << 24) | (i << 16) | ((uint)protocolRaw << 8) | status;
    }

    public static ((string ProtocolName, int PowerW) First, (string ProtocolName, int PowerW) Second) DecodeDualProtocol(uint raw)
    {
        byte p1Id = (byte)((raw >> 24) & 0xFF);
        int p1Pwr = (int)((raw >> 16) & 0xFF);
        byte p2Id = (byte)((raw >> 8) & 0xFF);
        int p2Pwr = (int)(raw & 0xFF);
        return ((ProtocolIdToName(p1Id), p1Pwr), (ProtocolIdToName(p2Id), p2Pwr));
    }

    public static uint EncodeDualProtocol(byte p1Id, byte p1Pwr, byte p2Id, byte p2Pwr)
        => ((uint)p1Id << 24) | ((uint)p1Pwr << 16) | ((uint)p2Id << 8) | p2Pwr;

    public static Dictionary<string, bool> DecodePortMask(byte raw) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["c1"] = (raw & 0x01) != 0,
        ["c2"] = (raw & 0x02) != 0,
        ["c3"] = (raw & 0x04) != 0,
        ["a"] = (raw & 0x08) != 0
    };

    public static byte EncodePortMask(bool c1, bool c2, bool c3, bool a)
        => (byte)((c1 ? 1 : 0) | ((c2 ? 1 : 0) << 1) | ((c3 ? 1 : 0) << 2) | ((a ? 1 : 0) << 3));

    public static LegacyProtocolSwitches DecodeProtocolCtrlV1(byte raw) => new(
        Scp: (raw & 0x01) != 0,
        MiPps: (raw & 0x02) != 0,
        Ufcs: (raw & 0x04) != 0
    );

    public static byte EncodeProtocolCtrlV1(LegacyProtocolSwitches s)
        => (byte)((s.Scp ? 1 : 0) | ((s.MiPps ? 1 : 0) << 1) | ((s.Ufcs ? 1 : 0) << 2));

    public static ExtendedProtocolSwitches DecodeProtocolCtlExtend(uint raw)
    {
        byte c1 = (byte)(raw & 0xFF);
        byte c2 = (byte)((raw >> 8) & 0xFF);
        byte c3 = (byte)((raw >> 16) & 0xFF);
        byte a = (byte)((raw >> 24) & 0xFF);
        return new ExtendedProtocolSwitches(
            C1Pd: (c1 & 0x01) != 0,
            C1Pps: (c1 & 0x02) != 0,
            C1Ufcs: (c1 & 0x04) != 0,
            C2Pd: (c2 & 0x01) != 0,
            C2Pps: (c2 & 0x02) != 0,
            C2Ufcs: (c2 & 0x04) != 0,
            C3Ufcs: (c3 & 0x01) != 0,
            C3Scp: (c3 & 0x02) != 0,
            AUfcs: (a & 0x01) != 0,
            AScp: (a & 0x02) != 0
        );
    }

    public static uint EncodeProtocolCtlExtend(ExtendedProtocolSwitches s, uint baseRaw = 0)
    {
        // Read-modify-write: preserve any unknown high bits returned by newer charger firmware
        uint c1Keep = baseRaw & 0xF8u;
        uint c2Keep = (baseRaw >> 8) & 0xF8u;
        uint c3Keep = (baseRaw >> 16) & 0xFCu;
        uint aKeep = (baseRaw >> 24) & 0xFCu;

        uint c1 = c1Keep | 0x08u | (s.C1Ufcs ? 4u : 0u) | (s.C1Pps ? 2u : 0u) | (s.C1Pd ? 1u : 0u);
        uint c2 = c2Keep | 0x08u | (s.C2Ufcs ? 4u : 0u) | (s.C2Pps ? 2u : 0u) | (s.C2Pd ? 1u : 0u);
        uint c3 = c3Keep | (s.C3Scp ? 2u : 0u) | (s.C3Ufcs ? 1u : 0u);
        uint a = aKeep | (s.AScp ? 2u : 0u) | (s.AUfcs ? 1u : 0u);
        return (a << 24) | (c3 << 16) | (c2 << 8) | c1;
    }

    public static MiBeaconInfo? ParseMiBeaconFe95(ReadOnlySpan<byte> serviceData)
    {
        if (serviceData.Length < 5) return null;
        ushort frameCtrl = BinaryPrimitives.ReadUInt16LittleEndian(serviceData.Slice(0, 2));
        ushort pdid = BinaryPrimitives.ReadUInt16LittleEndian(serviceData.Slice(2, 2));
        byte counter = serviceData[4];
        bool hasMac = (frameCtrl & 0x0010) != 0;
        string? mac = null;
        if (hasMac && serviceData.Length >= 11)
        {
            var reversed = new byte[6];
            for (int i = 0; i < 6; i++) reversed[i] = serviceData[10 - i];
            mac = string.Join(":", reversed.Select(b => b.ToString("X2")));
        }
        return new MiBeaconInfo(frameCtrl, pdid, counter, mac);
    }

    public static string NormalizeMac(string mac)
    {
        var cleaned = mac.Trim().ToUpperInvariant().Replace("-", ":");
        if (!cleaned.Contains(':') && cleaned.Length == 12)
        {
            return string.Join(":", Enumerable.Range(0, 6).Select(i => cleaned.Substring(i * 2, 2)));
        }
        return cleaned;
    }

    public static ulong? MacToUInt64(string? mac)
    {
        if (string.IsNullOrWhiteSpace(mac)) return null;
        var hex = mac.Trim().Replace(":", "").Replace("-", "").Replace(" ", "");
        if (hex.Length != 12) return null;
        return ulong.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var val) ? val : null;
    }

    public static string UInt64ToMac(ulong address)
    {
        var bytes = new byte[6];
        for (int i = 0; i < 6; i++)
            bytes[5 - i] = (byte)((address >> (i * 8)) & 0xFF);
        return string.Join(":", bytes.Select(b => b.ToString("X2")));
    }

    public static IReadOnlyList<PropertyReadReq> BuildDeviceInfoReads() =>
    [
        new(ChargerConstants.SiidDeviceInfo, ChargerConstants.PiidManufacturer),
        new(ChargerConstants.SiidDeviceInfo, ChargerConstants.PiidModel),
        new(ChargerConstants.SiidDeviceInfo, ChargerConstants.PiidSerialNumber),
        new(ChargerConstants.SiidDeviceInfo, ChargerConstants.PiidFirmwareRevision)
    ];

    public static IReadOnlyList<PropertyReadReq> BuildTelemetryReads() =>
    [
        new(ChargerConstants.SiidCharger, ChargerConstants.PiidPortInfoC1),
        new(ChargerConstants.SiidCharger, ChargerConstants.PiidPortInfoC2),
        new(ChargerConstants.SiidCharger, ChargerConstants.PiidPortInfoC3),
        new(ChargerConstants.SiidCharger, ChargerConstants.PiidPortInfoA),
        new(ChargerConstants.SiidCharger, ChargerConstants.PiidC1C2Protocol),
        new(ChargerConstants.SiidCharger, ChargerConstants.PiidC3AProtocol)
    ];

    public static IReadOnlyList<PropertyReadReq> BuildSettingsReads(bool includeV2 = true)
    {
        var list = new List<PropertyReadReq>
        {
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidSceneMode),
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidScreenSaveTime),
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidProtocolCtrl),
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidDelayDownSetting),
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidDelayTimeC1),
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidDelayTimeC2),
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidDelayTimeC3),
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidDelayTimeA),
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidScreenLanguage),
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidUsbAAlwaysOn),
            new(ChargerConstants.SiidCharger, ChargerConstants.PiidPortCtrl)
        };
        if (includeV2)
        {
            list.Add(new(ChargerConstants.SiidCharger, ChargerConstants.PiidScreenOffWhileIdle));
            list.Add(new(ChargerConstants.SiidCharger, ChargerConstants.PiidScreenDirectionLock));
            list.Add(new(ChargerConstants.SiidCharger, ChargerConstants.PiidProtocolCtlExtend));
        }
        return list;
    }

    public static PropertyWriteReq BuildEnterAppWrite()
        => new(ChargerConstants.SiidCharger, ChargerConstants.PiidEnter, SpecValueType.UInt8, (byte)2);
}
