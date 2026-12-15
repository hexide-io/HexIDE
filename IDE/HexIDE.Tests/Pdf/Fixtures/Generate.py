"""Generate HexIDE's original, MIT-licensed fixed-metric printing test font.

Printable ASCII and a few Unicode test glyphs are rectangles with a 600-unit advance.
No third-party font data or font-generation dependency is used.
"""
from pathlib import Path
import struct


def u16(*values):
    return struct.pack('>' + 'H' * len(values), *values)


def s16(*values):
    return struct.pack('>' + 'h' * len(values), *values)


def u32(*values):
    return struct.pack('>' + 'I' * len(values), *values)


def checksum(data):
    data += b'\0' * (-len(data) % 4)
    return sum(struct.unpack('>' + 'I' * (len(data) // 4), data)) & 0xffffffff


glyph_count = 96  # .notdef plus U+0020..U+007E
head = u32(0x10000, 0x10000, 0, 0x5f0f3cf5) + u16(0, 1000) + bytes(16)
head += s16(0, 0, 500, 700) + u16(0, 8) + s16(2, 1, 0)
hhea = u32(0x10000) + s16(800, -200, 0) + u16(600) + s16(0, 100, 500, 1, 0, 0)
hhea += bytes(8) + s16(0) + u16(glyph_count)
glyph = s16(1, 0, 0, 500, 700) + u16(3, 0) + bytes([1] * 4)
glyph += s16(0, 500, 0, -500) + s16(0, 0, 700, 0)
glyph += b'\0' * (-len(glyph) % 4)
glyf = bytes(12) + glyph * 94
loca = u32(0, 0, *[12 + len(glyph) * n for n in range(95)])
# cmap format 4: a continuous ASCII segment plus the required sentinel.
cmap4 = u16(4, 32, 0, 4, 4, 1, 0, 126, 0xffff, 0, 32, 0xffff, 0xffe1, 1, 0, 0)
cmap12 = u16(12, 0) + u32(76, 0, 5)
for start, end, glyph_id in [(32, 126, 1), (0x301, 0x301, 70), (0x3a9, 0x3a9, 80), (0x5d0, 0x5d1, 81), (0x1f600, 0x1f600, 90)]:
    cmap12 += u32(start, end, glyph_id)
cmap = u16(0, 2, 3, 1) + u32(20) + u16(3, 10) + u32(20 + len(cmap4)) + cmap4 + cmap12
def names(family):
    name = family.encode('utf-16-be')
    result = u16(0, 3, 42)
    for name_id in [1, 4, 6]:
        result += u16(3, 1, 0x409, name_id, len(name), 0)
    return result + name


os2 = bytearray(78)
os2[0:10] = u16(0, 600, 400, 5, 0)  # installable embedding
os2[62:68] = u16(0x40, 32, 126)
os2[68:78] = s16(800, -200, 0) + u16(800, 200)
# A deliberately simple fi ligature proves that output uses shaping, not rune advances.
script = u16(1) + b'DFLT' + u16(8) + u16(4, 0) + u16(0, 0xffff, 1, 0)
feature = u16(1) + b'liga' + u16(8) + u16(0, 1, 0)
ligature = u16(1, 18, 1, 8) + u16(1, 4) + u16(71, 2, 74) + u16(1, 1, 71)
lookup = u16(1, 4) + u16(4, 0, 1, 8) + ligature
gsub = u32(0x10000) + u16(10, 10 + len(script), 10 + len(script) + len(feature))
gsub += script + feature + lookup
tables = {b'GSUB': gsub,
    b'OS/2': bytes(os2), b'cmap': cmap, b'glyf': glyf, b'head': head,
    b'hhea': hhea, b'hmtx': u16(600, 0) * glyph_count, b'loca': loca,
    b'maxp': u32(0x10000) + u16(glyph_count, 4, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0),
    b'name': names('HexIDE Print Test'), b'post': u32(0x30000) + bytes(28),
}
def sfnt(font_tables, start=0):
    count = len(font_tables)
    power = 1 << (count.bit_length() - 1)
    header = u32(0x10000) + u16(count, power * 16, power.bit_length() - 1, (count - power) * 16)
    entries, data = b'', b''
    offset = len(header) + count * 16
    head_offset = 0
    for tag, table in sorted(font_tables.items()):
        entries += tag + u32(checksum(table), start + offset, len(table))
        if tag == b'head':
            head_offset = offset
        padded = table + b'\0' * (-len(table) % 4)
        data += padded
        offset += len(padded)
    font = bytearray(header + entries + data)
    if start == 0:
        font[head_offset + 8:head_offset + 12] = u32((0xb1b0afba - checksum(font)) & 0xffffffff)
    return font


output = Path(__file__).resolve().parent
(output / 'HexPrintTest.ttf').write_bytes(sfnt(tables))

variable = tables | {
    b'name': names('HexIDE Variable Test'),
    b'fvar': u16(1, 0, 16, 2, 1, 20, 0, 8) + b'wght' + u32(100 << 16, 400 << 16, 900 << 16) + u16(0, 1),
    b'gvar': u16(1, 0, 1, 0) + u32(0) + u16(glyph_count, 0) + u32(20 + (glyph_count + 1) * 2)
        + bytes((glyph_count + 1) * 2),
}
(output / 'HexPrintVariable.ttf').write_bytes(sfnt(variable))

restricted = os2[:8] + u16(2) + os2[10:]
first = sfnt(tables, 20)
second = sfnt(tables | {b'name': names('HexIDE Restricted Companion'), b'OS/2': restricted}, 20 + len(first))
(output / 'HexPrintCollection.ttc').write_bytes(b'ttcf' + u32(0x10000, 2, 20, 20 + len(first)) + first + second)
