#!/usr/bin/env python3
"""Build the Linux ZIP of a release from its Windows ZIP. The Windows ZIP is not changed.

  python packaging/linux/make-linux-package.py WINDOWS.zip PRISM_DLL PRISM_SOURCE [OUT.zip]

WINDOWS.zip    the finished ...-beta-windows.zip (built by Finalize.py from this source or newer).
PRISM_DLL      a 32-bit (x86) prism.dll from Prism 1.0 or newer that you built yourself. Prism
               publishes no 32-bit Windows builds.
PRISM_SOURCE   the Prism source checkout it was built from; its LICENSE, NOTICE and LICENSES/
               replace Prism 0.18.0's notices in the package (MPL-2.0 asks for them).
OUT.zip        default: the Windows ZIP's name with "-windows.zip" replaced by "-linux.zip".

Why a separate Linux ZIP: FF8 Remastered is 32-bit, and under Proton the only Prism route to a
Linux screen reader is NVDA's controller interface served inside the Wine prefix (Linda). Prism
0.18 cannot use it under Wine (Wine stubs RpcMgmtInqIfIds); Prism 1.0 probes the interface
instead. Prism 1.0 is still a pre-release and has not been tested on Windows with this mod, so
Windows players keep the Windows ZIP and its Prism 0.18.0 until that is done.

Changes compared with the Windows ZIP:
- prism.dll in FF8LauncherAccess/ and in the field mod folder is the given Prism 1.0 x86 build;
- WhispersOfBalamb/notices/Prism/ holds that Prism's notices;
- files/Build/Inventory.json carries the new hashes, so install-linux.py can verify them;
- install-linux.py and LINUX.md are added at the top; Install.cmd, Restore.cmd and Setup.ps1
  (Windows PowerShell) are left out so nobody installs the test Prism on Windows by mistake.
"""
import hashlib
import json
import os
import pathlib
import struct
import sys
import zipfile

HERE = pathlib.Path(__file__).resolve().parent
REPO = HERE.parent.parent
PRISM_TARGETS = ("FF8LauncherAccess/prism.dll", "Reloaded-II/Mods/ff8.accessibility.field/prism.dll")
NOTICES = "WhispersOfBalamb/notices/Prism/"
WINDOWS_ONLY = {"Install.cmd", "Restore.cmd", "Setup.ps1"}
# Every Prism function PrismNativeSpeaker binds.
PRISM_EXPORTS = (
    "prism_config_init", "prism_init", "prism_shutdown", "prism_registry_create_best",
    "prism_registry_create", "prism_backend_name", "prism_backend_output", "prism_backend_stop",
    "prism_backend_free", "prism_error_string", "prism_backend_get_features", "prism_backend_initialize",
)
# Log text that exists only in mod builds whose PrismConfig matches Prism 1.0 (version 4).
# An older build next to Prism 1.0 would let prism_config_init write past its 32-byte struct.
LINUX_READY_MARKER = "Wine detected: Prism speaks through ".encode("utf-16-le")
MOD_ASSEMBLIES = ("Ff8.Launcher.Accessibility.dll", "Reloaded-II/Mods/ff8.accessibility.field/Ff8.Accessibility.Reloaded.dll")


def sha256(data):
    return hashlib.sha256(data).hexdigest().upper()


def pe_exports(data):
    """Machine type and exported names of a PE file (enough to recognise a 32-bit prism.dll)."""
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe:pe + 4] != b"PE\0\0":
        raise ValueError("not a PE file")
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
        raise ValueError("bad RVA")

    names = set()
    if export_rva:
        directory = offset(export_rva)
        count = struct.unpack_from("<I", data, directory + 24)[0]  # NumberOfNames
        names_rva = struct.unpack_from("<I", data, directory + 32)[0]  # AddressOfNames
        for i in range(count):
            start = offset(struct.unpack_from("<I", data, offset(names_rva) + 4 * i)[0])
            names.add(data[start:data.index(b"\0", start)].decode("ascii"))
    return machine, names


def prism_notices(source):
    source = pathlib.Path(source)
    wanted = [source / "LICENSE", source / "NOTICE"] + sorted(p for p in (source / "LICENSES").rglob("*") if p.is_file())
    missing = [str(p) for p in wanted[:2] if not p.is_file()]
    if missing or not (source / "LICENSES").is_dir():
        sys.exit(f"{source} is not a Prism source checkout (LICENSE, NOTICE and LICENSES/ are needed).")
    return {p.relative_to(source).as_posix(): p.read_bytes() for p in wanted}


