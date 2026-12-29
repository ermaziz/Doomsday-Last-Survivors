#!/usr/bin/env bash
set -euo pipefail

CONFIGURATION="${1:-Release}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUTPUT_ROOT="${2:-$ROOT/artifacts}"

PROJECT="$ROOT/src/FesticalDoomsday.Client/FesticalDoomsday.Client.csproj"
CLI_PROJECT="$ROOT/tools/FesticalDoomsday.Cli/FesticalDoomsday.Cli.csproj"
WPF_PROJECT="$ROOT/src/FesticalDoomsday.Client.Wpf/FesticalDoomsday.Client.Wpf.csproj"
SERVER_PROJECT="$ROOT/src/FesticalDoomsday.Server/FesticalDoomsday.Server.csproj"
CORE_PROJECT="$ROOT/src/FesticalDoomsday.Client.Core/FesticalDoomsday.Client.Core.csproj"
SERVER_SETTING_TEMPLATE="$ROOT/src/FesticalDoomsday.Server/setting.template.json"
APP_DATA="$ROOT/src/FesticalDoomsday.Client.Core/App Data"
SOLUTION="$ROOT/FesticalDoomsdayClient.sln"

SEVENZIP="$(command -v 7z || command -v 7zz || command -v 7zr || true)"
if [[ -z "$SEVENZIP" ]]; then
    echo "7-Zip (7z/7zz/7zr) not found; install 7-zip or p7zip." >&2
    exit 1
fi

if [[ -e "$OUTPUT_ROOT" ]]; then
    rm -rf "$OUTPUT_ROOT"
fi
mkdir -p "$OUTPUT_ROOT"

copy_app_data() {
    local out="$1"
    [[ -d "$APP_DATA" ]] || { echo "App Data folder not found at $APP_DATA" >&2; exit 1; }
    mkdir -p "$out/App Data"
    cp -R "$APP_DATA/." "$out/App Data/"
    echo "    + App Data/Il2CppDumper bundled next to the executable"
}

assert_published_binary() {
    local out="$1" binary="$2"
    [[ -f "$out/$binary" ]] || { echo "publish produced no executable: $out/$binary" >&2; exit 1; }
    [[ -f "$out/App Data/Il2CppDumper/Il2CppDumper.exe" ]] || {
        echo "publish produced no bundled Il2CppDumper: $out/App Data/Il2CppDumper/Il2CppDumper.exe" >&2
        exit 1
    }
}

assert_server_published() {
    local out="$1" binary="$2"
    assert_published_binary "$out" "$binary"
    [[ -f "$out/setting.json" ]] || { echo "server publish produced no default setting.json: $out/setting.json" >&2; exit 1; }
}

create_7z() {
    local workdir="$1" archive="$2"
    shift 2
    rm -f "$archive"
    (cd "$workdir" && "$SEVENZIP" a "$archive" "$@")
}

echo "==> Build solution"
dotnet build "$SOLUTION" --configuration "$CONFIGURATION" --nologo

for entry in "win-x64:windows-x64" "linux-x64:linux-x64" "linux-arm64:linux-arm64" "osx-arm64:macos-arm64" "osx-x64:macos-x64"; do
    IFS=: read -r rid folder <<< "$entry"
    exe_suffix=""
    if [[ "$rid" == win-* ]]; then
        exe_suffix=".exe"
    fi

    out="$OUTPUT_ROOT/$folder"
    echo "==> $rid"
    dotnet publish "$PROJECT" \
        --configuration "$CONFIGURATION" \
        --runtime "$rid" \
        --self-contained true \
        -p:PublishSingleFile=true \
        -p:IncludeNativeLibrariesForSelfExtract=true \
        -p:DebugType=none \
        -p:PublishTrimmed=false \
        --nologo \
        --output "$out"
    copy_app_data "$out"
    assert_published_binary "$out" "FesticalDoomsdayClient$exe_suffix"

    cli_out="$OUTPUT_ROOT/$folder-cli"
    dotnet publish "$CLI_PROJECT" \
        --configuration "$CONFIGURATION" \
        --runtime "$rid" \
        --self-contained true \
        -p:PublishSingleFile=true \
        -p:IncludeNativeLibrariesForSelfExtract=true \
        -p:DebugType=none \
        -p:PublishTrimmed=false \
        --nologo \
        --output "$cli_out"
    copy_app_data "$cli_out"
    assert_published_binary "$cli_out" "FesticalDoomsdayClient.Cli$exe_suffix"

    server_out="$OUTPUT_ROOT/$folder-server"
    dotnet publish "$SERVER_PROJECT" \
        --configuration "$CONFIGURATION" \
        --runtime "$rid" \
        --self-contained true \
        -p:PublishSingleFile=true \
        -p:IncludeNativeLibrariesForSelfExtract=true \
        -p:DebugType=none \
        -p:PublishTrimmed=false \
        --nologo \
        --output "$server_out"
    copy_app_data "$server_out"
    server_setting="$server_out/setting.json"
    if [[ ! -f "$server_setting" ]]; then
        cp "$SERVER_SETTING_TEMPLATE" "$server_setting"
    fi
    assert_server_published "$server_out" "FesticalDoomsday.Server$exe_suffix"

    create_7z "$out" "$OUTPUT_ROOT/FesticalDoomsdayClient-$folder.7z" "FesticalDoomsdayClient$exe_suffix" "App Data"
    create_7z "$cli_out" "$OUTPUT_ROOT/FesticalDoomsdayClient.Cli-$folder.7z" "FesticalDoomsdayClient.Cli$exe_suffix" "App Data"
    create_7z "$server_out" "$OUTPUT_ROOT/FesticalDoomsdayServer-$folder.7z" "FesticalDoomsday.Server$exe_suffix" "setting.json" "App Data"
