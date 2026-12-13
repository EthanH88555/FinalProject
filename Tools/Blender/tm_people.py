"""
People for traffic_models.py: pedestrians and the riders on the two-wheelers.

About 1.70 m with hair. Standing, the hip centre is at y .90 (Pedestrian.HipHeight). The body is made with the Skin
modifier round a skeleton (torso, arms and legs as pieces that overlap at the shoulders and hips, so each can turn
about its joint) and subdivided; the head is a shaped sphere with a face, hair or a helmet. Clothes are cells of the
outfit palette, so TrafficSystem can dress each person differently.
"""
from tm_core import *

UPPER_ARM, FOREARM = .285, .235

def chain_param(points):
    """cumulative lengths along a polyline"""
    out = [0.0]
    for a, b in zip(points, points[1:]): out.append(out[-1] + (V(b) - V(a)).length)
    return out

def along(points, p):
    """distance along the polyline to the point of it nearest p"""
    best, bt = 1e9, 0.0
    cum = chain_param(points)
    for i, (a, b) in enumerate(zip(points, points[1:])):
        a, b = V(a), V(b); ab = b - a
        t = max(0.0, min(1.0, (p - a).dot(ab) / max(ab.length_squared, 1e-9)))
        d = (a + ab * t - p).length
        if d < best: best, bt = d, cum[i] + t * ab.length
    return bt

def tag_faces(bm, fn):
    for f in bm.faces: f.material_index = fn(f.calc_center_median())

def cage(points, radii, n=8):
    """a closed tube cage through points with elliptical rings (radii: (sideways, front-back) per point)"""
    bm = bmesh.new()
    tube(bm, points, [r[0] for r in radii], 0, n, caps=True, ry=[r[1] for r in radii], twist_ref=V(1, 0, 0))
    return bm

def limb(points, radii, tags_at, levels):
    """a tube round a chain of joints, subdivided; tags_at: [(length along the chain where this tag starts, tag)]"""
    # Support the caps under Catmull-Clark subdivision. Without these rings
    # a long terminal segment shrinks away from its wrist or ankle pivot.
    if levels:
        points = [V(p) for p in points]
        points = [points[0], points[0].lerp(points[1],.12), *points[1:-1],
                  points[-1].lerp(points[-2],.10), points[-1]]
        radii = [radii[0], *radii, radii[-1]]
    c = cage(points, radii)
    def pick(p):
        s = along(points, p); t = tags_at[0][1]
        for start, tg in tags_at:
            if s >= start: t = tg
        return t
    tag_faces(c, pick)
    out = subdivide(c, levels); c.free()
    return out

def elbow_point(s, w, a, b, hint):
    """the middle joint of a two-bone limb from s to w (bones a, b), bending towards hint"""
    d = w - s; ln = max(abs(a - b) + 1e-3, min(d.length, (a + b) * .999))
    dn = d.normalized()
    cos_a = max(-1.0, min(1.0, (a * a + ln * ln - b * b) / (2 * a * ln)))
    h = V(hint); bend = (h - dn * h.dot(dn)).normalized()
    return s + dn * (a * cos_a) + bend * (a * math.sqrt(max(0.0, 1 - cos_a * cos_a)))

class Pose:
    """Where a person's joints are. hip: the pelvis centre; lean: the torso's forward lean (degrees) about it;
    hands: {side: grip point} for riders (side -1 left, +1 right), hanging when absent; legs: 'stand', None (a
    cyclist's legs are separate parts) or {side: (hip joint, knee, ankle)}; top: 'hair' or 'helmet'."""
    def __init__(self, hip=(0, .90, 0), lean=0.0, head_tilt=0.0, hands=None, legs='stand', top='hair'):
        self.hip = V(hip); self.lean = lean; self.head_tilt = head_tilt
        self.hands = hands or {}; self.legs = legs; self.top = top

    def T(self, off):
        """a point of the torso given as an offset from the hip centre (standing), leaned forward"""
        return self.hip + (rot_x(self.lean) @ V(off))

