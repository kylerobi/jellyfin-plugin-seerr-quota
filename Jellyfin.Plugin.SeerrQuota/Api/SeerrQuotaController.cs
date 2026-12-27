using System.Reflection;
using System.Text.Json;
using Jellyfin.Plugin.SeerrQuota.Configuration;
using Jellyfin.Plugin.SeerrQuota.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SeerrQuota.Api;

[ApiController]
[Route("SeerrQuota")]
public class SeerrQuotaController : ControllerBase
{
    private static long _lastWarning = -60_001;

    private readonly SeerrClient _seerr;
    private readonly SeerrSource _source;
    private readonly ILogger<SeerrQuotaController> _logger;

    public SeerrQuotaController(SeerrClient seerr, SeerrSource source, ILogger<SeerrQuotaController> logger)
    {
        _seerr = seerr;
        _source = source;
        _logger = logger;
    }

    private static PluginConfiguration Config => Plugin.Instance!.Configuration;

    /// <summary>The script that draws the card on the profile page.</summary>
    [HttpGet("Assets/quota.js")]
    [AllowAnonymous]
    public IActionResult Script()
    {
        Response.Headers.CacheControl = "no-cache";
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("Jellyfin.Plugin.SeerrQuota.Web.quota.js") ?? throw new FileNotFoundException("quota.js");
        using var reader = new StreamReader(stream);
        return Content(reader.ReadToEnd(), "text/javascript; charset=utf-8");
    }

    /// <summary>The signed-in user's own Seerr request limits. Nobody can ask for another user's.</summary>
    [HttpGet("Quota")]
    [Authorize]
    public async Task<IActionResult> Quota(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!Config.Enabled || !Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value, out var me))
        {
            return Ok(new { available = false });
        }

        try
        {
            var q = await _seerr.GetQuotaAsync(_source.Resolve(Config), me, ct).ConfigureAwait(false);
            return Ok(q is null ? new { available = false } : (object)new { available = true, movie = q.Movie, tv = q.Tv });
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException or JsonException or FormatException or OverflowException)
        {
            // At most one line a minute, without the stack trace, so an unreachable Seerr doesn't fill the log.
            var now = Environment.TickCount64;
            var last = Interlocked.Read(ref _lastWarning);
            if (!ct.IsCancellationRequested && now - last > 60_000 && Interlocked.CompareExchange(ref _lastWarning, now, last) == last)
            {
                _logger.LogWarning("Couldn't read Seerr request limits: {Reason}", ex.Message.ReplaceLineEndings(" "));
            }

            return Ok(new { available = false });
        }
    }

    /// <summary>Settings page: other installed plugins that already hold a Seerr address and key (names and addresses only).</summary>
    [HttpGet("Sources")]
    [Authorize(Policy = "RequiresElevation")]
    public IActionResult Sources() => Ok(_source.Available());

    /// <summary>Settings page: checks the address and key typed in (not yet saved).</summary>
    [HttpPost("Test")]
    [Authorize(Policy = "RequiresElevation")]
    public async Task<IActionResult> Test([FromBody] TestBody body, CancellationToken ct)
    {
        var typed = new PluginConfiguration
        {
            SeerrUrl = body.SeerrUrl ?? string.Empty,
            SeerrApiKey = body.SeerrApiKey ?? string.Empty,
            SeerrSourcePluginId = body.SeerrSourcePluginId ?? string.Empty
        };
        var cfg = _source.Resolve(typed);
        try
        {
            var version = await _seerr.TestAsync(cfg, ct).ConfigureAwait(false);
            return Ok(new { ok = true, version });
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException or JsonException or FormatException or OverflowException)
        {
            return Ok(new { ok = false, error = ex is HttpRequestException ? "Couldn't reach Seerr at that address." : ex.Message });
        }
    }
}

public class TestBody
{
    public string? SeerrUrl { get; set; }

    public string? SeerrApiKey { get; set; }

    public string? SeerrSourcePluginId { get; set; }
}
