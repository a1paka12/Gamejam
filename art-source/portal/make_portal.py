# "인간 실격" 복도 마감 7종(격벽 문틀 4 + 모서리 마감 3)을 만들어 fbx/<이름>.fbx, renders/<이름>.png, README.md 로 저장하고,
# 복도 조합 그림 renders/_portal_front.png, _portal_side.png, _corners.png 를 그린다.
#
#   /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_portal.py
#   ... --python make_portal.py -- --only PortalHeader     (일부 모델만, README·조합 그림은 쓰지 않는다)
#   ... --python make_portal.py -- --rooms                 (모델은 두고 조합 그림만 다시)
#
# 도우미·내보내기·다시 불러오기 확인은 ../mech/make_mech.py(← office ← set)와 같다.
# 모델은 "게임 좌표"(x = 오른쪽, y = 위, z = 정면)로 짓고 Blender 로 넘길 때 (x, y, z) -> (x, -z, y). Unity x = -게임 x.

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
# 격벽 문틀(복도 꺾임 고리) 4종. 게임 좌표: x 오른쪽, y 위, z 앞(복도 진행 방향).
# 통로 쪽 면 = 게임 +x = Unity -X.
# ====================================================================
PT_H, PT_D2 = 3.30, 0.70       # 기둥 높이, 깊이 반
PT_C = 0.10                    # 통로 쪽 세로 모서리 모따기
KICK = 0.25                    # 걷어차임 판 높이


def poly_offset(pts, d):
    """볼록 다각형(반시계)을 바깥으로 d 만큼."""
    n = len(pts)
    lines = []
    for i in range(n):
        (x0, y0), (x1, y1) = pts[i], pts[(i + 1) % n]
        ex, ey = x1 - x0, y1 - y0
        L = math.hypot(ex, ey)
        nx, ny = ey / L, -ex / L
        lines.append(((x0 + nx * d, y0 + ny * d), (ex, ey)))
    out = []
    for i in range(n):
        (p, u), (q, v) = lines[i - 1], lines[i]
        den = u[0] * v[1] - u[1] * v[0]
        t = ((q[0] - p[0]) * v[1] - (q[1] - p[1]) * v[0]) / den
        out.append((p[0] + u[0] * t, p[1] + u[1] * t))
    return out


def ccw(pts):
    a = sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))
    return pts if a > 0 else list(reversed(pts))


def core_plan(x0, pf, d):
    """좁은 기둥 몸통의 평면(x, z): 통로 쪽 두 모서리는 크게 모따기, 바깥쪽은 작게."""
    c = PT_C
    return ccw([(x0, -d + 0.02), (x0 + 0.02, -d), (pf - c, -d), (pf, -d + c), (pf, d - c), (pf - c, d), (x0 + 0.02, d), (x0, d - 0.02)])


