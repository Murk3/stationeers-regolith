"""Writes the names and descriptions of the titanium plumbing pieces into the four Regolith language files (GameData/Language/<lang>.xml), between the markers
<!-- BEGIN TITANIUM PLUMBING --> and <!-- END TITANIUM PLUMBING -->, from the game's own names for the vanilla pieces they copy. Safe to run again.
usage: python Tools/make_titanium_names.py"""
import os, re, html
HERE = os.path.dirname(os.path.abspath(__file__))
GAME = r'D:\SteamLibrary\steamapps\common\Stationeers\rocketstation_Data\StreamingAssets\Language'
LANG = os.path.join(HERE, '..', 'GameData', 'Language')

shapes = ['Straight', 'Straight3', 'Straight5', 'Straight10', 'Corner', 'TJunction', 'CrossJunction', 'CrossJunction3', 'CrossJunction4', 'CrossJunction5', 'CrossJunction6']
structures = []
for s in shapes:
    structures += ['StructurePipe' + s, 'StructurePipeLiquid' + s, 'StructureInsulatedPipe' + s, 'StructureInsulatedPipeLiquid' + s]
for k in ('Gas', 'Liquid'):
    for n in ('1x1', '1x2', '1x3'):
        structures += ['StructureInLineTank%s%s' % (k, n), 'StructureInsulatedInLineTank%s%s' % (k, n)]
structures += ['StructurePipeInsulatedLiquidCrossJunction']   # the flat four-way insulated liquid pipe has its words in another order
structures += ['StructureTankSmall', 'StructureTankBig', 'StructureTankSmallInsulated', 'StructureTankBigInsulated',
               'StructureLiquidTankSmall', 'StructureLiquidTankBig', 'StructureLiquidTankSmallInsulated', 'StructureLiquidTankBigInsulated',
               'StructureTankSmallInLine', 'StructureTankBigInLine', 'StructureTankSmallInsulatedInLine', 'StructureTankBigInsulatedInLine',
               'StructureLiquidTankSmallInLine', 'StructureLiquidTankBigInLine', 'StructureLiquidTankSmallInsulatedInLine', 'StructureLiquidTankBigInsulatedInLine']
kits = ['ItemKitPipe', 'ItemKitPipeLiquid', 'ItemKitInsulatedPipe', 'ItemKitInsulatedLiquidPipe', 'ItemKitTank', 'ItemKitTankInsulated', 'ItemKitLiquidTank',
        'ItemKitLiquidTankInsulated', 'ItemKitPipeUtility', 'ItemKitPipeUtilityLiquid', 'ItemKitInsulatedPipeUtility', 'ItemKitInsulatedPipeUtilityLiquid', 'ItemKitDynamicCanister', 'ItemKitDynamicLiquidCanister', 'ItemKitDynamicMKIILiquidCanister', 'ItemKitDynamicGasTankAdvanced']
items = ['ItemGasCanisterSmart', 'ItemLiquidCanisterSmart', 'ItemGasCanisterEmpty', 'ItemLiquidCanisterEmpty',
         'DynamicGasCanisterEmpty', 'DynamicGasTankAdvanced', 'DynamicLiquidCanisterEmpty', 'DynamicMKIILiquidCanisterEmpty']

def ours(key):
    if key.startswith('Structure'): return 'StructureRegolithTitanium' + key[len('Structure'):]
    if key.startswith('ItemKit'): return 'ItemKitRegolithTitanium' + key[len('ItemKit'):]
    if key.startswith('Item'): return 'ItemRegolithTitanium' + key[len('Item'):]
    return 'DynamicRegolithTitanium' + key[len('Dynamic'):]   # Dynamic...

LANGS = {
    'english': dict(name=lambda v: 'Titanium ' + v, note=' Titanium: holds three times the pressure of the standard piece.'),
    'french': dict(name=lambda v: v + ' en titane', note=' En titane : tient trois fois la pression de la pièce standard.'),
    'german': dict(name=lambda v: v + ' (Titan)', note=' Aus Titan: hält den dreifachen Druck des Standardteils.'),
    'spanish': dict(name=lambda v: v + ' (titanio)', note=' De titanio: aguanta el triple de presión que la pieza estándar.'),
}
BEGIN, END = '<!-- BEGIN TITANIUM PLUMBING -->', '<!-- END TITANIUM PLUMBING -->'

for lang, f in LANGS.items():
    import xml.etree.ElementTree as ET
    recs = {}
    for r in ET.parse(os.path.join(GAME, lang + '.xml')).getroot().iter('RecordThing'):
        k = r.findtext('Key'); v = r.findtext('Value') or ''; d = r.findtext('Description') or ''
        if k: recs[k] = (html.escape(v, quote=False), html.escape(d, quote=False))
    if lang != 'english':   # a name the game has no translation for falls back to its English one
        for r in ET.parse(os.path.join(GAME, 'english.xml')).getroot().iter('RecordThing'):
            k = r.findtext('Key')
            if k and k not in recs: recs[k] = (html.escape(r.findtext('Value') or '', quote=False), html.escape(r.findtext('Description') or '', quote=False))
    missing = []
    out = ['\t\t' + BEGIN]
    for key in structures + kits + items:
        if key not in recs: missing.append(key); continue
        v, d = recs[key]
        out.append('\t\t<RecordThing>\n\t\t\t<Key>%s</Key>\n\t\t\t<Value>%s</Value>\n\t\t\t<Description>%s</Description>\n\t\t</RecordThing>' % (ours(key), f['name'](v), (d + f['note']).strip()))
    out.append('\t\t' + END)
    block = '\n'.join(out) + '\n'
    p = os.path.join(LANG, lang + '.xml')
    raw = open(p, 'rb').read(); bom = raw.startswith(b'\xef\xbb\xbf'); t = raw.decode('utf-8-sig'); crlf = '\r\n' in t; t = t.replace('\r\n', '\n')
    if BEGIN in t:
        t = re.sub(r'[ \t]*' + re.escape(BEGIN) + r'.*?' + re.escape(END) + r'\n', lambda m: block, t, flags=re.S)
    else:
        assert t.count('\t</Things>') == 1
        t = t.replace('\t</Things>', block + '\t</Things>', 1)
    if crlf: t = t.replace('\n', '\r\n')
    open(p, 'wb').write((b'\xef\xbb\xbf' if bom else b'') + t.encode('utf-8'))
    print(lang, len(out) - 2, 'records;', 'missing in the game file:', missing)
