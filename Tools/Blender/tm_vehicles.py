"""
Vehicles for traffic_models.py: the cars, the small truck and the two-wheelers with their riders.

A car body is a loft of cross-sections (bottom centre → sill → door → shoulder → glass → roof centre, mirrored),
subdivided, its wheel arches cut out with a boolean and its windows set in with a rubber seal; lamps, grille and plates
lie on the finished surface (tm_core.decal). The brake lights and the blinkers are separate parts (BrakeLights,
BlinkLeft, BlinkRight) that TrafficVehicle switches on and off.
"""
from tm_core import *
import tm_core
from tm_people import *

S = (-1, 1)

# ═════════════════════════ wheels ═════════════════════════

def disc(bm, centre, r, tag, facing, seg):
    """a flat round face across the x axis, facing +x (facing 1) or -x (-1)"""
    res = bmesh.ops.create_circle(bm, cap_ends=True, segments=seg, radius=r,
                                  matrix=Matrix.Translation(V(centre)) @ rot_y(90 * facing))
    fs = new_faces(bm, res['verts'])
    set_tag(fs, tag)
    for f in fs:
        f.normal_update()
        if f.normal.x * facing < 0: f.normal_flip()

def tyre(bm, r, w, rim_r, seg, tag=None, simple=False):
    h = w / 2
    if simple:
        prof = [(rim_r, -h * .8), (r * .97, -h), (r, -h * .5), (r, h * .5), (r * .97, h), (rim_r, h * .8)]
        faces, _ = revolve_x(bm, prof, tag if tag is not None else A(TIRE), seg)
        rm = (r + rim_r) / 2
        orient_faces(faces, lambda c: c - V(0, c.y, c.z).normalized() * rm)
        return
    prof = [(rim_r, -h * .8), (lerp(rim_r, r, .45), -h * 1.02), (lerp(rim_r, r, .85), -h * .98), (r * .985, -h * .8),
            (r, -h * .45), (r, h * .45), (r * .985, h * .8), (lerp(rim_r, r, .85), h * .98),
            (lerp(rim_r, r, .45), h * 1.02), (rim_r, h * .8)]
    faces, _ = revolve_x(bm, prof, tag if tag is not None else A(TIRE), seg)
    rm = (r + rim_r) / 2
    orient_faces(faces, lambda c: c - V(0, c.y, c.z).normalized() * rm)

