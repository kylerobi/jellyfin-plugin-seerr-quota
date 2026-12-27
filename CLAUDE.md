# Working on this repository

Jellyfin plugin (C#, `Jellyfin.Plugin.SeerrQuota/`) that shows each person their Seerr request limits (how many movie and show requests are left, when the next one comes back) on their Jellyfin profile page. Targets **Jellyfin 12 / .NET 10 only**. See README.md.

## How it works

- `WebHooks` (an `IStartupFilter`) adds `quota.js` to `/web/` and `/web/index.html`; any failure must serve the page unchanged.
- `GET SeerrQuota/Quota` (`[Authorize]`) answers only for the signed-in user (id from the `Jellyfin-UserId` claim, never a parameter). `SeerrClient` finds their Seerr user by `jellyfinUserId`, reads `api/v1/user/{id}/quota`, and works out when the next request comes back from `api/v1/user/{id}/requests` (oldest counted request + the quota's days; declined requests, status 3, don't count).
- The Seerr key stays on the server; the settings file is mode 600. `SameHostRedirects` stops the key following a redirect to another host.
- `quota.js` adds one card (own class names) above the password form on the user's own `#/userprofile` page; it never edits Jellyfin's own elements.

## Test builds before pull requests

Kyle tests every change from the **KyleRobi Beta** catalog, not zip files: push the working branch, **don't open a PR yet**, ask Kyle, push the same commit to `beta` (the workflow publishes `beta-<version>` and adds it to `manifest-beta.json`), tell him the version, the repo link and what to test, then open the PR after he confirms. Test builds are numbered `<latest release>.<100 + commit count>` (`0.1.0.<n>` before the first release). Install the SDK with `apt-get install -y dotnet-sdk-10.0` if needed.

## Testing

Jellyfin 12.4 can run in the cloud from the `jellyfin/jellyfin` image layers (auth.docker.io and registry-1.docker.io are reachable; no Docker daemon): extract the app and web layers and run `dotnet jellyfin.dll --datadir ... --webdir ... --ffmpeg <script that prints "ffmpeg version 7.1.1-Jellyfin">`. Use a small fake Seerr (python http.server) for: a user with a limit, no limit, at the limit, no Seerr account, Seerr down. Jellyfin 12 API calls need `Authorization: MediaBrowser ... Token="..."`.

## Releases

- Versions below 1.0.0 are betas (KyleRobi Beta catalog). Releases happen after the PR is merged, from the latest `main`, with the **Publish release** button, only after asking Kyle and getting a yes each time:
  `gh api -X POST repos/kylerobi/jellyfin-plugin-seerr-quota/actions/workflows/build.yml/dispatches -f ref=main -f 'inputs[release_version]=X.Y.Z' -f 'inputs[changelog]=What changed, for people updating'`
- Don't delete or recreate a release after the workflow ran; never edit `manifest.json` by hand except to remove a broken entry or reword a changelog. A release's version can't be reused.
- After any beta or release, refresh the catalog: `gh api -X POST repos/kylerobi/jellyfin-plugin-repo/actions/workflows/update-catalog.yml/dispatches -f ref=main`, and check the version is listed.
- Changelogs are for users, in plain words (`Changelog:` lines in commit messages; `Changelog: none` to skip).
