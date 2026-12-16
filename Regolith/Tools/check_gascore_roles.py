"""Run before every deploy: GasCore rejects the WHOLE registry (and the game starts broken) if a reaction input names a role its gas does not declare.
A role other than Reactant must be in the gas's own combustion.roles (this mod's definitions, or the vanilla gases in gascore_roles_vanilla.json). Exit 1 on a problem.
Note: gases from other packs (halogens, noble gases, coal gas) are not read here, so a reaction using them is reported as unknown, not as a failure."""
import glob, json, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.join(HERE, '..', 'Data', 'GasCore')
def load(p): return json.load(open(p, encoding='utf-8-sig'))
def gases(x):
    if isinstance(x, dict):
        if 'key' in x and 'combustion' in x: yield x
        for y in x.values(): yield from gases(y)
    elif isinstance(x, list):
        for y in x: yield from gases(y)
roles = {k: set(v) for k, v in load(os.path.join(HERE, 'gascore_roles_vanilla.json')).items()}
for f in glob.glob(os.path.join(ROOT, 'definitions', '*.json')):
    for g in gases(load(f)): roles[g['key']] = set(g['combustion']['roles'])
bad = 0
for f in glob.glob(os.path.join(ROOT, 'reactions', '*.json')):
    for r in load(f)['reactions']:
        for i in r['inputs']:
            if i['gas'] not in roles: print('unknown gas (other pack?)', i['gas'], r['id'])
            elif i['role'] != 'Reactant' and i['role'] not in roles[i['gas']]: print('ROLE MISMATCH', r['id'], i['gas'], i['role']); bad += 1
print('gascore role check:', bad, 'problems'); sys.exit(1 if bad else 0)
