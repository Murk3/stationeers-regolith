#!/usr/bin/env python3
"""
Writes Data/Recipes/neutralisation.json: every reaction that happens where its fluids meet (pipes, tanks, rooms; Patches/NeutralisationPatches.cs):
acids with bases, gases into liquids, and the gas pairs that make a solid.
Nothing is typed by hand in the JSON: this script balances each equation atom by atom (the water formed falls out of the balance), works out the
heat from standard enthalpies of formation, and checks the water each solution carries against its definition in the gas pack.

    python Tools/make_neutralisation.py            check and write
    python Tools/make_neutralisation.py --table    also print every equation

Enthalpies, kJ/mol at 298 K, NBS 1982 (Wagman); salts and bases as dissolved ions.
Two figures are not the tables' and are kept to agree with the mod's machines:
  * liquid hydrochloric acid gives 1 kJ/mol less than the gas, the game's own heat for boiling it (real: far more). The game's boiling heats are all
    a fraction of the real ones, so the game's figure is used; a real figure on the way in made free heat;
  * the ammonium phosphates use the Gas Absorber's 90 and 150 kJ (the tables give about 116 and 198).
No catalyst is involved in any of these in reality, and none is modelled, with one exception: nitrite and ammonium make nitrogen only with acid as the
catalyst (at pH 6.6 with none "the reaction did not occur"), so that reaction needs one of the strong acids present (whenAny)
and does not use it up. The nitrous fumes the real reaction gives off at low pH (up to 6.5 % of the nitrite) are left out.

Gas into a liquid is slow in a pipe (poor contact): 1 % of what can react a second, and never more than a tenth of the rate of the Gas Absorber's recipe.
Where a machine recipe does the same change its heat is used, and for the two that drop a solid so are its quantities.
"""
import glob, io, json, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
P = lambda *a: os.path.join(ROOT, *a)

# ---------------------------------------------------------------- ions and molecules
ION = {'Na': -240.12, 'Li': -278.49, 'NH4': -132.51, 'Ca': -542.83, 'Cl': -167.16, 'SO4': -909.27, 'NO3': -207.36, 'I': -55.19,
       'NO2': -104.6, 'CO3': -677.14, 'HCO3': -691.99, 'OH': -229.99, 'ClO': -107.1, 'H2PO4': -1296.29, 'HPO4': -1292.14, 'PO4': -1277.4, 'SO3': -635.5}
H2O, CO2, CL2, SO2G = -285.83, -393.51, 0.0, -296.81
NO2G = 33.10
HCLG, H2SO4L, HNO3L, H3PO4L, NH3G, SO2AQ, HI57 = -92.31, -813.99, -174.10, -1266.9, -46.11, -322.98, -47.23
NOG, HNO3G = 90.29, HNO3L + 39.1   # nitric oxide +90.29 (NBS)
HCL_LIQUID = 1000.0   # the game boils and condenses hydrochloric acid for this much a mole

KEY = lambda s: 'regolith:' + s
MASS = {'H': 1.008, 'Li': 6.94, 'C': 12.011, 'N': 14.007, 'O': 15.999, 'Na': 22.990, 'P': 30.974, 'S': 32.06, 'Cl': 35.45, 'Ca': 40.078, 'V': 50.942, 'I': 126.904, 'Al': 26.982, 'Br': 79.904, 'water': 18.015}


def salt(*ions):
    return sum(ION[i] for i in ions)


