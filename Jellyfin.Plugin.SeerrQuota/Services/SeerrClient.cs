using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.SeerrQuota.Configuration;

namespace Jellyfin.Plugin.SeerrQuota.Services;

/// <summary>Talks to Seerr (or Jellyfin-Seerr's older name, Jellyseerr) with its API key.</summary>
public class SeerrClient
{
    private readonly IHttpClientFactory _httpFactory;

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
    /// A user's request limits from Seerr, for their own profile page. Each kind is null when there is no limit.
    /// Seerr counts requests over a rolling number of days, so "next" is when the oldest counted request
    /// leaves the window and one request comes back (null when none are used).
    /// </summary>
    public async Task<QuotaInfo?> GetQuotaAsync(PluginConfiguration config, Guid jellyfinUserId, CancellationToken ct)
    {
        using var client = Create(config);
        var seerrId = await FindUserAsync(client, jellyfinUserId.ToString("N"), ct).ConfigureAwait(false);
        if (seerrId is null)
        {
            return null;
        }

        var quota = await client.GetFromJsonAsync<JsonObject>($"api/v1/user/{seerrId}/quota", ct).ConfigureAwait(false);
        var movie = await ReadKindAsync(client, seerrId.Value, quota?["movie"] as JsonObject, "movie", ct).ConfigureAwait(false);
        var tv = await ReadKindAsync(client, seerrId.Value, quota?["tv"] as JsonObject, "tv", ct).ConfigureAwait(false);
        return new QuotaInfo(movie, tv);
    }

    private static async Task<QuotaKind?> ReadKindAsync(HttpClient client, int seerrId, JsonObject? q, string type, CancellationToken ct)
    {
        var limit = q?["limit"]?.GetValue<int>() ?? 0;
        var days = q?["days"]?.GetValue<int>() ?? 0;
        if (q is null || limit <= 0 || days <= 0)
        {
            return null;
        }

        var used = q["used"]?.GetValue<int>() ?? 0;
        var remaining = q["remaining"]?.GetValue<int>() ?? Math.Max(0, limit - used);
        DateTimeOffset? next = null;
        if (used > 0)
        {
            try
            {
                var page = await client.GetFromJsonAsync<JsonObject>($"api/v1/user/{seerrId}/requests?take=100&skip=0&sort=added", ct).ConfigureAwait(false);
                var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
                foreach (var r in page?["results"]?.AsArray() ?? new JsonArray())
                {
                    if (r?["type"]?.ToString() != type || r["status"]?.ToString() == "3")
                    {
                        continue;
                    }

                    if (DateTimeOffset.TryParse(r["createdAt"]?.ToString(), out var at) && at > cutoff)
                    {
                        var free = at.AddDays(days);
                        if (next is null || free < next)
                        {
                            next = free;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
            {
                // The counts are still right without the date.
            }
        }

        return new QuotaKind(limit, used, Math.Max(0, remaining), days, next);
    }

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

        var client = _httpFactory.CreateClient(SameHostRedirects.ClientName);
        client.BaseAddress = baseUri;
        client.Timeout = TimeSpan.FromSeconds(30);
        client.DefaultRequestHeaders.Add("X-Api-Key", config.SeerrApiKey.Trim());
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

/// <summary>Requests allowed, used and left over a rolling number of days, and when the next one comes back.</summary>
public record QuotaKind(
    [property: System.Text.Json.Serialization.JsonPropertyName("limit")] int Limit,
    [property: System.Text.Json.Serialization.JsonPropertyName("used")] int Used,
    [property: System.Text.Json.Serialization.JsonPropertyName("remaining")] int Remaining,
    [property: System.Text.Json.Serialization.JsonPropertyName("days")] int Days,
    [property: System.Text.Json.Serialization.JsonPropertyName("next")] DateTimeOffset? Next);
