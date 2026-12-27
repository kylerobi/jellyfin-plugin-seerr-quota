# Seerr Quota for Jellyfin

Shows each person how many [Seerr](https://github.com/seerr-team/seerr) requests they have left, and when the next one comes back, on their Jellyfin profile page.

- A "Requests left" card with movies and shows listed separately, for example "3 of 5 left", or "No limit" when Seerr sets none.
- Seerr counts requests over a rolling number of days, so requests come back one at a time. The card shows when the next one comes back.
- People are matched to Seerr by their Jellyfin account. Each person sees only their own numbers, and the Seerr API key never leaves the server.
- Nothing is shown for someone without a Seerr account, or when Seerr can't be reached.

![The Requests left card on a profile page](docs/screenshots/profile-requests-left.png)

Targets **Jellyfin 12** (.NET 10).

With no limit set in Seerr, the card says so:

![Profile page for someone with no limit](docs/screenshots/profile-no-limit.png)

## Settings

![Seerr Quota settings page](docs/screenshots/settings.png)

## Install

1. In Jellyfin: Dashboard → Plugins → Repositories → add `https://raw.githubusercontent.com/kylerobi/jellyfin-plugin-repo/main/manifest.json` under the name `KyleRobi` (beta builds: the `manifest-beta.json` catalog, name `KyleRobi Beta`).
2. Install **Seerr Quota** from the Catalog and restart Jellyfin.
3. Dashboard → Seerr Quota: under **Seerr details from**, pick a plugin that already has Seerr's address and API key (Account Requests, Password Reset, Email Hub or Jellyfin Enhanced, whichever you've set up), or choose **Type them below** and enter them. Press **Test connection**, then **Save**.
4. Reload Jellyfin's web page. People now see the card on their profile page (user menu → profile).

## Security

- When the details come from another plugin, only the server reads them: the settings page just stores which plugin to use, and the list of plugins (names and addresses, never keys) is for administrators only.
- Seerr's API key stays on the Jellyfin server (the settings file is readable only by the account Jellyfin runs as) and is never sent to a browser.
- The card is filled in by `SeerrQuota/Quota`, which answers only for the signed-in person and takes no user id. Nobody can ask for another person's numbers. Signed-out visitors get a 401.
- If Seerr's address redirects to another host, the key isn't sent on.
- The plugin only reads from Seerr (quota, requests and the user list); it never changes anything there.

## Compatibility

Needs Jellyfin 12 and a Seerr (or Jellyseerr) server that Jellyfin can reach. Tested with Jellyfin 12.4.0 and a stand-in Seerr API covering: a user with a limit, with no limit, at the limit, without a Seerr account, and Seerr being down. Also tested: taking the address and key from Account Requests. The other plugins' setting names were read from their source code but not run. The **Test connection** button has not yet been tried against a real Seerr.

## Build

`./build.sh` (needs Docker) or `dotnet publish Jellyfin.Plugin.SeerrQuota/Jellyfin.Plugin.SeerrQuota.csproj -c Release -o dist`.
