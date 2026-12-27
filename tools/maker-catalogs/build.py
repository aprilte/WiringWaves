"""同梱メーカーカタログ（src/WiringSystemDiagrammer.Core/Catalogs/*.xml）の生成。

使い方: python3 tools/maker-catalogs/build.py
型式・端末・ピン配置はメーカー資料から転記したもの。資料で確認できない項目は推測せず空欄にし、備考に書く。
"""
import csv
import os
import re
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'src', 'WiringSystemDiagrammer.Core', 'Catalogs')
CHECKED = '2026-12-23 確認'
M, F = 'Male', 'Female'
STD4 = {'1': '茶', '2': '白', '3': '青', '4': '黒'}
STD5 = dict(STD4, **{'5': '灰'})


def pins(colors, signals=None):
    """{番号: 線色} と {番号: 信号} からピン配置を作る。"""
    signals = signals or {}
    return [(n, colors.get(n, ''), signals.get(n, '')) for n in dict.fromkeys(list(colors) + list(signals))]


def blank(numbers):
    return [(n, '', '') for n in numbers]


def conn(shape, gender, count, coding='', pinmap=()):
    return dict(Kind='Connector', Shape=shape, Gender=gender, Pins=count, Coding=coding, pins=list(pinmap))


def m12(gender, count=4, coding='A', pinmap=()):
    return conn('M12', gender, count, coding, pinmap)


def loose(pinmap=(), count=None):
    return dict(Kind='LooseWire', Shape='None', Gender='None', Pins=count or len(pinmap), Coding='', pins=list(pinmap))


def terminal(count):
    return dict(Kind='Terminal', Shape='None', Gender='None', Pins=count, Coding='', pins=[])


class Maker:
    def __init__(self, name, key):
        self.name, self.key, self.items = name, key, []

    def add(self, category, model, name, ports, length='', note='', prefix=None, kind='', output=''):
        if prefix is None:
            prefix = {'Branch': 'BR', 'RelayBox': 'JB', 'Sensor': 'S', 'LightCurtain': 'LC', 'DoorSwitch': 'DS', 'Other': 'X'}.get(category, '')
        self.items.append(dict(category=category, model=model, name=name, ports=ports, length=length, note=note, prefix=prefix,
                               attrs={k: v for k, v in (('Kind', kind), ('Output', output)) if v}))

    def cable(self, model, name, a, b, length, note=''):
        self.add('RelayCable', model, name, [('A端', 'Left', a), ('B端', 'Right', b)], length, note)

    def connector(self, model, name, a, b, note='', length=''):
        self.add('RelayConnector', model, name, [('A端', 'Left', a), ('B端', 'Right', b)], length, note)

    def write(self):
        models = [i['model'] for i in self.items]
        repeated = sorted({m for m in models if 1 < models.count(m)})
        assert not repeated, (self.name, repeated)
        root = ET.Element('Catalog', FormatVersion='1')
        items = ET.SubElement(root, 'Items')
        for i in self.items:
            e = ET.SubElement(items, 'CatalogItem', CatalogId=self.key + ':' + i['model'], Category=i['category'], **i['attrs'])
            for tag, value in (('Maker', self.name), ('Model', i['model']), ('Name', i['name']), ('TagPrefix', i['prefix']),
                               ('LengthM', str(i['length'] or 0)), ('LeadTimeDays', '0'), ('IncludeInParts', 'true'), ('Note', i['note'])):
                ET.SubElement(e, tag).text = value
            ports = ET.SubElement(e, 'Ports')
            for n, (port_name, side, end) in enumerate(i['ports'], 1):
                p = ET.SubElement(ports, 'Port', Id=str(n), Name=port_name, Side=side, **end.get('power', {}))
                t = ET.SubElement(p, 'End', Kind=end['Kind'], Shape=end['Shape'], Gender=end['Gender'],
                                  Pins=str(end['Pins']), Coding=end['Coding'], ImageId='')
                for no, wire, signal in end['pins']:
                    ET.SubElement(t, 'Pin', No=no, Wire=wire, Signal=signal)
        ET.indent(root, '  ')
        path = os.path.join(OUT, self.key.capitalize() + '.xml')
        with open(path, 'wb') as f:
            f.write(b'<?xml version="1.0" encoding="utf-8"?>\n' + ET.tostring(root, 'utf-8') + b'\n')
        print(self.name, len(self.items), os.path.getsize(path))


def meters(value):
    return ('%g' % float(value))


