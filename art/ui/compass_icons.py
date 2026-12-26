"""The places on the compass: your house, your shop, self storage, and your van. In the menu's own colors (Gui.Palette), with a dark edge so they
stand out on the strip. 256 x 256 in Resources/Menu. Run it from the repo's top folder. With a path after it, it only draws them there."""
import math, os, struct, sys, uuid, zlib

OUT = 'Game/Assets/WhileYouWereOut/Resources/Menu/'
BG, INK, PINK, GREEN, GOLD = (0x0f, 0x14, 0x20), (0xe8, 0xe4, 0xd4), (0xf7, 0xb3, 0xc6), (0x7f, 0xd6, 0xa4), (0xf2, 0xc4, 0x6d)
BLUE = (0x5b, 0x9b, 0xe6) # the stripe down the side of it
dark = lambda c, by=0.72: tuple(round(v * by) for v in c)
EDGE = 13

box = lambda x0, y0, x1, y1, r=4: lambda x, y: math.hypot(max(x0 + r - x, 0, x - x1 + r), max(y0 + r - y, 0, y - y1 + r)) + min(0, max(x0 + r - x, x - x1 + r, y0 + r - y, y - y1 + r)) - r
dot = lambda cx, cy, r: lambda x, y: math.hypot(x - cx, y - cy) - r
any_of = lambda *s: lambda x, y: min(f(x, y) for f in s)
both = lambda a, b: lambda x, y: max(a(x, y), b(x, y))

def shape(*points): # any polygon, by how far it is from its nearest side
    sides = list(zip(points, points[1:] + points[:1]))
    def far(x, y):
        inside, near = False, 1e9
        for (ax, ay), (bx, by) in sides:
            t = max(0, min(1, ((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2)))
            near = min(near, math.hypot(x - ax - t * (bx - ax), y - ay - t * (by - ay)))
            if (ay > y) != (by > y) and x < (bx - ax) * (y - ay) / (by - ay) + ax: inside = not inside
        return -near if inside else near
    return far

roof, walls, chimney = shape((128, 26), (238, 126), (212, 142), (44, 142), (18, 126)), box(48, 120, 208, 226), box(172, 36, 200, 100)
awning = [any_of(box(24 + i * 41.6, 52, 24 + (i + 1) * 41.6, 108, 0), both(dot(44.8 + i * 41.6, 108, 20.8), box(0, 104, 256, 140, 0))) for i in range(5)]
shop = box(40, 100, 216, 226)
van, wheels = any_of(box(16, 62, 186, 190, 10), shape((180, 74), (212, 78), (232, 126), (240, 134), (240, 190), (170, 190))), (66, 194)
unit, shutter = box(28, 38, 228, 226), box(56, 92, 200, 226, 2)

# Each is what's drawn, from the back to the front.
ICONS = {
    'home': [(chimney, dark(PINK)), (walls, INK), (roof, PINK), (box(104, 160, 152, 226, 2), BG), (dot(142, 196, 5), GOLD)],
    'shop': [(shop, INK), (box(58, 156, 134, 200, 2), BG), (box(152, 156, 198, 226, 2), BG), (lambda x, y: any_of(*awning)(x, y) - 8, BG)] + [(a, INK if i % 2 else GREEN) for i, a in enumerate(awning)] + [(box(24, 40, 232, 60, 3), dark(GREEN))],
    'storage': [(unit, INK), (box(28, 38, 228, 74), dark(GOLD)), (shutter, GOLD)] + [(box(56, y, 200, y + 12, 0), dark(GOLD, 0.55)) for y in (120, 158, 196)] + [(box(108, 176, 148, 190, 3), BG)],
    'van': [(van, INK), (box(16, 136, 240, 158, 0), BLUE), (shape((178, 88), (204, 90), (219, 124), (178, 124)), BG), (box(158, 88, 163, 190, 0), dark(INK, 0.55))]
        + [(dot(x, 192, 27), BG) for x in wheels] + [(dot(x, 192, 12), dark(INK)) for x in wheels],
}

def draw(layers):
    whole = any_of(*[f for f, _ in layers])
    rows = []
    for y in range(256):
        row = []
        for x in range(256):
            color, alpha = BG, max(0, min(1, 0.5 - (whole(x + 0.5, y + 0.5) - EDGE)))
            if alpha > 0:
                for far, ink in layers:
                    a = max(0, min(1, 0.5 - far(x + 0.5, y + 0.5)))
                    if a > 0: color = tuple(c + (i - c) * a for c, i in zip(color, ink))
            row.append((*[round(c) for c in color], round(alpha * 255)))
        rows.append(row)
    return rows

def save(path, rows):
    part = lambda kind, data: struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
    data = b''.join(b'\0' + bytes(v for p in row for v in p) for row in rows)
    open(path, 'wb').write(b'\x89PNG\r\n\x1a\n' + part(b'IHDR', struct.pack('>IIBBBBB', len(rows[0]), len(rows), 8, 6, 0, 0, 0)) + part(b'IDAT', zlib.compress(data, 9)) + part(b'IEND', b''))

if __name__ == '__main__':
    to = sys.argv[1] + '/' if len(sys.argv) > 1 else OUT
    for name, layers in ICONS.items():
        save(f'{to}compass_{name}.png', draw(layers))
        meta = f'{to}compass_{name}.png.meta'
        if to == OUT and not os.path.exists(meta): # the same import settings as the others
            lines = open(OUT + 'icon_go_in.png.meta').read().split('\n')
            lines[1] = 'guid: ' + uuid.uuid4().hex
            open(meta, 'w', newline='\n').write('\n'.join(lines))
