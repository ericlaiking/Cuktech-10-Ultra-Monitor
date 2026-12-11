using System.Buffers.Binary;
using System.Text;
using Cuktech.Core.Client;
using Cuktech.Core.Device;
using Cuktech.Core.Protocol;
using Xunit;

namespace Cuktech.Core.Tests;

public class ProtocolTests
{
    [Fact]
    public void StandardAuth_HkdfAndAesCcm_Roundtrip()
    {
        var token = MiBleCrypto.ParseTokenHex("00112233445566778899aabb");
        var appRand = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
        var devRand = Enumerable.Range(16, 16).Select(i => (byte)i).ToArray();

        var keys = MiBleCrypto.DeriveSessionKeys(token, appRand, devRand);
        Assert.Equal(16, keys.DevKey.Length);
        Assert.Equal(16, keys.AppKey.Length);
        Assert.Equal(4, keys.DevIv.Length);
        Assert.Equal(4, keys.AppIv.Length);
        Assert.Equal(24, keys.Extra.Length);

        var devConfirm = MiBleCrypto.ComputeDevConfirm(keys.DevKey, devRand, appRand);
        Assert.True(MiBleCrypto.VerifyDevConfirm(keys.DevKey, devRand, appRand, devConfirm));
        Assert.False(MiBleCrypto.VerifyDevConfirm(keys.DevKey, devRand, appRand, new byte[32]));
        Assert.Equal(32, MiBleCrypto.ComputeAppConfirm(keys.AppKey, appRand, devRand).Length);

        using var appCipher = new MscCipher(keys, 0);
        var swapped = new SessionKeys(keys.AppKey, keys.DevKey, keys.AppIv, keys.DevIv, keys.Extra);
        using var devSide = new MscCipher(swapped, 0);

        var plaintext = SpecV2.EncodeProtocolExchange(7, 2);
        var ct = appCipher.EncryptToDevice(plaintext);
        Assert.Equal([0x00, 0x00], ct[..2]);
        Assert.Equal(2 + plaintext.Length + 4, ct.Length);
        Assert.Equal(plaintext, devSide.DecryptFromDevice(ct));

        var hello = Encoding.UTF8.GetBytes("hello-cuktech");
        var ct2 = appCipher.EncryptToDevice(hello);
        Assert.Equal([0x01, 0x00], ct2[..2]);
        Assert.Equal(hello, devSide.DecryptFromDevice(ct2));

        // Tampered tag must throw
        var tampered = ct2.ToArray();
        tampered[^1] ^= 0xFF;
        Assert.Throws<MiBleCryptoException>(() => devSide.DecryptFromDevice(tampered));
    }

    [Fact]
    public void Parcel_MultiPackAndSinglePack_Assembly()
    {
        var payload = Enumerable.Range(0, 50).Select(i => (byte)i).ToArray();
        var frames = ParcelProtocol.SplitFrames(payload, dmtu: 18);
        Assert.Equal(3, frames.Count);
        Assert.Equal([0x01, 0x00], frames[0][..2]);
        Assert.Equal([0x03, 0x00], frames[2][..2]);

        var asm = new ParcelAssembler();
        var (ack, done) = asm.Feed(ParcelProtocol.EncodeCmdStart(0x00, (ushort)frames.Count));
        Assert.Equal(ParcelProtocol.AckReady, ack);
        Assert.Null(done);

        for (int i = 0; i < frames.Count - 1; i++)
        {
            (ack, done) = asm.Feed(frames[i]);
            Assert.Null(ack);
            Assert.Null(done);
        }

        (ack, done) = asm.Feed(frames[^1]);
        Assert.Equal(ParcelProtocol.AckSuccess, ack);
        Assert.NotNull(done);
        Assert.Equal(0x00, done.DataType);
        Assert.Equal(payload, done.Payload);

        // Single-pack
        var shortData = Encoding.ASCII.GetBytes("short");
        (ack, done) = asm.Feed(ParcelProtocol.EncodeSinglePack(0x0B, shortData));
        Assert.Equal(ParcelProtocol.AckSingleSuccess, ack);
        Assert.NotNull(done);
        Assert.Equal(0x0B, done.DataType);
        Assert.Equal(shortData, done.Payload);
    }

