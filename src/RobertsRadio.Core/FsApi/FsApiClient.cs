using System.Globalization;
using System.Net;
using System.Text;

namespace RobertsRadio.Core.FsApi;

public interface IFsApiClient
{
    Uri BaseUri { get; }
    string? SessionId { get; }
    Task<string> CreateSessionAsync(string pin, CancellationToken ct = default);
    Task<FsApiValue?> GetAsync(string node, CancellationToken ct = default);
    Task SetAsync(string node, string value, CancellationToken ct = default);
    Task SetAsync(string node, int value, CancellationToken ct = default);
    Task<FsApiListResponse> ListGetNextAsync(string node, int startIndex = -1, int maxItems = 20, CancellationToken ct = default);
}

/// <summary>
/// Minimal Frontier Silicon FSAPI HTTP client.
/// Thread-safe for session creation/usage via a semaphore; serializes requests per radio.
/// An injected HttpClient is borrowed and is never disposed here; only a client created by this
/// instance is disposed with it.
/// </summary>
public sealed class FsApiClient : IFsApiClient, IDisposable
{
  readonly HttpClient    http;
  readonly bool          ownsHttp;
  readonly SemaphoreSlim gate = new(1, 1);
  string                 pin  = string.Empty;
  string?                sessionId;

    public FsApiClient(Uri baseUri, HttpClient? httpClient = null)
    {
        if (baseUri is null) throw new ArgumentNullException(nameof(baseUri));
        BaseUri = normalizeBaseUri(baseUri);
        ownsHttp = httpClient is null;
        http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
    }

    public Uri BaseUri { get; }
    public string? SessionId => sessionId;

    public async Task<string> CreateSessionAsync(string pin1, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(pin1)) throw new ArgumentException("PIN is required.", nameof(pin1));
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            this.pin = pin1;
            sessionId = await createSessionCoreAsync(pin, ct).ConfigureAwait(false);
            return sessionId;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<FsApiValue?> GetAsync(string node, CancellationToken ct = default)
    {
        var resp = await sendWithSessionRetryAsync(
            sid => buildUri($"GET/{node}", sid, null),
            node,
            ct).ConfigureAwait(false);
        return resp.Value;
    }

    public Task SetAsync(string node, int value, CancellationToken ct = default)
        => SetAsync(node, value.ToString(CultureInfo.InvariantCulture), ct);

    public async Task SetAsync(string node, string value, CancellationToken ct = default)
    {
        var resp = await sendWithSessionRetryAsync(
            sid => buildUri($"SET/{node}", sid, new Dictionary<string, string?> { ["value"] = value }),
            node,
            ct).ConfigureAwait(false);
        resp.EnsureOk(node);
    }

