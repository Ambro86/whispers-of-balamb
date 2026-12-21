#!/usr/bin/env python3
"""Install or remove Whispers of Balamb on Linux (Steam with Proton).

Run it from the extracted Linux ZIP, outside the game folder:

  python3 install-linux.py status        [--game DIR]
  python3 install-linux.py install-dotnet [--game DIR] [--yes]
  python3 install-linux.py install       [--game DIR] [--yes]
  python3 install-linux.py remove        [--game DIR] [--yes]

This is the Linux counterpart of Setup.ps1 and Prepare.ps1, which need Windows PowerShell.
It makes the same checks and writes the same files:

- the game must be Steam build 8131267 (the same FFVIII.exe and FFVIII_EFIGS.dll hashes);
- the original Steam launcher is patched with the package's Build/Ff8.Launcher.Patch.dll,
  run by a Linux `dotnet` (.NET 9 or newer), and the result must have the expected hash;
- the Reloaded II profile names the game the way Wine sees it (for example
  S:\\steamapps\\common\\...), because the field host compares that path exactly;
- the receipt and backups go to WhispersOfBalamb/Standalone/, in the same format as the
  Windows ZIP's setup, so `remove` restores exactly what was there before.

`install-dotnet` puts Microsoft's x86 .NET 9 runtime into the game's Proton prefix; the game
needs it on Linux as on Windows. The launcher runs on Proton's Wine Mono, so .NET Framework
4.8 is not installed. Speech also needs a screen reader that answers NVDA's controller
interface inside the prefix; see LINUX.md. Only Python 3's standard library is used.
"""
import argparse
import glob
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import urllib.request

APP_ID = "1026680"
GAME_DIR_NAME = "FINAL FANTASY VIII Remastered"
MOD_ID = "ff8.accessibility.field"
PROFILE = "Reloaded-II/Apps/ffviii.exe/AppConfig.json"
LAUNCHER = "FFVIII_LAUNCHER.exe"
STATE = "WhispersOfBalamb/Standalone"
RECEIPT = STATE + "/installed.json"

# The same values as Prepare.ps1.
GAME_BUILD = {
    "FFVIII.exe": "D91B873C7A16B1C7DB1100CFD039D8D921F4D3632E6DD94EF0BA3913E1B18C9B",
    "FFVIII_EFIGS.dll": "B0097E4EDD96FA2C32745B04328939EB8D182C2E89121D51405BC486B13F9108",
}
STOCK_LAUNCHER = "0527A368C9CC893671FA841DC521BB399078B2F951F4D8BA94C1702B879377FD"
PATCHED_LAUNCHER = "A72BD44EA198DFE45460DBD3D58298CC2D874A7950E34E0B01211B7976613051"

# The runtime packaging/game.json gives Amethyst. Microsoft's release metadata
# (release-metadata/9.0/releases.json) lists the SHA-512; game.json pins the SHA-256.
DOTNET_URL = "https://builds.dotnet.microsoft.com/dotnet/Runtime/9.0.23/dotnet-runtime-9.0.23-win-x86.exe"
DOTNET_SHA256 = "5eddbb8ede5f3839048304d1c927ee9f5c89a92377ac236b7bf0ec28554ab2f4"
DOTNET_SHA512 = (
    "7fb0ba3da68e36aac3c2d9e6640cbb0b338fa03b28fad49ae2d29c50586ccda0"
    "752b42675ad605aa27ffa00b24b6b640c9699d54689d1505258885832894d6e3"
)

STEAM_ROOTS = (
    "~/.local/share/Steam",
    "~/.steam/steam",
    "~/.steam/root",
    "~/.var/app/com.valvesoftware.Steam/.local/share/Steam",  # Flatpak Steam
)


class SetupError(Exception):
    pass


# ---------------------------------------------------------------------------- helpers


def digest(path, algorithm="sha256"):
    """Uppercase hex digest like PowerShell's, or '' when the file does not exist."""
    if not os.path.isfile(path):
        return ""
    h = hashlib.new(algorithm)
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest().upper()


