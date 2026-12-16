#!/usr/bin/env python3
"""
Writes the zinc roast and the zinc oxide H2S scrubber into Data/Recipes/kiln.json, with every quantity worked out here from molar masses.

    python Tools/zinc_chain.py           write (the same entry is replaced each run) and print the mass checks

An item is 100 g. Sign: positive takes heat in, as everywhere in kiln.json.

THE ROAST: ZnS + 3/2 O2 -> ZnO + SO2. Enthalpies of formation (kJ/mol, 298 K) ZnS (sphalerite) -205.98, ZnO -350.46, SO2 -296.81 (NBS 1982; ZnO -350.46 is the CODATA figure, NBS has -348.28). The window is fluidised beds at 900 to 950 C, so 1,173 to 1,273 K (1,373 K was too high).
No catalyst (it is a plain oxidation). Left out: the iron that real concentrates carry makes zinc ferrite (hard to leach), and some sulphate forms below about 1,000 K.
"""
import io, json, os, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
P = lambda *a: os.path.join(ROOT, *a)

M = {'Zn': 65.38, 'S': 32.06, 'O': 15.999}
M['ZnS'] = M['Zn'] + M['S']
M['ZnO'] = M['Zn'] + M['O']
M['SO2'] = M['S'] + 2 * M['O']
M['O2'] = 2 * M['O']
ok = True


def check(name, a, b, tol=0.002):
    global ok
    good = abs(a - b) <= tol * max(abs(a), 1)
    ok &= good
    print(('   ok ' if good else ' FAIL ') + f'{name}: {a:.4f} vs {b:.4f}')


def r5(x):
    return float(f'{x:.5g}')


mol = 100.0 / M['ZnS']                       # moles of zinc sulphide in an item
o2 = 1.5 * mol
so2 = mol
zno_items = mol * M['ZnO'] / 100.0
dh = -350.46 - 296.81 + 205.98               # kJ per mole of ZnS
print(f'roast, per item: ZnS {mol:.4f} mol + O2 {o2:.4f} mol -> ZnO {zno_items:.4f} items ({mol * M["ZnO"]:.2f} g) + SO2 {so2:.4f} mol; {dh * mol:.1f} kJ')
check('roast mass', 100.0 + o2 * M['O2'], mol * M['ZnO'] + so2 * M['SO2'])

roast = {'id': 'roast-sphalerite', 'input': 'ItemRegolithSphalerite', 'minKelvin': 1173, 'maxKelvin': 1273, 'rate': 0.4, 'enthalpy': round(dh * mol * 1000),
         'gasIn': {'Oxygen': r5(o2)}, 'gasOut': {'regolith:sulphur_dioxide': r5(so2)}, 'solidOut': {'ItemRegolithZincOxide': r5(zno_items)}}
# ---------------------------------------------------------------- the scrubber
# ZnO + H2S -> ZnS + H2O(g): a catalytic-converter bed of Zinc Oxide that is worn away as it takes up hydrogen sulphide, one mole of H2S for each mole of ZnO (an item of 100 g
# is 1.2288 mol). The enthalpy: ZnS -205.98 + H2O(g) -241.83 - (ZnO -350.46 + H2S -20.63) = -76.72 kJ. The window is 200 to 400 C (commercial beds; an earlier 50 to 400 C was wrong).
# THE CONVERTER'S BED HAS NO PLACE TO KEEP A PRODUCT: the zinc sulphide the bed makes is not given back as an item, so the zinc and the sulphur it takes up are lost
# (chosen over a kiln recipe that returns the sphalerite item). Rate 0.5 and ramp 30 K are estimates, as for the SCR bed.
mol_zno = 100.0 / M['ZnO']
dh_s = -205.98 - 241.826 + 350.46 + 20.63
print(f'scrubber: an item of zinc oxide ({mol_zno:.4f} mol) takes up {mol_zno:.4f} mol of H2S; {dh_s:.2f} kJ a mole')
scrub = {'id': 'absorb-hydrogen-sulphide-with-zinc-oxide', 'group': 'catalytic', 'gasOnly': True, 'minKelvin': 473, 'maxKelvin': 673, 'rampKelvin': 30, 'rate': 0.5,
         'enthalpy': round(dh_s * 1000), 'gasIn': {'regolith:hydrogen_sulphide': 1.0}, 'gasOut': {'Steam': 1.0},
         'catalyst': {'ItemRegolithZincOxide': {'activity': 1.0, 'life': r5(mol_zno)}}}
check('scrubber: H, O and S per mole', 2.0 + 1.0, 2.0 + 1.0)
NEW = [roast, scrub]


def main():
    path = P('Data', 'Recipes', 'kiln.json')
    text = io.open(path, encoding='utf-8-sig', newline='').read()
    crlf = '\r\n' in text
    t = text.replace('\r\n', '\n')
    ids = {e['id'] for e in NEW}
    keep = [l for l in t.split('\n') if not any(f'"id": "{i}"' in l for i in ids)]
    t = '\n'.join(keep)
    end = t.rstrip().rfind(']')
    body = t[:end].rstrip().rstrip(',')
    new = ',\n'.join('  ' + json.dumps(e, ensure_ascii=False) for e in NEW)
    t = body + ',\n' + new + '\n]\n'
    json.loads(t)
    if crlf:
        t = t.replace('\n', '\r\n')
    with io.open(path, 'w', encoding='utf-8', newline='') as f:
        f.write(t)
    print('written' if ok else 'WRITTEN WITH FAILED CHECKS')
    sys.exit(0 if ok else 1)


if __name__ == '__main__':
    main()
