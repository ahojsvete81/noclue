"""Generates the NoCLUE "levels" banner: an animated SVG inspired by the idea of dreams within dreams.

Pipelines within pipelines: the camera dives from the process pipeline (level 1) into a
deterministic step (level 2: its sub-pipeline of tools) and further into one tool (level 3),
then a "kick" brings it back to the surface. Pure SVG + CSS, so it animates inside a GitHub README.

  python make_banner.py                 -> noclue-levels.svg (next to this script)
  python make_banner.py --at 6.0 out.svg -> frozen snapshot at t = 6 s (for previews)
"""
import math
import os
import random
import sys

W, H = 1200, 400
NW, NH = 156, 52                 # node size: same 3:1 aspect as the frame, so a node can hold a whole level
K = W / NW                       # zoom factor between levels
GAP = 30
X0 = (W - (6 * NW + 5 * GAP)) / 2
ROW_Y = 236
T = 15.0                         # loop length in seconds
R = 48                           # frame corner radius

FONT = "'Segoe UI', 'Helvetica Neue', Helvetica, Arial, sans-serif"
MONO = "'Cascadia Code', Consolas, 'SFMono-Regular', Menlo, monospace"
INK, MUTED, DIM = "#dfe7ec", "#8a9daa", "#4d606d"
ORANGE = "#e8913a"
KIND = {
    "user": ("#e39b4c", "USER"),
    "agent": ("#6fa8dc", "AGENT"),
    "det": ("#8fbf9f", "DETERMINISTIC"),
    "tool": ("#8fbf9f", "TOOL"),
    "check": ("#d4b86a", "CHECK"),
    "op": ("#9fb3c2", "OP"),
}

LEVELS = [
    dict(tag="LEVEL 1 · PROCESS PIPELINE", time="TIME: DAYS · PEOPLE IN THE LOOP",
         big="NoCLUE", tagline="Plant an idea. NoCLUE grows it into a pipeline.",
         nodes=[("user", "Upload attendance"), ("det", "Compute overtime"), ("agent", "Flag anomalies"),
                ("user", "Manager decides"), ("det", "Apply & pay out"), ("agent", "Write summary")],
         portal=1, foot="2 USER · 2 AGENT · 2 DETERMINISTIC  →  REPORT / PROJECTION",
         bg=("#111b23", "#0a1016"), seed=3),
    dict(tag="LEVEL 2 · DETERMINISTIC SUB-PIPELINE", time="TIME: SECONDS · DESIGNED ONCE BY THE AI ARCHITECT",
         big="DEEPER", tagline="Inside every deterministic step: another pipeline.",
         nodes=[("tool", "load_csv"), ("tool", "normalize"), ("tool", "join_contracts"),
                ("tool", "overtime_calc"), ("check", "expect"), ("check", "gate")],
         portal=3, foot="TOOLS · EXPECTATIONS · GATES  —  FROZEN AT DESIGN TIME",
         bg=("#0f1c22", "#091317"), seed=11),
    dict(tag="LEVEL 3 · TOOL LOGIC", time="TIME: MILLISECONDS · SAME INPUT, SAME OUTPUT",
         big="BEDROCK", tagline="Down here nothing is guessed. Every number has a lineage.",
         nodes=[("op", "group by employee"), ("op", "sum hours"), ("op", "− contract hours"),
                ("op", "max(0, x)"), ("op", "round to ¼ h"), ("op", "frame + lineage")],
         portal=None, foot="NO LLM BELOW THIS LINE",
         bg=("#0e1820", "#081014"), seed=29),
]

# timeline (seconds)
HOLD1, Z1, HOLD2, Z2, HOLD3, KICK, BACK = 0.0, 2.2, 4.8, 7.4, 10.0, 12.4, 13.3


def nx(i):
    return X0 + i * (NW + GAP)


def esc(s):
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


def sstep(u):
    return u * u * (3 - 2 * u)


# ------------------------------------------------------------------ camera keyframes
def fixed_point(p):
    """Fixed point of x -> p + x / K (the map that puts a level inside a node at p)."""
    return (p[0] * K / (K - 1), p[1] * K / (K - 1))


P1 = (nx(LEVELS[0]["portal"]), ROW_Y)
P2 = (nx(LEVELS[1]["portal"]), ROW_Y)
F1, F2 = fixed_point(P1), fixed_point(P2)


