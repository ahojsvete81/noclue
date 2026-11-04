"""NoCLUE hackathon mascot - "Clue-bot", a little detective robot that has no clue (yet).

Builds the whole scene procedurally in Blender.

  blender -b -P noclue_mascot.py -- render <out_dir> [frame ...]   # Cycles PNG frames (transparent bg)
  blender -b -P noclue_mascot.py -- export <file.glb>               # model for the three.js page

The animation is a pure function of the frame number (pose(f)), so the loop is seamless.
docs/mascot/mascot.js mirrors pose() for the interactive version.
"""
import bpy, bmesh, math, os, sys

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
MODE = argv[0] if argv else "render"
OUT = os.path.abspath(argv[1] if len(argv) > 1 else "frames")
ONLY = [int(a) for a in argv[2:]]
EXPORT = MODE == "export"
T = 120          # loop length: 5 s @ 24 fps
RES = 540
FONT = "C:/Windows/Fonts/ariblk.ttf"
VER = f"{bpy.app.version[0]}.{bpy.app.version[1]}"
HDRI = os.path.join(os.path.dirname(bpy.app.binary_path), VER, "datafiles", "studiolights", "world", "studio.exr")

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.frame_start, scene.frame_end = 0, T - 1
scene.render.fps = 24
TAU = 2 * math.pi


# ------------------------------------------------------------------ helpers
def hexcol(h):
    h = h.lstrip("#")
    srgb = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return (*[c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in srgb], 1.0)


def mat(name, color, rough=0.4, emit=0.0, coat=0.0, metal=0.0, glass=False):
    m = bpy.data.materials.new(name)
    b = m.node_tree.nodes.get("Principled BSDF")
    c = hexcol(color)
    b.inputs["Base Color"].default_value = c
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    b.inputs["Coat Weight"].default_value = coat
    if emit:
        b.inputs["Emission Color"].default_value = c
        b.inputs["Emission Strength"].default_value = emit
    if glass:
        b.inputs["Transmission Weight"].default_value = 1.0
        b.inputs["IOR"].default_value = 1.25
    return m


def tartan(name):
    """Procedural deerstalker tartan (render only; three.js swaps in a canvas texture)."""
    m = mat(name, "#C8A46E", rough=0.85)
    nt = m.node_tree
    N, L = nt.nodes, nt.links
    bsdf = N["Principled BSDF"]
    tc = N.new("ShaderNodeTexCoord")

    def stripes(axis, scale, thr, phase=0.0):
        w = N.new("ShaderNodeTexWave")
        w.wave_type, w.bands_direction, w.wave_profile = "BANDS", axis, "SIN"
        w.inputs["Scale"].default_value = scale
        w.inputs["Distortion"].default_value = 0
        w.inputs["Phase Offset"].default_value = phase
        L.new(tc.outputs["Object"], w.inputs["Vector"])
        g = N.new("ShaderNodeMath")
        g.operation = "GREATER_THAN"
        L.new(w.outputs["Fac"], g.inputs[0])
        g.inputs[1].default_value = thr
        return g

    def math_node(op, a, b):
        n = N.new("ShaderNodeMath")
        n.operation = op
        L.new(a.outputs[0], n.inputs[0])
        L.new(b.outputs[0], n.inputs[1])
        return n

    def mix(fac, a, b):
        n = N.new("ShaderNodeMix")
        n.data_type = "RGBA"
        L.new(fac.outputs[0], n.inputs[0])
        ins = [i for i in n.inputs if i.type == "RGBA"]
        for sock, val in ((ins[0], a), (ins[1], b)):
            if isinstance(val, tuple):
                sock.default_value = val
            else:
                L.new(val.outputs[2], sock)
        return n

    wide = math_node("ADD", stripes("X", 1.6, 0.55), stripes("Z", 1.6, 0.55))
    half = N.new("ShaderNodeMath")
    half.operation = "MULTIPLY"
    L.new(wide.outputs[0], half.inputs[0])
    half.inputs[1].default_value = 0.5
    base = mix(half, hexcol("#D9BC8C"), hexcol("#7A5230"))
    thin = math_node("MAXIMUM", stripes("X", 1.6, 0.96, math.pi), stripes("Z", 1.6, 0.96, math.pi))
    final = mix(thin, base, hexcol("#B3262E"))
    L.new(final.outputs[2], bsdf.inputs["Base Color"])
    return m


