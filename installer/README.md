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