def alloy_wheel(r, w, side, fine, spokes=5, rim_frac=.66, cell=ALLOY, twin=True):
    """tyre and a spoked alloy rim; side: which way the outer face looks (+1 = +x)"""
    bm = bmesh.new()
    seg = 32 if fine else 12
    rim_r = r * rim_frac; h = w / 2; s = side
    tyre(bm, r, w, rim_r, seg, simple=not fine)
    # barrel (seen between the spokes) and the lip
    if fine:
        faces, _ = revolve_x(bm, [(rim_r * .97, -h * .8), (rim_r * .97, h * .8)], A(DARK), seg)
        orient_faces(faces, lambda c: -V(0, c.y, c.z))
        faces, _ = revolve_x(bm, [(rim_r * 1.0, s * h * .78), (rim_r * 1.0, s * h * .9), (rim_r * .9, s * h * .92), (rim_r * .87, s * h * .8)], A(cell), seg)
        orient_faces(faces, lambda c: V(s * .6, 0, 0) + V(0, c.y, c.z).normalized())
        disc(bm, V(s * h * .15, 0, 0), rim_r * .97, A(DARK), s, seg)
    disc(bm, V(-s * h * .78, 0, 0), rim_r * .97, A(DARK), -s, seg)
    xo = s * h * .58
    if fine:
        n = spokes * (2 if twin else 1)
        for i in range(n):
            a = 2 * math.pi * (i // (2 if twin else 1)) / spokes + (((i % 2) - .5) * .22 if twin else 0)
            d = V(0, math.cos(a), math.sin(a))
            p0 = V(xo + s * .012, 0, 0) + d * rim_r * .22
            p1 = V(xo - s * .004, 0, 0) + d * rim_r * .9
            tube(bm, [p0, p1], [.012, .008], A(cell), 4, caps=True, ry=[rim_r * (.07 if twin else .11), rim_r * (.05 if twin else .085)],
                 twist_ref=V(1, 0, 0))
        hub = [(rim_r * .26, xo - s * .01), (rim_r * .25, xo + s * .012), (rim_r * .16, xo + s * .022), (0.001, xo + s * .026)]
        faces, _ = revolve_x(bm, hub, A(cell), 12)
        orient_faces(faces, lambda c: V(s, 0, 0) + V(0, c.y, c.z) * 4)
        disc(bm, V(xo + s * .027, 0, 0), rim_r * .09, A(CHROME), s, 8)
    else:
        disc(bm, V(xo, 0, 0), rim_r * .88, A(cell), s, seg)
    return bm

def spoked_wheel(r, w, fine):
    """a bicycle wheel: thin tyre, alloy rim, wire spokes, hub"""
    bm = bmesh.new()
    seg = 28 if fine else 12
    tyre(bm, r, w, r - .028, seg, simple=True)
    faces, _ = revolve_x(bm, [(r - .05, -w * .3), (r - .028, -w * .42), (r - .028, w * .42), (r - .05, w * .3)], A(ALLOY), seg, closed_loop=True)
    orient_faces(faces, lambda c: c - V(0, c.y, c.z).normalized() * (r - .039))
    if fine:
        tube(bm, [V(-.04, 0, 0), V(.04, 0, 0)], .016, A(ALLOY), 8)
        for i in range(28):
            a = 2 * math.pi * i / 28
            sd = 1 if i % 2 == 0 else -1
            d = V(0, math.cos(a), math.sin(a))
            d2 = V(0, math.cos(a + .35 * sd), math.sin(a + .35 * sd))
            tube(bm, [V(sd * .03, 0, 0) + d2 * .022, d * (r - .05)], .0018, A(ALLOY), 3, caps=False)
    return bm

def cast_wheel(r, w, side, fine, spokes=6):
    """a small two-wheeler wheel: fat tyre, dark cast rim"""
    return alloy_wheel(r, w, side, fine, spokes, .62, FRAME, twin=False)

def put_wheels(wheels, make):
    """wheels: [(name, centre, side)]; make(side, fine) → bmesh. Exports Wheel_i and Wheel_i_Far."""
    for name, c, side in wheels:
        for fine in (True, False):
            bm = make(side, fine)
            bm.transform(Matrix.Translation(V(c)))
            finish(name + ('' if fine else '_Far'), bm, c, sharp=50)
            bm.free()

# ═════════════════════════ car bodies ═════════════════════════

def car_ring(sec):
    """a section's points, bottom centre → +x side → roof centre → -x side (11 + 9)"""
    z, hw, yb, ym, belt, gh = sec
    pts = [(0, yb), (hw * .80, yb), (hw * .965, yb + .055), (hw, ym), (hw * .985, lerp(ym, belt, .55)), (hw * .955, belt)]
    if gh[0] == 'C':   # no cabin here: the hood / boot lid
        h = gh[1]
        pts += [(hw * .87, h - .004), (hw * .70, h + .008), (hw * .60, h + .012), (hw * .30, h + .02), (0, h + .022)]
    else:
        _, g0, g1, roof = gh
        pts += [(g0, belt + .02), (g1, roof - .05), (g1 - .05, roof - .016), (g1 * .5, roof - .002), (0, roof)]
    ring = [V(x, y, z) for x, y in pts] + [V(-x, y, z) for x, y in reversed(pts[1:-1])]
    return ring

def seg_j(k): return k if k < 10 else 19 - k

def span_tag(kind, j, lower=None):
    """tag of a body face in a span of this kind at half-ring segment j"""
    if j == 0: return A(DARK)
    if lower and j in lower: return A(DARK)
    if j < 6: return P
    if kind in ('hood', 'trunk'): return P
    if kind == 'ws': return {6: A(GLASS), 7: P, 8: A(GLASS), 9: A(GLASS)}[j]
    if kind == 'roof': return A(GLASS) if j == 6 else P
    if kind == 'bpillar': return A(DARK) if j == 6 else P
    if kind == 'cpillar': return P
    if kind == 'rear': return {6: P, 7: P, 8: A(GLASS), 9: A(GLASS)}[j]
    if kind == 'rearq': return {6: A(GLASS), 7: P, 8: A(GLASS), 9: A(GLASS)}[j]
    return P

def car_shell(spec, levels):
    """the body: loft, caps of horizontal bands, creases, subdivision, wheel arches, inset glass"""
    secs, spans = spec['sections'], spec['spans']
    rings = [car_ring(s) for s in secs]
    bm = bmesh.new()
    faces, vs = loft(bm, rings, lambda i, k: span_tag(spans[i], seg_j(k), spec.get('lower')) if i >= 0 and i < len(spans) else P,
                     cap0=False, cap1=False)
    caps = []
    for ring in (vs[0], vs[-1]):
        m = lambda j: 20 - j
        caps.append(bm.faces.new((ring[0], ring[1], ring[m(1)])))
        for j in range(1, 9):
            caps.append(bm.faces.new((ring[j], ring[j + 1], ring[m(j + 1)], ring[m(j)])))
        caps.append(bm.faces.new((ring[9], ring[10], ring[11])))
    for f in caps: f.material_index = P
    # the bottom band of the front and rear faces is dark (bumper's lower lip)
    for f in caps[:2] + caps[10:12]: f.material_index = A(DARK)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    creases = {}
    def crease_long(k, w):
        for i in range(len(vs) - 1):
            e = bm.edges.get((vs[i][k], vs[i + 1][k]))
            if e: creases[e] = max(creases.get(e, 0), w)
    for k in (5, 15): crease_long(k, spec.get('shoulder_crease', .45))
    for ring, w in ((vs[0], spec.get('nose_crease', .3)), (vs[-1], spec.get('tail_crease', .3))):
        for k in range(20):
            e = bm.edges.get((ring[k], ring[(k + 1) % 20]))
            if e: creases[e] = w
    body = subdivide(bm, levels, creases); bm.free()
    # wheel arches
    cut = bmesh.new()
    for z in spec['axles']:
        res = bmesh.ops.create_cone(cut, cap_ends=True, segments=32 if levels > 1 else 16, radius1=spec['arch_r'], radius2=spec['arch_r'],
                                    depth=3.0, matrix=Matrix.Translation(V(0, spec['axle_y'], z)) @ rot_y(90))
        set_tag(new_faces(cut, res['verts']), A(DARK))
    out = boolean(body, cut); body.free(); cut.free()
    # glass set in with a dark seal round it
    glass = [f for f in out.faces if f.material_index == A(GLASS)]
    res = bmesh.ops.inset_region(out, faces=glass, thickness=.016, depth=-.007, use_even_offset=True, use_boundary=True)
    set_tag(res['faces'], A(DARK))
    return out

def mirror_unit(bm, base, s, paint_tag, fine):
    """a door mirror on a short arm from base (on the door), on side s"""
    b = V(base)
    tube(bm, [b - V(s * .01, 0, 0), b + V(s * .06, .03, -.015)], [.02, .014], A(DARK), 6, ry=[.012, .01], twist_ref=V(0, 1, 0))
    c = b + V(s * .115, .05, -.03)
    ellipsoid(bm, c, (.075, .046, .04), paint_tag, rot_y(-s * 8), 12 if fine else 8, 8 if fine else 5)
    ellipsoid(bm, c + V(0, 0, -.032), (.064, .037, .01), A(CHROME), rot_y(-s * 8), 10 if fine else 6, 5)

def car_details(bm, surf, d, fine, lights):
    """lamps, grille, plates, mirrors, handles and door gaps. d: the car's numbers. lights: dict of bmeshes for
    BrakeLights / BlinkLeft / BlinkRight"""
    zf, zr = d['L'] / 2, -d['L'] / 2
    nu, nv = (10, 4) if fine else (5, 2)
    def decal(*a, **k):      # far away: no frames round the patches
        if not fine: k.pop('ring', None)
        return tm_core.decal(*a, **k)
    for s in S:
        # head lamp: a lens over a dark unit, narrowing inwards, a chrome frame
        hl = V(s * d['head_x'], d['head_y'], zf)
        decal(bm, surf, hl, (d['head_a'], d['head_b']), A(LENS), .006, .02, .55, nu, nv, project=V(0, -.05, -1), slant=0,
              ring=(.012, A(CHROME)))
        decal(bm, surf, hl - V(s * .02, 0, 0), (d['head_a'] * .66, d['head_b'] * .62), A(DARK), .0085, .02, .7, 6 if fine else 3, 3,
              project=V(0, -.05, -1))
        decal(bm, surf, hl - V(s * d['head_a'] * .25, 0, 0), (d['head_b'] * .48, d['head_b'] * .48), A(LENS), .011, .02, 1.0, 4, 4,
              project=V(0, -.05, -1), ring=(.006, A(CHROME)) if fine else None)
        # tail lamp round the rear corner, the brake light over it, the blinker inside it
        tl = V(s * d['tail_x'], d['tail_y'], zr)
        decal(bm, surf, tl, (d['tail_a'], d['tail_b']), A(TAIL), .006, .02, .5, nu, nv, project=V(0, -.05, 1), ring=(.01, A(DARK)))
        decal(lights['BrakeLights'], surf, tl + V(s * d['tail_a'] * .3, 0, 0), (d['tail_a'] * .6, d['tail_b'] * .8), GR, .0095, .004, .6,
              6, 2, project=V(0, -.05, 1))
        blink = lights['BlinkLeft' if s < 0 else 'BlinkRight']
        decal(bm, surf, tl - V(s * d['tail_a'] * .55, 0, 0), (d['tail_a'] * .3, d['tail_b'] * .6), A(AMBER), .0075, .02, .6, 4, 2,
              project=V(0, -.05, 1))
        decal(blink, surf, tl - V(s * d['tail_a'] * .55, 0, 0), (d['tail_a'] * .3, d['tail_b'] * .6), GA, .0105, .004, .6, 4, 2,
              project=V(0, -.05, 1))
        # front blinker at the lamp's outer end, a side repeater on the fender
        fb = V(s * (d['head_x'] + d['head_a'] * .8), d['head_y'] - d['head_b'] * .3, zf)
        decal(bm, surf, fb, (.045, .03), A(AMBER), .0075, .02, .7, 4, 2, project=V(-s * .4, 0, -1))
        decal(blink, surf, fb, (.045, .03), GA, .0105, .004, .7, 4, 2, project=V(-s * .4, 0, -1))
        if fine:
            sr = V(s * 1.2, d['belt'] - .12, d['repeater_z'])
            decal(bm, surf, sr, (.03, .012), A(AMBER), .004, .01, .8, 4, 2, project=V(-s, 0, 0), up=V(0, 1, 0))
            decal(blink, surf, sr, (.03, .012), GA, .006, .003, .8, 4, 2, project=V(-s, 0, 0), up=V(0, 1, 0))
        # mirrors
        mb = surf.cast(V(s * 1.3, d['belt'] + .04, d['mirror_z']), V(-s, 0, 0))[0]
        if mb is not None: mirror_unit(bm, mb, s, P, fine)
        # Recessed fog lights and lower bumper cooling ducts.
        duct = V(s*(d['W']*.353),d['intake_y']+.015,zf)
        decal(bm,surf,duct,(.108,.059),A(TRIM),.009,.016,.33,5,3,project=V(-s*.26,0,-1))
        if fine:
            decal(bm,surf,duct,(.05,.017),A(LENS),.015,.015,.56,5,2,project=V(-s*.26,0,-1))
            strip(bm,surf,[(s*x,y,z) for x,y,z in [(.503,d['head_y']+.102,zf-.21),(.528,d['head_y']+.176,1.76),(.59,d['cowl_y'],d['cowl_z'])]],.008,A(TRIM))
        # door handles and the door gaps
        if fine:
            for z in d['handles']:
                loc, n = surf.cast(V(s * 1.3, d['belt'] - .09, z), V(-s, 0, 0))
                if loc is not None:
                    rbox(bm, loc + n.normalized() * .008, (.012, .014, .065), .006, A(CHROME), None, 1)
            for z0, z1 in d['door_lines']:
                pts = [V(s * 1.3, lerp(d['sill'], d['belt'] - .005, t), lerp(z0, z1, t)) for t in (0, .25, .5, .75, 1)]
                strip(bm, surf, pts, .006, A(DARK))
    # grille, lower intake, number plates, lower rear diffuser
    decal(bm, surf, V(0, d['grille_y'], zf), (d['grille_a'], d['grille_b']), A(DARK), .005, .02, .55, nu, nv, project=V(0, 0, -1),
          ring=(.012, A(CHROME) if d.get('chrome_grille') else A(TRIM)))
    decal(bm, surf, V(0, d['intake_y'], zf), (d['intake_a'], .065), A(DARK), .004, .02, .7, nu, nv, project=V(0, 0, -1))
    decal(bm, surf, V(0, d['plate_fy'], zf), (.25, .065), A(PLATE), .007, .02, .15, 6, 2, project=V(0, 0, -1), ring=(.012, A(DARK)))
    decal(bm, surf, V(0, d['plate_ry'], zr), (.25, .065), A(PLATE), .007, .02, .15, 6, 2, project=V(0, 0, 1), ring=(.012, A(DARK)))
    decal(bm, surf, V(0, d['diffuser_y'], zr), (d['W'] / 2 - .25, .05), A(DARK), .004, .02, .7, nu, 2, project=V(0, 0, 1))
    if fine:
        # exhaust, wipers
        tube(bm, [V(-.45, .27, zr + .25), V(-.45, .26, zr - .02)], .032, A(CHROME), 10)
        for s in S:
            p0 = surf.cast(V(s * .05, d['cowl_y'] + .4, d['cowl_z'] - .02), V(0, -1, 0))[0]
            p1 = surf.cast(V(s * .62, d['cowl_y'] + .4, d['cowl_z'] - .06), V(0, -1, 0))[0]
            if p0 is not None and p1 is not None:
                tube(bm, [p0 + V(0, .015, 0), p1 + V(0, .015, 0)], .008, A(DARK), 4, ry=.004, twist_ref=V(0, 1, 0))

CAR_SPECS = {}

def sedan_spec():
    F = lambda roof, g1=.665, g0=.815: ('F', g0, g1, roof)
    return {
        'sections': [
            (2.275, .79, .33, .52, .76, ('C', .785)),
            (2.23, .855, .30, .54, .80, ('C', .825)),
            (2.05, .885, .29, .56, .85, ('C', .87)),
            (1.40, .895, .29, .58, .91, ('C', .925)),
            (0.98, .895, .29, .58, .945, ('C', .955)),
            (0.30, .895, .30, .57, .955, F(1.425, .655)),
            (-0.27, .895, .30, .57, .96, F(1.44)),
            (-0.37, .895, .30, .57, .96, F(1.44)),
            (-1.00, .893, .31, .57, .965, F(1.425, .65)),
            (-1.72, .88, .32, .58, .975, ('C', .985)),
            (-2.08, .86, .35, .60, .96, ('C', .965)),
            (-2.275, .78, .42, .62, .87, ('C', .88)),
        ],
        'spans': ['hood', 'hood', 'hood', 'hood', 'ws', 'roof', 'bpillar', 'roof', 'rear', 'trunk', 'trunk'],
        'axles': [1.38, -1.38], 'axle_y': .31, 'arch_r': .37,
        'L': 4.55, 'W': 1.8, 'belt': .95, 'sill': .36, 'cowl_y': .955, 'cowl_z': .98,
        'head_x': .57, 'head_y': .72, 'head_a': .22, 'head_b': .058,
        'tail_x': .62, 'tail_y': .86, 'tail_a': .22, 'tail_b': .058,
        'grille_y': .655, 'grille_a': .28, 'grille_b': .05, 'chrome_grille': True,
        'intake_y': .43, 'intake_a': .46, 'plate_fy': .52, 'plate_ry': .68, 'diffuser_y': .42,
        'nose_crease': .6, 'tail_crease': .5,
        'mirror_z': .78, 'repeater_z': 1.62, 'handles': [.2, -.72],
        'door_lines': [(.98, .92), (-.30, -.30), (-1.08, -1.16)],
        'wheels': {'x': .775, 'y': .31, 'z': (1.38, -1.38), 'r': .31, 'w': .21},
    }

def suv_spec():
    F = lambda roof, g1=.76, g0=.855: ('F', g0, g1, roof)
    return {
        'sections': [
            (2.325, .80, .50, .62, .88, ('C', .90)),
            (2.25, .875, .44, .64, .95, ('C', .97)),
            (2.00, .915, .41, .66, 1.02, ('C', 1.035)),
            (1.45, .925, .40, .68, 1.065, ('C', 1.08)),
            (1.15, .925, .40, .68, 1.075, ('C', 1.09)),
            (0.42, .925, .40, .69, 1.08, F(1.68, .75)),
            (-0.12, .925, .40, .69, 1.085, F(1.70)),
            (-0.22, .925, .40, .69, 1.085, F(1.70)),
            (-1.22, .925, .40, .69, 1.09, F(1.70)),
            (-1.34, .925, .40, .69, 1.09, F(1.70)),
            (-2.06, .92, .42, .70, 1.09, F(1.68, .74, .85)),
            (-2.25, .90, .45, .70, 1.08, ('C', 1.10)),
            (-2.325, .83, .50, .68, 1.0, ('C', 1.02)),
        ],
        'spans': ['hood', 'hood', 'hood', 'hood', 'ws', 'roof', 'bpillar', 'roof', 'bpillar', 'roof', 'rear', 'trunk'],
        'lower': (1, 2),
        'axles': [1.45, -1.45], 'axle_y': .35, 'arch_r': .42,
        'L': 4.65, 'W': 1.86, 'belt': 1.08, 'sill': .45, 'cowl_y': 1.09, 'cowl_z': 1.15,
        'head_x': .6, 'head_y': .83, 'head_a': .2, 'head_b': .055,
        'tail_x': .76, 'tail_y': 1.0, 'tail_a': .14, 'tail_b': .11,
        'grille_y': .78, 'grille_a': .32, 'grille_b': .08,
        'intake_y': .56, 'intake_a': .45, 'plate_fy': .62, 'plate_ry': .78, 'diffuser_y': .56,
        'mirror_z': .98, 'repeater_z': 1.7, 'handles': [.3, -.75],
        'door_lines': [(1.15, 1.1), (-.17, -.17), (-1.28, -1.3)],
        'wheels': {'x': .795, 'y': .35, 'z': (1.45, -1.45), 'r': .35, 'w': .24},
        'shoulder_crease': .6,
    }

def build_car(kind):
    d = suv_spec() if kind == 'suv' else sedan_spec()
    for fine in (True, False):
        sfx = '' if fine else '_Far'
        body = car_shell(d, 2 if fine else 1)
        surf = Surface(body)
        lights = {n: bmesh.new() for n in ('BrakeLights', 'BlinkLeft', 'BlinkRight')}
        car_details(body, surf, d, fine, lights)
        def roof_at(z):
            loc, n = surf.cast(V(0, 3, z), V(0, -1, 0), 5)
            return loc.y
        roof = roof_at(-.4)
        if kind == 'taxi':
            rbox(body, (0, roof + .085, -.38), (.31, .07, .12), .045, A(TAXI), None, 2 if fine else 1)
            rbox(body, (0, roof + .01, -.38), (.24, .014, .1), .008, A(DARK), None, 1)
        elif kind == 'suv':
            for s in S:
                def on_roof(x, z, h):
                    loc, n = surf.cast(V(x, 3, z), V(0, -1, 0), 5)
                    return loc + V(0, h, 0)
                rail = [on_roof(s * .6, .3, .0), on_roof(s * .62, .12, .045), on_roof(s * .63, -1.55, .05), on_roof(s * .62, -1.78, .0)]
                tube(body, rail, .018, A(DARK), 6, sub=3, ry=.012, twist_ref=V(1, 0, 0))
            # dark arch trims
            for s in S:
                for z in d['axles']:
                    pts = [V(s * 1.2, d['axle_y'] + math.cos(math.radians(a)) * (d['arch_r'] + .03), z + math.sin(math.radians(a)) * (d['arch_r'] + .03))
                           for a in range(-85, 90, 17)]
                    strip(body, surf, pts, .06, A(DARK), .006, .01)
        if fine and kind != 'taxi':
            z = -1.0 if kind != 'suv' else -1.75
            ellipsoid(body, (0, roof_at(z) + .02, z), (.03, .04, .085), P, None, 8, 6)
        # Model-specific rocker trims, grille blades, side window surround and taxi belt.
        if fine:
            for side in S:
                for y, width, mat in [(d['sill']+.058,.046,A(TRIM)),(d['belt']+.01,.016,A(CHROME))]:
                    strip(body,surf,[(side*1.13,y,z) for z in (-1.05,-.69,-.3,.15,.59,.92)],width,mat,.006)
                if kind == 'taxi':
                    for i in range(13):
                        z = -.96 + .15*i
                        decal(body,surf,V(side*1.25,d['belt']-.205+.045*(i%2),z),(.069,.022),A(DARK),.006,.008,.2,2,2,project=V(-side,0,0))
            for i in (-1,0,1):
                strip(body,surf,[(d['grille_a']*j/5,d['grille_y']+i*d['grille_b']*.48,2.7) for j in range(-4,5)],.014,A(ALLOY),.014)
        finish('Body' + sfx, body, sharp=45)
        if fine:
            for n, bm in lights.items(): finish(n, bm, sharp=60)
        for bm in lights.values(): bm.free()
        body.free(); surf.bm.free()
    w = d['wheels']
    names = [('Wheel_0', V(-w['x'], w['y'], w['z'][0]), -1), ('Wheel_1', V(w['x'], w['y'], w['z'][0]), 1),
             ('Wheel_2', V(-w['x'], w['y'], w['z'][1]), -1), ('Wheel_3', V(w['x'], w['y'], w['z'][1]), 1)]
    put_wheels(names, lambda side, fine: alloy_wheel(w['r'], w['w'], side, fine, 6 if kind=='suv' else 5, .69 if kind=='sedan' else .61, twin=kind!='taxi'))

# ═════════════════════════ small truck (發財車) ═════════════════════════

def build_truck():
    L, hw = 4.8, .86
    zf, zr = 2.40, -2.40
    cab_r, cab_f = .92, 2.40
    for fine in (True, False):
        sfx = '' if fine else '_Far'
        lv = 2 if fine else 1
        # cab: horizontal rings (rounded rectangles seen from above) from the floor up to the roof
        rows = [  # y, half width, rear z, front z, corner exponent
            (.44, .80, cab_r + .02, cab_f - .06, 5), (.52, .845, cab_r, cab_f - .01, 6), (.90, .86, cab_r, cab_f, 6),
            (1.24, .86, cab_r, cab_f - .015, 6), (1.31, .855, cab_r, cab_f - .03, 6), (1.86, .82, cab_r + .02, cab_f - .18, 5),
            (1.95, .78, cab_r + .05, cab_f - .25, 4), (1.99, .66, cab_r + .12, cab_f - .33, 3.5)]
        rings = []
        for y, w, z0, z1, e in rows:
            zc, hd = (z0 + z1) / 2, (z1 - z0) / 2
            rings.append([V(x, y, z) for x, z in superellipse(0, zc, w, hd, 24, e, start=math.pi / 2)])
        bm = bmesh.new()
        def tag(i, k):
            if i < 0 or i >= len(rows) - 1: return P if i >= 0 else A(DARK)
            if i == 4:   # the glass row
                t = math.pi / 2 + 2 * math.pi * (k + .5) / 24
                fx, fz = math.cos(t), math.sin(t)
                if fz > .55: return A(GLASS)                       # windscreen
                if abs(fx) > .6 and fz > -.1: return A(GLASS)      # door windows
                if fz < -.85 and abs(fx) < .45: return A(GLASS)    # small rear window
                return P
            return A(DARK) if i == 0 else P
        loft(bm, rings, tag)
        cab = subdivide(bm, lv); bm.free()
        cut = bmesh.new()
        res = bmesh.ops.create_cone(cut, cap_ends=True, segments=24, radius1=.38, radius2=.38, depth=3.0,
                                    matrix=Matrix.Translation(V(0, .3, 1.66)) @ rot_y(90))
        set_tag(new_faces(cut, res['verts']), A(DARK))
        body = boolean(cab, cut); cab.free(); cut.free()
        glass = [f for f in body.faces if f.material_index == A(GLASS)]
        res = bmesh.ops.inset_region(body, faces=glass, thickness=.02, depth=-.008, use_even_offset=True, use_boundary=True)
        set_tag(res['faces'], A(DARK))
        surf = Surface(body)
        lights = {n: bmesh.new() for n in ('BrakeLights', 'BlinkLeft', 'BlinkRight')}
        nu, nv = (8, 3) if fine else (4, 2)
        # face: lamps, grille, bumper, plate
        for s in S:
            decal(body, surf, V(s * .6, .86, 3), (.14, .06), A(LENS), .006, .02, .35, nu, nv, project=V(0, 0, -1), ring=(.012, A(CHROME)))
            decal(body, surf, V(s * .6, .86, 3), (.1, .04), A(DARK), .0085, .02, .5, 4, 2, project=V(0, 0, -1))
            decal(body, surf, V(s * .56, .86, 3), (.03, .03), A(LENS), .011, .02, 1.0, 4, 4, project=V(0, 0, -1), ring=(.006, A(CHROME)) if fine else None)
            decal(body, surf, V(s * .79, .86, 3), (.04, .05), A(AMBER), .007, .02, .4, 3, 2, project=V(0, 0, -1))
            decal(lights['BlinkLeft' if s < 0 else 'BlinkRight'], surf, V(s * .79, .86, 3), (.04, .05), GA, .01, .004, .4, 3, 2, project=V(0, 0, -1))
            if fine:
                strip(body,surf,[(s*x,y,2.58) for x,y in [(.064,1.302),(.38,1.29),(.65,1.29)]],.021,A(DARK),.015)
                strip(body,surf,[(s*.8,1.21,z) for z in (1.01,1.4,1.95,2.18)],.025,A(TRIM),.014)
                rbox(body,(s*.826,.429,1.098),(.069,.028,.18),.017,A(FRAME))
            mirror_arm = [V(s * .74, 1.45, 2.135), V(s * 1.0, 1.55, 2.33), V(s * 1.0, 1.72, 2.33)]
            tube(body, mirror_arm, .012, A(DARK), 5)
            rbox(body, (s * 1.01, 1.66, 2.31), (.025, .11, .06), .02, A(DARK), None, 1 if fine else 0)
            if fine:
                loc, n = surf.cast(V(s * 1.2, 1.16, 1.25), V(-s, 0, 0))
                if loc is not None: rbox(body, loc + n * .008, (.012, .014, .06), .006, A(CHROME), None, 1)
                strip(body, surf, [V(s * 1.2, y, 1.12) for y in (.55, .9, 1.25)], .006, A(DARK))
                strip(body, surf, [V(s * 1.2, y, 2.18) for y in (.55, .9, 1.22)], .006, A(DARK))
        decal(body, surf, V(0, .72, 3), (.42, .07), A(DARK), .005, .02, .5, nu, 2, project=V(0, 0, -1), ring=(.01, A(TRIM)))
        rbox(body, (0, .47, 2.43), (.86, .07, .06), .03, A(TRIM), None, 2 if fine else 1)
        decal(body, surf, V(0, .60, 3), (.25, .065), A(PLATE), .007, .02, .15, 6, 2, project=V(0, 0, -1), ring=(.012, A(DARK)))
        decal(body,surf,V(0,1.077,3),(.51,.042),A(TRIM),.01,.016,.35,8,2,project=V(0,0,-1))
        # chassis, bed, drop sides with ribs, the guard behind the cab, mudguards, rear bar
        for s in S: rbox(body, (s * .38, .58, -.55), (.05, .08, 1.75), .01, A(FRAME), None, 1)
        rbox(body, (0, .865, -.72), (.86, .035, 1.61), .01, A(BED), None, 1)
        for s in S:
            rbox(body, (s * .845, 1.07, -.72), (.018, .19, 1.61), .008, A(BED), None, 1)
            for z in (-2.2, -1.5, -.8, -.1, .6):
                rbox(body, (s * .866, 1.07, z), (.008, .19, .02), .004, A(TRIM), None, 1)
            rbox(body, (s * .866, 1.245, -.72), (.01, .016, 1.61), .006, A(TRIM), None, 1)
            if fine:
                for y in (.98, 1.12):
                    rbox(body, (s * .866, y, -.72), (.006, .01, 1.58), .004, A(BED), None, 1)
            # mudguard over the rear wheel
            arc = [V(s * .72, .3 + math.cos(math.radians(a)) * .38, -1.5 + math.sin(math.radians(a)) * .38) for a in range(-70, 75, 20)]
            tube(body, arc, .02, A(DARK), 4, ry=.11, twist_ref=V(1, 0, 0), caps=True)
        rbox(body, (0, 1.07, -2.315), (.86, .19, .018), .008, A(BED), None, 1)
        for x in (-.6, -.2, .2, .6):
            rbox(body, (x, 1.07, -2.336), (.02, .19, .008), .004, A(TRIM), None, 1)
        # Strapped cargo below the cab roof; ratchet straps anchor at the bed sides.
        for j,z in enumerate((.23,-.66,-1.55)):
            height=(.34,.42,.29)[j]
            rbox(body,(0,.89+height,z),(.723,height,.422),.076,A(TRIM),seg=2 if fine else 1)
            for x in (-.53,0,.53):
                rbox(body,(x,.896+2*height,z),(.017,.008,.37),.004,A(BED),seg=1)
            for side in S:
                tube(body,[(side*.845,.79,z),(side*.72,.89+2*height,z),(0,.907+2*height,z)],.018,A(AMBER),5)
        # guard frame behind the cab
        for s in S:
            tube(body, [V(s * .82, .9, .86), V(s * .82, 1.78, .86)], .025, A(TRIM), 6)
        for y in (1.3, 1.55, 1.78):
            tube(body, [V(-.82, y, .86), V(.82, y, .86)], .016, A(TRIM), 6)
        rbox(body, (0, 1.08, .86), (.82, .2, .012), .006, A(BED), None, 1)
        # rear bar with the lamps, plate
        rbox(body, (0, .62, -2.34), (.84, .05, .04), .015, A(FRAME), None, 1)
        for s in S:
            rbox(body, (s * .7, .72, -2.355), (.1, .045, .02), .012, A(TAIL), None, 1)
            rbox(lights['BrakeLights'], (s * .7, .72, -2.37), (.085, .035, .008), .006, GR, None, 1)
            rbox(body, (s * .54, .72, -2.355), (.045, .045, .02), .012, A(AMBER), None, 1)
            rbox(lights['BlinkLeft' if s < 0 else 'BlinkRight'], (s * .54, .72, -2.37), (.04, .04, .008), .006, GA, None, 1)
        rbox(body, (0, .55, -2.365), (.25, .065, .006), .004, A(PLATE), None, 1)
        finish('Body' + sfx, body, sharp=40)
        if fine:
            for n, bm in lights.items(): finish(n, bm, sharp=60)
        for bm in lights.values(): bm.free()
        body.free(); surf.bm.free()
    names = [('Wheel_0', V(-.72, .3, 1.66), -1), ('Wheel_1', V(.72, .3, 1.66), 1),
             ('Wheel_2', V(-.72, .3, -1.5), -1), ('Wheel_3', V(.72, .3, -1.5), 1)]
    put_wheels(names, lambda side, fine: alloy_wheel(.3, .2, side, fine, 6, .55, CHROME, twin=False))

# ═════════════════════════ scooter ═════════════════════════

SC_WHEEL_F, SC_WHEEL_R, SC_R = V(0, .21, .62), V(0, .21, -.62), .21

def scooter_body(fine):
    lv = 1 if fine else 0
    bm = bmesh.new()
    # front cover / leg shield: horizontal rings from above the floor up to the handlebar column
    rows = [(.32, .30, .07, .16), (.48, .38, .10, .195), (.66, .44, .115, .21), (.84, .46, .105, .19), (.96, .46, .07, .13)]
    rings = [[V(x, y, z) for x, z in superellipse(0, zc, w, d, 16, 2.6, start=math.pi / 2)] for y, zc, d, w in rows]
    cage = bmesh.new()
    loft(cage, rings, lambda i, k: P)
    body = subdivide(cage, lv); cage.free()
    # under the seat: rings along z
    zs = [.06, -.05, -.25, -.48, -.70, -.85, -.93]
    hwk = [(.06, .15), (-.05, .175), (-.25, .2), (-.48, .205), (-.70, .175), (-.85, .13), (-.93, .07)]
    bot = [(.06, .27), (-.05, .28), (-.25, .31), (-.48, .38), (-.70, .48), (-.85, .58), (-.93, .64)]
    topk = [(.06, .62), (-.05, .72), (-.25, .78), (-.48, .79), (-.70, .77), (-.85, .74), (-.93, .70)]
    rings = []
    for z in zs:
        w = curve(z, list(reversed(hwk))); y0 = curve(z, list(reversed(bot))); y1 = curve(z, list(reversed(topk)))
        rings.append([V(x, y, z) for x, y in superellipse(0, (y0 + y1) / 2, w, (y1 - y0) / 2, 16, 3.0)])
    cage = bmesh.new()
    loft(cage, rings, lambda i, k: A(DARK) if (i >= 0 and k in (14, 15, 0, 1)) else P)
    rear = subdivide(cage, lv); cage.free()
    add_bm(body, rear); rear.free()
    # floor board with a rubber mat
    rbox(body, (0, .3, .1), (.19, .045, .24), .03, P, None, 2 if fine else 1)
    rbox(body, (0, .347, .1), (.165, .006, .21), .005, A(FLOOR), None, 1)
    # seat
    seat_rings = []
    for z, w, y0, y1 in [(-.10, .10, .79, .84), (-.16, .14, .78, .875), (-.40, .155, .78, .885), (-.58, .15, .78, .895), (-.74, .13, .77, .89), (-.80, .09, .77, .86)]:
        seat_rings.append([V(x, y, z) for x, y in superellipse(0, (y0 + y1) / 2, w, (y1 - y0) / 2, 12, 3.2)])
    cage = bmesh.new(); loft(cage, seat_rings, lambda i, k: A(SEAT))
    seat = subdivide(cage, lv); cage.free(); add_bm(body, seat); seat.free()
    # handlebar cover with the head lamp, the dash on top
    rbox(body, (0, 1.02, .49), (.17, .065, .1), .045, P, rot_x(-10), 2 if fine else 1)
    k = 1 if fine else 0   # small parts lighter far away
    rbox(body, (0, .955, .47), (.07, .05, .06), .03, A(DARK), None, 1)
    surf = Surface(body)
    lights = {n: bmesh.new() for n in ('BrakeLights', 'BlinkLeft', 'BlinkRight')}
    decal(body, surf, V(0, 1.02, 1.0), (.085, .035), A(LENS), .006, .02, .6, 8 if fine else 4, 3, project=V(0, 0, -1), ring=(.008, A(CHROME)))
    decal(body, surf, V(0, 1.08, .3), (.075, .05), A(DARK), .004, .015, .5, 4, 3, project=V(0, -1, .2), up=V(0, 0, 1))   # dash
    for s in S:
        fb = V(s * .145, 1.0, .6)
        decal(body, surf, fb, (.03, .018), A(AMBER), .006, .015, .7, 3, 2, project=V(-s * .5, 0, -1))
        decal(lights['BlinkLeft' if s < 0 else 'BlinkRight'], surf, fb, (.03, .018), GA, .009, .004, .7, 3, 2, project=V(-s * .5, 0, -1))
    # tail lamp, rear blinkers, grab rail, plate holder
    decal(body, surf, V(0, .69, -1.5), (.08, .04), A(TAIL), .006, .02, .6, 6, 2, project=V(0, -.1, 1), ring=(.008, A(DARK)))
    decal(lights['BrakeLights'], surf, V(0, .69, -1.5), (.07, .033), GR, .0095, .004, .6, 6, 2, project=V(0, -.1, 1))
    for s in S:
        rb = V(s * .11, .64, -1.5)
        decal(body, surf, rb, (.025, .018), A(AMBER), .006, .015, .7, 3, 2, project=V(0, -.1, 1))
        decal(lights['BlinkLeft' if s < 0 else 'BlinkRight'], surf, rb, (.025, .018), GA, .009, .004, .7, 3, 2, project=V(0, -.1, 1))
    tube(body, [V(-.15, .83, -.5), V(-.16, .835, -.74), V(-.08, .84, -.86), V(.08, .84, -.86), V(.16, .835, -.74), V(.15, .83, -.5)],
         .014, A(ALLOY), 6 if fine else 4, sub=2 if fine else 1)
    rbox(body, (0, .5, -.9), (.08, .1, .03), .02, A(DARK), rot_x(30), 1)
    rbox(body, (0, .46, -.95), (.105, .062, .008), .004, A(PLATE), rot_x(12), 1)
    # front fender, fork, engine unit (left), exhaust (right), rear shock
    arc = [SC_WHEEL_F + V(0, math.cos(math.radians(a)) * .265, math.sin(math.radians(a)) * .265) for a in range(-40, 90, 16)]
    tube(body, arc, .06, P, 8 if fine else 6, sub=2 if fine else 1, ry=.022, twist_ref=V(1, 0, 0))
    for s in S:
        tube(body, [SC_WHEEL_F + V(s * .07, 0, 0), V(s * .06, .62, .48)], .022, A(FRAME), 8 if fine else 5)
    rbox(body, (-.11, .28, -.42), (.055, .1, .3), .045, A(ALLOY), rot_x(-6), 2 if fine else 1)
    rbox(body, (-.115, .3, -.25), (.05, .075, .12), .035, A(FRAME), None, 1)
    tube(body, [V(.03, .16, -.1), V(.12, .2, -.3), V(.16, .3, -.55), V(.165, .36, -.82)], [.02, .03, .05, .052], A(FRAME), 10 if fine else 6, sub=2 if fine else 1)
    tube(body, [V(.165, .36, -.82), V(.165, .37, -.88)], .036, A(CHROME), 10 if fine else 6)
    tube(body, [V(-.15, .22, -.62), V(-.15, .56, -.7)], .022, A(TRIM), 6)
    # handlebar with grips and brake levers, mirrors
    for s in S:
        tube(body, [V(s * .16, 1.065, .48), V(s * .27, 1.075, .47)], .012, A(FRAME), 6 if fine else 4)
        tube(body, [V(s * .25, 1.075, .47), V(s * .345, 1.08, .465)], .019, A(TIRE), 8 if fine else 5)
        if fine: tube(body, [V(s * .2, 1.09, .5), V(s * .33, 1.07, .53)], .006, A(ALLOY), 4)
        tube(body, [V(s * .19, 1.08, .46), V(s * .24, 1.3, .43)], .007, A(CHROME), 5 if fine else 3)
        ellipsoid(body, (s * .255, 1.32, .43), (.055, .038, .014), A(DARK), rot_y(s * -10), 10 if fine else 6, 6 if fine else 3)
    if fine:
        # Sculpted nose insert and side trim on the leg shield.
        decal(body,surf,V(0,.743,1.2),(.09,.138),A(TRIM),.006,.014,.62,8,6,project=V(0,0,-1),ring=(.009,A(ALLOY)))
        for side in S:
            strip(body,surf,[(side*.29,.53,-.28),(side*.29,.6,-.53),(side*.29,.685,-.75)],.022,A(CHROME),.006)
            tube(body,[(side*.21,1.06,.485),(side*.174,1.02,.54),(side*.092,.93,.53)],.005,A(TIRE),5,sub=2)
        # kick stand folded, a hook, side reflectors
        tube(body, [V(-.08, .18, -.1), V(-.1, .12, -.32)], .012, A(FRAME), 5)
    return body, surf, lights

def rider_scooter(levels, fine):
    hip = V(0, .955, -.22)
    pose = Pose(hip=hip, lean=24, head_tilt=-14, top='helmet',
                hands={-1: V(-.30, 1.08, .45), 1: V(.30, 1.08, .45)},
                legs={s: (hip + V(s * .094, -.02, .02), V(s * .15, .91, .2), V(s * .14, .455, .14)) for s in S})
    parts = person(pose, levels, fine)
    out = merge_parts(parts, ['torso', 'armL', 'armR', 'legL', 'legR'])
    free_parts(parts)
    return out

def build_scooter():
    for fine in (True, False):
        sfx = '' if fine else '_Far'
        body, surf, lights = scooter_body(fine)
        rider = rider_scooter(1 if fine else 0, fine)
        add_bm(body, rider); rider.free()
        finish('Body' + sfx, body, sharp=40)
        if fine:
            for n, bm in lights.items(): finish(n, bm, sharp=60)
        for bm in lights.values(): bm.free()
        body.free(); surf.bm.free()
    put_wheels([('Wheel_0', SC_WHEEL_F, 1), ('Wheel_1', SC_WHEEL_R, 1)], lambda side, fine: cast_wheel(SC_R, .11, side, fine))

# ═════════════════════════ bicycles ═════════════════════════

BIKE_CRANK = V(0, .29, -.04)
BIKE_HIP = (.1, .99, -.25)     # TrafficBuilder.BikeHipX / Y / Z
CRANK_R = .17

def crank_part(fine):
    bm = bmesh.new()
    tube(bm, [V(-.075, 0, 0), V(.075, 0, 0)], .014, A(ALLOY), 8)
    for s in S:   # the left arm points down at rest (leg 0), the right arm up
        y = -CRANK_R if s < 0 else CRANK_R
        tube(bm, [V(s * .075, 0, 0), V(s * .085, y, 0)], .012, A(ALLOY), 6, ry=.007, twist_ref=V(0, 0, 1))
        # Pedal platforms pivot independently so they stay under the shoes.
        tube(bm,[(s*.085,y,0),(s*.154,y,0)],.006,A(ALLOY),6)
    # chain ring on the right
    faces, _ = revolve_x(bm, [(.08, .06), (.1, .063), (.1, .069), (.08, .072)], A(ALLOY), 24 if fine else 8, closed_loop=True)
    orient_faces(faces, lambda c: c - (V(.066, 0, 0) + V(0, c.y, c.z).normalized() * .09))
    return bm

def bike_legs(fine):
    """thigh and shin parts for a cyclist (both legs), exported at their pivots"""
    lv = 1 if fine else 0
    thigh, shin = bike_leg_parts(lv)
    sfx = '' if fine else '_Far'
    for s, n in ((-1, 'L'), (1, 'R')):
        hip = V(s * BIKE_HIP[0], BIKE_HIP[1], BIKE_HIP[2])
        knee = hip + V(0, -.43, 0)
        ankle = knee + V(0,-.415,0)
        foot = bmesh.new()
        shoe(foot,ankle,V(0,0,1),lv)
        finish('Shoe'+n+sfx,foot,ankle); foot.free()
        pivot=BIKE_CRANK+V(s*.126,s*CRANK_R,0)
        pedal=bmesh.new()
        rbox(pedal,pivot,(.043,.01,.036),.005,A(DARK),seg=1 if fine else 0)
        if fine: rbox(pedal,pivot+V(0,0,-.036),(.033,.005,.002),0,A(AMBER))
        finish('Platform'+n+sfx,pedal,pivot); pedal.free()
        t = thigh.copy(); t.transform(Matrix.Translation(hip)); finish('Thigh' + n + sfx, t, hip); t.free()
        k = shin.copy(); k.transform(Matrix.Translation(knee)); finish('Shin' + n + sfx, k, knee); k.free()
    thigh.free(); shin.free()

def basket(bm, c, size, fine):
    h = V(size) / 2; c = V(c)
    rbox(bm, c - V(0, h.y, 0), (h.x, .005, h.z), .003, A(ALLOY), None, 1)
    for y in (0.0, h.y):
        for s in S:
            tube(bm, [c + V(-h.x, y, s * h.z), c + V(h.x, y, s * h.z)], .005, A(ALLOY), 4)
            tube(bm, [c + V(s * h.x, y, -h.z), c + V(s * h.x, y, h.z)], .005, A(ALLOY), 4)
    n = 6 if fine else 2
    for i in range(n + 1):
        x = lerp(-h.x, h.x, i / n); z = lerp(-h.z, h.z, i / n)
        for s in S:
            tube(bm, [c + V(x, -h.y, s * h.z), c + V(x, h.y, s * h.z)], .0035, A(ALLOY), 3, caps=False)
            tube(bm, [c + V(s * h.x, -h.y, z), c + V(s * h.x, h.y, z)], .0035, A(ALLOY), 3, caps=False)

def bicycle_frame(fine, ebike=False):
    bm = bmesh.new()
    bb = BIKE_CRANK
    sub = 3 if fine else 1
    seg = 10 if fine else 6
    if not ebike:
        axle_y, rz, fz, wr = .33, -.52, .53, .33
        h0, h1, seat = V(0, .66, .43), V(0, .9, .37), V(0, .83, -.2)
        tube(bm, [h0, V(0, .5, .28), V(0, .36, .08), bb + V(0, .01, .02)], .024, P, seg, sub=sub)
        tube(bm, [bb, seat], .021, P, seg)
        tube(bm, [h0 + V(0, -.02, .005), h1 + V(0, .02, -.005)], .025, P, seg)
        for s in S:
            tube(bm, [bb + V(s * .03, 0, -.02), V(s * .06, axle_y, rz)], .011, P, 6)
            tube(bm, [seat + V(s * .025, -.04, -.01), V(s * .06, axle_y, rz)], .01, P, 6)
            tube(bm, [h0 + V(s * .03, 0, 0), V(s * .05, .47, .5), V(s * .055, axle_y, fz)], [.014, .013, .011], P, 6, sub=sub)
        # chain guard (right), saddle on its post, bars, rack, fenders, lamp, reflector, kick stand
        tube(bm,[(.077,.33,-.52),(.077,.314,-.31),(.077,.29,-.04)],[.051,.061,.088],A(ALLOY),10,ry=.014,twist_ref=V(0,1,0))
        tube(bm, [seat, V(0, .95, -.24)], .013, A(ALLOY), 8)
    else:
        axle_y, rz, fz, wr = .25, -.55, .55, .25
        h0, h1, seat = V(0, .6, .41), V(0, .92, .35), V(0, .83, -.22)
        tube(bm, [h0, V(0, .42, .3), V(0, .32, .12), bb + V(0, .03, -.02)], [.034, .036, .036, .034], P, seg, sub=sub,
             ry=[.045, .05, .05, .045], twist_ref=V(1, 0, 0))
        tube(bm, [h0, h1], .034, P, seg)
        tube(bm, [bb, seat], .025, P, seg)
        rbox(bm, (0, .56, -.2), (.075, .12, .13), .04, P, rot_x(-18), 2 if fine else 1)     # battery under the saddle
        rbox(bm, (0, .56, -.2), (.078, .018, .133), .01, A(DARK), rot_x(-18), 1)
        for s in S:
            tube(bm, [bb + V(s * .04, 0, -.04), V(s * .07, axle_y, rz)], .014, P, 6)
            tube(bm, [V(s * .035, .7, -.28), V(s * .07, axle_y, rz)], .013, P, 6)
            tube(bm, [h0 + V(s * .04, 0, 0), V(s * .06, axle_y, fz)], .017, A(ALLOY), 6)
        rbox(bm, (.085, bb.y + .02, -.28), (.012, .065, .26), .012, P, None, 1)
        tube(bm, [seat, V(0, .95, -.24)], .015, A(ALLOY), 8)
    if fine:
        for side in S:
            tube(bm,[(side*.156,1,.33),(side*.096,.953,.474),(side*.063,.788,.473),(side*.021,.675,.436)],.004,A(TIRE),5,sub=3)
            tube(bm,[(side*.09,.81,rz-.17),(side*.095,.81,rz+.14),(side*.07,axle_y,rz)],.009,A(ALLOY),6)
        if not ebike:
            tube(bm,[seat+V(0,-.061,.017),V(0,.65,.07),h0],.016,P,8,sub=3)
        else:
            rbox(bm,(0,.831,rz),(.117,.028,.167),.022,A(SEAT))
    # fenders
    for z, a0, a1 in ((fz, -25, 95), (rz, 20, -120)):
        arc = [V(0, axle_y + math.cos(math.radians(a)) * (wr + .035), z + math.sin(math.radians(a)) * (wr + .035)) for a in range(a0, a1 + (1 if a1 > a0 else -1), 15 if a1 > a0 else -15)]
        tube(bm, arc, .036 if ebike else .03, P if ebike else A(ALLOY), 8 if fine else 4, sub=2 if fine else 1, ry=.006, twist_ref=V(1, 0, 0))
    # saddle
    sr = []
    for z, w, y0, y1 in [(-.12, .03, .97, .995), (-.17, .045, .968, 1.0), (-.25, .1 if ebike else .09, .965, 1.005), (-.32, .115 if ebike else .1, .966, 1.0), (-.36, .09, .97, .995)]:
        sr.append([V(x, y, z) for x, y in superellipse(0, (y0 + y1) / 2, w, (y1 - y0) / 2, 10, 2.6)])
    c = bmesh.new(); loft(c, sr, lambda i, k: A(SEAT)); sd = subdivide(c, 1 if fine else 0); c.free(); add_bm(bm, sd); sd.free()
    # stem and bars
    tube(bm, [h1, V(0, 1.0, .33)], .016, A(ALLOY), 6)
    gy = 1.0 if not ebike else 1.01
    gz = .25 if not ebike else .3
    tube(bm, [V(-.27, gy, gz - .02), V(-.17, gy + .01, gz + .06), V(0, gy + .01, .33), V(.17, gy + .01, gz + .06), V(.27, gy, gz - .02)], .011, A(ALLOY), 6, sub=sub)
    for s in S:
        tube(bm, [V(s * .21, gy, gz + .02), V(s * .29, gy - .005, gz - .04)], .017, A(TIRE), 8)
        if fine: tube(bm, [V(s * .14, gy + .01, gz + .08), V(s * .24, gy - .03, gz + .07)], .005, A(ALLOY), 4)
    basket(bm, (0, .86 if not ebike else .84, .6), (.34, .22, .26), fine)
    ellipsoid(bm, (0, .9, .46), (.04, .035, .035), A(LENS), None, 8, 6)
    # rear rack
    rack_y = .76 if not ebike else .79
    rbox(bm, (0, rack_y, rz - .08), (.07, .01, .2), .006, A(ALLOY), None, 1)
    for s in S:
        tube(bm, [V(s * .07, rack_y, rz - .26), V(s * .065, axle_y + .01, rz)], .006, A(ALLOY), 4)
    ellipsoid(bm, (0, rack_y - .03, rz - .28), (.035, .018, .008), A(TAIL), None, 8, 4)
    if fine:
        tube(bm, [V(-.07, axle_y, rz + .02), V(-.12, .03, rz + .2)], .008, A(FRAME), 4)
    return bm, (axle_y, rz, fz, wr)

def rider_bike(fine, ebike):
    hip = V(0, 1.05, -.25)
    if ebike:
        pose = Pose(hip=hip, lean=20, head_tilt=-10, top='helmet', legs=None, hands={-1: V(-.27, 1.02, .29), 1: V(.27, 1.02, .29)})
    else:
        pose = Pose(hip=hip, lean=22, head_tilt=-12, top='hair', legs=None, hands={-1: V(-.27, 1.01, .25), 1: V(.27, 1.01, .25)})
    parts = person(pose, 1 if fine else 0, fine)
    out = merge_parts(parts, ['torso', 'armL', 'armR'])
    free_parts(parts)
    return out

def build_bike(ebike):
    for fine in (True, False):
        sfx = '' if fine else '_Far'
        body, (axle_y, rz, fz, wr) = bicycle_frame(fine, ebike)
        rider = rider_bike(fine, ebike)
        add_bm(body, rider); rider.free()
        lights = {}
        if ebike:
            lights['BrakeLights'] = bmesh.new()
            rbox(body, (0, .76, rz - .29), (.045, .022, .01), .006, A(TAIL), None, 1)
            rbox(lights['BrakeLights'], (0, .76, rz - .302), (.04, .018, .004), .003, GR, None, 1)
            rbox(body, (0, .62, rz - .22), (.075, .05, .006), .004, A(PLATE), rot_x(10), 1)
        finish('Body' + sfx, body, sharp=45)
        if fine:
            for n, bm in lights.items(): finish(n, bm, sharp=60)
        for bm in lights.values(): bm.free()
        body.free()
        cr = crank_part(fine)
        cr.transform(Matrix.Translation(BIKE_CRANK))
        finish('Crank' + sfx, cr, BIKE_CRANK); cr.free()
        bike_legs(fine)
    if ebike:
        put_wheels([('Wheel_0', V(0, .25, .55), 1), ('Wheel_1', V(0, .25, -.55), 1)], lambda side, fine: cast_wheel(.25, .065, side, fine))
    else:
        put_wheels([('Wheel_0', V(0, .33, .53), 1), ('Wheel_1', V(0, .33, -.52), 1)], lambda side, fine: spoked_wheel(.33, .035, fine))

def build_bicycle(): build_bike(False)
def build_ebike(): build_bike(True)