def windows_key_to_relative(key):
    """Inventory and receipt keys use backslashes; refuse anything that could escape the game."""
    parts = key.split("\\")
    if not key or key.startswith("\\") or ":" in key or "/" in key or any(p in ("", ".", "..") for p in parts):
        raise SetupError(f"Invalid package path {key}")
    return "/".join(parts)


def game_path(game, relative):
    """Path inside the game folder. Like Prepare.ps1, refuse a symlinked destination."""
    cursor = game
    for part in relative.split("/"):
        cursor = os.path.join(cursor, part)
        if os.path.islink(cursor):
            raise SetupError(f"Refusing a linked destination at {cursor}")
    return cursor


def write_atomically(source, destination):
    os.makedirs(os.path.dirname(destination), exist_ok=True)
    pending = destination + ".whispers-pending"
    shutil.copyfile(source, pending)
    os.replace(pending, destination)


def confirm(question, assume_yes):
    if assume_yes:
        return True
    try:
        return input(question + " Type y and press Enter to continue: ").strip().lower() in ("y", "yes")
    except EOFError:
        return False


def remove_empty_parents(path, stop):
    directory = os.path.dirname(path)
    while directory != stop and directory.startswith(stop + os.sep) and os.path.isdir(directory):
        if os.listdir(directory):
            break
        os.rmdir(directory)
        directory = os.path.dirname(directory)


# ---------------------------------------------------------------------------- Steam and Proton


def parse_library_folders(text):
    """Library paths from Steam's libraryfolders.vdf."""
    return [m.group(1).replace("\\\\", "\\") for m in re.finditer(r'^\s*"path"\s*"([^"]+)"', text, re.M)]


def steam_libraries():
    seen = []
    for root in STEAM_ROOTS:
        root = os.path.realpath(os.path.expanduser(root))
        vdf = os.path.join(root, "steamapps", "libraryfolders.vdf")
        candidates = [root]
        if os.path.isfile(vdf):
            with open(vdf, encoding="utf-8", errors="replace") as f:
                candidates += parse_library_folders(f.read())
        for library in candidates:
            library = os.path.realpath(library)
            if os.path.isdir(os.path.join(library, "steamapps")) and library not in seen:
                seen.append(library)
    return seen


def find_game(explicit):
    if explicit:
        game = os.path.realpath(os.path.expanduser(explicit))
    else:
        found = [
            os.path.join(lib, "steamapps", "common", GAME_DIR_NAME)
            for lib in steam_libraries()
            if os.path.isfile(os.path.join(lib, "steamapps", "common", GAME_DIR_NAME, "FFVIII.exe"))
        ]
        if not found:
            raise SetupError("Final Fantasy VIII Remastered was not found in your Steam libraries. Pass --game with its folder.")
        if len(found) > 1:
            raise SetupError("More than one copy was found. Pass --game with the one to use: " + "; ".join(found))
        game = os.path.realpath(found[0])
    if not os.path.isfile(os.path.join(game, "FFVIII.exe")):
        raise SetupError(f"{game} does not contain FFVIII.exe. Choose the game folder.")
    return game


def compatdata_for(game, explicit_prefix=None):
    """The game's Proton data folder: steamapps/compatdata/1026680 in the game's own library."""
    if explicit_prefix:
        prefix = os.path.realpath(os.path.expanduser(explicit_prefix))
        return os.path.dirname(prefix) if os.path.basename(prefix) == "pfx" else prefix
    steamapps = os.path.dirname(os.path.dirname(game))
    return os.path.join(steamapps, "compatdata", APP_ID)


def proton_of(compatdata):
    """The Proton folder that last ran this prefix (Proton records its paths in config_info)."""
    try:
        with open(os.path.join(compatdata, "config_info"), encoding="utf-8") as f:
            lines = f.read().splitlines()
    except OSError:
        return None
    for line in lines[1:]:
        if "/files/" in line:
            proton = line.split("/files/")[0]
            if os.path.isfile(os.path.join(proton, "proton")):
                return proton
    return None


