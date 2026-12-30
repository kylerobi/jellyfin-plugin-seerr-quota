# Working on this repository

Jellyfin plugin (C#, `Jellyfin.Plugin.SeerrQuota/`) that shows each person their Seerr request limits (how many movie and TV season requests are left, and when more come back) on their profile page, on Search, and in Jellyfin Enhanced, KefinTweaks and Network Pages. Targets **Jellyfin 12 / .NET 10 only**. See README.md.

## How it works

- `WebHooks` (an `IStartupFilter`) adds `quota.js` to `/web/` and `/web/index.html`; any failure must serve the page unchanged.
- `GET SeerrQuota/Quota` (`[Authorize]`) answers only for the signed-in user (id from the `Jellyfin-UserId` claim, never a parameter). `SeerrClient` finds their Seerr user by `jellyfinUserId`, reads `api/v1/user/{id}/quota`, and works out every time requests come back (`Returns`) from `api/v1/user/{id}/requests` (request date + the quota's days). As in Seerr: TV counts **seasons**, declined (status 3) and `ignoreQuota` requests don't count, days 0 is a limit that never resets, and someone over the limit gets nothing back until enough have left.
- `SeerrSource` can take the address and key from another plugin's settings by reflection (Account Requests, Password Reset, Email Hub, Jellyfin Enhanced); their setting names must match.
- The Seerr key stays on the server; the settings file is mode 600. `SameHostRedirects` stops the key following a redirect to another host or port. `GetQuotaAsync` runs one lookup per person at a time and reuses the answer for 3 seconds; failures log at most one line a minute, without Seerr's own text.
- `quota.js` adds one card (own class names) above the password form on the user's own `#/userprofile` page; it never edits Jellyfin's own elements. `PLACES` lists where the one-line version goes (Search, Jellyfin Enhanced's Recommendations and Requests, KefinTweaks' Discover, a network's page of Network Pages, found by its `#np .np-cats`) and `renderCalendars` marks days on Jellyfin Enhanced's Calendar, reading the shown range from `JellyfinEnhanced.internals.calendarPage`. Both draw straight from a MutationObserver, so they must change nothing when nothing differs, or the page loops.

## Test builds before pull requests

The maintainer tests every change from the **KyleRobi Beta** catalog, not zip files: push the working branch, **don't open a PR yet**, ask the maintainer, push the same commit to `beta` (the workflow publishes `beta-<version>` and adds it to `manifest-beta.json`), tell him the version, the repo link and what to test, then open the PR after he confirms. Test builds are numbered `<latest release>.<100 + commit count>` (`0.1.0.<n>` before the first release). Install the SDK with `apt-get install -y dotnet-sdk-10.0` if needed.

## Testing

Jellyfin 12.4 can run in the cloud from the `jellyfin/jellyfin` image layers (auth.docker.io and registry-1.docker.io are reachable; no Docker daemon): extract the app and web layers and run `dotnet jellyfin.dll --datadir ... --webdir ... --ffmpeg <script that prints "ffmpeg version 7.1.1-Jellyfin">`. Use a small fake Seerr (python http.server) for: a user with a limit, no limit, at the limit, no Seerr account, Seerr down. A real Seerr (its image layers run the same way) catches what a fake doesn't: request order, seasons, over-limit. Test every place with the real Jellyfin Enhanced and KefinTweaks, stubbing their TMDB-backed answers with made-up titles. Jellyfin 12 API calls need `Authorization: MediaBrowser ... Token="..."`.

## Releases

- Versions below 1.0.0 are betas (KyleRobi Beta catalog). Releases happen after the PR is merged, from the latest `main`, with the **Publish release** button, only after asking the maintainer and getting a yes each time:
  `gh api -X POST repos/kylerobi/jellyfin-plugin-seerr-quota/actions/workflows/build.yml/dispatches -f ref=main -f 'inputs[release_version]=X.Y.Z' -f 'inputs[changelog]=What changed, for people updating'`
- Don't delete or recreate a release after the workflow ran; never edit `manifest.json` by hand except to remove a broken entry or reword a changelog. A release's version can't be reused.
- After any beta or release, refresh the catalog: `gh api -X POST repos/kylerobi/jellyfin-plugin-repo/actions/workflows/update-catalog.yml/dispatches -f ref=main`, and check the version is listed.
- Changelogs are for users, in plain words (`Changelog:` lines in commit messages; `Changelog: none` to skip).

## Tabs and Menus notice

The settings page starts with a notice that asks for the Tabs and Menus plugin (`needsTabsAndMenus`). Every plugin of the catalog has the same block; its source is `docs/needs-tabs-and-menus.html` in jellyfin-plugin-tabs-and-menus. Change it there first, then copy it.