# the torso: rings at offsets from the hip centre with radii (sideways, front-back)
TORSO = [
    ((0, -.105, -.010), (.150, .092)),
    ((0, .000, -.015), (.170, .106)),
    ((0, .060, -.012), (.153, .098)),     # top of the trousers
    ((0, .068, -.010), (.161, .104)),     # the shirt's hem, over them
    ((0, .150, -.004), (.146, .094)),
    ((0, .300, .012), (.158, .104)),
    ((0, .400, .006), (.166, .098)),
    ((0, .462, -.006), (.174, .084)),     # shoulders
    ((0, .512, -.008), (.128, .068)),
    ((0, .540, -.006), (.056, .054)),     # neck
    ((0, .612, .006), (.052, .052)),
]
SHOULDER = V(.172, .466, -.008)
HEAD_C = V(0, .690, .020)

def head_mesh(levels, low=False):
    """a head (its centre at the origin) shaped from a sphere; low: fewer segments (far away)"""
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=8 if low else 12, v_segments=7 if low else 10, radius=1.0)
    for v in bm.verts:
        x, y, z = v.co
        if y < 0:   # jaw and chin narrower, the chin a little forward
            k = (-y) ** 1.6
            x *= 1 - .30 * k
            z = z * (1 - .18 * k) + .10 * k * max(0.0, z + .3)
        if z < 0 and y > -.3: z *= 1.05      # the back of the skull
        if z > .55: z = .55 + (z - .55) * .75  # a flatter face
        v.co = V(x * .083, y * .110, z * .099)
    set_tag(bm.faces, O(SKIN))
    out = subdivide(bm, levels); bm.free()
    return out

def face_details(bm, head, centre, m, top, fine):
    """eyes, brows, nose and ears on a head (head: its mesh round the origin; centre, m: where it is)"""
    surf = Surface(head)
    M = Matrix.Translation(centre) @ m
    def on(x, y, back=.002):
        loc, n = surf.cast(V(x, y, .3), V(0, 0, -1), 1.0)
        return loc - n.normalized() * back
    for s in (-1, 1):
        e = on(s * .031, .012, .003)
        ellipsoid(bm, M @ e, (.010, .005, .0055), O(VISOR), m @ rot_y(s * 12), 8 if fine else 5, 6 if fine else 3)
        if not fine: continue
        if top == 'hair':
            b = on(s * .032, .036, -.001)
            rbox(bm, M @ b, (.017, .0035, .005), .003, O(HAIR), m @ rot_z(s * -8) @ rot_y(s * 12), 1)
        ellipsoid(bm, M @ V(s * .082, -.004, -.006), (.011, .025, .018), O(SKIN), m @ rot_y(s * 15), 6, 5)
    if fine:
        # Subtle lip line following the lower face.
        tube(bm, [M @ on(x, -.044 + abs(x)*.13, -.0008) for x in (-.018,0,.018)], .0017, O(HAIR), 5)
        n = on(0, -.014, -.006)
        ellipsoid(bm, M @ n, (.011, .019, .014), O(SKIN), m @ rot_x(15), 6, 5)

def bisected(src, scale, offset, front, back, keep_up=V(0, 1, 0)):
    """a scaled copy of a head, cut by the plane through front and back (both on x = 0); keeps the top / back"""
    bm = src.copy()
    bm.transform(Matrix.Translation(V(offset)) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1)))
    d = V(front) - V(back)
    n = d.cross(V(1, 0, 0)).normalized()
    if n.dot(keep_up) < 0: n = -n
    bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces), dist=1e-5,
                           plane_co=V(front), plane_no=n, clear_inner=True)
    return bm

def shell(bm, thickness, tag):
    """thicken an open surface inwards (Solidify)"""
    set_tag(bm.faces, tag)
    ob = to_object(bm, '_shell')
    md = ob.modifiers.new('s', 'SOLIDIFY')
    md.thickness = thickness; md.offset = -1.0; md.use_rim = True; md.use_even_offset = True
    out = evaluate(ob); drop(ob)
    return out

def hair_short(head):
    hb = bisected(head, (1.075, 1.06, 1.075), (0, .006, -.004), (0, .042, .10), (0, -.078, -.10))
    out = shell(hb, .012, O(HAIR)); hb.free()
    return out

