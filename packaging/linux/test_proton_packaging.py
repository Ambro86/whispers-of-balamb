"""Offline checks for make-proton-package.py. Run: python3 packaging/linux/test_proton_packaging.py

They need no game, Steam, Proton, Prism or .NET download: the inputs are small stand-ins. The
checks against the real mod manager, Wine and game files are described in LINUX.md ("Tested").
"""
import hashlib
import importlib.util
import json
import pathlib
import re
import struct
import tempfile
import unittest
import zipfile

HERE = pathlib.Path(__file__).resolve().parent
REPO = HERE.parent.parent

spec = importlib.util.spec_from_file_location("make_proton_package", HERE / "make-proton-package.py")
packager = importlib.util.module_from_spec(spec)
spec.loader.exec_module(packager)

MOD_ID = "ff8.accessibility.field"
OLD_PRISM = b"prism 0.18.0 stand-in"
NEW_PRISM = b"prism 1.0 stand-in"


def pe(machine=0x14C, extra=b""):
    """A file with just enough PE header for pe_machine()."""
    data = bytearray(b"MZ" + b"\0" * 0x3E)
    struct.pack_into("<I", data, 0x3C, 0x40)
    data += b"PE\0\0" + struct.pack("<H", machine) + b"\0" * 18
    return bytes(data) + extra


class Inputs:
    """Stand-ins for the AMM ZIP, Prism, Prism's source, Microsoft's runtime ZIP and the starter."""

    def __init__(self, root, drop_marker=None, prism=NEW_PRISM):
        self.root = root
        files = {
            "dinput8.dll": b"x" + packager.MARKERS["dinput8.dll"],
            "Ff8.Launcher.Accessibility.dll": packager.MARKERS["Ff8.Launcher.Accessibility.dll"],
            "Reloaded-II/portable.txt": b"",
            "Reloaded-II/Loader/X86/Ff8.FieldHost.dll": packager.MARKERS["Reloaded-II/Loader/X86/Ff8.FieldHost.dll"],
            "Reloaded-II/Loader/X86/Reloaded.Mod.Loader.runtimeconfig.json": b"{}",
            f"Reloaded-II/Mods/{MOD_ID}/ModConfig.json": json.dumps({"ModId": MOD_ID}).encode(),
            f"Reloaded-II/Mods/{MOD_ID}/Ff8.Accessibility.Reloaded.dll":
                packager.MARKERS[f"Reloaded-II/Mods/{MOD_ID}/Ff8.Accessibility.Reloaded.dll"],
            "FF8LauncherAccess/prism.dll": OLD_PRISM,
            f"Reloaded-II/Mods/{MOD_ID}/prism.dll": OLD_PRISM,
            "WhispersOfBalamb/README.md": b"readme",
            "WhispersOfBalamb/notices/Prism/LICENSE": b"old prism license",
            "WhispersOfBalamb/notices/Cecil.txt": b"cecil",
            "Prepare.ps1": b"windows setup",
            "Build/Inventory.json": b"{}",
            "Build/Launcher.local": b"Generated locally by Whispers of Balamb setup.",
            "Build/Profile.local": b"Generated locally by Whispers of Balamb setup.",
            "Build/Ff8.Launcher.Patch.dll": b"patch tool",
        }
        if drop_marker:
            files[drop_marker] = b"an older build"
        self.amm = root / "WhispersOfBalamb-v9.9.9-beta-amm.zip"
        manifest = {"gameId": "final-fantasy-viii-remastered", "pluginId": "buu420", "modVersion": "9.9.9",
                    "preInstall": {"executable": "files/Prepare.ps1"}}
        with zipfile.ZipFile(self.amm, "w") as z:
            z.writestr("manifest.json", json.dumps(manifest))
            for name, data in files.items():
                z.writestr("files/" + name, data)

        self.prism = root / "prism.dll"
        self.prism.write_bytes(prism)
        self.prism_source = root / "prism-src"
        (self.prism_source / "LICENSES" / "fmt").mkdir(parents=True)
        (self.prism_source / "LICENSE").write_bytes(b"MPL-2.0")
        (self.prism_source / "NOTICE").write_bytes(b"notice")
        (self.prism_source / "LICENSES" / "fmt" / "LICENSE").write_bytes(b"fmt")

        self.dotnet = root / "dotnet-runtime-9.0.23-win-x86.zip"
        with zipfile.ZipFile(self.dotnet, "w") as z:
            z.writestr("dotnet.exe", pe())
            z.writestr("LICENSE.txt", b"MICROSOFT .NET LIBRARY")
            z.writestr("ThirdPartyNotices.txt", b"notices")
            z.writestr("host/fxr/9.0.23/hostfxr.dll", pe())
            z.writestr("shared/Microsoft.NETCore.App/9.0.23/coreclr.dll", pe())
            z.writestr("shared/Microsoft.NETCore.App/9.0.23/createdump.exe", pe())
        self.dotnet_sha512 = hashlib.sha512(self.dotnet.read_bytes()).hexdigest()

        self.starter = root / "starter"
        self.starter.mkdir()
        (self.starter / packager.STARTER).write_bytes(pe(extra=b"LauncherChoice"))
        (self.starter / (packager.STARTER + ".config")).write_bytes(b"<configuration/>")
        (self.starter / "Mono.Cecil.dll").write_bytes(b"cecil")
        (self.starter / "Mono.Cecil.Rocks.dll").write_bytes(b"rocks")

    def build(self):
        return packager.build(self.amm, self.prism, self.prism_source, self.dotnet, self.starter)


