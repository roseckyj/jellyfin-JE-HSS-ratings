#!/usr/bin/env bash
set -Eeuo pipefail
trap 'status=$?; printf "::error::Test command failed (exit %s): %s\n" "$status" "$BASH_COMMAND"; if docker container inspect "$CONTAINER" >/dev/null 2>&1; then docker logs --tail 300 "$CONTAINER" 2>&1 | grep -E -A 12 -B 2 "RecentlyRated|Recently Rated|HomeScreenSections" | sed "s/^/::error::Docker log: /" >&2 || true; fi; exit "$status"' ERR

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$ROOT"
CONTAINER="jellyfin-recently-rated-test"
export JELLYFIN_URL="${JELLYFIN_URL:-http://localhost:18096}"

for required_command in docker curl md5sum unzip ffmpeg python3 node npm dotnet; do
    if ! command -v "$required_command" >/dev/null 2>&1; then
        printf '::error::Required test command is not installed: %s\n' "$required_command"
        exit 127
    fi
done

mkdir -p .docker/downloads artifacts/plugin
VERSION="$(dotnet msbuild src/Jellyfin.Plugin.RecentlyRated/Jellyfin.Plugin.RecentlyRated.csproj -getProperty:Version)"
ARCHIVE="$ROOT/artifacts/Jellyfin.Plugin.RecentlyRated_${VERSION}.0.zip"

download() {
    local name="$1" url="$2" checksum="$3"
    local directory=".docker/downloads/$name"
    mkdir -p "$directory"
    if [[ ! -f "$directory/plugin.zip" ]]; then
        curl --fail --location --silent --show-error "$url" --output "$directory/plugin.zip"
    fi
    printf '%s  %s\n' "$checksum" "$directory/plugin.zip" | md5sum --check
}

download file-transformation \
    https://github.com/IAmParadox27/jellyfin-plugin-file-transformation/releases/download/3.0.3.0/Release-12.4.0.zip \
    6FB4DDC8DC5324EA4E587F8549618748
download plugin-pages \
    https://github.com/IAmParadox27/jellyfin-plugin-pages/releases/download/3.0.3.0/Release-12.4.0.zip \
    0FB47025B73AED70E47AC4099ABC6887
download home-screen-sections \
    https://github.com/IAmParadox27/jellyfin-plugin-home-sections/releases/download/3.0.4.0/Release-12.4.0.zip \
    6D99DAA1A198BC8996B20BDB6792CEB0
download jellyfin-enhanced \
    https://github.com/n00bcodr/Jellyfin-Enhanced/releases/download/12.20.0.0/Jellyfin.Plugin.JellyfinEnhanced_12.0.0.zip \
    7A1048A66B6D2CB6EF9B7F1A95EB34F0

dotnet test Jellyfin.Plugin.RecentlyRated.slnx --configuration Release
dotnet publish src/Jellyfin.Plugin.RecentlyRated/Jellyfin.Plugin.RecentlyRated.csproj \
    --configuration Release --output artifacts/plugin

if docker container inspect "$CONTAINER" >/dev/null 2>&1; then
    docker stop "$CONTAINER" >/dev/null
    docker rm "$CONTAINER" >/dev/null
fi
rm -rf .docker/config .docker/cache
mkdir -p \
    .docker/config/plugins/FileTransformation \
    .docker/config/plugins/PluginPages \
    .docker/config/plugins/HomeScreenSections \
    .docker/config/plugins/JellyfinEnhanced \
    .docker/config/plugins/RecentlyRated \
    .docker/cache \
    .docker/media/Movies \
    ".docker/media/TV/Test Show/Season 1"
unzip -q .docker/downloads/file-transformation/plugin.zip -d .docker/config/plugins/FileTransformation
unzip -q .docker/downloads/plugin-pages/plugin.zip -d .docker/config/plugins/PluginPages
unzip -q .docker/downloads/home-screen-sections/plugin.zip -d .docker/config/plugins/HomeScreenSections
unzip -q .docker/downloads/jellyfin-enhanced/plugin.zip -d .docker/config/plugins/JellyfinEnhanced
cp artifacts/plugin/Jellyfin.Plugin.RecentlyRated.dll .docker/config/plugins/RecentlyRated/

