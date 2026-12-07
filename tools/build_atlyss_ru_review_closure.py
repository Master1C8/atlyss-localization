"""Build the first ATLYSS Russian dependency-aware editorial review packet."""

import argparse
from collections import defaultdict
from hashlib import sha256
import json
from pathlib import Path
import re

from verify_atlyss_ru_special import identity


def read(path):
    return json.loads(Path(path).read_bytes())


def digest(path):
    return sha256(Path(path).read_bytes()).hexdigest()


def reviewed_artifacts(revision):
    for group in ("authored", "derived", "auditPackets"):
        for path, expected in revision[group].items():
            if digest(path) != expected:
                raise ValueError(f"Editorial revision hash changed: {path}")
    for group in ("registry", "editIntent"):
        entry = revision[group]
        if digest(entry["path"]) != entry["sha256"]:
            raise ValueError(f"Invalid revision reference: {group}")
    return {Path(path).stem: path for path in revision["derived"]}


def keyed(rows):
    return {identity(row["id"]): row for row in rows}


def composed_variants(path):
    return {(case["id"], i): row for case in read(path)["cases"]
            for i, row in enumerate(case["variants"], 1)}


def scene_neighbors(selected, units, context):
    """Include a touched dialogue branch and the choices that actually enter it."""
    branches = defaultdict(set)
    for key in selected:
        if key[0] != "asset":
            continue
        field = key[-1]
        if field[:1] in {("_dialogBranches",), ("_introductionBranches",)}:
            branches[key[1:3]].add(field[:2])
        elif field[:1] in {("_localDialogBranch",), ("_questAcceptResponses",),
                            ("_questCompleteResponses",), ("_shopkeepResponses",),
                            ("_shopkeepRejections",)}:
            branches[key[1:3]].add(field[:1])

    result = set()
    controls = {}
    for key in units:
        if key[0] != "asset" or key[1:3] not in branches:
            continue
        field = key[-1]
        group = branches[key[1:3]]
        if any(field[:len(branch)] == branch for branch in group):
            result.add(key)
        if field[-1] == "_selectionCaption" and key[1:3] in context:
            node = context[key[1:3]]["fields"]
            for step in field[:-1]:
                node = node[step]
            branch = node["_setDialogIndex"]
            if key in result or ("_dialogBranches", branch) in group:
                result.add(key)
                controls[key] = branch
    return result, controls


