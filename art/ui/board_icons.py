"""The crew board's icons, white on clear at 256 x 256, like the rest in Resources/Menu. Run it from the repo's top folder."""
import math, os, struct, uuid, zlib

OUT = 'Game/Assets/WhileYouWereOut/Resources/Menu/'
box = lambda x0, y0, x1, y1, r=8: lambda x, y: math.hypot(max(x0 + r - x, 0, x - x1 + r), max(y0 + r - y, 0, y - y1 + r)) - r
dot = lambda cx, cy, r: lambda x, y: math.hypot(x - cx, y - cy) - r

def line(x0, y0, x1, y1, r):
    dx, dy = x1 - x0, y1 - y0
    def far(x, y):
        t = max(0, min(1, ((x - x0) * dx + (y - y0) * dy) / (dx * dx + dy * dy)))
        return math.hypot(x - x0 - t * dx, y - y0 - t * dy) - r
    return far

any_of = lambda *s: lambda x, y: min(f(x, y) for f in s)
both = lambda a, b: lambda x, y: max(a(x, y), b(x, y))
less = lambda a, b: lambda x, y: max(a(x, y), -b(x, y))

ICONS = {
    # somebody, and a plus
    'invite': any_of(dot(98, 80, 44), both(dot(98, 226, 82), box(0, 138, 256, 224, 4)), box(204 - 11, 74, 204 + 11, 150, 4), box(166, 112 - 11, 242, 112 + 11, 4)),
    # a card with a pin in it
    'post': any_of(less(box(44, 58, 212, 232, 10), any_of(box(64, 78, 192, 212, 4), dot(128, 62, 42))), dot(128, 60, 30), box(90, 134, 166, 150, 3), box(90, 170, 146, 186, 3)),
    'no': any_of(line(66, 66, 190, 190, 19), line(190, 66, 66, 190, 19)),
}

def save(name, far):
    rows = b''.join(b'\0' + b''.join(b'\xff\xff\xff' + bytes([round(255 * max(0, min(1, 0.5 - far(x + 0.5, y + 0.5))))]) for x in range(256)) for y in range(256))
    part = lambda kind, data: struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
    open(OUT + f'icon_{name}.png', 'wb').write(b'\x89PNG\r\n\x1a\n' + part(b'IHDR', struct.pack('>IIBBBBB', 256, 256, 8, 6, 0, 0, 0)) + part(b'IDAT', zlib.compress(rows, 9)) + part(b'IEND', b''))
    meta = OUT + f'icon_{name}.png.meta'
    if not os.path.exists(meta): # the same import settings as the others
        lines = open(OUT + 'icon_go_in.png.meta').read().split('\n')
        lines[1] = 'guid: ' + uuid.uuid4().hex
        open(meta, 'w', newline='\n').write('\n'.join(lines))

for name, far in ICONS.items(): save(name, far)