done

echo "==> Windows x64 WPF"
wpf_out="$OUTPUT_ROOT/windows-x64-wpf"
dotnet publish "$WPF_PROJECT" \
    --configuration "$CONFIGURATION" \
    --runtime "win-x64" \
    --self-contained true \
    -p:PublishSingleFile=true \
    -p:IncludeNativeLibrariesForSelfExtract=true \
    -p:DebugType=none \
    -p:PublishTrimmed=false \
    --nologo \
    --output "$wpf_out"
copy_app_data "$wpf_out"
assert_published_binary "$wpf_out" "FesticalDoomsdayClient.Wpf.exe"
create_7z "$wpf_out" "$OUTPUT_ROOT/FesticalDoomsdayClient.Wpf-windows-x64.7z" "FesticalDoomsdayClient.Wpf.exe" "App Data"

echo "==> Core package"
dotnet build "$CORE_PROJECT" --configuration "$CONFIGURATION" --nologo
core_pack_output="$OUTPUT_ROOT/core-nupkg"
dotnet pack "$CORE_PROJECT" --configuration "$CONFIGURATION" --no-build --nologo --output "$core_pack_output"
nupkg="$(find "$core_pack_output" -maxdepth 1 -name 'FesticalDoomsday.Client.Core.*.nupkg' | head -n 1)"
[[ -n "$nupkg" ]] || { echo "Core pack produced no .nupkg" >&2; exit 1; }
cp "$nupkg" "$OUTPUT_ROOT/FesticalDoomsday.Client.Core-net10.0.nupkg"

core_zip_dir="$OUTPUT_ROOT/core-zip"
rm -rf "$core_zip_dir"
mkdir -p "$core_zip_dir/lib/net10.0" "$core_zip_dir/example"
core_bin="$ROOT/src/FesticalDoomsday.Client.Core/bin/$CONFIGURATION/net10.0"
cp "$core_bin/FesticalDoomsday.Client.Core.dll" "$core_zip_dir/lib/net10.0/"
cp "$core_bin/FesticalDoomsday.Client.Core.xml" "$core_zip_dir/lib/net10.0/"
cp "$ROOT/packaging/core/README.md" "$ROOT/packaging/core/DEPENDENCIES.md" "$core_zip_dir/"
cp "$ROOT/packaging/core/example/CoreIntegrationExample.csproj" "$ROOT/packaging/core/example/Program.cs" "$core_zip_dir/example/"
(cd "$core_zip_dir" && zip -r -q "$OUTPUT_ROOT/FesticalDoomsday.Client.Core-net10.0.zip" .)

release_assets=(
    "FesticalDoomsdayClient-windows-x64.7z"
    "FesticalDoomsdayClient-linux-x64.7z"
    "FesticalDoomsdayClient-linux-arm64.7z"
    "FesticalDoomsdayClient-macos-arm64.7z"
    "FesticalDoomsdayClient-macos-x64.7z"
    "FesticalDoomsdayClient.Cli-windows-x64.7z"
    "FesticalDoomsdayClient.Cli-linux-x64.7z"
    "FesticalDoomsdayClient.Cli-linux-arm64.7z"
    "FesticalDoomsdayClient.Cli-macos-arm64.7z"
    "FesticalDoomsdayClient.Cli-macos-x64.7z"
    "FesticalDoomsdayServer-windows-x64.7z"
    "FesticalDoomsdayServer-linux-x64.7z"
    "FesticalDoomsdayServer-linux-arm64.7z"
    "FesticalDoomsdayServer-macos-arm64.7z"
    "FesticalDoomsdayServer-macos-x64.7z"
    "FesticalDoomsdayClient.Wpf-windows-x64.7z"
    "FesticalDoomsday.Client.Core-net10.0.zip"
    "FesticalDoomsday.Client.Core-net10.0.nupkg"
)
for asset in "${release_assets[@]}"; do
    [[ -f "$OUTPUT_ROOT/$asset" ]] || { echo "Missing release asset: $asset" >&2; exit 1; }
done

echo ""
echo "Published to $OUTPUT_ROOT"
ls -lh "$OUTPUT_ROOT"/*.7z "$OUTPUT_ROOT"/*.zip "$OUTPUT_ROOT"/*.nupkg