def smooth_all(o):
    if o.type == "MESH":
        for p in o.data.polygons:
            p.use_smooth = True


def finish(o, name, material, parent):
    o.name = name
    if material:
        o.data.materials.append(material)
    if parent:
        o.parent = parent
    return o


def sphere(name, r, loc, scale=(1, 1, 1), material=None, parent=None, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, location=loc, segments=48, ring_count=24)
    o = bpy.context.object
    o.scale, o.rotation_euler = scale, rot
    smooth_all(o)
    return finish(o, name, material, parent)


def cyl(name, r, depth, loc, rot=(0, 0, 0), material=None, parent=None, bevel=True):
    bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=depth, location=loc, rotation=rot, vertices=48)
    o = bpy.context.object
    if bevel:
        b = o.modifiers.new("bevel", "BEVEL")
        b.width, b.segments, b.harden_normals = min(r, depth) * 0.3, 4, True
        o.data.polygons.foreach_set("use_smooth", [True] * len(o.data.polygons))
    return finish(o, name, material, parent)


def rbox(name, size, loc, radius, material=None, parent=None, rot=(0, 0, 0)):
    """Rounded box: scaled cube + round bevel."""
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.object
    o.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    b = o.modifiers.new("bevel", "BEVEL")
    b.width, b.segments, b.limit_method = radius, 8, "NONE"
    smooth_all(o)
    return finish(o, name, material, parent)


def torus(name, R, r, loc, rot=(0, 0, 0), scale=(1, 1, 1), material=None, parent=None, keep=None):
    """keep='top' -> arc '∩', keep='bottom' -> arc '∪' (facing the camera)."""
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r, major_segments=64, minor_segments=16)
    o = bpy.context.object
    if keep:
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bad = [v for v in bm.verts if (v.co.y < -0.005 if keep == "top" else v.co.y > 0.005)]
        bmesh.ops.delete(bm, geom=bad, context="VERTS")
        bm.to_mesh(o.data)
        bm.free()
        rot = (math.pi / 2, 0, 0)
    o.location, o.rotation_euler, o.scale = loc, rot, scale
    smooth_all(o)
    return finish(o, name, material, parent)


def empty(name, loc=(0, 0, 0), parent=None):
    o = bpy.data.objects.new(name, None)
    scene.collection.objects.link(o)
    o.location, o.parent = loc, parent
    o.empty_display_size = 0.2
    return o


TEXTS = []


def text(name, body, size, loc, materials, extrude=0.05, parent=None, align_y="CENTER"):
    cu = bpy.data.curves.new(name, "FONT")
    cu.body = body
    if os.path.exists(FONT):
        cu.font = bpy.data.fonts.load(FONT, check_existing=True)
    cu.size, cu.align_x, cu.align_y = size, "CENTER", align_y
    cu.extrude, cu.bevel_depth, cu.bevel_resolution = extrude, min(0.02, extrude * 0.4), 3
    o = bpy.data.objects.new(name, cu)
    scene.collection.objects.link(o)
    o.location, o.rotation_euler, o.parent = loc, (math.pi / 2, 0, 0), parent
    for m in materials if isinstance(materials, list) else [materials]:
        cu.materials.append(m)
    TEXTS.append(o)
    return o


def look_at(obj, target):
    c = obj.constraints.new("TRACK_TO")
    c.target, c.track_axis, c.up_axis = target, "TRACK_NEGATIVE_Z", "UP_Y"