def zoom_track(f, start, end):
    """Scale about f: 1 until start, K by end (exponential), back to 1 during the kick."""
    pts = [(0.0, 1.0), (start, 1.0)]
    n = 14
    for j in range(1, n + 1):
        u = j / n
        pts.append((start + (end - start) * u, K ** sstep(u)))
    pts.append((KICK, K))
    for j in range(1, n + 1):
        u = j / n
        pts.append((KICK + (BACK - KICK) * u, K ** (1 - sstep(u) ** 0.8)))
    pts.append((T, 1.0))
    frames = []
    for t, s in pts:
        frames.append(f"{t / T * 100:.3f}% {{ transform: translate({f[0]:.3f}px, {f[1]:.3f}px) scale({s:.5f}) "
                      f"translate({-f[0]:.3f}px, {-f[1]:.3f}px); }}")
    return "\n".join(frames)


def steps_track(name, prop, segments):
    """Hard-switch keyframes: segments = [(t_from, value), ...] covering 0..T."""
    out = []
    for i, (t, v) in enumerate(segments):
        if i:
            out.append(f"{max(t - 0.05, 0) / T * 100:.3f}% {{ {prop}: {segments[i - 1][1]}; }}")
        out.append(f"{t / T * 100:.3f}% {{ {prop}: {v}; }}")
    out.append(f"100% {{ {prop}: {segments[-1][1]}; }}")
    return f"@keyframes {name} {{\n" + "\n".join(out) + "\n}"


# ------------------------------------------------------------------ drawing
def skyline(seed, color):
    """A folded city: buildings along the floor and the same city hanging upside down from the ceiling."""
    rnd = random.Random(seed)
    parts = []
    x = 0
    while x < W:
        w = rnd.randint(18, 46)
        h = rnd.randint(14, 64)
        parts.append(f'<rect x="{x}" y="{H - h}" width="{w - 3}" height="{h}"/>')
        # windows
        for wy in range(H - h + 8, H - 6, 10):
            if rnd.random() < 0.35:
                parts.append(f'<rect x="{x + 5}" y="{wy}" width="3" height="3" class="win"/>')
        x += w
    floor = "".join(parts)
    return (f'<g fill="{color}">{floor}</g>'
            f'<g fill="{color}" transform="translate(0 {H}) scale(1 -1)" opacity="0.55">{floor}</g>')


def node(kind, label, x, y, portal=False):
    col, tag = KIND[kind]
    if portal:
        return ""  # drawn separately: the node *is* a window into the next level
    return (f'<g>'
            f'<rect x="{x}" y="{y}" width="{NW}" height="{NH}" rx="6" fill="#0d151c" stroke="{col}" stroke-width="1.5"/>'
            f'<rect x="{x}" y="{y}" width="4" height="{NH}" rx="2" fill="{col}"/>'
            f'<text x="{x + 14}" y="{y + 18}" font-size="9" letter-spacing="1.6" fill="{col}" font-family="{MONO}">{tag}</text>'
            f'<text x="{x + 14}" y="{y + 38}" font-size="14" font-weight="600" fill="{INK}">{esc(label)}</text>'
            f'</g>')


def level_svg(idx):
    L = LEVELS[idx]
    g = []
    g.append(f'<g clip-path="url(#clip)">')
    g.append(f'<rect width="{W}" height="{H}" rx="{R}" fill="url(#bg{idx})"/>')
    g.append(f'<rect width="{W}" height="{H}" fill="url(#grid)"/>')
    g.append(skyline(L["seed"], "#131f28"))
    # header
    g.append(f'<text x="64" y="52" font-size="12" letter-spacing="3" fill="{MUTED}" font-family="{MONO}">{esc(L["tag"])}</text>')
    g.append(f'<text x="{W - 64}" y="52" font-size="12" letter-spacing="2" fill="{DIM}" text-anchor="end" '
             f'font-family="{MONO}">{esc(L["time"])}</text>')
    big = L["big"].upper()
    if big == "NOCLUE":  # brand: NO + CLUE
        big = f'NO<tspan fill="{ORANGE}">CLUE</tspan>'
    else:
        big = esc(big)
    g.append(f'<text x="{W / 2 + 11}" y="132" font-size="64" font-weight="300" letter-spacing="22" fill="{INK}" '
             f'text-anchor="middle">{big}</text>')
    g.append(f'<text x="{W / 2}" y="174" font-size="17" fill="{MUTED}" text-anchor="middle">{esc(L["tagline"])}</text>')
    # connectors
    cy = ROW_Y + NH / 2
    for i in range(5):
        x1, x2 = nx(i) + NW + 3, nx(i + 1) - 7
        g.append(f'<line x1="{x1}" y1="{cy}" x2="{x2}" y2="{cy}" stroke="#4a5d6a" stroke-width="1.5" '
                 f'class="flow" marker-end="url(#arrow)"/>')
    # nodes
    for i, (kind, label) in enumerate(L["nodes"]):
        g.append(node(kind, label, nx(i), ROW_Y, portal=(i == L["portal"])))
    # footer
    g.append(f'<text x="{W / 2}" y="{ROW_Y + NH + 62}" font-size="11" letter-spacing="3" fill="{DIM}" '
             f'text-anchor="middle" font-family="{MONO}">{esc(L["foot"])}</text>')
    # portal: a window into the next level
    if L["portal"] is not None:
        px = nx(L["portal"])
        kind, label = L["nodes"][L["portal"]]
        col, tag = KIND[kind]
        g.append(f'<text x="{px}" y="{ROW_Y - 9}" font-size="9" letter-spacing="1.6" fill="{col}" '
                 f'font-family="{MONO}">{tag} · {esc(label.upper())}</text>')
        g.append(f'<g transform="translate({px} {ROW_Y}) scale({1 / K:.6f})">{level_svg(idx + 1)}</g>')
        g.append(f'<rect x="{px}" y="{ROW_Y}" width="{NW}" height="{NH}" rx="6" fill="none" stroke="{ORANGE}" '
                 f'stroke-width="1.5" vector-effect="non-scaling-stroke"/>')
        g.append(f'<rect x="{px - 3}" y="{ROW_Y - 3}" width="{NW + 6}" height="{NH + 6}" rx="8" fill="none" '
                 f'stroke="{ORANGE}" stroke-width="4" vector-effect="non-scaling-stroke" class="pulse"/>')
    g.append('</g>')
    return "\n".join(g)


