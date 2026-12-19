# "인간 실격" 기계실 소품 11종 + 보관소 소품 3종을 만들어 fbx/<이름>.fbx, renders/<이름>.png, README.md 로 저장하고,
# 임시 기계실·보관소 조합 그림 renders/_mechroom*.png, _archive.png 를 그린다.
#
#   /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_mech.py
#   ... --python make_mech.py -- --only Tank,Drum    (일부 모델만, README·조합 그림은 쓰지 않는다)
#   ... --python make_mech.py -- --rooms             (모델은 두고 조합 그림만 다시)
#
# 도우미·내보내기·다시 불러오기 확인은 ../office/make_office.py(← ../set/make_set.py)와 같다.
# 모델은 "게임 좌표"(x = 오른쪽, y = 위, z = 정면)로 짓고 Blender 로 넘길 때 (x, y, z) -> (x, -z, y).

import bpy
import bmesh
import datetime
import hashlib
import math
import os
import sys
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
FBX_DIR = os.path.join(HERE, "fbx")
RENDER_DIR = os.path.join(HERE, "renders")
README = os.path.join(HERE, "README.md")

SLOTS = ("Body", "Trim", "Dark", "Emissive", "Glass", "Screen", "Warn", "Accent", "Paper")
SLOT_COLOR = {   # 확인용 그림에만 쓰는 색(선형). Unity 에서는 재질을 새로 입힌다.
    "Body": (0.16, 0.17, 0.19),
    "Trim": (0.46, 0.48, 0.51),
    "Dark": (0.018, 0.019, 0.022),
    "Emissive": (0.40, 0.88, 0.92),
    "Glass": (0.28, 0.40, 0.46),
    "Screen": (0.012, 0.016, 0.022),
    "Warn": (0.80, 0.62, 0.10),
    "Accent": (0.0242, 0.0423, 0.107),    # #2B3A5C
    "Paper": (0.693, 0.672, 0.604),       # #D9D6CC
}
BEVEL_ANGLE = 50.0
SMOOTH_ANGLE = 50.0

I4 = Matrix.Identity(4)
C = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))   # 게임 -> Blender
CI = C.inverted()


def T(x, y, z):
    return Matrix.Translation(Vector((x, y, z)))


def RX(d):
    return Matrix.Rotation(math.radians(d), 4, 'X')


def RY(d):
    return Matrix.Rotation(math.radians(d), 4, 'Y')


def RZ(d):
    return Matrix.Rotation(math.radians(d), 4, 'Z')


def S(x, y, z):
    return Matrix.Diagonal((x, y, z, 1.0))


def mi(slot):
    return SLOTS.index(slot)


# ====================================================================
# 도형 조각 (게임 좌표, bmesh 에 바로 쌓는다) - 선례와 같은 도우미
# ====================================================================
class Piece:
    def __init__(self, bm, M):
        self.bm, self.M = bm, M

    def __enter__(self):
        self.old_v = set(self.bm.verts)
        self.old_f = set(self.bm.faces)
        return self

    def faces(self):
        return [f for f in self.bm.faces if f not in self.old_f]

    def __exit__(self, *a):
        vs = [v for v in self.bm.verts if v not in self.old_v]
        if vs and self.M is not None:
            bmesh.ops.transform(self.bm, matrix=self.M, verts=vs)


def set_slot(faces, slot):
    for f in faces:
        f.material_index = mi(slot)


def box(bm, sx, sy, sz, M=I4, slot="Body"):
    with Piece(bm, M) as p:
        bmesh.ops.create_cube(bm, size=1.0, matrix=S(sx, sy, sz))
        set_slot(p.faces(), slot)


def bx(bm, x0, x1, y0, y1, z0, z1, slot="Body", M=I4):
    box(bm, x1 - x0, y1 - y0, z1 - z0, M @ T((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), slot)


def cyl(bm, r, h, segs, M=I4, slot="Body", axis='Y', r2=None, rot=0.0):
    A = {'Y': RX(-90), 'Z': I4, 'X': RY(90)}[axis]
    with Piece(bm, M @ A @ RZ(rot)) as p:
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                              radius1=r, radius2=r if r2 is None else r2, depth=h)
        set_slot(p.faces(), slot)


def screw(bm, x, y, z, M=I4, r=0.0045, slot="Trim", axis='Z'):
    off = {'Z': (0, 0, 0.001), 'Y': (0, 0.001, 0), 'X': (0.001, 0, 0)}[axis]
    cyl(bm, r, 0.002, 6, M @ T(x + off[0], y + off[1], z + off[2]), slot, axis, rot=30.0)


def box_recess(bm, sx, sy, sz, rect, M=I4, slot="Body"):
    cx, cy, w, h, depth, inner = rect
    X, Y, Z = sx / 2, sy / 2, sz / 2
    with Piece(bm, M):
        def ring(pts, z):
            return [bm.verts.new((x, y, z)) for x, y in pts]
        outer = [(-X, -Y), (X, -Y), (X, Y), (-X, Y)]
        hole = [(cx - w / 2, cy - h / 2), (cx + w / 2, cy - h / 2), (cx + w / 2, cy + h / 2), (cx - w / 2, cy + h / 2)]
        back, front, lip, floor = ring(outer, -Z), ring(outer, Z), ring(hole, Z), ring(hole, Z - depth)
        faces = [bm.faces.new(list(reversed(back)))]
        for k in range(4):
            j = (k + 1) % 4
            faces.append(bm.faces.new((back[k], back[j], front[j], front[k])))
            faces.append(bm.faces.new((front[k], front[j], lip[j], lip[k])))
            faces.append(bm.faces.new((lip[k], lip[j], floor[j], floor[k])))
        set_slot(faces, slot)
        set_slot([bm.faces.new(floor)], inner)


def prism(bm, pts, z0, z1, M=I4, slot="Body"):
    with Piece(bm, M) as p:
        lo = [bm.verts.new((x, y, z0)) for x, y in pts]
        hi = [bm.verts.new((x, y, z1)) for x, y in pts]
        bm.faces.new(list(reversed(lo)))
        bm.faces.new(hi)
        n = len(pts)
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
        set_slot(p.faces(), slot)


def rect_ring(bm, wo, ho, wi, hi, z0, z1, M=I4, slot="Trim"):
    with Piece(bm, M) as p:
        def loop(w, h, z):
            return [bm.verts.new((sx * w / 2, sy * h / 2, z)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        loops = [loop(wo, ho, z0), loop(wo, ho, z1), loop(wi, hi, z1), loop(wi, hi, z0)]
        for i in range(4):
            A, B = loops[i], loops[(i + 1) % 4]
            for k in range(4):
                bm.faces.new((A[k], A[(k + 1) % 4], B[(k + 1) % 4], B[k]))
        set_slot(p.faces(), slot)


def tube(bm, ro, ri, h, segs, M=I4, slot="Trim"):
    """y 방향 둥근 고리(바닥 y=0, 위 y=h)."""
    with Piece(bm, M) as p:
        def loop(r, y):
            return [bm.verts.new((r * math.cos(2 * math.pi * k / segs), y, -r * math.sin(2 * math.pi * k / segs)))
                    for k in range(segs)]
        loops = [loop(ro, 0.0), loop(ro, h), loop(ri, h), loop(ri, 0.0)]
        for i in range(4):
            A, B = loops[i], loops[(i + 1) % 4]
            for k in range(segs):
                bm.faces.new((A[k], A[(k + 1) % segs], B[(k + 1) % segs], B[k]))
        set_slot(p.faces(), slot)


# ---- 이번에 더한 도우미 ----
def _along(p0, p1):
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    q = Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
    return T(*((p0 + p1) / 2)) @ q, d.length


def beam(bm, p0, p1, w, h, slot="Body", M=I4):
    """p0 -> p1 로 뻗은 각재(단면 w x h)."""
    A, L = _along(p0, p1)
    box(bm, w, h, L, M @ A, slot)


def rod(bm, p0, p1, r, segs=8, slot="Body", M=I4):
    A, L = _along(p0, p1)
    cyl(bm, r, L, segs, M @ A, slot, 'Z')


def arc_pts(r, cx, cy, a0, a1, n):
    return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * k / n)),
             cy + r * math.sin(math.radians(a0 + (a1 - a0) * k / n))) for k in range(n + 1)]


def arch_u(ri, ro, yc, n=16, y0=0.0):
    """윗변이 반원인 U 자 테(바닥 y0 에서 열림). xy 평면 단순 다각형."""
    return [(-ro, y0)] + arc_pts(ro, 0, yc, 180, 0, n) + [(ro, y0), (ri, y0)] + arc_pts(ri, 0, yc, 0, 180, n) + [(-ri, y0)]


def arch_hole(r, yc, n=16):
    return [(-r, 0.0)] + arc_pts(r, 0, yc, 180, 0, n) + [(r, 0.0)]


def c_profile(ri, ro, cx, cy, a0, a1, n):
    """반원 차양 단면(xy). a0..a1 도."""
    return arc_pts(ro, cx, cy, a0, a1, n) + arc_pts(ri, cx, cy, a1, a0, n)


# ====================================================================
# 조각 -> 메쉬 -> 오브젝트
# ====================================================================
SC = None
MATS = {}
BROKEN = []


def _link(ob):
    SC.collection.objects.link(ob)


def _bm_to_mesh(build, name):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    build(bm)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    for sl in SLOTS:
        me.materials.append(MATS[sl])
    return me


def part(build, bevel=0.0, segs=2, cut=None, cut_first=False, angle=BEVEL_ANGLE):
    me = _bm_to_mesh(build, "_part")
    if bevel <= 0 and cut is None:
        return me
    ob = bpy.data.objects.new("_part", me)
    _link(ob)
    cutter = None
    if cut is not None:
        cme = _bm_to_mesh(cut, "_cut")
        cutter = bpy.data.objects.new("_cut", cme)
        _link(cutter)
        cutter.hide_render = True

    def add_bool():
        m = ob.modifiers.new("Cut", 'BOOLEAN')
        m.operation = 'DIFFERENCE'
        m.solver = 'EXACT'
        m.object = cutter
        m.material_mode = 'INDEX'
        m.use_self = True
        m.use_hole_tolerant = True

    if cutter and cut_first:
        add_bool()
    if bevel > 0:
        m = ob.modifiers.new("Bevel", 'BEVEL')
        m.width = bevel
        m.segments = segs
        m.limit_method = 'ANGLE'
        m.angle_limit = math.radians(angle)
        m.use_clamp_overlap = True
        m.harden_normals = False
    if cutter and not cut_first:
        add_bool()
    dg = bpy.context.evaluated_depsgraph_get()
    out = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))

    def bounds(m):
        if not len(m.vertices):
            return None
        return [(min(v.co[i] for v in m.vertices), max(v.co[i] for v in m.vertices)) for i in range(3)]
    b0, b1 = bounds(me), bounds(out)
    if b1 is None or any(b1[i][0] < b0[i][0] - 0.002 or b1[i][1] > b0[i][1] + 0.002 for i in range(3)) \
            or len(out.polygons) < len(me.polygons) * 0.5:
        print(f"[set] WARNING part broke: in {b0} out {b1} faces {len(me.polygons)}->{len(out.polygons)}")
        BROKEN.append((b0, b1))
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    if cutter:
        cme = cutter.data
        bpy.data.objects.remove(cutter)
        bpy.data.meshes.remove(cme)
    return out


def get_mats():
    for s in SLOTS:
        m = bpy.data.materials.get(s) or bpy.data.materials.new(s)
        m.diffuse_color = (*SLOT_COLOR[s], 1.0)
        m.metallic = 0.6 if s == "Trim" else 0.1
        m.roughness = 0.45
        MATS[s] = m


def _parent_world(parent):
    bpy.context.view_layer.update()
    return parent.matrix_world.copy()


