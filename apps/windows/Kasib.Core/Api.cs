using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kasib;

/// <summary>Why a call to the server did not work.</summary>
public sealed class ApiException(string message, int status = 0, bool signedOut = false, bool locked = false, bool twoStep = false, bool offline = false) : Exception(message)
{
    public int Status { get; } = status;
    public bool SignedOut { get; } = signedOut;
    public bool Locked { get; } = locked;
    public bool TwoStep { get; } = twoStep;
    public bool Offline { get; } = offline;
}

/// <summary>The server of one business: https://&lt;business&gt;/api/app/...</summary>
public sealed class Api(string host, string? token = null)
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        ConnectTimeout = TimeSpan.FromSeconds(20),
    })
    { Timeout = TimeSpan.FromSeconds(90) };

    public string Host { get; } = host;
    public string? Token { get; set; } = token;

    /// <summary>"mystore", "mystore.kasib.af", "https://mystore.kasib.af/login" all become "mystore.kasib.af".</summary>
    public static string NormalizeHost(string input)
    {
        var h = input.Trim().ToLowerInvariant();
        foreach (var scheme in new[] { "https://", "http://" })
            if (h.StartsWith(scheme)) h = h[scheme.Length..];
        h = h.Split('/')[0].Split('?')[0];
        if (h.Length > 0 && !h.Contains('.') && !h.Contains(':')) h += ".kasib.af";
        return h;
    }

    private Uri Url(string path)
    {
        var name = Host.Split(':')[0];
        var local = name == "localhost" || name.StartsWith("127.") || name.EndsWith(".test");
        return new Uri($"{(local ? "http" : "https")}://{Host}/api/app/{path}");
    }

    public Task<JsonObject> Get(string path, IDictionary<string, string>? query = null)
    {
        var q = query == null || query.Count == 0 ? "" : "?" + string.Join("&", query.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value)));
        return Send(new HttpRequestMessage(HttpMethod.Get, Url(path) + q));
    }

    /// <summary>A file (a picture): its bytes, or null when the server has none.</summary>
    public async Task<byte[]?> GetBytes(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Url(path));
        if (Token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        request.Headers.Add("X-Kasib-Lang", L.Lang);
        try
        {
            using var r = await Http.SendAsync(request).ConfigureAwait(false);
            return r.IsSuccessStatusCode ? await r.Content.ReadAsByteArrayAsync().ConfigureAwait(false) : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or SocketException or IOException)
        {
            throw new ApiException("offline", offline: true);
        }
    }

    public Task<JsonObject> Post(string path, JsonNode body) =>
        Send(new HttpRequestMessage(HttpMethod.Post, Url(path)) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") });

    private async Task<JsonObject> Send(HttpRequestMessage request)
    {
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd("KasibDesktop/2.1");
        request.Headers.Add("X-Kasib-Lang", L.Lang);
        if (Token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        HttpResponseMessage r;
        try
        {
            r = await Http.SendAsync(request).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or SocketException or IOException)
        {
            throw new ApiException("offline", offline: true);
        }
        var text = await r.Content.ReadAsStringAsync().ConfigureAwait(false);
        JsonObject body;
        try
        {
            body = JsonNode.Parse(text) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            var code = (int)r.StatusCode;
            throw new ApiException(code == 503 ? "updating" : $"Error {code}", code, offline: code == 503 || code >= 500);
        }
        if (r.IsSuccessStatusCode) return body;
        var message = body["message"]?.ToString() ?? $"Error {(int)r.StatusCode}";
        if (body["errors"] is JsonObject errors && errors.FirstOrDefault().Value is JsonArray first && first.Count > 0) message = first[0]!.ToString();
        var status = (int)r.StatusCode;
        throw new ApiException(message, status, signedOut: body["signed_out"]?.GetValue<bool>() == true || status == 401,
            locked: body["locked"]?.GetValue<bool>() == true, twoStep: body["two_step"]?.GetValue<bool>() == true, offline: status >= 500);
    }
}