def hair_long(levels):
    """long hair over the back and beside the face (head frame), down to the shoulders"""
    rows = [  # y, half width, depth behind, centre z, thickness
        (.08, .076, .090, -.005, .022),
        (.0, .104, .114, -.004, .026),
        (-.08, .108, .110, -.008, .026),
        (-.15, .110, .100, -.020, .022),
        (-.235, .114, .104, -.040, .020),
        (-.31, .108, .100, -.050, .016),
    ]
    rings = []
    for (y, hw, d, zc, t) in rows:
        outer, inner = [], []
        for k in range(9):
            th = math.radians(-105 + 210 * k / 8)
            outer.append(V(hw * math.sin(th), y, zc - d * math.cos(th)))
            inner.append(V((hw - t) * math.sin(th), y, zc - (d - t) * math.cos(th)))
        rings.append(outer + list(reversed(inner)))
    bm = bmesh.new()
    loft(bm, rings, lambda i, j: O(HAIR))
    out = subdivide(bm, levels); bm.free()
    return out

def helmet(head, fine):
    """a three-quarter helmet with a short peak and straps (head frame)"""
    hb = bisected(head, (1.27, 1.2, 1.22), (0, .026, -.008), (0, .052, .13), (0, -.115, -.13))
    out = shell(hb, .022, O(HELMET)); hb.free()
    ellipsoid(out, (0, .064, .118), (.082, .011, .045), O(VISOR), rot_x(18), 12 if fine else 6, 6 if fine else 3)
    if fine:
        for s in (-1, 1):
            tube(out, [V(s * .086, -.055, .0), V(s * .05, -.112, .04), V(0, -.125, .05)], .004, O(VISOR), 4, caps=False)
    return out

def hand(bm, wrist, direction, side, levels, grip=False):
    """a mitten hand from the wrist along direction (a fist round a grip for riders)"""
    d = V(direction).normalized()
    m = from_to(V(0, -1, 0), d)
    tmp = bmesh.new()
    seg = 2 if levels > 0 else 0
    ellipsoid(tmp, (0,0,0), (.024,.032,.024), O(SKIN), seg=8, rings=5)
    if grip:
        ellipsoid(tmp, (0,-.043,.003), (.029,.054,.039), O(SKIN), seg=10, rings=6)
        if levels:
            for i in range(4):
                ellipsoid(tmp, (.011,-.077,-.025+i*.018), (.023,.022,.011), O(SKIN), seg=7,rings=4)
    else:
        rbox(tmp, (0, -.05, .006), (.016, .048, .038), .014, O(SKIN), None, seg)
        if levels > 0: ellipsoid(tmp, (-side * .004, -.028, .042), (.011, .026, .012), O(SKIN), rot_x(-25), 8, 6)
    out = tmp.copy()
    tmp.free()
    add_bm(bm, out, Matrix.Translation(V(wrist)) @ m)
    out.free()

def shoe(bm, ankle, fwd, levels):
    """a sneaker under the ankle, pointing along fwd (flat on the ground when fwd is level)"""
    m = look_rot(V(fwd))
    if levels <= 0:   # far away: a rounded block and the sole
        up = bmesh.new()
        rbox(up, (0, .045, .05), (.045, .038, .115), .025, O(SHOES), None, 1)
        rbox(up, (0, .006, .055), (.046, .006, .12), 0, O(VISOR), None, 0)
        add_bm(bm, up, Matrix.Translation(V(ankle) - (m @ V(0, .105, -.02))) @ m)
        up.free()
        return
    tmp = bmesh.new()
    rings = []
    for z, hw, top in [(-.075, .033, .08), (-.045, .040, .10), (.015, .045, .085), (.09, .045, .064), (.135, .040, .052), (.163, .026, .04)]:
        rings.append([V(x, y + .012, z + .02) for x, y in superellipse(0, top / 2 - .004, hw, top / 2, 10, 2.8)])
    loft(tmp, rings, lambda i, j: O(SHOES))
    for i in range(3):
        tube(tmp, [(-.027,.091-i*.006,.029+i*.021),(.027,.091-i*.006,.034+i*.021)], .003, O(BAG), 5)
    up = tmp
    rbox(up, (0, .008, .063), (.046, .008, .124), .006, O(VISOR), None, 1)
    add_bm(bm, up, Matrix.Translation(V(ankle) - (m @ V(0, .105, -.02))) @ m)
    up.free()

