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
    private readonly SeerrClient _seerr;
    private readonly ILogger<SeerrQuotaController> _logger;

    public SeerrQuotaController(SeerrClient seerr, ILogger<SeerrQuotaController> logger)
    {
        _seerr = seerr;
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
            var q = await _seerr.GetQuotaAsync(Config, me, ct).ConfigureAwait(false);
            return Ok(q is null ? new { available = false } : (object)new { available = true, movie = q.Movie, tv = q.Tv });
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Couldn't read a user's Seerr request limits");
            return Ok(new { available = false });
        }
    }

    /// <summary>Settings page: checks the address and key typed in (not yet saved).</summary>
    [HttpPost("Test")]
    [Authorize(Policy = "RequiresElevation")]
    public async Task<IActionResult> Test([FromBody] TestBody body, CancellationToken ct)
    {
        var cfg = new PluginConfiguration { SeerrUrl = body.SeerrUrl ?? string.Empty, SeerrApiKey = body.SeerrApiKey ?? string.Empty };
        try
        {
            var version = await _seerr.TestAsync(cfg, ct).ConfigureAwait(false);
            return Ok(new { ok = true, version });
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException or JsonException)
        {
            return Ok(new { ok = false, error = ex is HttpRequestException ? "Couldn't reach Seerr at that address." : ex.Message });
        }
    }
}

public class TestBody
{
    public string? SeerrUrl { get; set; }

    public string? SeerrApiKey { get; set; }
}