def make_object(name, parts, pivot=(0.0, 0.0, 0.0), parent=None):
    """parts 를 하나로 합쳐 오브젝트로. pivot(게임 좌표)이 오브젝트 원점. 부모가 원점이 아니어도 맞게 둔다."""
    bm = bmesh.new()
    for me in parts:
        bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='EAR_CLIP')
    bmesh.ops.translate(bm, verts=bm.verts, vec=-Vector(pivot))
    bmesh.ops.transform(bm, matrix=C, verts=bm.verts)
    used = sorted({f.material_index for f in bm.faces})
    remap = {old: new for new, old in enumerate(used)}
    lim = math.radians(SMOOTH_ANGLE)
    for f in bm.faces:
        f.material_index = remap[f.material_index]
        f.smooth = True
    for e in bm.edges:
        e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(math.pi) < lim
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for old in used:
        me.materials.append(MATS[SLOTS[old]])
    ob = bpy.data.objects.new(name, me)
    _link(ob)
    wn = ob.modifiers.new("WN", 'WEIGHTED_NORMAL')
    wn.mode = 'FACE_AREA'
    wn.weight = 50
    wn.keep_sharp = True
    dg = bpy.context.evaluated_depsgraph_get()
    me2 = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    ob.modifiers.clear()
    ob.data = me2
    bpy.data.meshes.remove(me)
    me2.name = name
    world = T(*(C @ Vector(pivot)))
    if parent is not None:
        ob.parent = parent
        ob.matrix_basis = _parent_world(parent).inverted() @ world
    else:
        ob.matrix_basis = world
    return ob


def make_empty(name, pos, R=I4, parent=None):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'ARROWS'
    e.empty_display_size = 0.06
    _link(e)
    world = C @ T(*pos) @ R @ CI
    if parent is not None:
        e.parent = parent
        e.matrix_basis = _parent_world(parent).inverted() @ world
    else:
        e.matrix_basis = world
    return e




# ====================================================================
# 사무 소품용 도우미
# ====================================================================
def rrect_pts(w, h, r, n=6, cx=0.0, cy=0.0):
    """둥근 직사각형 둘레(반시계)."""
    r = min(r, w / 2 - 1e-4, h / 2 - 1e-4)
    pts = []
    for ax, ay, a0 in ((w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, 90), (-w / 2 + r, -h / 2 + r, 180), (w / 2 - r, -h / 2 + r, 270)):
        for k in range(n + 1):
            a = math.radians(a0 + 90 * k / n)
            pts.append((cx + ax + r * math.cos(a), cy + ay + r * math.sin(a)))
    return pts


def u_band_pts(W, H, t, R, n=8):
    """옆판-윗판-옆판이 큰 반지름으로 이어진 띠의 정면 단면(바닥이 열림)."""
    ri = R - t
    o = [(-W / 2, 0.0)] + arc_pts(R, -W / 2 + R, H - R, 180, 90, n) + arc_pts(R, W / 2 - R, H - R, 90, 0, n) + [(W / 2, 0.0)]
    i = [(W / 2 - t, 0.0)] + arc_pts(ri, W / 2 - R, H - R, 0, 90, n) + arc_pts(ri, -W / 2 + R, H - R, 90, 180, n) + [(-W / 2 + t, 0.0)]
    return o + i


def band_inner_pts(W, H, t, R, y0, n=8):
    """띠 안쪽 면을 따르는 판(뒤판)의 단면."""
    ri = R - t
    return [(-W / 2 + t, y0), (W / 2 - t, y0)] + arc_pts(ri, W / 2 - R, H - R, 0, 90, n) + arc_pts(ri, -W / 2 + R, H - R, 90, 180, n)


def slab_plan(bm, pts_xz, y0, y1, slot="Body", M=I4):
    """위에서 본 모양(x, z)을 y0..y1 두께로."""
    prism(bm, pts_xz, -y1, -y0, M @ RX(90), slot)


def slab_side(bm, pts_zy, x0, x1, slot="Body", M=I4):
    """옆에서 본 모양(z, y)을 x0..x1 두께로."""
    prism(bm, [(-z, y) for z, y in pts_zy], x0, x1, M @ RY(90), slot)


def torus(bm, R, r, nu, nv, M=I4, slot="Trim"):
    """y 축을 도는 고리(xz 평면)."""
    with Piece(bm, M) as p:
        rings = []
        for i in range(nu):
            a = 2 * math.pi * i / nu
            ring = []
            for j in range(nv):
                b = 2 * math.pi * j / nv
                rr = R + r * math.cos(b)
                ring.append(bm.verts.new((rr * math.cos(a), r * math.sin(b), -rr * math.sin(a))))
            rings.append(ring)
        for i in range(nu):
            A, B = rings[i], rings[(i + 1) % nu]
            for j in range(nv):
                bm.faces.new((A[j], B[j], B[(j + 1) % nv], A[(j + 1) % nv]))
        set_slot(p.faces(), slot)


def bisect_x(bm, xs):
    for x in xs:
        geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(x, 0, 0), plane_no=(1, 0, 0))




# ====================================================================
# 기계실·보관소용 도우미
# ====================================================================
def revolve(bm, prof, segs, M=I4, slot="Body", cap_bottom=True, cap_top=True):
    """prof = [(y, r[, 슬롯])] 아래에서 위로, y 축을 돈다. r=0 은 꼭짓점 하나. 띠 면의 슬롯 = 아래 고리의 슬롯."""
    with Piece(bm, M) as p:
        loops, slots = [], []
        for it in prof:
            y, r = it[0], it[1]
            slots.append(it[2] if len(it) > 2 else slot)
            if r <= 1e-6:
                loops.append([bm.verts.new((0.0, y, 0.0))])
            else:
                loops.append([bm.verts.new((r * math.cos(2 * math.pi * k / segs), y, -r * math.sin(2 * math.pi * k / segs)))
                              for k in range(segs)])
        for i, (A, B) in enumerate(zip(loops, loops[1:])):
            if len(A) == 1 and len(B) == 1:
                continue
            if len(A) == 1:
                fs = [bm.faces.new((A[0], B[(k + 1) % segs], B[k])) for k in range(segs)]
            elif len(B) == 1:
                fs = [bm.faces.new((A[k], A[(k + 1) % segs], B[0])) for k in range(segs)]
            else:
                fs = [bm.faces.new((A[k], A[(k + 1) % segs], B[(k + 1) % segs], B[k])) for k in range(segs)]
            set_slot(fs, slots[i])
        if cap_bottom and len(loops[0]) > 1:
            set_slot([bm.faces.new(list(reversed(loops[0])))], slots[0])
        if cap_top and len(loops[-1]) > 1:
            set_slot([bm.faces.new(loops[-1])], slots[-1])


def flange(bm, M, r_out, th, nb, rb, slot="Body", segs=16):
    """M 의 로컬 +Z 가 관 축. z 0..th 원판 + 앞면(z=th)에 볼트 nb 개."""
    cyl(bm, r_out, th, segs, M @ T(0, 0, th / 2), slot, 'Z')
    for k in range(nb):
        a = 2 * math.pi * (k + 0.5) / nb
        cyl(bm, 0.011, 0.012, 6, M @ T(rb * math.cos(a), rb * math.sin(a), th + 0.006), "Trim", 'Z', rot=30)


def frame_to(d):
    """로컬 +Z 를 d 로 돌리는 행렬."""
    return Vector((0, 0, 1)).rotation_difference(Vector(d).normalized()).to_matrix().to_4x4()


PIPE_R, FL_R, FL_T = 0.11, 0.15, 0.03    # 관 반지름, 플랜지 반지름, 두께


# ====================================================================
# 1. Tank
# ====================================================================
TK_R = 0.60
TK_PORT_Y = 0.60
TK_PORT_X = 0.75


def build_tank():
    parts = []
    y0, y1 = 0.42, 2.25

    def shell(bm):
        prof = [(y0 - 0.10, 0.0), (y0 - 0.085, 0.30), (y0 - 0.045, 0.50), (y0, TK_R)]
        for yb in (1.05, 1.80):           # 용접 띠(조금 솟은 고리)
            prof += [(yb - 0.012, TK_R), (yb - 0.012, TK_R + 0.008, "Trim"), (yb + 0.012, TK_R + 0.008), (yb + 0.012, TK_R)]
        prof += [(y1, TK_R), (y1 + 0.12, 0.54), (y1 + 0.22, 0.38), (y1 + 0.27, 0.12), (y1 + 0.28, 0.0)]
        revolve(bm, prof, 32, slot="Body")
    parts.append(part(shell, 0.0, 1))

    def legs(bm):
        for k in range(4):
            a = math.radians(45 + 90 * k)
            c, s_ = math.cos(a) * 0.47, -math.sin(a) * 0.47
            bx(bm, c - 0.05, c + 0.05, 0.03, y0 + 0.12, s_ - 0.05, s_ + 0.05, "Body")
            bx(bm, c - 0.08, c + 0.08, 0.0, 0.03, s_ - 0.08, s_ + 0.08, "Dark")
            bx(bm, c - 0.052, c + 0.052, 0.12, 0.20, s_ - 0.052, s_ + 0.052, "Warn")
    parts.append(part(legs, 0.0, 1))

    def nozzles(bm):
        ln = TK_PORT_X - FL_T - TK_R + 0.05
        for s in (-1, 1):
            M = T(s * (TK_R - 0.05), TK_PORT_Y, 0) @ frame_to((s, 0, 0))
            cyl(bm, PIPE_R, ln, 16, M @ T(0, 0, ln / 2), "Body", 'Z')
            flange(bm, M @ T(0, 0, ln + FL_T) @ RX(180), FL_R, FL_T, 4, 0.125)   # 볼트는 탱크 쪽 면
        Mv = T(0.0, y1 + 0.20, 0.0) @ frame_to((0, 1, 0))           # 위 통기 노즐
        cyl(bm, 0.06, 0.12, 12, Mv @ T(0, 0, 0.06), "Body", 'Z')
        cyl(bm, 0.09, 0.03, 12, Mv @ T(0, 0, 0.135), "Trim", 'Z')
    parts.append(part(nozzles, 0.0, 1))

    def manway(bm):
        M = T(0, 0.85, -(TK_R - 0.04)) @ frame_to((0, 0, -1))
        cyl(bm, 0.22, 0.14, 16, M @ T(0, 0, 0.07), "Body", 'Z')
        cyl(bm, 0.26, 0.04, 16, M @ T(0, 0, 0.16), "Body", 'Z')
        for k in range(6):
            a = 2 * math.pi * k / 6
            cyl(bm, 0.013, 0.012, 6, M @ T(0.235 * math.cos(a), 0.235 * math.sin(a), 0.186), "Trim", 'Z', rot=30)
        bx(bm, -0.10, 0.10, 0.85 + 0.30, 0.85 + 0.36, -TK_R - 0.012, -TK_R + 0.02, "Warn")     # 위 경고판
    parts.append(part(manway, 0.0, 1))

    def ladder(bm):
        zr = TK_R + 0.14
        for x in (-0.2, 0.2):
            cyl(bm, 0.02, y1 + 0.18, 8, T(x, (y1 + 0.18) / 2 + 0.02, zr), "Trim", 'Y')
            for y in (0.7, 1.6, 2.3):
                beam(bm, (x, y, TK_R - 0.01), (x, y, zr), 0.03, 0.03, "Body")
        for i in range(8):
            cyl(bm, 0.014, 0.40, 6, T(0, 0.32 + i * 0.27, zr), "Trim", 'X')
    parts.append(part(ladder, 0.0, 1))

    def gauge(bm):
        a = math.radians(40)
        x, z = (TK_R + 0.07) * math.sin(a), (TK_R + 0.07) * math.cos(a)
        cyl(bm, 0.022, 1.15, 8, T(x, 1.30, z), "Glass", 'Y')
        for y in (0.70, 1.90):
            cyl(bm, 0.032, 0.07, 8, T(x, y, z), "Trim", 'Y')
            beam(bm, (x * 0.88, y, z * 0.88), (x, y, z), 0.025, 0.025, "Trim")
        bx(bm, -0.42, -0.18, 1.48, 1.62, TK_R - 0.03, TK_R + 0.008, "Trim")      # 명판 칸
    parts.append(part(gauge, 0.0, 1))
    root = make_object("Tank", parts)
    make_empty("Port_L", (-TK_PORT_X, TK_PORT_Y, 0.0), RY(-90), root)
    make_empty("Port_R", (TK_PORT_X, TK_PORT_Y, 0.0), RY(90), root)
    return root