# ------------------------------------------------------------------ materials
M = dict(
    shell=mat("shell", "#F5F2EC", rough=0.22, coat=0.6),
    visor=mat("visor", "#0B0C18", rough=0.05, coat=1.0),
    eye=mat("eye", "#5CF6FF", emit=7),
    blush=mat("blush", "#FF6FB5", emit=4),
    accent=mat("accent", "#6A35FF", rough=0.3, coat=0.7),
    dark=mat("dark", "#24263A", rough=0.35, metal=0.4),
    glove=mat("glove", "#FFFFFF", rough=0.5, coat=0.3),
    hose=mat("hose", "#2E3150", rough=0.45),
    gold=mat("gold", "#E8B04A", rough=0.18, metal=1.0),
    wood=mat("wood", "#6B3F22", rough=0.4, coat=0.5),
    glass=mat("glass", "#FFFFFF", rough=0.0, glass=True),
    flame=mat("flame", "#7DF9FF", emit=10),
    red=mat("red", "#FF3B5C", emit=6),
    bulb=mat("bulb", "#FFE873", emit=12),
    yellow=mat("yellow", "#FFB300", rough=0.25, coat=1.0, emit=0.15),
    purple=mat("purple", "#6A35FF", rough=0.25, coat=1.0, emit=0.1),
    cyan_txt=mat("cyan_txt", "#00D9B8", rough=0.25, coat=1.0, emit=0.2),
    pink_txt=mat("pink_txt", "#FF2E88", rough=0.25, coat=1.0, emit=0.2),
    screen_txt=mat("screen_txt", "#5CF6FF", emit=6),
    screen_q=mat("screen_q", "#FFC93C", emit=6),
    hatband=mat("hatband", "#4A2C17", rough=0.6),
    tartan=tartan("tartan"),
)

# ------------------------------------------------------------------ robot
rig = empty("rig", (0, 0.2, 0.95))

# torso + belly
sphere("torso", 1.0, (0, 0, 0.5), (0.62, 0.52, 0.55), M["shell"], rig)
torus("belt", 0.56, 0.05, (0, 0, 0.28), scale=(1, 0.86, 1), material=M["accent"], parent=rig)
rbox("chest", (0.52, 0.06, 0.36), (0, -0.5, 0.6), 0.08, M["visor"], rig)
chest_code = text("chestCode", "</>", 0.2, (0, -0.535, 0.6), M["screen_txt"], 0.004, rig)
chest_q = text("chestQ", "?", 0.27, (0, -0.535, 0.6), M["screen_q"], 0.004, rig)
chest_x = text("chestX", "!", 0.27, (0, -0.535, 0.6), M["screen_q"], 0.004, rig)
cyl("neck", 0.17, 0.3, (0, 0, 1.05), material=M["dark"], parent=rig)
for s in (-1, 1):
    sphere(f"shoulder{'LR'[s > 0]}", 0.11, (s * 0.6, 0, 0.62), material=M["accent"], parent=rig)

# hover thruster
cyl("thruster", 0.25, 0.16, (0, 0, -0.01), material=M["dark"], parent=rig)
torus("thrusterRing", 0.2, 0.035, (0, 0, -0.09), material=M["flame"], parent=rig)
flame = empty("flame", (0, 0, -0.1), parent=rig)
bpy.ops.mesh.primitive_cone_add(radius1=0.16, radius2=0.0, depth=0.42, location=(0, 0, -0.21),
                                rotation=(math.pi, 0, 0), vertices=32)
smooth_all(bpy.context.object)
finish(bpy.context.object, "flameCone", M["flame"], flame)