def pillar_core(parts, x0, pf):
    """좁은 기둥 한 덩어리. 바깥 덧붙이(패킹 1.4cm, 걷어차임 테 0.8cm)까지 x0..pf 안에 들게 몸통을 줄인다."""
    x0, pf = x0 + 0.008, pf - 0.014
    d = PT_D2 - 0.009
    plan = core_plan(x0, pf, d)

    def body(bm):
        slab_plan(bm, plan, 0.0, PT_H)
    def body_cut(bm):
        for zf in (-d, d):
            s = 1 if zf > 0 else -1
            zz = sorted((zf - s * 0.012, zf + s * 0.02))
            for y0, y1 in ((0.34, 1.30), (1.42, 2.62), (2.74, 3.18)):        # 들어간 판
                bx(bm, x0 + 0.07, pf - PT_C - 0.05, y0, y1, *zz)
            for y in (0.29, 1.36, 2.68):                                     # 가로 이음 홈
                bx(bm, x0 - 0.01, pf - PT_C + 0.01, y - 0.003, y + 0.003, *sorted((zf - s * 0.006, zf + s * 0.02)))
            bx(bm, x0 + 0.075, x0 + 0.185, 2.20, PT_H + 0.01, *sorted((zf - s * 0.04, zf + s * 0.02)))   # 케이블 덕트 홈
        bx(bm, pf - 0.012, pf + 0.02, 0.30, 2.60, 0.015, 0.065)               # 빛 띠 홈(통로 쪽)
        for y in (1.36, 2.68):
            bx(bm, pf - 0.006, pf + 0.02, y - 0.003, y + 0.003, -d + PT_C, d - PT_C)
    parts.append(part(body, 0.006, 2, cut=body_cut))

    def kick(bm):
        slab_plan(bm, poly_offset(plan, 0.006), 0.0, KICK, "Dark")
        slab_plan(bm, poly_offset(plan, 0.008), KICK - 0.004, KICK + 0.008, "Trim")      # 판 위 테
    parts.append(part(kick, 0.002, 1))

    def strips(bm):
        bx(bm, pf - 0.004, pf + 0.014, KICK + 0.01, PT_H, -0.085, -0.025, "Dark")         # 고무 패킹 띠
        bx(bm, pf - 0.012, pf - 0.006, 0.30, 2.60, 0.015, 0.065, "Trim")                 # 빛 띠 홈 바닥
        bx(bm, pf - 0.006, pf - 0.003, 0.30, 2.60, 0.025, 0.055, "Emissive")             # 가는 세로 빛 띠(폭 3cm)
        for s in (-1, 1):                                                                # 모따기 면 Trim 띠
            cx, cz = pf - PT_C / 2 + 0.0025, s * (d - PT_C / 2 + 0.0025)
            box(bm, 0.07, PT_H - KICK - 0.01, 0.005, T(cx, (PT_H + KICK) / 2 + 0.005, cz) @ RY(45 * s), "Trim")
        box(bm, 0.004, 0.06, 0.34, T(pf + 0.007, KICK / 2, 0.25) @ RX(28), "Warn")      # 경고 사선(통로 쪽)
        for zf in (-d, d):
            s = 1 if zf > 0 else -1
            box(bm, 0.30, 0.055, 0.004, T(pf - PT_C - 0.18, KICK / 2, zf + s * 0.007) @ RZ(-24 * s), "Warn")
            bx(bm, x0 + 0.08, x0 + 0.18, 2.20, PT_H, *sorted((zf - s * 0.035, zf + s * 0.004)), "Body")   # 케이블 덕트 덮개
            for y in (2.45, 2.85, 3.2):
                bx(bm, x0 + 0.072, x0 + 0.188, y - 0.012, y + 0.012, *sorted((zf, zf + s * 0.007)), "Trim")
            px = pf - PT_C - 0.16                                                        # 어깨 높이 명판 칸 + 볼트 넷
            bx(bm, px - 0.10, px + 0.10, 1.50, 1.60, *sorted((zf - s * 0.004, zf + s * 0.005)), "Trim")
            bx(bm, px - 0.085, px + 0.085, 1.512, 1.588, *sorted((zf + s * 0.004, zf + s * 0.0065)), "Paper")
            for bxp in (px - 0.092, px + 0.092):
                for by in (1.509, 1.591):
                    cyl(bm, 0.0055, 0.004, 6, T(bxp, by, zf + s * 0.007), "Trim", 'Z', rot=30)
    parts.append(part(strips, 0.0, 1))



def build_pillar():
    parts = []
    pillar_core(parts, -0.30, 0.30)
    return make_object("PortalPillar", parts)


def build_pillar_wide():
    parts = []
    pillar_core(parts, 0.042, 0.65)
    d = PT_D2 - 0.021           # 덧댄 판은 몸통보다 1.2cm 들어가 있다(이음이 그림자로 보인다)
    x0, x1 = -0.644, 0.044

    def plate(bm):
        bx(bm, x0, x1, 0.0, PT_H, -d, d)
    def plate_cut(bm):
        for zf in (-d, d):
            s = 1 if zf > 0 else -1
            zz = sorted((zf - s * 0.012, zf + s * 0.02))
            for y0, y1 in ((0.34, 1.80), (1.92, 3.18)):
                bx(bm, x0 + 0.06, x1 - 0.06, y0, y1, *zz)
            for i in range(6):                                                # 아래 판 통풍 슬릿
                y = 0.55 + i * 0.05
                bx(bm, x0 + 0.16, x1 - 0.16, y, y + 0.018, *sorted((zf - s * 0.03, zf + s * 0.02)))
    parts.append(part(plate, 0.006, 2, cut=plate_cut))

    def plate_kick(bm):
        for zf in (-d, d):
            s = 1 if zf > 0 else -1
            bx(bm, x0 - 0.004, x1, 0.0, KICK, *sorted((zf, zf + s * 0.006)), "Dark")
            bx(bm, x0 - 0.004, x1, KICK - 0.004, KICK + 0.008, *sorted((zf, zf + s * 0.008)), "Trim")
            bx(bm, x0 + 0.155, x1 - 0.155, 0.53, 0.86, *sorted((zf - s * 0.028, zf - s * 0.024)), "Dark")   # 슬릿 뒤
        bx(bm, x0 - 0.006, x0, 0.0, KICK, -d, d, "Dark")
    parts.append(part(plate_kick, 0.0, 1))
    return make_object("PortalPillarWide", parts)


# ====================================================================
# PortalHeader (밑면 가운데 = 통로 윗선)
# ====================================================================
HD_W2, HD_H = 1.80, 0.50


