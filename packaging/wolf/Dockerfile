# syntax=docker/dockerfile:1
# The named "desktop" context is a clean self-contained linux-x64 publish.
# Keep Wolf's base-app:fedora entrypoint and session user setup.
FROM ghcr.io/games-on-whales/base-app@sha256:5720379cbb0bd503d53e2501b09b209fb2c5ced2bc3024b5a512f090dde47631 AS runtime
RUN dnf -y --setopt=install_weak_deps=False install \
        libicu openssl-libs libICE libSM libX11 libXi libXrandr libXcursor fontconfig \
        systemd-libs pulseaudio-utils alsa-plugins-pulseaudio python3 && \
    dnf clean all && command -v gamescope && command -v Xwayland && command -v pactl
COPY --chmod=644 asound.conf /etc/asound.conf
COPY --chmod=755 startup-app.sh /opt/gow/startup-app.sh
COPY --chmod=755 check-session.py /usr/local/bin/check-copperscreen
RUN bash -n /opt/gow/startup-app.sh

FROM runtime AS smoke
RUN dnf -y install xorg-x11-server-Xvfb xorg-x11-xauth && dnf clean all
# Select just the application, notices and optional qualified Mini pair.
# Never copy a complete ROM tree, local state or disk images.
RUN --mount=type=bind,from=desktop,target=/mnt/publish \
    set -eu; cd /mnt/publish; app=/opt/copperscreen; \
    install -d "$app" "$app/Presets"; \
    install -m755 CopperScreen "$app/"; \
    install -m644 *.dll *.so CopperScreen.deps.json CopperScreen.runtimeconfig.json \
        CopperStart-LICENSE.txt LICENSE THIRD-PARTY-NOTICES.md "$app/"; \
    install -m644 Presets/*.json "$app/Presets/"; \
    install -Dm644 ThirdParty/PLMpegSharp/LICENSE "$app/ThirdParty/PLMpegSharp/LICENSE"; \
    install -Dm644 -t "$app/Upstream/CopperFS" Upstream/CopperFS/LICENSE Upstream/CopperFS/snapshot.json; \
    if test -f ROM/CopperStart-Mini.rom; then \
        install -d "$app/ROM"; \
        install -m644 ROM/CopperStart-Mini.rom ROM/LICENSE.txt "$app/ROM/"; \
    fi
USER 1000:1000
RUN --network=none set -eu; HOME="$(mktemp -d)"; export HOME; cd /opt/copperscreen; \
    set -- --desktop-smoke "$HOME/data"; \
    if test -f ROM/CopperStart-Mini.rom; then set -- "$@" --boot-mini; fi; \
    timeout 90 xvfb-run -a ./CopperScreen "$@" > "$HOME/log"; \
    cat "$HOME/log"; grep -Fx 'CopperScreen desktop smoke passed.' "$HOME/log"

FROM runtime
COPY --from=smoke /opt/copperscreen/ /opt/copperscreen/