    [Fact]
    public void SpecV2_EncodersAndDecoders_MatchExactHexVectors()
    {
        // 0xF0 protocol_exchange
        var ex = SpecV2.EncodeProtocolExchange(1, 2);
        Assert.Equal(Convert.FromHexString("05200100f0"), ex);
        var decEx = SpecV2.DecodeFrame(ex);
        Assert.Equal(2, decEx.Version);
        Assert.Equal(1, decEx.Tid);
        Assert.Equal(SpecOpcode.ProtocolExchange, decEx.Opcode);

        // 0x02 get_properties
        var gp = SpecV2.EncodeGetProperties(2, [new PropertyReadReq(2, 1), new PropertyReadReq(2, 16)]);
        Assert.Equal(Convert.FromHexString("0c2002000202020100021000"), gp);

        // 0x00 set_properties (enter=2)
        var sp = SpecV2.EncodeSetProperties(3, [new PropertyWriteReq(2, 14, SpecValueType.UInt8, (byte)2)]);
        Assert.Equal(Convert.FromHexString("0c2003000001020e00011002"), sp);

        // 0x03 get_properties-rsp with uint32, type=15 raw/null, and error -4001
        using var ms = new MemoryStream();
        ms.WriteByte(3);
        var entry1 = new byte[11];
        entry1[0] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(entry1.AsSpan(1, 2), 1);
        BinaryPrimitives.WriteInt16LittleEndian(entry1.AsSpan(3, 2), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(entry1.AsSpan(5, 2), (ushort)(((int)SpecValueType.UInt32 << 12) | 4));
        BinaryPrimitives.WriteUInt32LittleEndian(entry1.AsSpan(7, 4), 0xC8200701u);
        ms.Write(entry1);

        var entry2 = new byte[7];
        entry2[0] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(entry2.AsSpan(1, 2), 19);
        BinaryPrimitives.WriteInt16LittleEndian(entry2.AsSpan(3, 2), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(entry2.AsSpan(5, 2), (ushort)((15 << 12) | 0));
        ms.Write(entry2);

        var entry3 = new byte[5];
        entry3[0] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(entry3.AsSpan(1, 2), 21);
        BinaryPrimitives.WriteInt16LittleEndian(entry3.AsSpan(3, 2), -4001);
        ms.Write(entry3);

        var body = ms.ToArray();
        var rawRsp = new byte[5 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(rawRsp.AsSpan(0, 2), (ushort)((2 << 12) | rawRsp.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(rawRsp.AsSpan(2, 2), 2);
        rawRsp[4] = (byte)SpecOpcode.GetPropertiesRsp;
        body.CopyTo(rawRsp, 5);

        var decRsp = SpecV2.DecodeFrame(rawRsp);
        Assert.Equal(3, decRsp.Properties.Count);
        Assert.Equal(0, decRsp.Properties[0].Code);
        Assert.Equal(0xC8200701u, decRsp.Properties[0].Value);
        Assert.Equal(SpecValueType.Raw, decRsp.Properties[1].ValueType);
        Assert.Equal(-4001, decRsp.Properties[2].Code);
        Assert.Null(decRsp.Properties[2].Value);

        // 0x05 action
        var act = SpecV2.EncodeAction(4, 2, 1, [new ActionArg(1, SpecValueType.UInt8, (byte)9)]);
        Assert.Equal(Convert.FromHexString("0d20040005020101"), act[..8]);
    }

    [Fact]
    public void ChargerBitfieldCodecs_AndMiBeacon_AreAccurate()
    {
        uint raw = ChargerCodecs.EncodePortInfo(20.0, 3.2, 7, 1);
        Assert.Equal(0xC8200701u, raw);
        var info = ChargerCodecs.DecodePortInfo(raw, "c1");
        Assert.Equal(20.0, info.VoltageV);
        Assert.Equal(3.2, info.CurrentA);
        Assert.Equal(64.0, info.PowerW);
        Assert.Equal(7, info.ProtocolRaw);
        Assert.Equal(1, info.Status);
        Assert.False(info.SharedC3A);

        var c3Shared = ChargerCodecs.DecodePortInfo(ChargerCodecs.EncodePortInfo(5.0, 2.0, 1, 0x11), "c3");
        Assert.True(c3Shared.SharedC3A);

        uint dual = ChargerCodecs.EncodeDualProtocol(7, 100, 10, 44);
        var (p1, p2) = ChargerCodecs.DecodeDualProtocol(dual);
        Assert.Equal(("PD", 100), p1);
        Assert.Equal(("UFCS", 44), p2);

        byte mask = ChargerCodecs.EncodePortMask(true, false, true, true);
        Assert.Equal(0b1101, mask);
        var decMask = ChargerCodecs.DecodePortMask(mask);
        Assert.True(decMask["c1"]);
        Assert.False(decMask["c2"]);
        Assert.True(decMask["c3"]);
        Assert.True(decMask["a"]);

        var v2 = new ExtendedProtocolSwitches(
            C1Pd: true, C1Pps: true, C1Ufcs: false,
            C2Pd: true, C2Pps: false, C2Ufcs: true,
            C3Scp: true, C3Ufcs: false,
            AScp: false, AUfcs: true);
        uint encV2 = ChargerCodecs.EncodeProtocolCtlExtend(v2);
        Assert.Equal(0x08u | 0x02u | 0x01u, encV2 & 0xFF);
        Assert.Equal(0x08u | 0x04u | 0x01u, (encV2 >> 8) & 0xFF);
        Assert.Equal(0x02u, (encV2 >> 16) & 0xFF);
        Assert.Equal(0x01u, (encV2 >> 24) & 0xFF);
        Assert.Equal(v2, ChargerCodecs.DecodeProtocolCtlExtend(encV2));

        Assert.True(ChargerCodecs.SupportsSpecV2("2.1.2_0040"));
        Assert.True(ChargerCodecs.SupportsSpecV2("2.1.2_0045"));
        Assert.False(ChargerCodecs.SupportsSpecV2("2.1.2_0039"));

        // MiBeacon MAC extraction (reversed bytes)
        var beaconRaw = new byte[11];
        BinaryPrimitives.WriteUInt16LittleEndian(beaconRaw.AsSpan(0, 2), 0x0058);
        BinaryPrimitives.WriteUInt16LittleEndian(beaconRaw.AsSpan(2, 2), 0x1234);
        beaconRaw[4] = 7;
        Convert.FromHexString("ffeeddccbbaa").CopyTo(beaconRaw, 5);
        var beacon = ChargerCodecs.ParseMiBeaconFe95(beaconRaw);
        Assert.NotNull(beacon);
        Assert.Equal(0x1234, beacon.Pdid);
        Assert.Equal("AA:BB:CC:DD:EE:FF", beacon.Mac);
    }

    [Fact]
    public async Task EndToEnd_MockCharger_AuthTelemetryAndControls()
    {
        await using var transport = new MockChargerTransport(MockChargerTransport.DefaultMockToken, dynamicScenario: false);
        await using var client = new CuktechUltraClient(transport, MockChargerTransport.DefaultMockToken);

        var snap = await client.ConnectAsync();
        Assert.True(snap.Connected);
        Assert.Equal("2.1.2_0045", snap.FirmwareRevision);
        Assert.True(snap.TotalPowerW > 50.0);
        Assert.Equal("PD", snap.C1.ProtocolName);
        Assert.Equal("PPS", snap.C2.ProtocolName);

        // Toggle C2 off and verify state updates
        await client.SetPortEnabledAsync("c2", false);
        await client.RefreshTelemetryAsync();
        var afterOff = client.State.Snapshot();
        Assert.False(afterOff.C2.Enabled);
        Assert.Equal(0.0, afterOff.C2.PowerW);

        // Change scene mode
        await client.SetSceneModeAsync(SceneMode.TurboSingle);
        Assert.Equal(SceneMode.TurboSingle, client.State.Snapshot().SceneMode);

        // Set timer on C1
        await client.SetPortTimerAsync("c1", 90);
        Assert.True(client.State.Snapshot().C1.DelayEnabled);
        Assert.Equal(90, client.State.Snapshot().C1.DelayMinutes);
    }

    [Fact]
    public void ConfigStore_RoundTripsTargetMonitorAndOffset()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"cuktech_cfg_test_{Guid.NewGuid():N}.json");
        try
        {
            var cfg = new Cuktech.Core.Config.AppConfig
            {
                Mac = "AA:BB:CC:DD:EE:FF",
                Token = "00112233445566778899aabb",
                TargetMonitor = @"\\.\DISPLAY2",
                OffsetX = 1240
            };
            Cuktech.Core.Config.ConfigStore.Save(cfg, tmp);
            var loaded = Cuktech.Core.Config.ConfigStore.Load(tmp);
            Assert.Equal(@"\\.\DISPLAY2", loaded.TargetMonitor);
            Assert.Equal(1240, loaded.OffsetX);
            Assert.True(loaded.CheckUpdatesOnStartup);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    [Fact]
    public void ProtocolCtlExtend_PreservesUnknownHighFirmwareBits()
    {
        // Simulate newer firmware returning extra high bits (e.g. 0xA0 on C1, 0x40 on C2, 0x10 on C3, 0x20 on A)
        uint originalRaw = 0x23134FBFu;
        var decoded = ChargerCodecs.DecodeProtocolCtlExtend(originalRaw);
        Assert.True(decoded.C1Pd);
        Assert.True(decoded.C1Pps);
        Assert.True(decoded.C1Ufcs);

        // Toggle only C1Ufcs off and AScp off
        var updated = decoded with { C1Ufcs = false, AScp = false };
        uint encoded = ChargerCodecs.EncodeProtocolCtlExtend(updated, originalRaw);

        // High bits must remain untouched
        Assert.Equal(0xB8u, encoded & 0xF8u);
        Assert.Equal(0x48u, (encoded >> 8) & 0xF8u);
        Assert.Equal(0x10u, (encoded >> 16) & 0xFCu);
        Assert.Equal(0x20u, (encoded >> 24) & 0xFCu);

        var reDecoded = ChargerCodecs.DecodeProtocolCtlExtend(encoded);
        Assert.Equal(updated, reDecoded);
    }

    [Fact]
    public void ReleaseMetadataParser_ParsesGitHubLatestReleaseAndSha256()
    {
        const string sampleJson = """
        {
          "tag_name": "v1.2.0",
          "name": "v1.2.0 - Per-Port Protocols & App OTA",
          "body": "### What's New\n- Per-port PD/PPS/UFCS/SCP switches",
          "html_url": "https://github.com/ericlaiking/Cuktech-10-Ultra-Monitor/releases/tag/v1.2.0",
          "published_at": "2026-12-11T08:00:00Z",
          "assets": [
            {
              "name": "Cuktech10UltraMonitor.exe",
              "size": 26300000,
              "digest": "sha256:bc81bfd6d275869bdcda07ee9d1043d2320f1e032af53daeb09a76b9925453b6",
              "browser_download_url": "https://github.com/ericlaiking/Cuktech-10-Ultra-Monitor/releases/download/v1.2.0/Cuktech10UltraMonitor.exe"
            }
          ]
        }
        """;

        var newer = Cuktech.Core.Updates.ReleaseMetadataParser.ParseGitHubLatestRelease(sampleJson, new Version(1, 1, 0));
        Assert.True(newer.IsUpdateAvailable);
        Assert.Equal(new Version(1, 2, 0), newer.LatestVersion);
        Assert.Equal("bc81bfd6d275869bdcda07ee9d1043d2320f1e032af53daeb09a76b9925453b6", newer.AssetSha256);
        Assert.Equal(26300000, newer.AssetSizeBytes);

        var same = Cuktech.Core.Updates.ReleaseMetadataParser.ParseGitHubLatestRelease(sampleJson, new Version(1, 2, 0));
        Assert.False(same.IsUpdateAvailable);

        var older = Cuktech.Core.Updates.ReleaseMetadataParser.ParseGitHubLatestRelease(sampleJson, new Version(1, 3, 0));
        Assert.False(older.IsUpdateAvailable);
    }
}