# ====================================================================
# 2. PipeStraight (600 이하)
# ====================================================================
def build_pipe_straight():
    L = 2.0
    parts = []

    def pipe(bm):
        cyl(bm, PIPE_R, L - 2 * FL_T, 16, T(0, 0, L / 2), "Body", 'Z')
        flange(bm, I4, FL_R, FL_T, 6, 0.125)
        flange(bm, T(0, 0, L) @ RX(180), FL_R, FL_T, 6, 0.125)
        cyl(bm, PIPE_R + 0.008, 0.08, 16, T(0, 0, L / 2), "Warn", 'Z')         # 가운데 받침 띠
    parts.append(part(pipe, 0.0, 1))
    return make_object("PipeStraight", parts)


# ====================================================================
# 3. PipeElbow (600 이하)
# ====================================================================
EL_R = 0.30


def build_pipe_elbow():
    parts = []
    n, segs = 6, 16

    def elbow(bm):
        # Unity +X = 게임 -x 로 나간다. 꺾임 중심 = (-EL_R, 0, 0)
        loops = []
        for i in range(n + 1):
            phi = (math.pi / 2) * i / n
            p = Vector((-EL_R + EL_R * math.cos(phi), 0.0, EL_R * math.sin(phi)))
            t = Vector((-math.sin(phi), 0.0, math.cos(phi)))
            side = Vector((0, 1, 0)).cross(t).normalized()
            loops.append([bm.verts.new(p + PIPE_R * (math.cos(2 * math.pi * k / segs) * side + math.sin(2 * math.pi * k / segs) * Vector((0, 1, 0))))
                          for k in range(segs)])
        fs = []
        for A, B in zip(loops, loops[1:]):
            fs += [bm.faces.new((A[k], A[(k + 1) % segs], B[(k + 1) % segs], B[k])) for k in range(segs)]
        set_slot(fs, "Body")
        flange(bm, I4, FL_R, FL_T, 6, 0.125)
        flange(bm, T(-EL_R, 0, EL_R) @ frame_to((1, 0, 0)), FL_R, FL_T, 6, 0.125)
    parts.append(part(elbow, 0.0, 1))
    return make_object("PipeElbow", parts)


# ====================================================================
# 4. ValveWheel (600 이하) - 배관 축 = 로컬 X
# ====================================================================
def build_valve_wheel():
    parts = []

    def body(bm):
        cyl(bm, 0.115, 0.26, 10, I4, "Body", 'X')
        for s in (-1, 1):
            M = T(s * 0.20, 0, 0) @ frame_to((-s, 0, 0))
            flange(bm, M, 0.15, 0.03, 4, 0.125, "Body", 12)
        cyl(bm, 0.06, 0.16, 12, T(0, 0.15, 0), "Body", 'Y')
        cyl(bm, 0.09, 0.025, 12, T(0, 0.10, 0), "Trim", 'Y')
        cyl(bm, 0.012, 0.09, 6, T(0, 0.265, 0), "Trim", 'Y')
    parts.append(part(body, 0.0, 1))

    def wheel(bm):
        torus(bm, 0.135, 0.012, 16, 4, T(0, 0.288, 0), "Warn")
        for k in range(3):
            box(bm, 0.27, 0.014, 0.018, T(0, 0.288, 0) @ RY(60 * k), "Warn")
    parts.append(part(wheel, 0.0, 1))
    return make_object("ValveWheel", parts)


# ====================================================================
# 5. PumpSkid
# ====================================================================
def build_pump_skid():
    parts = []

    def skid(bm):
        for s in (-1, 1):
            bx(bm, -0.70, 0.70, 0.0, 0.12, *sorted((s * 0.40, s * 0.34)))
        for x in (-0.6, -0.1, 0.4):
            bx(bm, x - 0.04, x + 0.04, 0.02, 0.11, -0.34, 0.34)
        bx(bm, -0.66, 0.62, 0.12, 0.14, -0.30, 0.30, "Trim")
        for x in (-0.68, 0.68):
            for z in (-0.37, 0.37):
                bx(bm, x - 0.012, x + 0.012, 0.02, 0.10, z - 0.012, z + 0.012, "Warn")
    parts.append(part(skid, 0.004, 1))

    MY = 0.40
    def motor(bm):
        prof = [(-0.62, 0.0), (-0.62, 0.17), (-0.58, 0.21)]          # x 축으로 눕힐 것이므로 y 가 축
        for i in range(7):                                              # 냉각 핀
            y = -0.54 + i * 0.06
            prof += [(y, 0.21), (y, 0.228), (y + 0.025, 0.228), (y + 0.025, 0.21)]
        prof += [(-0.10, 0.21), (-0.08, 0.17), (-0.08, 0.05), (-0.03, 0.05), (-0.03, 0.0)]
        revolve(bm, prof, 20, T(0, MY, 0) @ RZ(-90), "Body")
        bx(bm, -0.40, -0.24, MY + 0.20, MY + 0.32, -0.10, 0.10, "Body")          # 단자함
        for x in (-0.55, -0.15):
            bx(bm, x - 0.05, x + 0.05, 0.14, MY - 0.15, -0.16, 0.16, "Body")    # 발
    parts.append(part(motor, 0.0, 1))

    def guard(bm):
        bx(bm, -0.03, 0.15, MY - 0.11, MY + 0.11, -0.11, 0.11, "Warn")
    parts.append(part(guard, 0.012, 2))

    PX = 0.40
    def pump(bm):
        cyl(bm, 0.24, 0.20, 20, T(PX, MY + 0.04, 0), "Accent", 'Z')
        cyl(bm, 0.10, 0.10, 12, T(0.20, MY, 0), "Accent", 'X')
        bx(bm, PX - 0.12, PX + 0.12, 0.14, MY - 0.12, -0.10, 0.10, "Accent")
        cyl(bm, 0.085, 0.10, 12, T(PX + 0.19, MY, 0), "Accent", 'X')          # 흡입(+x)
        cyl(bm, 0.12, 0.025, 16, T(PX + 0.2825, MY, 0), "Body", 'X')
        cyl(bm, 0.07, 0.30, 12, T(PX, MY + 0.43, 0), "Accent", 'Y')           # 토출(위)
        cyl(bm, 0.11, 0.025, 16, T(PX, 1.0 - 0.0125, 0), "Body", 'Y')
    parts.append(part(pump, 0.0, 1))

    def gauge(bm):
        rod(bm, (PX, MY + 0.48, 0.07), (PX, MY + 0.48, 0.16), 0.008, 6, "Trim")
        cyl(bm, 0.05, 0.03, 16, T(PX, MY + 0.48, 0.175), "Trim", 'Z')
        cyl(bm, 0.042, 0.004, 16, T(PX, MY + 0.48, 0.191), "Glass", 'Z')
        bx(bm, -0.38, -0.26, MY + 0.05, MY + 0.11, 0.212, 0.216, "Paper")      # 명판
    parts.append(part(gauge, 0.0, 1))
    return make_object("PumpSkid", parts)


# ====================================================================
# 6. ControlPanel
# ====================================================================
def build_control_panel():
    W2, H, D = 0.40, 1.80, 0.305      # 문 면 깊이. 손잡이·스위치까지 0.35
    parts = []

    def cab(bm):
        bx(bm, -W2, W2, 0.08, H, 0.0, D - 0.015)
        bx(bm, -W2 + 0.02, W2 - 0.02, 0.0, 0.08, 0.02, D - 0.05, "Dark")
    parts.append(part(cab, 0.012, 2))

    def door(bm):
        bx(bm, -W2 + 0.012, W2 - 0.012, 0.10, H - 0.02, D - 0.016, D)
    def door_cut(bm):
        for i in range(7):
            y = 0.16 + i * 0.03
            bx(bm, -0.28, 0.28, y, y + 0.012, D - 0.03, D + 0.01)
        for i in range(4):                                                 # 계기 구멍
            cyl(bm, 0.062, 0.04, 16, T(-0.27 + i * 0.18, 1.46, D), "Dark", 'Z')
    parts.append(part(door, 0.005, 2, cut=door_cut))

    def detail(bm):
        bx(bm, -0.29, 0.29, 0.15, 0.37, D - 0.03, D - 0.026, "Dark")
        for i in range(4):
            x = -0.27 + i * 0.18
            tube(bm, 0.075, 0.062, 0.012, 16, T(x, 1.46, D - 0.002) @ RX(90), "Trim")
            cyl(bm, 0.062, 0.004, 16, T(x, 1.46, D - 0.012), "Glass", 'Z')
            box(bm, 0.004, 0.045, 0.002, T(x, 1.46, D - 0.009) @ RZ(-35 + 25 * i), "Warn")
        for i in range(3):                                                 # 돌림 손잡이
            x = -0.20 + i * 0.12
            cyl(bm, 0.028, 0.035, 12, T(x, 0.95, D + 0.0175), "Dark", 'Z')
            bx(bm, x - 0.004, x + 0.004, 0.95, 0.975, D + 0.035, D + 0.038, "Trim")
        for x in (0.20, 0.28):                                             # 토글 스위치
            bx(bm, x - 0.018, x + 0.018, 0.93, 0.99, D, D + 0.008, "Trim")
            rod(bm, (x, 0.96, D + 0.008), (x, 0.975, D + 0.045), 0.005, 6, "Trim")
        bx(bm, -0.30, -0.10, 1.66, 1.72, D, D + 0.002, "Paper")            # 명판
        bx(bm, 0.12, 0.30, 1.66, 1.72, D, D + 0.002, "Warn")
        bx(bm, 0.33, 0.352, 0.70, 1.20, D, D + 0.03, "Trim")              # 손잡이
        bx(bm, -0.30, 0.30, 1.155, 1.205, D, D + 0.004, "Dark")           # 표시등 줄 바탕
    parts.append(part(detail, 0.0, 1))
    root = make_object("ControlPanel", parts)
    for i in range(4):
        p = (-0.21 + i * 0.14, 1.18, D + 0.004)
        def led(bm, p=p):
            cyl(bm, 0.014, 0.01, 12, T(p[0], p[1], p[2] + 0.005), "Emissive", 'Z')
        make_object(f"Led_{i + 1:02d}", [part(led, 0.003, 1)], pivot=p, parent=root)
    return root


# ====================================================================
# 7. Platform
# ====================================================================
def build_platform():
    DY = 0.45
    X0, X1 = -0.40, 1.00          # 발판(게임 x). 계단은 게임 -x 쪽 = Unity +X
    D2 = 0.60
    parts = []

    def deck(bm):
        for z in (-D2, D2 - 0.05):
            bx(bm, X0, X1, DY - 0.08, DY, z, z + 0.05)
        for x in (X0, X1 - 0.05):
            bx(bm, x, x + 0.05, DY - 0.08, DY, -D2, D2)
        for i in range(11):
            z = -D2 + 0.1 + i * 0.1
            bx(bm, X0 + 0.05, X1 - 0.05, DY - 0.035, DY - 0.003, z - 0.012, z + 0.012, "Trim")
        bx(bm, X0 + 0.05, X1 - 0.05, DY - 0.08, DY - 0.07, -D2 + 0.05, D2 - 0.05, "Dark")
        for x in (X0 + 0.03, 0.30, X1 - 0.03):
            for z in (-D2 + 0.03, D2 - 0.03):
                bx(bm, x - 0.03, x + 0.03, 0.0, DY - 0.08, z - 0.03, z + 0.03)
    parts.append(part(deck, 0.0015, 1))

    def stairs(bm):
        for s in (-1, 1):
            beam(bm, (X0, DY - 0.03, s * 0.45), (-0.968, 0.068, s * 0.45), 0.05, 0.12, "Body")
        for i in range(3):
            y = 0.15 + i * 0.12
            x = -0.95 + 0.11 + i * 0.185
            bx(bm, x - 0.09, x + 0.09, y - 0.02, y, -0.42, 0.42, "Trim")
            bx(bm, x - 0.092, x - 0.07, y - 0.021, y + 0.001, -0.42, 0.42, "Warn")
    parts.append(part(stairs, 0.003, 1))

    def rails(bm):
        top = 0.90
        posts = [(X0 + 0.03, -D2 + 0.03), (0.30, -D2 + 0.03), (X1 - 0.03, -D2 + 0.03), (X1 - 0.03, D2 - 0.03), (0.30, D2 - 0.03), (X0 + 0.03, D2 - 0.03)]
        for x, z in posts:
            cyl(bm, 0.02, top - DY - 0.02, 8, T(x, (top + DY) / 2 - 0.01, z), "Trim", 'Y')
        for y in (top - 0.02, DY + 0.24):
            for z in (-D2 + 0.03, D2 - 0.03):
                cyl(bm, 0.018, X1 - X0 - 0.06, 8, T((X0 + X1) / 2, y, z), "Trim", 'X')
            cyl(bm, 0.018, 2 * D2 - 0.06, 8, T(X1 - 0.03, y, 0), "Trim", 'Z')
        for z in (-D2, D2 - 0.012):                                      # 발끝막이
            bx(bm, X0, X1, DY, DY + 0.08, z, z + 0.012, "Warn")
    parts.append(part(rails, 0.0, 1))
    return make_object("Platform", parts)


