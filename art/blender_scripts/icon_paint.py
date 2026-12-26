"""The paint tab's icon, a roller. White on transparent, 256 x 256, like the ones in icons5.py, but with nothing to install.
Run: python icon_paint.py <file.png>"""
import math, struct, sys, zlib

S, LW, FINE = 256, 22, 4  # the last one's how many samples across a pixel, to smooth the edges


def box(x, y, left, top, w, h, r):
    """How far outside a rounded box a spot is. Less than nothing is inside."""
    dx, dy = abs(x - left - w / 2) - w / 2 + r, abs(y - top - h / 2) - h / 2 + r
    return math.hypot(max(dx, 0), max(dy, 0)) + min(max(dx, dy), 0) - r


def line(x, y, points):
    """How far outside a thick line with round ends a spot is."""
    best = 1e9
    for (ax, ay), (bx, by) in zip(points, points[1:]):
        t = max(0, min(1, ((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2)))
        best = min(best, math.hypot(x - ax - t * (bx - ax), y - ay - t * (by - ay)))
    return best - LW / 2


def roller(x, y):
    return min(box(x, y, 28, 32, 164, 70, 12), line(x, y, [(192, 67), (224, 67), (224, 132), (110, 132), (110, 160)]), box(x, y, 90, 156, 40, 74, 10)) <= 0


rows = bytearray()
for y in range(S):
    rows.append(0)
    for x in range(S):
        hit = sum(roller(x + (i + 0.5) / FINE, y + (j + 0.5) / FINE) for i in range(FINE) for j in range(FINE))
        rows += bytes((255, 255, 255, round(255 * hit / FINE ** 2)))


def chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))


with open(sys.argv[1], "wb") as out:
    out.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", S, S, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(bytes(rows), 9)) + chunk(b"IEND", b""))
