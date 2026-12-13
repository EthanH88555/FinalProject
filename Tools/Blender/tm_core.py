"""
Shared tools for traffic_models.py (see there for how to run it).

Everything here is written in Unity's frame and units (x right, y up, z forward, metres, ground at y 0, the vehicle's
middle at x = z = 0), so the numbers match TrafficBuilder / TrafficVehicle; the conversion to Blender's frame happens
only when a part is finished. Faces carry a "tag" while they are built: a paint, a cell of the vehicle atlas, a cell of
the outfit palette or a light (see TAGS). On finishing, each tag becomes a material (Paint, Parts, Outfit, BrakeGlow,
BlinkGlow) and a UV in the middle of its palette cell, as TrafficBuilder.Materials lays them out.

Each part is made twice: in full and as "<name>_Far" (fewer subdivisions, no small details), for the LOD group.
"""
import bpy, bmesh, math, sys, os, argparse, time
from mathutils import Vector, Matrix, Quaternion
from mathutils.bvhtree import BVHTree

# ═════════════════════════ tags, materials, uv cells ═════════════════════════

# vehicle atlas cells (TrafficBuilder.AtlasColors, 4 x 4)
GLASS, TIRE, CHROME, TRIM, LENS, TAIL, PLATE, DARK, BED, SEAT, AMBER, FRAME, TAXI, FLOOR, ALLOY, SPARE = range(16)
# outfit cells (4 x 2): shirt, trousers, skin, hair / shoes, helmet, visor (dark), bag
SHIRT, PANTS, SKIN, HAIR, SHOES, HELMET, VISOR, BAG = range(8)

TAGS = ['P'] + [f'A{i}' for i in range(16)] + [f'O{i}' for i in range(8)] + ['GR', 'GA']
TAG = {t: i for i, t in enumerate(TAGS)}
P, GR, GA = TAG['P'], TAG['GR'], TAG['GA']
def A(c): return TAG[f'A{c}']
def O(c): return TAG[f'O{c}']

FINAL_ORDER = ['Paint', 'Parts', 'Outfit', 'BrakeGlow', 'BlinkGlow']
def final_of(tag):
    t = TAGS[tag]
    return {'P': 'Paint', 'A': 'Parts', 'O': 'Outfit', 'G': 'BrakeGlow' if t == 'GR' else 'BlinkGlow'}[t[0]]

