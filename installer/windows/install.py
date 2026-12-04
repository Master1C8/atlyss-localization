"""Install the ATLYSS language pack into a registered Steam installation."""

import argparse
from contextlib import contextmanager
import hashlib
import json
import os
from pathlib import Path, PureWindowsPath
import re
import shutil
import stat
from tempfile import NamedTemporaryFile

APP_ID = "2768430"
PACKAGE = "VNRevival.ATLYSS"
DEPENDENCIES = {"localyssation.dll", "easysettings.dll", "vnrevival.atlyss.ui.dll"}
STEAM_KEYS = (
    (False, r"Software\Valve\Steam", "SteamPath"),
    (True, r"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
    (True, r"SOFTWARE\Valve\Steam", "InstallPath"),
)


def safe_path(root, name):
    parts = name.split("/")
    path = root
    for part in parts:
        if (not part or part in (".", "..") or part[-1] in ". "
                or re.search(r'[\\:<>|?*"\x00-\x1f]', part) or PureWindowsPath(part).is_reserved()):
            raise ValueError(f"Unsafe path in the localization package: {name}")
        path = path / part
        try:
            info = path.lstat()
        except FileNotFoundError:
            continue
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400:
            raise ValueError(f"A linked path cannot be installed or replaced: {name}")
    return path


def checksum(path):
    try:
        with path.open("rb") as stream:
            digest = hashlib.sha256()
            for block in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(block)
            return digest.hexdigest()
    except FileNotFoundError:
        return None


def steam_roots(override):
    roots = [override] if override else []
    if os.name == "nt" and not override:
        import winreg
        for machine, key, item in STEAM_KEYS:
            hive = winreg.HKEY_LOCAL_MACHINE if machine else winreg.HKEY_CURRENT_USER
            try:
                with winreg.OpenKey(hive, key) as handle:
                    roots.append(Path(winreg.QueryValueEx(handle, item)[0]))
            except FileNotFoundError:
                continue
    for root in roots[:]:
        config = root / "steamapps/libraryfolders.vdf"
        if config.is_file():
            paths = re.findall(r'"path"\s+"([^"]+)"', config.read_text(encoding="utf-8-sig"), re.I)
            roots.extend(Path(path.replace("\\\\", "\\")) for path in paths)
    return dict.fromkeys(root.resolve() for root in roots)


def steam_installation(override, selected):
    for root in steam_roots(override):
        manifest = root / f"steamapps/appmanifest_{APP_ID}.acf"
        if not manifest.is_file():
            continue
        values = dict(re.findall(r'"(appid|installdir|buildid|StateFlags)"\s+"([^"]*)"',
                                 manifest.read_text(encoding="utf-8-sig")))
        if values.get("appid") != APP_ID or not values.get("installdir"):
            continue
        game = safe_path(root, f"steamapps/common/{values['installdir']}")
        if not (game / "ATLYSS.exe").is_file():
            continue
        if selected and selected.resolve() not in (game.resolve(), (game / "ATLYSS_Data").resolve()):
            continue
        if values.get("StateFlags", "4") != "4":
            raise ValueError("Let Steam finish installing or updating ATLYSS first.")
        return game, values.get("buildid")
    raise ValueError("The Steam version of ATLYSS was not found.")


def require_closed():
    if os.name != "nt":
        return
    import ctypes as ct
    from ctypes import wintypes as win

    class ProcessEntry(ct.Structure):
        _fields_ = [
            ("size", win.DWORD), ("usage", win.DWORD), ("pid", win.DWORD),
            ("heap", ct.c_size_t), ("module", win.DWORD), ("threads", win.DWORD),
            ("parent", win.DWORD), ("priority", win.LONG), ("flags", win.DWORD),
            ("name", win.WCHAR * 260),
        ]

    kernel = ct.WinDLL("kernel32", use_last_error=True)
    snapshot = kernel.CreateToolhelp32Snapshot
    snapshot.argtypes = (win.DWORD, win.DWORD)
    snapshot.restype = win.HANDLE
    first, next_process = kernel.Process32FirstW, kernel.Process32NextW
    for function in (first, next_process):
        function.argtypes = (win.HANDLE, ct.POINTER(ProcessEntry))
        function.restype = win.BOOL
    kernel.CloseHandle.argtypes = (win.HANDLE,)
    handle = snapshot(2, 0)
    if handle == ct.c_void_p(-1).value:
        raise ct.WinError(ct.get_last_error())
    try:
        entry = ProcessEntry(ct.sizeof(ProcessEntry))
        found = first(handle, ct.byref(entry))
        while found:
            if entry.name.casefold() == "atlyss.exe":
                raise ValueError("Close ATLYSS before installing.")
            found = next_process(handle, ct.byref(entry))
        if ct.get_last_error() != 18:
            raise ct.WinError(ct.get_last_error())
    finally:
        kernel.CloseHandle(handle)


def configure_wine():
    if os.name != "nt":
        return
    import ctypes
    import winreg

    if not hasattr(ctypes.WinDLL("ntdll"), "wine_get_version"):
        return
    path = r"Software\Wine\AppDefaults\ATLYSS.exe\DllOverrides"
    with winreg.CreateKeyEx(winreg.HKEY_CURRENT_USER, path, 0,
                            winreg.KEY_QUERY_VALUE | winreg.KEY_SET_VALUE) as key:
        try:
            value, _ = winreg.QueryValueEx(key, "winhttp")
        except FileNotFoundError:
            winreg.SetValueEx(key, "winhttp", 0, winreg.REG_SZ, "native,builtin")
        else:
            if value.casefold().split(",")[0].strip() not in ("n", "native"):
                raise ValueError("Set ATLYSS.exe's winhttp override to native, builtin in CrossOver.")


@contextmanager
def install_lock(state):
    state.mkdir(parents=True, exist_ok=True)
    with (state / "install.lock").open("a+b") as stream:
        stream.seek(0)
        if os.name == "nt":
            import msvcrt
            msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 1)
        else:
            import fcntl
            fcntl.flock(stream, fcntl.LOCK_EX | fcntl.LOCK_NB)
        yield