# name: (atoms of the substance without its solution water, enthalpy, water per mole of the liquid, forms [(fluid key, is gas)])
S = {
    'HCl':     ('HCl', HCLG, 0, [('HydrochloricAcid', True), ('LiquidHydrochloricAcid', False)]),
    'H2SO4':   ('H2SO4', H2SO4L, 0, [(KEY('liquid_sulphuric_acid'), False), (KEY('sulphuric_acid'), True)]),
    'HNO3':    ('HNO3', HNO3L, 0, [(KEY('liquid_nitric_acid'), False), (KEY('nitric_acid'), True)]),
    'H3PO4':   ('H3PO4', H3PO4L, 0, [(KEY('liquid_phosphoric_acid'), False)]),
    'HI':      ('HI', HI57, 5.36, [(KEY('hydroiodic_acid_solution'), False), (KEY('hydroiodic_acid'), True)]),
    'SO2':     ('SO2', SO2AQ, 32, [(KEY('sulphurous_acid_solution'), False)]),
    # the ammonia solution (30 % by weight, Patches/AmmoniaSolutionPatches.cs) is a form of ammonia that carries 2.2059 waters, which it gives back when used, and is
    # 32.1 kJ a mole lower in energy than the gas (the heat of dissolving at 30 %)
    'NH3':     ('NH3', NH3G, 0, [(KEY('ammonia'), True), (KEY('liquid_ammonia'), False), (KEY('ammonia_solution'), False, 2.20588398557, 32100.0)]),
    'NaOH':    ('NaOH', salt('Na', 'OH'), 2.04, [(KEY('sodium_hydroxide_solution'), False)]),
    'LiOH':    ('LiOH', salt('Li', 'OH'), 10.4, [(KEY('lithium_hydroxide_solution'), False)]),
    'Na2CO3':  ('Na2CO3', salt('Na', 'Na', 'CO3'), 27.4, [(KEY('sodium_carbonate_solution'), False)]),
    'NaHCO3':  ('NaHCO3', salt('Na', 'HCO3'), 48.57, [(KEY('sodium_bicarbonate_solution'), False)]),
    'Li2CO3':  ('Li2CO3', salt('Li', 'Li', 'CO3'), 308.4, [(KEY('lithium_carbonate_solution'), False)]),
    'bleach':  ('NaClONaCl', salt('Na', 'ClO') + salt('Na', 'Cl'), 22.1, [(KEY('bleach_solution'), False)]),        # the salt made with it is in the liquid
    'CaOCl':   ('CaClOCl', salt('Ca', 'ClO', 'Cl'), 22.1, [(KEY('calcium_hypochlorite_solution'), False)]),
    'Na2SO3':  ('Na2SO3', salt('Na', 'Na', 'SO3'), 22.6, [(KEY('sodium_sulphite_solution'), False)]),
    'NaH2PO4': ('NaH2PO4', salt('Na', 'H2PO4'), 7.01, [(KEY('monosodium_phosphate_solution'), False)]),
    'Na2HPO4': ('Na2HPO4', salt('Na', 'Na', 'HPO4'), 65.7, [(KEY('disodium_phosphate_solution'), False)]),
    'Na3PO4':  ('Na3PO4', salt('Na', 'Na', 'Na', 'PO4'), 65.0, [(KEY('trisodium_phosphate_solution'), False)]),
    'MAP':     ('NH4H2PO4', H3PO4L + NH3G - 90.0, 17.3, [(KEY('monoammonium_phosphate_solution'), False)]),
    'DAP':     ('N2H9PO4', H3PO4L + 2 * NH3G - 150.0, 12.64, [(KEY('diammonium_phosphate_solution'), False)]),
    'NaCl':    ('NaCl', salt('Na', 'Cl'), 9, [(KEY('sodium_chloride_solution'), False)]),
    'Na2SO4':  ('Na2SO4', salt('Na', 'Na', 'SO4'), 40.4, [(KEY('sodium_sulphate_solution'), False)]),
    'NaNO3':   ('NaNO3', salt('Na', 'NO3'), 5.18, [(KEY('sodium_nitrate_solution'), False)]),
    'NaNO2':   ('NaNO2', salt('Na', 'NO2'), 4.52, [(KEY('sodium_nitrite_solution'), False)]),
    'NaI':     ('NaI', salt('Na', 'I'), 4.67, [(KEY('sodium_iodide_solution'), False)]),
    'LiCl':    ('LiCl', salt('Li', 'Cl'), 2.8, [(KEY('lithium_chloride_solution'), False)]),
    'Li2SO4':  ('Li2SO4', salt('Li', 'Li', 'SO4'), 17.5, [(KEY('lithium_sulphate_solution'), False)]),
    'NH4Cl':   ('NH4Cl', salt('NH4', 'Cl'), 7.98, [(KEY('ammonium_chloride_solution'), False)]),
    'NH4NO3':  ('N2H4O3', salt('NH4', 'NO3'), 2.314, [(KEY('ammonium_nitrate_solution'), False)]),
    'AS':      ('N2H8SO4', salt('NH4', 'NH4', 'SO4'), 9.65, [(KEY('ammonium_sulphate_solution'), False)]),
    'CaCl2':   ('CaCl2', salt('Ca', 'Cl', 'Cl'), 8, [(KEY('calcium_chloride_solution'), False)]),
    'Ca(NO3)2': ('CaN2O6', salt('Ca', 'NO3', 'NO3'), 7.52, [(KEY('calcium_nitrate_solution'), False)]),
    # gases taken up by a liquid, and what only those reactions make or use
    'CO2g':    ('CO2', CO2, 0, [('CarbonDioxide', True)]),
    'SO2g':    ('SO2', SO2G, 0, [(KEY('sulphur_dioxide'), True), (KEY('liquid_sulphur_dioxide'), False)]),
    'Cl2g':    ('Cl2', CL2, 0, [('halogens:chlorine', True)]),
    'NOg':     ('NO', NOG, 0, [(KEY('nitric_oxide'), True)]),
    'NO2g':    ('NO2', NO2G, 0, [(KEY('nitrogen_dioxide'), True)]),
    'O2g':     ('O2', 0.0, 0, [('Oxygen', True)]),
    'HClg':    ('HCl', HCLG, 0, [('HydrochloricAcid', True)]),
    'NH3g':    ('NH3', NH3G, 0, [(KEY('ammonia'), True)]),
    'H2SO4g':  ('H2SO4', H2SO4L + 50.0, 0, [(KEY('sulphuric_acid'), True)]),
    'HNO3g':   ('HNO3', HNO3G, 0, [(KEY('nitric_acid'), True)]),
    'HClliq':  ('HCl', HCLG - 1.0, 0, [('LiquidHydrochloricAcid', False)]),
    'NaBr':    ('NaBr', ION['Na'] - 121.55, 6.29, [(KEY('sodium_bromide_solution'), False)]),
    'Br2':     ('Br2', 0.0, 0, [('halogens:liquid_bromine', False)]),
    'NaAlO2':  ('NaAlO2', None, 14, [(KEY('sodium_aluminate_solution'), False)]),
    'NaClO3':  ('NaClO3', None, 21.3, [(KEY('sodium_chlorate_solution'), False)]),
}
GAS = {'N2gas': ('N2', 0.0, 'Nitrogen'), 'CO2': ('CO2', CO2, 'CarbonDioxide'), 'Cl2': ('Cl2', CL2, 'halogens:chlorine'), 'SO2gas': ('SO2', SO2G, KEY('sulphur_dioxide')), 'O2gas': ('O2', 0.0, 'Oxygen')}

