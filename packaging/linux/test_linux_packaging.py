"""Offline checks for the Linux packaging scripts. Run: python3 packaging/linux/test_linux_packaging.py

They need no game, Steam, Proton or Prism. The end-to-end checks (a real launcher patch and a
real install and removal) are described in LINUX.md under "Tested".
"""
import importlib.util
import json
import os
import pathlib
import tempfile
import unittest

HERE = pathlib.Path(__file__).resolve().parent


def load(name, file):
    spec = importlib.util.spec_from_file_location(name, HERE / file)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


installer = load("install_linux", "install-linux.py")
packager = load("make_linux_package", "make-linux-package.py")


class WinePathChecks(unittest.TestCase):
    def setUp(self):
        self.root = pathlib.Path(tempfile.mkdtemp(prefix="wob-test-"))
        self.library = self.root / "Library"
        self.game = self.library / "steamapps" / "common" / "FINAL FANTASY VIII Remastered"
        self.game.mkdir(parents=True)
        (self.game / "FFVIII.exe").write_bytes(b"")
        self.prefix = self.root / "pfx"
        (self.prefix / "dosdevices").mkdir(parents=True)
        os.symlink("/", self.prefix / "dosdevices" / "z:")

    def tearDown(self):
        import shutil
        shutil.rmtree(self.root)

    def test_proton_game_drive_wins_over_z(self):
        # Proton links s: to the library that holds the game; the game then runs as S:\...
        os.symlink(self.library, self.prefix / "dosdevices" / "s:")
        self.assertEqual(
            installer.wine_path(str(self.prefix), str(self.game / "FFVIII.exe")),
            "S:\\steamapps\\common\\FINAL FANTASY VIII Remastered\\FFVIII.exe",
        )

    def test_z_is_the_fallback(self):
        expected = "Z:\\" + str(self.game / "FFVIII.exe").lstrip("/").replace("/", "\\")
        self.assertEqual(installer.wine_path(str(self.prefix), str(self.game / "FFVIII.exe")), expected)

    def test_a_missing_prefix_is_an_error_not_a_guess(self):
        with self.assertRaises(installer.SetupError):
            installer.wine_path(str(self.root / "nothing"), str(self.game))


class PathAndProfileChecks(unittest.TestCase):
    def test_inventory_keys_cannot_leave_the_game_folder(self):
        for bad in ("..\\x", "C:\\x", "\\x", "a/b", "a\\\\b", ""):
            with self.assertRaises(installer.SetupError, msg=bad):
                installer.windows_key_to_relative(bad)
        self.assertEqual(installer.windows_key_to_relative("Reloaded-II\\portable.txt"), "Reloaded-II/portable.txt")

    def test_profile_matches_prepare_ps1(self):
        profile = installer.make_profile("S:\\g\\FFVIII.exe", "S:\\g")
        self.assertEqual(list(profile)[:3], ["AppId", "AppName", "AppLocation"])
        self.assertEqual(profile["EnabledMods"], ["ff8.accessibility.field"])
        self.assertEqual(profile["WorkingDirectory"], "S:\\g")
        self.assertFalse(profile["AutoInject"])

    def test_library_folders(self):
        text = '"libraryfolders"\n{\n\t"0"\n\t{\n\t\t"path"\t\t"/home/a/.local/share/Steam"\n\t}\n' \
               '\t"1"\n\t{\n\t\t"path"\t\t"/mnt/games/SteamLibrary"\n\t}\n}\n'
        self.assertEqual(installer.parse_library_folders(text), ["/home/a/.local/share/Steam", "/mnt/games/SteamLibrary"])

    def test_launch_option_uses_this_users_runtime_dir(self):
        option = installer.launch_option()
        self.assertIn(f"/run/user/{os.getuid()}/linda", option)
        self.assertTrue(option.startswith('WINEDLLOVERRIDES="dinput8=n,b" '))
        self.assertTrue(option.endswith("%command%"))

    def test_powershell_single_row_receipt_is_read(self):
        with tempfile.TemporaryDirectory() as game:
            os.makedirs(os.path.join(game, "WhispersOfBalamb", "Standalone"))
            with open(os.path.join(game, installer.RECEIPT), "w", encoding="utf-8-sig") as f:
                json.dump({"Path": "dinput8.dll", "Original": "", "Hash": "AB"}, f)
            self.assertEqual(list(installer.read_receipt(game)), ["dinput8.dll"])


class PackagerChecks(unittest.TestCase):
    def test_marker_is_the_log_line_the_speaker_writes(self):
        source = (HERE.parent.parent / "launcher" / "Runtime" / "PrismNativeSpeaker.cs").read_text(encoding="utf-8")
        self.assertIn('"' + packager.LINUX_READY_MARKER.decode("utf-16-le") + '"', source)

    def test_packager_binds_what_the_speaker_binds(self):
        source = (HERE.parent.parent / "launcher" / "Runtime" / "PrismNativeSpeaker.cs").read_text(encoding="utf-8")
        bound = set(__import__("re").findall(r'GetExport<\w+>\("(prism_\w+)"\)', source))
        self.assertEqual(bound, set(packager.PRISM_EXPORTS))


if __name__ == "__main__":
    unittest.main()
