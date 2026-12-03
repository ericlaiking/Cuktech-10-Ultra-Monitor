using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cuktech.Core.Device;

namespace Cuktech.Core.Cloud;

public sealed class CloudAuthException : Exception
{
    public CloudAuthException(string message) : base(message) { }
    public CloudAuthException(string message, Exception inner) : base(message, inner) { }
}

public sealed record QrLoginSession(
    string LoginUrl,
    string QrImageUrl,
    string LongPollUrl
);

public sealed record CloudDeviceInfo(
    string Did,
    string Name,
    string Model,
    string Mac,
    string Token,
    string BeaconKey = ""
)
{
    public string BestBleToken => !string.IsNullOrWhiteSpace(Token) ? Token : BeaconKey;
}

/// <summary>
/// One-time Xiaomi Cloud QR-code login helper to retrieve the charger's BLE StandardAuth Token &amp; MAC.
/// Once saved locally, the app runs 100% offline over local BLE.
/// </summary>
public sealed class XiaomiCloudQrClient : IDisposable
{
    private const string UserAgent = "Android-7.1.1-1.0.0-ONEPLUS A3010-136-7891234567890 APP/xiaomi.smarthome APPV/62830";

    public static readonly IReadOnlyDictionary<string, string> ApiServers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["cn"] = "https://api.io.mi.com/app",
        ["sg"] = "https://sg.api.io.mi.com/app",
        ["de"] = "https://de.api.io.mi.com/app",
        ["us"] = "https://us.api.io.mi.com/app",
        ["ru"] = "https://ru.api.io.mi.com/app",
        ["i2"] = "https://i2.api.io.mi.com/app"
    };

    private readonly string _server;
    private readonly CookieContainer _cookies = new();
    private readonly HttpClient _http;
    private string _userId = "";
    private string _serviceToken = "";
    private string _ssecurity = "";

    public XiaomiCloudQrClient(string server = "cn")
    {
        if (!ApiServers.ContainsKey(server))
            throw new ArgumentException($"Unsupported server '{server}'.", nameof(server));
        _server = server.ToLowerInvariant();

        var handler = new HttpClientHandler
        {
            CookieContainer = _cookies,
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.None
        };
        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(35)
        };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
    }

    public async Task<QrLoginSession> RequestQrSessionAsync(CancellationToken ct = default)
    {
        var queryParams = new Dictionary<string, string>
        {
            ["_qrsize"] = "240",
            ["qs"] = "%3Fsid%3Dxiaomiio%26_json%3Dtrue",
            ["callback"] = "https://sts.api.io.mi.com/sts",
            ["_hasLogo"] = "false",
            ["sid"] = "xiaomiio",
            ["serviceParam"] = "",
            ["_locale"] = "zh_CN",
            ["_dc"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()
        };

        var qs = string.Join("&", queryParams.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
        var url = $"https://account.xiaomi.com/longPolling/loginUrl?{qs}";

        using var resp = await _http.GetAsync(url, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        using var doc = ParseXiaomiJson(text);
        var root = doc.RootElement;

        if (!root.TryGetProperty("code", out var codeEl) || codeEl.GetInt32() != 0)
            throw new CloudAuthException($"無法取得小米 QR 登入連結：{text}");

        string loginUrl = root.TryGetProperty("loginUrl", out var l) ? l.GetString() ?? "" : "";
        string qrUrl = root.TryGetProperty("qr", out var q) ? q.GetString() ?? "" : "";
        string lpUrl = root.TryGetProperty("lp", out var lp) ? lp.GetString() ?? "" : "";

        if (string.IsNullOrWhiteSpace(lpUrl))
            throw new CloudAuthException("小米回應缺少長輪詢網址 (lp)。");

        return new QrLoginSession(loginUrl, qrUrl, lpUrl);
    }

    public async Task<byte[]> DownloadQrImageAsync(string qrUrl, CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync(qrUrl, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    public async Task WaitForQrConfirmationAsync(string lpUrl, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromMinutes(3));
        while (DateTimeOffset.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            HttpResponseMessage resp;
            try
            {
                using var pollCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                pollCts.CancelAfter(TimeSpan.FromSeconds(30));
                resp = await _http.GetAsync(lpUrl, pollCts.Token).ConfigureAwait(false);
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                continue;
            }
            catch (HttpRequestException)
            {
                await Task.Delay(1000, ct).ConfigureAwait(false);
                continue;
            }

            using (resp)
            {
                if (resp.StatusCode != HttpStatusCode.OK)
                    continue;

                var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                using var doc = ParseXiaomiJson(text);
                var root = doc.RootElement;

                if (root.TryGetProperty("code", out var codeEl) &&
                    codeEl.GetInt32() == 0 &&
                    root.TryGetProperty("location", out var locEl))
                {
                    var location = locEl.GetString();
                    if (string.IsNullOrWhiteSpace(location)) continue;

                    _userId = root.TryGetProperty("userId", out var uidEl) ? uidEl.ToString() : "";
                    _ssecurity = root.TryGetProperty("ssecurity", out var secEl) ? secEl.GetString() ?? "" : "";

                    using var locResp = await _http.GetAsync(location, ct).ConfigureAwait(false);
                    locResp.EnsureSuccessStatusCode();

                    string? token = FindServiceToken(location, locResp);
                    if (string.IsNullOrWhiteSpace(token))
                        throw new CloudAuthException("掃碼登入成功，但未取得 serviceToken Cookie。");

                    _serviceToken = token;
                    return;
                }
            }
        }

        throw new CloudAuthException("等待掃碼確認逾時，請重新產生 QR Code。");
    }

    private string? FindServiceToken(string location, HttpResponseMessage locResp)
    {
        Uri[] uris =
        [
            new Uri(location),
            new Uri("https://sts.api.io.mi.com/sts"),
            new Uri("https://api.io.mi.com"),
            new Uri(ApiServers[_server])
        ];

        foreach (var uri in uris)
        {
            foreach (Cookie c in _cookies.GetCookies(uri))
            {
                if (c.Name == "serviceToken" && !string.IsNullOrWhiteSpace(c.Value))
                    return c.Value;
            }
        }

        if (locResp.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var sc in setCookies)
            {
                var part = sc.Split(';').FirstOrDefault(p => p.Trim().StartsWith("serviceToken=", StringComparison.Ordinal));
                if (part is not null)
                    return part.Trim()["serviceToken=".Length..];
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<CloudDeviceInfo>> ListDevicesAsync(bool onlyCuktech = true, CancellationToken ct = default)
    {
        var json = await MiotPostAsync("/home/device_list", new { getVirtualModel = false, getHuamiDevices = 0 }, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);

        var devices = new List<CloudDeviceInfo>();
        if (!doc.RootElement.TryGetProperty("result", out var resultEl) ||
            !resultEl.TryGetProperty("list", out var listEl) ||
            listEl.ValueKind != JsonValueKind.Array)
        {
            return devices;
        }

        foreach (var item in listEl.EnumerateArray())
        {
            string model = item.TryGetProperty("model", out var m) ? m.GetString() ?? "" : "";
            bool isCuktech = ChargerConstants.TargetModels.Contains(model, StringComparer.OrdinalIgnoreCase) ||
                             model.Contains("njcuk", StringComparison.OrdinalIgnoreCase);
            if (onlyCuktech && !isCuktech)
                continue;

            string did = item.TryGetProperty("did", out var d) ? d.ToString() : "";
            string name = item.TryGetProperty("name", out var n) ? n.GetString() ?? model : model;
            string mac = item.TryGetProperty("mac", out var macEl) ? (macEl.GetString() ?? "").ToUpperInvariant() : "";
            string token = item.TryGetProperty("token", out var tokEl) ? tokEl.GetString() ?? "" : "";
            string beaconKey = "";

            try
            {
                var bkJson = await MiotPostAsync("/v2/device/blt_get_beaconkey", new { did, pdid = 1 }, ct).ConfigureAwait(false);
                using var bkDoc = JsonDocument.Parse(bkJson);
                if (bkDoc.RootElement.TryGetProperty("result", out var bkRes) &&
                    bkRes.TryGetProperty("beaconkey", out var bkEl))
                {
                    beaconKey = bkEl.GetString() ?? "";
                }
            }
            catch
            {
                // Optional beaconkey
            }

            devices.Add(new CloudDeviceInfo(did, name, model, mac, token, beaconKey));
        }

        return devices;
    }

    private async Task<string> MiotPostAsync(string path, object payload, CancellationToken ct)
    {
        var baseUrl = ApiServers[_server];
        var url = baseUrl + path;
        string nonce = GenerateNonce();
        string signedNonce = SignedNonce(_ssecurity, nonce);

        var dataJson = JsonSerializer.Serialize(payload);
        var encParams = GenerateEncParams(url, "POST", signedNonce, nonce, new Dictionary<string, string>
        {
            ["data"] = dataJson
        });

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(encParams)
        };
        req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        req.Headers.TryAddWithoutValidation("x-xiaomi-protocal-flag-cli", "PROTOCAL-HTTP2");
        req.Headers.TryAddWithoutValidation("MIOT-ENCRYPT-ALGORITHM", "ENCRYPT-RC4");
        req.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");

        var cookieHeader = string.Join("; ",
            $"userId={_userId}",
            $"yetAnotherServiceToken={_serviceToken}",
            $"serviceToken={_serviceToken}",
            "locale=zh_CN",
            "timezone=GMT+08:00",
            "is_daylight=0",
            "dst_offset=0",
            "channel=MI_APP_STORE");
        req.Headers.TryAddWithoutValidation("Cookie", cookieHeader);

        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var bodyB64 = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var decrypted = Rc4Crypt(Convert.FromBase64String(signedNonce), Convert.FromBase64String(bodyB64));
        return Encoding.UTF8.GetString(decrypted);
    }

    private static JsonDocument ParseXiaomiJson(string text)
    {
        var cleaned = text.Trim();
        if (cleaned.StartsWith("&&&START&&&", StringComparison.Ordinal))
            cleaned = cleaned["&&&START&&&".Length..];
        return JsonDocument.Parse(cleaned);
    }

    private static string GenerateNonce()
    {
        var raw = new byte[12];
        RandomNumberGenerator.Fill(raw.AsSpan(0, 8));
        uint minutes = (uint)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 60000);
        BinaryPrimitives.WriteUInt32BigEndian(raw.AsSpan(8, 4), minutes);
        return Convert.ToBase64String(raw);
    }

    private static string SignedNonce(string ssecurity, string nonce)
    {
        var a = Convert.FromBase64String(ssecurity);
        var b = Convert.FromBase64String(nonce);
        var combined = new byte[a.Length + b.Length];
        Buffer.BlockCopy(a, 0, combined, 0, a.Length);
        Buffer.BlockCopy(b, 0, combined, a.Length, b.Length);
        return Convert.ToBase64String(SHA256.HashData(combined));
    }

    private static byte[] Rc4Crypt(byte[] key, byte[] data)
    {
        var s = new byte[256];
        for (int k = 0; k < 256; k++) s[k] = (byte)k;

        int j = 0;
        for (int i = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
        }

        int iIdx = 0;
        j = 0;
        // MiOT RC4 drops first 1024 keystream bytes
        for (int k = 0; k < 1024; k++)
        {
            iIdx = (iIdx + 1) & 0xFF;
            j = (j + s[iIdx]) & 0xFF;
            (s[iIdx], s[j]) = (s[j], s[iIdx]);
        }

        var output = new byte[data.Length];
        for (int k = 0; k < data.Length; k++)
        {
            iIdx = (iIdx + 1) & 0xFF;
            j = (j + s[iIdx]) & 0xFF;
            (s[iIdx], s[j]) = (s[j], s[iIdx]);
            output[k] = (byte)(data[k] ^ s[(s[iIdx] + s[j]) & 0xFF]);
        }
        return output;
    }

    private static string GenerateEncSignature(string uri, string method, string signedNonce, IDictionary<string, string> parameters)
    {
        var parts = new List<string> { method.ToUpperInvariant() };
        int appIdx = uri.IndexOf("/app", StringComparison.Ordinal);
        parts.Add(appIdx >= 0 ? uri[(appIdx + 4)..] : uri);

        foreach (var k in parameters.Keys.OrderBy(x => x, StringComparer.Ordinal))
            parts.Add($"{k}={parameters[k]}");

        parts.Add(signedNonce);
        var raw = Encoding.UTF8.GetBytes(string.Join("&", parts));
        return Convert.ToBase64String(SHA1.HashData(raw));
    }

    private static Dictionary<string, string> GenerateEncParams(
        string uri,
        string method,
        string signedNonce,
        string nonce,
        IDictionary<string, string> parameters)
    {
        var key = Convert.FromBase64String(signedNonce);
        var p = new Dictionary<string, string>(parameters)
        {
            ["rc4_hash__"] = GenerateEncSignature(uri, method, signedNonce, parameters)
        };

        var enc = new Dictionary<string, string>();
        foreach (var kv in p)
        {
            var cipher = Rc4Crypt(key, Encoding.UTF8.GetBytes(kv.Value));
            enc[kv.Key] = Convert.ToBase64String(cipher);
        }

        enc["signature"] = GenerateEncSignature(uri, method, signedNonce, enc);
        enc["ssecurity"] = "";
        enc["_nonce"] = nonce;
        return enc;
    }

    public void Dispose()
    {
        _http.Dispose();
    }
}
