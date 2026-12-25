"""Wolf packaging controls. No display, audio server, ROM or GPU required."""
import json
import os
from pathlib import Path
import runpy
import subprocess
import tempfile
import tomllib
import unittest
from unittest.mock import patch


WOLF = Path(__file__).resolve().parents[2] / "packaging" / "wolf"


class WolfTests(unittest.TestCase):
    def test_profile_insertion(self):
        config = tomllib.loads('[[profiles]]\nid="moonlight-profile-id"\n' +
                               (WOLF / "app.toml").read_text() + '\n[[profiles]]\nid="user"\n')
        profile, other = config["profiles"]
        self.assertNotIn("apps", other)
        app, = profile["apps"]
        self.assertTrue(app["start_audio_server"] and app["start_virtual_compositor"])
        runner = app["runner"]
        self.assertEqual(runner["image"], "localhost/copperscreen-wolf:local")
        for field in ("mounts", "devices", "ports"):
            self.assertEqual(runner[field], [])
        host = json.loads(runner["base_create_json"])["HostConfig"]
        self.assertFalse(host["Privileged"])
        self.assertEqual(host["NetworkMode"], "none")
        self.assertNotIn("SYS_ADMIN", host["CapAdd"])

    def launch(self, **settings):
        # Run the real launcher with stand-ins for the Linux services.
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            for name, body in {
                "pactl": '[[ $* == "get-sink-volume session" ]]',
                "gamescope": '[[ $COPPERSCREEN_WOLF_SESSION == 1 && $COPPERSCREEN_WOLF_AUDIO_FIELDS == "$EXPECT_FIELDS" && '
                             '$COPPERSCREEN_WOLF_LATEST_FRAME == "$EXPECT_VIDEO" ]] || exit 2; printf "%s\\n" "$@"',
            }.items():
                command = root / name
                command.write_text("#!/bin/bash\n" + body + "\n", newline="\n")
                command.chmod(0o755)
            (root / "app.sh").write_bytes((WOLF / "startup-app.sh").read_bytes())
            (root / "kick").touch()
            (root / "game 1; echo bad").touch()
            env = dict(os.environ, WAYLAND_DISPLAY="wayland-0", PULSE_SERVER="unix:socket",
                       PULSE_SINK="session", GAMESCOPE_WIDTH="1280", GAMESCOPE_HEIGHT="720",
                       GAMESCOPE_REFRESH="50", COPPERSCREEN_KICKSTART="", COPPERSCREEN_DISK="",
                       COPPERSCREEN_STANDARD="pal")
            env.pop("COPPERSCREEN_WOLF_AUDIO_FIELDS", None)
            env.pop("COPPERSCREEN_WOLF_LATEST_FRAME", None)
            env.update(settings)
            env["EXPECT_FIELDS"] = settings.get("COPPERSCREEN_WOLF_AUDIO_FIELDS", "")
            env["EXPECT_VIDEO"] = settings.get("COPPERSCREEN_WOLF_LATEST_FRAME", "")
            return subprocess.run(["bash", "-c", """
                export PATH="$PWD:$PATH" HOME="$PWD"
                if [[ $COPPERSCREEN_KICKSTART ]]; then export COPPERSCREEN_KICKSTART="$PWD/$COPPERSCREEN_KICKSTART"; fi
                if [[ $COPPERSCREEN_DISK ]]; then export COPPERSCREEN_DISK="$PWD/$COPPERSCREEN_DISK"; fi
                exec bash app.sh
            """], env=env, cwd=work, text=True, capture_output=True, timeout=10)

    def test_launcher(self):
        result = self.launch()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("desktop settings", result.stdout)
        self.assertEqual(result.stdout.splitlines()[1:], [
            "-b", "-W", "1280", "-H", "720", "-r", "50", "--", "/opt/copperscreen/CopperScreen"])

    def test_audio_reserve_is_bounded_and_independent_of_refresh(self):
        for fields in ("4", "7", "10"):
            result = self.launch(COPPERSCREEN_WOLF_AUDIO_FIELDS=fields, GAMESCOPE_REFRESH="100")
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertIn(f"reserve {fields} fields", result.stdout)
            self.assertIn("100", result.stdout.splitlines())
        for fields in ("", "3", "04", "11", "4.5", "4 5"):
            result = self.launch(COPPERSCREEN_WOLF_AUDIO_FIELDS=fields)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("COPPERSCREEN_WOLF_AUDIO_FIELDS", result.stderr)

    def test_latest_frame_is_independent_of_audio_reserve(self):
        result = self.launch(COPPERSCREEN_WOLF_LATEST_FRAME="1")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("reserve 10 fields, latest frame 1", result.stdout)
        result = self.launch(COPPERSCREEN_WOLF_LATEST_FRAME="yes")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("COPPERSCREEN_WOLF_LATEST_FRAME", result.stderr)

    def test_media_paths_are_literal(self):
        result = self.launch(COPPERSCREEN_KICKSTART="kick", COPPERSCREEN_DISK="game 1; echo bad")
        self.assertEqual(result.returncode, 0, result.stderr)
        args = result.stdout.splitlines()[-5:]
        self.assertEqual(args[:3], ["--profile", "default", "--kickstart"])
        self.assertTrue(args[3].endswith("/kick"))
        self.assertTrue(args[4].endswith("/game 1; echo bad"))

    def test_no_silent_fallback(self):
        for invalid in [dict(PULSE_SINK="wrong"), dict(WAYLAND_DISPLAY=""),
                        dict(COPPERSCREEN_STANDARD="ntsc"), dict(COPPERSCREEN_STANDARD="bad"),
                        dict(COPPERSCREEN_KICKSTART="missing")]:
            with self.subTest(invalid=invalid):
                result = self.launch(**invalid)
                self.assertNotEqual(result.returncode, 0)
                self.assertNotIn("/opt/copperscreen/CopperScreen", result.stdout)

    def test_native_ntsc_profile_is_independent_of_stream_rate(self):
        result = self.launch(COPPERSCREEN_KICKSTART="kick", COPPERSCREEN_STANDARD="ntsc",
                             GAMESCOPE_REFRESH="120")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("lightweight-a500-ntsc-kickstart13", result.stdout.splitlines())
        self.assertIn("120", result.stdout.splitlines())

    def test_session_requires_the_apps_active_stereo_stream(self):
        check = runpy.run_path(str(WOLF / "check-session.py"))["check_audio"]
        stream = dict(sink=3, properties={"application.process.id": "12"},
                      channel_map="front-left,front-right", mute=False, corked=False)
        for change in [{}, dict(sink=1), dict(channel_map="mono"), dict(mute=True),
                       dict(corked=True), dict(properties={"application.process.id": "23"})]:
            outputs = [json.dumps([dict(index=3, name="session")]), json.dumps([stream | change])]
            with patch("subprocess.check_output", side_effect=outputs), patch("builtins.print"):
                self.assertEqual(check("session", "12"), not change)

    def test_pad_check_requires_access_to_wolfs_hidraw_node(self):
        check = runpy.run_path(str(WOLF / "check-session.py"))["check_pad"]
        with (patch.object(Path, "glob", return_value=[Path("/dev/hidraw7")]),
              patch.object(Path, "exists", return_value=True),
              patch.object(Path, "read_text") as info,
              patch("os.access") as access, patch("builtins.print")):
            info.return_value = "HID_NAME=Other device\n"
            self.assertFalse(check())
            info.return_value = "HID_NAME=Wolf DualSense (virtual) pad\n"
            access.return_value = False
            self.assertFalse(check())
            access.return_value = True
            self.assertTrue(check())
            access.assert_called_with(Path("/dev/hidraw7"), os.R_OK | os.W_OK)