def uv_of(tag):
    t = TAGS[tag]
    if t[0] == 'A':
        c = int(t[1:]); return ((c % 4 + .5) / 4, (c // 4 + .5) / 4)
    if t[0] == 'O':
        c = int(t[1:]); return ((c % 4 + .5) / 4, (c // 4 + .5) / 2)
    return (.5, .5)

# preview colours (the game recolours paint and outfits at random)
ATLAS_HEX = [0x1B242C, 0x1A1B1D, 0xC9CDD2, 0x3A3D42, 0xE8EDF2, 0x8A0F12, 0xF2F2EE, 0x26282B,
             0x8B9097, 0x1E1E20, 0xD98A1C, 0x2C2E31, 0xF6F6F2, 0x2F3236, 0xA8ADB3, 0x6B6F75]
OUTFIT_HEX = [0x5E8C5A, 0x2F3E5C, 0xE2B38E, 0x2B1F18, 0xF0F0F0, 0xC0302C, 0x22262C, 0x3A3A3A]

def hexcol(h, a=1.0):
    def lin(c): return c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4
    return tuple(lin(((h >> s) & 255) / 255.0) for s in (16, 8, 0)) + (a,)

MATS = {}      # tag materials used while building
FINALS = {}    # the exported materials

def setup_materials():
    for t in TAGS:
        MATS[t] = bpy.data.materials.new('tag_' + t)
    for n in FINAL_ORDER:
        FINALS[n] = bpy.data.materials.new(n)

# ═════════════════════════ small maths ═════════════════════════

def V(x, y=None, z=None):
    if y is None: return Vector(x)
    return Vector((x, y, z))

def lerp(a, b, t): return a + (b - a) * t
def smooth(t): t = max(0.0, min(1.0, t)); return t * t * (3 - 2 * t)

def curve(x, keys):
    """piecewise smooth interpolation through (x, value) keys (sorted by x)"""
    if x <= keys[0][0]: return keys[0][1]
    if x >= keys[-1][0]: return keys[-1][1]
    for (x0, v0), (x1, v1) in zip(keys, keys[1:]):
        if x0 <= x <= x1:
            return lerp(v0, v1, smooth((x - x0) / (x1 - x0)) * .5 + (x - x0) / (x1 - x0) * .5)
    return keys[-1][1]

def rot_x(deg): return Matrix.Rotation(math.radians(deg), 4, 'X')
def rot_y(deg): return Matrix.Rotation(math.radians(deg), 4, 'Y')
def rot_z(deg): return Matrix.Rotation(math.radians(deg), 4, 'Z')

def look_rot(fwd, up=V(0, 1, 0)):
    """a rotation taking +z to fwd and +y towards up (Unity's LookRotation, in this right-handed maths frame)"""
    f = fwd.normalized()
    r = up.cross(f)
    if r.length < 1e-6: r = V(1, 0, 0) if abs(f.x) < .9 else V(0, 0, 1)
    r.normalize()
    u = f.cross(r)
    m = Matrix((r, u, f)).transposed()
    return m.to_4x4()

def from_to(a, b):
    return a.normalized().rotation_difference(b.normalized()).to_matrix().to_4x4()

# ═════════════════════════ bmesh building ═════════════════════════

def new_faces(bm, verts):
    fs = set()
    for v in verts:
        fs.update(v.link_faces)
    return fs

def set_tag(faces, tag):
    for f in faces: f.material_index = tag

def add_bm(dst, src, matrix=None):
    """copy src's faces (with their tags) into dst"""
    me = bpy.data.meshes.new('_t')
    src.to_mesh(me)
    if matrix is not None: me.transform(matrix)
    dst.from_mesh(me)
    bpy.data.meshes.remove(me)

def ellipsoid(bm, c, r, tag, m=None, seg=12, rings=8):
    """an ellipsoid with radii r, rotated by m (4x4), at c"""
    mat = Matrix.Translation(V(c)) @ (m if m is not None else Matrix()) @ Matrix.Diagonal((r[0], r[1], r[2], 1))
    res = bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=1.0, matrix=mat)
    set_tag(new_faces(bm, res['verts']), tag)
    return res['verts']

def rbox(bm, c, half, radius, tag, m=None, seg=2):
    """a box with rounded edges (bevel radius), half sizes half, rotated by m"""
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=2.0, matrix=Matrix.Diagonal((half[0], half[1], half[2], 1)))
    r = min(radius, min(half) * .98)
    if r > 1e-4 and seg > 0:
        bmesh.ops.bevel(tmp, geom=list(tmp.edges) + list(tmp.verts), offset=r, segments=seg, profile=.5,
                        affect='EDGES', clamp_overlap=True)
    for f in tmp.faces: f.material_index = tag
    add_bm(bm, tmp, Matrix.Translation(V(c)) @ (m if m is not None else Matrix()))
    tmp.free()

def frames(pts):
    """parallel-transport frames along a polyline: (tangent, normal, binormal) per point"""
    n = len(pts)
    tans = []
    for i in range(n):
        a = pts[max(i - 1, 0)]; b = pts[min(i + 1, n - 1)]
        tans.append((b - a).normalized())
    t0 = tans[0]
    ref = V(0, 1, 0) if abs(t0.y) < .9 else V(1, 0, 0)
    nrm = (ref - t0 * ref.dot(t0)).normalized()
    out = []
    for i in range(n):
        t = tans[i]
        if i > 0:
            q = tans[i - 1].rotation_difference(t)
            nrm = (q @ nrm)
            nrm = (nrm - t * nrm.dot(t)).normalized()
        out.append((t, nrm, t.cross(nrm)))
    return out

def catmull(pts, sub):
    """a smooth curve through pts (each span split in sub)"""
    if sub <= 1 or len(pts) < 3: return [V(p) for p in pts]
    p = [V(x) for x in pts]
    p = [p[0] * 2 - p[1]] + p + [p[-1] * 2 - p[-2]]
    out = []
    for i in range(1, len(p) - 2):
        p0, p1, p2, p3 = p[i - 1], p[i], p[i + 1], p[i + 2]
        for k in range(sub):
            t = k / sub
            t2, t3 = t * t, t * t * t
            out.append(.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    out.append(p[-2])
    return out

def tube(bm, pts, radii, tag, seg=8, caps=True, sub=1, ry=None, twist_ref=None):
    """a tube along pts; radii one per point (or a number); ry: a second radius (flattened tube) along the binormal"""
    pts = [V(p) for p in pts]
    if not isinstance(radii, (list, tuple)): radii = [radii] * len(pts)
    if ry is not None and not isinstance(ry, (list, tuple)): ry = [ry] * len(pts)
    if sub > 1:
        n0 = len(pts)
        pts = catmull(pts, sub)
        def resample(vals):
            out = []
            for i in range(len(pts)):
                f = i / sub; k = min(int(f), n0 - 2); t = f - k
                out.append(lerp(vals[k], vals[k + 1], t))
            return out
        radii = resample(radii)
        if ry is not None: ry = resample(ry)
    fr = frames(pts)
    if twist_ref is not None:
        # turn the frames so the normal stays as close as it can to twist_ref (keeps flattened tubes level)
        fr2 = []
        for (t, n, b) in fr:
            nn = (V(twist_ref) - t * V(twist_ref).dot(t))
            if nn.length > 1e-5: nn.normalize(); fr2.append((t, nn, t.cross(nn)))
            else: fr2.append((t, n, b))
        fr = fr2
    rings = []
    for i, p in enumerate(pts):
        t, n, b = fr[i]
        r1 = radii[i]; r2 = ry[i] if ry is not None else r1
        ring = []
        for k in range(seg):
            a = 2 * math.pi * k / seg
            ring.append(bm.verts.new(p + n * (math.cos(a) * r1) + b * (math.sin(a) * r2)))
        rings.append(ring)
    faces = []
    for i in range(len(rings) - 1):
        for k in range(seg):
            k2 = (k + 1) % seg
            faces.append(bm.faces.new((rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k])))
    if caps:
        faces.append(bm.faces.new(list(reversed(rings[0]))))
        faces.append(bm.faces.new(rings[-1]))
    set_tag(faces, tag)
    fix_normals_closed(bm, faces, pts)
    return faces

def fix_normals_closed(bm, faces, pts=None):
    """make a closed piece's faces point outwards"""
    bmesh.ops.recalc_face_normals(bm, faces=list(faces))

def loft(bm, rings, tag_fn, cap0=True, cap1=True, closed=True):
    """quads between consecutive rings (same point count). tag_fn(i, j): tag of the face between ring i and i+1,
    points j and j+1. Returns faces."""
    vs = [[bm.verts.new(V(p)) for p in r] for r in rings]
    n = len(rings[0]); faces = []
    for i in range(len(vs) - 1):
        for j in range(n if closed else n - 1):
            j2 = (j + 1) % n
            f = bm.faces.new((vs[i][j], vs[i][j2], vs[i + 1][j2], vs[i + 1][j]))
            f.material_index = tag_fn(i, j); faces.append(f)
    if cap0:
        f = bm.faces.new(vs[0]); f.material_index = tag_fn(-1, 0); faces.append(f)
    if cap1:
        f = bm.faces.new(vs[-1]); f.material_index = tag_fn(len(vs) - 1, 0); faces.append(f)
    if cap0 and cap1 and closed:
        bmesh.ops.recalc_face_normals(bm, faces=faces)
    return faces, vs

def superellipse(cx, cy, a, b, n, e=2.6, start=-math.pi / 2):
    """points round a superellipse in a plane: (cx + x, cy + y)"""
    pts = []
    for k in range(n):
        t = start + 2 * math.pi * k / n
        c, s = math.cos(t), math.sin(t)
        pts.append((cx + a * math.copysign(abs(c) ** (2 / e), c), cy + b * math.copysign(abs(s) ** (2 / e), s)))
    return pts

def revolve_x(bm, prof, tag, seg=24, center=V(0, 0, 0), closed_loop=False):
    """a surface of revolution about the x axis through center: prof = [(radius, x), ...]"""
    rings = []
    for (r, x) in prof:
        rings.append([bm.verts.new(center + V(x, math.cos(2 * math.pi * k / seg) * r, math.sin(2 * math.pi * k / seg) * r))
                      for k in range(seg)])
    faces = []
    cnt = len(rings) if closed_loop else len(rings) - 1
    for i in range(cnt):
        i2 = (i + 1) % len(rings)
        for k in range(seg):
            k2 = (k + 1) % seg
            faces.append(bm.faces.new((rings[i][k], rings[i][k2], rings[i2][k2], rings[i2][k])))
    set_tag(faces, tag)
    return faces, rings

def orient_faces(faces, outward_fn):
    """flip faces whose normal does not point along outward_fn(face centre)"""
    for f in faces:
        f.normal_update()
        if f.normal.dot(outward_fn(f.calc_center_median())) < 0:
            f.normal_flip()

def bm_bounds(bm):
    xs = [v.co for v in bm.verts]
    lo = V(min(p.x for p in xs), min(p.y for p in xs), min(p.z for p in xs))
    hi = V(max(p.x for p in xs), max(p.y for p in xs), max(p.z for p in xs))
    return lo, hi

def mirror_x(bm, faces=None):
    """add a mirrored (x -> -x) copy of the whole bmesh (or the given faces)"""
    tmp = bm.copy()
    if faces is not None:
        keep = {f.index for f in faces}
        bm.faces.index_update()
    tmp.transform(Matrix.Diagonal((-1, 1, 1, 1)))
    bmesh.ops.reverse_faces(tmp, faces=tmp.faces)
    add_bm(bm, tmp)
    tmp.free()

# ═════════════════════════ modifiers (through temporary objects) ═════════════════════════

CTX = {}   # 'scratch': temporary objects, 'export': the finished parts of the model being made

def to_object(bm, name='_tmp'):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    for t in TAGS: me.materials.append(MATS[t])
    ob = bpy.data.objects.new(name, me)
    CTX['scratch'].objects.link(ob)
    return ob

def drop(ob):
    me = ob.data
    bpy.data.objects.remove(ob)
    if isinstance(me, bpy.types.Mesh) and me.users == 0: bpy.data.meshes.remove(me)

def evaluate(ob):
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    me = bpy.data.meshes.new_from_object(ev)
    out = bmesh.new(); out.from_mesh(me)
    bpy.data.meshes.remove(me)
    return out

def subdivide(bm, levels, creases=None):
    """Catmull-Clark subdivision (creases: {edge: weight}); returns a new bmesh"""
    if levels <= 0: return bm.copy()
    if creases:
        bm.edges.index_update()
        pairs = [(e.index, w) for e, w in creases.items()]     # adding a layer drops the python edge references
        lay = bm.edges.layers.float.get('crease_edge') or bm.edges.layers.float.new('crease_edge')
        bm.edges.ensure_lookup_table()
        for i, w in pairs: bm.edges[i][lay] = w
    ob = to_object(bm, '_subd')
    md = ob.modifiers.new('subd', 'SUBSURF')
    md.levels = levels; md.render_levels = levels; md.quality = 3; md.use_limit_surface = True
    md.use_creases = True
    out = evaluate(ob); drop(ob)
    return out

def boolean(bm, cutter_bm, op='DIFFERENCE'):
    ob = to_object(bm, '_bool')
    cut = to_object(cutter_bm, '_cutter')
    cut.hide_render = True
    md = ob.modifiers.new('b', 'BOOLEAN')
    md.operation = op; md.solver = 'EXACT'; md.object = cut
    md.material_mode = 'TRANSFER'
    out = evaluate(ob)
    drop(ob); drop(cut)
    return out

def skin(points, edges, radii, root=0):
    """Skin modifier cage round a skeleton: points (Unity frame), edges (index pairs), radii (rx lateral, rz depth)"""
    tmp = bmesh.new()
    vs = [tmp.verts.new(V(p)) for p in points]
    for a, b in edges: tmp.edges.new((vs[a], vs[b]))
    me = bpy.data.meshes.new('_skin'); tmp.to_mesh(me); tmp.free()
    ob = bpy.data.objects.new('_skin', me); CTX['scratch'].objects.link(ob)
    md = ob.modifiers.new('skin', 'SKIN')
    md.branch_smoothing = 0.0
    sv = me.skin_vertices[0].data
    for i, r in enumerate(radii):
        sv[i].radius = r
        sv[i].use_root = (i == root)
    out = evaluate(ob); drop(ob)
    return out

# ═════════════════════════ surface details ═════════════════════════

class Surface:
    """a finished body to put details on: nearest points and normals"""
    def __init__(self, bm):
        self.bm = bm.copy()
        self.bm.normal_update()
        self.tree = BVHTree.FromBMesh(self.bm)

    def nearest(self, p):
        loc, nrm, idx, dist = self.tree.find_nearest(V(p))
        return loc, nrm

    def cast(self, origin, direction, maxd=3.0):
        loc, nrm, idx, dist = self.tree.ray_cast(V(origin), V(direction).normalized(), maxd)
        return loc, nrm

def decal(bm, surf, centre, half, tag, offset=.004, depth=.012, round_=.75, nu=8, nv=4, up=V(0, 1, 0),
          normal=None, project=None, curve_=0.0, slant=0.0, ring=None):
    """A patch lying on a surface: lamps, grilles, plates, seals. centre: a point near the surface; half: (a, b) half
    sizes along the surface (a sideways, b along up); round_ 0 = rectangle … 1 = ellipse. The patch is offset from the
    surface and has a rim going `depth` into it, so its edge never shows a gap. project: cast along this direction
    instead of taking the nearest surface point. ring: (width, tag) adds a frame round the patch."""
    c = V(centre)
    if project is not None:
        loc0, n0 = surf.cast(c - V(project).normalized() * .5, project, 2.0)
        if loc0 is None: loc0, n0 = surf.nearest(c)
    else:
        loc0, n0 = surf.nearest(c)
    n0 = V(normal).normalized() if normal is not None else n0.normalized()
    side = V(up).cross(n0).normalized()
    upv = n0.cross(side).normalized()
    a, b = half

    def place(u, v, extra):
        # square grid → rounded patch, slant shears the top sideways, curve_ bends it
        x = u * lerp(1.0, math.sqrt(max(0.0, 1 - v * v * .5)), round_)
        y = v * lerp(1.0, math.sqrt(max(0.0, 1 - u * u * .5)), round_)
        px = x * a + y * b * slant
        py = y * b + curve_ * (x * x) * b
        guess = loc0 + side * px + upv * py
        if project is not None:
            l, nn = surf.cast(guess - V(project).normalized() * .3, project, 1.0)
            if l is None: l, nn = surf.nearest(guess)
        else:
            l, nn = surf.nearest(guess + n0 * .05)
        return l + nn.normalized() * extra, nn.normalized()

    def patch(scale, extra, t, dep):
        grid = []
        for i in range(nv + 1):
            row = []
            for j in range(nu + 1):
                u = (j / nu * 2 - 1) * scale[0]; v = (i / nv * 2 - 1) * scale[1]
                row.append(place(u, v, extra))
            grid.append(row)
        vs = [[bm.verts.new(p) for p, _ in row] for row in grid]
        faces = []
        for i in range(nv):
            for j in range(nu):
                f = bm.faces.new((vs[i][j], vs[i][j + 1], vs[i + 1][j + 1], vs[i + 1][j]))
                faces.append(f)
        # rim: the border pushed back into the surface
        border = [(0, j) for j in range(nu)] + [(i, nu) for i in range(nv)] + [(nv, j) for j in range(nu, 0, -1)] + [(i, 0) for i in range(nv, 0, -1)]
        bvs = [vs[i][j] for i, j in border]
        bns = [grid[i][j][1] for i, j in border]
        inner = [bm.verts.new(v.co - nn * (extra + dep)) for v, nn in zip(bvs, bns)]
        for k in range(len(bvs)):
            k2 = (k + 1) % len(bvs)
            faces.append(bm.faces.new((bvs[k2], bvs[k], inner[k], inner[k2])))
        set_tag(faces, t)
        # outwards: the top along the surface normal
        for f in faces:
            f.normal_update()
        top = faces[:nu * nv]
        flip = sum(f.normal.dot(n0) for f in top) < 0
        if flip:
            for f in faces: f.normal_flip()
        return faces

    out = patch((1, 1), offset, tag, depth)
    if ring is not None:
        w, rt = ring
        patch((1 + w / a, 1 + w / b), offset * .6, rt, depth)
    return out

def strip(bm, surf, pts, width, tag, offset=.002, depth=.006):
    """a thin band lying on a surface through pts (door gaps, trims)"""
    ps = []
    for p in pts:
        l, n = surf.nearest(V(p)); ps.append((l, n.normalized()))
    top, bot = [], []
    for i, (l, n) in enumerate(ps):
        a = ps[max(i - 1, 0)][0]; b = ps[min(i + 1, len(ps) - 1)][0]
        t = (b - a).normalized(); s = t.cross(n).normalized()
        top.append((l + n * offset + s * width / 2, l + n * offset - s * width / 2))
        bot.append((l - n * depth + s * width / 2, l - n * depth - s * width / 2))
    vs = [(bm.verts.new(a), bm.verts.new(b)) for a, b in top]
    vb = [(bm.verts.new(a), bm.verts.new(b)) for a, b in bot]
    faces = []
    for i in range(len(vs) - 1):
        faces.append(bm.faces.new((vs[i][0], vs[i][1], vs[i + 1][1], vs[i + 1][0])))
        faces.append(bm.faces.new((vb[i][0], vs[i][0], vs[i + 1][0], vb[i + 1][0])))
        faces.append(bm.faces.new((vs[i][1], vb[i][1], vb[i + 1][1], vs[i + 1][1])))
    set_tag(faces, tag)
    for f, (l, n) in zip(faces[0::3], ps):
        f.normal_update()
        if f.normal.dot(n) < 0:
            for g in faces: g.normal_flip()
            break
    return faces

# ═════════════════════════ finishing and export ═════════════════════════

CONV = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))   # Unity frame → Blender (FBX -Z forward, Y up: Unity gets it back as authored)
STATS = {}