def wine_path(prefix, unix_path):
    """The DOS path Wine gives a Linux path in this prefix.

    Wine uses the deepest drive whose root contains the path. Proton maps S: to the Steam
    library that holds the game (its "gamedrive" option), so a game started from Steam runs as
    S:\\steamapps\\common\\...; Z: (the whole file system) is only the fallback. The field host
    compares the profile's AppLocation with the running executable's path, so it has to match.
    """
    target = os.path.realpath(unix_path)
    best = None
    devices = os.path.join(prefix, "dosdevices")
    for name in sorted(os.listdir(devices)) if os.path.isdir(devices) else []:
        if not re.fullmatch(r"[a-z]:", name):
            continue
        root = os.path.realpath(os.path.join(devices, name))
        if target == root or target.startswith(root.rstrip("/") + "/"):
            depth = len(root.rstrip("/"))
            if best is None or depth > best[0]:
                best = (depth, name, root.rstrip("/"))
    if best is None:
        raise SetupError(f"No Wine drive in {devices} contains {target}. Start the game once from Steam, then quit, and run this again.")
    _, letter, root = best
    rest = target[len(root):].lstrip("/")
    return letter.upper() + "\\" + rest.replace("/", "\\")


def dotnet_x86_installed(prefix):
    dotnet = os.path.join(prefix, "drive_c", "Program Files (x86)", "dotnet")
    return (
        os.path.isfile(os.path.join(dotnet, "dotnet.exe"))
        and bool(glob.glob(os.path.join(glob.escape(dotnet), "host", "fxr", "9.*", "hostfxr.dll")))
        and bool(glob.glob(os.path.join(glob.escape(dotnet), "shared", "Microsoft.NETCore.App", "9.*", "coreclr.dll")))
    )


def linda_prepared(prefix):
    """Files `linda --setup-wine` stages: its programs and the 32-bit NVDA controller client."""
    return os.path.isdir(os.path.join(prefix, "drive_c", "Program Files", "Linda")) and os.path.isfile(
        os.path.join(prefix, "drive_c", "windows", "syswow64", "nvdaControllerClient.dll")
    )


def launch_option():
    runtime = f"/run/user/{os.getuid()}"
    return (
        f'WINEDLLOVERRIDES="dinput8=n,b" WINE_HOST_XDG_RUNTIME_DIR={runtime} '
        f"PRESSURE_VESSEL_FILESYSTEMS_RO={runtime}/linda %command%"
    )


def game_running():
    """True if FFVIII.exe or its launcher runs. Wine puts the Windows program path first in a
    process's command line, so only that first word is compared (not, say, a shell or editor
    whose arguments happen to mention the file)."""
    for cmdline in glob.glob("/proc/[0-9]*/cmdline"):
        try:
            with open(cmdline, "rb") as f:
                program = f.read().split(b"\0", 1)[0].decode("utf-8", "replace")
        except OSError:
            continue
        if re.split(r"[\\/]", program)[-1].lower() in ("ffviii.exe", "ffviii_launcher.exe"):
            return True
    return False


# ---------------------------------------------------------------------------- the package


class Package:
    def __init__(self, folder):
        self.folder = os.path.realpath(folder)
        self.files = os.path.join(self.folder, "files")
        inventory_path = os.path.join(self.files, "Build", "Inventory.json")
        if not os.path.isfile(inventory_path):
            raise SetupError(f"{self.folder} is not an extracted Whispers of Balamb package (files/Build/Inventory.json is missing).")
        with open(inventory_path, encoding="utf-8-sig") as f:
            self.inventory = json.load(f)
        self.version = "unknown"
        readme = os.path.join(self.files, "WhispersOfBalamb", "README.md")
        if os.path.isfile(readme):
            with open(readme, encoding="utf-8") as f:
                m = re.search(r"Version (\S+)", f.read(2000))
            self.version = m.group(1) if m else self.version

    def verify(self):
        for key, expected in self.inventory.items():
            if digest(os.path.join(self.files, windows_key_to_relative(key))) != expected.upper():
                raise SetupError(f"Damaged package file {key}. Extract the ZIP again.")

    def runtime_keys(self):
        """Inventory entries that are installed (Build\\ holds setup tools only)."""
        return [k for k in self.inventory if not k.startswith("Build\\")]