# head
head = empty("head", (0, 0, 1.0), rig)
rbox("headShell", (1.5, 1.2, 1.1), (0, 0, 0.6), 0.3, M["shell"], head)
rbox("visor", (1.24, 0.12, 0.8), (0, -0.56, 0.6), 0.18, M["visor"], head)
eyes, happy = [], []
for s, tag in ((-1, "L"), (1, "R")):
    e = empty(f"eye{tag}", (s * 0.28, -0.63, 0.68), head)
    sphere(f"eye{tag}Shape", 1.0, (0, 0, 0), (0.115, 0.03, 0.17), M["eye"], e)
    eyes.append(e)
    happy.append(torus(f"happy{tag}", 0.11, 0.035, (s * 0.28, -0.63, 0.62), material=M["eye"], parent=head, keep="top"))
    sphere(f"blush{tag}", 1.0, (s * 0.46, -0.63, 0.45), (0.09, 0.02, 0.05), M["blush"], head)
    cyl(f"ear{tag}", 0.24, 0.16, (s * 0.78, 0, 0.6), rot=(0, math.pi / 2, 0), material=M["accent"], parent=head)
    torus(f"earRing{tag}", 0.14, 0.03, (s * 0.865, 0, 0.6), rot=(0, math.pi / 2, 0), material=M["eye"], parent=head)
mouth = sphere("mouth", 1.0, (0, -0.63, 0.38), (0.12, 0.025, 0.03), M["eye"], head)
smile = torus("smile", 0.15, 0.035, (0, -0.63, 0.44), material=M["eye"], parent=head, keep="bottom")
cyl("antenna", 0.022, 0.5, (0.98, 0, 0.95), rot=(0, 0.35, 0), material=M["dark"], parent=head, bevel=False)
antenna_tip = sphere("antennaTip", 0.07, (1.07, 0, 1.2), material=M["red"], parent=head)

# deerstalker hat
hat = empty("hat", (0, 0, 1.12), head)
crown = sphere("crown", 0.66, (0, 0, -0.04), (1.08, 0.95, 0.78), M["tartan"], hat)
bm = bmesh.new()
bm.from_mesh(crown.data)
bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.02], context="VERTS")
bm.to_mesh(crown.data)
bm.free()
sphere("brimF", 1.0, (0, -0.62, 0.0), (0.5, 0.42, 0.045), M["tartan"], hat, rot=(0.35, 0, 0))
sphere("brimB", 1.0, (0, 0.62, 0.0), (0.5, 0.42, 0.045), M["tartan"], hat, rot=(-0.35, 0, 0))
torus("hatBand", 0.69, 0.035, (0, 0, 0.03), scale=(1.03, 0.9, 1), material=M["hatband"], parent=hat)
for s in (-1, 1):
    sphere(f"bow{'LR'[s > 0]}", 0.07, (s * 0.075, 0, 0.5), (1.3, 0.5, 0.7), M["hatband"], hat)
sphere("bowKnot", 0.04, (0, 0, 0.5), material=M["hatband"], parent=hat)

# hands (+ magnifying glass in the right one)
hand_r = empty("handR", (-0.42, -0.98, 0.97), rig)
hand_l = empty("handL", (0.85, -0.3, 0.42), rig)
for h in (hand_r, hand_l):
    sphere(h.name + "Glove", 0.15, (0, 0, 0), (1, 0.9, 1.05), M["glove"], h)
cyl("handle", 0.045, 0.42, (0, 0, 0.26), material=M["wood"], parent=hand_r)
torus("lensRim", 0.27, 0.04, (0, 0, 0.7), rot=(math.pi / 2, 0, 0), material=M["gold"], parent=hand_r)
sphere("lens", 0.255, (0, 0, 0.7), (1, 0.12, 1), M["glass"], hand_r)

# rubber-hose arms (render only; three.js builds its own tubes)
ARMS = {}
if not EXPORT:
    for tag, hand, sx in (("R", hand_r, -1), ("L", hand_l, 1)):
        cu = bpy.data.curves.new(f"arm{tag}", "CURVE")
        cu.dimensions, cu.bevel_depth, cu.bevel_resolution, cu.resolution_u = "3D", 0.065, 6, 24
        cu.use_fill_caps = True
        sp = cu.splines.new("BEZIER")
        sp.bezier_points.add(2)
        for p in sp.bezier_points:
            p.handle_left_type = p.handle_right_type = "AUTO"
        o = bpy.data.objects.new(f"arm{tag}", cu)
        scene.collection.objects.link(o)
        o.parent = rig
        cu.materials.append(M["hose"])
        ARMS[tag] = (sp, hand, sx)

