"""Exercise the packaged installer's worker against a temporary Steam library."""

import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile

from build_windows import STOCK, digest


def verify_install(archive, stock_root):
    with TemporaryDirectory(prefix="atlyss-install-test-") as temporary:
        root = Path(temporary)
        installer = root / "installer"
        with ZipFile(archive) as package:
            assert package.testzip() is None
            package.extractall(installer)
        config = json.loads((installer / "Resources/PackageConfig.json").read_text())
        steam = root / "steam"
        game = steam / "steamapps/common/ATLYSS"
        for name, expected in STOCK.items():
            source = stock_root / name
            assert digest(source.read_bytes()) == expected
            destination = game / name
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, destination)
        save = game / "ATLYSS_Data/profileCollections/test-save"
        save.parent.mkdir()
        save.write_bytes(b"fixture save")
        other_mod = game / "BepInEx/plugins/UnrelatedMod.dll"
        other_mod.parent.mkdir(parents=True)
        other_mod.write_bytes(b"fixture unrelated mod")
        manifest = steam / "steamapps/appmanifest_2768430.acf"
        state = root / "installer-state"
        status = root / "status"

        def set_build(build):
            manifest.write_text(f'"AppState" {{ "appid" "2768430" "installdir" "ATLYSS" "buildid" "{build}" }}')

        def run(expected, message=None):
            command = [sys.executable, "-B", str(installer / "install.py"),
                       "--base", str(installer), "--status", str(status), "--steam-root", str(steam),
                       "--game-path", str(game), "--state-root", str(state)]
            result = subprocess.run(command, capture_output=True, text=True, timeout=60)
            assert status.is_file(), (result.stdout, result.stderr)
            result_text = status.read_text()
            assert result.returncode == expected, (result_text, result.stdout, result.stderr)
            if message:
                assert message in result_text, result_text

        set_build("1")
        run(1, "supports Steam build")
        assert not (game / "winhttp.dll").exists()
        set_build("21474249")

        settings = game / "BepInEx/config/org.sallys-workshop.localyssation.cfg"
        settings.parent.mkdir()
        settings.write_bytes(b"fixture player language settings")
        conflict = game / "winhttp.dll"
        conflict.write_bytes(b"unowned loader")
        run(1, "belongs to another installation")
        assert conflict.read_bytes() == b"unowned loader"
        conflict.unlink()

        run(0, "SUCCESS")
        assert len(config["languages"]) == 30
        for entry in config["files"]:
            assert digest((game / entry["path"]).read_bytes()) == entry["sha256"]
        receipt = (state / "receipt.json").read_bytes()
        run(0, "SUCCESS")
        assert (state / "receipt.json").read_bytes() == receipt
        assert save.read_bytes() == b"fixture save" and other_mod.read_bytes() == b"fixture unrelated mod"
        assert settings.read_bytes() == b"fixture player language settings"
        for name, expected in STOCK.items():
            assert digest((game / name).read_bytes()) == expected
        print(f"Verified {len(config['files'])} installed files and 30 locales. "
              "Wrong build, foreign loader, repeat install and preservation checks passed.")

        transaction = state / "transaction"
        rollback = transaction / "rollback"
        rollback.mkdir(parents=True)
        replaced = game / "doorstop_config.ini"
        original = replaced.read_bytes()
        (rollback / replaced.name).write_bytes(original)
        replaced.write_bytes(b"interrupted replacement")
        added = game / ".doorstop_version"
        (transaction / "state.json").write_text(json.dumps({
            "packageID": config["packageID"],
            "committed": False,
            "previousReceipt": json.loads(receipt),
            "files": [
                {"path": replaced.name, "previousSHA256": digest(original),
                 "installedSHA256": digest(replaced.read_bytes())},
                {"path": added.name, "previousSHA256": None,
                 "installedSHA256": digest(added.read_bytes())},
            ],
        }))
        conflict.write_bytes(b"external loader change after interruption")
        run(1, "belongs to another installation")
        assert replaced.read_bytes() == original and not added.exists()
        assert not transaction.exists()
        assert json.loads((state / "receipt.json").read_bytes()) == json.loads(receipt)
        assert conflict.read_bytes() == b"external loader change after interruption"
        print("Recovered an interrupted transaction and preserved an external file change.")

        sample = installer / "Resources/LocalizationPayload/doorstop_config.ini"
        sample.write_bytes(sample.read_bytes() + b"tamper")
        run(1, "Payload checksum mismatch")
        print("Corrupted payload rejected before installation.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--archive", type=Path, required=True)
    parser.add_argument("--stock-root", type=Path, required=True)
    args = parser.parse_args()
    verify_install(args.archive, args.stock_root)