def build_header():
    d = PT_D2 - 0.0095
    W = HD_W2 - 0.008          # 끝면 패킹 0.8cm 를 더해 3.60
    parts = []
    prof = [(-d, 0.06), (-d + 0.06, 0.0), (d - 0.06, 0.0), (d, 0.06), (d, HD_H), (-d, HD_H)]

    def beam_(bm):
        slab_side(bm, prof, -W, W)
    def beam_cut(bm):
        for zf in (-d, d):
            s = 1 if zf > 0 else -1
            bx(bm, -1.56, 1.56, 0.12, 0.34, *sorted((zf - s * 0.012, zf + s * 0.02)))          # 들어간 띠
            bx(bm, -1.62, 1.62, 0.385, 0.475, *sorted((zf - s * 0.03, zf + s * 0.02)))         # 케이블 덕트 홈
            for x in (-1.64, 1.64):                                                             # 끝 턱 이음
                bx(bm, x - 0.003, x + 0.003, -0.01, HD_H + 0.01, *sorted((zf - s * 0.006, zf + s * 0.02)))
        for z in (-0.28, 0.28):                                                                 # 밑면 홈
            bx(bm, -1.58, 1.58, -0.01, 0.008, z - 0.012, z + 0.012)
        for x in (-1.64, 1.64):
            bx(bm, x - 0.003, x + 0.003, -0.01, 0.006, -d, d)
    parts.append(part(beam_, 0.006, 2, cut=beam_cut))

    def detail(bm):
        for zf in (-d, d):
            s = 1 if zf > 0 else -1
            bx(bm, -1.60, 1.60, 0.39, 0.47, *sorted((zf - s * 0.026, zf + s * 0.003)), "Body")       # 덕트 덮개
            for x in (-1.2, -0.6, 0.6, 1.2):
                bx(bm, x - 0.015, x + 0.015, 0.383, 0.477, *sorted((zf, zf + s * 0.006)), "Trim")
            bx(bm, -0.30, 0.30, 0.17, 0.30, *sorted((zf - s * 0.012, zf + s * 0.006)), "Trim")       # 표시등 상자
            bx(bm, -0.27, 0.27, 0.205, 0.265, *sorted((zf + s * 0.006, zf + s * 0.008)), "Dark")
            for x in (-1.74, -1.70, 1.70, 1.74):                                                    # 끝 턱 볼트
                for y in (0.12, 0.38):
                    cyl(bm, 0.007, 0.004, 6, T(x, y, zf + s * 0.002), "Trim", 'Z', rot=30)
        for s in (-1, 1):                                                                           # 끝면 패킹(기둥과 맞물림)
            bx(bm, *sorted((s * W, s * HD_W2)), 0.0, HD_H, -d + 0.06, d - 0.06, "Dark")
        for z in (-0.28, 0.28):
            bx(bm, -1.58, 1.58, 0.0, 0.004, z - 0.008, z + 0.008, "Dark")
        for s in (-1, 1):                                                                           # 밑 모따기 면 Trim 띠
            box(bm, 2 * W - 0.02, 0.005, 0.07, T(0, 0.03 - 0.0025, s * (d - 0.03 + 0.0025)) @ RX(45 * s), "Trim")
    parts.append(part(detail, 0.0, 1))
    root = make_object("PortalHeader", parts)

    def lamp(bm):
        for zf in (-d, d):
            s = 1 if zf > 0 else -1
            bx(bm, -0.24, 0.24, 0.222, 0.248, *sorted((zf + s * 0.008, zf + s * 0.0095)), "Emissive")
    make_object("Lamp", [part(lamp, 0.0, 1)], pivot=(0.0, 0.235, 0.0), parent=root)
    return root


# ====================================================================
# PortalSill
# ====================================================================
def build_sill():
    d = PT_D2
    parts = []

    def plate(bm):
        slab_plan(bm, rrect_pts(2 * HD_W2, 2 * d, 0.02, 2), 0.0, 0.03)
    def plate_cut(bm):
        for i in range(13):
            z = -0.54 + i * 0.09
            bx(bm, -1.56, 1.56, 0.024, 0.04, z - 0.007, z + 0.007)
        for s in (-1, 1):
            bx(bm, *sorted((s * 1.60, s * 1.77)), 0.026, 0.04, -0.62, 0.62)
    parts.append(part(plate, 0.004, 1, cut=plate_cut))

    def detail(bm):
        for s in (-1, 1):
            bx(bm, *sorted((s * 1.602, s * 1.768)), 0.025, 0.0295, -0.618, 0.618, "Warn")
            for zf in (-d, d):
                bx(bm, -1.79, 1.79, 0.0, 0.03, *sorted((zf, zf - (1 if zf > 0 else -1) * 0.025)), "Trim")
    parts.append(part(detail, 0.0, 1))
    return make_object("PortalSill", parts)


# ====================================================================
# 모서리 마감 3종 — Unity 좌표로 짓고 마지막에 x 를 뒤집는다(계약의 +X·+Z 를 그대로 읽게)
# ====================================================================
def unity_x(build):
    def f(bm):
        build(bm)
        bmesh.ops.scale(bm, vec=(-1.0, 1.0, 1.0), verts=bm.verts[:])
    return f