# ---------------------------------------------------------------- OMRON
def omron():
    k = Maker('オムロン', 'OMRON')
    src = '出典: XS5 データシート CSM_XS5_DS_E_14_4（' + CHECKED + '）。XS5 はスマートクリック（ねじ式 XS2 とも嵌合可）。'
    length = dict(A=0.3, B=0.5, C=1, D=2, E=3, F=4, G=5, H=7, J=10, K=15, L=20)
    sheath = {'F': '難燃PVCロボットケーブル', 'S': '難燃PVC細径ロボットケーブル', 'PR': '耐油PURロボットケーブル',
              'P': '耐油PURケーブル', 'SA': '耐スパッタケーブル'}
    p4 = pins(STD4)
    both = {'1': ('S', 'S'), '2': ('L', 'L'), '3': ('S', 'L'), '4': ('L', 'S'), '5': ('S', 'S'), 'B': ('S', 'S')}
    form = {'S': 'ストレート', 'L': 'L字'}
    for digit, letters, end in [('1', 'BCDEFGJKL', 'F'), ('2', 'DG', 'F'), ('3', 'DG', 'F'), ('4', 'DG', 'F'), ('5', 'BCDEFGJ', 'S'),
                                ('B', 'CDGJ', 'PR'), ('1', 'DGJ', 'P'), ('1', 'DG', 'SA')]:
        for c in letters:
            female, male = both[digit]
            k.cable('XS5W-D42%s-%s81-%s' % (digit, c, end),
                    'M12 4Pオス(%s) - メス(%s) %s' % (form[male], form[female], sheath[end]),
                    m12(M, pinmap=p4), m12(F, pinmap=p4), meters(length[c]), src)
    for series, gender, rows in [
            ('XS5F', F, [('1', 'CDEGJKL', 'F'), ('2', 'CDEGJ', 'F'), ('3', 'CDEGJ', 'S'), ('B', 'CDGJ', 'PR'), ('C', 'CDGJ', 'PR'),
                         ('1', 'DGJ', 'P'), ('2', 'DGJ', 'P'), ('1', 'DG', 'SA')]),
            ('XS5H', M, [('1', 'ABCDEG', 'F'), ('2', 'ACDG', 'F'), ('3', 'ABCDG', 'S'), ('1', 'ADG', 'P'), ('2', 'ADG', 'P'), ('1', 'AC', 'SA')])]:
        for digit, letters, end in rows:
            for c in letters:
                k.cable('%s-D42%s-%s80-%s' % (series, digit, c, end),
                        'M12 4P%s(%s) - バラ線 %s' % ('メス' if gender == F else 'オス', 'L字' if digit in '2C' else 'ストレート', sheath[end]),
                        loose(p4), m12(gender, pinmap=p4), meters(length[c]), src)
    p8 = pins({'1': '白', '2': '茶', '3': '緑', '4': '黄', '5': '灰', '6': '桃', '7': '青', '8': '赤'})
    for c in 'DGJ':
        k.cable('XS5F-D821-%sH0-R' % c, 'M12 8Pメス(ストレート) - バラ線', loose(p8), m12(F, 8, pinmap=p8), meters(length[c]), src)
    k.connector('XS5M-D827-4', 'M12 8Pオス パネル取付 はんだ', terminal(8), m12(M, 8, pinmap=blank('12345678')), src)

    for series, gender in (('XS5G', M), ('XS5C', F)):
        g = 'オス' if gender == M else 'メス'
        rows = [('D418', 'ストレート', '圧接', 4)]
        rows += [('D4C%d' % n, 'ストレート', '圧着', 4) for n in (1, 3, 5)]
        if series == 'XS5C':
            rows += [('D4C%d' % n, 'L字', '圧着', 4) for n in (2, 4, 6)]
        rows += [('D42%d' % n, 'ストレート' if n % 2 else 'L字', 'はんだ', 4) for n in range(1, 7)]
        rows += [('D4S%d' % n, 'ストレート' if n % 2 else 'L字', 'ねじ', 4) for n in (1, 2, 3, 4, 5, 6, 7, 9)]
        rows += [('D5S%d' % n, 'ストレート', 'ねじ', 5) for n in (1, 3, 5, 7, 9)]
        for code, shape, method, count in rows:
            k.connector('%s-%s' % (series, code), 'M12 %dP%s 組立式 %s %s' % (count, g, shape, method),
                        terminal(count), m12(gender, count, pinmap=blank('12345'[:count])),
                        src + '結線は使用者が行うため線色は空欄。適合ケーブル径は型式ごとに異なる。')
    for series, gender in (('XS5M', M), ('XS5P', F)):
        g = 'オス' if gender == M else 'メス'
        for digit, mount in (('6', 'リア'), ('7', 'フロント')):
            k.connector('%s-D42%s-5' % (series, digit), 'M12 4P%s パネル取付(%s) 電線付' % (g, mount), loose(p4), m12(gender, pinmap=p4), src, '0.5')
            for count in (4, 5):
                k.connector('%s-D%d2%s-4' % (series, count, digit), 'M12 %dP%s パネル取付(%s) はんだ' % (count, g, mount),
                            terminal(count), m12(gender, count, pinmap=blank('12345'[:count])), src)

    # 分岐コネクタ
    def branch(model, name, ports, length='', note=''):
        k.add('Branch', model, name, ports, length, note)
    sig = lambda **kw: [(n[1:], '', s) for n, s in kw.items()]
    joined = [('CN0', 'Left', m12(M, pinmap=sig(p1='共通', p2='CN1-4', p3='共通', p4='CN2-4'))),
              ('CN1', 'Right', m12(F, pinmap=sig(p1='共通', p2='未接続', p3='共通', p4='CN0-2'))),
              ('CN2', 'Right', m12(F, pinmap=sig(p1='共通', p2='未接続', p3='共通', p4='CN0-4')))]
    warn = 'ねじ結線の組立式コネクタは CN1・CN2 に同時接続できない（データシート注記）。'
    for c in 'BCDE':
        branch('XS5R-D426-%s11-F' % c, 'M12 Y型分岐 メス×2 - オス ケーブル付', joined, meters(length[c]), src + warn)
    wire = [('1', '茶', '共通'), ('2', '白', 'CN1-4'), ('3', '青', '共通'), ('4', '黒', 'CN2-4')]
    for c in 'DG':
        branch('XS5R-D426-%s10-F' % c, 'M12 Y型分岐 メス×2 - バラ線',
               [('CN0', 'Left', loose(wire))] + joined[1:], meters(length[c]), src + warn)
    parallel = lambda gender: m12(gender, pinmap=[(n, '', '全口並列') for n in '1234'])
    branch('XS5R-D426-1', 'M12 Y型分岐 メス×2 - オス', joined, note=src + warn)
    branch('XS5R-D426-5', 'M12 Y型分岐 全ピン並列', [('CN0', 'Left', parallel(M)), ('CN1', 'Right', parallel(F)), ('CN2', 'Right', parallel(F))], note=src + warn)
    src2 = '出典: XS2 データシート CSM_XS2_DS_E_12_10 p.26-27（' + CHECKED + '）。M12 ねじ式。XS5 に無い分岐のみ登録。'
    for tail, pin in (('81', '2'), ('82', '4')):
        other = '4' if pin == '2' else '2'
        cn2 = [('1', '', '共通'), ('2', '', 'CN0-4' if pin == '2' else ''), ('3', '', '共通'), ('4', '', 'CN0-4' if pin == '4' else '')]
        branch('XS2R-D426-' + tail, 'M12 Y型分岐 メス×2 - オス',
               [('CN0', 'Left', m12(M, pinmap=sig(p1='共通', p2='CN1-2', p3='共通', p4='CN2-' + pin))),
                ('CN1', 'Right', m12(F, pinmap=sig(p1='共通', p2='CN0-2', p3='共通', p4=''))),
                ('CN2', 'Right', m12(F, pinmap=cn2))], note=src2 + '信号欄が空のピンは資料で接続先の記載なし。')
    t1 = [('1', '', '共通'), ('2', '', '未接続'), ('3', '', '共通')]
    t_c = lambda gender: m12(gender, pinmap=[('1', '', '共通'), ('2', '', 'A-4'), ('3', '', '共通'), ('4', '', 'B-4')])
    branch('XS2R-D422-1', 'M12 T型分岐 メス×2 - オス',
           [('C', 'Left', t_c(M)), ('A', 'Right', m12(F, pinmap=t1 + [('4', '', 'C-2')])), ('B', 'Right', m12(F, pinmap=t1 + [('4', '', 'C-4')]))], note=src2)
    branch('XS2R-D422-5', 'M12 T型分岐 全ピン並列 メス×2 - オス',
           [('C', 'Left', parallel(M)), ('A', 'Right', parallel(F)), ('B', 'Right', parallel(F))], note=src2)
    branch('XS2R-D423-1', 'M12 T型分岐 オス×2 - メス',
           [('A', 'Left', m12(M, pinmap=t1 + [('4', '', 'C-2')])), ('B', 'Left', m12(M, pinmap=t1 + [('4', '', 'C-4')])), ('C', 'Right', t_c(F))], note=src2)
    no12 = [('1', '', '未接続'), ('2', '', '未接続')]
    branch('XS2R-D424-1', 'M12 T型分岐 メス×2 - オス（直列入力用）',
           [('B', 'Left', m12(M, pinmap=no12 + [('3', '', 'A-3'), ('4', '', 'C-4')])),
            ('A', 'Right', m12(F, pinmap=no12 + [('3', '', 'B-3'), ('4', '', 'C-3')])),
            ('C', 'Right', m12(F, pinmap=no12 + [('3', '', 'A-4'), ('4', '', 'B-4')]))], note=src2)
    k.write()


