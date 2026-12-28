#!/usr/bin/env bash
# Builds RimScan and puts it into the game.
#
#   build              builds the mod into src/RimScan.Mod/Assemblies
#   install            builds it, and copies it into the game's Mods folder. Turn it on in the game, as the first mod.
#   uninstall          deletes it from there again
#   publish NOTE       updates the mod on the Steam Workshop, with this change note. Only what is on GitHub already, and only after you
#                      typed yes. Needs steamcmd, logged in once with: steamcmd +login NAME +quit. Set STEAM_NAME once and it is remembered.
#   test NAME STEPS [LANGUAGE] -- MOD...
#                      starts the game with RimScan and these mods, with a save folder of its own (.dev/NAME). A test build presses the
#                      buttons: a number opens that mod, "technical", "allow", "off", "once", "go", "close", and "shot:NAME" takes a picture.
#                      Your saves, settings and mod list are not touched. Set KEEP=1 to go on with the save folder of the last test.
#                      A MOD like "fixture:Starter" is made from the DLL of that name in tests/Fixtures. Build the tests before.
#                      "fixture:Starter=Portrait Maker" also gives it a name. SCREEN="1800 1200 1.5" sets width, height and UI scale.
set -euo pipefail
root="$(dirname "$(dirname "$(readlink -f "$0")")")"
source="$root/src/RimScan.Mod"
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
target="$game/Mods/RimScan"

build() {
    rm -rf -- "$source/Assemblies"
    dotnet build "$source" -c Release -v quiet --nologo -p:GameDir="$game" "$@"
    rm -f -- "$source/Assemblies/"*.pdb # Only for debugging, and it names folders of this computer.
}

copy_to() {
    rm -rf -- "${1:?}"
    mkdir -p "$1/Rules"
    cp -r -- "$source/About" "$source/Assemblies" "$source/Languages" "$source/Textures" "$1/"
    cp -- "$root/rules/rules.json" "$root/rules/notes.json" "$1/Rules/"
}

refuse() {
    echo "Not published: $1" >&2
    exit 2
}