def read_receipt(game):
    path = game_path(game, RECEIPT)
    if not os.path.isfile(path):
        return {}
    with open(path, encoding="utf-8-sig") as f:
        rows = json.load(f)
    if isinstance(rows, dict):  # PowerShell writes a single row as an object
        rows = [rows]
    return {row["Path"]: row for row in rows}


def make_profile(game_exe_windows, game_windows):
    # The same fields and order as Prepare.ps1.
    return {
        "AppId": "ffviii.exe",
        "AppName": "Final Fantasy VIII Remastered",
        "AppLocation": game_exe_windows,
        "AppArguments": "",
        "AppIcon": "",
        "AutoInject": False,
        "EnabledMods": [MOD_ID],
        "WorkingDirectory": game_windows,
        "PluginData": {},
        "SortedMods": [MOD_ID],
        "PreserveDisabledModOrder": True,
        "DontInject": False,
        "IsMsStore": False,
    }


def find_dotnet():
    candidates = [shutil.which("dotnet")]
    if os.environ.get("DOTNET_ROOT"):
        candidates.insert(0, os.path.join(os.environ["DOTNET_ROOT"], "dotnet"))
    for candidate in candidates:
        if candidate and os.path.isfile(candidate):
            return candidate
    raise SetupError(
        "The launcher is patched with .NET. Install your distribution's .NET runtime "
        "(version 9 or newer, package dotnet-runtime) and run this again."
    )


def patch_launcher(package, original, output):
    """Runs the package's launcher patcher, exactly as Prepare.ps1 does, with Linux .NET."""
    config = os.path.join(package.files, "Reloaded-II", "Loader", "X86", "Reloaded.Mod.Loader.runtimeconfig.json")
    command = [
        find_dotnet(),
        "exec",
        "--runtimeconfig",
        config,
        os.path.join(package.files, "Build", "Ff8.Launcher.Patch.dll"),
        original,
        os.path.join(package.files, "Ff8.Launcher.Accessibility.dll"),
        output,
    ]
    result = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
    if result.returncode != 0 or digest(output) != PATCHED_LAUNCHER:
        raise SetupError("Launcher patch verification failed. No game files were changed.\n" + result.stdout.strip())


# ---------------------------------------------------------------------------- commands


def check_game(game, package_folder):
    if game == package_folder or package_folder.startswith(game + os.sep):
        raise SetupError("Extract the ZIP outside the game folder and run this again.")
    if game_running():
        raise SetupError("Close Final Fantasy VIII Remastered and its launcher, then try again.")
    for name, expected in GAME_BUILD.items():
        if digest(game_path(game, name)) != expected:
            raise SetupError(
                "Choose the Steam installation with the shared English, French, German, Italian and "
                "Spanish engine of Final Fantasy VIII Remastered, build 8131267. This copy is missing or unsupported."
            )