# ---------------------------------------------------------------- BALLUFF
def balluff():
    k = Maker('BALLUFF', 'BALLUFF')
    src = '出典: BCC カタログ 2009年3月版 p.%s（' + CHECKED + '）。現行の販売状況は要確認。'
    three, four = {'1': '茶', '3': '青', '4': '黒'}, STD4
    single = {'001': three, '004': three, '036': three, '003': four, '008': four, '010': four, '014': four}
    double = {'300': '134', '602': '134', '304': '1234', '606': '1234', '650': '1234'}
    sheath = {'PX': 'PUR', 'PS': 'PUR シールド', 'VX': 'PVC', 'VS': 'PVC シールド'}
    skipped = 0

    def end(code, gender, pinmap):
        shape = 'M8' if code[1] == '3' else 'M12'
        return conn(shape, gender, int(code[3]), 'A' if shape == 'M12' else '', pinmap)

    def text(code, gender):
        return '%s %sP%s(%s)' % ('M8' if code[1] == '3' else 'M12', code[3], 'オス' if gender == M else 'メス', 'ストレート' if code[2] == '1' else 'L字')

    with open(os.path.join(HERE, 'balluff.tsv'), encoding='utf-8') as f:
        for row in csv.DictReader(f, delimiter='\t'):
            left, right, style, figure, cable, tail = row['type'].split('-')
            length = meters(int(tail) / 10.0)
            led = ' LED付' if row['led'] == '1' else ''
            note = '型番: BCC %s。' % row['type'] + src % row['page'] + ('LED は PNP 用。' if led else '')
            if right == '0000':
                if figure not in single:
                    skipped += 1
                    continue
                gender = F if style[0] == '1' else M
                pinmap = pins(single[figure])
                if cable[1] == 'S':
                    note += 'シールドはナットへ接続。'
                k.cable(row['order'], text(left, gender) + ' - バラ線 ' + sheath[cable[:2]] + led,
                        loose(pinmap), end(left, gender, pinmap), length, note)
            else:
                numbers = double[figure]
                both_m12 = left[1] == right[1] == '4' and figure in ('304', '606', '650')
                pinmap = pins(four) if both_m12 else blank(numbers)
                note += '両端は同番号直結。' + ('' if both_m12 else '線色は資料で未確認。')
                k.cable(row['order'], text(right, M) + ' - ' + text(left, F) + ' ' + sheath[cable[:2]] + led,
                        end(right, M, pinmap), end(left, F, pinmap), length, note)
    src2 = '出典: BALLUFF 製品データシート 2019-2020年版（' + CHECKED + '）。II/III は 3 極配線、5 極形状。'
    for model, kind, name, length, extra in [
            ('BCC0F56', 'BCC M414-M415-M415-U0051-000', 'M12 T型分岐 メス×2 - オス', '', ''),
            ('BCC0F57', 'BCC M414-M415-M415-U0052-000', 'M12 T型分岐 メス×2 - オス LED付', '', 'LED付（30V DC まで）。'),
            ('BCC0ALE', 'BCC U2011-003', 'M12 Y型分岐 メス×2 - オス LED付 ケーブル付', '0.3', 'LED付。')]:
        leg = lambda target: m12(F, 5, pinmap=[('1', '', '共通'), ('3', '', '共通'), ('4', '', target)])
        k.add('Branch', model, name,
              [('I', 'Left', m12(M, pinmap=[('1', '', '共通'), ('2', '', 'III-4'), ('3', '', '共通'), ('4', '', 'II-4')])),
               ('II', 'Right', leg('I-4')), ('III', 'Right', leg('I-2'))], length, '型番: %s。' % kind + src2 + extra)
    k.write()
    print('  BALLUFF 除外（NC型3線式）', skipped)


