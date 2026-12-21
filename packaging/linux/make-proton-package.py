#!/usr/bin/env python3
"""Build the Proton package of a release from its Amethyst (AMM) ZIP. The AMM ZIP is not changed.

  python packaging/linux/make-proton-package.py AMM.zip PRISM_DLL PRISM_SOURCE DOTNET_ZIP STARTER_DIR [OUT.zip]

AMM.zip       the finished ...-beta-amm.zip (Finalize.py amm), built from this source or newer.
PRISM_DLL     a 32-bit (x86) prism.dll from Prism 1.0 or newer that you built yourself. Prism
              publishes no 32-bit Windows builds.
PRISM_SOURCE  the Prism source checkout it was built from; its LICENSE, NOTICE and LICENSES/
              replace Prism 0.18.0's notices (MPL-2.0 asks for them).
DOTNET_ZIP    Microsoft's dotnet-runtime-9.0.23-win-x86.zip, checked against Microsoft's SHA-512:
              https://builds.dotnet.microsoft.com/dotnet/Runtime/9.0.23/dotnet-runtime-9.0.23-win-x86.zip
STARTER_DIR   launcher/Proton/bin/Release/net48 after
              dotnet build launcher/Proton -c Release -p:DebugType=none
OUT.zip       default: the AMM ZIP's name with "-amm.zip" replaced by "-proton.zip".

The Proton package is what the Accessibility Mod Manager on Linux installs, unchanged manager
2.0.17 and newer. Publish it as the release's "linuxPackage" (targetPlatform "proton") in the
catalog, next to the unchanged Windows packages. The game entry's exeName must be
FFVIII_LAUNCHER.exe, the program Steam starts (see packaging/game.json).

What differs from the AMM ZIP, and why:
- No Prepare.ps1 and no Build/ folder. The manager runs no setup scripts under Proton, and a
  patched launcher is game code that cannot be shipped. Ff8.Launcher.Proton.exe takes the
  launcher's place in Steam's command (protonLaunch "replaceExecutable"), patches the stock
  launcher in memory with the same Mono.Cecil code and runs it. FFVIII_LAUNCHER.exe on disk
  is never changed.
- The Reloaded II profile ships with AppLocation "FFVIII.exe" (the game beside Reloaded-II);
  the field host accepts that form, and compares absolute paths as files (Proton runs the game
  from drive S:, while Z: names the same file).
- Microsoft's x86 .NET 9 runtime is bundled in Reloaded-II/Runtime/x86, where dinput8.dll looks
  first. A game prefix has no 32-bit .NET, and the manager installs only x64 runtimes. The
  runtime is redistributed under the "Distributable Code" terms of its LICENSE.txt, which is
  kept beside it and in WhispersOfBalamb/notices/DotNet/.
- prism.dll in FF8LauncherAccess/ and in the field mod folder is the given Prism 1.0 x86 build;
  WhispersOfBalamb/notices/Prism/ holds that Prism's notices. Windows packages keep Prism 0.18.0.
- dinput8.dll is loaded with the Wine override dinput8=n,b, which the manager's launch wrapper
  adds to Steam's environment.
- Windows-only dependencies (x86 .NET installer, .NET Framework 4.8) are left out: the runtime
  is bundled, and the launcher runs on Proton's Wine Mono.
"""
import hashlib
import json
import pathlib
import struct
import sys
import zipfile

HERE = pathlib.Path(__file__).resolve().parent
REPO = HERE.parent.parent

