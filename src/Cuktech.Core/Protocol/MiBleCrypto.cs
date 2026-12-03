using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Cuktech.Core.Protocol;

public sealed class MiBleCryptoException : Exception
{
    public MiBleCryptoException(string message) : base(message) { }
    public MiBleCryptoException(string message, Exception inner) : base(message, inner) { }
}

public sealed record SessionKeys(
    byte[] DevKey, // okm[0..16]  device -> app
    byte[] AppKey, // okm[16..32] app -> device
    byte[] DevIv,  // okm[32..36] 4-byte IV prefix
    byte[] AppIv,  // okm[36..40] 4-byte IV prefix
    byte[] Extra   // okm[40..64] reserved 24 bytes
);

public static class MiBleCrypto
{
    private static readonly byte[] LoginHkdfInfo = Encoding.UTF8.GetBytes("mible-login-info");
    public const int MicTagLength = 4;

    public static byte[] ParseTokenHex(string tokenHex)
    {
        if (string.IsNullOrWhiteSpace(tokenHex))
            throw new MiBleCryptoException("Device token is empty.");

        var cleaned = tokenHex.Trim()
            .Replace(":", "")
            .Replace("-", "")
            .Replace(" ", "");

        byte[] raw;
        try
        {
            raw = Convert.FromHexString(cleaned);
        }
        catch (FormatException ex)
        {
            throw new MiBleCryptoException($"Invalid hex token: {ex.Message}", ex);
        }

        if (raw.Length is not (12 or 16))
            throw new MiBleCryptoException($"Expected 12-byte (24-hex) or 16-byte (32-hex) token, got {raw.Length} bytes.");

        return raw;
    }

    public static byte[] GenerateAppRand()
    {
        var buf = new byte[16];
        RandomNumberGenerator.Fill(buf);
        return buf;
    }

    public static SessionKeys DeriveSessionKeys(byte[] token, byte[] appRand, byte[] devRand)
    {
        if (appRand.Length != 16 || devRand.Length != 16)
            throw new MiBleCryptoException($"app_rand and dev_rand must be 16 bytes (got {appRand.Length}, {devRand.Length}).");

        var salt = new byte[32];
        Buffer.BlockCopy(appRand, 0, salt, 0, 16);
        Buffer.BlockCopy(devRand, 0, salt, 16, 16);

        var okm = HKDF.DeriveKey(HashAlgorithmName.SHA256, token, 64, salt, LoginHkdfInfo);
        return new SessionKeys(
            DevKey: okm[0..16],
            AppKey: okm[16..32],
            DevIv: okm[32..36],
            AppIv: okm[36..40],
            Extra: okm[40..64]
        );
    }

    public static byte[] ComputeDevConfirm(byte[] devKey, byte[] devRand, byte[] appRand)
    {
        var msg = new byte[devRand.Length + appRand.Length];
        Buffer.BlockCopy(devRand, 0, msg, 0, devRand.Length);
        Buffer.BlockCopy(appRand, 0, msg, devRand.Length, appRand.Length);
        return HMACSHA256.HashData(devKey, msg);
    }

    public static byte[] ComputeAppConfirm(byte[] appKey, byte[] appRand, byte[] devRand)
    {
        var msg = new byte[appRand.Length + devRand.Length];
        Buffer.BlockCopy(appRand, 0, msg, 0, appRand.Length);
        Buffer.BlockCopy(devRand, 0, msg, appRand.Length, devRand.Length);
        return HMACSHA256.HashData(appKey, msg);
    }

    public static bool VerifyDevConfirm(byte[] devKey, byte[] devRand, byte[] appRand, byte[] devConfirm)
    {
        var expected = ComputeDevConfirm(devKey, devRand, appRand);
        return expected.Length == devConfirm.Length &&
               CryptographicOperations.FixedTimeEquals(expected, devConfirm);
    }
}

public sealed class MscCipher : IDisposable
{
    private readonly SessionKeys _keys;
    private readonly AesCcm _appCcm;
    private readonly AesCcm _devCcm;
    private readonly object _encryptLock = new();
    private uint _appCounter;

    public MscCipher(SessionKeys keys, uint initialAppCounter = 0)
    {
        _keys = keys;
        _appCounter = initialAppCounter;
        _appCcm = new AesCcm(keys.AppKey);
        _devCcm = new AesCcm(keys.DevKey);
    }

    public SessionKeys Keys => _keys;
    public uint AppCounter => _appCounter;

    public byte[] EncryptToDevice(ReadOnlySpan<byte> plaintext)
    {
        lock (_encryptLock)
        {
            uint counter = _appCounter++;
            Span<byte> nonce = stackalloc byte[12];
            _keys.AppIv.CopyTo(nonce[..4]);
            nonce[4..8].Clear();
            BinaryPrimitives.WriteUInt32LittleEndian(nonce[8..12], counter);

            var output = new byte[2 + plaintext.Length + MiBleCrypto.MicTagLength];
            BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(0, 2), (ushort)(counter & 0xFFFF));

            var ciphertextSpan = output.AsSpan(2, plaintext.Length);
            var tagSpan = output.AsSpan(2 + plaintext.Length, MiBleCrypto.MicTagLength);
            _appCcm.Encrypt(nonce, plaintext, ciphertextSpan, tagSpan);
            return output;
        }
    }

    public byte[] DecryptFromDevice(ReadOnlySpan<byte> payload)
    {
        if (payload.Length <= 2 + MiBleCrypto.MicTagLength)
            throw new MiBleCryptoException($"Encrypted payload too short ({payload.Length} bytes).");

        Span<byte> nonce = stackalloc byte[12];
        _keys.DevIv.CopyTo(nonce[..4]);
        nonce[4..8].Clear();
        payload[..2].CopyTo(nonce[8..10]);
        nonce[10..12].Clear();

        int ctLen = payload.Length - 2 - MiBleCrypto.MicTagLength;
        var ciphertext = payload.Slice(2, ctLen);
        var tag = payload.Slice(2 + ctLen, MiBleCrypto.MicTagLength);
        var plaintext = new byte[ctLen];

        try
        {
            _devCcm.Decrypt(nonce, ciphertext, tag, plaintext);
            return plaintext;
        }
        catch (CryptographicException ex)
        {
            throw new MiBleCryptoException($"AES-128-CCM decryption failed: {ex.Message}", ex);
        }
    }

    public void Dispose()
    {
        _appCcm.Dispose();
        _devCcm.Dispose();
    }
}