# ====================================================================
# 8. DuctRun
# ====================================================================
def build_duct_run():
    L = 2.40
    parts = []

    def duct(bm):
        bx(bm, -0.30, 0.30, -0.40, 0.0, 0.0, L)
    def duct_cut(bm):
        for z in (0.6, 1.8):
            bx(bm, -0.31, 0.31, -0.41, 0.01, z - 0.003, z + 0.003)
    parts.append(part(duct, 0.015, 2, cut=duct_cut))

    def joints(bm):
        for z in (0.0, 1.2, L):
            rect_ring(bm, 0.61, 0.41, 0.58, 0.38, max(0.0, z - 0.02), min(L, z + 0.02), T(0, -0.20, 0), "Trim")
        for z in (0.6, 1.8):                    # 매다는 띠
            for s in (-1, 1):
                bx(bm, *sorted((s * 0.30, s * 0.304)), -0.40, 0.0, z - 0.025, z + 0.025, "Body")
            bx(bm, -0.304, 0.304, -0.404, -0.40, z - 0.025, z + 0.025, "Body")
            for s in (-1, 1):
                cyl(bm, 0.012, 0.004, 6, T(s * 0.304, -0.02, z), "Trim", 'X')
    parts.append(part(joints, 0.0, 1))

    def diffuser(bm):
        bx(bm, -0.304, -0.296, -0.34, -0.08, 0.45, 1.05, "Trim")
        for i in range(8):
            y = -0.315 + i * 0.03
            box(bm, 0.010, 0.004, 0.56, T(-0.301, y, 0.75) @ RZ(25), "Body")
        bx(bm, -0.3005, -0.298, -0.33, -0.09, 0.46, 1.04, "Dark")
    parts.append(part(diffuser, 0.0, 1))
    return make_object("DuctRun", parts)


# ====================================================================
# 9. GasRack
# ====================================================================
def build_gas_rack():
    parts = []
    CX = (-0.36, -0.12, 0.12, 0.36)
    CZ = 0.20

    def rack(bm):
        bx(bm, -0.50, 0.50, 0.0, 0.03, 0.0, 0.42)
        for x in (-0.48, 0.48):
            bx(bm, x - 0.02, x + 0.02, 0.03, 1.32, 0.0, 0.05)
            bx(bm, x - 0.02, x + 0.02, 0.03, 0.08, 0.05, 0.42)
        for y in (0.45, 1.10):
            bx(bm, -0.48, 0.48, y - 0.02, y + 0.02, 0.0, 0.04)
        bx(bm, -0.50, 0.50, 0.03, 0.07, 0.40, 0.43, "Warn")
    parts.append(part(rack, 0.0015, 1))

    def bottles(bm):
        for i, x in enumerate(CX):
            sh = "Warn" if i == 1 else ("Accent" if i == 2 else "Body")
            prof = [(0.03, 0.0), (0.03, 0.09), (0.05, 0.108), (0.08, 0.11), (1.20, 0.11, sh), (1.29, 0.095, sh), (1.36, 0.055, sh), (1.39, 0.03, "Trim"),
                    (1.48, 0.03, "Trim"), (1.48, 0.0)]
            revolve(bm, prof, 16, T(x, 0, CZ), "Body" if i != 2 else "Accent")
            bx(bm, x - 0.012, x + 0.012, 1.42, 1.45, CZ, CZ + 0.06, "Trim")          # 밸브 손잡이
            cyl(bm, 0.035, 0.12, 8, T(x, 1.54, CZ), "Trim", 'Y')                      # 캡
    parts.append(part(bottles, 0.0, 1))

    def chains(bm):
        for y in (0.45, 1.10):
            n = 22
            for k in range(n):
                x = -0.47 + 0.94 * (k + 0.5) / n
                z = CZ + 0.125 + 0.01 * math.cos(k * math.pi)
                box(bm, 0.04, 0.012 if k % 2 else 0.004, 0.012 if k % 2 == 0 else 0.004, T(x, y, z), "Trim")
            for x in (-0.48, 0.48):
                beam(bm, (x, y, 0.04), (x * 0.98, y, CZ + 0.125), 0.014, 0.014, "Trim")
    parts.append(part(chains, 0.0, 1))
    return make_object("GasRack", parts)


# ====================================================================
# 10. Drum (600 이하)
# ====================================================================
def build_drum():
    parts = []
    R = 0.285

    def drum(bm):
        prof = [(0.0, 0.0), (0.0, R - 0.01), (0.012, R + 0.005, "Trim"), (0.03, R - 0.002), (0.29, R),
                (0.30, R + 0.006), (0.32, R), (0.58, R), (0.59, R + 0.006), (0.61, R), (0.86, R - 0.002, "Trim"),
                (0.877, R + 0.005), (0.88, R - 0.014), (0.865, R - 0.02), (0.865, 0.0)]
        revolve(bm, prof, 20, I4, "Accent")
        for x, r in ((0.17, 0.03), (-0.16, 0.02)):
            cyl(bm, r, 0.02, 8, T(x, 0.875, 0.05), "Trim", 'Y')
    parts.append(part(drum, 0.0, 1))
    return make_object("Drum", parts)


# ====================================================================
# 11. FloorDrain (600 이하)
# ====================================================================
def build_floor_drain():
    parts = []

    def grate(bm):
        bx(bm, -0.30, 0.30, 0.0, 0.03, -0.60, -0.57)
        bx(bm, -0.30, 0.30, 0.0, 0.03, 0.57, 0.60)
        for s in (-1, 1):
            bx(bm, *sorted((s * 0.30, s * 0.27)), 0.0, 0.03, -0.57, 0.57)
        bx(bm, -0.27, 0.27, 0.0, 0.004, -0.57, 0.57, "Dark")
        for i in range(19):
            z = -0.54 + i * 0.06
            bx(bm, -0.27, 0.27, 0.006, 0.028, z - 0.008, z + 0.008, "Trim")
        bx(bm, -0.006, 0.006, 0.004, 0.026, -0.57, 0.57, "Trim")
    parts.append(part(grate, 0.0, 1))
    return make_object("FloorDrain", parts)


# ====================================================================
# 12. MobileShelf - 열린 쪽 = 게임 +x(Unity -X), 닫힌 옆판 = Unity +X(게임 -x)
# ====================================================================
def build_mobile_shelf():
    W2, H, L2 = 0.185, 2.10, 0.90     # 몸통 깊이 0.37 + 손바퀴 0.13 = 0.50
    parts = []
    tiers = [0.10, 0.50, 0.90, 1.30, 1.70]

    def frame(bm):
        bx(bm, -W2, -W2 + 0.03, 0.10, H, -L2, L2)                       # 닫힌 옆판(Unity +X)
        bx(bm, -W2, W2, H - 0.03, H, -L2, L2)                           # 윗판
        for z in (-L2, L2 - 0.03):
            bx(bm, -W2, W2, 0.10, H - 0.03, z, z + 0.03)                # 끝판
        for y in tiers:
            bx(bm, -W2 + 0.03, W2 - 0.01, y, y + 0.02, -L2 + 0.03, L2 - 0.03)
        bx(bm, -W2 + 0.01, W2 - 0.01, 0.03, 0.10, -L2 + 0.02, L2 - 0.02, "Dark")   # 대차
    parts.append(part(frame, 0.008, 1))

    def rails(bm):
        for z in (-0.70, 0.70):
            bx(bm, -W2, W2, 0.0, 0.02, z - 0.03, z + 0.03, "Trim")
            cyl(bm, 0.03, 0.02, 10, T(0.0, 0.035, z), "Dark", 'X')
    parts.append(part(rails, 0.002, 1))

    def contents(bm):
        import random
        rnd = random.Random(5)
        for y in tiers:
            yb = y + 0.02
            z = -L2 + 0.05
            while True:
                kind = rnd.choice(("box", "box", "files", "box2"))
                if kind == "files":
                    n = rnd.randint(5, 9)
                    w = n * 0.035
                    if z + w > L2 - 0.05:
                        break
                    for k in range(n):
                        h = rnd.uniform(0.28, 0.33)
                        sl = rnd.choice(("Accent", "Accent", "Dark", "Paper"))
                        bx(bm, -W2 + 0.05, W2 - 0.03, yb, yb + h, z + k * 0.035, z + k * 0.035 + 0.031, sl)
                    z += w + 0.01
                else:
                    w = 0.32 if kind == "box" else 0.40
                    if z + w > L2 - 0.05:
                        break
                    h = 0.26 if kind == "box" else 0.30
                    sl = "Paper" if kind == "box" else "Body"
                    bx(bm, -W2 + 0.04, W2 - 0.03, yb, yb + h, z, z + w - 0.01, sl)
                    bx(bm, -W2 + 0.035, W2 - 0.025, yb + h - 0.04, yb + h, z - 0.003, z + w - 0.007, sl)   # 뚜껑
                    bx(bm, W2 - 0.026, W2 - 0.024, yb + 0.08, yb + 0.15, z + 0.08, z + w - 0.09, "Dark" if sl == "Paper" else "Paper")  # 라벨
                    z += w + 0.005
    parts.append(part(contents, 0.0, 1))

    WZ, WY = 0.52, 1.05
    def wheel(bm):
        M = T(-W2, WY, WZ) @ frame_to((-1, 0, 0))
        torus(bm, 0.15, 0.014, 18, 5, M @ T(0, 0, 0.07) @ RX(90), "Trim")
        for k in range(3):
            box(bm, 0.30, 0.016, 0.016, M @ T(0, 0, 0.07) @ RZ(60 * k), "Trim")
        cyl(bm, 0.04, 0.07, 12, M @ T(0, 0, 0.035), "Trim", 'Z')
        cyl(bm, 0.014, 0.06, 8, M @ T(0.15, 0, 0.10), "Dark", 'Z')     # 손잡이
        bx(bm, -W2 - 0.004, -W2, 1.62, 1.80, WZ - 0.13, WZ + 0.13, "Trim")
        bx(bm, -W2 - 0.006, -W2 - 0.003, 1.635, 1.785, WZ - 0.115, WZ + 0.115, "Paper")   # 라벨 칸
    parts.append(part(wheel, 0.0, 1))
    return make_object("MobileShelf", parts, pivot=(-0.065, 0.0, 0.0))


# ====================================================================
# 13. ArchiveBox (600 이하)
# ====================================================================
def build_archive_box():
    W2, H, D2 = 0.20, 0.28, 0.16
    parts = []

    def body(bm):
        bx(bm, -W2 + 0.006, W2 - 0.006, 0.0, H - 0.04, -D2 + 0.006, D2 - 0.006)
    def body_cut(bm):
        for s in (-1, 1):
            box(bm, 0.03, 0.035, 0.10, T(s * (W2 - 0.006), H - 0.10, 0), "Dark")
    parts.append(part(body, 0.003, 1, cut=body_cut))

    def lid(bm):
        bx(bm, -W2, W2, H - 0.055, H, -D2, D2)
    def lid_cut(bm):
        bx(bm, -W2 + 0.006, W2 - 0.006, H - 0.07, H - 0.006, -D2 + 0.006, D2 - 0.006)
    parts.append(part(lid, 0.003, 1, cut=lid_cut, cut_first=True))

    def label(bm):
        bx(bm, -0.13, 0.13, 0.07, 0.17, D2 - 0.006, D2 - 0.004, "Trim")
        bx(bm, -0.12, 0.12, 0.08, 0.16, D2 - 0.0045, D2 - 0.0025, "Paper")
    parts.append(part(label, 0.0, 1))
    return make_object("ArchiveBox", parts)