CG_W, CG_T, CG_B = 0.14, 0.03, 0.90     # 날개 폭, 범퍼 두께, 범퍼 높이


def l_plan(w, t, c):
    """볼록 모서리를 감싸는 L 자 평면(x, z). 바깥 모서리(-t, -t)는 c 만큼 모따기."""
    return [(w, -t), (w, 0.0), (0.0, 0.0), (0.0, w), (-t, w), (-t, -t + c), (-t + c, -t)]


def build_corner_guard():
    H = 3.30
    parts = []

    @unity_x
    def bumper(bm):
        slab_plan(bm, l_plan(CG_W, CG_T, 0.026), 0.0, CG_B - 0.012, "Dark")
    parts.append(part(bumper, 0.004, 2))

    @unity_x
    def cap(bm):
        slab_plan(bm, l_plan(CG_W, CG_T + 0.004, 0.028), CG_B - 0.012, CG_B, "Trim")        # 위 테
    parts.append(part(cap, 0.0015, 1))

    @unity_x
    def angle(bm):
        slab_plan(bm, l_plan(CG_W - 0.02, 0.008, 0.008), CG_B, H, "Trim")
    parts.append(part(angle, 0.0015, 1))

    @unity_x
    def detail(bm):
        # 경고 사선 한 줄(두 날개에 이어지게)
        box(bm, 0.16, 0.05, 0.004, T(0.06, 0.48, -CG_T - 0.002) @ RZ(-30), "Warn")
        box(bm, 0.004, 0.05, 0.16, T(-CG_T - 0.002, 0.48 - 0.07, 0.06) @ RX(30), "Warn")
        for y in (1.25, 1.95, 2.65, 3.15):                       # 볼트(앵글 두 날개)
            cyl(bm, 0.008, 0.004, 6, T(0.07, y, -0.010), "Trim", 'Z', rot=30)
            cyl(bm, 0.008, 0.004, 6, T(-0.010, y, 0.07), "Trim", 'X', rot=30)
        bx(bm, 0.025, 0.125, 1.46, 1.54, -0.013, -0.006, "Trim")      # 1.5m 표지 칸
        bx(bm, 0.03, 0.12, 1.465, 1.535, -0.0145, -0.012, "Paper")
    parts.append(part(detail, 0.0, 1))
    return make_object("CornerGuardOut", parts)


def build_corner_fill():
    H, W = 3.30, 0.16
    tri = [(0.0, 0.0), (W, 0.0), (W, 0.012), (0.012, W), (0.0, W)]
    parts = []

    @unity_x
    def body(bm):
        slab_plan(bm, tri, 0.12, H, "Body")
        slab_plan(bm, [(0.0, 0.0), (W, 0.0), (W, 0.016), (0.016, W), (0.0, W)], 0.0, 0.12, "Dark")
    parts.append(part(body, 0.003, 1))

    @unity_x
    def conduits(bm):
        n = Vector((1, 0, 1)).normalized()
        for off in (-0.028, 0.028):
            p = Vector((0.086, 0.0, 0.086)) + Vector((1, 0, -1)).normalized() * off + n * 0.012
            cyl(bm, 0.011, H - 0.12, 8, T(p.x, (H + 0.12) / 2, p.z), "Dark", 'Y', rot=22.5)
        for y in (0.45, 1.05, 1.65, 2.25, 2.85):
            c = Vector((0.086, y, 0.086)) + n * 0.014
            box(bm, 0.09, 0.025, 0.012, T(c.x, y, c.z) @ RY(45), "Trim")
    parts.append(part(conduits, 0.0, 1))
    return make_object("CornerFillIn", parts)


def build_ceiling_cove():
    L = 2.0
    outer = [(0.07, -0.17), (0.07, -0.20), (0.16, -0.20), (0.22, -0.14), (0.22, 0.0)]
    inner = [(0.214, 0.0), (0.214, -0.1375), (0.1575, -0.194), (0.076, -0.194), (0.076, -0.17)]
    parts = []

    @unity_x
    def cover(bm):
        prism(bm, outer + inner, 0.0, L, slot="Body")
    parts.append(part(cover, 0.002, 1))

    @unity_x
    def inside(bm):
        for x in (0.026, 0.052):
            cyl(bm, 0.011, L, 8, T(x, -0.17, L / 2), "Dark", 'Z', rot=22.5)
        for z in (0.25, 0.75, 1.25, 1.75):                      # 받침 띠
            prism(bm, [(0.0, -0.15), (0.0, -0.188), (0.072, -0.188), (0.21, -0.12), (0.21, -0.1), (0.07, -0.15)], z - 0.012, z + 0.012, slot="Trim")
        bx(bm, 0.0, 0.012, -0.20, 0.0, 0.0, L, "Dark")         # 벽 쪽 고무 띠(그림자 선)
    parts.append(part(inside, 0.0, 1))
    root = make_object("CeilingCove", parts)

    @unity_x
    def glow(bm):
        bx(bm, 0.08, 0.10, -0.2025, -0.2005, 0.02, L - 0.02, "Emissive")
    make_object("Glow", [part(glow, 0.0, 1)], pivot=(-0.09, -0.2015, L / 2), parent=root)
    return root


