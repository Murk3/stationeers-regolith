#!/usr/bin/env python3
"""
Writes the heat-only breakdowns of the oxide-making salts into Data/Recipes/kiln.json.

    python Tools/molten_decomposers.py     write (each id is replaced on every run) and print the checks

  decompose-sodium-peroxide     2 Na2O2 -> 2 Na2O + O2          +96.65 kJ a mole Na2O2 (NBS Na2O2 -510.87, Na2O -414.22). Real onset: oxygen loss from about 770 to 870 K, before the melt
                                (948 K); 823 K is the middle of that range.
  decompose-sodium-nitrite      2 NaNO2 -> Na2O + NO + NO2      +213.6 kJ a mole NaNO2 (NaNO2 -359, Na2O -414.22, NO +90.29, NO2 +33.2). Stable to about 570 K and
                                oxidising toward nitrate in air from about 670 K, oxide from about 770 K (not better than 50 K): 773 K is the chosen value.
  decompose-potassium-nitrite   2 KNO2 -> K2O + N2 + 3/2 O2     +188.2 kJ a mole KNO2 (KNO2 -369.8 is RECALLED, K2O -363.17 JANAF). Goes to completion above 1,073 K.
The rate 0.3 is the other breakdowns' (an estimate). Not modelled: sodium nitrite taking oxygen to nitrate in air; the oxides taking water and carbon dioxide back.
"""
import io, json, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
P = lambda *a: os.path.join(ROOT, *a)
M = {'Na2O2': 77.98, 'NaNO2': 69.00, 'KNO2': 85.10, 'Na2O': 61.98, 'K2O': 94.20}
r5 = lambda x: round(x, 5)

def recipe(rid, src, minK, per_mol_h, gas, solid, cmp_atoms):
    mol = 100.0 / M[src]
    return {'id': rid, 'input': {'Na2O2': 'ItemRegolithSodiumPeroxide', 'NaNO2': 'ItemRegolithSodiumNitrite', 'KNO2': 'ItemRegolithPotassiumNitrite'}[src],
            'minKelvin': minK, 'rate': 0.3, 'enthalpy': int(round(per_mol_h * mol)),
            'gasOut': {k: r5(v * mol) for k, v in gas.items()}, 'solidOut': {k: r5(v * mol * M[m] / 100.0) for k, (v, m) in solid.items()}}

NEW = [
    recipe('decompose-sodium-peroxide', 'Na2O2', 823, 96650, {'Oxygen': 0.5}, {'ItemRegolithSodiumOxide': (1.0, 'Na2O')}, None),
    recipe('decompose-sodium-nitrite', 'NaNO2', 773, 213600, {'regolith:nitric_oxide': 0.5, 'regolith:nitrogen_dioxide': 0.5}, {'ItemRegolithSodiumOxide': (0.5, 'Na2O')}, None),
    recipe('decompose-potassium-nitrite', 'KNO2', 1073, 188200, {'Nitrogen': 0.5, 'Oxygen': 0.75}, {'ItemRegolithPotassiumOxide': (0.5, 'K2O')}, None),
]

def check():
    mass = {'Oxygen': 31.998, 'Nitrogen': 28.014, 'regolith:nitric_oxide': 30.006, 'regolith:nitrogen_dioxide': 46.005}
    for r in NEW:
        src = {'ItemRegolithSodiumPeroxide': 'Na2O2', 'ItemRegolithSodiumNitrite': 'NaNO2', 'ItemRegolithPotassiumNitrite': 'KNO2'}[r['input']]
        out = sum(mass[k] * v for k, v in r['gasOut'].items()) + sum(v * 100.0 for v in r['solidOut'].values())
        print(f'{r["id"]}: 100 g in, {out:.2f} g out, {r["enthalpy"]/1000:.1f} kJ an item')
        assert abs(out - 100.0) < 0.5, r['id']

def main():
    check()
    path = P('Data', 'Recipes', 'kiln.json')
    text = io.open(path, encoding='utf-8-sig', newline='').read()
    crlf = '\r\n' in text
    t = text.replace('\r\n', '\n')
    ids = {e['id'] for e in NEW}
    t = '\n'.join(l for l in t.split('\n') if not any(f'"id": "{i}"' in l for i in ids))
    end = t.rstrip().rfind(']')
    body = t[:end].rstrip().rstrip(',')
    t = body + ',\n' + ',\n'.join('  ' + json.dumps(e, ensure_ascii=False) for e in NEW) + '\n]\n'
    json.loads(t)
    if crlf:
        t = t.replace('\n', '\r\n')
    with io.open(path, 'w', encoding='utf-8', newline='') as f:
        f.write(t)
    print('written')


if __name__ == '__main__':
    main()