def test_patterns(rule, source, before, after):
    source_pattern = rule.get("source")
    if source_pattern and rule.get("limitMarkupOnlyToComposed"):
        source_pattern = source_pattern.replace("|<color=", "")
    target_pattern = rule.get("target")
    return bool(
        (source_pattern and re.search(source_pattern, source, re.IGNORECASE))
        or (target_pattern and any(re.search(target_pattern, s, re.IGNORECASE) for s in (before, after)))
    )


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("revision", type=Path)
    cli.add_argument("rules", type=Path)
    cli.add_argument("output", type=Path)
    args = cli.parse_args()
    revision = read(args.revision)
    rules = read(args.rules)
    artifacts = reviewed_artifacts(revision)
    registry = read(revision["registry"]["path"])
    inventory_path = registry["sourceInventory"]["path"]
    if digest(inventory_path) != revision["sourceInventorySha256"]:
        raise ValueError("Shared source inventory differs from the complete semantic audit")
    inventory = read(inventory_path)
    units = keyed(inventory["units"])
    protected = keyed(inventory["protectedValues"])
    baseline_path = ".asset-work/ru-coverage-v9.json"
    intent = read(revision["editIntent"]["path"])
    if digest(baseline_path) != intent["baselineCoverageSha256"]:
        raise ValueError("Wrong baseline coverage")
    before = keyed(read(baseline_path)["direct"])
    current_report = read(artifacts["coverage"])
    after = keyed(current_report["direct"])
    if list(before) != list(after) or current_report["needsWording"]:
        raise ValueError("Coverage or direct IDs changed")
    changed_direct = {k for k in before if before[k]["targetText"] != after[k]["targetText"]}
    if changed_direct != {identity(row["id"]) for row in intent["editedDirectUnits"]}:
        raise ValueError("Actual direct changes differ from the reviewed edit intent")

    composed_path = registry["localeDecisions"]["ru"]["composed"]
    old_variants = composed_variants(Path(revision["baselineAuthoredRoot"]) / "special-composed.json")
    new_variants = composed_variants(composed_path)
    if list(old_variants) != list(new_variants):
        raise ValueError("Composed structure changed")
    variant_changes = {k for k in old_variants if old_variants[k] != new_variants[k]}
    if variant_changes != {(row["case"], row["variant"]) for row in intent["editedComposedVariants"]}:
        raise ValueError("Actual composed changes differ from the reviewed edit intent")
    variant_ids = {key: {identity(i) for i in r["sourceIds"]} for key, r in new_variants.items()}
    changed = changed_direct | (set().union(*(variant_ids[k] for k in variant_changes)) & units.keys())
    regress_cases = set(rules["regressionCases"])
    template_selection = {k for k in new_variants if k[0] in regress_cases or variant_ids[k] & changed}
    template_context = set().union(*(variant_ids[k] for k in template_selection))

    source_objects = "assets/build-21474249/text/source-objects.jsonl"
    objects = {(row["file"], row["pathId"]): row for row in map(json.loads, Path(source_objects).open())}
    scene, choice_destinations = scene_neighbors(changed, units, objects)

    quest_path = "assets/build-21474249/quest-objectives.json"
    quests = read(quest_path)["entries"]
    quest_objects = {(r["file"], r["pathId"]) for r in quests}
    touched_quests = set()
    for key in changed:
        loc = key[2:4] if key[0] == "display-overlay" else key[1:3] if key[0] == "asset" else ()
        if loc in quest_objects:
            touched_quests.add(loc)
    quest_requirements = [q for q in quests if (q["file"], q["pathId"]) in touched_quests]
    quest_targets = {identity(i["displayId"]) for q in quest_requirements
                     for group in ("itemRequirements", "creepRequirements") for i in q[group]}
    protected_triggers = {("asset", q["file"], q["pathId"],
                           ("_questObjective", "_questTriggerRequirements", trigger["index"], "_questTriggerTag"))
                          for q in quest_requirements for trigger in q["triggerRequirements"]}
    scene |= quest_targets | {
        k for k in units if (k[0] == "asset" and k[1:3] in touched_quests)
        or (k[:2] == ("display-overlay", "quest-title") and k[2:4] in touched_quests)
    }

    changed_source = {units[k]["sourceText"] for k in changed if units[k]["sourceText"].strip()}
    changed_target = {table[k]["targetText"] for k in changed_direct for table in (before, after)}
    repetitions = {k for k, v in units.items() if v["sourceText"] in changed_source
                   or (k in after and after[k]["targetText"] in changed_target)}

    managed_methods = {k[2] for k in changed if k[0] == "managed"}
    alias_bindings = defaultdict(set)
    for key in changed_direct:
        if key[0] == "display-overlay" and key[1] in rules["changedRoleContexts"]:
            alias_bindings[key[2:4]].update(rules["changedRoleContexts"][key[1]])
    runtime = (template_context & units.keys()) | {
        k for k in units if (k[0] == "managed" and k[2] in managed_methods)
        or (k[0] == "asset" and k[-1][-1] in alias_bindings.get(k[1:3], ()))
    }

    lexical_groups = defaultdict(set)
    regressions = defaultdict(set)
    for key, row in units.items():
        source = row["sourceText"]
        old = before.get(key, {}).get("targetText", "")
        new = after.get(key, {}).get("targetText", "")
        for rule in rules["lexicalDependencies"]:
            if test_patterns(rule, source, old, new):
                lexical_groups[rule["id"]].add(key)
        for rule in rules["regressions"]:
            role_matches = key[0] == "display-overlay" and key[1] in rule.get("roles", ())
            if key[0] in rule.get("kinds", ()) or role_matches or test_patterns(rule, source, "", ""):
                regressions[rule["id"]].add(key)
    regressions["composed-consumers"].update(template_context & units.keys())
    components = {"scene": scene, "repetitions": repetitions, "glossary-referents": set().union(*lexical_groups.values()),
                  "runtime-bindings": runtime, "regressions": set().union(*regressions.values())}
    closure = changed | set().union(*components.values())

    technical = (template_context & protected.keys()) | protected_triggers
    technical |= {identity(k) for k in rules["requiredProtectedSource"]}
    technical |= {k for k in protected if k[0] == "managed" and k[2] in managed_methods}
    technical |= {("asset", *k[2:]) for k in closure if k[0] == "display-overlay"}
    if not technical <= protected.keys() or not closure <= units.keys():
        raise ValueError("Review set contains unexplained source IDs")

    managed_source = "assets/build-21474249/text/managed-literals.jsonl"
    managed_rows = {(row["file"], row["methodToken"], row["ilOffset"]): row
                    for row in map(json.loads, Path(managed_source).open())}
    template_index = defaultdict(list)
    for k in sorted(template_selection):
        for source_id in variant_ids[k]:
            template_index[source_id].append(k)

    args.output.mkdir(exist_ok=False)
    evidence = {}

    def emit(name, iterable):
        path = args.output / f"{name}.jsonl"
        count = 0
        with path.open("x", encoding="utf-8", newline="\n") as f:
            for entry in iterable:
                f.write(json.dumps(entry, ensure_ascii=False, separators=(",", ":")) + "\n")
                count += 1
        evidence[name] = {"path": path.name, "rows": count, "sha256": digest(path)}

    emit("changed-ids", (k for k in units if k in changed))
    emit("closure-ids", (k for k in units if k in closure))
    for name, ids in components.items():
        emit(name, (k for k in units if k in ids))
    for name, ids in sorted({**lexical_groups, **regressions}.items()):
        emit(f"component-{name}", (k for k in units if k in ids))
    emit("review-rows", ({"id": k, "source": row["sourceText"],
                          "previous": before.get(k, {}).get("targetText"),
                          "current": after.get(k, {}).get("targetText"),
                          "templates": template_index.get(k, []),
                          **({"nextBranch": choice_destinations[k]} if k in choice_destinations else {}),
                          **({"callSite": {f: managed_rows[k[1:]][f] for f in ("type", "method", "followingMemberNames")}}
                             if k[0] == "managed" else {})}
                         for k, row in units.items() if k in closure))
    emit("protected-context", (row for k, row in protected.items() if k in technical))
    emit("quest-requirements", quest_requirements)
    emit("composed-variants", ({"case": k[0], "variant": k[1], "previous": old_variants[k], "current": new_variants[k]}
                              for k in new_variants if k in template_selection))
    emit("texture-wording", read(registry["localeDecisions"]["ru"]["textureWording"])["entries"])

    pins = {str(p): digest(p) for p in (args.revision, args.rules, Path(__file__).resolve(), inventory_path,
                                       baseline_path, source_objects, quest_path, managed_source, composed_path,
                                       registry["localeDecisions"]["ru"]["textureWording"])}
    manifest = {"version": 1, "locale": "ru", "build": 21474249,
                "changedSourceIds": len(changed), "changedDirectIds": len(changed_direct),
                "changedComposedVariants": len(variant_changes), "closureSourceIds": len(closure),
                "protectedContextIds": len(technical), "newline": "UTF-8 JSONL with a terminating LF per row",
                "reviewSet": "closure-ids", "inputSha256": pins,
                "glossarySha256": revision["glossarySha256"], "files": evidence,
                "nonTextChecks": rules["nonTextChecks"], "independentReview": "pending"}
    (args.output / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n")
    print(json.dumps({k: manifest[k] for k in ("changedSourceIds", "changedDirectIds",
                     "changedComposedVariants", "closureSourceIds", "protectedContextIds")}))


if __name__ == "__main__":
    main()