# ------------------------------------------------------------------ "?" / idea bulb / sparkles / props
qmark = text("qmark", "?", 0.95, (0, 0, 0), M["yellow"], 0.12)
qmark.location = (0.15, 0.0, 3.9)

bulb = empty("bulb", (0.0, 0.0, 4.0))
sphere("bulbGlass", 0.3, (0, 0, 0.08), material=M["bulb"], parent=bulb)
cyl("bulbSocket", 0.14, 0.2, (0, 0, -0.24), material=M["gold"], parent=bulb)
rays = empty("rays", (0, 0, 0.05), bulb)
for i in range(10):
    a = i / 10 * TAU
    cyl(f"ray{i}", 0.035, 0.2, (0.6 * math.cos(a), 0, 0.6 * math.sin(a)), rot=(0, math.pi / 2 - a, 0),
        material=M["yellow"], parent=rays)

sparks = []
for i in range(9):
    bpy.ops.mesh.primitive_ico_sphere_add(radius=1, subdivisions=1, location=(0, 0, 0))
    sparks.append(finish(bpy.context.object, f"spark{i}", M["bulb"] if i % 2 else M["blush"], None))

code_l = text("propCode", "</>", 0.5, (-2.05, 0.5, 2.0), M["cyan_txt"], 0.08)
code_r = text("propBraces", "{ }", 0.6, (2.05, 0.5, 2.3), M["pink_txt"], 0.08)

# 3D logo standing on the floor
logo = text("logo", "NoCLUE", 0.82, (0, -1.5, 0.0), [M["purple"], M["yellow"]], 0.13, align_y="BOTTOM")
for i, ch in enumerate(logo.data.body):
    logo.data.body_format[i].material_index = 0 if i < 2 else 1


# ------------------------------------------------------------------ animation
def clamp(x, a=0.0, b=1.0):
    return max(a, min(b, x))


def seg(f, a, b):
    return clamp((f - a) / (b - a))


def sstep(t):
    return t * t * (3 - 2 * t)


def out_back(t, s=2.0):
    t -= 1
    return 1 + (s + 1) * t ** 3 + s * t ** 2


def in_back(t, s=2.0):
    return (s + 1) * t ** 3 - s * t ** 2


def bump(f, a, b):
    return math.sin(math.pi * seg(f, a, b)) if a <= f <= b else 0.0


def keys(f, kf):
    """Smooth-stepped interpolation through (frame, value|tuple) keys."""
    for (f0, v0), (f1, v1) in zip(kf, kf[1:]):
        if f0 <= f <= f1:
            t = sstep(seg(f, f0, f1))
            if isinstance(v0, tuple):
                return tuple(a + (b - a) * t for a, b in zip(v0, v1))
            return v0 + (v1 - v0) * t
    return kf[-1][1]


def pop(f, a_in, b_in, a_out, b_out):
    if f < a_in or f >= b_out:
        return 0.0
    if f < b_in:
        return out_back(seg(f, a_in, b_in))
    if f < a_out:
        return 1.0
    return 1 - in_back(seg(f, a_out, b_out))


LENS_L, LENS_R = (-0.42, -0.98, 0.97), (0.36, -0.98, 0.97)
REST_R, UP_R = (-0.88, -0.35, 0.45), (-0.98, -0.3, 0.95)
IDLE_L, SCRATCH_L, PUMP_L = (0.85, -0.3, 0.42), (0.74, -0.3, 2.12), (0.78, -0.2, 2.55)
EYE_X, EYE_Z = 0.28, 1.68  # eye centres in rig space
S = 0.001