def install(args):
    package = Package(args.package)
    game = find_game(args.game)
    compatdata = compatdata_for(game, args.prefix)
    prefix = os.path.join(compatdata, "pfx")
    print(f"Game: {game}")
    check_game(game, package.folder)
    if not os.path.isdir(os.path.join(prefix, "drive_c")):
        raise SetupError(f"The game's Proton prefix {prefix} does not exist yet. Start the game once from Steam, quit, and run this again.")
    if not dotnet_x86_installed(prefix):
        raise SetupError("The x86 .NET 9 runtime is missing from the game's Proton prefix. Run: python3 install-linux.py install-dotnet")

    prior = read_receipt(game)
    if not prior and os.path.isdir(game_path(game, STATE)):
        raise SetupError(f"An old recovery folder exists. Preserve it before continuing: {game_path(game, STATE)}")
    package.verify()

    # The planned files: every runtime inventory entry, plus the profile and the patched launcher.
    plan_keys = package.runtime_keys() + ["Reloaded-II\\Apps\\ffviii.exe\\AppConfig.json", "FFVIII_LAUNCHER.exe"]
    if prior and set(prior) != set(plan_keys):
        raise SetupError("The previous file list has changed. Run remove with the version you installed, then install this one.")

    # Like Prepare.ps1: refuse files another installation owns.
    for key in package.runtime_keys():
        target = game_path(game, windows_key_to_relative(key))
        current = digest(target)
        if current and current != package.inventory[key].upper() and prior.get(key, {}).get("Hash", "").upper() != current:
            raise SetupError(f"Another installation owns {key}. Back it up and resolve the conflict first.")

    launcher = game_path(game, LAUNCHER)
    original = launcher
    if digest(launcher) == PATCHED_LAUNCHER and prior.get("FFVIII_LAUNCHER.exe", {}).get("Hash", "").upper() == PATCHED_LAUNCHER:
        original = game_path(game, STATE + "/original/" + LAUNCHER)
    if digest(original) != STOCK_LAUNCHER:
        raise SetupError("The original Steam launcher is missing or modified. Verify the game files in Steam, then try again.")

    game_exe_windows = wine_path(prefix, os.path.join(game, "FFVIII.exe"))
    game_windows = wine_path(prefix, game)
    print(f"Wine sees the game as {game_exe_windows}")

    with tempfile.TemporaryDirectory(prefix="whispers-") as work:
        staged_launcher = os.path.join(work, "Launcher.local")
        staged_profile = os.path.join(work, "Profile.local")
        profile_target = game_path(game, PROFILE)
        if os.path.isfile(profile_target):
            with open(profile_target, encoding="utf-8-sig") as f:
                existing = json.load(f)
            if existing.get("AppLocation", "").lower() != game_exe_windows.lower() or MOD_ID not in existing.get("EnabledMods", []):
                raise SetupError("This Reloaded II profile belongs to a different installation: " + profile_target)
            shutil.copyfile(profile_target, staged_profile)
        else:
            with open(staged_profile, "w", encoding="utf-8", newline="\r\n") as f:
                json.dump(make_profile(game_exe_windows, game_windows), f, indent=2)
        patch_launcher(package, original, staged_launcher)

        sources = {k: os.path.join(package.files, windows_key_to_relative(k)) for k in package.runtime_keys()}
        sources["Reloaded-II\\Apps\\ffviii.exe\\AppConfig.json"] = staged_profile
        sources["FFVIII_LAUNCHER.exe"] = staged_launcher

        plan = []
        for key in plan_keys:
            relative = windows_key_to_relative(key)
            dest = game_path(game, relative)
            backup = game_path(game, STATE + "/original/" + relative)
            before = digest(dest)
            if key in prior:
                if before != prior[key]["Hash"].upper():
                    raise SetupError(f"Modified file preserved. Check {key} before continuing.")
                original_hash = (prior[key].get("Original") or "").upper()
                if digest(backup) != original_hash:
                    raise SetupError(f"Backup mismatch for {key}")
            else:
                original_hash = before
            plan.append({"key": key, "dest": dest, "backup": backup, "before": before, "original": original_hash, "source": sources[key], "after": digest(sources[key])})

        if not confirm(f"Install Whispers of Balamb {package.version} into {game}?", args.yes):
            raise SetupError("Nothing was changed.")

        changed, created = [], []
        undo = os.path.join(work, "undo")
        try:
            if not prior:
                for row in plan:
                    if row["before"]:
                        write_atomically(row["dest"], row["backup"])
                        created.append(row["backup"])
                        if digest(row["backup"]) != row["before"]:
                            raise SetupError(f"Backup failed for {row['key']}")
            for row in plan:
                if row["before"] == row["after"]:
                    continue
                if digest(row["dest"]) != row["before"]:
                    raise SetupError(f"Changed during setup: {row['key']}")
                if row["before"]:
                    write_atomically(row["dest"], os.path.join(undo, windows_key_to_relative(row["key"])))
                write_atomically(row["source"], row["dest"])
                changed.append(row)
                if digest(row["dest"]) != row["after"]:
                    raise SetupError(f"Could not verify {row['key']}")
            receipt = [{"Path": r["key"], "Original": r["original"], "Hash": r["after"]} for r in plan]
            staged_receipt = os.path.join(work, "receipt.json")
            with open(staged_receipt, "w", encoding="utf-8") as f:
                json.dump(receipt, f, indent=2)
            write_atomically(staged_receipt, game_path(game, RECEIPT))
        except BaseException:
            for row in reversed(changed):
                if row["before"]:
                    write_atomically(os.path.join(undo, windows_key_to_relative(row["key"])), row["dest"])
                else:
                    os.remove(row["dest"])
                    remove_empty_parents(row["dest"], game)
            for copy in created:
                os.remove(copy)
                remove_empty_parents(copy, game)
            raise

    print(f"Whispers of Balamb {package.version} installed: {len(plan)} files checked, {len(changed)} written.")
    print_next_steps(prefix)