# ---------------------------------------------------------------- the equations, strongest bases first (the order they are taken in each tick)
R = []


def r(eq):
    """'HCl + NaOH > NaCl' ; coefficients as '2 HCl'; water is not written."""
    left, right = eq.split('>')
    def side(text):
        out = {}
        for term in text.split('+'):
            bits = term.split()
            n, name = (float(bits[0]), bits[1]) if len(bits) == 2 else (1.0, bits[0])
            out[name] = out.get(name, 0.0) + n
        return out
    R.append((side(left), side(right)))


# hydroxides
r('HCl + NaOH > NaCl'); r('H2SO4 + 2 NaOH > Na2SO4'); r('HNO3 + NaOH > NaNO3'); r('HI + NaOH > NaI'); r('SO2 + 2 NaOH > Na2SO3')
r('H3PO4 + NaOH > NaH2PO4'); r('NaH2PO4 + NaOH > Na2HPO4'); r('Na2HPO4 + NaOH > Na3PO4'); r('NaHCO3 + NaOH > Na2CO3')
r('HCl + LiOH > LiCl'); r('H2SO4 + 2 LiOH > Li2SO4')
# ammonia
r('HCl + NH3 > NH4Cl'); r('H2SO4 + 2 NH3 > AS'); r('HNO3 + NH3 > NH4NO3'); r('H3PO4 + NH3 > MAP'); r('MAP + NH3 > DAP'); r('H3PO4 + DAP > 2 MAP')
# phosphoric acid and the sodium phosphates
r('H3PO4 + Na3PO4 > NaH2PO4 + Na2HPO4'); r('H3PO4 + Na2HPO4 > 2 NaH2PO4')
# strong acids stepping the sodium phosphates down
r('HCl + Na3PO4 > Na2HPO4 + NaCl'); r('H2SO4 + 2 Na3PO4 > 2 Na2HPO4 + Na2SO4'); r('HNO3 + Na3PO4 > Na2HPO4 + NaNO3'); r('HI + Na3PO4 > Na2HPO4 + NaI')
r('SO2 + 2 Na3PO4 > 2 Na2HPO4 + Na2SO3')
r('HCl + Na2HPO4 > NaH2PO4 + NaCl'); r('H2SO4 + 2 Na2HPO4 > 2 NaH2PO4 + Na2SO4'); r('HNO3 + Na2HPO4 > NaH2PO4 + NaNO3'); r('HI + Na2HPO4 > NaH2PO4 + NaI')
# sulphite: the acid drives the sulphur dioxide out
r('2 HCl + Na2SO3 > 2 NaCl + SO2gas'); r('H2SO4 + Na2SO3 > Na2SO4 + SO2gas'); r('2 H3PO4 + Na2SO3 > 2 NaH2PO4 + SO2gas')
# carbonates
r('2 HCl + Na2CO3 > 2 NaCl + CO2'); r('H2SO4 + Na2CO3 > Na2SO4 + CO2'); r('2 HNO3 + Na2CO3 > 2 NaNO3 + CO2'); r('2 HI + Na2CO3 > 2 NaI + CO2')
r('SO2 + Na2CO3 > Na2SO3 + CO2'); r('2 H3PO4 + Na2CO3 > 2 NaH2PO4 + CO2'); r('2 NaH2PO4 + Na2CO3 > 2 Na2HPO4 + CO2')
r('2 HCl + Li2CO3 > 2 LiCl + CO2'); r('H2SO4 + Li2CO3 > Li2SO4 + CO2')
r('HCl + NaHCO3 > NaCl + CO2'); r('H2SO4 + 2 NaHCO3 > Na2SO4 + 2 CO2'); r('HNO3 + NaHCO3 > NaNO3 + CO2'); r('HI + NaHCO3 > NaI + CO2')
r('SO2 + 2 NaHCO3 > Na2SO3 + 2 CO2'); r('H3PO4 + NaHCO3 > NaH2PO4 + CO2'); r('NaH2PO4 + NaHCO3 > Na2HPO4 + CO2')
# hypochlorites: acid gives chlorine
r('2 HCl + bleach > 2 NaCl + Cl2'); r('H2SO4 + bleach > Na2SO4 + Cl2'); r('2 HNO3 + bleach > 2 NaNO3 + Cl2'); r('2 H3PO4 + bleach > 2 NaH2PO4 + Cl2')
r('2 HCl + CaOCl > CaCl2 + Cl2'); r('2 HNO3 + CaOCl > Ca(NO3)2 + Cl2')