# ====================================================================
# 14. StepLadder (600 이하)
# ====================================================================
def build_step_ladder():
    parts = []
    TOPY = 1.57

    def legs(bm):
        for x0, x1 in ((-0.23, -0.20), (0.23, 0.20)):
            beam(bm, (x0, 0.03, 0.42), (x1, TOPY, 0.08), 0.03, 0.07, "Trim")
            beam(bm, (x0, 0.03, -0.42), (x1, TOPY, -0.06), 0.025, 0.05, "Trim")
            bx(bm, x0 - 0.022, x0 + 0.022, 0.0, 0.04, 0.39, 0.45, "Dark")
            bx(bm, x0 - 0.02, x0 + 0.02, 0.0, 0.04, -0.45, -0.39, "Dark")
            beam(bm, (x0 * 0.95, 0.55, 0.29), (x0 * 0.95, 0.55, -0.29), 0.008, 0.02, "Body")   # 벌림 막이
    parts.append(part(legs, 0.0, 1))

    def steps(bm):
        for i in range(4):
            y = 0.32 + i * 0.31
            z = 0.42 - (y - 0.03) / (TOPY - 0.03) * 0.34
            bx(bm, -0.205, 0.205, y - 0.03, y, z - 0.07, z + 0.05, "Trim")
            bx(bm, -0.205, 0.205, y - 0.006, y + 0.001, z + 0.035, z + 0.05, "Warn")
        bx(bm, -0.24, 0.24, TOPY - 0.01, 1.60, -0.10, 0.12, "Dark")      # 머리 받침
    parts.append(part(steps, 0.004, 1))
    return make_object("StepLadder", parts)


# ====================================================================
MODELS = [
    ("Tank", build_tank), ("PipeStraight", build_pipe_straight), ("PipeElbow", build_pipe_elbow),
    ("ValveWheel", build_valve_wheel), ("PumpSkid", build_pump_skid), ("ControlPanel", build_control_panel),
    ("Platform", build_platform), ("DuctRun", build_duct_run), ("GasRack", build_gas_rack),
    ("Drum", build_drum), ("FloorDrain", build_floor_drain),
    ("MobileShelf", build_mobile_shelf), ("ArchiveBox", build_archive_box), ("StepLadder", build_step_ladder),
]
SMALL = {"PipeStraight", "PipeElbow", "ValveWheel", "Drum", "FloorDrain", "ArchiveBox", "StepLadder"}
CONTRACT = {
    "Tank": (1.50, 2.60, 1.50), "PipeStraight": (0.22, 0.22, 2.00), "PipeElbow": (0.22, 0.22, None),
    "ValveWheel": (0.40, 0.45, 0.30), "PumpSkid": (1.40, 1.00, 0.80), "ControlPanel": (0.80, 1.80, 0.35),
    "Platform": (2.00, 0.90, 1.20), "DuctRun": (0.60, 0.40, 2.40), "GasRack": (1.00, 1.60, 0.45),
    "Drum": (0.58, 0.88, 0.58), "FloorDrain": (0.60, 0.03, 1.20), "MobileShelf": (0.50, 2.10, 1.80),
    "ArchiveBox": (0.40, 0.28, 0.32), "StepLadder": (0.50, 1.60, 0.90),
}
INFO = {
    "Tank": ("세로 원통 탱크(반지름 0.60, 32분할). 아래 접시머리, 위 돔과 통기 노즐, 용접 띠 둘(Trim), 다리 넷(Warn 띠, Dark 발판), 앞 사다리, 옆 수위 게이지(Glass)와 명판 칸, 뒤 맨홀 뚜껑(볼트 6)과 Warn 판, 좌우 높이 0.6 플랜지 노즐(볼트 6).",
             "바닥 가운데", "Port_L(앞에서 볼 때 왼쪽, Unity +X)·Port_R = 노즐 끝 단면 가운데, 로컬 +Z = 노즐 바깥 방향. PipeStraight 를 Port 의 위치·회전 그대로 두면 이어진다. 사다리가 +Z."),
    "PipeStraight": ("곧은 관(지름 0.22, 16분할, 길이 2.0). 양 끝 플랜지(지름 0.30, 두께 0.03, 볼트 6), 가운데 Warn 받침 띠.",
                     "한쪽 끝 단면 가운데", "+Z 로 2.0 뻗는다. 플랜지 때문에 겉 크기는 0.30 x 0.30 x 2.0."),
    "PipeElbow": ("90도 꺾인 관(지름 0.22, 꺾임 반지름 0.30, 6마디 x 16분할), 양 끝 플랜지(볼트 6).",
                  "들어오는 단면 가운데", "+Z 로 들어와 Unity +X 로 나간다. 나가는 단면 가운데 = (+0.30, 0, +0.30), 그 면의 바깥 방향 +X."),
    "ValveWheel": ("밸브. 몸통(12분할)과 양쪽 플랜지(지름 0.30, 볼트 4), 보닛·칼라·축, 위 수평 손바퀴(Warn, 바큇살 셋).",
                   "배관 축 가운데", "배관 축은 로컬 X(계약 폭 0.40 = 플랜지 끝에서 끝). +Z 로 뻗은 PipeStraight 위에 얹으려면 Y 로 90도 돌린다."),
    "PumpSkid": ("펌프 받침대 세트. 채널 받침과 Warn 모서리, 냉각 핀 일곱 줄 전동기와 단자함, 커플링 덮개(Warn), 펌프 몸통(Accent), 흡입(옆)·토출(위) 노즐과 플랜지, 압력계(Glass)와 명판(Paper).",
                 "바닥 가운데", "전동기가 앞에서 볼 때 오른쪽(Unity -X), 흡입 노즐이 왼쪽 끝."),
    "ControlPanel": ("서 있는 제어반. 둥근 모서리 몸통, 문, 계기 넷(Trim 테, Glass, Warn 바늘), 표시등 줄, 돌림 손잡이 셋, 토글 둘, 손잡이, 아래 통풍 슬릿(뒤 Dark), 명판(Paper)·경고 띠.",
                     "바닥의 뒤쪽 가운데(뒷면이 벽, z 0..0.35)", "자식 Led_01~Led_04(Emissive), 원점 = 표시등 줄 바탕 앞면."),
    "Platform": ("격자 발판(높이 0.45, 1.4 x 1.2, Trim 살 11줄)과 다리 여섯, 난간(높이 0.90, 기둥 여섯, 가로대 두 줄, Warn 발끝막이), 계단 세 단(Warn 코).",
                 "바닥 가운데", "계단은 Unity +X 쪽. 난간은 앞뒤와 계단 반대쪽 끝."),
    "DuctRun": ("네모 덕트 0.60 x 0.40, 길이 2.4. 모서리 둥글림, 이음 테 셋, 매다는 띠 둘, 이음 홈, 한쪽 옆면(앞에서 볼 때 오른쪽, Unity -X) 디퓨저.",
                "윗면 가운데(천장에 닿는다)", "+Z 로 2.4 뻗는다. 2.4 간격으로 이어 붙인다."),
    "GasRack": ("가스통 거치대. 바닥판, 기둥과 가로대, 가스통 넷(16분할, 어깨 색: Body·Warn·Accent·Body), 밸브와 캡, 쇠사슬 두 줄, Warn 앞턱.",
                "바닥의 뒤쪽 가운데(뒷면이 벽, z 0..0.45)", "-"),
    "Drum": ("드럼통(지름 0.58, 20분할, Accent). 위아래 말린 테(Trim), 굴림 테 두 줄, 들어간 뚜껑, 마개 둘.", "바닥 가운데", "-"),
    "FloorDrain": ("긴 배수 격자 0.60 x 1.20. 테, Trim 가로살 19, 가운데 세로살, 아래 Dark.", "밑면 가운데", "길이 방향 z."),
    "MobileShelf": ("이동식 서가 한 칸 0.50 x 2.10 x 1.80(몸통 깊이 0.37 + 손바퀴 0.13). 닫힌 옆판(Unity +X 면)에 손바퀴(Trim)·라벨 칸(Paper), 윗판·끝판, 다섯 단에 상자(Paper·Body, 뚜껑·라벨)와 서류철(Accent·Dark·Paper)이 가득, 대차(Dark)와 바닥 레일 둘·바퀴.",
                    "바닥 가운데", "열린 쪽은 Unity -X. 같은 방향으로 x 로 0.5 간격 늘어놓으면 압축 서가가 된다."),
    "ArchiveBox": ("뚜껑 있는 보관 상자 0.40 x 0.28 x 0.32. 양옆 손잡이 구멍(Dark), 앞 라벨 칸(Paper, Trim 테).", "밑면 가운데", "라벨이 +Z."),
    "StepLadder": ("접이식 발판 사다리. 앞다리 둘·뒷다리 둘(Trim), 발판 넷(Warn 코), 위 Dark 받침, 벌림 막이, 미끄럼 발.", "바닥 가운데", "발판 쪽이 +Z."),
}


def wipe():
    for coll in (bpy.data.objects, bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights):
        for x in list(coll):
            coll.remove(x)


def family(root):
    return [root] + list(root.children_recursive)


def smart_uv(ob):
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.01)
    bpy.ops.object.mode_set(mode='OBJECT')


def patch_fbx_determinism():
    import io_scene_fbx.export_fbx_bin as efb
    import io_scene_fbx.fbx_utils as fu
    if not getattr(efb, "_pp_patched", False):
        orig = efb.fbx_header_elements
        fixed = datetime.datetime(2026, 12, 19, 0, 0, 0)
        efb.fbx_header_elements = lambda root, scene_data, time=None: orig(root, scene_data, fixed)
        fu.hash = lambda key: int.from_bytes(hashlib.md5(repr(key).encode()).digest()[:8], "little")
        # bake_space_transform 은 "부모도 자식인" 오브젝트(손자)의 로컬 행렬을 잘못된 공간에서 만들어
        # 축 변환이 빠진다(CctvCamera 의 Head 아래 Led·Lens). 구워진 부모 밑 자식의 FBX 로컬 = G @ 로컬 @ G^-1 로 고친다.
        # 부모가 원점(단위 행렬)인 직계 자식은 원래 코드와 같은 값이 나온다.
        orig_m = fu.ObjectWrapper.fbx_object_matrix

        def fbx_object_matrix(self, scene_data, rest=False, local_space=False, global_space=False):
            par = self.parent
            st = scene_data.settings
            if (st.bake_space_transform and not local_space and not global_space and par is not None
                    and self._tag == 'OB' and par._tag == 'OB' and not self.parented_to_armature
                    and self.use_bake_space_transform(scene_data) and par.use_bake_space_transform(scene_data)
                    and self.has_valid_parent(scene_data.objects)):
                m = self.matrix_rest_local if rest else self.matrix_local
                return st.global_matrix @ m @ st.global_matrix_inv
            return orig_m(self, scene_data, rest, local_space, global_space)
        fu.ObjectWrapper.fbx_object_matrix = fbx_object_matrix
        efb._pp_patched = True
    fu._keys_to_uuids.clear()
    fu._uuids_to_keys.clear()


def export(root, path):
    patch_fbx_determinism()
    bpy.ops.object.select_all(action='DESELECT')
    for ob in family(root):
        ob.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={'MESH', 'EMPTY'},
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z',
        axis_up='Y',
        bake_space_transform=True,
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        add_leaf_bones=False,
        bake_anim=False,
        path_mode='AUTO',
    )


# ---------------- 모델별 확인 그림 (선례와 같은 Workbench) ----------------
def setup_render():
    sc = SC
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'MATERIAL'
    sh.show_cavity = True
    sh.cavity_type = 'BOTH'
    sh.cavity_ridge_factor = 0.6
    sh.cavity_valley_factor = 1.0
    sh.show_shadows = False
    sh.show_specular_highlight = True
    sh.show_backface_culling = True
    if sc.world is None:
        sc.world = bpy.data.worlds.new("_World")
    sc.world.color = (0.075, 0.078, 0.085)
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x = 800
    sc.render.resolution_y = 800
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = False
    sc.render.image_settings.file_format = 'PNG'
    for a in dir(sc.render):
        if a.startswith("use_stamp"):
            try:
                setattr(sc.render, a, False)
            except Exception:
                pass
    cam_data = bpy.data.cameras.new("_Cam")
    cam_data.lens = 50
    cam = bpy.data.objects.new("_Cam", cam_data)
    _link(cam)
    sc.camera = cam
    return cam