publish() {
    local note="${1:-}" folder="$root/.dev/publish" name_file="$root/.dev/steam-name" name="${STEAM_NAME:-}" id commit answer
    [[ $# -eq 1 && -n "${note//[[:space:]]/}" ]] || refuse "it needs one change note, in quotes."
    [[ "$note" != *[\"\\]* ]] || refuse "the change note cannot have \" or \\ in it."
    # A person has to answer the question at the end. Text from another program does not count.
    [[ -t 0 ]] || refuse "run this in a terminal, as it asks you before it uploads."
    command -v steamcmd > /dev/null || refuse "steamcmd is not installed."
    if [[ -z "$name" && -f "$name_file" ]]; then
        name="$(< "$name_file")"
    fi
    [[ -n "$name" ]] || refuse "run this once with STEAM_NAME=your_login_name in front."

    # Players get exactly what everyone can read on GitHub.
    [[ -z "$(git -C "$root" status --porcelain)" ]] || refuse "there are changes that are not committed. Commit and push them first."
    git -C "$root" fetch --quiet origin master || refuse "GitHub cannot be reached."
    commit="$(git -C "$root" rev-parse HEAD)"
    [[ "$commit" == "$(git -C "$root" rev-parse FETCH_HEAD)" ]] || refuse "this is not the newest commit of master on GitHub. Push or pull first."

    build
    copy_to "$folder/RimScan"
    id="$(tr -d '[:space:]' < "$folder/RimScan/About/PublishedFileId.txt")"
    [[ "$id" =~ ^[0-9]+$ ]] || refuse "About/PublishedFileId.txt has no Workshop number."
    echo "$name" > "$name_file"
    # What is left out here, such as the title, the description and the pictures, stays as it is.
    printf '"workshopitem"\n{\n\t"appid" "294100"\n\t"publishedfileid" "%s"\n\t"contentfolder" "%s"\n\t"changenote" "%s"\n}\n' \
        "$id" "$folder/RimScan" "$note" > "$folder/item.vdf"

    echo
    (cd "$folder/RimScan" && find . -type f -printf '%9s  %P\n' | sort -k2)
    echo
    echo "Commit:      $(git -C "$root" log -1 --format='%h %s')"
    echo "Workshop:    https://steamcommunity.com/sharedfiles/filedetails/?id=$id"
    echo "Change note: $note"
    echo
    read -r -p "Upload this for all players? Type yes: " answer
    [[ "$answer" == "yes" ]] || refuse "you did not type yes."
    steamcmd +@ShutdownOnFailedCommand 1 +@NoPromptForPassword 1 +login "$name" +workshop_build_item "$folder/item.vdf" +quit ||
        refuse "steamcmd failed, see above. If it is the login, run: steamcmd +login NAME +quit"
    echo "steamcmd is done. Check the change notes: https://steamcommunity.com/sharedfiles/filedetails/changelog/$id"
}

test_mod() {
    local name="$1" steps="$2" language="English"
    shift 2
    if [[ "$1" != "--" ]]; then
        language="$1"
        shift
    fi
    shift
    if pgrep -x RimWorld > /dev/null; then
        echo "RimWorld is running. Close it first." >&2
        exit 2
    fi
    # The installed mod steps aside for the test build, and comes back afterwards.
    local aside="$root/.dev/installed"
    if [[ -e "$aside" ]]; then
        echo "$aside is left over from a test that was cut off. Move it back to $target, or delete it." >&2
        exit 2
    fi
    mkdir -p "$root/.dev"
    trap 'rm -rf -- "$target" "$source/Assemblies" "$game/Mods/rimscan_test_"*; if [[ -e "$root/.dev/installed" ]]; then mv -- "$root/.dev/installed" "$target"; fi' EXIT
    if [[ -e "$target" ]]; then
        mv -- "$target" "$aside"
    fi
    local mods=() mod fixture folder
    for mod in "$@"; do
        if [[ "$mod" == fixture:* ]]; then
            fixture="${mod#fixture:}"
            local title="RimScan test: ${fixture%%=*}"
            if [[ "$fixture" == *=* ]]; then
                title="${fixture#*=}"
            fi
            fixture="${fixture%%=*}"
            folder="$game/Mods/rimscan_test_$fixture"
            mkdir -p "$folder/About" "$folder/Assemblies"
            cp -- "$root/tests/RimScan.Tests/bin/Debug/net10.0/fixtures/$fixture.dll" "$folder/Assemblies/"
            mod="rimscan.test.${fixture,,}"
            echo "<ModMetaData><name>$title</name><author>Konrad</author><packageId>$mod</packageId><supportedVersions><li>1.7</li></supportedVersions><description>Only for a test.</description></ModMetaData>" > "$folder/About/About.xml"
        fi
        mods+=("$mod")
    done
    build -p:SelfTest=true
    copy_to "$target"

    local data="$root/.dev/$name" code=0
    if [[ -z "${KEEP:-}" ]]; then
        rm -rf -- "$data"
    fi
    if [[ ! -d "$data" ]]; then
        mkdir -p "$data/Config"
        {
            echo '<?xml version="1.0" encoding="utf-8"?>'
            echo "<ModsConfigData><version>$(tr -d '\r\n' < "$game/Version.txt")</version><activeMods><li>konrad.rimscan</li>"
            printf '<li>%s</li>' "${mods[@]}"
            echo '</activeMods></ModsConfigData>'
        } > "$data/Config/ModsConfig.xml"
        local width height scale
        read -r width height scale <<< "${SCREEN:-1280 860 1}"
        echo "<PrefsData><runInBackground>True</runInBackground><volumeMaster>0</volumeMaster><fullscreen>False</fullscreen><screenWidth>$width</screenWidth><screenHeight>$height</screenHeight><uiScale>$scale</uiScale><langFolderName>$language</langFolderName></PrefsData>" > "$data/Config/Prefs.xml"
    fi
    # The game writes its log into the normal settings folder, no matter which save folder it has. This gives it another one.
    (cd "$game" && XDG_CONFIG_HOME="$data/home" RIMSCAN_TEST_STEPS="$steps" DOTNET_DbgEnableMiniDump=0 LC_ALL=C timeout -k 5 "${SECONDS_MAX:-30}" ./RimWorld "-savedatafolder=$data" > "$data/game.log" 2>&1) || code=$?
    # RimScan can start the game again. That one has the same save folder, and is given the same time.
    local waited=0 again
    while again="$(pgrep -f -- "RimWorld.*-savedatafolder=$data" | head -1)" && [[ -n "$again" ]]; do
        if ((++waited > ${SECONDS_MAX:-30})); then
            kill -9 "$again"
        fi
        sleep 1
    done
    sed 's/\x1b\[[0-9;]*m//g' "$data/game.log" | grep -E 'RimScan|ERROR' | cut -c1-260 || true
    echo "exit code $code (124: still running at the end of the time)"
}

command="${1:-}"
shift || true
case "$command" in
    build) build "$@" ;;
    install) build; copy_to "$target"; echo "Installed to $target" ;;
    uninstall) rm -rf -- "$target" ;;
    publish) publish "$@" ;;
    test) test_mod "$@" ;;
    *) sed -n '2,16s/^# \{0,1\}//p' "$0"; exit 2 ;;
esac