def person(pose, levels, fine):
    """bmeshes of a person in pose (Unity frame): 'torso' (with the head), 'armL', 'armR' and, with legs,
    'legL', 'legR'; 'j_…' entries give the joints (shoulder, elbow) / (hip, knee); 'head' the head mesh and place"""
    parts = {}
    pts = [pose.T(o) for o, r in TORSO]
    rad = [r for o, r in TORSO]
    cum = chain_param(pts)
    torso = limb(pts, rad, [(0, O(PANTS)), (lerp(cum[2], cum[3], .25), O(SHIRT)), (lerp(cum[8], cum[9], .75), O(SKIN))], levels)

    # A campus day pack, built in torso space so the straps follow a cyclist's lean.
    if pose.top == 'hair':
        pack = bmesh.new()
        rbox(pack, (0,.292,-.144), (.135,.189,.074), .056, O(BAG), seg=3 if fine else 1)
        if fine:
            rbox(pack,(0,.234,-.22),(.108,.084,.024),.021,O(PANTS))
            tube(pack,[(-.087,.283,-.244),(0,.286,-.246),(.087,.283,-.244)],.005,O(VISOR),5)
            tube(pack,[(-.045,.47,-.134),(-.039,.501,-.15),(.039,.501,-.15),(.045,.47,-.134)],.008,O(BAG),6,sub=2)
        for side in (-1,1):
            strap=[(side*x,y,z) for x,y,z in [(.089,.395,-.17),(.103,.51,-.06),(.109,.498,.037),(.113,.414,.066),(.122,.289,.066),(.148,.21,-.046),(.108,.158,-.142)]]
            tube(pack,strap,.019,O(BAG),6,ry=.007,twist_ref=V(1,0,0),sub=2 if fine else 1)
        add_bm(torso,pack,Matrix.Translation(pose.hip) @ rot_x(pose.lean))
        pack.free()
    if fine:
        # Collar and hem stitching.
        for y,rx,rz in [(.521,.084,.065),(.086,.152,.101)]:
            tube(torso,[pose.T((rx*math.cos(i*.31416),y,rz*math.sin(i*.31416)-.008)) for i in range(21)],.005,O(PANTS),5)
    head = head_mesh(levels, low=levels <= 0)
    hm = rot_x(pose.lean * .25 + pose.head_tilt)
    hc = pose.T(HEAD_C)
    add_bm(torso, head, Matrix.Translation(hc) @ hm)
    face_details(torso, head, hc, hm, pose.top, fine)
    coarse = head_mesh(0) if levels > 0 else head.copy()   # hair / helmet shells: a lighter head is enough under them
    hb = helmet(coarse, fine) if pose.top == 'helmet' else hair_short(coarse)
    coarse.free()
    add_bm(torso, hb, Matrix.Translation(hc) @ hm); hb.free()
    parts['torso'] = torso
    parts['head'] = (head, hc, hm)

    for s, key in ((-1, 'armL'), (1, 'armR')):
        sh = pose.T(V(s * SHOULDER.x, SHOULDER.y, SHOULDER.z))
        grip = pose.hands.get(s)
        if grip is None:
            el = sh + V(s * .022, -.278, -.010)
            wr = el + V(s * .004, -.229, .030)
        else:
            gp = V(grip)
            wr = gp + (sh - gp).normalized() * .07
            el = elbow_point(sh, wr, UPPER_ARM, FOREARM, V(s * .6, -1, -.3))
        top = sh + (sh - el).normalized() * .035
        pa = [top, sh, sh.lerp(el, .2), sh.lerp(el, .46), sh.lerp(el, .5), el, wr]
        ra = [(.026, .03), (.046, .05), (.050, .052), (.048, .050), (.040, .042), (.036, .038), (.027, .025)]
        ca = chain_param(pa)
        arm = limb(pa, ra, [(0, O(SHIRT)), (lerp(ca[3], ca[4], .75), O(SKIN))], levels)
        if grip is None:
            hand(arm, wr, (wr - el).normalized() * .3 + V(0, -1, 0), s, levels)
        else:
            hand(arm, wr, (V(grip) - wr).normalized(), s, levels, grip=True)
        if fine:
            tube(arm,[sh.lerp(el,.395),sh.lerp(el,.462)],.049,O(PANTS),10)
        parts[key] = arm
        parts['j_' + key] = (sh, el)

    if pose.legs is not None:
        for s, key in ((-1, 'legL'), (1, 'legR')):
            if pose.legs == 'stand':
                hj, kn, an = V(s * .094, .885, -.012), V(s * .096, .475, .002), V(s * .097, .105, -.022)
                fwd = V(0, 0, 1)
            else:
                hj, kn, an = [V(p) for p in pose.legs[s]]
                fwd = V(0, -.2, 1)
            calf = kn.lerp(an, .32) + (an - kn).cross(V(1, 0, 0)).normalized() * .012
            leg = limb([hj + V(0,.036,0), hj.lerp(kn,.34), kn, calf, kn.lerp(an,.87), an],
                       [(.077,.085),(.081,.089),(.053,.055),(.059,.063),(.039,.043),(.042,.043)], [(0, O(PANTS))], levels)
            tube(leg,[an+V(0,.04,0),an-V(0,.046,0)],.037,O(PANTS),8)
            shoe(leg, an, fwd, levels)
            parts[key] = leg
            parts['j_' + key] = (hj, kn)
    return parts