# ---------------------------------------------------------------- gases into liquids, and gas pairs
G = []
SLOW = 0.01      # of what can react, each second
HYDROCHLORIC = 70.0 / 36.46 / (100.0 / 18.015)   # moles of the acid a mole of water takes at saturation near 25 C (about 70 g per 100 g, from a 1919 table)


def gas(eq, recipe=None, heat=None, cap=None, **more):
    """heat in kJ per run (else the recipe's, else worked out); cap in runs per second (else a tenth of the recipe's rate)."""
    left, right = eq.split('>')
    def side(text):
        out = {}
        for term in text.split('+'):
            bits = term.split()
            n, name = (float(bits[0]), bits[1]) if len(bits) == 2 else (1.0, bits[0])
            out[name] = out.get(name, 0.0) + n
        return out
    G.append(dict(left=side(left), right=side(right), recipe=recipe, heat=heat, cap=cap, more=more))


# carbon dioxide
gas('CO2g + 2 NaOH > Na2CO3', recipe='scrub-carbon-dioxide-with-caustic')
gas('CO2g + 2 LiOH > Li2CO3', cap=0.5)
gas('CO2g + Na2CO3 > 2 NaHCO3', cap=0.5)
# sulphur dioxide (without oxygen over a catalyst it stops at sulphite)
gas('SO2g + 2 NaOH > Na2SO3', cap=0.5)
gas('SO2g + Na2CO3 > Na2SO3 + CO2', cap=0.5)
gas('SO2g > SO2', recipe='dissolve-sulphur-dioxide', wet=True, min=275, max=323)
# chlorine
# bleach at any temperature while caustic soda is left (what is left over decides, not a temperature); hot bleach then breaks down by itself
gas('Cl2g + 2 NaOH > bleach', recipe='absorb-chlorine-bleach')
# chlorine fed past the caustic soda: the bleach breaks down, to oxygen cool and to chlorate hot (the 343 K line is a chosen value)
gas('2 bleach > 4 NaCl + O2gas', cap=0.0, max=343, when=['Cl2g'], absent=['NaOH'])
gas('3 bleach > NaClO3 + 5 NaCl', heat=116.8, cap=0.0, min=343, when=['Cl2g'], absent=['NaOH'])
gas('Cl2g + 2 NaBr > 2 NaCl + Br2', recipe='displace-bromine-with-chlorine', min=293, max=373)
# nitrite and ammonium make nitrogen (the ammonium nitrite breaks down as it forms): -334.55 kJ a mole, the same as the -334.5 for dissolved ammonium nitrite.
# The catalyst is acid, present and not used up; works from just above freezing (best near 5 C) to a warm room, and runs away in a closed vessel.
gas('NaNO2 + NH4Cl > NaCl + N2gas', cap=0.5, min=275, max=373, whenAny=['HCl', 'H2SO4', 'HNO3', 'H3PO4'])
# nitrite from the nitrogen oxides (the industrial way): equal parts nitric oxide and nitrogen dioxide, and no spare oxygen (it would make nitrate); nitrogen dioxide alone gives nitrite and nitrate
gas('NOg + NO2g + 2 NaOH > 2 NaNO2', cap=0.5, min=275, max=373, absent=['O2g'])
gas('NOg + NO2g + Na2CO3 > 2 NaNO2 + CO2', cap=0.5, min=275, max=373, absent=['O2g'])
gas('2 NO2g + 2 NaOH > NaNO2 + NaNO3', cap=0.5, min=275, max=373)
gas('2 NO2g + Na2CO3 > NaNO2 + NaNO3 + CO2', cap=0.5, min=275, max=373)
# nitric oxide and hydrogen chloride into water
gas('NOg + 0.75 O2g > HNO3', recipe='absorb-nitric-oxide', wet=True, min=275, max=340)
gas('HClg > HClliq', recipe='absorb-hydrogen-chloride', wet=True, perWater=HYDROCHLORIC)
# the two that drop a solid: the machine's own quantities, the solid coming out crude (with its mother liquor dried into it)
SOLIDS = []
gas('NaCl + NH3g + CO2g > NH4Cl', recipe='solvay-sodium-bicarbonate', precipitate='sodium_bicarbonate', min=285, max=315)
gas('2 NaAlO2 + CO2g > Na2CO3', recipe='carbonate-sodium-aluminate', precipitate='aluminium_hydroxide', min=275, max=360)
# two gases making a solid, left as pipe scale
gas('NH3g + HClg > NH4Cl', recipe='neutralise-ammonia-with-hydrochloric-acid', gases=True)
gas('2 NH3g + H2SO4g > AS', recipe='neutralise-ammonia-with-sulphuric-acid', gases=True, max=520)   # above it dry ammonium sulphate gives its ammonia off
gas('NH3g + HNO3g > NH4NO3', recipe='neutralise-ammonia-with-nitric-acid', gases=True)