STEAM_APP_ID = "1026680"
STEAM_NAME = "FINAL FANTASY VIII Remastered"
STEAM_EXECUTABLE = "FFVIII_LAUNCHER.exe"  # what Steam starts; must equal the catalog exeName
STARTER = "Ff8.Launcher.Proton.exe"
STARTER_FILES = {
    STARTER: STARTER,
    STARTER + ".config": STARTER + ".config",
    "Mono.Cecil.dll": "FF8LauncherAccess/Mono.Cecil.dll",
    "Mono.Cecil.Rocks.dll": "FF8LauncherAccess/Mono.Cecil.Rocks.dll",
}
PROFILE = "Reloaded-II/Apps/ffviii.exe/AppConfig.json"
RUNTIME = "Reloaded-II/Runtime/x86/"
DOTNET_VERSION = "9.0.23"
# From https://builds.dotnet.microsoft.com/dotnet/release-metadata/9.0/releases.json
# (release 9.0.23, runtime, rid win-x86, dotnet-runtime-win-x86.zip), read 2026-12-21.
DOTNET_ZIP_SHA512 = (
    "da998cf77895ccca1776d9f274a19ec176b4cf6b90a7e5e702723b3bde0adf6d"
    "0768b0e26df66d8a06729e2c3679f91a359a4a050b6cbdc116a57449fff7659d"
)
DOTNET_NOTICES = ("LICENSE.txt", "ThirdPartyNotices.txt")
PRISM_TARGETS = ("FF8LauncherAccess/prism.dll", "Reloaded-II/Mods/ff8.accessibility.field/prism.dll")
PRISM_NOTICES = "WhispersOfBalamb/notices/Prism/"
REQUIRED = ("dinput8.dll", "Ff8.Launcher.Accessibility.dll", "Reloaded-II/portable.txt",
            "Reloaded-II/Loader/X86/Ff8.FieldHost.dll",
            "Reloaded-II/Loader/X86/Reloaded.Mod.Loader.runtimeconfig.json",
            "Reloaded-II/Mods/ff8.accessibility.field/ModConfig.json") + PRISM_TARGETS
# Every Prism function PrismNativeSpeaker binds.
PRISM_EXPORTS = (
    "prism_config_init", "prism_init", "prism_shutdown", "prism_registry_create_best",
    "prism_registry_create", "prism_backend_name", "prism_backend_output", "prism_backend_stop",
    "prism_backend_free", "prism_error_string", "prism_backend_get_features", "prism_backend_initialize",
)
# Text that exists only in builds with Linux support. An older build would not work here:
# the speaker's PrismConfig must match Prism 1.0, dinput8.dll must find the bundled runtime,
# and the field host must accept the shipped profile.
MARKERS = {
    "Ff8.Launcher.Accessibility.dll": "Wine detected: Prism speaks through ".encode("utf-16-le"),
    "Reloaded-II/Mods/ff8.accessibility.field/Ff8.Accessibility.Reloaded.dll":
        "Wine detected: Prism speaks through ".encode("utf-16-le"),
    "dinput8.dll": b"Reloaded-II\\Runtime\\x86 or Program Files (x86)",
    "Reloaded-II/Loader/X86/Ff8.FieldHost.dll": b"ProfileLocation",
}
# Nothing from the game may be in the package, and no setup tooling.
LEFT_OUT = ("Prepare.ps1", "Build/")


class PackageError(Exception):
    pass


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def pe_exports(data):
    """Machine type and exported names of a PE file (enough to recognise a 32-bit prism.dll)."""
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe:pe + 4] != b"PE\0\0":
        raise PackageError("not a PE file")
    machine, sections = struct.unpack_from("<HH", data, pe + 4)
    optional_size = struct.unpack_from("<H", data, pe + 20)[0]
    optional = pe + 24
    magic = struct.unpack_from("<H", data, optional)[0]
    directories = optional + (96 if magic == 0x10B else 112)
    export_rva = struct.unpack_from("<I", data, directories)[0]
    table = optional + optional_size
    spans = [struct.unpack_from("<IIII", data, table + 40 * i + 8) for i in range(sections)]

    def offset(rva):
        for size, address, raw_size, raw in spans:
            if address <= rva < address + max(size, raw_size):
                return rva - address + raw
        raise PackageError("bad RVA")

    names = set()
    if export_rva:
        directory = offset(export_rva)
        count = struct.unpack_from("<I", data, directory + 24)[0]  # NumberOfNames
        names_rva = struct.unpack_from("<I", data, directory + 32)[0]  # AddressOfNames
        for i in range(count):
            start = offset(struct.unpack_from("<I", data, offset(names_rva) + 4 * i)[0])
            names.add(data[start:data.index(b"\0", start)].decode("ascii"))
    return machine, names


def pe_machine(data):
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[:2] != b"MZ" or data[pe:pe + 4] != b"PE\0\0":
        raise PackageError("not a PE file")
    return struct.unpack_from("<H", data, pe + 4)[0]