def merge_parts(parts, keys):
    out = bmesh.new()
    for k in keys:
        if k in parts: add_bm(out, parts[k])
    return out

def free_parts(parts):
    for k, v in parts.items():
        if isinstance(v, bmesh.types.BMesh): v.free()
    if 'head' in parts: parts['head'][0].free()

def bike_leg_parts(levels, thigh_len=.43, shin_len=.415):
    """a cyclist's leg as two rigid parts hanging straight down: the thigh (pivot at the hip, origin) and the shin
    without its independently pivoted shoe (pivot at the knee, origin). TrafficVehicle bends them so the foot stays on the pedal."""
    thigh = limb([V(0,.054,0),V(0,-.092,.005),V(0,-.315,0),V(0,-thigh_len,0)],
                 [(.066,.077),(.079,.088),(.063,.069),(.056,.059)], [(0,O(PANTS))], levels)
    an = V(0,-shin_len-.026,0)
    shin = limb([V(0,0,0),V(0,-.124,-.012),V(0,-.335,0),an],
                [(.055,.06),(.056,.062),(.039,.04),(.041,.043)],[(0,O(PANTS))],levels)
    ellipsoid(shin,(0,0,0),(.056,.059,.06),O(PANTS),seg=10 if levels else 6,rings=6 if levels else 4)
    return thigh, shin

def build_pedestrian():
    for far in (False, True):
        lv = 0 if far else 1
        parts = person(Pose(), lv, not far)
        sfx = '_Far' if far else ''
        finish('Torso' + sfx, parts['torso'])
        for k, n in (('legL', 'LegL'), ('legR', 'LegR'), ('armL', 'ArmL'), ('armR', 'ArmR')):
            finish(n + sfx, parts[k])
        head, hc, hm = parts['head']
        hl = hair_long(lv)
        hl.transform(Matrix.Translation(hc) @ hm)
        finish('HairLong' + sfx, hl); hl.free()
        if not far:
            for k, n in (('j_legL', 'L'), ('j_legR', 'R')):
                marker('Joint_Hip' + n, parts[k][0]); marker('Joint_Knee' + n, parts[k][1])
            for k, n in (('j_armL', 'L'), ('j_armR', 'R')):
                marker('Joint_Shoulder' + n, parts[k][0]); marker('Joint_Elbow' + n, parts[k][1])
        free_parts(parts)
