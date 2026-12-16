#!/usr/bin/env python3
"""
Writes the lead chamber recipe (sulphuric acid without a vanadium catalyst) into Data/Recipes/kiln.json.

    python Tools/lead_chamber.py           write (the same entry is replaced each run) and print the checks

SO2 + NO2 + H2O -> H2SO4 + NO in the Gas Absorber, as the nitric acid absorber does it (liquid water as an input, a liquid out). The NO is turned back to NO2 by the existing
oxidise-nitric-oxide recipe, so the nitrogen oxides are only a carrier. Heat: NBS, H2SO4(l) -813.99, NO +90.29, SO2 -296.81, NO2 +33.10, H2O(l) -285.83 gives -174.16;
the source note's sum, -174.3, is used. Window 313 to 353 K (chamber 50 to 65 C; above 70 to 80 C the nitrogen is lost). Rate 1 a second is an estimate (the real chamber
needs about 1,000 times the volume of a contact bed). LEFT OUT: the chamber acid is 62 to 70 % in reality (this makes pure liquid acid and leaves out 44 to 52 kJ of dilution heat),
and the real plant loses about 1 % of the nitrogen oxide a pass; here the carrier never runs out.
"""
import io, json, os, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
P = lambda *a: os.path.join(ROOT, *a)
atoms_in = {'S': 1, 'N': 1, 'O': 2 + 2 + 1, 'H': 2}
atoms_out = {'S': 1, 'N': 1, 'O': 4 + 1, 'H': 2}
assert atoms_in == atoms_out, 'not balanced'
dh = -813.99 + 90.29 - (-296.81 + 33.10 - 285.83)
print(f'lead chamber: balanced; {dh:.2f} kJ a mole from the tables (the note says -174.3)')
NEW = [{'id': 'lead-chamber-sulphuric-acid', 'group': 'absorber', 'gasOnly': True, 'minKelvin': 313, 'maxKelvin': 353, 'rampKelvin': 10, 'rate': 1.0, 'enthalpy': -174300,
        'gasIn': {'regolith:sulphur_dioxide': 1.0, 'regolith:nitrogen_dioxide': 1.0, 'Water': 1.0},
        'gasOut': {'regolith:liquid_sulphuric_acid': 1.0, 'regolith:nitric_oxide': 1.0}}]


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
