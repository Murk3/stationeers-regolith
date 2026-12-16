#!/usr/bin/env python3
"""
Writes the peroxide acid recipe (SO2 + H2O2) into Data/Recipes/kiln.json.

    python Tools/peroxide_acid.py          write (the same entry is replaced each run) and print the checks

SO2 + H2O2 -> H2SO4 in the Gas Absorber, as liquid hydrogen peroxide goes in and liquid sulphuric acid comes out. Heat, NBS (Wagman 1982): H2SO4(l) -813.99,
SO2(g) -296.83, H2O2(l) -187.78 gives -329.4 kJ a mole. Needs no water: the reaction itself takes none. Window 273 to 353 K: liquid H2O2 freezes at 272.7 K,
and the industrial scrubbers run at 50 to 80 C (353 K is the chosen top). Rate 1 a second and ramp 10 K are estimates (the real reaction in solution is very fast,
k = 2.6e6 per M per s at 15 C). The real catalyst is acid (H+ and general acids appear in the rate law, no metal): NOT modelled, since the acid is the product.
LEFT OUT: the real process uses 0.1 to 50 % peroxide solution and makes 30 to 74 % acid (this makes pure acid from pure peroxide and leaves out the dilution heat);
peroxide also decomposes when hot, and the real scrubber loses a little to aerosol.
"""
import io, json, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
P = lambda *a: os.path.join(ROOT, *a)
atoms_in = {'S': 1, 'O': 2 + 2, 'H': 2}
atoms_out = {'S': 1, 'O': 4, 'H': 2}
assert atoms_in == atoms_out, 'not balanced'
dh = -813.99 - (-296.83 - 187.78)
print(f'peroxide acid: balanced; {dh:.2f} kJ a mole from the tables (the note says -329.4)')
NEW = [{'id': 'peroxide-sulphuric-acid', 'group': 'absorber', 'gasOnly': True, 'minKelvin': 273, 'maxKelvin': 353, 'rampKelvin': 10, 'rate': 1.0, 'enthalpy': -329400,
        'gasIn': {'regolith:sulphur_dioxide': 1.0, 'regolith:liquid_hydrogen_peroxide': 1.0},
        'gasOut': {'regolith:liquid_sulphuric_acid': 1.0}}]


def main():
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
