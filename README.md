# Seerr Quota for Jellyfin

Shows each person how many [Seerr](https://github.com/seerr-team/seerr) requests they have left, and when the next one comes back, on their Jellyfin profile page.

- A "Requests left" card with movies and shows listed separately, for example "3 of 5 left", or "No limit" when Seerr sets none.
- Seerr counts requests over a rolling number of days, so requests come back one at a time. The card shows when the next one comes back.
- People are matched to Seerr by their Jellyfin account. Each person sees only their own numbers, and the Seerr API key never leaves the server.
- Nothing is shown for someone without a Seerr account, or when Seerr can't be reached.

Targets **Jellyfin 12** (.NET 10).

## Install

1. In Jellyfin: Dashboard → Plugins → Repositories → add `https://raw.githubusercontent.com/kylerobi/jellyfin-plugin-repo/main/manifest.json` under the name `KyleRobi` (beta builds: the `manifest-beta.json` catalog, name `KyleRobi Beta`).
2. Install **Seerr Quota** from the Catalog and restart Jellyfin.
3. Dashboard → Seerr Quota: enter Seerr's address and API key, press **Test connection**, then **Save**.
4. Reload Jellyfin's web page. People now see the card on their profile page (user menu → profile).

## Build

`./build.sh` (needs Docker) or `dotnet publish Jellyfin.Plugin.SeerrQuota/Jellyfin.Plugin.SeerrQuota.csproj -c Release -o dist`.