def render(root, cam, path, view=(0.62, 0.38, 1.0)):
    fam = set(family(root))
    for ob in SC.objects:
        if ob.type == 'MESH':
            ob.hide_render = ob not in fam
    pts = []
    for ob in fam:
        if ob.type == 'MESH':
            pts += [ob.matrix_world @ v.co for v in ob.data.vertices]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    ctr = (lo + hi) / 2
    rad = (hi - lo).length / 2
    d = (C.to_3x3() @ Vector(view)).normalized()
    fov = 2 * math.atan(18.0 / cam.data.lens)
    cam.location = ctr + d * (rad / math.sin(fov / 2)) * 0.98
    cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
    cam.data.clip_start = 0.01
    SC.render.filepath = path
    bpy.ops.render.render(write_still=True)


# ---------------- 다시 불러와 확인 ----------------
def U(v):
    return tuple(round(c, 4) + 0.0 for c in (-v[0], v[1], v[2]))


def fmt(t):
    return "(" + ", ".join(f"{c:+.3f}" for c in t) + ")"


def import_raw(path):
    wipe()
    bpy.ops.import_scene.fbx(filepath=path, use_manual_orientation=True, axis_forward='Y', axis_up='Z')


def verify_one(name):
    import_raw(os.path.join(FBX_DIR, f"{name}.fbx"))
    obs = sorted(bpy.data.objects, key=lambda o: (o.parent is not None, o.type != 'MESH', o.name))
    rows, allpts = [], []
    for o in obs:
        mw = o.matrix_world
        row = {"name": o.name, "type": o.type, "parent": o.parent.name if o.parent else "-", "pos": U(mw.translation)}
        if o.type == 'MESH':
            o.data.calc_loop_triangles()
            row["tris"] = len(o.data.loop_triangles)
            row["slots"] = [m.name if m else "-" for m in o.data.materials]
            pts = [U(mw @ v.co) for v in o.data.vertices]
            allpts += pts
            row["size"] = tuple(round(max(p[i] for p in pts) - min(p[i] for p in pts), 4) for i in range(3))
            rot = max(abs(c) for c in mw.to_euler())
            sc = max(abs(c - 1.0) for c in mw.to_scale())
            row["clean"] = rot < 1e-5 and sc < 1e-5
        else:
            m3 = mw.to_3x3().normalized()
            row["fwd"] = U(m3 @ Vector((0, 0, 1)))
            row["up"] = U(m3 @ Vector((0, 1, 0)))
        rows.append(row)
    lo = tuple(round(min(p[i] for p in allpts), 4) for i in range(3))
    hi = tuple(round(max(p[i] for p in allpts), 4) for i in range(3))
    return {"name": name, "roots": [o.name for o in obs if o.parent is None], "rows": rows, "lo": lo, "hi": hi,
            "tris": sum(r.get("tris", 0) for r in rows)}


# ====================================================================
# 임시 방 그림 (Unity 좌표로 배치 -> Blender)
# ====================================================================
QM = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))   # Unity -> Blender
QM3 = QM.to_3x3()


def u_rot(ex, ey, ez=0.0):
    """Unity Euler(x, y, z) 도 -> 3x3 (Unity 좌표 숫자 그대로). R = Ry Rx Rz."""
    a, b, c = (math.radians(v) for v in (ex, ey, ez))
    Ry = Matrix(((math.cos(b), 0, math.sin(b)), (0, 1, 0), (-math.sin(b), 0, math.cos(b))))
    Rx = Matrix(((1, 0, 0), (0, math.cos(a), -math.sin(a)), (0, math.sin(a), math.cos(a))))
    Rz = Matrix(((math.cos(c), -math.sin(c), 0), (math.sin(c), math.cos(c), 0), (0, 0, 1)))
    return Ry @ Rx @ Rz


def u2b(pos, eul=(0, 0, 0), scl=(1, 1, 1)):
    Mu = T(*pos) @ u_rot(*eul).to_4x4() @ S(*scl)
    return QM @ Mu @ QM.inverted()


def look_euler(d):
    """Unity 방향 벡터 -> (pitch, yaw) 도. pitch + 는 아래."""
    d = Vector(d).normalized()
    return (math.degrees(math.asin(-d.y)), math.degrees(math.atan2(d.x, d.z)))


ROOM_MAT_DEF = {   # 이름: (선형 색, 금속, 거칠기, 발광 세기)
    "Body": ((0.16, 0.17, 0.19), 0.15, 0.55, 0.0),
    "Trim": ((0.45, 0.47, 0.50), 0.8, 0.35, 0.0),
    "Dark": ((0.012, 0.013, 0.016), 0.0, 0.7, 0.0),
    "Emissive": ((0.45, 0.92, 1.0), 0.0, 0.5, 6.0),
    "Glass": ((0.03, 0.045, 0.055), 0.0, 0.06, 0.0),
    "Screen": ((0.006, 0.008, 0.011), 0.0, 0.15, 0.0),
    "Warn": ((0.72, 0.50, 0.04), 0.0, 0.5, 0.0),
    "Accent": ((0.0242, 0.0423, 0.107), 0.05, 0.5, 0.0),
    "Paper": ((0.693, 0.672, 0.604), 0.0, 0.8, 0.0),
    "_Wall": ((0.20, 0.21, 0.225), 0.0, 0.8, 0.0),
    "_WallTop": ((0.10, 0.13, 0.22), 0.0, 0.7, 0.0),
    "_Base": ((0.03, 0.032, 0.036), 0.0, 0.6, 0.0),
    "_Floor": ((0.045, 0.047, 0.052), 0.05, 0.55, 0.0),
    "_Ceil": ((0.03, 0.032, 0.036), 0.0, 0.9, 0.0),
    "_Tube": ((0.9, 0.95, 1.0), 0.0, 0.5, 10.0),
    "_TubeAmber": ((1.0, 0.6, 0.25), 0.0, 0.5, 8.0),
    "_FloorMech": ((0.05, 0.058, 0.055), 0.05, 0.45, 0.0),
    "_Concrete": ((0.13, 0.135, 0.14), 0.0, 0.9, 0.0),
}
RM = {}


def room_mats():
    RM.clear()
    for n, (col, met, rough, em) in ROOM_MAT_DEF.items():
        m = bpy.data.materials.new("R" + n)
        try:
            m.use_nodes = True
        except Exception:
            pass
        bsdf = next(nd for nd in m.node_tree.nodes if nd.type == 'BSDF_PRINCIPLED')
        bsdf.inputs["Base Color"].default_value = (*col, 1)
        bsdf.inputs["Metallic"].default_value = met
        bsdf.inputs["Roughness"].default_value = rough
        if em > 0:
            bsdf.inputs["Emission Color"].default_value = (*col, 1)
            bsdf.inputs["Emission Strength"].default_value = em
        m.diffuse_color = (*col, 1)
        RM[n] = m


class RoomGeo:
    """임시 방 도형(벽·선로·전차 상자)을 재질별로 모은다. 좌표는 Unity."""

    def __init__(self):
        self.bms = {}

    def box(self, mat, c, size, yaw=0.0):
        bm = self.bms.setdefault(mat, bmesh.new())
        old = set(bm.verts)
        bmesh.ops.create_cube(bm, size=1.0, matrix=S(*size))
        vs = [v for v in bm.verts if v not in old]
        Mu = T(*c) @ u_rot(0, yaw).to_4x4()
        bmesh.ops.transform(bm, matrix=QM @ Mu, verts=vs)

    def aabb(self, mat, lo, hi):
        self.box(mat, [(a + b) / 2 for a, b in zip(lo, hi)], [b - a for a, b in zip(lo, hi)])

    def build(self, name):
        obs = []
        for mat, bm in self.bms.items():
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            me = bpy.data.meshes.new(name + mat)
            bm.to_mesh(me)
            bm.free()
            me.materials.append(RM[mat])
            ob = bpy.data.objects.new(name + mat, me)
            _link(ob)
            obs.append(ob)
        self.bms = {}
        return obs


def track(g, pts, gauge=1.435, sleeper=lambda x, z: (2.5, 0.0)):
    """pts = [(x, z)] Unity 선로 중심선. 자갈 바닥, 침목, 레일. sleeper(x, z) -> (길이, z 쪽 치우침) 또는 None."""
    segs = []
    for (x0, z0), (x1, z1) in zip(pts, pts[1:]):
        L = math.hypot(x1 - x0, z1 - z0)
        yaw = math.degrees(math.atan2(x1 - x0, z1 - z0))
        segs.append((x0, z0, x1, z1, L, yaw))
    acc = 0.0
    nxt = 0.3
    for x0, z0, x1, z1, L, yaw in segs:
        cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
        g.box("_Ballast", (cx, 0.04, cz), (3.0, 0.08, L + 0.05), yaw)
        nx, nz = (z1 - z0) / L, -(x1 - x0) / L     # 옆 방향
        for s in (-1, 1):
            o = s * (gauge / 2 + 0.035)
            g.box("_Rail", (cx + nx * o, 0.25, cz + nz * o), (0.07, 0.14, L + 0.01), yaw)
        while nxt <= acc + L:
            t = (nxt - acc) / L
            sx, sz = x0 + (x1 - x0) * t, z0 + (z1 - z0) * t
            sl = sleeper(sx, sz)
            if sl:
                g.box("_Sleeper", (sx, 0.13, sz + sl[1]), (sl[0], 0.10, 0.24), yaw)
            nxt += 0.6
        acc += L


class Lib:
    def __init__(self):
        self.items = {}

    def load(self, name, path):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=path)
        new = [o for o in bpy.data.objects if o not in before]
        for o in new:
            o.hide_render = True
            o.hide_set(True)
            if o.type == 'MESH':
                for i, m in enumerate(o.data.materials):
                    base = m.name.split(".")[0] if m else "Body"
                    if name == "Figure":
                        base = "_Figure"
                    o.data.materials[i] = RM.get(base, RM["Body"])
        self.items[name] = new

    def place(self, name, pos, eul=(0, 0, 0), scl=(1, 1, 1)):
        objs = self.items[name]
        mp = {}
        for o in objs:
            n = o.copy()
            _link(n)
            n.hide_render = False
            n.hide_set(False)
            mp[o] = n
        for o, n in mp.items():
            if o.parent in mp:
                n.parent = mp[o.parent]
                n.matrix_parent_inverse = o.matrix_parent_inverse.copy()
        H = u2b(pos, eul, scl)
        for o in objs:
            if o.parent is None:
                mp[o].matrix_world = H @ o.matrix_world
        return {o.name.split(".")[0]: n for o, n in mp.items()}


def aim_child(child, root_eul, local_pitch_yaw):
    """자식(Head)을 회전점 기준으로 Unity 로컬 Euler(pitch, yaw) 만큼 돌린다."""
    bpy.context.view_layer.update()
    Rr = u_rot(*root_eul)
    Rl = u_rot(local_pitch_yaw[0], local_pitch_yaw[1])
    Du = Rr @ Rl @ Rr.transposed()
    Db = (QM3 @ Du @ QM3.transposed()).to_4x4()
    p = child.matrix_world.translation.copy()
    child.matrix_world = T(*p) @ Db @ T(*(-p)) @ child.matrix_world


def head_aim(root_pos, root_eul, pivot_local_u, target):
    """CctvCamera 를 root_pos/root_eul 로 놓았을 때 Head 가 target 을 보게 하는 Head 로컬 (pitch, yaw)."""
    Rr = u_rot(*root_eul)
    piv = Vector(root_pos) + Rr @ Vector(pivot_local_u)
    d_local = Rr.transposed() @ (Vector(target) - piv)
    return look_euler(d_local)


def add_light(kind, pos_u, power, size=(1.0, 1.0), spot=None, color=(1, 1, 1)):
    ld = bpy.data.lights.new("_L", kind)
    ld.energy = power
    ld.color = color
    if kind == 'AREA':
        ld.shape = 'RECTANGLE'
        ld.size, ld.size_y = size
    if kind == 'SPOT':
        ld.spot_size = math.radians(spot[0])
        ld.spot_blend = spot[1]
    if kind in ('POINT', 'SPOT'):
        ld.shadow_soft_size = 0.12
    ob = bpy.data.objects.new("_L", ld)
    _link(ob)
    ob.location = QM3 @ Vector(pos_u)    # 빛은 Blender -Z(아래)를 본다
    return ob