make_video() {
    local color="$1" output="$2"
    if [[ ! -f "$output" ]]; then
        ffmpeg -hide_banner -loglevel error -f lavfi -i "color=c=$color:s=64x64:d=1" \
            -c:v libx264 -pix_fmt yuv420p -y "$output"
    fi
}
make_video blue .docker/media/Movies/The.Matrix.1999.mp4
make_video green .docker/media/Movies/Fight.Club.1999.mp4
make_video red ".docker/media/TV/Test Show/Season 1/Test.Show.S01E01.mp4"
make_video yellow ".docker/media/TV/Test Show/Season 1/Test.Show.S01E02.mp4"

write_nfo() {
    local target="$1"
    if [[ ! -f "$target" ]]; then
        cat >"$target"
    fi
}
write_nfo .docker/media/Movies/The.Matrix.1999.nfo <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<movie><title>The Matrix</title><year>1999</year><lockdata>true</lockdata><tmdbid>603</tmdbid><uniqueid type="Tmdb">603</uniqueid></movie>
XML
write_nfo .docker/media/Movies/Fight.Club.1999.nfo <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<movie><title>Fight Club</title><year>1999</year><lockdata>true</lockdata><tmdbid>550</tmdbid><uniqueid type="Tmdb">550</uniqueid></movie>
XML
write_nfo ".docker/media/TV/Test Show/tvshow.nfo" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<tvshow><title>Test Show</title><lockdata>true</lockdata><tmdbid>1399</tmdbid><uniqueid type="Tmdb">1399</uniqueid></tvshow>
XML
write_nfo ".docker/media/TV/Test Show/Season 1/season.nfo" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<season><seasonnumber>1</seasonnumber><lockdata>true</lockdata></season>
XML
write_nfo ".docker/media/TV/Test Show/Season 1/Test.Show.S01E01.nfo" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<episodedetails><title>Pilot</title><season>1</season><episode>1</episode><lockdata>true</lockdata></episodedetails>
XML
write_nfo ".docker/media/TV/Test Show/Season 1/Test.Show.S01E02.nfo" <<'XML'
<?xml version="1.0" encoding="utf-8"?>
<episodedetails><title>Second Episode</title><season>1</season><episode>2</episode><lockdata>true</lockdata></episodedetails>
XML

docker run --detach --name "$CONTAINER" --publish 18096:8096 \
    --volume "$ROOT/.docker/config:/config" \
    --volume "$ROOT/.docker/cache:/cache" \
    --volume "$ROOT/.docker/media:/media" \
    jellyfin/jellyfin:12.4
python3 -I tests/docker/integration.py

if [[ "${SKIP_BROWSER:-0}" != "1" ]]; then
    npm ci --prefix tests/browser
    export PLAYWRIGHT_BROWSERS_PATH="$ROOT/.docker/playwright-browsers"
    tests/browser/node_modules/.bin/playwright install chromium
    npm test --prefix tests/browser
fi

python3 -I -c 'import sys,zipfile; source,target=sys.argv[1:]; z=zipfile.ZipFile(target,"w",zipfile.ZIP_DEFLATED); z.write(source,"Jellyfin.Plugin.RecentlyRated.dll"); z.close()' \
    artifacts/plugin/Jellyfin.Plugin.RecentlyRated.dll \
    "$ARCHIVE"

if [[ "${CLEANUP:-0}" == "1" ]]; then
    docker stop "$CONTAINER" >/dev/null
    docker rm "$CONTAINER" >/dev/null
fi
printf '\nAll tests passed. Release archive: %s\n' "$ARCHIVE"
if [[ "${CLEANUP:-0}" != "1" ]]; then
    printf 'Test server: %s (admin / test-password; viewer / viewer-password)\n' "$JELLYFIN_URL"
fi
