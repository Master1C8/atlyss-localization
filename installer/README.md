# VN Revival ATLYSS Installer

For ATLYSS on Steam for Windows x64, game build 21474249 (12026.a3). Extract the ZIP, close ATLYSS, and open **VN Revival ATLYSS Installer.exe**. Install the localization, launch ATLYSS, and select your language in **Settings → Mods → Language**. All 30 languages install together.

In CrossOver, run the EXE in the bottle that contains Windows Steam and ATLYSS.
The ZIP includes its installer runtime.

The installer reuses the Sonic Win32 shell and its Steam discovery, checksum, staging, receipt, and recovery approach. The Sonic base revision is `d9213cfbc4b650f73be80e46c54a340f26fd941a`. ATLYSS uses Localyssation's in-game language selector.

## Rebuild

Use a clean canonical checkout and the checksum-pinned v83 language ZIP from
the QA120 run. The build embeds the source revision and release version in
`vnrevival-release.json`. It reads the icon from the checksum-verified Steam
executable and packages only the extracted icon. With the x86-64 MinGW-w64
toolchain installed, run:

```sh
uv run --with pefile==2024.8.26 python -B installer/build_windows.py \
  --stock-exe "/path/to/ATLYSS.exe" --output dist/VNRevival-ATLYSS-Windows.zip
```

Use `--package` or `--dependencies` to point to those inputs explicitly. Older
pinned language ZIPs remain available as local rebuild inputs. The embedded
release manifest is generated for v83.

In the dependency directory, provide these exact files:

- `BepInEx.zip` from [BepInEx v5.4.23.2 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.2), plus `BepInEx-LICENSE.txt` from that tag.
- `Desperaski.zip` from [Localyssation v2.4.4](https://github.com/Desperaski/Localyssation/releases/tag/v2.4.4).
- `EasySettings.zip` from [EasySettings 1.2.1](https://thunderstore.io/c/atlyss/p/Nessie/EasySettings/v/1.2.1/), plus `EasySettings-LICENSE.txt` from the [upstream repository](https://github.com/Nestorboy/ATLYSS-EasySettings).
- `python-3.14.9-embed-amd64.zip` from the [Python 3.14.9 release](https://www.python.org/downloads/release/python-3149/).

## Rebuild the 0.1.1 r2modman compatibility package

Use the original VN Revival 0.1.1 Windows ZIP with the release provenance file.
The builder checks its SHA-256 before reading its 30 locales. Extract the
original `Localyssation.dll` from that ZIP and keep it separate from the output.

1. Run `dotnet run --project installer/localyssation-compat -c Release -- <upstream-dll> <compatibility-dll>`.
2. Build `integration/ui/VNRevival.Atlyss.Ui.csproj` with `AtlyssManaged` set
   to the Steam build 21474249 managed directory, `AtlyssBepInEx` set to the
   BepInEx 5.4.23.5 core directory, and `AtlyssLocalyssation` set to the
   directory containing the generated `Localyssation.dll`.
3. Run `python3 -B installer/build_thunderstore_011_compat.py <original-zip> <compatibility-dll> <ui-dll> <new-zip>`.

The output installs in r2modman with BepInExPack 5.4.2305 and EasySettings 1.2.1.
Its engine changes are limited to the bundled Desperaski 2.4.4 build.

### Automatic updates from VN Revival

Import the first update-enabled ZIP into the existing profile as the same
`VNRevival` mod. The plugin starts the self-contained Windows x64 worker in
the background. It checks `https://vnrevival.fun/api/updates/atlyss/windows`
for a newer release, verifies its size and SHA-256, and installs it after
ATLYSS closes. The worker checks the game build and changes only the files
listed in the localization inventories. The game can still start if the
site is unavailable. A failed installation rolls back its changes.

Set `Automatic = false` in the `[Updates]` section of
`BepInEx/config/fun.vnrevival.atlyss.static-text.cfg` to opt out. The update
log is stored at `BepInEx/cache/VNRevival.ATLYSS.Update/update.log`.

Build the worker with .NET 8 and pass it and the intended public release version
to the compatibility recipe:

```sh
dotnet publish installer/update/VNRevival.Atlyss.Update.csproj -c Release \
  -r win-x64 --self-contained true -p:PublishSingleFile=true \
  -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=true -p:DebugType=None \
  -o dist/update-worker
python3 -B installer/build_thunderstore_011_compat.py --site-release \
  --release-version 0.1.2 --update-worker dist/update-worker/VNRevival.Atlyss.Update.exe \
  <original-zip> <compatibility-dll> <ui-dll> <new-zip>
```

Verify the installation and rollback on disposable files with
`dotnet run --project installer/update/tests -c Release`. Increment the
archive and public site release version together. The update endpoint serves a
release once its current attachment matches the site's reviewed release registry.
Activate and deploy the site endpoint before publishing the bootstrap package.

### Optional Russian Homebrewery localization

The compatibility package includes the Homebrewery 4.7.13 Russian catalog
from `localization/ru/homebrewery-4.7.13.json`. The adapter requires the
matching original Homebrewery DLL and the `ru-vnrevival` locale. It uses the
stock item identities from `Catman-Homebrewery` for display and preserves the
identifiers used by saves, command parsing, and multiplayer. Player-installed
content packs retain their own text.

The catalog covers 117 bundled items, the phone and shop, configuration help,
command help, and command feedback. The compatibility recipe adds the catalog
alongside the existing UI adapter. It keeps Homebrewery's DLL and resources in
the upstream package.

Verify the original item resources, command syntax, and formatting with
`python3 -B tools/verify_homebrewery_ru.py <original-homebrewery-4.7.13.zip>`.
Static checks cover the authoring and code bindings. The independent editorial
review and in-game checks remain pending for this catalog.