# ---------------------------------------------------------------- SMC
def smc():
    k = Maker('SMC', 'SMC')
    src = '出典: SMC カタログ M8/M12 コネクタ・付属品 fbus-p216-249（' + CHECKED + '）。'
    size = lambda codes: [(c, meters(int(c) / 10.0)) for c in codes.split()]
    ethernet = pins({'1': '黄', '2': '白', '3': '橙', '4': '青'}, {'1': 'TD+', '2': 'RD+', '3': 'TD-', '4': 'RD-'})
    # Ethernet 系
    for c, l in size('010 020 030 050 100'):
        k.cable('EX9-AC%sEN-PSRJ' % c, 'フィールドバス M12 Dオス - RJ45',
                conn('Rj45', M, 8, '', [('1', '白/橙', 'TD+'), ('2', '橙', 'TD-'), ('3', '白/緑', 'RD+'), ('6', '緑', 'RD-')]),
                m12(M, 4, 'D', [('1', '白/橙', 'TD+'), ('2', '白/緑', 'RD+'), ('3', '橙', 'TD-'), ('4', '緑', 'RD-')]), l,
                src + 'M12-1→RJ45-1、2→3、3→2、4→6。')
    for c, l in size('005 010 020 030 050 100'):
        for tail, shape in (('PSPS', 'ストレート'), ('PAPA', 'アングル')):
            k.cable('EX9-AC%sEN-%s' % (c, tail), 'フィールドバス M12 Dオス 両端 ' + shape, m12(M, 4, 'D', ethernet), m12(M, 4, 'D', ethernet), l, src)
    k.cable('PCA-1446566', 'フィールドバス M12 Dオス - バラ線', loose(ethernet), m12(M, 4, 'D', ethernet), '5', src)

    def assembly(model, name, end):
        k.connector(model, name + ' 現地組立', terminal(end['Pins']), end, src + '結線は使用者が行うため線色は空欄。')
    assembly('PCA-1446553', 'Ethernet M12 Dオス', m12(M, 4, 'D', pins({}, {'1': 'TD+', '2': 'RD+', '3': 'TD-', '4': 'RD-'})))

    cclink = {'1': 'SLD', '2': 'DB', '3': 'DG', '4': 'DA'}
    dnet = {'1': 'DRAIN', '2': 'V+', '3': 'V-', '4': 'CAN_H', '5': 'CAN_L'}
    pbus = {'2': 'A Line', '4': 'B Line'}
    wires = {'CC-Link': pins({'1': 'シールド', '2': '白', '3': '黄', '4': '青'}, cclink),
             'DeviceNet': pins({'1': 'シールド', '2': '赤', '3': '黒', '4': '白', '5': '青'}, dnet),
             'PROFIBUS DP': pins({'2': '緑', '4': '赤'}, pbus)}
    signals = {'CC-Link': pins({}, cclink), 'DeviceNet': pins({}, dnet), 'PROFIBUS DP': pins({}, pbus)}
    for bus, count, coding, female, male, asm_male, asm_female in [
            ('CC-Link', 4, 'A', '1567720', '1567717', '1075526', '1075527'),
            ('DeviceNet', 5, 'A', '1557633', '1557646', '1075528', '1075529'),
            ('PROFIBUS DP', 5, 'B', '1557688', '1557691', '1075530', '1075531')]:
        extra = 'シールドはナットへ接続。ピン 1・3・5 は未使用。' if coding == 'B' else ''
        for code, gender in ((female, F), (male, M)):
            k.cable('PCA-' + code, '%s M12 %s%s - バラ線' % (bus, coding, 'メス' if gender == F else 'オス'),
                    loose(wires[bus]), m12(gender, count, coding, wires[bus]), '5', src + extra)
        for code, gender in ((asm_male, M), (asm_female, F)):
            assembly('PCA-' + code, '%s M12 %s%s' % (bus, coding, 'メス' if gender == F else 'オス'), m12(gender, count, coding, signals[bus]))
    for tag, bus, count in (('MJ', 'CC-Link', 4), ('DN', 'DeviceNet', 5)):
        for c, l in size('005 010 020 030 050 100'):
            for tail, shape in (('SSPS', 'ストレート'), ('SAPA', 'アングル')):
                k.cable('EX9-AC%s%s-%s' % (c, tag, tail), '%s M12 Aオス - メス %s' % (bus, shape),
                        m12(M, count, 'A', wires[bus]), m12(F, count, 'A', wires[bus]), l, src)
    k.add('Other', 'PCA-1557675', 'DeviceNet 終端抵抗 M12 Aオス', [('接続口', 'Left', m12(M, 5, 'A', signals['DeviceNet']))], note=src)
    k.add('Other', 'PCA-1557727', 'PROFIBUS DP 終端抵抗 M12 Bオス', [('接続口', 'Left', m12(M, 5, 'B', signals['PROFIBUS DP']))], note=src)

    # 電源
    b5 = pins(STD5, {'1': '24V DC（出力用）', '2': '0V（出力用）', '3': '24V DC（制御・入力用）', '4': '0V（制御・入力用）', '5': '未接続'})
    for code, l, shape in (('1564927', '2', 'ストレート'), ('1564930', '6', 'ストレート'), ('1564943', '2', 'アングル'), ('1564969', '6', 'アングル')):
        k.cable('PCA-' + code, '電源 M12 5P Bメス - バラ線 ' + shape, loose(b5), m12(F, 5, 'B', b5), l, src)
    s5 = pins({'1': '赤/白', '2': '赤', '3': '緑', '4': '赤/橙', '5': '赤/黒'},
              {'1': '0V（出力・バルブ用）', '2': '0V（制御・入力用）', '3': 'FE', '4': '24V DC（制御・入力用）', '5': '24V DC（出力・バルブ用）'})
    s4 = pins({'1': '赤', '2': '緑', '3': '白', '4': '黒'},
              {'1': '24V DC（バルブ用）', '2': '24V DC（制御・入力用）', '3': '0V（制御・入力用）', '4': '0V（バルブ用）'})
    for count, table, rows in ((5, s5, ('1558810', '1558823', '1558836', '1558849')), (4, s4, ('1415999', '1415996', '1416000', '1415997'))):
        for code, l, shape in zip(rows, '2626', ('ストレート', 'ストレート', 'アングル', 'アングル')):
            k.cable('PCA-' + code, '電源 7/8インチ %dPメス - バラ線 %s' % (count, shape), loose(table), conn('Inch78', F, count, '', table), l, src)
    assembly('PCA-1578081', '電源 7/8インチ 5Pメス', conn('Inch78', F, 5, '', blank('12345')))
    p5 = pins(STD5)
    for c, l in size('010 050'):
        for tail, shape in (('S', 'ストレート'), ('A', 'アングル')):
            k.cable('EX500-AP%s-%s' % (c, tail), '電源 M12 5P Aメス - バラ線 ' + shape, loose(p5), m12(F, 5, 'A', p5), l,
                    src + '信号の割り付けは接続機種により異なる。')
    gy = {'1': '24V DC（バルブ用）', '2': '0V（バルブ用）', '3': '24V DC（制御用）', '4': '0V（制御用）', '5': '未接続'}
    for code, l in (('1401807', '1.5'), ('1401808', '3'), ('1401809', '5')):
        table = pins(dict(STD4, **{'5': '緑/黄'}), gy)
        k.cable('PCA-' + code, '電源 M12 5P Bメス - バラ線', loose(table), m12(F, 5, 'B', table), l, src)
    for code, l in (('1401804', '1.5'), ('1401805', '3'), ('1401806', '5')):
        table = pins(dict(STD4, **{'5': '緑/黄'}))
        k.cable('PCA-' + code, '電源 M12 5P Aメス - バラ線', loose(table), m12(F, 5, 'A', table), l, src + '信号の割り付けはカタログ参照。')
    for c, l in size('010 030 050'):
        k.cable('EX9-AC%s-1' % c, '電源 M12 5P Bメス - バラ線', loose(p5), m12(F, 5, 'B', p5), l, src)
    for c, l in size('010 030'):
        k.cable('EX9-AC%s-7' % c, '電源 M12 5P Aオス - バラ線', loose(p5), m12(M, 5, 'A', p5), l, src)
    k.cable('EX9-AC002-2', 'SIユニット - パワーブロック M12 Bオス - Bメス', m12(M, 5, 'B', p5), m12(F, 5, 'B', p5), '0.2', src)
    k.cable('EX9-AC002-3', 'SIユニット - パワーブロック M12 Bオス - Aメス', m12(M, 5, 'B', p5), m12(F, 5, 'A', p5), '0.2', src)
    k.cable('EX9-AC002-4', 'SIユニット - パワーブロック M12 Bオス - 4P Aメス',
            m12(M, 5, 'B', [('1', '茶', '相手1'), ('2', '白', '相手3')]), m12(F, 4, 'A', [('1', '茶', '相手1'), ('3', '白', '相手2')]), '0.2',
            src + 'オス2→メス3。他のピンは未接続。')
    for c, l in size('010 030 050'):
        k.cable('EX9-AC%s-5' % c, 'AS-Interface電源 M12 4P Aオス - 5P Bメス',
                m12(M, 4, 'A', [('1', '茶', '相手1'), ('3', '白', '相手2')]), m12(F, 5, 'B', [('1', '茶', '相手1'), ('2', '白', '相手3')]), l,
                src + 'メス2→オス3。他のピンは未接続。')
    p8 = pins({'1': '白', '2': '茶', '3': '緑', '4': '黄', '5': '灰', '6': '桃', '7': '青', '8': 'シールド'})
    for c, l in size('003 005 010 030 050 100'):
        for tail, shape in (('SSPS', 'ストレート'), ('SAPA', 'アングル')):
            k.cable('EX500-AC%s-%s' % (c, tail), 'EX500 分岐ケーブル M12 8Pオス - メス ' + shape, m12(M, 8, 'A', p8), m12(F, 8, 'A', p8), l, src)
    k.add('Other', 'EX500-AC000-S', 'EX500 終端プラグ M12 8Pオス', [('接続口', 'Left', m12(M, 8, 'A', blank('12345678')))], note=src)

    # センサ入力用
    k.cable('PCA-1557769', 'M12 4Pオス - メス', m12(M, 4, 'A', blank('1234')), m12(F, 4, 'A', blank('1234')), '3', src + '同番号直結。線色は資料に記載なし。')
    k.cable('PCA-1557772', 'M8 3Pオス - メス', conn('M8', M, 3, '', blank('134')), conn('M8', F, 3, '', blank('134')), '3', src + '同番号直結。線色は資料に記載なし。')
    k.connector('PCA-1557730', 'M8 3Pオス 現地組立', terminal(3), conn('M8', M, 3, '', pins({'1': '茶', '3': '青', '4': '黒'})), src)
    for code in ('1557743', '1557756'):
        k.connector('PCA-' + code, 'M12 4Pオス 現地組立', terminal(4), m12(M, 4, 'A', pins(STD4)), src)
    leg5 = lambda target: m12(F, 5, 'A', [('1', '', '共通'), ('2', '', '4と内部短絡'), ('3', '', '共通'), ('4', '', target), ('5', '', '共通')])
    k.add('Branch', 'PCA-1557785', 'M12 Y型分岐 5Pメス×2 - 5Pオス',
          [('CN0', 'Left', m12(M, 5, 'A', [('1', '', '共通'), ('2', '', '②-4'), ('3', '', '共通'), ('4', '', '①-4'), ('5', '', '共通')])),
           ('①', 'Right', leg5('CN0-4')), ('②', 'Right', leg5('CN0-2'))], note=src)
    leg3 = lambda target: conn('M8', F, 3, '', [('1', '', '共通'), ('3', '', '共通'), ('4', '', target)])
    k.add('Branch', 'PCA-1557798', 'Y型分岐 M8 3Pメス×2 - M12 4Pオス',
          [('CN0', 'Left', m12(M, 4, 'A', [('1', '', '共通'), ('2', '', '②-4'), ('3', '', '共通'), ('4', '', '①-4')])),
           ('①', 'Right', leg3('CN0-4')), ('②', 'Right', leg3('CN0-2'))], note=src)
    k.write()


