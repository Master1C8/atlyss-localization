# ATLYSS recovery archive

Windows 0.1.3 for Steam build 21474249 (12026.a3) is the accepted deliverable.
Its source revision is `0c0722769e86c4059c3351a4596580abe680cc24`.
The canonical `main` branch also includes the byte-preserved editable text for
all 30 locales, compatibility and installer code, shaping source, fonts and
licenses, and static editorial acceptance records. The canonical glossary and
its 30 locale layers are in `data/games/atlyss/` in the SiteForMods repository at
`9bbabb3fb750ce6ed4f92e3f0b4b8659dff123ed`.

## Restore the retained files

Authenticate to GitHub as the owner or a repository maintainer to download the
draft recovery release `archive-windows-0.1.3`. [GitHub draft release](https://github.com/Master1C8/atlyss-localization/releases/tag/untagged-ac151b7a5cfc0dbd22f5)

```sh
archive="$PWD/dist/recovered"
mkdir -p "$archive"
gh release download archive-windows-0.1.3 -R Master1C8/atlyss-localization \
  --pattern '*.zip' --dir "$archive"
(cd "$archive" && shasum -a 256 -c ../../archive-sha256.txt)
```

| Retained file | Bytes | Purpose |
| --- | ---: | --- |
| `ATLYSS-0.1.3-windows.zip` | 19,427,108 | Exact accepted Windows release |
| `ATLYSS-0.1.1-bootstrap.zip` | 11,740,591 | Pinned input to the compatibility packager |
| `ATLYSS-21474249-VNRevival-30-languages-v83-qa120.zip` | 8,145,252 | Pinned input to the older standalone installer |
| `ATLYSS-language-rebuild-inputs.zip` | 3,098,272 | Source fingerprints, binding inventories, and native shaping build inputs |
| `ATLYSS-0.1.3-acceptance-evidence.zip` | 74,205,904 | Scoped editorial, visual, installer update, and delivery evidence |

The acceptance archive includes the 30-locale Homebrewery matrix, the final
Persian and Arabic visual checks, and the 0.1.2-to-0.1.3 automatic-update
verification. Each internal file is covered by the ZIP's `SHA256SUMS`.
Older gallery readback records preserve the recorded review status. Historical
paths in `LOCALIZATION.md` identify the original runs.

## Build the compatibility package

Use .NET SDK 8.0.131 and the Windows Steam installation for app `2768430`,
depot `2768431`, manifest `8793353090490843916`. An entitled Steam account can
retrieve that manifest with the Steam console command
`download_depot 2768430 2768431 8793353090490843916`. Use the resulting game
root as `steam` below. The stock game assembly SHA-256 is
`f7bac6d658923c85908fd207ba83665659c727fe6e43aa8b1037521089e72d52`.
Steam supplies the game binaries.

```sh
steam="/path/to/stock/ATLYSS"
mkdir -p "$archive/engine/original" "$archive/engine/patched"
unzip -p "$archive/ATLYSS-0.1.1-bootstrap.zip" \
  BepInEx/plugins/VNRevival.ATLYSS.Localyssation/Localyssation.dll \
  > "$archive/engine/original/Localyssation.dll"
curl -fsSL https://thunderstore.io/package/download/BepInEx/BepInExPack/5.4.2305/ \
  -o "$archive/BepInExPack-5.4.2305.zip"
(cd "$archive" && echo 'f99b6302b6bdca5bab26f275c261cca448b29bbac34eaa5cbebb42c4246fb244  BepInExPack-5.4.2305.zip' | shasum -a 256 -c -)
unzip -q "$archive/BepInExPack-5.4.2305.zip" 'BepInExPack/BepInEx/core/*' -d "$archive"
export NUGET_PACKAGES="$archive/nuget/packages" NUGET_HTTP_CACHE_PATH="$archive/nuget/http"
dotnet build installer/localyssation-compat -c Release --artifacts-path "$archive/compat"
dotnet "$archive/compat/bin/LocalyssationCompat/release/LocalyssationCompat.dll" \
  "$archive/engine/original/Localyssation.dll" "$archive/engine/patched/Localyssation.dll"
dotnet build integration/ui/VNRevival.Atlyss.Ui.csproj -c Release \
  --artifacts-path "$archive/ui" -p:AtlyssManaged="$steam/ATLYSS_Data/Managed" \
  -p:AtlyssBepInEx="$archive/BepInExPack/BepInEx/core" \
  -p:AtlyssLocalyssation="$archive/engine/patched"
dotnet publish installer/update/VNRevival.Atlyss.Update.csproj -c Release \
  -r win-x64 --self-contained true -p:PublishSingleFile=true \
  -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=true -p:DebugType=None \
  --artifacts-path "$archive/worker-build" -o "$archive/worker"
python3 -B installer/build_thunderstore_011_compat.py --site-release \
  --release-version 0.1.3 --update-worker "$archive/worker/VNRevival.Atlyss.Update.exe" \
  "$archive/ATLYSS-0.1.1-bootstrap.zip" "$archive/engine/patched/Localyssation.dll" \
  "$archive/ui/bin/VNRevival.Atlyss.Ui/release/VNRevival.Atlyss.Ui.dll" \
  "$archive/rebuilt-windows.zip"
```

Build from a clean working tree. The packager records the checked-out commit in
the rebuild. Use the checksum-pinned accepted ZIP when exact release bytes
are required.

## Build from editable language source

In a clean checkout, extract the pinned files and check their manifest.

```sh
unzip -n "$archive/ATLYSS-language-rebuild-inputs.zip" -x SHA256SUMS
unzip -p "$archive/ATLYSS-language-rebuild-inputs.zip" SHA256SUMS | shasum -a 256 -c -
```

The builder reads the canonical language
catalog from the sibling SiteForMods checkout at
`lib/language-data/site-locales.ts`. The verified copy is at
`4c0a9d204c792d1065e2679b20ba05245a724fd9` with SHA-256
`7394141eacabf515a99e0fbf7788ed613a7c3ae26ef81ad859104fe0bf315463`.
The text builder uses Python 3.12 and validates the pinned editorial records
before producing the language pack.

```sh
native="$PWD/.asset-work/v57-package-input/v65-deps"
fonts="$PWD/integration/complex-text/fonts"
uv run --python 3.12 python -B tools/build_atlyss_language_pack.py \
  "$archive/rebuilt-language-pack.zip" \
  --ui-adapter "$archive/ui/bin/VNRevival.Atlyss.Ui/release/VNRevival.Atlyss.Ui.dll" \
  --rtl-library "$native/libfribidi-0.dll" "$native/COPYING" \
  --shaping-files "$native/atlyss-shaping.dll" "$native/HarfBuzz-LICENSE.txt" \
    "$native/libtess2-LICENSE.txt" "$fonts/NotoSansThaiLooped.ttf" \
    "$fonts/NotoSansThaiLooped-OFL.txt" "$fonts/NotoSansDevanagari-Regular.ttf" \
    "$fonts/NotoSansDevanagari-OFL.txt"
```

The separate v83 Windows installer recipe uses the downloaded QA120 ZIP with
`--package`. Use MinGW-w64 x86-64 and the pinned dependencies and license files
listed in the installer instructions. Its stock executable SHA-256 is
`8cec036308d1b98dd0e8b935868f9c595af901612d81667beb242d91e72b6d43`.
[Installer instructions](installer/README.md#rebuild)