    public async Task<FsApiListResponse> ListGetNextAsync(string node, int startIndex = -1, int maxItems = 20, CancellationToken ct = default)
    {
        if (maxItems <= 0) throw new ArgumentOutOfRangeException(nameof(maxItems));
        // LIST_GET_NEXT/<node>/<start>?maxItems=N&pin=..&sid=..
        var path = $"LIST_GET_NEXT/{node}/{startIndex.ToString(CultureInfo.InvariantCulture)}";
        var extra = new Dictionary<string, string?> { ["maxItems"] = maxItems.ToString(CultureInfo.InvariantCulture) };

        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await ensureSessionAsync(ct).ConfigureAwait(false);
            var xml = await getWithSessionRetryAsync(sid => buildUri(path, sid, extra), ct).ConfigureAwait(false);
            var parsed = FsApiListResponse.Parse(xml);
            if (parsed is { IsOk: false, IsEnd: false } && isSessionError(parsed.Status))
            {
                sessionId = await createSessionCoreAsync(pin, ct).ConfigureAwait(false);
                xml = await getWithSessionRetryAsync(sid => buildUri(path, sid, extra), ct).ConfigureAwait(false);
                parsed = FsApiListResponse.Parse(xml);
            }
            return parsed;
        }
        finally
        {
            gate.Release();
        }
    }

    async Task<FsApiResponse> sendWithSessionRetryAsync(Func<string, Uri> uriFactory, string node, CancellationToken ct)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await ensureSessionAsync(ct).ConfigureAwait(false);
            var response = FsApiResponse.Parse(await getWithSessionRetryAsync(uriFactory, ct).ConfigureAwait(false));
            if (!response.IsOk && isSessionError(response.Status))
            {
                sessionId = await createSessionCoreAsync(pin, ct).ConfigureAwait(false);
                response = FsApiResponse.Parse(await getWithSessionRetryAsync(uriFactory, ct).ConfigureAwait(false));
            }
            response.EnsureOk(node);
            return response;
        }
        finally
        {
            gate.Release();
        }
    }

    async Task ensureSessionAsync(CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(sessionId)) return;
        if (string.IsNullOrWhiteSpace(pin))
            throw new FsApiSessionException("No FSAPI session. Call CreateSessionAsync(pin) first.");
        sessionId = await createSessionCoreAsync(pin, ct).ConfigureAwait(false);
    }

    async Task<string> createSessionCoreAsync(string pin1, CancellationToken ct)
    {
        var uri = buildUri("CREATE_SESSION", sid: null, extra: null, pinOverride: pin1);
        var xml = await getStringAsync(uri, ct).ConfigureAwait(false);
        var response = FsApiResponse.Parse(xml);
        response.EnsureOk("CREATE_SESSION");
        // Real devices return <sessionId>...</sessionId>; some return it inside <value>.
        var sid = response.Root.Element("sessionId")?.Value.Trim();
        if (string.IsNullOrWhiteSpace(sid))
            sid = response.Value?.AsString().Trim();
        if (string.IsNullOrWhiteSpace(sid))
            throw new FsApiSessionException("CREATE_SESSION returned FS_OK but no session id.");
        return sid;
    }

    async Task<string> getWithSessionRetryAsync(Func<string, Uri> uriFactory, CancellationToken ct)
    {
        try
        {
            return await getStringAsync(uriFactory(sessionId!), ct).ConfigureAwait(false);
        }
        catch (FsApiException ex) when (ex.HttpStatus == HttpStatusCode.NotFound && !string.IsNullOrWhiteSpace(pin))
        {
            // The 93i answers HTTP 404 (not an FSAPI status) when sid is stale or unknown.
            // Recreate the session once and replay the request with the new sid.
            sessionId = await createSessionCoreAsync(pin, ct).ConfigureAwait(false);
            return await getStringAsync(uriFactory(sessionId!), ct).ConfigureAwait(false);
        }
    }

    async Task<string> getStringAsync(Uri uri, CancellationToken ct)
    {
        // The 93i occasionally returns transient HTTP 404/500 for valid nodes; retry once.
        Exception? last = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
                var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                    return body;

                last = new FsApiException($"HTTP {(int)response.StatusCode} from FSAPI: {trimForMessage(body)}", httpStatus: response.StatusCode);
                if ((int)response.StatusCode is not (404 or 500 or 503) || attempt == 1)
                    throw last;
            }
            catch (FsApiException) when (attempt == 0)
            {
                // retry transient HTTP status
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested && attempt == 0)
            {
                last = new FsApiException($"FSAPI request timed out ({uri.Host}).");
                // retry once on timeout
            }
            catch (HttpRequestException ex) when (attempt == 0)
            {
                last = new FsApiException($"Cannot reach radio at {uri.GetLeftPart(UriPartial.Authority)}: {ex.GetBaseException().Message}", inner: ex);
                // retry once on transient network failure
            }
            catch (HttpRequestException ex)
            {
                throw new FsApiException($"Cannot reach radio at {uri.GetLeftPart(UriPartial.Authority)}: {ex.GetBaseException().Message}", inner: ex);
            }

            await Task.Delay(150, ct).ConfigureAwait(false);
        }

        throw last ?? new FsApiException("FSAPI request failed.");
    }

    Uri buildUri(string path, string? sid, IDictionary<string, string?>? extra, string? pinOverride = null)
    {
        var sb = new StringBuilder();
        sb.Append(BaseUri.AbsoluteUri.TrimEnd('/'));
        sb.Append('/');
        sb.Append(path.TrimStart('/'));

        var query = new List<string>();
        var pin1 = pinOverride ?? pin;
        if (!string.IsNullOrEmpty(pin1))
            query.Add("pin=" + Uri.EscapeDataString(pin1));
        if (!string.IsNullOrEmpty(sid))
            query.Add("sid=" + Uri.EscapeDataString(sid));
        if (extra is not null)
        {
            foreach (var kv in extra)
            {
                if (kv.Value is null) continue;
                query.Add(Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value));
            }
        }

        if (query.Count > 0)
        {
            sb.Append('?');
            sb.Append(string.Join("&", query));
        }

        return new Uri(sb.ToString(), UriKind.Absolute);
    }

    static bool isSessionError(string status)
    {
        // Frontier Silicon devices vary. FS_FAIL/FS_PACKET_BAD often mean a stale session, and
        // newer firmware may use explicit SESSION/SID codes; one re-create + retry is safe.
        return status is FsApiStatus.FAIL or FsApiStatus.PACKET_BAD
               || status.Contains("SESSION", StringComparison.OrdinalIgnoreCase)
               || status.Contains("SID", StringComparison.OrdinalIgnoreCase);
    }

    static Uri normalizeBaseUri(Uri baseUri)
    {
        var text = baseUri.AbsoluteUri.TrimEnd('/');
        // Accept either http://host or http://host/fsapi
        if (!text.EndsWith("/fsapi", StringComparison.OrdinalIgnoreCase))
            text += "/fsapi";
        return new Uri(text + "/", UriKind.Absolute);
    }

    static string trimForMessage(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "<empty>";
        var t = body.Trim();
        return t.Length <= 200 ? t : t[..200] + "...";
    }

    public void Dispose()
    {
        gate.Dispose();
        if (ownsHttp) http.Dispose();
    }
}
