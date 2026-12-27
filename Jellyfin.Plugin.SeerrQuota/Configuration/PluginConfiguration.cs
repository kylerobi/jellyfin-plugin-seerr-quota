using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SeerrQuota.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>When off, nothing is added to the profile page.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Id of another plugin to take Seerr's address and key from (empty = use the ones typed here).</summary>
    public string SeerrSourcePluginId { get; set; } = string.Empty;

    /// <summary>Address Seerr answers on, reachable from the Jellyfin server (e.g. http://seerr:5055).</summary>
    public string SeerrUrl { get; set; } = string.Empty;

    /// <summary>Seerr's API key (Seerr → Settings → General). Stays on the server.</summary>
    public string SeerrApiKey { get; set; } = string.Empty;
}
