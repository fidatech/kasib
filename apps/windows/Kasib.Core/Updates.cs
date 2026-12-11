using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Kasib;

/// <summary>A newer version of the program on kasib.af: its number, its file and the SHA-256 the file must have.</summary>
public sealed record UpdateInfo(Version Version, string Url, string? Sha256, long? Size, string? Notes);

/// <summary>
/// Updates of the Windows program: asks the server (the business it is signed in to, or kasib.af) which version
/// is the newest, fetches the installer in the background and checks it before it is run. The books stay where
/// they are, outside the folder of the program.
/// </summary>
public static class Updates
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    /// <summary>The newest version for Windows when it is newer than this one; null when this one is the newest or the server cannot be reached.</summary>
    public static async Task<UpdateInfo?> Check(string host, Version current)
    {
        JsonObject r;
        try { r = await new Api(host).Get("version").ConfigureAwait(false); }
        catch (ApiException) { return null; }
        return Newer(r, current);
    }

    /// <summary>The answer of the server read: the Windows entry, when its version is newer than this one.</summary>
    public static UpdateInfo? Newer(JsonObject answer, Version current)
    {
        if (answer["windows"] is not JsonObject w || !Version.TryParse(w["version"]?.ToString(), out var v) || w["url"]?.ToString() is not { Length: > 0 } url) return null;
        if (Normal(v) <= Normal(current)) return null;
        if (!url.StartsWith("https://") && !url.StartsWith("http://")) return null;
        return new UpdateInfo(v, url, w["sha256"]?.ToString()?.ToLowerInvariant(), J.Long(w["size"]), w["notes"]?.ToString());
    }

    /// <summary>2.1 and 2.1.0.0 are the same version.</summary>
    public static Version Normal(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    /// <summary>
    /// The installer into the temporary folder, kept only when its SHA-256 is the one the server named.
    /// A file already fetched for the same version is used again. Progress goes from 0 to 1.
    /// </summary>
    public static async Task<string> Download(UpdateInfo u, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        var dir = Path.Combine(Path.GetTempPath(), "KasibUpdate");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"kasib-setup-{u.Version}.exe");
        if (File.Exists(file) && Matches(file, u.Sha256)) { progress?.Report(1); return file; }
        var part = file + ".part";
        using (var r = await Http.GetAsync(u.Url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false))
        {
            r.EnsureSuccessStatusCode();
            var total = r.Content.Headers.ContentLength ?? u.Size ?? 0;
            await using var input = await r.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            await using var output = File.Create(part);
            var buffer = new byte[81920];
            long done = 0;
            int n;
            while ((n = await input.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, n), cancel).ConfigureAwait(false);
                done += n;
                if (total > 0) progress?.Report(Math.Min(1, done / (double)total));
            }
        }
        if (!Matches(part, u.Sha256))
        {
            File.Delete(part);
            throw new InvalidOperationException(L.T("update_damaged"));
        }
        if (File.Exists(file)) File.Delete(file);
        File.Move(part, file);
        progress?.Report(1);
        return file;
    }

    /// <summary>Does the file have this SHA-256? Without one from the server, nothing can be checked and the file is refused.</summary>
    public static bool Matches(string file, string? sha256)
    {
        if (string.IsNullOrEmpty(sha256)) return false;
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }
}