def add(target, name, data, mode=0o644):
    entry = zipfile.ZipInfo(name, (2026, 1, 1, 0, 0, 0))
    entry.external_attr = (0o100000 | mode) << 16
    target.writestr(entry, data, zipfile.ZIP_DEFLATED)


def main(windows_zip, prism_dll, prism_source, out=None):
    windows_zip = pathlib.Path(windows_zip)
    if not windows_zip.name.endswith("-windows.zip"):
        sys.exit("Give the Windows ZIP (its name ends in -windows.zip).")
    out = pathlib.Path(out or windows_zip.with_name(windows_zip.name[: -len("-windows.zip")] + "-linux.zip"))
    prism = pathlib.Path(prism_dll).read_bytes()
    machine, exports = pe_exports(prism)
    if machine != 0x14C:
        sys.exit("PRISM_DLL is not a 32-bit (x86) Windows DLL. FF8 Remastered is a 32-bit game.")
    missing = [name for name in PRISM_EXPORTS if name not in exports]
    if missing:
        sys.exit("PRISM_DLL lacks exports the mod uses: " + ", ".join(missing))
    notices = prism_notices(prism_source)

    with zipfile.ZipFile(windows_zip) as source:
        names = source.namelist()
        inventory_name = "files/Build/Inventory.json"
        if inventory_name not in names or any("files/" + t not in names for t in PRISM_TARGETS):
            sys.exit("This is not a Whispers of Balamb Windows ZIP.")
        for assembly in MOD_ASSEMBLIES:
            if LINUX_READY_MARKER not in source.read("files/" + assembly):
                sys.exit(f"{assembly} in this ZIP predates Linux support. Build the release from a source with packaging/linux.")
        inventory = json.loads(source.read(inventory_name).decode("utf-8-sig"))
        if any(source.read("files/" + t) == prism for t in PRISM_TARGETS):
            sys.exit("PRISM_DLL is the Prism already in the Windows ZIP. Give a Prism 1.0 (or newer) x86 build.")

        replaced = {t: prism for t in PRISM_TARGETS}
        replaced.update({NOTICES + name: data for name, data in notices.items()})
        old_notices = {k for k in inventory if k.replace("\\", "/").startswith(NOTICES)}
        updated = {}
        for key, value in inventory.items():
            if key in old_notices:
                continue
            path = key.replace("\\", "/")
            updated[key] = sha256(replaced[path]) if path in replaced else value
        for path, data in replaced.items():
            updated.setdefault(path.replace("/", "\\"), sha256(data))
        updated = dict(sorted(updated.items(), key=lambda kv: kv[0].lower()))

        written = 0
        with zipfile.ZipFile(out, "x", zipfile.ZIP_DEFLATED, compresslevel=6) as target:
            for entry in source.infolist():
                name = entry.filename
                if name in WINDOWS_ONLY or name == inventory_name:
                    continue
                if name.startswith("files/"):
                    path = name[len("files/"):]
                    if path.startswith(NOTICES):
                        continue
                    if path in replaced:
                        add(target, name, replaced[path])
                        written += 1
                        continue
                target.writestr(entry, source.read(entry))
            for path, data in replaced.items():
                if path.startswith(NOTICES):
                    add(target, "files/" + path, data)
                    written += 1
            add(target, inventory_name, json.dumps(updated, indent=2).encode("utf-8"))
            add(target, "install-linux.py", (HERE / "install-linux.py").read_bytes(), 0o755)
            add(target, "LINUX.md", (REPO / "LINUX.md").read_bytes())

    with zipfile.ZipFile(out) as check:
        assert check.testzip() is None
        for key, value in updated.items():
            assert sha256(check.read("files/" + key.replace("\\", "/"))) == value.upper(), key
    print(f"Prism x86 used: SHA-256 {sha256(prism).lower()}, {len(prism)} bytes")
    print(f"{out.name}: {written} Prism files replaced or added, Windows installer left out")
    print(f"{out.name} SHA-256 {hashlib.sha256(out.read_bytes()).hexdigest()}")


if __name__ == "__main__":
    if len(sys.argv) not in (4, 5):
        sys.exit(__doc__)
    main(*sys.argv[1:])
