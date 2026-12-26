"""
Turns one of Andy's building plans into a file of rules, so the server and the game have the same walls. Run it again when a plan or
a model changes:

    python art/plans/make_plan.py city_hall

What's written down in the plan is used as it is. What isn't (how big the furniture is, and the columns and stairs that are part of the
building) is measured from the models. (docs/plan-map.md, step 4)
"""
import json, math, os, struct, sys, zlib
from collections import defaultdict

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
MODELS = os.path.join(ROOT, "Game", "Assets", "Models")
RULES = os.path.join(ROOT, "Game", "Assets", "WhileYouWereOut", "Rules")


# Just enough of a binary FBX reader to say where every corner of a model is once it's in Unity.

def nodes(b):
    big = struct.unpack_from("<I", b, 23)[0] >= 7500
    head = "<QQQB" if big else "<IIIB"
    size = struct.calcsize(head)

    def props(o, n):
        out = []
        for _ in range(n):
            t = chr(b[o]); o += 1
            if t in "YCIFDL":
                f = "<" + {"Y": "h", "C": "B", "I": "i", "F": "f", "D": "d", "L": "q"}[t]
                out.append(struct.unpack_from(f, b, o)[0]); o += struct.calcsize(f)
            elif t in "fdlib":
                n2, packed, c = struct.unpack_from("<III", b, o); o += 12
                raw = b[o:o + c]; o += c
                out.append(struct.unpack("<%d%s" % (n2, {"l": "q"}.get(t, t)), zlib.decompress(raw) if packed else raw))
            else:
                n2 = struct.unpack_from("<I", b, o)[0]; o += 4
                out.append(b[o:o + n2]); o += n2
        return out

    def read(o, end):
        out = []
        while o < end:
            e, n, pl, nl = struct.unpack_from(head, b, o)
            if e == 0: break
            p = o + size + nl
            out.append((b[o + size:p].decode(), props(p, n), read(p + pl, e)))
            o = e
        return out

    return read(27, len(b))