class PackageChecks(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="wob-proton-test-")
        self.root = pathlib.Path(self.temp.name)
        self.saved = (packager.pe_exports, packager.DOTNET_ZIP_SHA512)
        packager.pe_exports = lambda data: (0x8664 if data == b"x64" else 0x14C, set(packager.PRISM_EXPORTS))

    def tearDown(self):
        packager.pe_exports, packager.DOTNET_ZIP_SHA512 = self.saved
        self.temp.cleanup()

    def inputs(self, **options):
        folder = self.root / f"case{len(list(self.root.iterdir()))}"
        folder.mkdir()
        made = Inputs(folder, **options)
        packager.DOTNET_ZIP_SHA512 = made.dotnet_sha512
        return made

    def test_package_is_what_the_mod_manager_expects(self):
        out, manifest, _ = self.inputs().build()
        self.assertTrue(out.name.endswith("-beta-proton.zip"))
        self.assertEqual(manifest["targetPlatform"], "proton")
        self.assertEqual((manifest["gameId"], manifest["pluginId"], manifest["modVersion"]),
                         ("final-fantasy-viii-remastered", "buu420", "9.9.9"))
        self.assertEqual(manifest["protonLaunch"], {
            "steamAppId": "1026680", "gameDisplayName": "FINAL FANTASY VIII Remastered",
            "gameExecutable": "FFVIII_LAUNCHER.exe", "launchMode": "replaceExecutable",
            "launcherPath": "Ff8.Launcher.Proton.exe", "wineDllOverrides": ["dinput8=n,b"]})
        self.assertNotIn("preInstall", manifest)
        self.assertEqual(manifest["dependencies"], [])
        with zipfile.ZipFile(out) as z:
            names = {n[len("files/"):] for n in z.namelist() if n.startswith("files/")}
            self.assertEqual(set(z.namelist()) - {"files/" + n for n in names}, {"manifest.json"})
            actions = {(a["source"], a["target"]) for a in manifest["installActions"]}
            self.assertEqual(actions, {(n, n) for n in names})
            for rule in manifest["verify"]:
                self.assertEqual(hashlib.sha256(z.read("files/" + rule["path"])).hexdigest(), rule["sha256"])
            self.assertEqual({r["path"] for r in manifest["verify"]}, names)
            for name in names:  # the manager's ManifestParser and package validation rules
                self.assertNotIn(":", name)
                self.assertNotIn("\\", name)
                self.assertNotIn("..", name.split("/"))
            self.assertIn("dinput8.dll", names)  # the proxy beside the program Steam starts
            self.assertIn("Ff8.Launcher.Proton.exe", names)
            self.assertEqual([n for n in names if n.lower().endswith(".exe")], ["Ff8.Launcher.Proton.exe"])
            profile = json.loads(z.read("files/" + packager.PROFILE))
            self.assertEqual(profile["AppLocation"], "FFVIII.exe")
            self.assertEqual(profile["EnabledMods"], [MOD_ID])
            for target in packager.PRISM_TARGETS:
                self.assertEqual(z.read("files/" + target), NEW_PRISM)
            self.assertEqual(z.read("files/WhispersOfBalamb/notices/Prism/LICENSE"), b"MPL-2.0")
            self.assertIn("WhispersOfBalamb/notices/Prism/LICENSES/fmt/LICENSE", names)
            self.assertIn("Reloaded-II/Runtime/x86/host/fxr/9.0.23/hostfxr.dll", names)
            self.assertIn("Reloaded-II/Runtime/x86/LICENSE.txt", names)
            self.assertIn("WhispersOfBalamb/notices/DotNet/LICENSE.txt", names)
            self.assertIn("FF8LauncherAccess/Mono.Cecil.dll", names)
            self.assertIn("WhispersOfBalamb/LINUX.md", names)
            for left_out in ("Prepare.ps1", "Build/Inventory.json", "Build/Launcher.local",
                             "Reloaded-II/Runtime/x86/dotnet.exe", "FFVIII_LAUNCHER.exe"):
                self.assertNotIn(left_out, names)
            self.assertFalse(any(n.endswith("createdump.exe") for n in names))

    def test_builds_without_linux_support_are_refused(self):
        for path in packager.MARKERS:
            with self.subTest(path=path), self.assertRaisesRegex(packager.PackageError, "predates Linux support"):
                self.inputs(drop_marker=path).build()

    def test_the_windows_prism_is_refused(self):
        with self.assertRaisesRegex(packager.PackageError, "already in the Windows packages"):
            self.inputs(prism=OLD_PRISM).build()

    def test_a_64_bit_prism_is_refused(self):
        with self.assertRaisesRegex(packager.PackageError, "not a 32-bit"):
            self.inputs(prism=b"x64").build()

    def test_another_dotnet_download_is_refused(self):
        made = self.inputs()
        packager.DOTNET_ZIP_SHA512 = "0" * 128
        with self.assertRaisesRegex(packager.PackageError, "SHA-512 differs"):
            made.build()

    def test_a_missing_starter_is_refused(self):
        made = self.inputs()
        (made.starter / "Mono.Cecil.Rocks.dll").unlink()
        with self.assertRaisesRegex(packager.PackageError, "Build launcher/Proton first"):
            made.build()