def room_camera(pos_u, pitch, vfov=60.0):
    cd = bpy.data.cameras.new("_RoomCam")
    cd.sensor_fit = 'VERTICAL'
    cd.angle_y = math.radians(vfov)
    cd.clip_start = 0.05
    cam = bpy.data.objects.new("_RoomCam", cd)
    _link(cam)
    R = u_rot(pitch, 0)
    f = QM3 @ (R @ Vector((0, 0, 1)))
    up = QM3 @ (R @ Vector((0, 1, 0)))
    right = f.cross(up)
    M = Matrix((right, up, -f)).transposed().to_4x4()
    cam.matrix_world = T(*(QM3 @ Vector(pos_u))) @ M
    SC.camera = cam
    return cam


def setup_eevee(path, w=1600, h=900):
    sc = SC
    for eng in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT'):
        try:
            sc.render.engine = eng
            break
        except Exception:
            pass
    ee = sc.eevee
    for attr, val in (("taa_render_samples", 128), ("use_shadows", True), ("use_raytracing", False),
                      ("use_bloom", True), ("bloom_intensity", 0.03)):
        try:
            setattr(ee, attr, val)
        except Exception:
            pass
    w_ = bpy.data.worlds.new("_RoomWorld")
    w_.color = (0.004, 0.0045, 0.005)
    try:
        w_.use_nodes = True
        bg = next(n for n in w_.node_tree.nodes if n.type == 'BACKGROUND')
        bg.inputs[0].default_value = (0.004, 0.0045, 0.005, 1)
        bg.inputs[1].default_value = 1.0
    except Exception:
        pass
    sc.world = w_
    sc.view_settings.view_transform = 'AgX'
    try:
        sc.view_settings.look = 'AgX - Medium High Contrast'
    except Exception:
        pass
    sc.view_settings.exposure = 0.0
    sc.render.resolution_x, sc.render.resolution_y = w, h
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'
    sc.render.filepath = path




# ====================================================================
# 조합 그림 (Unity 좌표). 기계실 7 x 12 x 4.2, 창은 z=0 짧은 벽 가운데. 보관소 7 x 9 x 3.0.
# ====================================================================
OFFICE_FBX = os.path.normpath(os.path.join(HERE, "..", "office", "fbx"))
MR_W, MR_D, MR_H = 7.0, 12.0, 4.2
AR_W, AR_D, AR_H = 7.0, 9.0, 3.0


def port_world(tpos, tyaw, side):
    """Tank 의 Port 위치와 바깥 방향(Unity). side 'L' = 로컬 +X, 'R' = -X."""
    R = u_rot(0, tyaw)
    sx = 1.0 if side == "L" else -1.0
    p = Vector(tpos) + R @ Vector((sx * TK_PORT_X, TK_PORT_Y, 0.0))
    d = R @ Vector((sx, 0.0, 0.0))
    return p, d


def yaw_of(d):
    return round(math.degrees(math.atan2(d.x, d.z)), 3) + 0.0


def mech_plan():
    P = []
    tanks = []
    for x, yaw, side in ((1.25, 90, "왼쪽"), (5.75, -90, "오른쪽")):
        for z in (2.5, 6.0, 9.5):
            P.append(("Tank", (x, 0.0, z), (0, yaw, 0), f"{side} 줄, 사다리가 통로 쪽"))
            tanks.append(((x, 0.0, z), yaw))
    for (pa, ya), (pb, yb) in zip(tanks, tanks[1:]):
        if pa[0] != pb[0]:
            continue
        for side in ("L", "R"):
            p, d = port_world(pa, ya, side)
            if d.z > 0.5:
                P.append(("PipeStraight", tuple(p), (0, yaw_of(d), 0), "탱크 사이(Port 위치·방향 그대로)"))
                P.append(("ValveWheel", tuple(p + d * 1.0), (0, 90, 0), "관 가운데, 배관 축(로컬 X)을 z 로"))
    for (pt, yt) in tanks:
        for side in ("L", "R"):
            p, d = port_world(pt, yt, side)
            roll = 0 if pt[0] < 3.5 else 180
            if pt[2] < 3 and d.z < -0.5:
                P.append(("PipeElbow", tuple(p), (0, 180, roll), "창 쪽 끝, 벽으로 꺾임"))
            if pt[2] > 9 and d.z > 0.5:
                P.append(("PipeElbow", tuple(p), (0, 0, roll), "안쪽 끝, 통로로 꺾임"))
                sgn = 1 if pt[0] < 3.5 else -1
                out = p + Vector((sgn * EL_R, 0.0, EL_R))
                P.append(("PipeStraight", tuple(out), (0, 90 * sgn, 0), "가운데 펌프로 가는 모음관"))
    P.append(("PumpSkid", (3.5, 0.0, 9.95), (0, 180, 0), "통로 끝 모음관 바로 앞, 창을 봄"))
    P.append(("Platform", (1.4, 0.0, 11.35), (0, 0, 0), "왼쪽 안쪽 구석, 계단이 통로 쪽(+X)"))
    for x in (5.15, 6.1):
        P.append(("ControlPanel", (x, 0.0, MR_D), (0, 180, 0), "먼 벽 오른쪽"))
    P.append(("GasRack", (MR_W, 0.0, 4.25), (0, -90, 0), "오른쪽 벽, 첫째·둘째 탱크 사이"))
    for x, z, yaw in ((0.42, 3.75, 0), (0.45, 4.38, 25), (0.42, 5.0, 40), (1.0, 4.05, 10), (6.58, 7.55, 10), (6.55, 8.2, 70), (6.0, 7.85, 30)):
        P.append(("Drum", (x, 0.0, z), (0, yaw, 0), "탱크 사이 벽 쪽 드럼통 무리"))
    for k in range(7):
        P.append(("FloorDrain", (3.5, 0.0, 1.6 + 1.2 * k), (0, 0, 0), "통로 가운데"))
    for x in (2.3, 4.7):
        for k in range(5):
            P.append(("DuctRun", (x, MR_H, 2.4 * k), (0, 0, 0), "천장, 통로 양옆"))
    for x in (0.35, MR_W - 0.35):
        for k in range(6):
            P.append(("PipeStraight", (x, 3.3, 2.0 * k), (0, 0, 0), "벽 위 배관 선반"))
    return P


def archive_plan():
    P, SH = [], []
    for k in range(8):
        z = 1.3 + 0.94 * k
        SH.append(("ShelfTall", (0.0, 0.0, z), 90))
        SH.append(("ShelfTall", (AR_W, 0.0, z), -90))
    for z in (4.6, 5.1, 5.6, 6.4, 6.9, 7.4):
        for x in (2.55, 4.4):
            P.append(("MobileShelf", (x, 0.0, z), (0, -90, 0), "압축 서가(열린 쪽이 창), z 5.85~6.15 한 줄만 열림"))
    stacks = [((2.0, 3.6), 4, 4), ((2.5, 3.25), 2, -8), ((4.85, 3.7), 3, 6), ((5.35, 3.35), 1, 20), ((1.15, 2.3), 2, -5), ((5.8, 2.6), 3, 3), ((3.0, 3.9), 1, 12)]
    for (x, z), n, yaw in stacks:
        for i in range(n):
            P.append(("ArchiveBox", (x + 0.01 * i, 0.28 * i, z - 0.008 * i), (0, yaw + 3 * (i % 2), 0), "바닥 상자 더미"))
    P.append(("StepLadder", (3.75, 0.0, 3.75), (0, 160, 0), "압축 서가 앞"))
    P.append(("StepLadder", (6.15, 0.0, 4.2), (0, -90, 0), "오른쪽 서가 앞"))
    return P, SH


def _room_shell(g, W, D, H, floor="_Floor", wall="_Wall"):
    g.aabb(floor, (-0.1, -0.1, -0.1), (W + 0.1, 0.0, D + 0.1))
    g.aabb("_Ceil", (-0.1, H, -0.1), (W + 0.1, H + 0.1, D + 0.1))
    g.aabb(wall, (-0.1, 0.0, D), (W + 0.1, H, D + 0.1))
    g.aabb(wall, (-0.1, 0.0, -0.1), (0.0, H, D + 0.1))
    g.aabb(wall, (W, 0.0, -0.1), (W + 0.1, H, D + 0.1))


def aim_camera(pos_u, target_u, vfov=60.0):
    d = Vector(target_u) - Vector(pos_u)
    yaw = math.degrees(math.atan2(d.x, d.z))
    pitch = math.degrees(math.asin(-d.normalized().y))
    cam = room_camera(pos_u, pitch, vfov)
    R = u_rot(pitch, yaw)
    f = QM3 @ (R @ Vector((0, 0, 1)))
    up = QM3 @ (R @ Vector((0, 1, 0)))
    cam.matrix_world = T(*cam.matrix_world.translation) @ Matrix((f.cross(up), up, -f)).transposed().to_4x4()
    return cam


def render_mech(path, view, amber):
    wipe()
    room_mats()
    lib = Lib()
    for name, _ in MODELS[:11]:
        lib.load(name, os.path.join(FBX_DIR, f"{name}.fbx"))
    g = RoomGeo()
    _room_shell(g, MR_W, MR_D, MR_H, "_FloorMech", "_Concrete")
    for x in (2.55, 4.45):                      # 통로 가장자리 노란 선
        g.aabb("Warn", (x - 0.04, 0.0, 0.3), (x + 0.04, 0.003, 11.0))
    g.aabb("_TubeAmber" if amber else "_Tube", (3.44, MR_H - 0.04, 1.0), (3.56, MR_H, 11.0))      # 통로 위 긴 등
    g.build("_Room")
    for name, pos, eul, note in mech_plan():
        lib.place(name, pos, eul)
    col = (1.0, 0.62, 0.28) if amber else (0.85, 0.92, 1.0)
    for z in (2.5, 6.0, 9.5):
        add_light('AREA', (3.5, MR_H - 0.3, z), 230 if not amber else 160, (1.2, 2.0), color=col)
    add_light('AREA', (3.5, MR_H - 0.02, 6.0), 30 if not amber else 12, (6.5, 11.0), color=col)
    for z in (2.0, 6.0, 10.0):                    # 덕트·천장이 보이게 위쪽 점광원
        add_light('POINT', (3.5, 3.45, z), 45 if not amber else 30, color=col)
    if amber:
        for p in ((1.0, 2.6, 11.5), (6.0, 2.2, 11.6), (0.9, 1.8, 4.4)):
            add_light('POINT', p, 60, color=(1.0, 0.55, 0.2))
    if view == "window":
        aim_camera((3.5, 1.6, -0.25), (3.5, 1.05, 6.0))
    else:
        aim_camera((4.9, 3.45, 0.2), (2.6, 0.3, 7.5))
    setup_eevee(path)
    bpy.ops.render.render(write_still=True)


def render_archive(path):
    wipe()
    room_mats()
    lib = Lib()
    for name in ("MobileShelf", "ArchiveBox", "StepLadder"):
        lib.load(name, os.path.join(FBX_DIR, f"{name}.fbx"))
    lib.load("ShelfTall", os.path.join(OFFICE_FBX, "ShelfTall.fbx"))
    g = RoomGeo()
    _room_shell(g, AR_W, AR_D, AR_H, "_Floor", "_Wall")
    g.aabb("_Tube", (0.8, 2.15, AR_D - 0.02), (6.2, 2.92, AR_D))          # 먼 벽 위 밝은 띠창(역광)
    for x in (1.95, 3.15, 3.8, 5.0):                                      # 바닥 레일(z 방향)
        g.aabb("Trim", (x - 0.03, 0.0, 4.2), (x + 0.03, 0.01, 7.8))
    g.build("_Room")
    plan, shelves = archive_plan()
    for name, pos, eul, note in plan:
        lib.place(name, pos, eul)
    bpy.context.view_layer.update()
    import random
    rnd = random.Random(3)
    for name, pos, yaw in shelves:
        objs = lib.place(name, pos, (0, yaw, 0))
        bpy.context.view_layer.update()
        R = u_rot(0, yaw)
        for k in range(5):
            sp = QM3.transposed() @ objs[f"Slot_{k + 1:02d}"].matrix_world.translation
            n = rnd.choice((2, 2, 2, 1, 0))
            for i in range(n):
                lx = (-0.21 + 0.43 * i) if n == 2 else rnd.uniform(-0.2, 0.2)
                lib.place("ArchiveBox", tuple(sp + R @ Vector((lx, 0.0, 0.02))), (0, yaw + rnd.uniform(-3, 3), 0))
    add_light('AREA', (3.5, AR_H - 0.05, 3.5), 40, (4.0, 3.0), color=(0.85, 0.9, 1.0))
    add_light('AREA', (3.5, AR_H - 0.05, 1.4), 90, (4.0, 1.2), color=(0.9, 0.93, 1.0))   # 앞 채움빛
    L = add_light('AREA', (3.5, 2.5, AR_D - 0.15), 650, (6.0, 1.4), color=(0.95, 0.97, 1.0))
    L.rotation_euler = (math.radians(90), 0, 0)                           # 창 쪽(-z)을 비춘다
    aim_camera((3.45, 1.6, -0.25), (3.45, 1.1, 6.0))
    setup_eevee(path)
    bpy.ops.render.render(write_still=True)