def prism_notices(source):
    source = pathlib.Path(source)
    wanted = [source / "LICENSE", source / "NOTICE"]
    if not all(p.is_file() for p in wanted) or not (source / "LICENSES").is_dir():
        raise PackageError(f"{source} is not a Prism source checkout (LICENSE, NOTICE and LICENSES/ are needed).")
    wanted += sorted(p for p in (source / "LICENSES").rglob("*") if p.is_file())
    return {p.relative_to(source).as_posix(): p.read_bytes() for p in wanted}


def dotnet_runtime(path):
    """The runtime files the game needs: hostfxr, the shared framework and the license texts."""
    data = pathlib.Path(path).read_bytes()
    if hashlib.sha512(data).hexdigest() != DOTNET_ZIP_SHA512:
        raise PackageError(f"DOTNET_ZIP is not Microsoft's dotnet-runtime-{DOTNET_VERSION}-win-x86.zip (SHA-512 differs).")
    files = {}
    with zipfile.ZipFile(path) as archive:
        for entry in archive.infolist():
            name = entry.filename
            # The two programs are not needed: hostfxr finds the runtime from its own folder,
            # and createdump.exe only writes crash dumps.
            if entry.is_dir() or name == "dotnet.exe" or name.endswith("/createdump.exe"):
                continue
            if not (name in DOTNET_NOTICES or name.startswith(f"host/fxr/{DOTNET_VERSION}/") or
                    name.startswith(f"shared/Microsoft.NETCore.App/{DOTNET_VERSION}/")):
                raise PackageError(f"Unexpected file in the .NET runtime ZIP: {name}")
            files[name] = archive.read(entry)
    if f"host/fxr/{DOTNET_VERSION}/hostfxr.dll" not in files or pe_machine(files[f"host/fxr/{DOTNET_VERSION}/hostfxr.dll"]) != 0x14C:
        raise PackageError("The .NET runtime ZIP has no x86 hostfxr.dll.")
    return files


def starter_files(folder):
    folder = pathlib.Path(folder)
    files = {}
    for name, target in STARTER_FILES.items():
        if not (folder / name).is_file():
            raise PackageError(f"{folder} lacks {name}. Build launcher/Proton first.")
        files[target] = (folder / name).read_bytes()
    if pe_machine(files[STARTER]) != 0x14C:
        raise PackageError(f"{STARTER} is not a 32-bit (x86) program.")
    if b"LauncherChoice" not in files[STARTER]:
        raise PackageError(f"{STARTER} is not the Whispers of Balamb Proton starter.")
    return files


def profile(enabled_mod):
    # The same fields Prepare.ps1 writes, with the game named relative to this Reloaded-II folder.
    app = {
        "AppId": "ffviii.exe", "AppName": "Final Fantasy VIII Remastered", "AppLocation": "FFVIII.exe",
        "AppArguments": "", "AppIcon": "", "AutoInject": False, "EnabledMods": [enabled_mod],
        "WorkingDirectory": "", "PluginData": {}, "SortedMods": [enabled_mod],
        "PreserveDisabledModOrder": True, "DontInject": False, "IsMsStore": False,
    }
    return json.dumps(app, indent=2).encode("utf-8")


def add(target, name, data):
    entry = zipfile.ZipInfo(name, (2026, 1, 1, 0, 0, 0))
    entry.external_attr = (0o100000 | 0o644) << 16
    target.writestr(entry, data, zipfile.ZIP_DEFLATED)


