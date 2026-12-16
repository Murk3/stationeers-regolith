#!/usr/bin/env python3
"""
Writes each solution's freezing point and boiling curve into its definition in the gas pack, so every liquid of the mod can freeze and boil at its own temperatures.

The standard strength is the one a solution is defined at (a mole of salt with its water, mostly saturated near 25 C). The free water a player adds
is the game's own and freezes and boils by itself.

  freezing  the temperature at which no liquid is left (normally the eutectic). Really many of these drop crystals well above it; a game liquid has
            one freezing point, so that slush is not modelled. A frozen solution is the same tinted ice the mod's pure liquids make.
  boiling   the game water's own curve, shifted so that at one atmosphere it boils as far above the game's water as the real solution boils above
            real water. Pressure raises it further, as for water.

Figures in K. Most boiling points are estimates from water activity; several freezing points are estimates or from memory. Not found in the sources, so
chosen: sodium aluminate takes the estimated first ice (258); hydroiodic acid keeps its own definition untouched.

    python Tools/set_solution_phases.py        write and check
Run it after adding a solution (add its two figures here).
"""
import glob, json, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# the game's water (GasCore's vanilla definition): P in kPa = A * T^B, liquid up to 6,000 kPa
A, B = 3.8782059839e-19, 7.90030107708
WATER_MAX = 643.714075751677
WATER_BOILS = (101.325 / A) ** (1.0 / B)

# solution (key without regolith: and _solution): (all solid K, boils K at one atmosphere in reality)
FIGURES = {
    'aluminium_chloride': (214, 394), 'aluminium_sulphate': (257, 376), 'ammonium_chloride': (257, 380), 'ammonium_nitrate': (256, 389),
    'ammonium_sulphate': (254, 379), 'bleach': (243, 379), 'calcium_chlorate': (246, 403), 'calcium_chloride': (222, 396),
    'calcium_hypochlorite': (222, 379), 'calcium_iodate': (273, 373), 'calcium_nitrate': (244, 388), 'perchlorate': (198, 411),
    'diammonium_phosphate': (267, 376), 'disodium_phosphate': (273, 374), 'lithium_carbonate': (272, 373), 'lithium_chloride': (253, 420),
    'lithium_hydroxide': (255, 378), 'lithium_sulphate': (250, 377), 'magnesium_chloride': (257, 398), 'magnesium_sulphate': (269, 376),
    'monoammonium_phosphate': (269, 375), 'monosodium_phosphate': (263, 379), 'phosphoric_acid': (188, 378), 'potassium_chloride': (262, 378),
    'potassium_nitrate': (270, 375), 'potassium_sulphate': (271, 374), 'sodium_aluminate': (258, 377), 'sodium_bicarbonate': (271, 373),
    'sodium_bromide': (245, 388), 'sodium_carbonate': (271, 375), 'sodium_chlorate': (255, 375), 'sodium_chloride': (252, 381),
    'sodium_hydroxide': (278, 418), 'sodium_metavanadate': (270, 375), 'sodium_nitrite': (254, 385), 'sodium_iodide': (260, 401), 'sodium_nitrate': (255, 383), 'sodium_perchlorate': (239, 376),
    'sodium_sulphate': (272, 374), 'sodium_sulphite': (270, 376), 'sulphurous_acid': (271, 373), 'trisodium_phosphate': (272, 374),
}


def values(freeze, boils):
    raise_by = max(0.0, boils - 373.0)
    stretch = WATER_BOILS / (WATER_BOILS + raise_by)
    a = A * stretch ** B
    return {'freezingTemperatureK': freeze, 'vaporPressureCoefficientA': float(f'{a:.11e}'), 'vaporPressureCoefficientB': B,
            'maxLiquidTemperatureK': round(WATER_MAX / stretch, 6), 'minimumLiquidPressureAtMaxTemperaturePa': 6000000,
            'minLiquidPressurePa': round(a * freeze ** B * 1000)}


def main():
    done, problems = {}, []
    for path in glob.glob(os.path.join(ROOT, 'Data', 'GasCore', 'definitions', '*.json')):
        raw = open(path, 'rb').read()
        bom = raw.startswith(b'\xef\xbb\xbf')
        text = raw.decode('utf-8-sig')
        data = json.loads(text)
        keys = {x['key'] for x in (data if isinstance(data, list) else [data])}
        starts = sorted((m.start(), m.group(1)) for m in re.finditer(r'"key"\s*:\s*"(regolith:[a-z_0-9]+)"', text) if m.group(1) in keys)
        out, last = [], 0
        for i, (at, key) in enumerate(starts):
            end = starts[i + 1][0] if i + 1 < len(starts) else len(text)
            out.append(text[last:at])
            block = text[at:end]
            name = key.split(':')[1]
            stem = name[:-len('_solution')] if name.endswith('_solution') else None
            if stem in FIGURES:
                for field, value in values(*FIGURES[stem]).items():
                    block, n = re.subn(r'("%s"\s*:\s*)[\d.eE+-]+' % field, lambda m: m.group(1) + repr(value), block, count=1)
                    if n != 1:
                        problems.append(f'{key}: no {field}')
                block, n = re.subn(r'("genericIceAllowed"\s*:\s*)(true|false)', r'\1true', block, count=1)
                if n != 1:
                    problems.append(f'{key}: no genericIceAllowed')
                done[stem] = key
            out.append(block)
            last = end
        out.append(text[last:])
        new = ''.join(out)
        json.loads(new)
        if new != text:
            open(path, 'wb').write((b'\xef\xbb\xbf' if bom else b'') + new.encode('utf-8'))

    for stem in FIGURES:
        if stem not in done:
            problems.append(f'{stem}: no definition')
    # every liquid of ours must be able to freeze; a solution without figures here would not
    for path in glob.glob(os.path.join(ROOT, 'Data', 'GasCore', 'definitions', '*.json')):
        data = json.load(open(path, encoding='utf-8-sig'))
        for x in (data if isinstance(data, list) else [data]):
            if x.get('identity', {}).get('matterState') != 'Liquid':
                continue
            p, t = x['phaseChange'], x['thermo']
            if not (p.get('genericIceAllowed') or p.get('freezesToIcePrefab')):
                problems.append(f'{x["key"]}: cannot freeze')
            if not t['freezingTemperatureK'] < t['maxLiquidTemperatureK']:
                problems.append(f'{x["key"]}: freezes above its highest liquid temperature')
            stem = x['key'].split(':')[1][:-len('_solution')]
            if stem in FIGURES:
                boils = (101.325 / t['vaporPressureCoefficientA']) ** (1.0 / t['vaporPressureCoefficientB'])
                want = WATER_BOILS + max(0.0, FIGURES[stem][1] - 373.0)
                if abs(boils - want) > 0.05:
                    problems.append(f'{x["key"]}: boils at {boils:.2f}, want {want:.2f}')
    print(f'solution phases: {len(done)} written, game water boils at {WATER_BOILS - 273.15:.1f} C, {len(problems)} problems')
    for p in problems:
        print('  ' + p)
    sys.exit(1 if problems else 0)


if __name__ == '__main__':
    main()