def finish(name, bm, pivot=(0, 0, 0), sharp=40.0, flat=False, materials=None):
    """turn a built part (Unity frame, pivot in the vehicle's frame) into an exported object"""
    b = bm.copy()
    pv = V(pivot)
    bmesh.ops.translate(b, verts=b.verts, vec=-pv)
    b.transform(CONV)
    bmesh.ops.reverse_faces(b, faces=b.faces)          # the frame change mirrors: turn the faces back out
    bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-5)
    bmesh.ops.triangulate(b, faces=b.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')   # Unity drops n-gons it can't split
    b.faces.ensure_lookup_table()
    def material(tag):
        return materials.get(tag, final_of(tag)) if materials else final_of(tag)
    used = []
    for f in b.faces:
        fn = material(f.material_index)
        if fn not in used: used.append(fn)
    if materials:
        for matname in used:
            if matname not in FINALS: FINALS[matname] = bpy.data.materials.new(matname)
        used.sort()
    else:
        used.sort(key=FINAL_ORDER.index)
    uv = b.loops.layers.uv.new('UVMap')
    col = b.loops.layers.float_color.new('Col')
    for f in b.faces:
        tag = f.material_index
        f.material_index = used.index(material(tag))
        u = uv_of(tag)
        t = TAGS[tag]
        c = (hexcol(ATLAS_HEX[int(t[1:])]) if t[0] == 'A' else hexcol(OUTFIT_HEX[int(t[1:])]) if t[0] == 'O'
             else (0.86, 0.86, 0.83, 1) if t == 'P' else (1, .15, .1, 1) if t == 'GR' else (1, .6, .1, 1))
        for l in f.loops:
            l[uv].uv = u
            l[col] = c
    me = bpy.data.meshes.new(name)
    b.to_mesh(me); b.free()
    for n in used: me.materials.append(FINALS[n])
    if flat:
        me.shade_flat()
    else:
        me.shade_smooth()
        me.set_sharp_from_angle(angle=math.radians(sharp))
    ob = bpy.data.objects.new(name, me)
    ob.location = CONV @ pv
    CTX['export'].objects.link(ob)
    STATS[name] = sum(len(p.vertices) - 2 for p in me.polygons)
    return ob

def marker(name, pos):
    """an empty that tells TrafficBuilder where a joint is"""
    ob = bpy.data.objects.new(name, None)
    ob.location = CONV @ V(pos)
    ob.empty_display_size = .05
    CTX['export'].objects.link(ob)
    return ob

def export(path):
    bpy.ops.object.select_all(action='DESELECT')
    for ob in CTX['export'].objects: ob.select_set(True)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
        apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        use_mesh_modifiers=False, mesh_smooth_type='OFF', colors_type='NONE', use_tspace=False,
        use_custom_props=False, add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False,
        use_metadata=False)

