# Recently Rated for Jellyfin

A Jellyfin 12 plugin that adds a **Recently Rated** row to [Home Screen Sections](https://github.com/IAmParadox27/jellyfin-plugin-home-sections), using the user-written ratings and reviews stored by [Jellyfin Enhanced](https://github.com/n00bcodr/Jellyfin-Enhanced).

Each card retains the normal Jellyfin artwork and actions, and adds:

- the reviewer's name and star rating;
- the review date;
- the written review, clamped to three lines with **Show more** / **Show less**;
- a “No written review” placeholder for rating-only entries.

## Behavior

- Supports movie, series, season, and episode reviews, including Jellyfin Enhanced keys such as `1399:s1:e2`.
- Sorts reviews by `UpdatedAt`, newest first.
- Includes reviews with a star rating; text-only reviews are not part of this row.
- Shows one card per library item, using the newest visible review when several users rated the same item.
- Applies the requesting user's library access rules and Jellyfin Enhanced's hidden/disabled-author settings. Administrators and review authors follow the same exceptions as Jellyfin Enhanced.
- Returns at most 20 items by default. `MaximumItems` in the plugin XML configuration can be set from 1 to 50.
- Never modifies Jellyfin Enhanced's review store or library metadata. The review is attached only to the response DTO.

## Requirements

- **Jellyfin 12.x** (.NET 10); tested end-to-end with Jellyfin **12.4.0**.
- **Jellyfin Enhanced 12.20.0 or newer**, with **Enable User Written Reviews** enabled.
- **Home Screen Sections 3.0.4 or newer**.
- **File Transformation 3.0.3 or newer** and **Plugin Pages 3.0.3 or newer**, as required by Home Screen Sections.

## Installation

1. Install and configure the required plugins above.
2. Copy `Jellyfin.Plugin.RecentlyRated.dll` into a new `RecentlyRated` directory under Jellyfin's plugin directory, for example:

   ```text
   /config/plugins/RecentlyRated/Jellyfin.Plugin.RecentlyRated.dll
   ```

3. Restart Jellyfin.
4. Enable Modular Home / Home Screen Sections for the user. The plugin registers and enables **Recently Rated** automatically at the end of the section list. It can be reordered or disabled in Modular Home settings.
5. Hard-refresh Jellyfin Web after installing or upgrading so the embedded card enhancement loads.

The review footer is available in Jellyfin Web and clients that load its web interface. Native clients that only consume the API still receive review data in `Overview` and namespaced `RecentlyRated*` provider fields.

## Build

Install the .NET 10 SDK, then run:

```bash
dotnet test Jellyfin.Plugin.RecentlyRated.slnx --configuration Release
dotnet publish src/Jellyfin.Plugin.RecentlyRated/Jellyfin.Plugin.RecentlyRated.csproj \
  --configuration Release --output artifacts/plugin
```

Only `Jellyfin.Plugin.RecentlyRated.dll` needs to be deployed. JavaScript and CSS are embedded resources.

## Docker integration and browser tests

The disposable test environment uses Jellyfin 12.4, real dependency releases verified against their published checksums, local movie/episode media, and reviews submitted through Jellyfin Enhanced's API.

Prerequisites: Docker, .NET 10, Python 3, curl, unzip, ffmpeg, Node.js, and npm.

```bash
chmod +x tests/docker/run.sh
./tests/docker/run.sh
```

The script runs unit tests, API integration tests, and Playwright/Chromium rendering tests. It leaves the test server at <http://localhost:18096> for inspection:

- `admin` / `test-password`
- `viewer` / `viewer-password`

Use `CLEANUP=1 ./tests/docker/run.sh` to remove the container after successful tests, or `SKIP_BROWSER=1 ./tests/docker/run.sh` for API-only testing. Generated configuration, downloads, and screenshots stay under ignored `.docker/` and `test-results/` directories.

The resulting `artifacts/Jellyfin.Plugin.RecentlyRated_<version>.0.zip` contains the deployable plugin DLL.

### Manual Docker checks

With the test server running:

```bash
python3 -I tests/docker/integration.py
npm ci --prefix tests/browser
PLAYWRIGHT_BROWSERS_PATH="$PWD/.docker/playwright-browsers" \
  tests/browser/node_modules/.bin/playwright install chromium
PLAYWRIGHT_BROWSERS_PATH="$PWD/.docker/playwright-browsers" \
  npm test --prefix tests/browser
```

`tests/docker/integration.py` expects a fresh disposable server; use `tests/docker/run.sh` for a clean, complete run.