def remove(args):
    game = find_game(args.game)
    if game_running():
        raise SetupError("Close Final Fantasy VIII Remastered and its launcher, then try again.")
    prior = read_receipt(game)
    if not prior:
        raise SetupError(f"No installation by this script (or by the Windows ZIP's Install.cmd) was found in {game}.")
    rows = []
    for key, row in prior.items():
        relative = windows_key_to_relative(key)
        dest, backup = game_path(game, relative), game_path(game, STATE + "/original/" + relative)
        if digest(dest) != row["Hash"].upper():
            raise SetupError(f"Modified file preserved. Check {key} before continuing.")
        original = (row.get("Original") or "").upper()
        if original and digest(backup) != original:
            raise SetupError(f"Backup mismatch for {key}")
        rows.append((dest, backup, original))
    if not confirm(f"Remove Whispers of Balamb from {game} and restore the original files?", args.yes):
        raise SetupError("Nothing was changed.")
    for dest, backup, original in rows:
        if original:
            write_atomically(backup, dest)
        elif os.path.exists(dest):
            os.remove(dest)
    os.remove(game_path(game, RECEIPT))
    for dest, backup, original in rows:
        if original and os.path.isfile(backup):
            os.remove(backup)
        remove_empty_parents(backup, game)
        remove_empty_parents(dest, game)
    print("Whispers of Balamb removed. The original files have been restored.")
    print("The x86 .NET runtime and Linda's setup stay in the game's Proton prefix; remove the Steam launch option yourself.")


def install_dotnet(args):
    game = find_game(args.game)
    compatdata = compatdata_for(game, args.prefix)
    prefix = os.path.join(compatdata, "pfx")
    if dotnet_x86_installed(prefix):
        print("The x86 .NET 9 runtime is already in the game's Proton prefix.")
        return
    if not os.path.isdir(os.path.join(prefix, "drive_c")):
        raise SetupError(f"The game's Proton prefix {prefix} does not exist yet. Start the game once from Steam, quit, and run this again.")
    if game_running():
        raise SetupError("Close Final Fantasy VIII Remastered and its launcher, then try again.")
    proton = args.proton or proton_of(compatdata)
    if not proton or not os.path.isfile(os.path.join(proton, "proton")):
        raise SetupError("Could not tell which Proton runs the game. Pass --proton with its folder (the one containing the file 'proton').")
    steam = next((os.path.realpath(os.path.expanduser(r)) for r in STEAM_ROOTS if os.path.isdir(os.path.expanduser(r))), None)
    if not steam:
        raise SetupError("Steam's folder was not found.")

    cache = os.path.join(os.environ.get("XDG_CACHE_HOME", os.path.expanduser("~/.cache")), "whispers-of-balamb")
    installer = os.path.join(cache, os.path.basename(DOTNET_URL))
    if digest(installer) != DOTNET_SHA256.upper():
        os.makedirs(cache, exist_ok=True)
        print(f"Downloading {DOTNET_URL}")
        with urllib.request.urlopen(DOTNET_URL) as response, open(installer + ".part", "wb") as f:
            shutil.copyfileobj(response, f)
        os.replace(installer + ".part", installer)
    if digest(installer) != DOTNET_SHA256.upper() or digest(installer, "sha512") != DOTNET_SHA512.upper():
        os.remove(installer)
        raise SetupError("The downloaded .NET installer does not match Microsoft's published checksum. It was deleted.")

    if not confirm(f"Install Microsoft's x86 .NET 9.0.23 runtime into {prefix} with {os.path.basename(proton)}?", args.yes):
        raise SetupError("Nothing was changed.")
    env = dict(os.environ, STEAM_COMPAT_DATA_PATH=compatdata, STEAM_COMPAT_CLIENT_INSTALL_PATH=steam, SteamAppId=APP_ID, SteamGameId=APP_ID)
    result = subprocess.run([os.path.join(proton, "proton"), "run", installer, "/install", "/quiet", "/norestart"], env=env)
    if not dotnet_x86_installed(prefix):
        raise SetupError(f"The .NET installer finished with code {result.returncode}, but the runtime is not in the prefix.")
    print("The x86 .NET 9 runtime is installed in the game's Proton prefix.")


