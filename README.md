# ATLYSS localization

VN Revival develops and tests the **0.1.1 release line** for ATLYSS build
21474249 (12026.a3). The Windows package installs all 30 languages through
r2modman and uses the bundled Desperaski Localyssation 2.4.4 engine with
BepInExPack 5.4.2305 and EasySettings 1.2.1. Start the game with **Start modded**
and select a language in **Settings → Mods → Language**.

[Rebuild the 0.1.1 compatibility package](installer/README.md#rebuild-the-011-r2modman-compatibility-package)

[Restore the accepted Windows 0.1.3 release and rebuild inputs](ARCHIVE.md)

Use `installer/build_thunderstore_011_compat.py` for the maintained package and
`installer/localyssation-compat/` for its engine compatibility changes. The
game text adapter is in `integration/ui/`. Shared interface captions are in
`localization/gallery-interface-labels.json`. Runtime checks are in
`tools/visual-qa/`.

The original 0.1.1 source is tagged `atlyss-thunderstore-0.1.1-working`.
The Alhenix-based Thunderstore 0.1.3 source is preserved at
`5474b942bfde4ee012dab6e2f8ae6b4bfc182962`. The standalone Windows installer
recipe is documented in [installer/README.md](installer/README.md).
