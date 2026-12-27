using Jellyfin.Plugin.SeerrQuota.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SeerrQuota;

public class ServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddTransient<SameHostRedirects>();
        serviceCollection.AddHttpClient(SameHostRedirects.ClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddHttpMessageHandler<SameHostRedirects>();
        serviceCollection.AddSingleton<SeerrClient>();
        serviceCollection.AddSingleton<SeerrSource>();
        serviceCollection.AddSingleton<WebHooks>();
        serviceCollection.AddTransient<IStartupFilter, WebHooksStartupFilter>();
    }
}
