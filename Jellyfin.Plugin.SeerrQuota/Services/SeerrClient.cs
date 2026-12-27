using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.SeerrQuota.Configuration;

namespace Jellyfin.Plugin.SeerrQuota.Services;

/// <summary>Talks to Seerr (or Jellyseerr, its older name) with its API key.</summary>
public class SeerrClient
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly ConcurrentDictionary<string, (int? Id, DateTimeOffset Until)> _userIds = new();
    private readonly ConcurrentDictionary<Guid, (Task<QuotaInfo?> Answer, DateTimeOffset Until)> _recent = new();
    private readonly object _recentLock = new();

    public SeerrClient(IHttpClientFactory httpFactory)
    {
        _httpFactory = httpFactory;
    }

    /// <summary>Checks the address and key. Returns the Seerr version or throws with a readable reason.</summary>
    public async Task<string> TestAsync(PluginConfiguration config, CancellationToken ct)
    {
        using var client = Create(config);
        using (var me = await client.GetAsync("api/v1/auth/me", ct).ConfigureAwait(false))
        {
            await EnsureOk(me, "checking the API key", ct).ConfigureAwait(false);
        }

        var status = await client.GetFromJsonAsync<JsonObject>("api/v1/settings/about", ct).ConfigureAwait(false);
        return status?["version"]?.GetValue<string>() ?? "unknown";
    }

    /// <summary>
    /// A user's request limits. One lookup per person at a time, and its answer (or failure) is reused for a few seconds, so
    /// asking over and over can't flood Seerr or the log.
    /// </summary>
    public Task<QuotaInfo?> GetQuotaAsync(PluginConfiguration config, Guid jellyfinUserId, CancellationToken ct)
    {
        Task<QuotaInfo?> answer;
        lock (_recentLock)
        {
            if (_recent.TryGetValue(jellyfinUserId, out var recent) && (!recent.Answer.IsCompleted || recent.Until > DateTimeOffset.UtcNow))
            {
                answer = recent.Answer;
            }
            else
            {
                answer = LookUpAsync(config, jellyfinUserId);
                _recent[jellyfinUserId] = (answer, DateTimeOffset.UtcNow.AddSeconds(3));
            }
        }

        return answer.WaitAsync(ct);
    }

    private async Task<QuotaInfo?> LookUpAsync(PluginConfiguration config, Guid jellyfinUserId)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        return await ReadQuotaAsync(config, jellyfinUserId, limit.Token).ConfigureAwait(false);
    }

    /// <summary>
    /// A user's request limits from Seerr. Each kind is null when there is no limit. Seerr counts movie requests, and for TV
    /// every requested season, over a rolling number of days, so there is no single reset date: Returns lists when the number left goes up.
    /// Returns null when the person has no Seerr account.
    /// </summary>
    private async Task<QuotaInfo?> ReadQuotaAsync(PluginConfiguration config, Guid jellyfinUserId, CancellationToken ct)
    {
        using var client = Create(config);
        var cacheKey = $"{client.BaseAddress}|{jellyfinUserId:N}";
        if (!_userIds.TryGetValue(cacheKey, out var known) || known.Until < DateTimeOffset.UtcNow)
        {
            var id = await FindUserAsync(client, jellyfinUserId.ToString("N"), ct).ConfigureAwait(false);
            // Someone without a Seerr account is looked for again sooner, in case they get one.
            known = (id, DateTimeOffset.UtcNow.AddMinutes(id is null ? 1 : 10));
            _userIds[cacheKey] = known;
        }

        if (known.Id is not { } seerrId)
        {
            return null;
        }

        JsonObject? quota;
        using (var resp = await client.GetAsync($"api/v1/user/{seerrId}/quota", ct).ConfigureAwait(false))
        {
            if (!resp.IsSuccessStatusCode)
            {
                _userIds.TryRemove(cacheKey, out _);
            }

            // Without Seerr's own text, which would end up in the log.
            resp.EnsureSuccessStatusCode();
            quota = await resp.Content.ReadFromJsonAsync<JsonObject>(ct).ConfigureAwait(false);
        }

        var movie = ReadKind(quota?["movie"] as JsonObject);
        var tv = ReadKind(quota?["tv"] as JsonObject);
        var days = Math.Max(movie is { Used: > 0 } ? movie.Days : 0, tv is { Used: > 0 } ? tv.Days : 0);
        if (days == 0)
        {
            return new QuotaInfo(movie, tv);
        }

        try
        {
            var requests = await CountedRequestsAsync(client, seerrId, DateTimeOffset.UtcNow.AddDays(-days), ct).ConfigureAwait(false);
            movie = movie is null ? null : movie with { Returns = Returns(movie, requests.Where(r => r.Type == "movie")) };
            tv = tv is null ? null : tv with { Returns = Returns(tv, requests.Where(r => r.Type == "tv")) };
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            // The counts are still right without the date.
        }

        return new QuotaInfo(movie, tv);
    }

    private static QuotaKind? ReadKind(JsonObject? q)
    {
        var limit = Number(q?["limit"]);
        if (limit <= 0)
        {
            return null;
        }

        var used = Number(q!["used"]);
        // Days is 0 when the limit is for good rather than per number of days.
        return new QuotaKind(limit, used, Math.Max(0, limit - used), Math.Clamp(Number(q["days"]), 0, 36500), []);
    }

    private static int Number(JsonNode? node) => node is JsonValue v && v.TryGetValue<int>(out var n) ? n : 0;

    /// <summary>The requests Seerr counts since a date: not declined, and not ones an administrator let past the limit.</summary>
    private static async Task<List<Counted>> CountedRequestsAsync(HttpClient client, int seerrId, DateTimeOffset since, CancellationToken ct)
    {
        const int Take = 100;
        var found = new List<Counted>();
        for (var skip = 0; skip < 1000; skip += Take)
        {
            // Newest first.
            var page = await client.GetFromJsonAsync<JsonObject>($"api/v1/user/{seerrId}/requests?take={Take}&skip={skip}", ct).ConfigureAwait(false);
            var results = page?["results"] as JsonArray ?? new JsonArray();
            var recent = false;
            foreach (var r in results)
            {
                if (!DateTimeOffset.TryParse(r?["createdAt"]?.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
                {
                    continue;
                }

                if (at <= since)
                {
                    continue;
                }

                recent = true;

                const int Declined = 3;
                if (Number(r!["status"]) == Declined || r["ignoreQuota"]?.ToString() == "true")
                {
                    continue;
                }

                var type = r["type"]?.ToString() ?? string.Empty;
                found.Add(new Counted(type, at, type == "tv" ? (r["seasons"] as JsonArray)?.Count ?? 1 : 1));
            }

            if (!recent || results.Count < Take)
            {
                break;
            }
        }

        return found;
    }

    /// <summary>
    /// Each time the number left goes up, and by how much, as old requests leave the window (assuming no new ones).
    /// Someone over their limit gets nothing back until enough have left.
    /// </summary>
    private static List<QuotaReturn> Returns(QuotaKind kind, IEnumerable<Counted> requests)
    {
        var returns = new List<QuotaReturn>();
        if (kind.Days == 0)
        {
            return returns;
        }

        var used = kind.Used;
        var left = kind.Remaining;
        foreach (var r in requests.Where(r => r.At > DateTimeOffset.UtcNow.AddDays(-kind.Days)).OrderBy(r => r.At))
        {
            used -= r.Weight;
            var now = Math.Clamp(kind.Limit - used, 0, kind.Limit);
            if (now > left)
            {
                returns.Add(new QuotaReturn(r.At.AddDays(kind.Days), now - left));
                left = now;
            }
        }

        return returns;
    }

    private sealed record Counted(string Type, DateTimeOffset At, int Weight);

    private static async Task<int?> FindUserAsync(HttpClient client, string jfId, CancellationToken ct)
    {
        for (var skip = 0; skip < 5000; skip += 100)
        {
            var page = await client.GetFromJsonAsync<JsonObject>($"api/v1/user?take=100&skip={skip}", ct).ConfigureAwait(false);
            var results = page?["results"]?.AsArray();
            if (results is null || results.Count == 0)
            {
                return null;
            }

            foreach (var u in results)
            {
                var id = u?["jellyfinUserId"]?.GetValue<string>();
                if (id is not null && string.Equals(id.Replace("-", string.Empty, StringComparison.Ordinal), jfId, StringComparison.OrdinalIgnoreCase))
                {
                    return u!["id"]!.GetValue<int>();
                }
            }
        }

        return null;
    }

    private HttpClient Create(PluginConfiguration config)
    {
        if (string.IsNullOrWhiteSpace(config.SeerrUrl) || string.IsNullOrWhiteSpace(config.SeerrApiKey))
        {
            throw new InvalidOperationException("Enter the Seerr address and API key first.");
        }

        if (!Uri.TryCreate(config.SeerrUrl.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("The Seerr address must start with http:// or https://.");
        }

        // Checked here so that an error about the header can't put the key in the log.
        var key = config.SeerrApiKey.Trim();
        if (key.Any(c => c is <= ' ' or > '~'))
        {
            throw new InvalidOperationException("The Seerr API key has a space or a character that can't be part of a key.");
        }

        var client = _httpFactory.CreateClient(SameHostRedirects.ClientName);
        client.BaseAddress = baseUri;
        client.Timeout = TimeSpan.FromSeconds(30);
        client.MaxResponseContentBufferSize = 10 * 1024 * 1024;
        client.DefaultRequestHeaders.Add("X-Api-Key", key);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    private static async Task EnsureOk(HttpResponseMessage resp, string step, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode)
        {
            return;
        }

        var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        string? message = null;
        try
        {
            message = JsonNode.Parse(body)?["message"]?.GetValue<string>();
        }
        catch (JsonException)
        {
        }

        var reason = (int)resp.StatusCode switch
        {
            401 or 403 => "Seerr refused the API key",
            404 => "Seerr wasn't found at that address",
            _ => $"Seerr answered {(int)resp.StatusCode}"
        };
        throw new InvalidOperationException($"{reason} while {step}{(string.IsNullOrEmpty(message) ? "." : ": " + message)}");
    }
}

/// <summary>A user's Seerr limits. A kind is null when that kind has no limit.</summary>
public record QuotaInfo(QuotaKind? Movie, QuotaKind? Tv);

/// <summary>Requests allowed, used and left over a rolling number of days, and when requests come back. Days is 0 for a limit that never resets.</summary>
public record QuotaKind(
    [property: System.Text.Json.Serialization.JsonPropertyName("limit")] int Limit,
    [property: System.Text.Json.Serialization.JsonPropertyName("used")] int Used,
    [property: System.Text.Json.Serialization.JsonPropertyName("remaining")] int Remaining,
    [property: System.Text.Json.Serialization.JsonPropertyName("days")] int Days,
    [property: System.Text.Json.Serialization.JsonPropertyName("returns")] IReadOnlyList<QuotaReturn> Returns);

/// <summary>A moment when requests come back, and how many.</summary>
public record QuotaReturn(
    [property: System.Text.Json.Serialization.JsonPropertyName("at")] DateTimeOffset At,
    [property: System.Text.Json.Serialization.JsonPropertyName("count")] int Count);
