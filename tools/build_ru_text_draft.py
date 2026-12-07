"""Build a source-bound, non-installable draft of the authored Russian packets."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import unicodedata

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / 'assets/build-21474249/text'
DRAFT = ROOT / 'localization/ru'
GLOSSARY = ROOT.parent / 'SiteForMods/data/games/atlyss'

def sha(raw):
    return hashlib.sha256(raw).hexdigest()

def json_lines(name):
    return [json.loads(line) for line in (SOURCE / name).read_bytes().splitlines()]

def index(rows, identity):
    result = {}
    for row in rows:
        key = identity(row)
        if key in result:
            raise ValueError(f'Duplicate source identity: {key}')
        result[key] = row
    return result

def table(name, columns):
    for line in (DRAFT / name).read_text().splitlines():
        fields = line.split('|')
        if len(fields) != columns or any(not part for part in fields):
            raise ValueError(f'Unexpected fields in {name}: {line}')
        yield fields

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    serialized = index(json_lines('serialized-strings.jsonl'),
                       lambda row: (row['file'], row['pathId'], tuple(row['field'])))
    managed = index(json_lines('managed-literals.jsonl'),
                    lambda row: (row['methodToken'], row['ilOffset']))
    ru = json.loads((GLOSSARY / 'glossary-translations.json').read_bytes())['ru']
    glossary_hash = sha(json.dumps(ru, ensure_ascii=False, separators=(',', ':')).encode())
    assert glossary_hash == 'b119315c2f30e80533c08938764489f286b7b5f815d90802f33dc5913d82f3d0'
    fields = {}
    def store(file, path_id, field, target, mechanism='serialized-text'):
        key = (file, int(path_id), tuple(field))
        assert key not in fields and key in serialized, key
        row = serialized[key]
        original = row['value']
        if row['role'] == 'preserve-exactly':
            assert mechanism == 'display-overlay' and field == ['_questName'], key
        if field == ['_questDescription']:
            target = target.replace('↵','\n')
            suffix = original[len(original.rstrip()):]
            target += suffix
        assert re.findall(r'<[^<>]+>', target) == re.findall(r'<[^<>]+>', original), key
        assert re.findall(r'\d+', target) == re.findall(r'\d+', original), key
        assert target.count('\n') == original.count('\n'), key
        assert unicodedata.is_normalized('NFC', target), key
        fields[key] = dict(file=file,pathId=int(path_id),field=field,
                           source=original,target=target,mechanism=mechanism)

    progress_quests = set()
    progress_groups = []
    for file, path_id, index_value, prefix, suffix in table('quest-progress.psv', 5):
        path = ['_questObjective','_questTriggerRequirements',int(index_value)]
        store(file,path_id,path+['_prefix'],prefix)
        store(file,path_id,path+['_suffix'],suffix)
        trigger = serialized[file,int(path_id),tuple(path+['_questTriggerTag'])]
        assert trigger['role'] == 'preserve-exactly'
        progress_quests.add((file,path_id))
        progress_groups.append(dict(file=file,pathId=int(path_id),groupPath=path,
                                    preservedTriggerKey=trigger['value'],text=prefix+' '+suffix))
    expected = {(row['file'],row['pathId'],tuple(row['field']))
                for row in serialized.values()
                if tuple(row['field'][:2]) == ('_questObjective','_questTriggerRequirements')
                and row['field'][-1] in ('_prefix','_suffix')}
    assert len(expected) == 50 and set(fields) == expected

    descriptions = set()
    for file,path_id,description in table('quest-descriptions.psv',3):
        store(file,path_id,['_questDescription'],description)
        descriptions.add((file,path_id))
    label_quests = set()
    for file,path_id,title,return_prompt in table('quest-labels.psv',4):
        store(file,path_id,['_questName'],title,'display-overlay')
        store(file,path_id,['_questCompleteReturnMessage'],return_prompt)
        label_quests.add((file,path_id))
    assert progress_quests == descriptions == label_quests

    source_pin = 'f24931d26ccf21bd59d24afe4bae497d12dd35dffe625518842e3f34019ffb07'
    assert sha((SOURCE / 'serialized-strings.jsonl').read_bytes()) == source_pin
    speakers = (
        ('angela', 'dialogData_angela', 89354, 73),
        ('enok', 'dialogData_enok', 89369, 64),
        ('sally', 'dialogData_Sally', 89408, 59),
        ('zuula', 'dialogData_zuula', 89431, 25),
        ('ammagon', '_dialog_ammagon', 89339, 31),
    )
    branch_sets = []
    for speaker, asset_name, path_id, count in speakers:
        units = [row for row in serialized.values()
                 if row['file'] == 'resources.assets' and row['pathId'] == path_id
                 and row['name'] == asset_name and row['class'] == 'ScriptableDialogData'
                 and row['role'] == 'display-text']
        targets = list(table(f'dialog-{speaker}.psv',2))
        assert len(units) == len(targets) == count, speaker
        for number, (row, (index_value, target)) in enumerate(zip(units,targets),1):
            assert int(index_value) == number, (speaker,index_value)
            original = row['value']
            target += original[len(original.rstrip()):]
            store(row['file'],row['pathId'],row['field'],target)
        controls = [{'field':row['field'], 'value':row['value']} for row in serialized.values()
                    if row['file'] == 'resources.assets' and row['pathId'] == path_id
                    and row['role'] != 'display-text']
        assert controls
        branch_sets.append(dict(speaker=speaker, pathId=path_id, displayUnits=count, preservedControls=controls))
    voices = {}
    for token,offset,translation in table('colossus-dialogue.psv',3):
        key = int(token),int(offset)
        assert key not in voices and key in managed
        row = managed[key]
        assert row['type'] == 'CreepBehavior_kingGolem'
        assert row['method'] == 'Handle_KingGolemServerParams'
        assert unicodedata.is_normalized('NFC',translation)
        voices[key] = dict(file=row['file'],methodToken=int(token),ilOffset=int(offset),
                           source=row['value'],target=translation,
                           selector='first-assistance' if int(offset) < 700 else 'repeat-assistance')
    assert tuple(voices) == tuple((100663581,off) for off in (596,604,612,620,628,636,738,746,754,762,770))

    document = dict(build='21474249',locale='ru',status='reviewable-partial-draft',
                    glossarySha256=glossary_hash,
                    sourceSha256={name:sha((SOURCE/name).read_bytes())
                                  for name in ('serialized-strings.jsonl','managed-literals.jsonl')},
                    fields=list(fields.values()),progressGroups=progress_groups,dialogueBranchSets=branch_sets,
                    managedDialogue=list(voices.values()))
    with args.output.open('x') as f:
        json.dump(document,f,ensure_ascii=False,indent=2)
        f.write('\n')
    print(f'{len(fields)} serialized/display fields for {len(descriptions)} quests and their NPCs; {len(voices)} Colossus dialogues.')

if __name__ == '__main__':
    main()