def atomic_write(path, write, expected=None, previous=None):
    path.parent.mkdir(parents=True, exist_ok=True)
    with NamedTemporaryFile(dir=path.parent, suffix=".next", delete=False) as stream:
        temporary = Path(stream.name)
        try:
            write(stream)
            stream.flush()
            os.fsync(stream.fileno())
            stream.close()
            if expected and (checksum(temporary) != expected or checksum(path) != previous):
                raise ValueError(f"The destination changed or staging failed: {path.name}")
            if expected and previous is None:
                if os.name == "nt":
                    temporary.rename(path)
                else:
                    os.link(temporary, path)
            else:
                temporary.replace(path)
        finally:
            temporary.unlink(missing_ok=True)


def write_json(path, value):
    atomic_write(path, lambda stream: stream.write(json.dumps(value, indent=2).encode("utf-8")))


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def replace_from(source, target, expected, previous):
    def copy(stream):
        with source.open("rb") as original:
            shutil.copyfileobj(original, stream)
    atomic_write(target, copy, expected, previous)


def recover(transaction, game, receipt):
    if not transaction.exists():
        return
    journal = transaction / "state.json"
    if journal.is_file():
        state = read_json(journal)
        if state["packageID"] != PACKAGE:
            raise ValueError("The recovery journal could not be verified.")
        if not state["committed"]:
            for entry in state["files"]:
                name, new, original = (entry[k] for k in ("path", "installedSHA256", "previousSHA256"))
                target = safe_path(game, name)
                current = checksum(target)
                if current == original:
                    continue
                if current and current != new:
                    raise ValueError(f"Recovery stopped because another process changed: {name}")
                if original:
                    replace_from(safe_path(transaction / "rollback", name), target, original, current)
                else:
                    target.unlink(missing_ok=True)
            if state["previousReceipt"]:
                write_json(receipt, state["previousReceipt"])
            else:
                receipt.unlink(missing_ok=True)
    shutil.rmtree(transaction)


