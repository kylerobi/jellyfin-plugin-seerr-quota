# Seerr Quota for Jellyfin

Shows each person how many [Seerr](https://github.com/seerr-team/seerr) requests they have left, and when they get more, inside Jellyfin.

- Movies and TV seasons are listed separately, for example "3 of 5 left", or "No limit" when Seerr sets none. Seerr counts TV by season, so requesting three seasons of a show uses three.
- Seerr counts requests over a rolling number of days, so they come back one at a time rather than all on one date. The plugin works out when each one comes back.
- People are matched to Seerr by their Jellyfin account, and each person sees only their own numbers.
- Nothing is shown for someone without a Seerr account, or when Seerr can't be reached.

Targets **Jellyfin 12** (.NET 10).

## Where it shows

| Place | What is shown | Needs |
| --- | --- | --- |
| Profile page | A card with both limits, how they work and when the next request comes back | Nothing extra |
| Search page | One line under the search box: what's left and when the next one comes back | Nothing extra |
| Seerr Recommendations (own page or Home tab) | One line under the title: what's left and when the next one comes back | Jellyfin Enhanced |
| Requests (own page or Home tab) | One line under the title: what's left and when the next one comes back | Jellyfin Enhanced |
| Calendar (own page or Home tab) | Both limits on top, plus the days requests come back and how many | Jellyfin Enhanced |
| Discover on the home page | One line above the rows: what's left and when the next one comes back | KefinTweaks |
| A network's page, and its section and category pages | One line under the sections and categories: what's left and when the next one comes back | Network Pages |

Places that belong to a plugin you don't have are simply left out.

### Profile page

![The Requests left card on a profile page](docs/screenshots/profile-requests-left.png)

With no limit set in Seerr, the card says so:

![Profile page for someone with no limit](docs/screenshots/profile-no-limit.png)

### Search

![Requests left under the search box](docs/screenshots/search.png)

### Jellyfin Enhanced: Seerr Recommendations

![Requests left on Seerr Recommendations](docs/screenshots/recommendations.png)

### Jellyfin Enhanced: Requests

![Requests left on the Requests tab](docs/screenshots/requests.png)

### Jellyfin Enhanced: Calendar

The numbers left are at the top of every view. In the month and week views, each day that brings requests back is marked:

![Calendar month with the days requests come back](docs/screenshots/calendar.png)

The agenda and day views, and a month or week without any releases, list those days at the top too:

![Calendar agenda with the days requests come back listed on top](docs/screenshots/calendar-agenda.png)

### KefinTweaks: Discover

![Requests left on KefinTweaks' Discover](docs/screenshots/kefintweaks-discover.png)

### Network Pages

![Requests left on a network's page](docs/screenshots/network-pages.png)

The screenshots use made-up titles and accounts.

## Works with

Only Seerr is required. Everything else is optional.

| Plugin or app | Required? | Used for |
| --- | --- | --- |
| [Seerr](https://github.com/seerr-team/seerr) (or Jellyseerr) | **Required** | The request limits and the requests themselves |
| [Jellyfin Enhanced](https://github.com/n00bcodr/Jellyfin-Enhanced) | Optional | Shows the numbers on its Recommendations, Requests and Calendar; can also supply Seerr's address and API key |
| [KefinTweaks](https://github.com/ranaldsgift/KefinTweaks), also through [KefinTweaks Local](https://github.com/kylerobi/jellyfin-plugin-kefintweaks-local) | Optional | Shows the numbers on its Discover |
| [Network Pages](https://github.com/kylerobi/jellyfin-plugin-network-pages) | Optional | Shows the numbers on each network's page |
| [Account Requests](https://github.com/kylerobi/jellyfin-plugin-account-requests) | Optional | Can supply Seerr's address and API key |
| [Password Reset](https://github.com/kylerobi/jellyfin-plugin-password-reset) | Optional | Can supply Seerr's address and API key |
| [Email Hub](https://github.com/kylerobi/jellyfin-plugin-email-hub) | Optional | Can supply Seerr's address and API key |

## Settings

![Seerr Quota settings page](docs/screenshots/settings.png)

## Install

1. In Jellyfin: Dashboard → Plugins → Repositories → add `https://raw.githubusercontent.com/kylerobi/jellyfin-plugin-repo/main/manifest.json` under the name `KyleRobi` (beta builds: the `manifest-beta.json` catalog, name `KyleRobi Beta`).
2. Install **Seerr Quota** from the Catalog and restart Jellyfin.
3. Dashboard → Seerr Quota: under **Seerr details from**, pick a plugin that already has Seerr's address and API key (Account Requests, Password Reset, Email Hub or Jellyfin Enhanced, whichever you've set up), or choose **Type them below** and enter them. Press **Test connection**, then **Save**.
4. Reload Jellyfin's web page. People now see their numbers on their profile page (user menu → profile), on Search, and in the other places listed above.

**Tabs and Menus:** Seerr Quota is meant to run together with [Tabs and Menus](https://github.com/kylerobi/jellyfin-plugin-tabs-and-menus). If that plugin is missing, the settings page offers to install it; if you still have Custom Tabs, it offers to replace it and keeps your tabs and settings. Seerr Quota works without it too.

## Security

- When the details come from another plugin, only the server reads them: the settings page just stores which plugin to use, and the list of plugins (names and addresses, never keys) is for administrators only.
- Seerr's API key stays on the Jellyfin server (the settings file is readable only by the account Jellyfin runs as) and is never sent to the people using Jellyfin. If you type the key in yourself, an administrator's settings page can show it.
- The numbers come from `SeerrQuota/Quota`, which answers only for the signed-in person and takes no user id. Nobody can ask for another person's numbers. Signed-out visitors get a 401.
- If Seerr's address redirects to another host or port, the key isn't sent on.
- Each person's answer is reused for a few seconds, so repeated requests can't flood Seerr or the log. The key and Seerr's error texts are never written to the log.
- Seerr has only one kind of API key, and it gives full control of Seerr. Use an `https://` address if Jellyfin reaches Seerr over a network you don't trust.
- The plugin only reads from Seerr (quota, requests and the user list); it never changes anything there.

## Compatibility

Needs Jellyfin 12 and a Seerr (or Jellyseerr) server that Jellyfin can reach.

Tested with:

- Jellyfin 12.4.0 at desktop and phone widths.
- Seerr 3.5.2, including **Test connection**: people with a limit, over their limit, with a limit that never resets, with no limit, and without a Seerr account.
- Jellyfin Enhanced 12.20.0.0: all three places, as pages and as Home tabs, with sample titles, and as the source of the Seerr details.
- KefinTweaks (main branch, December 2026): Discover, Search and the profile page.
- Network Pages 1.0.0: network, section and category pages, in both Jellyfin layouts and at phone width.
- Account Requests as the source of the Seerr details.

Password Reset and Email Hub as the source were checked against their source code, not run. Jellyseerr was not tested.

## Build

`./build.sh` (needs Docker) or `dotnet publish Jellyfin.Plugin.SeerrQuota/Jellyfin.Plugin.SeerrQuota.csproj -c Release -o dist`.
