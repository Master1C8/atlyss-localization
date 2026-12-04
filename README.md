# ATLYSS localization installer

VN Revival's Steam installer for ATLYSS build 21474249 (12026.a3) installs all 30
localization languages on Windows x64. Select a language in
**Settings → Mods → Language** after installation.

[Installation and build instructions](installer/README.md)

The game text adapter lives in `integration/ui/`. The package recipe lives in
`tools/build_atlyss_language_pack.py`, with shared interface captions in
`localization/gallery-interface-labels.json`. The runtime checks are in
`tools/visual-qa/`.

Rebuilding the language ZIP requires the local game extraction, accepted
translation inputs, and pinned loader and shaping dependencies. The installer
can also be rebuilt from the checksum-pinned language ZIP and dependencies
listed in the installation and build instructions.