def totem(x, y):
    """A small spinning top (reality check)."""
    return f'''<g transform="translate({x} {y}) scale(1.25)">
  <ellipse cx="0" cy="25" rx="16" ry="3.5" fill="#000" opacity="0.35"/>
  <g>
    <animateTransform attributeName="transform" type="rotate" values="-4 0 24; 4 0 24; -4 0 24" dur="2.6s"
      calcMode="spline" keySplines="0.45 0 0.55 1; 0.45 0 0.55 1" repeatCount="indefinite"/>
    <path d="M0 24 L-12 6 Q-13 0 -8 -3 L8 -3 Q13 0 12 6 Z" fill="#8797a2"/>
    <g><animateTransform attributeName="transform" type="scale" values="1 1; -1 1; 1 1" dur="0.45s"
      repeatCount="indefinite"/><path d="M0 24 L-12 6 Q-13 0 -8 -3 L-2 -3 L-4 6 Z" fill="#d3dce2"/></g>
    <rect x="-2" y="-12" width="4" height="10" rx="1.5" fill="#7d8c97"/>
    <ellipse cx="0" cy="-3" rx="8" ry="2.2" fill="#b7c3cb"/>
  </g>
  <text x="0" y="44" font-size="8" letter-spacing="1.5" fill="{DIM}" text-anchor="middle" font-family="{MONO}">TOTEM</text>
</g>'''


