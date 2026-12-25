#!/bin/bash
# Started as Wolf's session user by the base-app entrypoint.
set -euo pipefail

: "${WAYLAND_DISPLAY:?Wolf virtual compositor required}"
: "${PULSE_SERVER:?Wolf audio server required}"
: "${PULSE_SINK:?Wolf session sink required}"
: "${GAMESCOPE_WIDTH:?missing Wolf session width}"
: "${GAMESCOPE_HEIGHT:?missing Wolf session height}"
: "${GAMESCOPE_REFRESH:?missing Wolf session refresh rate}"

cd "$HOME"
export XDG_DATA_HOME="$HOME/.local/share"
mkdir -p "$XDG_DATA_HOME"

# Leave the policy unset for the desktop's saved streaming preferences. A Wolf
# session still takes priority over local low latency with no custom policy.
export COPPERSCREEN_WOLF_SESSION=1
case ${COPPERSCREEN_WOLF_AUDIO_FIELDS-10} in
    [4-9]|10) ;;
    *) echo 'COPPERSCREEN_WOLF_AUDIO_FIELDS must be an integer from 4 to 10.' >&2; exit 1 ;;
esac
case ${COPPERSCREEN_WOLF_LATEST_FRAME-0} in
    0|1) ;;
    *) echo 'COPPERSCREEN_WOLF_LATEST_FRAME must be 0 or 1.' >&2; exit 1 ;;
esac

args=()
case ${COPPERSCREEN_STANDARD:-pal} in
    pal) profile=default ;;
    ntsc)
        : "${COPPERSCREEN_KICKSTART:?NTSC requires native Kickstart}"
        profile=lightweight-a500-ntsc-kickstart13 ;;
    *) echo 'COPPERSCREEN_STANDARD must be pal or ntsc.' >&2; exit 1 ;;
esac
if [[ -n ${COPPERSCREEN_KICKSTART:-} ]]; then
    args=(--profile "$profile" --kickstart "$COPPERSCREEN_KICKSTART")
elif [[ -n ${COPPERSCREEN_DISK:-} ]]; then
    if [[ ! -r /opt/copperscreen/ROM/CopperStart-Mini.rom ]]; then
        echo 'Disk boot needs a Mini build or COPPERSCREEN_KICKSTART.' >&2
        exit 1
    fi
    args=(--minimal-disk-boot)
fi
if [[ -n ${COPPERSCREEN_DISK:-} ]]; then
    args+=("$COPPERSCREEN_DISK")
fi
for media in "${COPPERSCREEN_KICKSTART:-}" "${COPPERSCREEN_DISK:-}"; do
    if [[ -n $media && ( $media != /* || ! -f $media || ! -r $media ) ]]; then
        echo "Expected a readable absolute media path in the container: $media" >&2
        exit 1
    fi
done

# Fail visibly if the Pulse socket or named sink is missing. A silent
# fallback to a null audio device would look like a successful launch.
pactl get-sink-volume "$PULSE_SINK" >/dev/null
policy="desktop settings"
if [[ -v COPPERSCREEN_WOLF_AUDIO_FIELDS || -v COPPERSCREEN_WOLF_LATEST_FRAME ]]; then
    policy="A500 audio reserve ${COPPERSCREEN_WOLF_AUDIO_FIELDS-10} fields, latest frame ${COPPERSCREEN_WOLF_LATEST_FRAME-0}"
fi
echo "CopperScreen: ${GAMESCOPE_WIDTH}x${GAMESCOPE_HEIGHT} @ $GAMESCOPE_REFRESH Hz, sink $PULSE_SINK, $policy"
exec gamescope -b -W "$GAMESCOPE_WIDTH" -H "$GAMESCOPE_HEIGHT" -r "$GAMESCOPE_REFRESH" -- \
    /opt/copperscreen/CopperScreen "${args[@]}"