def pose(f):
    """Everything the loop needs, as plain numbers (mirrored in mascot.js)."""
    p = {}
    c = keys(f, [(0, 0), (44, 0), (50, 1), (62, 1), (66, 0), (120, 0)])          # confused
    h = keys(f, [(0, 0), (63, 0), (67, 1), (96, 1), (104, 0), (120, 0)])         # happy
    p["c"], p["h"] = c, h

    hr = keys(f, [(0, LENS_L), (11, LENS_R), (22, LENS_L), (33, LENS_R), (46, REST_R), (66, REST_R),
                  (72, UP_R), (90, UP_R), (102, REST_R), (114, LENS_L), (120, LENS_L)])
    hl = keys(f, [(0, IDLE_L), (46, IDLE_L), (52, SCRATCH_L), (62, SCRATCH_L), (70, PUMP_L),
                  (90, PUMP_L), (102, IDLE_L), (120, IDLE_L)])
    scratch = 0.07 * math.sin(TAU * f / 5) * bump(f, 50, 64)
    pump = 0.12 * math.sin(TAU * f / 10) * bump(f, 70, 92)
    p["handR"] = hr
    p["handL"] = (hl[0] + scratch * 0.5, hl[1], hl[2] + scratch + pump)

    search = 1 - clamp(seg(f, 40, 48)) + clamp(seg(f, 104, 116))
    search = clamp(search)
    lens_x, lens_z = hr[0], hr[2] + 0.7

    hop = 0.6 * bump(f, 66, 82)
    squash = 0.1 * bump(f, 59, 66) - 0.07 * bump(f, 66, 74) + 0.06 * bump(f, 82, 88)
    p["rigZ"] = 0.95 + 0.07 * math.sin(TAU * f / 40) + hop
    p["rigScale"] = (1 + squash * 0.6, 1 + squash * 0.6, 1 - squash)
    p["rigSpin"] = TAU * sstep(seg(f, 66, 86))
    p["rigTilt"] = 0.05 * math.sin(TAU * f / 60) * (1 - h)

    p["headTurn"] = 0.4 * lens_x * search
    p["headTilt"] = -0.2 * c + 0.06 * h * math.sin(TAU * f / 12)
    p["headNod"] = 0.06 * c

    blink = max(bump(f, 24, 29), bump(f, 106, 111))
    look_x = 0.06 * (lens_x / 0.4) * search
    look_z = 0.05 * c
    p["eyes"] = []
    for side in (-1, 1):
        d2 = (lens_x - side * EYE_X) ** 2 + (lens_z - EYE_Z) ** 2
        mag = 1 + 0.5 * math.exp(-d2 / 0.02) * search
        if side < 0:
            sx, sz, rot = 1.0, 1 - 0.6 * c, 0.35 * c
        else:
            sx, sz, rot = 1 + 0.15 * c, 1 + 0.25 * c, -0.1 * c
        vis = 1 - h
        p["eyes"].append(dict(x=side * EYE_X + look_x, z=0.68 + look_z,
                              sx=max(mag * sx * vis, S), sz=max(mag * sz * vis * (1 - 0.92 * blink), S),
                              rot=rot))
    p["happy"] = max(h, S)
    p["mouth"] = dict(s=max(1 - h, S), rot=0.4 * c + 0.08 * math.sin(TAU * f / 8) * c, x=0.05 * c)
    p["smile"] = max(h, S)
    p["blush"] = max(h, S)
    p["chest"] = (max((1 - c) * (1 - h), S), max(c * (1 - h), S), max(h, S))
    p["antenna"] = 1.0 if (f // 10) % 2 == 0 else 0.15

    p["q"] = max(pop(f, 48, 56, 60, 65), S)
    p["qZ"] = 3.55 + 0.1 * math.sin(TAU * f / 24) + (p["rigZ"] - 0.95)
    p["qWobble"] = (0.25 * math.sin(TAU * f / 30), 0.5 * math.sin(TAU * f / 40))
    p["bulb"] = max(pop(f, 62, 70, 94, 100), S)
    p["bulbZ"] = 3.72 + 0.06 * math.sin(TAU * f / 12) + (p["rigZ"] - 0.95) * 0.7
    p["rays"] = (1 + 0.25 * math.sin(TAU * f / 8), TAU * f / 60)
    p["flame"] = 1 + 0.18 * math.sin(TAU * f / 3) + 0.1 * math.sin(TAU * f / 5) + 0.8 * bump(f, 64, 80)

    t = seg(f, 66, 90)
    p["sparks"] = []
    for i in range(9):
        a = i / 9 * TAU + 0.3
        r = 0.4 + 1.25 * sstep(t)
        k = bump(f, 66, 90) * (0.07 + 0.03 * (i % 3))
        p["sparks"].append(((r * math.cos(a), r * math.sin(a) * 0.8), max(k, S)))
    p["propL"] = (2.0 + 0.12 * math.sin(TAU * f / 60), 0.35 * math.sin(TAU * f / 120))
    p["propR"] = (2.3 + 0.12 * math.sin(TAU * f / 60 + 2), -0.35 * math.sin(TAU * f / 120))
    return p


def apply_pose(f):
    p = pose(f)
    rig.location.z = p["rigZ"]
    rig.scale = p["rigScale"]
    rig.rotation_euler = (0, p["rigTilt"], p["rigSpin"])
    hand_r.location, hand_l.location = p["handR"], p["handL"]
    head.rotation_euler = (p["headNod"], p["headTilt"], p["headTurn"])
    for e, d in zip(eyes, p["eyes"]):
        e.location.x, e.location.z = d["x"], d["z"]
        e.scale = (d["sx"], 1, d["sz"])
        e.rotation_euler = (0, d["rot"], 0)
    for o in happy:
        o.scale = (p["happy"],) * 3
    mouth.scale = (0.12 * p["mouth"]["s"], 0.025, 0.03 * p["mouth"]["s"])
    mouth.rotation_euler = (0, p["mouth"]["rot"], 0)
    mouth.location.x = p["mouth"]["x"]
    smile.scale = (p["smile"],) * 3
    for o in (bpy.data.objects["blushL"], bpy.data.objects["blushR"]):
        o.scale = (0.09 * p["blush"], 0.02, 0.05 * p["blush"])
    for o, s in zip((chest_code, chest_q, chest_x), p["chest"]):
        o.scale = (s,) * 3
    M["red"].node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 6 * p["antenna"]

    qmark.scale = (p["q"],) * 3
    qmark.location.z = p["qZ"]
    qmark.rotation_euler = (math.pi / 2, p["qWobble"][0], p["qWobble"][1])
    bulb.scale = (p["bulb"],) * 3
    bulb.location.z = p["bulbZ"]
    rays.scale = (p["rays"][0],) * 3
    rays.rotation_euler = (0, p["rays"][1], 0)
    flame.scale = (1, 1, p["flame"])
    for o, ((x, z), k) in zip(sparks, p["sparks"]):
        o.location = (x, -0.2, p["bulbZ"] + z)
        o.scale = (k,) * 3
    code_l.location.z, code_l.rotation_euler.z = p["propL"]
    code_r.location.z, code_r.rotation_euler.z = p["propR"]

    for tag, (sp, hand, sx) in ARMS.items():
        sh = (sx * 0.6, 0.0, 0.62)
        hd = tuple(hand.location)
        mid = tuple((a + b) / 2 for a, b in zip(sh, hd))
        elbow = (mid[0] + sx * 0.18, mid[1] + 0.05, mid[2] - 0.12)
        for bp, co in zip(sp.bezier_points, (sh, elbow, hd)):
            bp.co = co
            bp.handle_left_type = bp.handle_right_type = "AUTO"


# ------------------------------------------------------------------ export (three.js)
if EXPORT:
    apply_pose(0)
    bpy.ops.object.select_all(action="DESELECT")
    for o in TEXTS:
        o.select_set(True)
    bpy.context.view_layer.objects.active = TEXTS[0]
    bpy.ops.object.convert(target="MESH")
    bpy.ops.object.select_all(action="SELECT")
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", use_selection=True, export_apply=True,
                              export_yup=True, export_lights=False, export_cameras=False)
    print("[noclue] exported", OUT)
    sys.exit(0)