class SourceAgreementChecks(unittest.TestCase):
    """The packager's markers and names must match the source it packages."""

    def read(self, path):
        return (REPO / path).read_text(encoding="utf-8")

    def test_speaker_marker_is_the_log_line_the_speaker_writes(self):
        marker = packager.MARKERS["Ff8.Launcher.Accessibility.dll"].decode("utf-16-le")
        self.assertIn('"' + marker, self.read("launcher/Runtime/PrismNativeSpeaker.cs"))

    def test_bootstrap_marker_is_the_bootstrap_error_text(self):
        marker = packager.MARKERS["dinput8.dll"].decode("ascii").replace("\\", "\\\\")
        self.assertIn(marker, self.read("game/native/dinput8.cpp"))
        self.assertIn('L"Runtime" / L"x86"', self.read("game/native/dinput8.cpp"))

    def test_host_and_starter_markers_are_type_names(self):
        self.assertIn("static class ProfileLocation", self.read("game/Host/ProfileLocation.cs"))
        self.assertIn("static class LauncherChoice", self.read("launcher/Proton/LauncherChoice.cs"))

    def test_packager_binds_what_the_speaker_binds(self):
        bound = set(re.findall(r'GetExport<\w+>\("(prism_\w+)"\)', self.read("launcher/Runtime/PrismNativeSpeaker.cs")))
        self.assertEqual(bound, set(packager.PRISM_EXPORTS))

    def test_catalog_names_the_program_steam_starts(self):
        game = json.loads(self.read("packaging/game.json"))
        self.assertEqual(game["exeName"], packager.STEAM_EXECUTABLE)
        self.assertEqual(game["steamAppId"], packager.STEAM_APP_ID)

    def test_starter_build_output_matches_the_package_list(self):
        project = self.read("launcher/Proton/Ff8.Launcher.Proton.csproj")
        self.assertIn("<AssemblyName>Ff8.Launcher.Proton</AssemblyName>", project)
        self.assertIn('privatePath="FF8LauncherAccess"', self.read("launcher/Proton/App.config"))
        self.assertTrue(all(target in (name, "FF8LauncherAccess/" + name)
                            for name, target in packager.STARTER_FILES.items()))


if __name__ == "__main__":
    unittest.main()