def build(at=None):
    css = f"""
    text {{ font-family: {FONT}; }}
    .cam1, .cam2, .shake {{ transform-box: view-box; transform-origin: 0 0; }}
    .cam1 {{ animation: cam1 {T}s linear infinite; }}
    .cam2 {{ animation: cam2 {T}s linear infinite; }}
    @keyframes cam1 {{ {zoom_track(F1, Z1, HOLD2)} }}
    @keyframes cam2 {{ {zoom_track(F2, Z2, HOLD3)} }}
    .flow {{ stroke-dasharray: 4 4; animation: flow 0.9s linear infinite; }}
    @keyframes flow {{ to {{ stroke-dashoffset: -16; }} }}
    .pulse {{ animation: pulse 1.6s ease-in-out infinite alternate; }}
    @keyframes pulse {{ from {{ opacity: 0.05; }} to {{ opacity: 0.55; }} }}
    .shake {{ animation: shake {T}s linear infinite; }}
    @keyframes shake {{
      0%, {KICK / T * 100 - 0.1:.3f}% {{ transform: translate(0, 0); }}
      {(KICK + 0.06) / T * 100:.3f}% {{ transform: translate(-7px, 4px); }}
      {(KICK + 0.12) / T * 100:.3f}% {{ transform: translate(6px, -5px); }}
      {(KICK + 0.18) / T * 100:.3f}% {{ transform: translate(-4px, -2px); }}
      {(KICK + 0.26) / T * 100:.3f}% {{ transform: translate(3px, 3px); }}
      {(KICK + 0.34) / T * 100:.3f}%, 100% {{ transform: translate(0, 0); }}
    }}
    .flash {{ animation: flash {T}s linear infinite; }}
    @keyframes flash {{
      0%, {KICK / T * 100 - 0.1:.3f}% {{ opacity: 0; }}
      {(KICK + 0.08) / T * 100:.3f}% {{ opacity: 0.22; }}
      {(KICK + 0.7) / T * 100:.3f}%, 100% {{ opacity: 0; }}
    }}
    .kick {{ animation: kick {T}s linear infinite; }}
    @keyframes kick {{
      0%, {(KICK - 0.15) / T * 100:.3f}% {{ opacity: 0; }}
      {KICK / T * 100:.3f}% {{ opacity: 1; }}
      {(BACK + 0.2) / T * 100:.3f}% {{ opacity: 1; }}
      {(BACK + 0.6) / T * 100:.3f}%, 100% {{ opacity: 0; }}
    }}
    {steps_track("d2", "opacity", [(0, 0.15), (HOLD2 - 0.6, 1), (BACK - 0.4, 0.15)])}
    {steps_track("d3", "opacity", [(0, 0.15), (HOLD3 - 0.6, 1), (BACK - 0.6, 0.15)])}
    .d2 {{ animation: d2 {T}s linear infinite; }}
    .d3 {{ animation: d3 {T}s linear infinite; }}
    """
    if at is not None:
        css += f"\n * {{ animation-delay: -{at}s !important; animation-play-state: paused !important; }}"

    bgs = "".join(
        f'<linearGradient id="bg{i}" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="{L["bg"][0]}"/>'
        f'<stop offset="1" stop-color="{L["bg"][1]}"/></linearGradient>' for i, L in enumerate(LEVELS))

    hud = f'''
  <g font-family="{MONO}">
    <text x="64" y="{H - 34}" font-size="9" letter-spacing="2" fill="{MUTED}">DEPTH</text>
    <rect x="112" y="{H - 43}" width="22" height="10" rx="2" fill="{ORANGE}"/>
    <rect x="138" y="{H - 43}" width="22" height="10" rx="2" fill="{ORANGE}" class="d2"/>
    <rect x="164" y="{H - 43}" width="22" height="10" rx="2" fill="{ORANGE}" class="d3"/>
  </g>
  {totem(W - 86, H - 82)}
  <rect width="{W}" height="{H}" fill="#fff4e6" class="flash" pointer-events="none"/>
  <g class="kick" font-family="{MONO}" text-anchor="middle">
    <rect x="{W / 2 - 250}" y="{H / 2 - 62}" width="500" height="140" rx="14" fill="#081014" opacity="0.88"/>
    <text x="{W / 2}" y="{H / 2 + 26}" font-size="84" font-weight="700" letter-spacing="30" fill="{ORANGE}">KICK</text>
    <text x="{W / 2}" y="{H / 2 + 58}" font-size="12" letter-spacing="4" fill="{INK}">RESULTS RIDE BACK UP TO THE SURFACE</text>
  </g>'''

    return f'''<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}" viewBox="0 0 {W} {H}" role="img" aria-labelledby="t d">
<title id="t">NoCLUE: pipelines within pipelines</title>
<desc id="d">An animated dive through three levels: the process pipeline, the deterministic sub-pipeline inside one of its steps, and the tool logic inside one of its tools. A kick brings the results back to the surface.</desc>
<defs>
  <style>{css}</style>
  <clipPath id="clip"><rect width="{W}" height="{H}" rx="{R}"/></clipPath>
  {bgs}
  <pattern id="grid" width="40" height="40" patternUnits="userSpaceOnUse">
    <path d="M40 0H0V40" fill="none" stroke="#1a2731" stroke-width="1"/>
  </pattern>
  <marker id="arrow" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="6" markerHeight="6" orient="auto">
    <path d="M0 0L10 5L0 10z" fill="#4a5d6a"/>
  </marker>
</defs>
<g clip-path="url(#clip)">
  <rect width="{W}" height="{H}" fill="#081014"/>
  <g class="shake"><g class="cam2"><g class="cam1">
{level_svg(0)}
  </g></g></g>
  {hud}
</g>
<rect x="0.75" y="0.75" width="{W - 1.5}" height="{H - 1.5}" rx="{R}" fill="none" stroke="#24333e" stroke-width="1.5"/>
</svg>
'''


if __name__ == "__main__":
    args = sys.argv[1:]
    at = None
    if "--at" in args:
        i = args.index("--at")
        at = float(args[i + 1])
        del args[i:i + 2]
    out = args[0] if args else os.path.join(os.path.dirname(os.path.abspath(__file__)), "noclue-levels.svg")
    with open(out, "w", encoding="utf-8") as fh:
        fh.write(build(at))
    print(out, os.path.getsize(out), "bytes")
