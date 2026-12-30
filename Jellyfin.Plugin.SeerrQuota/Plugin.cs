using Jellyfin.Plugin.SeerrQuota.Configuration;
using Jellyfin.Plugin.SeerrQuota.Data;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.SeerrQuota;

/// <summary>
/// Shows each person how many Seerr requests they have left and when they get more, inside Jellyfin.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public const string PluginGuid = "3c6f1d2e-8a47-4b59-9e0d-5b7a2f1c4d86";

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        PrivateFile.Restrict(ConfigurationFilePath);
    }

    public static Plugin? Instance { get; private set; }

    /// <summary>The settings hold the Seerr key, so keep the file private however it was created.</summary>
    public override void SaveConfiguration(PluginConfiguration config)
    {
        base.SaveConfiguration(config);
        PrivateFile.Restrict(ConfigurationFilePath);
    }

    public override string Name => "Seerr Quota";

    public override string Description => "Shows each person how many Seerr requests they have left and when they get more: on their profile page and Search, and in Jellyfin Enhanced, KefinTweaks and Network Pages.";

    public override Guid Id => Guid.Parse(PluginGuid);

    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = Name,
                DisplayName = "Seerr Quota",
                EmbeddedResourcePath = $"{GetType().Namespace}.Web.configPage.html",
                EnableInMainMenu = true,
                MenuIcon = "pie_chart"
            }
        };
    }
}
