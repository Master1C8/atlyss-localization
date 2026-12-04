"""Build and stage the ATLYSS build 21474249 Russian serialized-text patch."""
import argparse
from collections import Counter, defaultdict
from hashlib import file_digest, sha256
import json
from pathlib import Path
import tempfile
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parents[1]
BUILD = 21474249
UNITY = "2022.3.62f2"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    with path.open("rb") as stream:
        return file_digest(stream, "sha256").hexdigest()


def read(path):
    return json.loads(path.read_bytes())


def encoded(value):
    return (json.dumps(value, ensure_ascii=False, separators=(",", ":")) + "\n").encode()


def field_parent(tree, path):
    for key in path[:-1]:
        tree = tree[key]
    return tree, path[-1]


def payloads():
    audit = ROOT / "localization/audit/ru/editorial-acceptance-build-21474249.json"
    acceptance = read(audit)
    require(acceptance["sourceBuild"] == BUILD and
            acceptance["status"] == "static-editorial-accepted" and
            not acceptance["unresolvedEditorialFindings"], "Russian wording is not accepted")
    for name, expected in (acceptance["authored"] | acceptance["derived"]).items():
        require(digest(ROOT / name) == expected, f"Accepted input changed: {name}")
    inventory = ROOT / acceptance["sourceInventory"]["path"]
    require(digest(inventory) == acceptance["sourceInventory"]["sha256"], "Stock inventory changed")
    stock = read(inventory)
    coverage_path = ROOT / ".asset-work/ru-editorial-cycle03/derived/coverage.json"
    coverage = read(coverage_path)
    require(coverage["counts"] == acceptance["coverage"] and not coverage["needsWording"],
            "Accepted coverage changed")
    key = lambda row: encoded(row["id"])
    units = {key(row): row for row in stock["units"]}
    protected = {key(row) for row in stock["protectedValues"]}
    direct = coverage["direct"]
    composed = coverage["composed"]
    ids = {key(row) for row in direct + composed}
    require(ids == units.keys() and len(ids) == len(direct) + len(composed),
            "Text IDs do not match the accepted source")
    edits, managed, overlays = [], [], []
    counts = Counter()
    for row in direct:
        id_key = key(row)
        unit = units[id_key]
        kind = row["id"][0]
        require(row["sourceText"] == unit["sourceText"], f"Stock text mismatch: {row['id']}")
        counts[kind] += 1
        if kind == "asset" and row["sourceText"] != row["targetText"]:
            require(id_key not in protected, f"Protected asset field: {row['id']}")
            edits.append({name: row[name] for name in ("id", "sourceText", "targetText")})
        elif kind == "managed":
            managed.append({**unit, **row})
        elif kind == "display-overlay":
            overlays.append({**unit, **row})
    templates = read(ROOT / "localization/ru/special-composed.json")["cases"]
    require(sum(len(case["variants"]) for case in templates) == 125, "Template coverage changed")
    stock_files = read(ROOT / "assets/build-21474249/text/inventory.json")["inputs"]
    manifest = dict(build=BUILD, unity=UNITY, locale="ru",
                    sourceInventorySha256=digest(inventory), editorialAcceptanceSha256=digest(audit),
                    counts=dict(serializedWrites=len(edits), retainedAssetStrings=counts["asset"] - len(edits),
                                displayAliases=len(overlays), managedEntries=len(managed),
                                composedSourceOccurrences=len(composed), composedTemplates=125,
                                textureWordingsOutsidePatch=counts["texture-wording"]),
                    stockFiles={name: stock_files[name] for name in
                                sorted({row["id"][1] for row in edits} | {"Managed/Assembly-CSharp.dll"})})
    arguments = read(ROOT / "localization/ru/managed-ui-text.json")["displayArguments"]
    adapters = dict(build=BUILD, locale="ru", displayAliases=overlays, managedEntries=managed,
                    managedDisplayArguments=arguments, composedSourceOccurrences=composed,
                    composedCases=templates)
    return manifest, edits, adapters


def build(output):
    manifest, edits, adapters = payloads()
    contents = {"asset-edits.json": encoded(edits), "adapter-data.json": encoded(adapters),
                "atlyss_ru_text_patch.py": Path(__file__).read_bytes(),
                "atlyss_unity_text.py": Path(__file__).with_name("atlyss_unity_text.py").read_bytes(),
                "README.md": (ROOT / "localization/ru-text-patch.md").read_bytes()}
    manifest["payloadSha256"] = {name: sha256(data).hexdigest() for name, data in contents.items()}
    contents["manifest.json"] = encoded(manifest)
    output.parent.mkdir(parents=True, exist_ok=True)
    with ZipFile(output, "x") as archive:
        for name, data in contents.items():
            archive.writestr(ZipInfo(name, (2026, 12, 3, 0, 0, 0)), data,
                             compress_type=ZIP_DEFLATED, compresslevel=9)
    print(json.dumps(manifest["counts"]))