def build(amm_zip, prism_dll, prism_source, dotnet_zip, starter_dir, out=None):
    amm_zip = pathlib.Path(amm_zip)
    if not amm_zip.name.endswith("-amm.zip"):
        raise PackageError("Give the Amethyst ZIP (its name ends in -amm.zip).")
    out = pathlib.Path(out or amm_zip.with_name(amm_zip.name[: -len("-amm.zip")] + "-proton.zip"))

    prism = pathlib.Path(prism_dll).read_bytes()
    machine, exports = pe_exports(prism)
    if machine != 0x14C:
        raise PackageError("PRISM_DLL is not a 32-bit (x86) Windows DLL. FF8 Remastered is a 32-bit game.")
    missing = [name for name in PRISM_EXPORTS if name not in exports]
    if missing:
        raise PackageError("PRISM_DLL lacks exports the mod uses: " + ", ".join(missing))
    notices = prism_notices(prism_source)
    runtime = dotnet_runtime(dotnet_zip)
    starter = starter_files(starter_dir)

    with zipfile.ZipFile(amm_zip) as source:
        spec = json.loads(source.read("manifest.json").decode("utf-8-sig"))
        if spec.get("gameId") != "final-fantasy-viii-remastered" or not spec.get("modVersion"):
            raise PackageError("This is not a Whispers of Balamb AMM ZIP.")
        files = {}
        for entry in source.infolist():
            if entry.is_dir() or not entry.filename.startswith("files/"):
                continue
            path = entry.filename[len("files/"):]
            if path in LEFT_OUT or path.startswith(LEFT_OUT[1]) or path.startswith(PRISM_NOTICES):
                continue
            files[path] = source.read(entry)
    for path in REQUIRED:
        if path not in files:
            raise PackageError(f"The AMM ZIP lacks {path}.")
    for path, marker in MARKERS.items():
        if marker not in files[path]:
            raise PackageError(f"{path} in this ZIP predates Linux support. Build the release from a source with packaging/linux.")
    if any(files[t] == prism for t in PRISM_TARGETS):
        raise PackageError("PRISM_DLL is the Prism already in the Windows packages. Give a Prism 1.0 (or newer) x86 build.")
    if PROFILE in files:
        raise PackageError("The AMM ZIP unexpectedly carries a Reloaded II profile.")

    mod_id = json.loads(files["Reloaded-II/Mods/ff8.accessibility.field/ModConfig.json"].decode("utf-8-sig"))["ModId"]
    files.update({t: prism for t in PRISM_TARGETS})
    files.update({PRISM_NOTICES + name: data for name, data in notices.items()})
    files.update({RUNTIME + name: data for name, data in runtime.items()})
    files.update({"WhispersOfBalamb/notices/DotNet/" + name: runtime[name] for name in DOTNET_NOTICES})
    files.update(starter)
    files[PROFILE] = profile(mod_id)
    files["WhispersOfBalamb/LINUX.md"] = (REPO / "LINUX.md").read_bytes()

    for path in files:
        lower = path.lower()
        if lower.endswith(".exe") and path != STARTER:
            raise PackageError(f"Unexpected program in the package: {path}")
        if lower.endswith((".dat", ".zzz", ".sav", ".pdb", ".log")):
            raise PackageError(f"Unexpected file in the package: {path}")

    paths = sorted(files, key=str.lower)
    if len({p.lower() for p in paths}) != len(paths):
        raise PackageError("Two package files differ only in letter case.")
    manifest = {
        "gameId": spec["gameId"],
        "pluginId": spec["pluginId"],
        "modVersion": spec["modVersion"],
        "targetPlatform": "proton",
        "protonLaunch": {
            "steamAppId": STEAM_APP_ID,
            "gameDisplayName": STEAM_NAME,
            "gameExecutable": STEAM_EXECUTABLE,
            "launchMode": "replaceExecutable",
            "launcherPath": STARTER,
            "wineDllOverrides": ["dinput8=n,b"],
        },
        "installActions": [{"type": "copyFile", "source": p, "target": p} for p in paths],
        "dependencies": [],
        "verify": [{"type": "hashEquals", "path": p, "sha256": sha256(files[p])} for p in paths],
    }
    with zipfile.ZipFile(out, "x", zipfile.ZIP_DEFLATED, compresslevel=6) as target:
        add(target, "manifest.json", json.dumps(manifest, indent=2).encode("utf-8"))
        for path in paths:
            add(target, "files/" + path, files[path])

    with zipfile.ZipFile(out) as check:
        if check.testzip() is not None:
            raise PackageError("The written ZIP is damaged.")
        for rule in manifest["verify"]:
            if sha256(check.read("files/" + rule["path"])) != rule["sha256"]:
                raise PackageError("A written file differs: " + rule["path"])
    return out, manifest, sha256(prism)


def main(argv):
    if len(argv) not in (6, 7):
        sys.exit(__doc__)
    try:
        out, manifest, prism_hash = build(*argv[1:])
    except PackageError as error:
        sys.exit(str(error))
    print(f"Prism x86 used: SHA-256 {prism_hash}")
    print(f"{out.name}: {len(manifest['installActions'])} files, version {manifest['modVersion']}")
    print(f"{out.name} SHA-256 {hashlib.sha256(out.read_bytes()).hexdigest()}")
    print("Catalog: add it to this release as linuxPackage with targetPlatform \"proton\".")


if __name__ == "__main__":
    main(sys.argv)
