"""Read stock Unity hierarchy paths for ATLYSS text bindings, without running Unity."""
import argparse
from functools import lru_cache
from pathlib import Path

from UnityPy import Environment

from atlyss_ru_text_patch import BUILD, ROOT, digest, encoded, read, require
from build_atlyss_language_pack import GAME_OBJECTS, rows


def extract(source):
    source = source.resolve()
    fingerprints = read(ROOT / "assets/build-21474249/text/inventory.json")["inputs"]
    environment = Environment()
    environment.path = str(source)
    loaded = {}

    def asset(name):
        if name not in loaded:
            require(digest(source / name) == fingerprints[name], f"Stock asset mismatch: {name}")
            loaded[name] = environment.load_file(str(source / name))
        return loaded[name]

    def pointer(file, ref):
        if not ref["m_PathID"]:
            return None
        file_id = ref["m_FileID"]
        target = file if not file_id else Path(asset(file).externals[file_id - 1].path).name
        return target, ref["m_PathID"]

    @lru_cache(maxsize=None)
    def tree(file, number):
        return asset(file).objects[number].read_typetree()

    def transform(file, value):
        for entry in value["m_Component"]:
            component = pointer(file, entry["component"])
            if component and asset(component[0]).objects[component[1]].type.name in ("Transform", "RectTransform"):
                return component
        raise ValueError("GameObject has no transform")

    @lru_cache(maxsize=None)
    def ancestry(file, number):
        node = tree(file, number)
        parent = pointer(file, node["m_Father"])
        obj = pointer(file, node["m_GameObject"])
        return (*ancestry(*parent), tree(*obj)["m_Name"]) if parent else (tree(*obj)["m_Name"],)

    build = next(obj for obj in asset("globalgamemanagers").objects.values()
                 if obj.type.name == "BuildSettings")
    scenes = {f"level{index}": Path(path).stem for index, path in enumerate(build.read_typetree()["scenes"])}
    result = []
    for row in rows(GAME_OBJECTS):
        if row["class"] not in ("DialogTrigger", "UnityEngine.UI.Text", "UnityEngine.UI.Dropdown",
                                "TMPro.TextMeshPro", "TMPro.TextMeshProUGUI", "TextMesh", "ResourceEntity"):
            continue
        file = row["file"]
        obj = pointer(file, row["gameObject"])
        if not obj:
            continue
        path = ancestry(*transform(obj[0], tree(*obj)))
        if "gameObjectName" in row:
            require(path[-1] == row["gameObjectName"], f"Stock name mismatch: {file}/{row['pathId']}")
        binding = {"file": file, "pathId": row["pathId"], "path": path, "scene": scenes.get(file, "")}
        if row["class"] == "DialogTrigger" and row["fields"]["_useLocalDialogBranch"] and file in scenes:
            dialog = pointer(file, row["fields"]["_scriptDialogData"])
            if dialog:
                scriptable = asset(dialog[0]).objects[dialog[1]].parse_monobehaviour_head()
                script = scriptable.m_Script.deref_parse_as_object()
                require(script.m_ClassName == "ScriptableDialogData" and scriptable.m_Name,
                        f"Unexpected dialogue identity: {dialog}")
                binding.update(dialog=list(dialog), dialogName=scriptable.m_Name)
        result.append(binding)
    return {"build": BUILD, "stockSourceObjectsSha256": digest(GAME_OBJECTS),
            "gameFilesSha256": {name: fingerprints[name] for name in sorted(loaded)}, "bindings": result}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stock", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    data = extract(args.stock)
    with args.output.open("xb") as output:
        output.write(encoded(data))
    print(len(data["bindings"]), "stock hierarchy bindings")
