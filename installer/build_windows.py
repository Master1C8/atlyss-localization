"""Build the ATLYSS Steam Windows installer from independently verified inputs."""

import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import shutil
import struct
import subprocess
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZipFile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
RELEASE_VERSION = "v83"
RELEASE_PACKAGE = "ATLYSS-21474249-VNRevival-30-languages-v83-qa120.zip"
REPOSITORY_URL = "https://github.com/Master1C8/atlyss-localization"

ARCHIVES = {
    "python-3.14.9-embed-amd64.zip": "3c01d7cfc666f746a6f064f60fb2156ab0ec464d3d738ab796371a46a9bb24a2",
    "ATLYSS-21474249-VNRevival-30-languages-v70.zip": "60304fca34e1a0867a517317fa616346a0d3e0deb3ccd8c90c37091fee979e11",
    "ATLYSS-21474249-VNRevival-30-languages-v72.zip": "6768009802bffd223d83d1604940734f29e9b2d06413ff4b53823f5cc0f7f168",
    "ATLYSS-21474249-VNRevival-30-languages-v75.zip": "eb0d4d3c71459d0ac618cfa2f4a6dd8841056c1956b3816c0d695c8629d57f5f",
    "ATLYSS-21474249-VNRevival-30-languages-v79.zip": "d4a01b8ec522da53d6b205a88d761428d6fe6bf23da409bed4df2baba5ce4207",
    "ATLYSS-21474249-VNRevival-30-languages-v82.zip": "4c374c64214ff5a70f416914a4c67a423df6d0c1fbbd9e076da9f38eabb554e4",
    RELEASE_PACKAGE: "4ccc5e9a8ac29bc1a25af8a5e7f1591dd041614b03a173e4e0317a8952dd2ac3",
    "BepInEx.zip": "f752ce4e838f4c305b9da1404b6745f2cff23b8bfd494f79f0c84d0a01f59b46",
    "Desperaski.zip": "bfd5d1c5fca9ce299d3073331218495b90705a724cf3f6a81161f3cefdcb9f03",
    "EasySettings.zip": "2d520256a7a84869f1673a0630f6104ba9ccd0ea7e63c0a6bfe0893d41818d8b",
}
STOCK = {
    "ATLYSS.exe": "8cec036308d1b98dd0e8b935868f9c595af901612d81667beb242d91e72b6d43",
    "ATLYSS_Data/Managed/Assembly-CSharp.dll": "f7bac6d658923c85908fd207ba83665659c727fe6e43aa8b1037521089e72d52",
}


def digest(content):
    return hashlib.sha256(content).hexdigest()


def checked_zip(path):
    if digest(path.read_bytes()) != ARCHIVES[path.name]:
        raise ValueError(f"Unexpected input archive: {path}")
    return ZipFile(path)


def release_provenance():
    def git(*arguments):
        return subprocess.check_output(["git", *arguments], cwd=ROOT, text=True).strip()

    if git("status", "--porcelain", "--untracked-files=all"):
        raise ValueError("Build the release from a clean ATLYSS checkout.")
    if git("remote", "get-url", "origin").removesuffix(".git") != REPOSITORY_URL:
        raise ValueError("The release requires the canonical ATLYSS GitHub remote.")
    return {
        "schemaVersion": 1,
        "gameSlug": "atlyss",
        "platform": "windows",
        "version": RELEASE_VERSION,
        "repositoryUrl": REPOSITORY_URL,
        "sourceCommit": git("rev-parse", "HEAD"),
        "sourceTreeClean": True,
    }


def copy_entry(archive, source, root, dest):
    relative = PurePosixPath(dest)
    if relative.is_absolute() or ".." in relative.parts or "\\" in dest:
        raise ValueError(f"Unsafe payload path: {dest}")
    path = root.joinpath(*relative.parts)
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("xb") as output:
        output.write(archive.read(source))


def assemble_payload(package, inputs, output):
    files = output / "Resources/LocalizationPayload"
    licenses = output / "Licenses"
    licenses.mkdir()
    with checked_zip(package) as archive:
        locales = []
        for name in archive.namelist():
            if not name.startswith("BepInEx/plugins/VNRevival.ATLYSS.Languages/"):
                raise ValueError(f"Unexpected localization payload path: {name}")
            if name.endswith("/localyssationLanguage.json"):
                locale = PurePosixPath(name).parent.name
                if json.loads(archive.read(name))["code"] != f"{locale}-vnrevival":
                    raise ValueError(f"Invalid language descriptor: {name}")
                locales.append(locale)
            copy_entry(archive, name, files, name)
    if len(locales) != 30 or len(set(locales)) != 30:
        raise ValueError("Expected 30 unique locales")
    with checked_zip(inputs / "BepInEx.zip") as archive:
        for name in archive.namelist():
            if name.startswith("BepInEx/core/") or name in {"winhttp.dll", "doorstop_config.ini", ".doorstop_version"}:
                copy_entry(archive, name, files, name)
    with checked_zip(inputs / "Desperaski.zip") as archive:
        for name in ("Localyssation.dll", "unifont.fontbundle", "libs/YamlDotNet.dll"):
            copy_entry(archive, name, files, f"BepInEx/plugins/Localyssation/{name}")
        copy_entry(archive, "LICENSE", licenses, "Localyssation.txt")
    with checked_zip(inputs / "EasySettings.zip") as archive:
        copy_entry(archive, "plugins/EasySettings.dll", files, "BepInEx/plugins/EasySettings/EasySettings.dll")
    for name in ("BepInEx-LICENSE.txt", "EasySettings-LICENSE.txt"):
        shutil.copyfile(inputs / name, licenses / name)
    entries = [{"path": p.relative_to(files).as_posix(), "sha256": digest(p.read_bytes())}
               for p in sorted(files.rglob("*")) if p.is_file()]
    config = {
        "schemaVersion": 1, "steamAppID": "2768430", "steamBuildID": "21474249",
        "packageID": "VNRevival.ATLYSS", "payloadReady": True, "languages": sorted(locales),
        "stock": [{"path": k, "sha256": v} for k, v in STOCK.items()], "files": entries,
    }
    (output / "Resources/PackageConfig.json").write_text(json.dumps(config, indent=2) + "\n")