# ---------------------------------------------------------------- キーエンス
def keyence():
    k = Maker('キーエンス', 'KEYENCE')
    v, zero = '電源 +V', '0V'
    four = lambda two, black: pins(STD4, {'1': v, '2': two, '3': zero, '4': black})
    emitters = {'pr-g': pins({'1': '茶', '3': '青', '4': '黒'}, {'1': v, '3': zero, '4': '投光停止入力'}),
                'pr-m_f': pins({'1': '茶', '3': '青'}, {'1': v, '3': zero})}
    wires = lambda *rows: [('', color, signal) for color, signal in rows]
    power = (('茶', v), ('青', zero))
    out, monitor, inp = ('黒', '制御出力'), ('橙', 'モニタ出力'), ('桃', '外部入力')
    two_out = (('黒', '制御出力1'), ('白', '制御出力2'))
    child = lambda two, black: pins({'2': '白', '4': '黒'}, {'2': two, '4': black})
    # 入出力回路図（/io/ ページ）を目視で確認した型式だけに信号を入れる。
    table = {
        'pr-g': four('出力2', '出力1'), 'pr-m_f': four('出力2', '出力1'),
        'lr-z': four('外部入力', '制御出力'), 'lr-w': four('外部入力', '制御出力'),
        'fd-q': four('ch.2（出力・入力・アナログ切換）', 'ch.1 出力'),
        'fd-r': four('ch.2（出力・入力・アナログ切換）', 'ch.1（出力・アナログ切換）'),
    }
    model_table = {
        # 親機。子機（電源線なし）は出力・入力だけを持つ。
        'FS-N11N': wires(*power, out), 'FS-N12N': wires(out), 'FS-N11P': wires(*power, out), 'FS-N12P': wires(out),
        'FS-N11MN': wires(*power, out, monitor),
        'FS-N13N': wires(*power, *two_out, inp), 'FS-N14N': wires(*two_out, inp),
        'FS-N13P': wires(*power, *two_out, inp), 'FS-N14P': wires(*two_out, inp),
        'FS-N11CN': four('外部入力', '制御出力'), 'FS-N15CN': four('外部入力', '制御出力'), 'FS-N12CN': child('外部入力', '制御出力'),
        'FS-N11CP': four('外部入力', '制御出力'), 'FS-N15CP': four('外部入力', '制御出力'), 'FS-N12CP': child('外部入力', '制御出力'),
        'FS-N13CP': four('制御出力2', '制御出力1'), 'FS-N14CP': child('制御出力2', '制御出力1'),
        'LV-N11N': wires(*power, *two_out, inp), 'LV-N12N': wires(*two_out, inp),
        'LV-N11P': wires(*power, *two_out, inp), 'LV-N12P': wires(*two_out, inp),
        'LV-N11MN': wires(*power, out, monitor, inp),
        'LV-N11CN': four('外部入力', '制御出力'), 'LV-N12CN': child('外部入力', '制御出力'),
        'LV-N11CP': four('外部入力', '制御出力'), 'LV-N12CP': child('外部入力', '制御出力'),
        'PS-N11N': wires(*power, out, inp), 'PS-N12N': wires(out), 'PS-N11P': wires(*power, out, inp), 'PS-N12P': wires(out),
        'PS-N11CN': four('外部入力', '制御出力'), 'PS-N12CN': child('外部入力', '制御出力'),
        'PS-N11CP': four('外部入力', '制御出力'), 'PS-N12CP': child('外部入力', '制御出力'),
    }

    def end(code, series, model, twin_emitter):
        pinmap = emitters.get(series, []) if twin_emitter else model_table.get(model, table.get(series, []))
        if code[0] == 'W':
            return loose(pinmap, int(code[1:]) or None)
        if code[0] == 'T':
            return terminal(0)
        shape, count = re.match(r'(M8|M12)-(\d+)', code).groups()
        gender = F if code.endswith('F') else M
        coding = '' if shape == 'M8' else 'X' if 'X' in code else 'A'
        # 線色はコネクタ側では適合ケーブルの色
        return conn(shape, gender, int(count), coding, pinmap)

    # 消費電流・消費電力。値は通常時・DC24V・負荷電流を除く。条件が複数ある型式は最大値（詳細は備考に転記）。
    with open(os.path.join(HERE, 'keyence_power.tsv'), encoding='utf-8') as f:
        power_table = {r['model']: r for r in csv.DictReader(f, delimiter='\t')}

    def supply(end, ma, watt=''):
        if ma or watt:
            end['power'] = dict([('Supply', 'DC24V')] + ([('CurrentMa', ma)] if ma else []) + ([('PowerW', watt)] if watt else []))

    with open(os.path.join(HERE, 'keyence.tsv'), encoding='utf-8') as f:
        for row in csv.DictReader(f, delimiter='\t'):
            series, model = row['series'], row['model']
            codes = row['end'].split('+')
            if row['twin']:
                ports = [('投光器', 'Left', end(codes[0], series, model, True)), ('受光器', 'Left', end(codes[0], series, model, False))]
            elif len(codes) == 2:
                ports = [('電源・I/O', 'Left', end(codes[0], series, model, False)), ('イーサネット', 'Left', end(codes[1], series, model, False))]
            else:
                ports = [('接続口', 'Left', end(codes[0], series, model, False))]
            note = '出典: キーエンス ' + row['url'] + '（' + CHECKED + '）。'
            ends = [p[2] for p in ports]
            spec = power_table[model]
            supply(ends[0], spec['ma'], spec['w'])
            if row['twin']:
                supply(ends[1], spec['ma2'])
            text = re.sub(r'\s*\*\d+', '', spec['text']).strip()
            note += ('消費（資料の記載）: ' if 'power' in ends[0] else 'DC24V 時の消費電流は資料に記載なし。もれ電流・他条件の値: ') + text + '。'
            if not all(e['pins'] for e in ends):
                note += 'ピン配置は未確認。'
            if any(e['Kind'] != 'Connector' and e['Pins'] == 0 for e in ends):
                note += '芯数（端子数）は未確認。'
            if codes[0] == 'M12-0':
                note += '極数は未確認。'
            elif codes[0].startswith('M12') and series not in ('iv3', 'iv4'):
                note += 'M12 のコードは資料に明記がなく、標準の A として登録。'
            k.add(row['category'], model, row['name'], ports, note=note, kind=row['kind'], output=row['output'])

    # 接続ケーブル（コネクタ片端・バラ線）
    p4 = pins(STD4)
    src = '出典: キーエンス %s シリーズ ラインナップ／入出力回路図（' + CHECKED + '）。線色は入出力回路図のピン番号との対応。'
    pvc, pur = 'PVC 標準', 'PUR 耐油'
    for shape, form, sheath, series, rows in [
            ('M8', 'ストレート', pvc, 'FS-N・LR-Z・PR-M/F', (('OP-73864', '2'), ('OP-73865', '10'))),
            ('M8', 'L字', pvc, 'LR-Z・PR-M/F', (('OP-85497', '2'),)),
            ('M8', 'ストレート', pvc, 'PR-G', (('OP-87625', '2'), ('OP-87626', '10'))),
            ('M8', 'L字', pvc, 'PR-G', (('OP-87630', '2'),)),
            ('M8', 'ストレート', pur, 'PR-G・LR-Z', (('OP-87628', '2'), ('OP-87629', '10'))),
            ('M8', 'L字', pur, 'PR-G・LR-Z', (('OP-87632', '2'), ('OP-87633', '10'))),
            ('M8', 'ストレート', 'PVC 耐薬（SUS316L）', 'PR-G・LR-Z', (('OP-87621', '2'),)),
            ('M8', 'L字', 'PVC 耐薬（SUS316L）', 'PR-G・LR-Z', (('OP-87619', '2'),)),
            ('M12', 'ストレート', pvc, 'LR-W・FD-R', (('OP-75721', '2'), ('OP-87272', '5'), ('OP-85502', '10'))),
            ('M12', 'L字', pvc, 'LR-W・FD-Q', (('OP-75722', '2'), ('OP-87273', '5'), ('OP-87274', '10'))),
            ('M12', 'ストレート', pvc, 'LR-T', (('OP-87634', '2'), ('OP-87635', '10'))),
            ('M12', 'L字', pvc, 'LR-T', (('OP-87638', '2'), ('OP-87639', '10'))),
            ('M12', 'ストレート', pur, 'LR-W・FD-R・GP-M', (('OP-87636', '2'), ('OP-88067', '5'), ('OP-87637', '10'))),
            ('M12', 'L字', pur, 'LR-W・FD-Q・GP-M', (('OP-87640', '2'), ('OP-88068', '5'), ('OP-87641', '10'))),
            ('M12', 'ストレート', 'PUR 屋外（SUS316L）', 'FD-R', (('OP-88196', '10'),))]:
        colors = p4 if series != 'LR-T' else []
        for model, length in rows:
            k.cable(model, '%s 4Pメス(%s) - バラ線 %s' % (shape, form, sheath), loose(colors, 4),
                    conn(shape, F, 4, 'A' if shape == 'M12' else '', colors), length,
                    src % series if colors else '出典: キーエンス LR-T シリーズ ラインナップ（' + CHECKED + '）。線色は未確認。')

    # M8-M12 変換ケーブル（両端コネクタ）。ピンの対応は資料に記載がなく、利用者の判断で同じ番号どうしの直結とする。線色は空欄。
    base = 'https://www.keyence.co.jp/products/'
    for model, name, m12_pins, length, page, text in [
            ('OP-80282', 'M12 4Pオス(ストレート) - M8 4Pメス(ストレート) PVC', 4, '0.3', 'sensor/photoelectric/lr-z/models/op-80282/',
             '4 芯。オス・メスは、対象商品（M8コネクタセンサ）から判断。'),
            ('OP-88456', 'M12 4Pオス(ストレート) - M8 4Pメス(ストレート) PVC', 4, '2', 'process/flow/fd-h/models/op-88456/', ''),
            ('OP-88071', 'M12 オス(ストレート) - M8 4Pメス PUR 耐油', 0, '2', 'process/flow/fd-h/models/op-88071/',
             'オス・メスと M8 の極数は、対象商品（CS-L などの M8 4 ピンのセンサ）から判断。M12 の極数は資料に記載なし。')]:
        k.cable(model, name, m12(M, m12_pins, 'A', blank('1234')), conn('M8', F, 4, '', blank('1234')), length,
                '出典: キーエンス ' + base + page + '（2026-12-27 確認）。' + text + 'M12 のコードは明記がなく、標準の A として登録。ピンの対応は資料に記載がなく、同じ番号どうしの直結（1-1、2-2、3-3、4-4）として登録（現物で要確認）。')
    k.write()


def common():
    """メーカー品ではない汎用の型枠。左右の同じ順番の口が、同じ番号の端子どうしで直結する。"""
    c = Maker('（汎用）', 'COMMON')
    for n in (4, 8, 16):
        c.add('RelayBox', '中継盤-%d回路' % n, '左右端子台 4P×%d' % n,
              [('L%d' % i, 'Left', terminal(4)) for i in range(1, n + 1)] + [('R%d' % i, 'Right', terminal(4)) for i in range(1, n + 1)],
              note='実在の型式ではない汎用の型枠。L1 と R1 のように、左右の同じ番号の口・端子どうしが直結。型式・端子数は実物に合わせて編集する。')
    c.write()


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    omron()
    balluff()
    smc()
    common()
    keyence()