MODELS = [("PortalPillar", build_pillar), ("PortalPillarWide", build_pillar_wide),
          ("PortalHeader", build_header), ("PortalSill", build_sill),
          ("CornerGuardOut", build_corner_guard), ("CornerFillIn", build_corner_fill), ("CeilingCove", build_ceiling_cove)]
LIMIT = {"CornerGuardOut": 600, "CornerFillIn": 600, "CeilingCove": 600}
CONTRACT = {"PortalPillar": (0.60, 3.30, 1.40), "PortalPillarWide": (1.30, 3.30, 1.40),
            "PortalHeader": (3.60, 0.50, 1.40), "PortalSill": (3.60, 0.03, 1.40),
            "CornerGuardOut": (0.17, 3.30, 0.17), "CornerFillIn": (0.16, 3.30, 0.16), "CeilingCove": (0.22, 0.20, 2.00)}
INFO = {
    "PortalPillar": ("좁은 격벽 기둥. 통로 쪽(Unity -X) 세로 모서리 둘은 10cm 모따기에 Trim 띠, 앞뒤 면에 들어간 판 셋과 가로 이음 홈, 바깥쪽 위로 케이블 덕트(덮개·죔쇠), 어깨 높이 명판 칸(Paper)과 볼트 넷, "
                     "통로 쪽 면에 고무 패킹 띠(Dark)와 그 옆 세로 빛 띠 홈, 아래 0.25m 걷어차임 판(Dark, 위 Trim 테)에 경고 사선 한 줄(Warn).",
                     "바닥 가운데", "통로 쪽 면 = Unity -X(x -0.30). 반대쪽 기둥은 X 스케일 -1."),
    "PortalPillarWide": ("넓은 기둥. 좁은 기둥과 같은 몸통(통로 쪽 0.60)에 바깥쪽 판 한 장(0.70, 1.2cm 들어감, 이음으로 구분)이 붙은 모양. 덧댄 판은 들어간 판 둘, 아래 통풍 슬릿, 걷어차임 판.",
                         "바닥 가운데", "통로 쪽 면 = Unity -X(x -0.65). 몸통 x -0.65..-0.042, 덧댄 판 -0.044..+0.65(사이 2mm 이음)."),
    "PortalHeader": ("위 보. 밑면 앞뒤 모서리 6cm 모따기, 앞뒤 면에 들어간 띠와 위쪽 케이블 덕트(덮개, Trim 죔쇠), 가운데 납작한 표시등 상자(Trim, Dark 창), 양 끝 턱(이음 홈, 볼트, 끝면 Dark 패킹), 밑면 홈 둘.",
                     "밑면 가운데(밑면 = 통로 윗선)", "자식 Lamp = 앞뒤 표시등 창의 Emissive 띠(0.48 x 0.026), 원점 (0, 0.235, 0)."),
    "PortalSill": ("문턱 판. 둥근 모서리, 미끄럼 방지 홈 13줄, 양 끝 Warn 띠, 앞뒤 Trim 코.", "밑면 가운데", "-"),
    "CornerGuardOut": ("볼록 모서리 보호대. 날개 0.14 두 장, 바깥 모서리 2.6cm 모따기. 아래 0.9m 두께 3cm 범퍼(Dark, 위 Trim 테)에 두 날개를 잇는 경고 사선 한 줄, 그 위 두께 8mm 금속 앵글(Trim)에 볼트, 1.5m 표지 칸(Paper).",
                       "바닥, 모서리 선 위", "날개가 +X(벽 면 z=0 위)와 +Z(벽 면 x=0 위)로 뻗고, 벽은 x>0·z>0 쪽. 겉 크기 0.17 = 날개 0.14 + 두께 0.03."),
    "CornerFillIn": ("오목 모서리 채움. 45도 판(Body, 벽 쪽 1.2cm 턱), 판 앞을 타고 오르는 전선관 두 줄(Dark)과 0.6m 간격 고정 띠(Trim), 아래 0.12m 는 Dark(걸레받이 높이).",
                     "바닥, 오목 모서리 선 위", "몸통이 +X·+Z(방 안쪽)로 나온다."),
    "CeilingCove": ("천장 몰딩 겸 케이블 트레이. 꺾인 덮개 판(두께 6mm, 아래 0.20·밖 0.22, 바깥 아래 모서리 모따기), 벽 쪽 틈으로 보이는 가는 배관 두 줄(Dark), 0.5m 간격 받침 띠(Trim), 벽 닿는 Dark 고무 띠.",
                    "벽-천장 선 위의 시작점", "+Z 로 2.0, 몸통은 +X(방 쪽)·-Y. 자식 Glow = 밑면 안쪽 빛 띠(폭 2cm, Emissive, 끌 수 있게 따로)."),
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


ROOM_MAT_DEF = {   # 이름: (선형 색, 금속, 거칠기, 발광 세기). 프로젝트 문틀(밝은 회색~남회색)에 맞춘 그림용 색
    "Body": ((0.20, 0.22, 0.26), 0.25, 0.5, 0.0),
    "Trim": ((0.50, 0.52, 0.56), 0.8, 0.35, 0.0),
    "Dark": ((0.012, 0.013, 0.016), 0.0, 0.7, 0.0),
    "Emissive": ((0.75, 0.88, 1.0), 0.0, 0.5, 4.0),
    "Glass": ((0.03, 0.045, 0.055), 0.0, 0.06, 0.0),
    "Warn": ((0.72, 0.50, 0.04), 0.0, 0.5, 0.0),
    "Accent": ((0.0242, 0.0423, 0.107), 0.05, 0.5, 0.0),
    "Paper": ((0.693, 0.672, 0.604), 0.0, 0.8, 0.0),
    "_Wall2": ((0.036, 0.041, 0.056), 0.0, 0.75, 0.0),
    "_Panel": ((0.36, 0.38, 0.41), 0.0, 0.6, 0.0),
    "_Seam": ((0.015, 0.016, 0.02), 0.0, 0.8, 0.0),
    "_Base": ((0.008, 0.008, 0.01), 0.0, 0.6, 0.0),
    "_Floor": ((0.04, 0.042, 0.047), 0.05, 0.55, 0.0),
    "_Ceil": ((0.02, 0.022, 0.026), 0.0, 0.9, 0.0),
    "_Tube": ((0.9, 0.95, 1.0), 0.0, 0.5, 10.0),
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



# ====================================================================
# 조합 그림 (Unity 좌표)
# ====================================================================
CW, CH = 4.2, 3.3          # 복도 폭·높이
Z0 = 5.0                   # 문틀 위치


def portal_plan():
    return [
        ("PortalPillar", (0.0, 0.0, Z0), (0, 0, 0), (-1, 1, 1), "왼쪽 벽, X 를 뒤집어 통로 쪽 면이 +X(x 0.30)"),
        ("PortalPillarWide", (3.9 + 0.65, 0.0, Z0), (0, 0, 0), (1, 1, 1), "오른쪽, 통로 쪽 면 x 3.90, 바깥 판은 벽(x 4.2) 너머까지"),
        ("PortalHeader", (2.1, CH - 0.5, Z0), (0, 0, 0), (1, 1, 1), "두 기둥 통로 쪽 면 사이(0.30~3.90 = 3.60)"),
        ("PortalSill", (2.1, 0.0, Z0), (0, 0, 0), (1, 1, 1), "바닥"),
    ]


def corner_plan():
    P = [("CornerGuardOut", (2.4, 0.0, 6.0), (0, 90, 0), (1, 1, 1), "볼록 모서리(벽 덩어리는 x>2.4, z<6.0)"),
         ("CornerFillIn", (0.0, 0.0, 8.4), (0, 90, 0), (1, 1, 1), "오목 모서리(방은 x>0, z<8.4)")]
    for z in (0.4, 2.4, 4.4, 6.4):
        P.append(("CeilingCove", (0.0, CH, z), (0, 0, 0), (1, 1, 1), "왼쪽 벽 천장선, 2.0 간격, 오목 모서리(z 8.4)까지"))
    return P


def _lib_all():
    lib = Lib()
    for name, _ in MODELS:
        lib.load(name, os.path.join(FBX_DIR, f"{name}.fbx"))
    return lib


def _wall_dress(g, x, z0, z1, side):
    """벽 한 면: 검은 걸레받이와 가로 이음 선."""
    s = 1 if side > 0 else -1
    lo, hi = sorted((x, x + s * 0.015))
    g.aabb("_Base", (lo, 0.0, z0), (hi, 0.12, z1))
    lo, hi = sorted((x, x + s * 0.004))
    for y in (1.2, 2.4):
        g.aabb("_Seam", (lo, y - 0.004, z0), (hi, y + 0.004, z1))


def render_portal(path, view):
    wipe()
    room_mats()
    lib = _lib_all()
    g = RoomGeo()
    g.aabb("_Floor", (-1.0, -0.1, -0.1), (CW + 1.0, 0.0, 12.0))
    g.aabb("_Ceil", (-1.0, CH, -0.1), (CW + 1.0, CH + 0.1, 12.0))
    g.aabb("_Wall2", (-0.3, 0.0, -0.1), (0.0, CH, 12.0))
    g.aabb("_Wall2", (CW, 0.0, -0.1), (CW + 0.3, CH, 12.0))
    g.aabb("_Wall2", (-0.3, 0.0, 12.0), (CW + 0.3, CH, 12.2))
    _wall_dress(g, 0.0, 0.0, 12.0, 1)
    _wall_dress(g, CW, 0.0, 12.0, -1)
    g.aabb("_Panel", (0.0, 0.3, 1.6), (0.02, 2.2, 2.9))                       # 팀원 벽 판 비슷한 밝은 판
    g.aabb("_Panel", (CW - 0.02, 0.3, 7.6), (CW, 2.2, 8.9))
    for z in (2.5, 8.5):
        g.aabb("_Tube", (1.5, CH - 0.02, z - 0.6), (2.7, CH, z + 0.6))
    g.build("_Room")
    for name, pos, eul, scl, note in portal_plan():
        lib.place(name, pos, eul, scl)
    for z in (2.5, 8.5):
        add_light('AREA', (2.1, CH - 0.05, z), 150, (1.2, 1.2), color=(0.85, 0.92, 1.0))
    add_light('AREA', (2.1, CH - 0.03, 6.0), 20, (4.0, 11.0), color=(0.8, 0.86, 1.0))
    if view == "front":
        aim_camera((2.1, 1.6, Z0 - 3.5), (2.1, 1.82, Z0))
    else:
        aim_camera((0.9, 1.6, Z0 - 2.7), (3.7, 1.35, Z0 + 0.3))
    setup_eevee(path)
    bpy.ops.render.render(write_still=True)


def render_corners(path, with_parts):
    wipe()
    room_mats()
    lib = _lib_all()
    g = RoomGeo()
    g.aabb("_Floor", (-0.5, -0.1, -0.5), (9.5, 0.0, 9.0))
    g.aabb("_Ceil", (-0.5, CH, -0.5), (9.5, CH + 0.1, 9.0))
    g.aabb("_Wall2", (-0.3, 0.0, -0.5), (0.0, CH, 8.7))                # 왼쪽 벽
    g.aabb("_Wall2", (-0.3, 0.0, 8.4), (9.5, CH, 8.7))                 # 먼 벽
    g.aabb("_Wall2", (2.4, 0.0, -0.5), (9.5, CH, 6.0))                 # 볼록 모서리 덩어리
    _wall_dress(g, 0.0, -0.5, 8.4, 1)
    _wall_dress(g, 2.4, -0.5, 6.0, -1)
    g.aabb("_Base", (0.0, 0.0, 8.385), (9.5, 0.12, 8.4))
    g.aabb("_Base", (2.4, 0.0, 6.0), (9.5, 0.12, 6.015))
    g.aabb("_Panel", (0.0, 0.3, 2.2), (0.02, 2.2, 3.4))
    for z in (1.5, 4.5, 7.2):
        g.aabb("_Tube", (0.9, CH - 0.02, z - 0.45), (1.5, CH, z + 0.45))
    g.build("_Room")
    if with_parts:
        for name, pos, eul, scl, note in corner_plan():
            lib.place(name, pos, eul, scl)
    for z in (1.5, 4.5, 7.2):
        add_light('AREA', (1.2, CH - 0.05, z), 130, (0.6, 0.9), color=(0.85, 0.92, 1.0))
    add_light('AREA', (4.5, CH - 0.05, 7.2), 60, (2.0, 0.8), color=(0.85, 0.92, 1.0))
    add_light('AREA', (1.7, CH - 0.05, 5.4), 70, (0.6, 0.6), color=(0.85, 0.92, 1.0))      # 볼록 모서리 위 등
    add_light('AREA', (2.0, CH - 0.03, 4.0), 12, (4.0, 8.0), color=(0.8, 0.86, 1.0))
    aim_camera((0.7, 1.6, 2.6), (2.05, 1.45, 7.0))
    setup_eevee(path, 1200, 900)
    bpy.ops.render.render(write_still=True)


def side_by_side(a, b, out):
    import numpy as np
    ia, ib = bpy.data.images.load(a), bpy.data.images.load(b)
    w, h = ia.size
    pa = np.array(ia.pixels[:]).reshape(h, w, 4)
    pb = np.array(ib.pixels[:]).reshape(h, w, 4)
    gap = np.ones((h, 12, 4))
    pix = np.concatenate([pa, gap, pb], axis=1)
    im = bpy.data.images.new("_sbs", 2 * w + 12, h)
    im.pixels = pix.ravel()
    im.filepath_raw = out
    im.file_format = 'PNG'
    im.save()


# ---------------- README ----------------
def write_readme(results):
    L = []
    L.append("# 복도 마감 7종(격벽 문틀 4 + 모서리 3) - Blender 스크립트로 생성\n")
    L.append("다시 만들기: `/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_portal.py`  ")
    L.append("결과: `fbx/<이름>.fbx`, `renders/<이름>.png`, 조합 그림 `renders/_portal_front.png`·`_portal_side.png`·`_corners.png`(왼쪽 부품 없음 / 오른쪽 부품 있음), 이 README. 표는 매번 FBX 를 다시 불러와 잰 값이다.\n")
    L.append("## 공통\n")
    L.append("- 다른 묶음과 같은 FBX 규칙: 미터, Unity 에서 +Y 위·로컬 +Z 앞, 메쉬는 회전 0·스케일 1, 손자 축 버그를 고친 내보내기 함수.")
    L.append("- 슬롯: Body / Trim / Dark / Emissive / Warn / Paper 중 쓰는 것만. 텍스처 없음, UV 는 Smart UV(66도). 삼각형 한도: 문틀 2,500, 모서리 600.")
    L.append("- 늘려 쓰는 축(기둥·보 높이 Y 0.95~1.12, 넓은 기둥·보 폭 X 0.9~1.1, 몰딩 길이 Z 0.8~1.2)에는 띠·홈·판만 두었다. 볼트·둥근 것은 지름 1.1~1.6cm 로 작게 둬서 12% 늘어나도 티가 안 난다.")
    L.append("- 크기는 가로(x) x 높이(y) x 깊이(z), Unity 좌표.\n")
    L.append("## 한눈에 (계약과 차이)\n")
    L.append("| 모델 | 잰 크기 | 계약 | 차이 | 원점 | 자식 | 삼각형 |")
    L.append("|---|---|---|---|---|---|---|")
    for r in results:
        name = r["name"]
        size = tuple(round(r["hi"][i] - r["lo"][i], 3) for i in range(3))
        c = CONTRACT[name]
        dif = max(abs(size[i] - c[i]) for i in range(3))
        kids = ", ".join(row["name"] for row in r["rows"] if row["parent"] != "-") or "-"
        L.append(f"| {name} | {size[0]:.3f} x {size[1]:.3f} x {size[2]:.3f} | {c[0]:.2f} x {c[1]:.2f} x {c[2]:.2f} | {dif * 100:.1f} cm | {INFO[name][1]} | {kids} | {r['tris']} / {LIMIT.get(name, 2500)} |")
    L.append("\n## 모델별\n")
    for r in results:
        name = r["name"]
        desc, origin, note = INFO[name]
        size = tuple(round(r["hi"][i] - r["lo"][i], 3) for i in range(3))
        L.append(f"### {name}\n")
        L.append(f"{desc}  ")
        L.append(f"원점: {origin}. {note}  ")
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
    L.append("## 조합 그림 배치(참고)\n")
    L.append(f"문틀: 복도 폭 {CW:g}·높이 {CH:g}, 문틀 z={Z0:g}, 원점 = 왼쪽 벽·바닥·복도 시작. 모서리: ㄱ자 복도(첫 구간 x 0~2.4, 오른쪽으로 꺾여 z 6.0~8.4).\n")
    L.append("| 모델 | 위치 | 회전 | 스케일 | 메모 |")
    L.append("|---|---|---|---|---|")
    for name, pos, eul, scl, note in portal_plan() + corner_plan():
        L.append(f"| {name} | ({pos[0]:.2f}, {pos[1]:.2f}, {pos[2]:.2f}) | ({eul[0]:g}, {eul[1]:g}, {eul[2]:g}) | ({scl[0]:g}, {scl[1]:g}, {scl[2]:g}) | {note} |")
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
            print(f"[portal] {name}: {n} tris, objects {[o.name for o in family(root)]}")
            cam = setup_render()
            render(root, cam, os.path.join(RENDER_DIR, f"{name}.png"))
        print(f"[portal] broken parts: {len(BROKEN)}")
    if only:
        return
    render_portal(os.path.join(RENDER_DIR, "_portal_front.png"), "front")
    render_portal(os.path.join(RENDER_DIR, "_portal_side.png"), "side")
    a, b = os.path.join(RENDER_DIR, "_corners_bare.png"), os.path.join(RENDER_DIR, "_corners_set.png")
    render_corners(a, False)
    render_corners(b, True)
    side_by_side(a, b, os.path.join(RENDER_DIR, "_corners.png"))
    os.remove(a)
    os.remove(b)
    if rooms_only:
        return
    results = [verify_one(name) for name, _ in MODELS]
    write_readme(results)
    for r in results:
        size = tuple(round(r["hi"][i] - r["lo"][i], 3) for i in range(3))
        bad = [row["name"] for row in r["rows"] if row["type"] == 'MESH' and not row["clean"]]
        print(f"[verify] {r['name']}: tris {r['tris']}/{LIMIT.get(r['name'], 2500)} size {size} contract {CONTRACT[r['name']]} unclean {bad}")


main()