def apply(bundle, source, output):
    from UnityPy import Environment
    from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator

    from atlyss_unity_text import fixed_node, read_mono

    source, output = source.resolve(), output.resolve()
    require(not output.exists() and not output.is_relative_to(source.parent),
            "Choose a new output folder outside the game installation")
    with ZipFile(bundle) as archive:
        manifest = json.loads(archive.read("manifest.json"))
        require(manifest["build"] == BUILD and manifest["unity"] == UNITY and manifest["locale"] == "ru",
                "Unsupported patch build")
        for name, expected in manifest["payloadSha256"].items():
            require(sha256(archive.read(name)).hexdigest() == expected, f"Corrupt payload: {name}")
        edits = json.loads(archive.read("asset-edits.json"))
    groups = defaultdict(lambda: defaultdict(list))
    seen = set()
    for row in edits:
        kind, file, object_id, path = row["id"]
        location = (file, object_id, tuple(path))
        require(kind == "asset" and path and Path(file).name == file and location not in seen,
                f"Invalid serialized locator: {row['id']}")
        require(isinstance(row["sourceText"], str) and isinstance(row["targetText"], str)
                and row["sourceText"] != row["targetText"], f"Invalid text change: {row['id']}")
        seen.add(location)
        groups[file][object_id].append(row)
    require(len(edits) == manifest["counts"]["serializedWrites"], "Patch field count changed")
    require(set(groups) | {"Managed/Assembly-CSharp.dll"} == manifest["stockFiles"].keys(),
            "Unexpected stock file set")
    for name, expected in manifest["stockFiles"].items():
        require(digest(source / name) == expected, f"Stock build fingerprint mismatch: {name}")

    generator = TypeTreeGenerator(UNITY)
    generator.load_local_dll_folder(str(source / "Managed"))
    type_cache = {}
    output.parent.mkdir(parents=True, exist_ok=True)
    receipt = {}
    with tempfile.TemporaryDirectory(prefix=".atlyss-ru-", dir=output.parent) as temporary:
        staged = Path(temporary) / "ATLYSS_Data"
        staged.mkdir()
        for file, objects in sorted(groups.items()):
            environment = Environment()
            environment.path = str(source)
            environment.typetree_generator = generator
            original = environment.load_file(str(source / file))
            stock, trees = {}, {}
            for object_id, changes in objects.items():
                obj = original.objects[object_id]
                stock[object_id] = obj.get_raw_data()
                try:
                    if obj.type.name == "MonoBehaviour" and not obj.serialized_type.node:
                        script = obj.parse_monobehaviour_head().m_Script.deref_parse_as_object()
                        class_key = (script.m_AssemblyName, script.m_Namespace, script.m_ClassName)
                        if class_key not in type_cache:
                            type_cache[class_key] = fixed_node(obj)
                        node, corrected = type_cache[class_key]
                    else:
                        node, corrected = obj._get_typetree_node(), False
                    tree, _ = read_mono(obj, node, corrected)
                except Exception as error:
                    raise ValueError(f"Cannot parse stock object: {file}/{object_id}") from error
                trees[object_id] = (node, corrected)
                for row in changes:
                    parent, field = field_parent(tree, row["id"][3])
                    require(parent[field] == row["sourceText"], f"Stock field mismatch: {row['id']}")
                    parent[field] = row["targetText"]
                obj.save_typetree(tree, nodes=node)
            path = staged / file
            path.write_bytes(original.save())
            readback = Environment()
            readback.path = str(source)
            readback.typetree_generator = generator
            patched = readback.load_file(str(path))
            require(original.objects.keys() == patched.objects.keys(), f"Object IDs changed: {file}")
            require([(x.path, x.type, x.guid) for x in original.externals] ==
                    [(x.path, x.type, x.guid) for x in patched.externals], f"External references changed: {file}")
            for object_id, obj in patched.objects.items():
                old = original.objects[object_id]
                require(obj.type == old.type, f"Object type changed: {file}/{object_id}")
                raw = obj.get_raw_data()
                if object_id not in objects:
                    require(raw == old.get_raw_data(), f"Untouched object changed: {file}/{object_id}")
                    continue
                require(raw == old.data, f"Serialized payload mismatch: {file}/{object_id}")
                node, corrected = trees[object_id]
                tree, _ = read_mono(obj, node, corrected)
                for row in objects[object_id]:
                    parent, field = field_parent(tree, row["id"][3])
                    require(parent[field] == row["targetText"], f"Output field mismatch: {row['id']}")
                    parent[field] = row["sourceText"]
                obj.save_typetree(tree, nodes=node)
                require(obj.data == stock[object_id],
                        f"Non-text bytes changed: {file}/{object_id}")
            receipt[file] = dict(stockSha256=manifest["stockFiles"][file], stagedSha256=digest(path),
                                 changedObjects=len(objects), unchangedObjects=len(original.objects) - len(objects),
                                 writtenFields=sum(map(len, objects.values())))
            print(file, receipt[file]["writtenFields"], flush=True)
        for name, expected in manifest["stockFiles"].items():
            require(digest(source / name) == expected, f"Stock file changed during staging: {name}")
        (staged / "static-verification.json").write_bytes(encoded(
            dict(build=BUILD, locale="ru", bundleSha256=digest(bundle), files=receipt,
                 runtime="unrun", visual="unrun")))
        require(not output.exists(), f"Output appeared during staging: {output}")
        staged.rename(output)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    actions = parser.add_subparsers(dest="action", required=True)
    pack = actions.add_parser("build", help="Create the data-only patch archive from accepted inputs")
    pack.add_argument("bundle", type=Path)
    stage = actions.add_parser("stage", help="Produce and verify patched assets in an isolated folder")
    stage.add_argument("bundle", type=Path)
    stage.add_argument("source", type=Path, metavar="STOCK_ATLYSS_DATA")
    stage.add_argument("output", type=Path, metavar="NEW_OUTPUT_FOLDER")
    args = parser.parse_args()
    if args.action == "build":
        build(args.bundle)
    else:
        apply(args.bundle, args.source, args.output)


if __name__ == "__main__":
    main()