# ------------------------------------------------------------------ render setup
bpy.ops.mesh.primitive_plane_add(size=30, location=(0, 0, 0))
bpy.context.object.is_shadow_catcher = True

world = bpy.data.worlds.new("world")
scene.world = world
wn = world.node_tree.nodes
env = wn.new("ShaderNodeTexEnvironment")
if os.path.exists(HDRI):
    env.image = bpy.data.images.load(HDRI)
    world.node_tree.links.new(env.outputs["Color"], wn["Background"].inputs["Color"])
wn["Background"].inputs["Strength"].default_value = 0.5
try:  # HDRI only for reflections -> the shadow catcher shows just the lights' shadows
    world.cycles_visibility.diffuse = False
except AttributeError:
    print("[noclue] world visibility API missing")

target = empty("target", (0, 0, 2.05))
for name, loc, power, col, size in [
    ("key", (-1.5, -2.5, 9.0), 1400, (1.0, 0.95, 0.88), 3.0),
    ("fill", (4, -6, 1.8), 300, (0.75, 0.85, 1.0), 6),
    ("rimPink", (4.5, 4.5, 4.5), 900, (1.0, 0.45, 0.8), 3),
    ("rimCyan", (-4.5, 4, 3.5), 700, (0.4, 0.9, 1.0), 3),
]:
    Ld = bpy.data.lights.new(name, "AREA")
    Ld.energy, Ld.color, Ld.size = power, col, size
    if name != "key":  # only the key light drops a shadow on the (transparent) floor
        for attr in ("use_shadow",):
            setattr(Ld, attr, False)
        try:
            Ld.cycles.cast_shadow = False
        except AttributeError:
            pass
    o = bpy.data.objects.new(name, Ld)
    scene.collection.objects.link(o)
    o.location = loc
    look_at(o, target)

