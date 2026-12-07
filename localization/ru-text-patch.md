# ATLYSS Russian serialized-text patch

Steam build 21474249, Unity 2022.3.62f2. The ZIP contains the accepted text changes, a staging tool, and data for a future display adapter. The staging tool produces 18 replacement asset files and a SHA-256 verification receipt in a new folder outside the game installation. It reads a clean copy of `ATLYSS_Data` and checks the stock file fingerprints before staging.

With Python 3.11 or later and uv, extract the ZIP and run the following command from the extracted folder. Use the path to the original ZIP and choose a new output folder.

```sh
uv run --no-project --with UnityPy==1.25.4 --with TypeTreeGeneratorAPI==0.0.10 python atlyss_ru_text_patch.py stage "/path/to/ATLYSS-21474249-ru-text.zip" "/path/to/ATLYSS_Data" "/path/to/new-staging-folder"
```

The tool writes 4,291 approved text fields in serialized Unity objects. It reopens each output file, checks the text at every target field, compares untouched objects byte for byte, and confirms that replacing the localized fields with their original values reproduces the original object payloads.

The adapter data supplies 812 display aliases, 566 managed strings and 125 templates. A game-side adapter is required to show these entries while preserving the original identity and network values. Cyrillic font binding, artwork captions, runtime and visual validation belong to later stages. The staged assets are for integration work. The package leaves the installed game and saves alone.