def extract_game_icon(stock_exe, destination):
    import pefile

    if digest(stock_exe.read_bytes()) != STOCK["ATLYSS.exe"]:
        raise ValueError("The icon source must be the stock ATLYSS executable for build 21474249.")
    with pefile.PE(str(stock_exe), fast_load=True) as executable:
        executable.parse_data_directories(directories=[
            pefile.DIRECTORY_ENTRY["IMAGE_DIRECTORY_ENTRY_RESOURCE"],
        ])
        resources = {
            entry.id: {item.id: item.directory.entries[0].data.struct
                       for item in entry.directory.entries}
            for entry in executable.DIRECTORY_ENTRY_RESOURCE.entries if entry.id in (3, 14)
        }
        icon_group = resources[14][103]
        group = executable.get_data(icon_group.OffsetToData, icon_group.Size)
        header = group[:6]
        reserved, kind, count = struct.unpack("<HHH", header)
        if reserved != 0 or kind != 1 or not count or len(group) != 6 + 14 * count:
            raise ValueError("Invalid ATLYSS icon group.")
        directory = bytearray(header)
        images = bytearray()
        for entry in struct.iter_unpack("<BBBBHHIH", group[6:]):
            resource = resources[3][entry[-1]]
            image = executable.get_data(resource.OffsetToData, resource.Size)
            if len(image) != entry[-2]:
                raise ValueError("ATLYSS icon image size differs from its resource directory.")
            directory.extend(struct.pack("<BBBBHHII", *entry[:-1], 6 + 16 * count + len(images)))
            images.extend(image)
        destination.write_bytes(directory + images)


def build_app(output, stock_exe):
    source = HERE / "windows"
    with TemporaryDirectory(prefix="atlyss-windows-build-") as temporary:
        work = Path(temporary)
        for name in ("Installer.rc", "Installer.manifest"):
            shutil.copyfile(source / name, work / name)
        extract_game_icon(stock_exe, work / "Game.ico")
        subprocess.run(["x86_64-w64-mingw32-windres", "Installer.rc", "-O", "coff", "-o",
                        "InstallerResources.o"], cwd=work, check=True)
        app = output / "VN Revival ATLYSS Installer.exe"
        subprocess.run(["x86_64-w64-mingw32-gcc", "-std=c11", "-O2", "-Wall", "-Wextra",
                        "-Werror", "-municode", "-mwindows", str(source / "AtlyssInstaller.c"),
                        str(work / "InstallerResources.o"), "-o", str(app),
                        "-lcomctl32", "-lshell32", "-lole32"], check=True)
        print(subprocess.check_output(["file", str(app)], text=True).strip())


def build(package, dependencies, stock_exe, archive_path):
    provenance = release_provenance() if package.name == RELEASE_PACKAGE else None
    archive_path = archive_path.resolve()
    archive_path.parent.mkdir(parents=True, exist_ok=True)
    if archive_path.exists():
        raise FileExistsError(archive_path)
    with TemporaryDirectory(prefix="atlyss-installer-", dir=archive_path.parent) as temporary:
        output = Path(temporary)
        assemble_payload(package, dependencies, output)
        build_app(output, stock_exe)
        with checked_zip(dependencies / "python-3.14.9-embed-amd64.zip") as runtime:
            for name in runtime.namelist():
                copy_entry(runtime, name, output / "Runtime", name)
        shutil.copyfile(HERE / "windows/install.py", output / "install.py")
        shutil.copyfile(HERE / "README.md", output / "README.md")
        if provenance is not None:
            if release_provenance() != provenance:
                raise ValueError("ATLYSS source changed while packaging the release.")
            (output / "vnrevival-release.json").write_text(json.dumps(provenance, indent=2) + "\n")
        with ZipFile(archive_path, "x", ZIP_DEFLATED) as result:
            for path in sorted(output.rglob("*")):
                if path.is_file():
                    result.write(path, path.relative_to(output))
    print(f"{archive_path}: {archive_path.stat().st_size} bytes, SHA-256 {digest(archive_path.read_bytes())}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", type=Path, default=ROOT / "dist" / RELEASE_PACKAGE)
    parser.add_argument("--dependencies", type=Path, default=ROOT / ".asset-work/installer-inputs")
    parser.add_argument("--stock-exe", type=Path, required=True, help="Stock ATLYSS.exe from Steam build 21474249")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    build(args.package, args.dependencies, args.stock_exe, args.output)