# ---------------- README ----------------
def measure_pipe(name):
    """FBX 를 다시 불러와 관 몸통 지름(플랜지 빼고)과 꺾임 반지름을 잰다."""
    import_raw(os.path.join(FBX_DIR, f"{name}.fbx"))
    pts = [U(o.matrix_world @ v.co) for o in bpy.data.objects if o.type == 'MESH' for v in o.data.vertices]
    if name == "PipeStraight":
        body = [math.hypot(p[0], p[1]) for p in pts if 0.02 < p[2] < 1.98 and not (0.9 < p[2] < 1.1) and math.hypot(p[0], p[1]) < 0.113]
        return 2 * max(body), None
    ds, rs = [], []
    for x, y, z in pts:
        d = math.hypot(EL_R - x, z)
        phi = math.degrees(math.atan2(z, EL_R - x))
        if 20 < phi < 70 and abs(d - EL_R) < 0.14:
            ds.append(d)
            rs.append(math.hypot(d - EL_R, y))
    return 2 * max(rs), (min(ds) + max(ds)) / 2


def write_readme(results, pipes):
    L = []
    L.append("# 기계실 소품 11종 + 보관소 소품 3종 - Blender 스크립트로 생성\n")
    L.append("다시 만들기: `/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_mech.py`  ")
    L.append("결과: `fbx/<이름>.fbx`, `renders/<이름>.png`, 조합 그림 `renders/_mechroom.png`(창에서)·`_mechroom_top.png`(위에서 비스듬히)·`_mechroom_amber.png`(호박빛)·`_archive.png`, 이 README. 표는 매번 FBX 를 다시 불러와 잰 값이다.\n")
    L.append("## 공통\n")
    L.append("- 사무 소품(`../office/`)과 같은 FBX 규칙: 미터, Unity 에서 +Y 위·로컬 +Z 앞, 메쉬는 회전 0·스케일 1, 손자 축 버그를 고친 내보내기 함수.")
    L.append("- 원점은 닿는 면(바닥 가운데 / 바닥의 뒤쪽 가운데 / 밑면 가운데 / 천장 윗면 가운데 / 관 끝 단면 가운데). 모델별 표에 적었다.")
    L.append("- 슬롯: Body / Trim / Dark / Emissive / Glass / Warn / Accent / Paper 중 쓰는 것만. 텍스처 없음, UV 는 Smart UV(66도). 탱크 32분할, 관 16분할.")
    L.append("- 크기는 가로(x) x 높이(y) x 깊이(z), Unity 좌표. '앞에서 볼 때 왼쪽' = Unity +X.\n")
    L.append("## 한눈에 (계약과 차이)\n")
    L.append("| 모델 | 잰 겉 크기 | 계약 | 차이 | 원점 | 자식 / 빈 오브젝트 | 삼각형 |")
    L.append("|---|---|---|---|---|---|---|")
    for r in results:
        name = r["name"]
        size = tuple(round(r["hi"][i] - r["lo"][i], 3) for i in range(3))
        c = CONTRACT[name]
        kids = ", ".join(row["name"] for row in r["rows"] if row["parent"] != "-") or "-"
        lim = 600 if name in SMALL else 2500
        if name in pipes:
            dia, bend = pipes[name]
            cs = "관 지름 0.22" + (", 길이 2.00" if name == "PipeStraight" else ", 꺾임 반지름 0.30")
            got = f"관 지름 {dia:.3f}" + (f", 길이 {size[2]:.3f}" if name == "PipeStraight" else f", 꺾임 반지름 {bend:.3f}")
            dif = max(abs(dia - 0.22), abs(size[2] - 2.0) if name == "PipeStraight" else abs(bend - 0.30))
            L.append(f"| {name} | {size[0]:.3f} x {size[1]:.3f} x {size[2]:.3f} (플랜지 포함) / {got} | {cs} | {dif * 100:.1f} cm | {INFO[name][1]} | {kids} | {r['tris']} / {lim} |")
        else:
            dif = max(abs(size[i] - c[i]) for i in range(3))
            L.append(f"| {name} | {size[0]:.3f} x {size[1]:.3f} x {size[2]:.3f} | {c[0]:.2f} x {c[1]:.2f} x {c[2]:.2f} | {dif * 100:.1f} cm | {INFO[name][1]} | {kids} | {r['tris']} / {lim} |")
    L.append("\n## 모델별\n")
    for r in results:
        name = r["name"]
        desc, origin, note = INFO[name]
        size = tuple(round(r["hi"][i] - r["lo"][i], 3) for i in range(3))
        L.append(f"### {name}\n")
        L.append(f"{desc}  ")
        L.append(f"원점: {origin}. 정면: 로컬 +Z. {note}  ")
        L.append(f"전체 크기 {size[0]:.3f} x {size[1]:.3f} x {size[2]:.3f} (x {r['lo'][0]:+.3f}..{r['hi'][0]:+.3f}, "
                 f"y {r['lo'][1]:+.3f}..{r['hi'][1]:+.3f}, z {r['lo'][2]:+.3f}..{r['hi'][2]:+.3f}). 삼각형 합계 {r['tris']}.\n")
        L.append("| 오브젝트 | 종류 | 부모 | 원점 위치 | 크기 / 방향 | 재질 슬롯 | 삼각형 |")
        L.append("|---|---|---|---|---|---|---|")
        for row in r["rows"]:
            if row["type"] == 'MESH':
                sz = " x ".join(f"{c:.3f}" for c in row["size"])
                flag = "" if row["clean"] else " (회전/스케일 있음!)"
                L.append(f"| {row['name']} | 메쉬 | {row['parent']} | {fmt(row['pos'])} | {sz}{flag} | {', '.join(row['slots'])} | {row['tris']} |")
            else:
                L.append(f"| {row['name']} | 빈 오브젝트 | {row['parent']} | {fmt(row['pos'])} | 로컬 +Z {fmt(row['fwd'])}, +Y {fmt(row['up'])} | - | - |")
        L.append("")

    def table(plan):
        L.append("| 모델 | 위치 (x, y, z) | 회전 Euler | 메모 |")
        L.append("|---|---|---|---|")
        for name, pos, eul, note in plan:
            L.append(f"| {name} | ({pos[0]:.2f}, {pos[1]:.2f}, {pos[2]:.2f}) | ({eul[0]:g}, {eul[1]:g}, {eul[2]:g}) | {note} |")

    L.append("## 기계실 배치 권고\n")
    L.append(f"방 {MR_W:g}(x, 창이 난 짧은 벽) x {MR_D:g}(z) x {MR_H:g}. 원점 = 창 벽·왼쪽 벽·바닥 모서리, 창 눈 (3.5, 1.6, -0.25)에서 +z 를 본다. Unity 좌표, Euler 는 Inspector 값. "
             "가운데 통로 x 2.55~4.45(노란 선, 바닥 배수 격자), 양옆 탱크 세 개씩(z 2.5·6.0·9.5, 사다리가 통로 쪽). 같은 줄 탱크는 Port 끼리 곧은 관 하나(2.0)로 정확히 이어지고, 관 가운데 밸브. "
             "줄 끝은 엘보: 창 쪽은 벽으로, 안쪽은 통로로 꺾여 곧은 관이 가운데(x 3.5)에서 만나 펌프 앞 모음관이 된다. 엘보의 Euler z 180 은 꺾이는 쪽을 뒤집은 것.\n")
    table(mech_plan())
    L.append("\n그림에 쓴 빛(참고): 통로 위 면광원 셋(차가운 흰색, 호박빛 판은 (1.0, 0.62, 0.28)) + 약한 천장 전체 면광원, 호박빛 판은 구석 점광원 셋 추가. 바닥 노란 선은 그림의 임시 도형.\n")
    plan, shelves = archive_plan()
    L.append("## 보관소 배치 권고\n")
    L.append(f"방 {AR_W:g} x {AR_D:g} x {AR_H:g}, 창 눈 (3.45, 1.6, -0.25). 양쪽 벽에 `ShelfTall`(사무 소품) 여덟 개씩(z 1.3 부터 0.94 간격, 왼쪽 yaw 90 / 오른쪽 yaw -90, 칸마다 ArchiveBox 0~2개를 Slot 기준 로컬 x ±0.21에), "
             "가운데에 MobileShelf 두 칸(x 2.55·4.4, yaw -90 이라 열린 쪽이 창을 본다) x 여섯 줄(z 0.5 간격, z 5.85~6.15 한 줄만 열림, 앞에 상자 더미를 둘 바닥). 먼 벽 높이 1.9~2.8 에 밝은 띠창과 창 쪽을 비추는 면광원(역광). 바닥 레일은 그림의 임시 도형.\n")
    L.append("| 모델 | 위치 (x, y, z) | 회전 Euler | 메모 |")
    L.append("|---|---|---|---|")
    for name, pos, yaw in shelves:
        L.append(f"| {name} | ({pos[0]:.2f}, {pos[1]:.2f}, {pos[2]:.2f}) | (0, {yaw}, 0) | 벽 서가 |")
    for name, pos, eul, note in plan:
        L.append(f"| {name} | ({pos[0]:.2f}, {pos[1]:.2f}, {pos[2]:.2f}) | ({eul[0]:g}, {eul[1]:g}, {eul[2]:g}) | {note} |")
    L.append("")
    with open(README, "w") as f:
        f.write("\n".join(L))


def main():
    global SC
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = set(argv[argv.index("--only") + 1].split(",")) if "--only" in argv else None
    rooms_only = "--rooms" in argv
    os.makedirs(FBX_DIR, exist_ok=True)
    os.makedirs(RENDER_DIR, exist_ok=True)
    SC = bpy.context.scene
    SC.unit_settings.system = 'METRIC'
    SC.unit_settings.scale_length = 1.0
    if not rooms_only:
        for name, fn in MODELS:
            if only and name not in only:
                continue
            wipe()
            get_mats()
            root = fn()
            for ob in family(root):
                if ob.type == 'MESH':
                    smart_uv(ob)
            export(root, os.path.join(FBX_DIR, f"{name}.fbx"))
            n = 0
            for ob in family(root):
                if ob.type == 'MESH':
                    ob.data.calc_loop_triangles()
                    n += len(ob.data.loop_triangles)
            print(f"[mech] {name}: {n} tris, objects {[o.name for o in family(root)]}")
            cam = setup_render()
            render(root, cam, os.path.join(RENDER_DIR, f"{name}.png"))
        print(f"[mech] broken parts: {len(BROKEN)}")
    if only:
        return
    render_mech(os.path.join(RENDER_DIR, "_mechroom.png"), "window", False)
    render_mech(os.path.join(RENDER_DIR, "_mechroom_top.png"), "top", False)
    render_mech(os.path.join(RENDER_DIR, "_mechroom_amber.png"), "window", True)
    render_archive(os.path.join(RENDER_DIR, "_archive.png"))
    if rooms_only:
        return
    results = [verify_one(name) for name, _ in MODELS]
    pipes = {n: measure_pipe(n) for n in ("PipeStraight", "PipeElbow")}
    write_readme(results, pipes)
    for r in results:
        lim = 600 if r["name"] in SMALL else 2500
        size = tuple(round(r["hi"][i] - r["lo"][i], 3) for i in range(3))
        bad = [row["name"] for row in r["rows"] if row["type"] == 'MESH' and not row["clean"]]
        print(f"[verify] {r['name']}: tris {r['tris']}/{lim} size {size} contract {CONTRACT[r['name']]} unclean {bad}")
    print(f"[verify] pipes {pipes}")


main()
