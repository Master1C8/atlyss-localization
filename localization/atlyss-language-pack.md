# ATLYSS VN Revival language pack

This package targets Steam build 21474249 (12026.a3) and [Desperaski/Localyssation 2.4.4](https://github.com/Desperaski/Localyssation/releases/tag/v2.4.4). Its single `BepInEx/plugins/VNRevival.ATLYSS.Languages` directory contains all 30 VN Revival locales. Extract the ZIP into the root of ATLYSS with BepInEx, EasySettings and Localyssation 2.4.4 already installed. Choose the active language under Settings, Mods, Localyssation, Language. The loader discovers all descriptors together and saves the selected language in its configuration.

The archive includes the VN Revival static UI adapter. The adapter uses the stock game build, scene or instantiated prefab path, component type, and exact original text to find a translation. It also checks the option count and index for dropdown labels. Localyssation retains its existing bindings on controls it manages. The adapter leaves unmatched text and player-authored values in place. It does not write to stock game files.

`coverage.json` records 6,350 of 6,367 text source IDs and 113 of 125 composed templates for each locale. It lists the 17 source exceptions individually. Twelve host broadcast templates share an unmarked channel with host-entered console text. Three editable lobby-name values carry the host's session name. Two gear bonus captions require a positive value absent from the stock equipment. Game launch, installation in the live game, font coverage and visual behavior are unverified.

The adapter binds managed strings and formats at their stock display calls. It checks the stock method token, ordered literals and the display instruction. It yields to competing transpilers and recognizes specific Localyssation patches only where their original instruction contract matches. Unknown or unavailable translations keep the stock display path.

Local prompts, tooltips, prices, resource labels, tutorials and quest progress use stock display call sites. Stock arena, quest trigger and Colossus notices are translated at the client trigger-display entry point. Recipient patterns preserve stock nicknames and numeric arguments. Sender code, RPC arguments, ordinary chat and unrecognized trigger messages retain their stock behavior.

Key and controller labels use the verified return path of the stock display formatter. Input codes used for matching, control bindings, and saved input profiles retain their stock values.
