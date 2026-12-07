"""Join build 21474249 source decisions and verify all stock text against readback."""

import argparse
from collections import Counter
from hashlib import sha256
import json
from pathlib import Path

from verify_protected_text import load_rows


NAMETAG_PLACEHOLDERS = {("level4", 13161, ("m_Text",)), ("resources.assets", 108380, ("m_Text",))}


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def key(row, fields):
    return tuple(tuple(row[field]) if isinstance(row[field], list) else row[field] for field in fields)


def collect_base(stock, readback, filename, kind, fields, overlay):
    stock_path = stock / filename
    current = load_rows(stock_path, fields)
    verified = load_rows(readback / filename, fields)
    decisions = json.loads(overlay.read_bytes())
    if decisions["sourceSha256"] != digest(stock_path):
        raise ValueError(f"Role decisions refer to different source: {overlay}")
    overrides = {key(row, fields): row for row in decisions["applied"]}
    if len(overrides) != len(decisions["applied"]):
        raise ValueError(f"Duplicate role decision: {overlay}")
    protected_display_fields = {
        ("Portal", ("_scenePortal", "_portalCaptionTitle")),
        ("ScriptableCombatElement", ("_elementName",)),
        ("ScriptableStatAttribute", ("_attributeName",)),
        ("ScriptableProfession", ("_professionName",)),
    }
    needs_decision = {
        identity for identity, row in current.items()
        if row["role"] == "needs-review" or (
            kind == "managed" and row["role"] == "display-text" and row["value"] == ""
        ) or (
            kind == "asset" and row["role"] == "display-text"
            and ((row["class"], tuple(row["field"])) in protected_display_fields
                 or identity in NAMETAG_PLACEHOLDERS)
        )
    }
    if overrides.keys() != needs_decision:
        raise ValueError(f"Role decisions do not match the exact set requiring review: {overlay}")
    if current.keys() != verified.keys():
        raise ValueError(f"Stock readback has different identities: {filename}")
    roles = Counter()
    protected = []
    units = []
    for identity, row in current.items():
        source = row["value"]
        other = verified[identity]
        if other["value"] != source or other.get("stringToken") != row.get("stringToken"):
            raise ValueError(f"Stock readback changed the source at {identity}")
        entry = overrides.get(identity, row)
        if entry["value"] != source:
            raise ValueError(f"Role decision changed the source at {identity}")
        occurrence = [kind, *identity]
        role = entry["role"]
        if identity in needs_decision and row["role"] == "display-text" and role != "preserve-exactly":
            raise ValueError(f"Display-only role would change a technical value at {identity}")
        roles[role] += 1
        if role == "display-text":
            unit = {"id": occurrence, "sourceText": source}
            if entry.get("delivery") == "recipient-display-overlay":
                unit["delivery"] = entry["delivery"]
                protected.append({"id": occurrence, "value": source})
            units.append(unit)
        elif role == "preserve-exactly":
            protected.append({"id": occurrence, "value": source})
        else:
            raise ValueError(f"Unresolved or unsupported role {role} at {identity}")
    return roles, units, protected


def assemble(args):
    serialized, assets, protected_assets = collect_base(
        args.stock, args.readback, "serialized-strings.jsonl", "asset",
        ("file", "pathId", "field"), args.serialized_roles,
    )
    managed, code, protected_code = collect_base(
        args.stock, args.readback, "managed-literals.jsonl", "managed",
        ("file", "methodToken", "ilOffset"), args.managed_roles,
    )
    alias_manifest = json.loads(args.display_overlays.read_bytes())
    if alias_manifest["sourceSha256"] != digest(args.stock / "serialized-strings.jsonl") or (
        alias_manifest["roleOverlaySha256"] != digest(args.serialized_roles)
    ):
        raise ValueError("Protected display overlays do not match the serialized source decisions")
    aliases = alias_manifest["entries"]
    exact = {tuple(row["id"][1:]): row["value"] for row in protected_assets}
    for row in aliases:
        source = row["protectedSource"]
        identity = key(source, ("file", "pathId", "field"))
        if exact[identity] != row["sourceText"]:
            raise ValueError(f"Display overlay text differs from protected source at {identity}")

    raw_text_assets = json.loads((args.stock / "inventory.json").read_bytes())["textAssets"]
    for row in raw_text_assets:
        path = row["export"]
        if not digest(args.stock / path) == digest(args.readback / path) == row["sha256"]:
            raise ValueError(f"Protected raw TextAsset changed: {path}")

    textures = json.loads(args.texture_wording.read_bytes())["textures"]
    for row in textures:
        if digest(args.stock.parent / "textures" / row["originalPng"]) != row["originalPngSha256"]:
            raise ValueError(f"Texture source changed: {row['id']}")
    texture_units = [r for r in textures if r["state"] == "source-transcribed"]
    texture_pending = [r["id"] for r in textures if r["state"] == "needs-review"]
    protected_textures = [r for r in textures if r["state"] == "preserve-artwork"]
    if len(texture_pending) + len(texture_units) + len(protected_textures) != len(textures):
        raise ValueError("Unknown texture source state")
    units = assets + code + aliases + texture_units
    if len({json.dumps(r["id"], ensure_ascii=False) for r in units}) != len(units):
        raise ValueError("Duplicate translation unit identity")
    counts = {
        "serializedRoles": dict(serialized),
        "managedRoles": dict(managed),
        "protectedDisplayOverlays": len(aliases),
        "transcribedTextures": len(texture_units),
        "pendingTextures": len(texture_pending),
        "protectedArtworkTextures": len(protected_textures),
        "sourceDisplayOccurrences": len(units),
        "protectedTextValues": len(protected_assets) + len(protected_code),
    }
    return {
        "sourceBuild": 21474249,
        "status": "provisional",
        "counts": counts,
        "sourceFingerprints": {
            "serialized": digest(args.stock / "serialized-strings.jsonl"),
            "managed": digest(args.stock / "managed-literals.jsonl"),
            "serializedRoles": digest(args.serialized_roles),
            "managedRoles": digest(args.managed_roles),
            "displayOverlays": digest(args.display_overlays),
            "textureTranscriptions": digest(args.texture_wording),
        },
        "units": units,
        "protectedValues": protected_assets + protected_code,
        "protectedTextAssets": raw_text_assets,
        "pendingTextureIdentities": texture_pending,
        "protectedArtworkTextures": protected_textures,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stock", type=Path)
    parser.add_argument("readback", type=Path)
    parser.add_argument("serialized_roles", type=Path)
    parser.add_argument("managed_roles", type=Path)
    parser.add_argument("display_overlays", type=Path)
    parser.add_argument("texture_wording", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    report = assemble(args)
    with args.output.open("x") as stream:
        json.dump(report, stream, ensure_ascii=False, separators=(",", ":"))
        stream.write("\n")
    print(json.dumps(report["counts"]))


if __name__ == "__main__":
    main()