def install_payload(payload, files, game, state):
    receipt = state / "receipt.json"
    transaction = state / "transaction"
    recover(transaction, game, receipt)
    prior = read_json(receipt) if receipt.is_file() else None
    owned = {}
    if prior:
        if prior["schemaVersion"] != 1 or prior["packageID"] != PACKAGE:
            raise ValueError("The previous installer receipt could not be verified.")
        for item in prior["files"]:
            name = item["path"]
            if name.casefold() in owned:
                raise ValueError("Duplicate path in installer receipt.")
            owned[name.casefold()] = (name, item["installedSHA256"])

    for path in safe_path(game, "BepInEx/plugins").rglob("*"):
        if path.name.casefold() in DEPENDENCIES and path.relative_to(game).as_posix().casefold() not in files:
            raise ValueError(f"A second localization dependency is already installed: {path.name}")

    changes = []
    for key, (name, expected) in files.items():
        current = checksum(safe_path(game, name))
        if current == expected:
            continue
        if current and current != owned.get(key, (None, None))[1]:
            raise ValueError(f"The file belongs to another installation or mod: {name}")
        changes.append({"path": name, "previousSHA256": current, "installedSHA256": expected})
        owned[key] = (name, expected)
    if not changes:
        configure_wine()
        return

    journal = transaction / "state.json"
    record = {"packageID": PACKAGE, "committed": False, "files": changes, "previousReceipt": prior}
    try:
        for entry in changes:
            name = entry["path"]
            original = entry["previousSHA256"]
            if original:
                backup = safe_path(transaction / "rollback", name)
                replace_from(safe_path(game, name), backup, original, None)
        write_json(journal, record)
        for entry in changes:
            name = entry["path"]
            replace_from(safe_path(payload, name), safe_path(game, name),
                         entry["installedSHA256"], entry["previousSHA256"])
        configure_wine()
        write_json(receipt, {"schemaVersion": 1, "packageID": PACKAGE, "files": [
            {"path": name, "installedSHA256": expected} for name, expected in sorted(owned.values())
        ]})
        record["committed"] = True
        write_json(journal, record)
    finally:
        recover(transaction, game, receipt)


def install(args):
    config = read_json(args.base / "Resources/PackageConfig.json")
    languages = config["languages"]
    if (config["schemaVersion"], config["steamAppID"], config["packageID"], len(set(languages))) != (1, APP_ID, PACKAGE, 30):
        raise ValueError("The complete 30-language ATLYSS package is required.")
    game, build = steam_installation(args.steam_root, args.game_path)
    if build != config["steamBuildID"]:
        raise ValueError(f"This installer supports Steam build {config['steamBuildID']}. Steam reports {build}.")
    require_closed()
    for entry in config["stock"]:
        if checksum(safe_path(game, entry["path"])) != entry["sha256"]:
            raise ValueError(f"The game file does not match the supported build: {entry['path']}")
    payload = args.base / "Resources/LocalizationPayload"
    files = {}
    for entry in config["files"]:
        name, expected = entry["path"], entry["sha256"]
        if name.casefold() in files:
            raise ValueError(f"Duplicate package path: {name}")
        if not re.fullmatch(r"[a-f0-9]{64}", expected) or checksum(safe_path(payload, name)) != expected:
            raise ValueError(f"Payload checksum mismatch: {name}")
        files[name.casefold()] = (name, expected)
    for locale in languages:
        base = f"BepInEx/plugins/VNRevival.ATLYSS.Languages/{locale}"
        if any(f"{base}/{name}".casefold() not in files for name in
               ("localyssationLanguage.json", f"strings.{locale}-vnrevival.yml")):
            raise ValueError(f"Incomplete language payload: {locale}")
    state_id = hashlib.sha256(str(game).lower().encode()).hexdigest()[:16]
    state = args.state_root or Path(os.environ["LOCALAPPDATA"]) / "VNR" / APP_ID / state_id
    with install_lock(state):
        require_closed()
        install_payload(payload, files, game, state)
    return game


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("base", "status"):
        parser.add_argument(f"--{name}", type=Path, required=True)
    for name in ("game-path", "steam-root", "state-root"):
        parser.add_argument(f"--{name}", type=Path)
    arguments = parser.parse_args()
    try:
        game_path = install(arguments)
    except (OSError, ValueError, KeyError, TypeError) as error:
        arguments.status.write_bytes(f"ERROR\n{error}".encode("utf-8"))
        raise SystemExit(1)
    arguments.status.write_bytes(f"SUCCESS\n{game_path}".encode("utf-8"))
