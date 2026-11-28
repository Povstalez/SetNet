#!/usr/bin/env bash
set -euo pipefail

artifacts="$(cd "${1:?usage: verify-nuget.sh <artifact directory>}" && pwd)"
smoke="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
feed="$scratch/feed"
mkdir "$feed" "$scratch/consumer"
cp "$smoke"/{SetNet.PackageSmoke.csproj,Program.cs} "$scratch/consumer/"
project="$scratch/consumer/SetNet.PackageSmoke.csproj"

# A release skips any version already on NuGet. Test that actual binary instead
# of the freshly packed artifact, which could mask an omitted version bump.
stage_package() {
    local id="$1" packages version filename lower_id status
    shopt -s nullglob
    packages=("$artifacts/$id."[0-9]*.nupkg)
    if (( ${#packages[@]} != 1 )); then
        echo "Expected exactly one packed artifact for $id" >&2
        return 1
    fi
    filename="$(basename "${packages[0]}")"
    version="${filename#"$id."}"
    version="${version%.nupkg}"
    lower_id="${id,,}"
    status="$(curl --silent --show-error --retry 3 --max-time 60 --output "$feed/$filename" --write-out '%{http_code}' \
        "${NUGET_FLAT_CONTAINER:-https://api.nuget.org/v3-flatcontainer}/$lower_id/$version/$lower_id.$version.nupkg")"
    case "$status" in
        200) echo "Testing published $id $version" >&2 ;;
        404) cp "${packages[0]}" "$feed/$filename"; echo "Testing freshly packed $id $version" >&2 ;;
        *) echo "NuGet returned HTTP $status for $id $version" >&2; return 1 ;;
    esac
    printf '%s\n' "$version"
}

core="$(stage_package SetNet)"
in_memory="$(stage_package SetNet.InMemory)"
web_sockets="$(stage_package SetNet.WebSockets)"

# Exact package versions; isolated cache and local-only restore.
dotnet build "$project" --configuration Release --source "$feed" -p:RestorePackagesPath="$scratch/packages" \
    -p:CoreVersion="$core" -p:InMemoryVersion="$in_memory" -p:WebSocketsVersion="$web_sockets"
dotnet "$scratch/consumer/bin/Release/net8.0/SetNet.PackageSmoke.dll"