def mul(a, b): return [[sum(a[i][k] * b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]


def place(t, r, s):
    (cx, sx), (cy, sy), (cz, sz) = [(math.cos(math.radians(a)), math.sin(math.radians(a))) for a in r]
    x = [[1, 0, 0, 0], [0, cx, -sx, 0], [0, sx, cx, 0], [0, 0, 0, 1]]
    y = [[cy, 0, sy, 0], [0, 1, 0, 0], [-sy, 0, cy, 0], [0, 0, 0, 1]]
    z = [[cz, -sz, 0, 0], [sz, cz, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1]]
    m = mul(z, mul(y, x))
    return [[m[i][j] * s[j] if j < 3 else t[i] for j in range(4)] for i in range(3)] + [[0, 0, 0, 1]]


def parts(model):
    """Every part of a model: its name, the one it's part of, its corners in Unity's meters, and its faces."""
    with open(os.path.join(MODELS, model + ".fbx"), "rb") as f: top = {n: c for n, _, c in nodes(f.read())}
    unit = next(q[1][4] for n, _, c in top["GlobalSettings"] if n == "Properties70" for q in c if q[1][0] == b"UnitScaleFactor") / 100
    models, shapes, up, has = {}, {}, {}, {}
    for n, p, c in top["Objects"]:
        if n == "Model":
            at = {b"Lcl Translation": [0, 0, 0], b"Lcl Rotation": [0, 0, 0], b"Lcl Scaling": [1, 1, 1]}
            for m, _, cc in c:
                if m == "Properties70":
                    for q in cc:
                        if q[1][0] in at: at[q[1][0]] = q[1][4:7]
            models[p[0]] = (p[1].split(b"\0")[0].decode(), place(*at.values()))
        elif n == "Geometry":
            got = {m: q[0] for m, q, _ in c if m in ("Vertices", "PolygonVertexIndex")}
            if "Vertices" in got: shapes[p[0]] = (got["Vertices"], got["PolygonVertexIndex"])
    for _, p, _ in top["Connections"]:
        if p[1] in models and p[2] in models: up[p[1]] = p[2]
        if p[1] in shapes and p[2] in models: has[p[2]] = p[1]

    def world(i): return mul(world(up[i]), models[i][1]) if i in up else models[i][1]

    for i, (name, _) in models.items():
        points, faces, w = [], (), world(i)
        if i in has:
            v, faces = shapes[has[i]]
            for k in range(0, len(v), 3):
                q = [sum(w[r][j] * (v[k + j] if j < 3 else 1) for j in range(4)) * unit for r in range(3)]
                points.append((-q[0], q[1], q[2]))
        yield name, models[up[i]][0] if i in up else None, points, faces


def pieces(points, faces):
    """The separate lumps a mesh is made of."""
    known, up = {}, []
    ids = [known.setdefault(tuple(round(a, 3) for a in q), len(known)) for q in points]
    up = list(range(len(known)))

    def top(a):
        while up[a] != a: a = up[a] = up[up[a]]
        return a

    face = []
    for k in faces:
        face.append(ids[k if k >= 0 else ~k])
        if k < 0:
            for q in face[1:]: up[top(q)] = top(face[0])
            face = []
    lumps = defaultdict(list)
    for q, i in zip(points, ids): lumps[top(i)].append(q)
    return lumps.values()


def box(points): return [f(p[a] for p in points) for f in (min, max) for a in range(3)]


# What nobody bumps into: doors, which open, and whatever's on a wall or over your head.
PASSED = ("door", "vent_grate", "chandelier", "now_serving", "elevator", "jail_gate", "jail_cell_front", "tunnel", "bedsheet", "poster", "speaker", "sign_", "chart")
SHUT = ("hole", "secret", "vault", "roller", "breach", "truck", "hatch", "cut")
# Ways into the back of the jail that nobody has a key to.
LOCKED = ()
# These open and shut: two for the laundry truck, and two for somebody's crew.
OPENS = ("loading dock", "truck gate", "the weak bit of wall", "cut fence panel")


# Where something's better off than in Andy's plan. Those lockers were right under the window you climb in by.
MOVED = {("evidence_lockers", 27.6): (26.55, -32.2, 90), ("evidence_lockers", 28.9): (26.55, -30.9, 90), ("evidence_lockers", 30.2): (26.55, -29.6, 90), ("evidence_lockers", 31.5): (26.55, -28.3, 90)}


# The stairs up to cells nobody's in, in the model's own meters. They're part of the floor up there, so they aren't measured. It's only as far
# up as you'd hit your head, and low enough to see through. The game puts a gate across the bottom. (Issue 126)
STAIRS = {"jail_cellblock": [(4.69, 3.7, 5.89, 7.13, 1.5), (-5.89, 3.7, -4.69, 7.13, 1.5)]}


def find(model):
    """Some of them are in another folder here."""
    if os.path.exists(os.path.join(MODELS, model + ".fbx")): return model
    name = model.split("/")[-1]
    return next(f for f in os.listdir(MODELS) if os.path.exists(os.path.join(MODELS, f, name + ".fbx"))) + "/" + name


def footprint(model, x, z, yaw, up):
    name = model.split("/")[-1]
    model = find(model)
    if up > 0.5 or any(p in name for p in PASSED): return
    whole = box([p for _, _, points, _ in parts(model) for p in points])
    lumps = [whole]
    # There's nothing in the middle of this one.
    if name == "metal_detector": lumps = [[whole[0], 0, whole[2], whole[0] + 0.14, 2.4, whole[5]], [whole[3] - 0.14, 0, whole[2], whole[3], 2.4, whole[5]]]
    s, c = math.sin(math.radians(yaw)), math.cos(math.radians(yaw))
    for b in lumps:
        corners = [(x + a * c + d * s, z - a * s + d * c) for a in (b[0], b[3]) for d in (b[2], b[5])]
        yield (min(a for a, _ in corners), min(d for _, d in corners), max(a for a, _ in corners), max(d for _, d in corners), b[4])


def wall_box(w):
    half, east = w["thick"] / 2, w["z0"] == w["z1"]
    x0, x1, z0, z1 = *sorted((w["x0"], w["x1"])), *sorted((w["z0"], w["z1"]))
    return (x0, z0 - half, x1, z1 + half) if east else (x0 - half, z0, x1 + half, z1)


def built_in(plan):
    """Columns, stairs, and shelves that are part of the building."""
    walls, found = [wall_box(w) for w in plan["walls"]], []
    for s in plan["sections"]:
        folder = next(f for f in os.listdir(MODELS) if os.path.exists(os.path.join(MODELS, f, s["model"] + ".fbx")))
        for _, up, points, faces in parts(folder + "/" + s["model"]):
            if up: continue
            for lump in pieces(points, faces):
                b = box(lump)
                r = (s["x"] - b[3], s["z"] - b[5], s["x"] - b[0], s["z"] - b[2], b[4])
                if b[1] > 1 or b[4] < 0.45 or any(r[0] >= w[0] - 0.3 and r[1] >= w[1] - 0.3 and r[2] <= w[2] + 0.3 and r[3] <= w[3] + 0.3 for w in walls): continue
                found.append(r)
    kept = []
    for r in sorted(found, key=lambda r: (-(r[2] - r[0]) * (r[3] - r[1]), r)):
        same = next((i for i, k in enumerate(kept) if r[0] >= k[0] - 0.15 and r[1] >= k[1] - 0.15 and r[2] <= k[2] + 0.15 and r[3] <= k[3] + 0.15), None)
        if same is None: kept.append(r)
        else: kept[same] = (*kept[same][:4], max(kept[same][4], r[4])) # a column on its foot
    for s in plan["sections"]:
        for x0, z0, x1, z1, tall in STAIRS.get(s["model"], ()): kept.append((s["x"] - x1, s["z"] - z1, s["x"] - x0, s["z"] - z0, tall))
    return kept


def f(v):
    text = ("%.2f" % v).rstrip("0").rstrip(".")
    return "0" if text == "-0" else text + ("f" if "." in text else "")


def main(name):
    with open(os.path.join(ROOT, "art", "plans", name + "_plan.json"), encoding="utf-8") as file: plan = json.load(file)
    for p in plan["furniture"]:
        to = MOVED.get((p["model"].split("/")[-1], p["x"]))
        if to: p["x"], p["z"], p["yaw"] = to
    title = "".join(w.capitalize() for w in name.split("_")) + "Plan"
    out = ["using System.Collections.Generic;", "", "namespace WhileYouWereOut.Rules", "{",
           "    /// <summary>Andy's plan, in meters from the middle of the lot. Made by art/plans/make_plan.py from art/plans/%s_plan.json, so change it there.</summary>" % name,
           "    public static class %s" % title, "    {"]

    def table(what, kind, rows):
        out.append("        public static readonly %s[] %s =" % (kind, what))
        out.append("        {")
        out.extend("            " + r + "," for r in rows)
        out.append("        };")
        out.append("")

    table("Sections", "(string model, float x, float z)", ['("%s", %s, %s)' % (s["model"], f(s["x"]), f(s["z"])) for s in plan["sections"]])
    table("Rooms", "(string name, float x0, float z0, float x1, float z1)", ['("%s", %s)' % (r["name"], ", ".join(f(r[k]) for k in ("x0", "z0", "x1", "z1"))) for r in plan["rooms"]])
    # Bars and fences: walls that anybody can see through. They're counted on from the walls.
    bars = [{**b, "thick": 0.2, "height": b.get("height", 3)} for b in plan.get("bars", []) + plan.get("fences", [])]
    table("Walls", "(float x0, float z0, float x1, float z1, float thick, float tall)", ["(%s)" % ", ".join(f(w[k]) for k in ("x0", "z0", "x1", "z1", "thick", "height")) for w in plan["walls"]])
    if bars: table("Bars", "(float x0, float z0, float x1, float z1, float thick, float tall)", ["(%s)" % ", ".join(f(w[k]) for k in ("x0", "z0", "x1", "z1", "thick", "height")) for w in bars])
    # A window's a hole nobody fits through, so it's as good as a wall.
    table("Openings", "(int wall, float at, float wide, float tall, bool shut, string name)",
          ['(%d, %s, %s, %s, %s, "%s")' % (i, f(o["at"]), f(o["wide"]), f(o.get("to", 2.4)), "true" if o["name"] not in OPENS and o["kind"] in SHUT or o["name"] in LOCKED else "false", o["name"])
           for i, w in enumerate(plan["walls"] + bars) for o in w["openings"] if o["kind"] != "window"])
    table("Furniture", "(string model, float x, float z, float yaw, float up)", ['("%s", %s)' % (p["model"].split("/")[-1], ", ".join(f(p[k]) for k in ("x", "z", "yaw", "up"))) for p in plan["furniture"]])
    table("Lamps", "(float x, float up, float z)", ["(%s, %s, %s)" % (f(x), f(y), f(z)) for lamps in plan["lights"].values() for x, z, y in lamps])
    solid = built_in(plan) + [b for p in plan["furniture"] for b in footprint(p["model"], p["x"], p["z"], p["yaw"], p["up"])]
    table("Solids", "(float x0, float z0, float x1, float z1, float tall)", ["(%s)" % ", ".join(f(v) for v in b) for b in solid])
    out[-1:] = ["    }", "}", ""]
    with open(os.path.join(RULES, title + ".cs"), "w", encoding="utf-8", newline="\n") as file: file.write("\n".join(out).replace("using System.Collections.Generic;\n\n", ""))
    print(title, len(solid), "solid things")


main(sys.argv[1])