def clear_collection(coll):
    for ob in list(coll.objects):
        drop(ob)

# ═════════════════════════ preview renders ═════════════════════════

def preview(name, outdir, paint=(0.86, 0.86, 0.83, 1)):
    sc = bpy.context.scene
    mat = bpy.data.materials.get('_preview')
    if mat is None:
        mat = bpy.data.materials.new('_preview')
        mat.use_nodes = True
        nt = mat.node_tree
        bsdf = nt.nodes.get('Principled BSDF')
        attr = nt.nodes.new('ShaderNodeAttribute'); attr.attribute_name = 'Col'
        nt.links.new(attr.outputs['Color'], bsdf.inputs['Base Color'])
        bsdf.inputs['Roughness'].default_value = .45
    objs = [o for o in CTX['export'].objects if o.type == 'MESH' and not o.name.endswith('_Far')]
    far = [o for o in CTX['export'].objects if o.type == 'MESH' and o.name.endswith('_Far')]
    saved = {}
    for o in objs + far:
        saved[o.name] = list(o.data.materials)
        for i in range(len(o.data.materials)): o.data.materials[i] = mat
    # paint colour in the preview
    for o in objs + far:
        me = o.data
        lay = me.color_attributes.get('Col')
        for poly in me.polygons:
            if saved[o.name][poly.material_index].name == 'Paint':
                for li in poly.loop_indices: lay.data[li].color = paint
    cam_d = bpy.data.cameras.new('_cam'); cam_d.lens = 70
    cam = bpy.data.objects.new('_cam', cam_d); CTX['scratch'].objects.link(cam); sc.camera = cam
    sun = bpy.data.objects.new('_sun', bpy.data.lights.new('_sun', 'SUN')); CTX['scratch'].objects.link(sun)
    sun.data.energy = 3.5; sun.rotation_euler = (math.radians(40), 0, math.radians(30)); sun.data.angle = math.radians(3)
    bpy.ops.mesh.primitive_plane_add(size=30)
    ground = bpy.context.active_object
    for c in ground.users_collection: c.objects.unlink(ground)
    CTX['scratch'].objects.link(ground)
    gm = bpy.data.materials.new('_ground'); gm.use_nodes = True
    gm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.35, .37, .4, 1)
    ground.data.materials.append(gm)
    world = sc.world or bpy.data.worlds.new('w'); sc.world = world
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs['Color'].default_value = (.55, .65, .78, 1)
    world.node_tree.nodes['Background'].inputs['Strength'].default_value = .55
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.resolution_x, sc.render.resolution_y = 900, 640
    # framing: all near objects
    pts = [o.matrix_world @ V(v) for o in objs for v in o.bound_box]
    lo = V(min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts))
    hi = V(max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts))
    ctr = (lo + hi) / 2; size = (hi - lo).length
    views = [('front', V(-.75, -1.0, .45), 1.0, .5), ('rear', V(.8, 1.0, .35), 1.0, .5), ('side', V(-1, 0, .12), 1.0, .5),
             ('close', V(-.6, -1.0, .25), .42, .78), ('nose', V(-.3, -1.0, .2), .55, .35)]
    for o in far: o.hide_render = True
    for vname, d, k, aim in views:
        d = V((-d.x, -d.y, d.z)).normalized()   # the views are written for the model's front towards Blender's -y
        tgt = V(ctr.x, ctr.y, lo.z + (hi.z - lo.z) * aim)
        cam.location = tgt + d * size * 3.3 * k
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(outdir, f'{name}_{vname}.png')
        bpy.ops.render.render(write_still=True)
    # far LOD alone, from the front
    if far:
        for o in objs: o.hide_render = True
        for o in far: o.hide_render = False
        d = views[0][1]
        d = V((-d.x, -d.y, d.z)).normalized()
        cam.location = ctr + d * size * 3.3
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(outdir, f'{name}_far.png')
        bpy.ops.render.render(write_still=True)
        for o in objs: o.hide_render = False
    for o in objs + far:
        for i, m in enumerate(saved[o.name]): o.data.materials[i] = m
    drop(cam); bpy.data.objects.remove(sun); drop(ground)
