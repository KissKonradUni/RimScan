#!/usr/bin/env bash
# Answers the questions in DESIGN.md, section 10, in the real game. Starts RimWorld a few times, and each time it closes itself.
# Uses its own save folder, so your saves, settings and mod list are not touched. The two test mods are in the game's Mods folder
# only while this runs.
#
#   run.sh             all runs
#   run.sh quits ...   only these
set -euo pipefail
only=" $* "
here="$(dirname "$(readlink -f "$0")")"
root="$(dirname "$(dirname "$here")")"
# Set RIMWORLD_DIR once and it is remembered.
memory="$root/.dev/game-dir"
game="${RIMWORLD_DIR:-}"
if [[ -z "$game" && -f "$memory" ]]; then
    game="$(< "$memory")"
fi
if [[ ! -f "$game/Assembly-CSharp.dll" ]]; then
    echo "Cannot find RimWorld. Run this once with RIMWORLD_DIR=/path/to/RimWorld in front." >&2
    exit 2
fi
mkdir -p "$root/.dev"
echo "$game" > "$memory"
out="$here/.dev"
first="$game/Mods/rimscan_test_first" second="$game/Mods/rimscan_test_second"

if pgrep -x RimWorld > /dev/null; then
    echo "RimWorld is running. Close it first." >&2
    exit 2
fi
for folder in "$first" "$second"; do
    if [[ -e "$folder" ]]; then
        echo "$folder is there already. Look at it, and delete it if it is from an older test." >&2
        exit 2
    fi
done
trap 'rm -rf -- "$first" "$second"' EXIT

install_mod() { # folder, project, package ID, more for dotnet build
    rm -f -- "$out/build/$2/RimScanTest$2.dll" # So that a failed build is not hidden by an old one.
    dotnet build "$here/$2" -c Release -v quiet --nologo -p:GameDir="$game" -p:OutputPath="$out/build/$2/" "${@:4}" | grep -E ' (error|warning) ' || true
    mkdir -p "$1/About" "$1/Assemblies"
    cp "$out/build/$2/RimScanTest$2.dll" "$1/Assemblies/"
    if [[ -f "$out/build/$2/RimScan.Core.dll" ]]; then
        cp "$out/build/$2/RimScan.Core.dll" "$1/Assemblies/"
    fi
    cat > "$1/About/About.xml" <<XML
<?xml version="1.0" encoding="utf-8"?>
<ModMetaData>
  <name>RimScan loader test: $2</name>
  <author>Konrad</author>
  <packageId>$3</packageId>
  <supportedVersions><li>1.7</li></supportedVersions>
  <description>Only for tests/LoaderTest.</description>
</ModMetaData>
XML
}

run() { # name, mode, mods in order
    local name="$1" mode="$2" data="$out/$1"
    shift 2
    if [[ "$only" != "  " && "$only" != *" $name "* ]]; then
        return
    fi
    rm -rf -- "$data"
    mkdir -p "$data/Config"
    {
        echo "<ModsConfigData><version>$(tr -d '\r\n' < "$game/Version.txt")</version><activeMods>"
        printf '<li>%s</li>' "$@"
        echo '</activeMods></ModsConfigData>'
    } > "$data/Config/ModsConfig.xml"
    echo '<PrefsData><runInBackground>True</runInBackground><volumeMaster>0</volumeMaster><fullscreen>False</fullscreen><screenWidth>1024</screenWidth><screenHeight>768</screenHeight></PrefsData>' > "$data/Config/Prefs.xml"
    echo "== $name: $*"
    local code=0
    # The game writes its log into the normal settings folder, no matter which save folder it has. This gives it another one.
    (cd "$game" && XDG_CONFIG_HOME="$data/home" RIMSCAN_TEST_LOG="$data/journal.txt" RIMSCAN_TEST_MODE="$mode" DOTNET_DbgEnableMiniDump=0 LC_ALL=C timeout -k 5 45 ./RimWorld "-savedatafolder=$data" > "$data/game.log" 2>&1) || code=$?
    cat "$data/journal.txt" 2> /dev/null || echo "Nothing was written down."
    echo "exit code $code"
    if grep -q 'Resetting mods config' "$data/game.log"; then
        echo "The game turned off all mods."
    fi
}

install_mod "$first" First rimscan.test.first
install_mod "$second" Second rimscan.test.second

run first-on-top    hold rimscan.test.first brrainz.harmony ludeon.rimworld rimscan.test.second
run quits           quit rimscan.test.first brrainz.harmony ludeon.rimworld rimscan.test.second
run stops-early     stop rimscan.test.first brrainz.harmony ludeon.rimworld rimscan.test.second
run first-is-last   none brrainz.harmony ludeon.rimworld rimscan.test.second rimscan.test.first
# This garbage collector comes with the game, and has the same limit as the one on macOS: no fields on objects that exist already.
export DOTNET_GCName=libclrgc.so
run like-macos      hold rimscan.test.first brrainz.harmony ludeon.rimworld rimscan.test.second
unset DOTNET_GCName
# A free patch cannot be loaded without Harmony, so this one has none.
install_mod "$second" Second rimscan.test.second -p:FreePatch=false
run without-harmony hold rimscan.test.first ludeon.rimworld rimscan.test.second