def recipes():
    found = {r['id']: r for r in json.load(open(P('Data', 'Recipes', 'kiln.json'), encoding='utf-8-sig')) if 'id' in r}
    found.update({'_p:' + p['id']: p for p in json.load(open(P('Data', 'Chemistry', 'precipitates.json'), encoding='utf-8-sig'))})
    return found


def build_gas(thermo, problems):
    book, out = recipes(), []
    for x in G:
        left, right, more = x['left'], x['right'], dict(x['more'])
        eq = ' + '.join(f'{n:g} {k}' for k, n in left.items()) + ' > ' + ' + '.join(f'{n:g} {k}' for k, n in right.items())
        recipe = book[x['recipe']] if x['recipe'] else None
        heat = x['heat'] if x['heat'] is not None else -recipe['enthalpy'] / 1000.0 if recipe else None
        cap = x['cap'] if x['cap'] is not None else recipe['rate'] / 10.0
        gases = more.get('gases', False)
        if gases:   # no lower limit (they form at any temperature); up to where the kiln runs it, its ramp included, unless said otherwise
            more.setdefault('max', recipe['maxKelvin'] + recipe.get('rampKelvin', 0))
        entry = {'in': dict(left), 'out': {k: n for k, n in right.items() if k in S}, 'gas': {GAS[k][2]: n for k, n in right.items() if k in GAS}}
        pre = more.pop('precipitate', None)
        if pre:
            p = book['_p:' + pre]
            product = p['product'][len('ItemRegolith'):]
            wet_item = 'ItemRegolithWet' + (p.get('name') or product)
            wet = recipe['solidOut'][wet_item]
            crude_per_wet = 1.0 + sum(e['mol'] * e.get('saltItemPerMol', 0) for e in p['entrained'] if e.get('saltItem'))
            wet_water = sum(e['mol'] * e.get('waterMol', 0) for e in p['entrained'])
            # the recipe's own quantities of liquid
            main = {k: S[k][3][0][0] for k in entry['out']}
            entry['out'] = {k: recipe['gasOut'][key] for k, key in main.items()}
            entry['solid'] = {'ItemRegolithCrude' + (p.get('name') or product): round(wet * crude_per_wet, 5)}
            free = recipe['gasOut'].get('Water', 0) + wet * wet_water - recipe['gasIn'].get('Water', 0)   # change in the water standing free
            need = sum(n * S[k][2] for k, n in entry['out'].items())
            brought = sum(n * S[k][2] for k, n in left.items())
            entry['water'] = round(free + need - brought, 3)
            mass = lambda key: thermo[key]['molarMassGPerMol']
            vanilla = {'CarbonDioxide': 44.009, 'Water': 18.015}
            grams_in = sum(n * (vanilla.get(k) or mass(k)) for k, n in recipe['gasIn'].items())
            grams_out = sum(n * (vanilla.get(k) or mass(k)) for k, n in recipe['gasOut'].items()) + wet * wet_water * 18.015 + 100.0 * wet * crude_per_wet
            if abs(grams_in - grams_out) > 0.01 * grams_in:
                problems.append(f'{eq}: {grams_in:.1f} g in, {grams_out:.1f} g out')
        else:
            have = {}
            for side, sign in ((left, 1), (right, -1)):
                for name, n in side.items():
                    formula = S[name][0] if name in S else GAS[name][0]
                    for el, k in atoms(formula).items():
                        have[el] = have.get(el, 0.0) + sign * n * k
            formed = have.get('H', 0.0) / 2.0
            rest = {el: v - {'H': 2 * formed, 'O': formed}.get(el, 0.0) for el, v in have.items()}
            if any(abs(v) > 1e-9 for v in rest.values()):
                problems.append(f'does not balance: {eq}: {rest}')
            entry['water'] = 0 if gases else round(formed, 4)
            if heat is None:
                enthalpy = lambda name: S[name][1] if name in S else GAS[name][1]
                heat = sum(n * enthalpy(k) for k, n in left.items()) - sum(n * enthalpy(k) for k, n in right.items()) - formed * H2O
        entry.update({'joules': round(heat * 1000.0), 'equation': eq})
        if not gases:
            entry['pace'] = SLOW
            if cap:
                entry['cap'] = round(cap, 4)
        entry.update(more)
        out.append(entry)
    return out