cam_data = bpy.data.cameras.new("cam")
cam_data.lens = 58
cam = bpy.data.objects.new("cam", cam_data)
scene.collection.objects.link(cam)
cam.location = (0, -10.5, 3.2)
look_at(cam, target)
scene.camera = cam

scene.render.engine = "CYCLES"
prefs = bpy.context.preferences.addons["cycles"].preferences
try:
    prefs.compute_device_type = "ONEAPI"
    prefs.get_devices()
    for d in prefs.devices:
        d.use = d.type != "CPU"
    scene.cycles.device = "GPU"
except Exception as e:
    print("[noclue] GPU unavailable, using CPU:", e)
scene.cycles.samples = 128
scene.cycles.adaptive_threshold = 0.02
scene.cycles.use_denoising = True
scene.cycles.max_bounces = 8
scene.render.film_transparent = True
scene.cycles.film_transparent_glass = True
scene.render.resolution_x = scene.render.resolution_y = RES
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGBA"
scene.view_settings.view_transform = os.environ.get("NOCLUE_VIEW", "AgX")
try:
    scene.view_settings.look = "AgX - Punchy"
except TypeError:
    pass

os.makedirs(OUT, exist_ok=True)
for f in (ONLY or range(T)):
    scene.frame_set(f)
    apply_pose(f)
    bpy.context.view_layer.update()
    scene.render.filepath = os.path.join(OUT, f"f_{f:04d}.png")
    bpy.ops.render.render(write_still=True)
    print(f"[noclue] frame {f} done", flush=True)