def print_next_steps(prefix):
    print()
    print("Before you play:")
    if not linda_prepared(prefix):
        print(f"- Set up Linda's NVDA services in the game's prefix (once): linda --setup-wine --wine-prefix \"{prefix}\"")
    print("- In Steam, open the game's Properties, General, Launch Options, and enter:")
    print("  " + launch_option())
    print("See LINUX.md for what each part does.")


def status(args):
    package = None
    try:
        package = Package(args.package)
    except SetupError:
        pass
    game = find_game(args.game)
    compatdata = compatdata_for(game, args.prefix)
    prefix = os.path.join(compatdata, "pfx")
    print(f"Game folder: {game}")
    build = all(digest(os.path.join(game, n)) == h for n, h in GAME_BUILD.items())
    print(f"Supported game build 8131267: {'yes' if build else 'no'}")
    print(f"Proton prefix: {prefix} ({'present' if os.path.isdir(os.path.join(prefix, 'drive_c')) else 'missing, start the game once'})")
    print(f"Proton used last: {proton_of(compatdata) or 'unknown'}")
    print(f"x86 .NET 9 runtime in the prefix: {'yes' if dotnet_x86_installed(prefix) else 'no'}")
    print(f"Linda's NVDA services set up in the prefix: {'yes' if linda_prepared(prefix) else 'no'}")
    try:
        print(f"Wine path of the game: {wine_path(prefix, os.path.join(game, 'FFVIII.exe'))}")
    except SetupError as error:
        print(f"Wine path of the game: unknown ({error})")
    receipt = read_receipt(game)
    print(f"Installed by this script or Install.cmd: {'yes, ' + str(len(receipt)) + ' files' if receipt else 'no'}")
    if package:
        print(f"Package here: Whispers of Balamb {package.version}")
    print("Steam launch option: " + launch_option())


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("command", choices=("status", "install", "remove", "install-dotnet"))
    parser.add_argument("--game", help="the game folder (default: found in your Steam libraries)")
    parser.add_argument("--prefix", help="the game's Proton prefix (default: steamapps/compatdata/1026680/pfx next to the game)")
    parser.add_argument("--proton", help="install-dotnet only: the Proton folder to use (default: the one that last ran the game)")
    parser.add_argument("--package", default=os.path.dirname(os.path.abspath(__file__)), help="the extracted package (default: this script's folder)")
    parser.add_argument("--yes", action="store_true", help="do not ask before changing anything")
    args = parser.parse_args(argv)
    try:
        {"status": status, "install": install, "remove": remove, "install-dotnet": install_dotnet}[args.command](args)
    except SetupError as error:
        print(error, file=sys.stderr)
        return 1
    except OSError as error:
        # install undoes its own writes before this point; nothing is left half-installed.
        print(f"Stopped: {error}. Any files written by this run were put back.", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