def atoms(formula):
    out = {}
    for el, n in re.findall(r'([A-Z][a-z]?)(\d*)', formula):
        out[el] = out.get(el, 0) + (int(n) if n else 1)
    return out


def definitions():
    found = {}
    def walk(o):
        if isinstance(o, dict):
            if o.get('key') and isinstance(o.get('thermo'), dict):
                found[o['key']] = o['thermo']
            for v in o.values():
                walk(v)
        elif isinstance(o, list):
            for v in o:
                walk(v)
    for f in glob.glob(P('Data', 'GasCore', '**', '*.json'), recursive=True):
        walk(json.load(open(f, encoding='utf-8-sig')))
    return found


def build():
    thermo = definitions()
    species, problems = {}, []
    for name, (formula, h, water, forms) in S.items():
        out = []
        for form in forms:
            key, is_gas = form[0], form[1]
            carried = form[2] if len(form) > 2 else 0.0
            less = 0.0
            if key == 'LiquidHydrochloricAcid':
                less = HCL_LIQUID
            elif key.startswith('regolith:'):
                t = thermo.get(key)
                if t is None:
                    problems.append(f'{key}: no definition')
                    continue
                if water and abs(t['specificHeatJPerMolK'] / 72.0 - water) > 0.01:
                    problems.append(f'{key}: definition carries {t["specificHeatJPerMolK"] / 72.0:.3f} water, table says {water}')
                # the enthalpy above is for the gas (NH3) or the liquid (the acids): the other form differs by the latent heat of its definition
                base_is_gas = name == 'NH3'
                if carried:
                    less = form[3]
                elif is_gas != base_is_gas:
                    latent = t['latentHeatVaporizationJPerMol']
                    less = latent if base_is_gas else -latent
            if key.startswith('regolith:') and key in thermo:
                mass = sum(MASS[el] * n for el, n in atoms(formula).items()) + (water if water else carried) * MASS['water']
                if abs(thermo[key]['molarMassGPerMol'] - mass) > 0.6:
                    problems.append(f'{key}: definition weighs {thermo[key]["molarMassGPerMol"]}, its formula and water {mass:.2f}')
            out.append({'key': key, 'gas': is_gas, 'less': less, **({'water': carried} if carried else {})})
        species[name] = {'water': water, 'forms': out}
    reactions = []
    for left, right in R:
        have = {}
        for side, sign in ((left, 1), (right, -1)):
            for name, n in side.items():
                formula = S[name][0] if name in S else GAS[name][0]
                for el, k in atoms(formula).items():
                    have[el] = have.get(el, 0.0) + sign * n * k
        formed = have.get('O', 0.0)       # what is left over on the left must be whole water
        rest = {el: v - {'H': 2 * formed, 'O': formed}.get(el, 0.0) for el, v in have.items()}
        eq = ' + '.join(f'{n:g} {k}' for k, n in left.items()) + ' > ' + ' + '.join(f'{n:g} {k}' for k, n in right.items())
        if any(abs(v) > 1e-9 for v in rest.values()):
            problems.append(f'does not balance: {eq}: {rest}')
        enthalpy = lambda name: S[name][1] if name in S else GAS[name][1]
        heat = sum(n * enthalpy(k) for k, n in left.items()) - sum(n * enthalpy(k) for k, n in right.items()) - formed * H2O
        reactions.append({'in': {k: n for k, n in left.items()},
                          'out': {k: n for k, n in right.items() if k in S},
                          'gas': {GAS[k][2]: n for k, n in right.items() if k in GAS},
                          'water': round(formed, 4), 'joules': round(heat * 1000.0), 'equation': eq})
    reactions += build_gas(thermo, problems)
    return species, reactions, problems


def main():
    species, reactions, problems = build()
    if '--table' in sys.argv:
        for x in reactions:
            extra = ''.join(f'  {k}={x[k]}' for k in ('pace', 'cap', 'min', 'max', 'wet', 'gases', 'solid') if k in x)
            print(f'{x["joules"] / 1000.0:8.1f} kJ  water {x["water"]:+g}   {x["equation"]}{extra}')
    print(f'neutralisation: {len(species)} substances, {len(reactions)} reactions, {len(problems)} problems')
    for p in problems:
        print('  ' + p)
    if problems:
        sys.exit(1)
    lines = ['{', '"species": {']
    lines += [f'  {json.dumps(k)}: {json.dumps(v)},' for k, v in species.items()]
    lines[-1] = lines[-1].rstrip(',')
    lines += ['},', '"reactions": [']
    lines += [f'  {json.dumps(x)},' for x in reactions]
    lines[-1] = lines[-1].rstrip(',')
    lines += [']', '}']
    text = '\n'.join(lines) + '\n'
    json.loads(text)
    with io.open(P('Data', 'Recipes', 'neutralisation.json'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(text)


if __name__ == '__main__':
    main()
