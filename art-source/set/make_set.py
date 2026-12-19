# "인간 실격" 세트 소품 16종(선로 방 12, 서버실 4)을 만들어 fbx/<이름>.fbx, renders/<이름>.png, README.md 로 저장하고,
# 임시 방 두 개(선로 방, 서버실)에 늘어놓은 그림 renders/_trackroom.png, _trackroom_bare.png, _serverroom.png 를 그린다.
#
#   /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_set.py
#   ... --python make_set.py -- --only Column,Gantry    (일부 모델만, README·방 그림은 쓰지 않는다)
#   ... --python make_set.py -- --rooms                 (모델은 두고 방 그림만 다시)
#
# 좌표 약속은 ../models/make_play_props.py 와 같다: 모델은 "게임 좌표"(x = 오른쪽, y = 위, z = 정면)로 짓고
# Blender 로 넘길 때 (x, y, z) -> (x, -z, y). 내보내기 설정은 art-source/vent-hatch/make_vent_hatch.py 와 같다
# (-Z 앞, Y 위, Apply Transform). Unity 에서는 앞이 +Z, 위가 +Y 로 들어온다(선례 README 의 "축 근거").
# 방 배치는 Unity 좌표(왼손, x 오른쪽, y 위, z 안쪽)로 적고, 그림을 그릴 때 Blender 로 바꾼다(QM).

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
PREV_FBX = os.path.normpath(os.path.join(HERE, "..", "models", "fbx"))   # Figure, Rack 선례

SLOTS = ("Body", "Trim", "Dark", "Emissive", "Cable", "Glass", "Warn")
SLOT_COLOR = {   # 확인용 그림에만 쓰는 색. Unity 에서는 재질을 새로 입힌다.
    "Body": (0.155, 0.165, 0.185),
    "Trim": (0.46, 0.48, 0.51),
    "Dark": (0.018, 0.019, 0.022),
    "Emissive": (0.40, 0.88, 0.92),
    "Cable": (0.035, 0.035, 0.04),
    "Glass": (0.28, 0.40, 0.46),
    "Warn": (0.80, 0.62, 0.10),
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
        m.metallic = 0.7 if s in ("Body", "Trim") else 0.0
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
# 1. TunnelPortal  (벽 앞에 붙는 아치 입구. 벽을 뚫지 않아도 속이 검게 보이게 뒤판까지 들어 있다)
# ====================================================================
TP_R, TP_H, TP_FT, TP_D = 1.5, 2.9, 0.25, 0.6
TP_YC = TP_H - TP_R
TP_N = 12          # 반원 조각 수


def build_tunnel_portal():
    ri, ro = TP_R, TP_R + TP_FT
    parts = []

    def frame(bm):
        prism(bm, arch_u(ri, ro, TP_YC, TP_N), 0.0, TP_D)
    def frame_cut(bm):
        for s in (-1, 1):   # 기둥 앞면 가로 패널 줄
            x0, x1 = sorted((s * (ri - 0.02), s * (ro + 0.02)))
            for y in (0.12, TP_YC):
                bx(bm, x0, x1, y - 0.003, y + 0.003, TP_D - 0.004, TP_D + 0.01)
        for a in (45, 135):   # 아치 이음 홈
            ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
            mid = (ri + ro) / 2
            box(bm, TP_FT + 0.06, 0.006, 0.014, T(mid * ca, TP_YC + mid * sa, TP_D) @ RZ(a))
    parts.append(part(frame, 0.008, 1, cut=frame_cut))

    def flange(bm):   # 벽에 닿는 바깥 테
        prism(bm, arch_u(ro - 0.02, ro + 0.09, TP_YC, TP_N), 0.0, 0.05)
    parts.append(part(flange, 0.005, 2))

    def lip(bm):      # 구멍 둘레 밝은 테(앞으로 4cm)
        prism(bm, arch_u(ri - 0.035, ri + 0.05, TP_YC, TP_N), TP_D - 0.02, TP_D + 0.04, slot="Trim")
    parts.append(part(lip, 0.004, 2))

    def liner(bm):    # 속: 검은 안쪽 면, 늑재 두 줄, 뒤판
        prism(bm, arch_u(ri - 0.02, ri + 0.002, TP_YC, TP_N), 0.0, TP_D - 0.02, slot="Dark")
        for z0 in (0.16, 0.36):
            prism(bm, arch_u(ri - 0.08, ri - 0.01, TP_YC, TP_N), z0, z0 + 0.06, slot="Dark")
        prism(bm, arch_hole(ri - 0.01, TP_YC, TP_N), 0.0, 0.02, slot="Dark")
    parts.append(part(liner, 0.0, 1))

    def warn(bm):     # 아래 기둥 앞면 경고판 + 아치 어깨 표시등
        for s in (-1, 1):
            x0, x1 = sorted((s * (ri + 0.04), s * (ro - 0.02)))
            bx(bm, x0, x1, 0.18, 1.05, TP_D, TP_D + 0.012, "Warn")
            bx(bm, x0 + 0.03, x1 - 0.03, TP_YC - 0.16, TP_YC - 0.10, TP_D, TP_D + 0.025, "Emissive")
    parts.append(part(warn, 0.003, 1))

    def bolts(bm):
        mid = (ri + 0.05 + ro) / 2
        for k in range(7):
            a = math.radians(15 + k * 25)
            screw(bm, mid * math.cos(a), TP_YC + mid * math.sin(a), TP_D, r=0.009)
        for s in (-1, 1):
            for y in (0.07, 1.15, 1.25):
                screw(bm, s * mid, y, TP_D, r=0.009)
    parts.append(part(bolts, 0.0, 1))

    SIGN_Y = TP_H + TP_FT / 2 + 0.005
    def sign(bm):
        box_recess(bm, 0.54, 0.17, 0.022, (0.0, 0.0, 0.50, 0.13, 0.004, "Dark"), T(0, SIGN_Y, TP_D + 0.011))
        for x in (-0.25, 0.25):
            screw(bm, x, SIGN_Y, TP_D + 0.022, r=0.005)
    parts.append(part(sign, 0.003, 1))

    root = make_object("TunnelPortal", parts)
    make_empty("SignAnchor", (0.0, SIGN_Y, TP_D + 0.022 - 0.004 + 0.002), I4, root)
    return root


# ====================================================================
# 2. BufferStop
# ====================================================================
def build_buffer_stop():
    parts = []
    G = 0.72   # 받침 각재 가로 위치(레일 위)

    def frame(bm):
        for s in (-1, 1):
            x = s * G
            bx(bm, x - 0.065, x + 0.065, 0.0, 0.08, -0.40, 0.30)                       # 바닥 각재
            bx(bm, x - 0.06, x + 0.06, 0.08, 0.90, 0.16, 0.28)                         # 앞 기둥
            beam(bm, (x, 0.86, 0.20), (x, 0.05, -0.37), 0.10, 0.10)                   # 사재
            beam(bm, (x, 0.47, 0.18), (x, 0.47, -0.06), 0.07, 0.07)                   # 가로 버팀
        bx(bm, -0.82, 0.82, 0.62, 0.74, 0.16, 0.27)                                   # 앞 가로보
        bx(bm, -0.82, 0.82, 0.08, 0.16, -0.40, -0.30)                                 # 뒤 가로보
        beam(bm, (-G, 0.12, -0.33), (G, 0.62, 0.20), 0.05, 0.05)                      # X 가새
        beam(bm, (G, 0.12, -0.33), (-G, 0.62, 0.20), 0.05, 0.05)
    parts.append(part(frame, 0.006, 1))

    def pad(bm):     # 완충판
        bx(bm, -0.90, 0.90, 0.44, 0.94, 0.33, 0.40, "Warn")
    def pad_cut(bm):
        for y in (0.58, 0.80):
            bx(bm, -0.86, 0.86, y - 0.004, y + 0.004, 0.395, 0.41, "Warn")
    parts.append(part(pad, 0.008, 2, cut=pad_cut))

    def rams(bm):
        for s in (-1, 1):
            cyl(bm, 0.075, 0.07, 16, T(s * 0.5, 0.68, 0.30), "Trim", 'Z')
            cyl(bm, 0.05, 0.06, 12, T(s * 0.5, 0.68, 0.24), "Body", 'Z')
        bx(bm, -0.55, 0.55, 0.64, 0.72, 0.22, 0.27, "Body")
        for s in (-1, 1):
            x = s * G
            for z in (-0.30, 0.0):   # 레일 집게
                bx(bm, x - 0.09, x + 0.09, 0.0, 0.05, z - 0.04, z + 0.04, "Trim")
    parts.append(part(rams, 0.004, 1))

    def lamp(bm):   # 위 가운데 경고등
        bx(bm, -0.07, 0.07, 0.94, 0.955, 0.27, 0.40, "Body")
        cyl(bm, 0.045, 0.04, 16, T(0, 0.975, 0.335), "Emissive", 'Y')
        tube(bm, 0.05, 0.045, 0.012, 16, T(0, 0.955, 0.335), "Trim")
    parts.append(part(lamp, 0.002, 1))

    def bolts(bm):
        for x in (-0.84, -0.3, 0.3, 0.84):
            for y in (0.48, 0.90):
                screw(bm, x, y, 0.40, r=0.011)
    parts.append(part(bolts, 0.0, 1))
    return make_object("BufferStop", parts)


# ====================================================================
# 3. SignalPost
# ====================================================================
SIG_A, SIG_B = 2.15, 1.86   # 등 가운데 높이
SIG_LZ = 0.065              # 렌즈 앞면 z


def build_signal_post():
    parts = []

    def base(bm):
        bx(bm, -0.18, 0.18, 0.0, 0.03, -0.18, 0.18)
        cyl(bm, 0.05, 1.70, 12, T(0, 0.03 + 0.85, 0), "Body", 'Y')
        cyl(bm, 0.054, 0.28, 12, T(0, 0.17, 0), "Warn", 'Y')          # 아래 경고 띠
        cyl(bm, 0.07, 0.03, 12, T(0, 0.045, 0), "Body", 'Y')           # 밑동 칼라
    parts.append(part(base, 0.004, 1))

    def jbox(bm):   # 기둥 옆 작은 함
        bx(bm, 0.05, 0.25, 0.36, 0.70, -0.09, 0.07)
    def jbox_cut(bm):
        bx(bm, 0.07, 0.23, 0.38, 0.68, 0.066, 0.08)   # 문 틈
        bx(bm, 0.075, 0.225, 0.385, 0.675, 0.06, 0.08)
    parts.append(part(jbox, 0.005, 1))
    def jbox_door(bm):
        bx(bm, 0.075, 0.225, 0.385, 0.675, 0.068, 0.074)
        bx(bm, 0.20, 0.212, 0.50, 0.56, 0.074, 0.086, "Trim")    # 손잡이
        bx(bm, 0.10, 0.17, 0.60, 0.64, 0.074, 0.076, "Warn")     # 표지
    parts.append(part(jbox_door, 0.002, 1))

    def head(bm):
        bx(bm, -0.11, 0.11, 1.68, 2.33, -0.10, 0.03)                  # 등 몸통
        box_recess(bm, 0.36, 0.76, 0.03, (0, 0, 0.30, 0.70, 0.006, "Dark"), T(0, 2.005, 0.045))   # 검은 배경판
        bx(bm, -0.12, 0.12, 2.33, 2.35, -0.12, 0.06)                  # 빗물 갓
        cyl(bm, 0.05, 0.15, 12, T(0, 1.605, -0.035), "Body", 'Y')     # 머리 받침
    parts.append(part(head, 0.005, 1))

    def hoods(bm):
        for y in (SIG_A, SIG_B):
            prism(bm, c_profile(0.098, 0.108, 0.0, y, -20, 200, 8), SIG_LZ - 0.004, SIG_LZ + 0.17, slot="Body")
            tube(bm, 0.098, 0.080, 0.012, 16, T(0, y, SIG_LZ - 0.006) @ RX(90), "Trim")
    parts.append(part(hoods, 0.002, 1))

    def plate(bm):  # 번호판 자리 + 볼트
        bx(bm, -0.06, 0.06, 1.25, 1.41, 0.05, 0.058, "Trim")
        for y in (1.27, 1.39):
            screw(bm, 0.0, y, 0.058, r=0.005)
        for x in (-0.15, 0.15):
            for z in (-0.15, 0.15):
                screw(bm, x, 0.03, z, axis='Y', r=0.012)
    parts.append(part(plate, 0.0015, 1))
    root = make_object("SignalPost", parts)

    for nm, y in (("LampA", SIG_A), ("LampB", SIG_B)):
        def lens(bm, y=y):
            cyl(bm, 0.08, 0.02, 16, T(0, y, SIG_LZ), "Emissive", 'Z')
        make_object(nm, [part(lens, 0.006, 2)], pivot=(0.0, y, SIG_LZ), parent=root)
    return root


# ====================================================================
# 4. SwitchStand
# ====================================================================
SW_TOP = 0.30


def build_switch_stand():
    parts = []

    def base(bm):
        bx(bm, -0.32, 0.32, 0.0, 0.02, -0.235, 0.235)
        bx(bm, -0.25, 0.25, 0.02, 0.27, -0.175, 0.175)
    def base_cut(bm):
        for i in range(5):                                        # +x 옆 통풍 슬릿
            y = 0.07 + i * 0.035
            bx(bm, 0.24, 0.27, y, y + 0.012, -0.10, 0.10)
        for z in (0.175, -0.175):                                 # 앞뒤 뚜껑 이음
            bx(bm, -0.26, 0.26, 0.245, 0.25, z - 0.004, z + 0.004)
    parts.append(part(base, 0.006, 2, cut=base_cut))

    def lid(bm):
        bx(bm, -0.262, 0.262, 0.27, SW_TOP, -0.187, 0.187)
        cyl(bm, 0.05, 0.03, 16, T(0, SW_TOP + 0.015, 0), "Trim", 'Y')     # 축 칼라
    parts.append(part(lid, 0.005, 2))

    def mech(bm):
        cyl(bm, 0.055, 0.04, 16, T(-0.27, 0.15, 0), "Trim", 'X')          # 크랭크 보스
        beam(bm, (-0.29, 0.15, 0.0), (-0.29, 0.15, 0.20), 0.03, 0.03, "Body")
        cyl(bm, 0.016, 0.09, 8, T(-0.29, 0.15, 0.20), "Trim", 'X')        # 손잡이
        bx(bm, 0.25, 0.30, 0.06, 0.11, -0.03, 0.03, "Trim")               # 선로 쪽 연결봉 이음
        rod(bm, (0.30, 0.085, 0.0), (0.42, 0.085, 0.0), 0.016, 8, "Trim")
        bx(bm, -0.12, 0.12, 0.10, 0.20, 0.175, 0.179, "Warn")             # 앞면 표지
        for x in (-0.29, 0.29):
            for z in (-0.21, 0.21):
                screw(bm, x, 0.02, z, axis='Y', r=0.01)
    parts.append(part(mech, 0.0025, 1))
    root = make_object("SwitchStand", parts)

    def target(bm):
        cyl(bm, 0.018, 0.19, 8, T(0, SW_TOP + 0.095, 0), "Body", 'Y')     # 축(원판 아래 테까지)
        cyl(bm, 0.15, 0.016, 24, T(0, SW_TOP + 0.33, 0), "Warn", 'Z')      # 원판(앞뒤 면)
        tube(bm, 0.165, 0.148, 0.026, 24, T(0, SW_TOP + 0.33, -0.013) @ RX(90), "Trim")   # 원판 테
        bx(bm, -0.007, 0.007, SW_TOP + 0.08, SW_TOP + 0.17, -0.13, 0.13, "Trim")         # 옆에서 보이는 날개판
        cyl(bm, 0.016, 0.02, 8, T(0, SW_TOP + 0.33 + 0.172, 0), "Trim", 'Y')   # 꼭지
    make_object("Target", [part(target, 0.002, 1)], pivot=(0.0, SW_TOP, 0.0), parent=root)
    return root


# ====================================================================
# 5. PlatformEdge (400 이하)
# ====================================================================
def build_platform_edge():
    parts = []

    def body(bm):
        bx(bm, -0.6, 0.6, 0.0, 0.165, -0.25, 0.205)
        bx(bm, -0.6, 0.6, 0.165, 0.18, -0.25, 0.185)
    def body_cut(bm):
        for z in (-0.17, -0.10, -0.03, 0.04, 0.11):              # 미끄럼 방지 홈
            bx(bm, -0.61, 0.61, 0.174, 0.19, z - 0.009, z + 0.009)
        bx(bm, -0.61, 0.61, 0.03, 0.045, 0.195, 0.22)            # 앞면 그림자 홈
    parts.append(part(body, 0.0, 1, cut=body_cut))

    def nosing(bm):
        bx(bm, -0.6, 0.6, 0.125, 0.18, 0.205, 0.25, "Trim")
        bx(bm, -0.6, 0.6, 0.165, 0.172, 0.185, 0.205, "Dark")    # 빛 띠 밑 홈
    parts.append(part(nosing, 0.0, 1))
    root = make_object("PlatformEdge", parts)

    GP = (0.0, 0.176, 0.195)
    def glow(bm):
        bx(bm, -0.6, 0.6, 0.172, 0.178, 0.187, 0.203, "Emissive")
    make_object("Glow", [part(glow, 0.0, 1)], pivot=GP, parent=root)
    return root


# ====================================================================
# 6. Column
# ====================================================================
def build_column():
    H = 3.3
    w = 0.225
    parts = []

    def shaft(bm):
        bx(bm, -w, w, 0.14, H - 0.14, -w, w)
    def shaft_cut(bm):
        for y in (1.85, 2.55):
            for s in (-1, 1):
                bx(bm, -w - 0.01, w + 0.01, y - 0.003, y + 0.003, s * w - 0.004, s * w + 0.004)
                bx(bm, s * w - 0.004, s * w + 0.004, y - 0.003, y + 0.003, -w - 0.01, w + 0.01)
    parts.append(part(shaft, 0.006, 2, cut=shaft_cut))

    def ends(bm):
        bx(bm, -0.28, 0.28, 0.0, 0.10, -0.28, 0.28)
        bx(bm, -0.255, 0.255, 0.10, 0.14, -0.255, 0.255)
        bx(bm, -0.255, 0.255, H - 0.14, H - 0.10, -0.255, 0.255)
        bx(bm, -0.29, 0.29, H - 0.10, H, -0.29, 0.29)
    parts.append(part(ends, 0.008, 2))

    def band(bm):
        bx(bm, -w - 0.006, w + 0.006, 0.95, 1.25, -w - 0.006, w + 0.006, "Warn")
    parts.append(part(band, 0.003, 1))

    def guards(bm):
        for sx in (-1, 1):
            for sz in (-1, 1):
                x0, x1 = sorted((sx * (w - 0.07), sx * (w + 0.012)))
                z0, z1 = sorted((sz * (w + 0.0008), sz * (w + 0.012)))
                bx(bm, x0, x1, 0.14, 1.75, z0, z1, "Trim")
                x0, x1 = sorted((sx * w, sx * (w + 0.012)))
                z0, z1 = sorted((sz * (w - 0.07), sz * (w - 0.0008)))
                bx(bm, x0, x1, 0.14, 1.75, z0, z1, "Trim")
        bx(bm, -0.11, 0.11, 2.02, 2.18, w, w + 0.008, "Trim")     # 앞면 번호판 자리
    parts.append(part(guards, 0.002, 1))

    def bolts(bm):
        for sx in (-1, 1):
            for sz in (-1, 1):
                screw(bm, sx * 0.235, 0.10, sz * 0.235, axis='Y', r=0.014)
            for y in (0.3, 0.8, 1.4, 1.65):     # 보호대 나사(앞면만)
                screw(bm, sx * (w - 0.035), y, w + 0.012, r=0.007)
        for x in (-0.09, 0.09):
            screw(bm, x, 2.10, w + 0.008, r=0.005)
    parts.append(part(bolts, 0.0, 1))
    return make_object("Column", parts)


# ====================================================================
# 7. CctvCamera
# ====================================================================
CAM_P = (0.0, -0.085, 0.23)     # Head 회전점


def build_cctv():
    px, py, pz = CAM_P
    parts = []

    def mount(bm):
        bx(bm, -0.065, 0.065, -0.10, 0.10, 0.0, 0.016)
        for x in (-0.045, 0.045):
            for y in (-0.08, 0.08):
                screw(bm, x, y, 0.016, r=0.006)
    parts.append(part(mount, 0.003, 2))

    def arm(bm):
        beam(bm, (0, 0, 0.015), (0, 0, pz), 0.04, 0.04)
        cyl(bm, 0.028, 0.05, 12, T(0, 0, pz), "Trim", 'X')            # 꺾이는 마디
        beam(bm, (0, 0, pz), (0, py + 0.02, pz), 0.034, 0.034)
        cyl(bm, 0.032, 0.016, 16, T(0, py + 0.012, pz), "Trim", 'Y')  # 회전 받침
        rod(bm, (0.026, -0.01, 0.02), (0.026, -0.01, pz - 0.03), 0.008, 6, "Cable")   # 전선
    parts.append(part(arm, 0.003, 1))
    root = make_object("CctvCamera", parts)

    def head(bm):
        cyl(bm, 0.016, 0.02, 12, T(px, py - 0.01, pz), "Trim", 'Y')
        bx(bm, -0.052, 0.052, py - 0.115, py - 0.02, pz - 0.11, pz + 0.14)
        bx(bm, -0.062, 0.062, py - 0.02, py - 0.012, pz - 0.13, pz + 0.20)   # 차양
    def head_cut(bm):
        for i in range(3):
            z = pz - 0.06 + i * 0.04
            bx(bm, -0.06, 0.06, py - 0.10, py - 0.094, z - 0.002, z + 0.002)
    parts_h = [part(head, 0.004, 2, cut=head_cut)]
    LY, LZ = py - 0.0675, pz + 0.14
    def lens(bm):
        tube(bm, 0.038, 0.029, 0.014, 20, T(px, LY, LZ - 0.004) @ RX(90), "Trim")
        cyl(bm, 0.03, 0.006, 20, T(px, LY, LZ + 0.001), "Glass", 'Z')
        rod(bm, (px, py - 0.07, pz - 0.11), (px, py - 0.10, pz - 0.16), 0.009, 6, "Cable")
    parts_h.append(part(lens, 0.0015, 1))
    hd = make_object("Head", parts_h, pivot=CAM_P, parent=root)
    make_empty("Lens", (px, LY, LZ + 0.006), I4, hd)

    LED = (0.038, py - 0.035, pz + 0.14)
    def led(bm):
        cyl(bm, 0.005, 0.004, 8, T(LED[0], LED[1], LED[2] + 0.001), "Emissive", 'Z')
    make_object("Led", [part(led, 0.0, 1)], pivot=LED, parent=hd)
    return root


# ====================================================================
# 8. FloorMarker (400 이하)
# ====================================================================
def build_floor_marker():
    parts = []

    def disc(bm):
        cyl(bm, 0.35, 0.014, 24, T(0, 0.007, 0), "Body", 'Y')
        cyl(bm, 0.19, 0.004, 16, T(0, 0.015, 0), "Dark", 'Y')     # 번호 바탕
    parts.append(part(disc, 0.0, 1))
    root = make_object("FloorMarker", parts)

    def ring(bm):
        tube(bm, 0.325, 0.285, 0.008, 24, T(0, 0.012, 0), "Emissive")
    make_object("Glow", [part(ring, 0.0, 1)], pivot=(0.0, 0.016, 0.0), parent=root)
    make_empty("TextAnchor", (0.0, 0.0175, 0.0), I4, root)
    return root


# ====================================================================
# 9. Stanchion (400 이하)
# ====================================================================
def build_stanchion():
    parts = []

    def posts(bm):
        for x in (-0.3, 0.3):
            cyl(bm, 0.024, 0.97, 8, T(x, 0.495, 0), "Body", 'Y')
            cyl(bm, 0.06, 0.012, 8, T(x, 0.006, 0), "Body", 'Y')
            cyl(bm, 0.03, 0.03, 8, T(x, 0.985, 0), "Trim", 'Y')
            cyl(bm, 0.03, 0.05, 8, T(x, 0.50, 0), "Trim", 'Y')
    parts.append(part(posts, 0.0, 1))

    def rails(bm):
        cyl(bm, 0.019, 1.2, 8, T(0, 0.96, 0), "Trim", 'X', rot=22.5)
        cyl(bm, 0.016, 1.2, 8, T(0, 0.50, 0), "Trim", 'X', rot=22.5)
    parts.append(part(rails, 0.0, 1))
    return make_object("Stanchion", parts)


# ====================================================================
# 10. SpotFixture
# ====================================================================
SP_GY = -0.372


def build_spot_fixture():
    parts = []

    def mount(bm):
        cyl(bm, 0.085, 0.025, 20, T(0, -0.0125, 0), "Trim", 'Y')
        cyl(bm, 0.013, 0.09, 8, T(0, -0.07, 0), "Body", 'Y')
        bx(bm, -0.155, 0.155, -0.125, -0.11, -0.022, 0.022)                  # 요크 위
        for s in (-1, 1):
            bx(bm, s * 0.142 - 0.007, s * 0.142 + 0.007, -0.27, -0.11, -0.022, 0.022)
            cyl(bm, 0.022, 0.012, 12, T(s * 0.153, -0.25, 0), "Trim", 'X')   # 조임 손잡이
    parts.append(part(mount, 0.003, 1))

    def can(bm):
        cyl(bm, 0.12, 0.21, 20, T(0, -0.25, 0), "Body", 'Y')
        cyl(bm, 0.09, 0.02, 20, T(0, -0.135, 0), "Body", 'Y')
        for y in (-0.172, -0.20):
            tube(bm, 0.128, 0.118, 0.01, 20, T(0, y, 0), "Body")
        tube(bm, 0.13, 0.092, 0.018, 20, T(0, -0.373, 0), "Trim")          # 앞 테
        tube(bm, 0.094, 0.088, 0.03, 20, T(0, -0.372, 0), "Dark")          # 안쪽 반사갓 그림자
    parts.append(part(can, 0.0025, 1))
    root = make_object("SpotFixture", parts)

    def glow(bm):
        cyl(bm, 0.09, 0.006, 24, T(0, SP_GY + 0.003, 0), "Emissive", 'Y')
    make_object("Glow", [part(glow, 0.0, 1)], pivot=(0.0, SP_GY, 0.0), parent=root)
    return root


# ====================================================================
# 11. Gantry
# ====================================================================
def build_gantry():
    L = 2.0
    Y0, Y1 = -0.60, -0.35      # 보 아래, 위
    parts = []

    def ibeam(bm):
        bx(bm, -L, L, Y1 - 0.025, Y1, -0.10, 0.10)
        bx(bm, -L, L, Y0, Y0 + 0.025, -0.10, 0.10)
        bx(bm, -L, L, Y0 + 0.02, Y1 - 0.02, -0.012, 0.012)
        for k in range(9):            # 보강판
            x = -L + 0.06 + k * (2 * L - 0.12) / 8
            bx(bm, x - 0.008, x + 0.008, Y0 + 0.02, Y1 - 0.02, -0.095, 0.095)
        bx(bm, -L, -L + 0.012, Y0, Y1, -0.10, 0.10)     # 끝판
        bx(bm, L - 0.012, L, Y0, Y1, -0.10, 0.10)
    parts.append(part(ibeam, 0.004, 1))

    def hangers(bm):
        for s in (-1, 1):
            x = s * (L - 0.15)
            bx(bm, x - 0.11, x + 0.11, -0.015, 0.0, -0.11, 0.11, "Trim")
            bx(bm, x - 0.035, x + 0.035, Y1, -0.015, -0.035, 0.035)
            beam(bm, (x - s * 0.02, -0.03, 0.0), (x - s * 0.35, Y1 + 0.01, 0.0), 0.04, 0.04)
            for dx in (-0.08, 0.08):
                for dz in (-0.08, 0.08):
                    cyl(bm, 0.008, 0.004, 6, T(x + dx, -0.017, dz), "Trim", 'Y', rot=30)
    parts.append(part(hangers, 0.003, 1))

    def cables(bm):
        for dz, r, y in ((-0.045, 0.026, Y0 - 0.052), (0.0, 0.022, Y0 - 0.056), (0.045, 0.026, Y0 - 0.052), (0.022, 0.016, Y0 - 0.020)):
            cyl(bm, r, 2 * L - 0.04, 8, T(0, y, dz), "Cable", 'X', rot=22.5)
        for k in range(6):            # 매달이 집게
            x = -L + 0.35 + k * (2 * L - 0.7) / 5
            bx(bm, x - 0.012, x + 0.012, Y0 - 0.085, Y0, -0.08, -0.07, "Trim")
            bx(bm, x - 0.012, x + 0.012, Y0 - 0.085, Y0, 0.07, 0.08, "Trim")
            bx(bm, x - 0.012, x + 0.012, Y0 - 0.088, Y0 - 0.078, -0.08, 0.08, "Trim")
    parts.append(part(cables, 0.0, 1))
    root = make_object("Gantry", parts)
    yc = (Y0 + Y1) / 2
    make_empty("SignAnchor_L", (-1.0, yc, 0.105), I4, root)
    make_empty("SignAnchor_R", (1.0, yc, 0.105), I4, root)
    return root


# ====================================================================
# 12. RelayCabinet
# ====================================================================
def build_relay_cabinet():
    W2, H, D2 = 0.4, 1.7, 0.225
    parts = []

    def shell(bm):
        bx(bm, -W2 + 0.02, W2 - 0.02, 0.0, 0.08, -D2 + 0.02, D2 - 0.03)          # 들어간 받침
        bx(bm, -W2, W2, 0.08, H - 0.06, -D2, D2 - 0.012)
        bx(bm, -W2 - 0.015, W2 + 0.015, H - 0.06, H, -D2 - 0.01, D2 + 0.02)     # 지붕(빗물 턱)
    def shell_cut(bm):
        for s in (-1, 1):       # 옆면 패널 줄
            bx(bm, s * W2 - 0.004, s * W2 + 0.004, 0.84, 0.846, -D2 - 0.01, D2 + 0.01)
    parts.append(part(shell, 0.006, 2, cut=shell_cut))

    def doors(bm):
        for s in (-1, 1):
            x0, x1 = sorted((s * 0.004, s * (W2 - 0.012)))
            bx(bm, x0, x1, 0.10, H - 0.08, D2 - 0.014, D2)
    def door_cut(bm):
        for s in (-1, 1):
            for y0 in (0.18, 1.30):
                for i in range(5):
                    y = y0 + i * 0.04
                    bx(bm, *sorted((s * 0.09, s * 0.33)), y, y + 0.014, D2 - 0.03, D2 + 0.01)
    parts.append(part(doors, 0.003, 1, cut=door_cut))

    def detail(bm):
        for s in (-1, 1):
            for y0 in (0.18, 1.30):    # 슬릿 뒤 어두운 면
                bx(bm, *sorted((s * 0.085, s * 0.335)), y0 - 0.01, y0 + 0.2, D2 - 0.03, D2 - 0.024, "Dark")
            bx(bm, s * 0.05 - 0.009, s * 0.05 + 0.009, 0.80, 1.06, D2, D2 + 0.028, "Trim")   # 손잡이
            for y in (0.30, 1.42):
                cyl(bm, 0.014, 0.08, 8, T(s * (W2 - 0.004), y, D2 - 0.004), "Trim", 'Y')     # 경첩
        bx(bm, 0.14, 0.32, 1.06, 1.20, D2, D2 + 0.003, "Warn")       # 경고 표지
        bx(bm, -0.33, -0.10, 1.54, 1.60, D2, D2 + 0.006, "Trim")     # 상태등 판
        # 위로 올라가는 배관
        cyl(bm, 0.042, 0.60, 12, T(0.22, H + 0.30, -0.08), "Trim", 'Y')
        cyl(bm, 0.055, 0.03, 12, T(0.22, H + 0.015, -0.08), "Body", 'Y')
        cyl(bm, 0.05, 0.05, 12, T(0.22, H + 0.42, -0.08), "Body", 'Y')
        cyl(bm, 0.026, 0.45, 8, T(0.08, H + 0.225, -0.10), "Body", 'Y')
        cyl(bm, 0.036, 0.025, 8, T(0.08, H + 0.012, -0.10), "Body", 'Y')
    parts.append(part(detail, 0.002, 1))
    root = make_object("RelayCabinet", parts)
    for i in range(3):
        p = (-0.29 + i * 0.075, 1.57, D2 + 0.006)
        def led(bm, p=p):
            cyl(bm, 0.009, 0.006, 8, T(p[0], p[1], p[2] + 0.002), "Emissive", 'Z', rot=22.5)
        make_object(f"Led_{i + 1:02d}", [part(led, 0.0, 1)], pivot=p, parent=root)
    return root


# ====================================================================
# 13. CableLadder
# ====================================================================
def build_cable_ladder():
    L = 1.2
    YT, YB = -0.42, -0.50
    parts = []

    def ladder(bm):
        for s in (-1, 1):
            bx(bm, -L, L, YB, YT, *sorted((s * 0.2, s * 0.186)), "Trim")
            bx(bm, -L, L, YB, YB + 0.01, *sorted((s * 0.2, s * 0.16)), "Trim")
            bx(bm, -L, L, YT - 0.01, YT, *sorted((s * 0.2, s * 0.17)), "Trim")
        for k in range(8):
            x = -1.05 + 0.3 * k
            bx(bm, x - 0.016, x + 0.016, YB + 0.01, YB + 0.03, -0.186, 0.186, "Trim")
    parts.append(part(ladder, 0.0015, 1))

    def hangers(bm):
        for x in (-0.9, 0.9):
            for s in (-1, 1):
                cyl(bm, 0.006, 0.53, 6, T(x, -0.265, s * 0.225), "Body", 'Y')
                cyl(bm, 0.022, 0.012, 8, T(x, -0.006, s * 0.225), "Trim", 'Y')
            bx(bm, x - 0.022, x + 0.022, YB - 0.035, YB, -0.25, 0.25)
    parts.append(part(hangers, 0.002, 1))

    def cables(bm):
        y0 = YB + 0.03
        for dz, r, dy in ((-0.13, 0.028, 0.0), (-0.07, 0.024, 0.0), (-0.015, 0.03, 0.0), (0.05, 0.026, 0.0),
                          (0.115, 0.03, 0.0), (-0.045, 0.022, 0.048), (0.02, 0.024, 0.054), (0.085, 0.02, 0.05)):
            cyl(bm, r, 2 * L, 8, T(0, y0 + r + dy, dz), "Cable", 'X', rot=22.5)
        for x in (-0.6, 0.0, 0.6):     # 묶음 끈
            bx(bm, x - 0.01, x + 0.01, y0 - 0.002, y0 + 0.11, -0.165, 0.15, "Cable")
    parts.append(part(cables, 0.0, 1))
    return make_object("CableLadder", parts)


# ====================================================================
# 14. FloorGrate (400 이하)
# ====================================================================
def build_floor_grate():
    parts = []

    def grate(bm):
        h = 0.3
        bx(bm, -h, h, 0.0, 0.03, h - 0.03, h)
        bx(bm, -h, h, 0.0, 0.03, -h, -h + 0.03)
        bx(bm, -h, -h + 0.03, 0.0, 0.03, -h + 0.03, h - 0.03)
        bx(bm, h - 0.03, h, 0.0, 0.03, -h + 0.03, h - 0.03)
        bx(bm, -h + 0.03, h - 0.03, 0.0, 0.004, -h + 0.03, h - 0.03, "Dark")
    parts.append(part(grate, 0.0, 1))

    def slats(bm):
        for i in range(9):
            x = -0.24 + i * 0.06
            bx(bm, x - 0.007, x + 0.007, 0.006, 0.029, -0.27, 0.27, "Trim")
        for z in (-0.135, 0.0, 0.135):
            bx(bm, -0.27, 0.27, 0.006, 0.024, z - 0.006, z + 0.006, "Trim")
    parts.append(part(slats, 0.0, 1))
    return make_object("FloorGrate", parts)


# ====================================================================
# 15. CoolingUnit
# ====================================================================
def build_cooling_unit():
    W2, H, D2 = 0.5, 2.0, 0.4
    parts = []

    def shell(bm):
        bx(bm, -W2 + 0.02, W2 - 0.02, 0.0, 0.1, -D2 + 0.02, D2 - 0.03, "Dark")
        bx(bm, -W2, W2, 0.1, H - 0.08, -D2, D2)
        bx(bm, -W2 - 0.006, W2 + 0.006, H - 0.08, H, -D2 - 0.006, D2 + 0.006)
    def shell_cut(bm):
        bx(bm, -W2 - 0.01, W2 + 0.01, 0.635, 0.641, D2 - 0.004, D2 + 0.01)     # 앞 가로 이음
        bx(bm, -0.002, 0.002, 0.12, 0.635, D2 - 0.004, D2 + 0.01)               # 아래 문 가운데
        for s in (-1, 1):
            bx(bm, s * W2 - 0.004, s * W2 + 0.004, 0.12, H - 0.1, -0.003, 0.003)
        for i in range(10):    # 위 플레넘 앞 슬릿
            x = -0.40 + i * 0.09
            bx(bm, x, x + 0.06, H - 0.055, H - 0.035, D2 - 0.004, D2 + 0.02)
    parts.append(part(shell, 0.006, 2, cut=shell_cut))

    GY0, GY1 = 0.72, 1.74
    def grille(bm):
        bx(bm, -0.43, 0.43, GY0, GY1, D2 - 0.03, D2 - 0.024, "Dark")
        rect_ring(bm, 0.90, GY1 - GY0 + 0.04, 0.86, GY1 - GY0, D2 - 0.03, D2 + 0.012, T(0, (GY0 + GY1) / 2, 0), "Trim")
        n = 17
        for i in range(n):
            y = GY0 + 0.03 + i * (GY1 - GY0 - 0.06) / (n - 1)
            box(bm, 0.86, 0.006, 0.034, T(0, y, D2 - 0.012) @ RX(-35), "Body")
    parts.append(part(grille, 0.0, 1))

    def panel(bm):
        bx(bm, 0.12, 0.42, 1.80, 1.90, D2, D2 + 0.006, "Trim")                   # 표시창 테
        for i in range(3):
            cyl(bm, 0.009, 0.008, 8, T(-0.30 + i * 0.04, 1.85, D2 + 0.004), "Trim", 'Z')
        for s in (-1, 1):
            bx(bm, s * 0.05 - 0.008, s * 0.05 + 0.008, 0.30, 0.48, D2, D2 + 0.022, "Trim")
        bx(bm, -0.38, -0.18, 0.52, 0.58, D2, D2 + 0.003, "Warn")
    parts.append(part(panel, 0.002, 1))

    def pipes(bm):   # +x 옆면 배관 두 줄
        for z, r in ((-0.10, 0.036), (-0.24, 0.03)):
            x = W2 + 0.07
            rod(bm, (W2 - 0.01, 0.30, z), (x, 0.30, z), r, 10, "Trim")
            cyl(bm, r * 1.25, 0.05, 10, T(x, 0.30, z), "Trim", 'Y')
            cyl(bm, r, H - 0.32, 10, T(x, 0.30 + (H - 0.32) / 2, z), "Trim", 'Y')
            cyl(bm, r + 0.012, 0.9, 10, T(x, 0.95, z), "Cable", 'Y')          # 보온재
        for y in (0.7, 1.4, 1.85):                                                # 배관 받침
            bx(bm, W2, W2 + 0.11, y - 0.02, y + 0.02, -0.29, -0.05, "Body")
    parts.append(part(pipes, 0.002, 1))
    root = make_object("CoolingUnit", parts)

    def glow(bm):
        bx(bm, 0.135, 0.405, 1.81, 1.89, D2 + 0.004, D2 + 0.008, "Emissive")
    make_object("Glow", [part(glow, 0.0, 1)], pivot=(0.27, 1.85, D2 + 0.008), parent=root)
    return root


# ====================================================================
# 16. RackEndPanel
# ====================================================================
def build_rack_end_panel():
    W2, H, D = 0.45, 2.0, 0.04
    parts = []

    def panel(bm):
        bx(bm, -W2, W2, 0.0, H, 0.0, D)
    def panel_cut(bm):
        m = 0.05
        g = 0.003
        for y in (m, H - m):
            bx(bm, -W2 + m - g, W2 - m + g, y - g, y + g, D - 0.004, D + 0.01)
        for x in (-W2 + m, W2 - m):
            bx(bm, x - g, x + g, m - g, H - m + g, D - 0.004, D + 0.01)
        for i in range(8):     # 아래 통풍
            x = -0.30 + i * 0.085
            bx(bm, x, x + 0.05, 0.10, 0.26, D - 0.012, D + 0.01)
    parts.append(part(panel, 0.004, 2, cut=panel_cut))

    SY = 1.74
    def sign(bm):
        box_recess(bm, 0.46, 0.20, 0.016, (0.0, 0.0, 0.42, 0.16, 0.003, "Dark"), T(0, SY, D + 0.008))
        for x in (-0.215, 0.215):
            screw(bm, x, SY, D + 0.016, r=0.004)
        bx(bm, -W2 + 0.06, W2 - 0.06, 0.10, 0.265, D - 0.012, D - 0.008, "Dark")   # 통풍 뒤
        bx(bm, -W2, W2, 0.0, 0.05, D, D + 0.004, "Trim")                            # 걷어차임판
    parts.append(part(sign, 0.002, 1))

    def handle(bm):
        x = W2 - 0.11
        for y in (0.82, 1.28):
            bx(bm, x - 0.012, x + 0.012, y - 0.02, y + 0.02, D, D + 0.035, "Trim")
        bx(bm, x - 0.01, x + 0.01, 0.80, 1.30, D + 0.025, D + 0.045, "Trim")
    parts.append(part(handle, 0.003, 1))
    root = make_object("RackEndPanel", parts)
    make_empty("SignAnchor", (0.0, SY, D + 0.016 - 0.003 + 0.002), I4, root)
    return root


# ====================================================================
MODELS = [
    ("TunnelPortal", build_tunnel_portal),
    ("BufferStop", build_buffer_stop),
    ("SignalPost", build_signal_post),
    ("SwitchStand", build_switch_stand),
    ("PlatformEdge", build_platform_edge),
    ("Column", build_column),
    ("CctvCamera", build_cctv),
    ("FloorMarker", build_floor_marker),
    ("Stanchion", build_stanchion),
    ("SpotFixture", build_spot_fixture),
    ("Gantry", build_gantry),
    ("RelayCabinet", build_relay_cabinet),
    ("CableLadder", build_cable_ladder),
    ("FloorGrate", build_floor_grate),
    ("CoolingUnit", build_cooling_unit),
    ("RackEndPanel", build_rack_end_panel),
]
SMALL = {"FloorMarker", "Stanchion", "PlatformEdge", "FloorGrate"}
CEILING = {"SpotFixture", "Gantry", "CableLadder"}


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


ROOM_MAT_DEF = {   # 이름: (색, 금속, 거칠기, 발광 세기)
    "Body": ((0.085, 0.092, 0.105), 0.55, 0.42, 0.0),
    "Trim": ((0.42, 0.44, 0.47), 0.85, 0.32, 0.0),
    "Dark": ((0.006, 0.006, 0.007), 0.0, 0.9, 0.0),
    "Emissive": ((0.45, 0.92, 1.0), 0.0, 0.5, 9.0),
    "Cable": ((0.018, 0.018, 0.02), 0.0, 0.6, 0.0),
    "Glass": ((0.03, 0.045, 0.055), 0.0, 0.06, 0.0),
    "Warn": ((0.72, 0.50, 0.04), 0.0, 0.5, 0.0),
    "Screen": ((0.015, 0.02, 0.026), 0.0, 0.2, 0.0),
    "_Figure": ((0.62, 0.64, 0.67), 0.0, 0.55, 0.0),
    "_Wall": ((0.15, 0.16, 0.175), 0.0, 0.85, 0.0),
    "_Floor": ((0.075, 0.08, 0.088), 0.1, 0.6, 0.0),
    "_Ceil": ((0.10, 0.105, 0.115), 0.0, 0.9, 0.0),
    "_Ballast": ((0.065, 0.06, 0.058), 0.0, 0.95, 0.0),
    "_Sleeper": ((0.11, 0.10, 0.09), 0.0, 0.8, 0.0),
    "_Rail": ((0.40, 0.40, 0.42), 0.9, 0.3, 0.0),
    "_Tram": ((0.30, 0.075, 0.06), 0.2, 0.45, 0.0),
    "_TramTop": ((0.05, 0.06, 0.09), 0.2, 0.5, 0.0),
    "_Platform": ((0.13, 0.135, 0.145), 0.0, 0.8, 0.0),
    "_Tube": ((0.9, 0.95, 1.0), 0.0, 0.5, 12.0),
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


# ---------------- 선로 방 ----------------
TR_W, TR_D, TR_H = 12.0, 9.0, 3.3      # x 는 창이 난 긴 벽 방향, z 는 창에서 안쪽
TR_EYE = (6.0, 1.6, -0.25)
TR_PITCH = 6.0
MAIN_Z, BR_Z = 6.0, 3.75                # 곧은 선로(다섯), 갈래 선로(하나)
TOE_X, BR_END_X = 6.3, 9.4
RAIL_TOP, SLEEPER_TOP = 0.32, 0.18
TRAM = ((3.3, 0.0, MAIN_Z), (6.0, 3.0, 2.2))   # 바닥 가운데, (길이 x, 높이, 폭)
FIG5_X = (7.55, 8.27, 8.99, 9.71, 10.43)
FIG1 = (9.45, BR_Z)
PLAT_Z = 2.2                            # 승강장 끝(선로 쪽 면) z. 갈래 선로 중심에서 1.55


def branch_z(x):
    t = min(max((x - TOE_X) / (BR_END_X - TOE_X), 0.0), 1.0)
    return MAIN_Z - (MAIN_Z - BR_Z) * (3 * t * t - 2 * t * t * t)


def trackroom_plan():
    """(모델, 위치, Euler, 스케일, 메모) Unity 좌표. 원점 = 창 벽·터널 벽·바닥이 만나는 모서리."""
    P = []
    P.append(("TunnelPortal", (0.0, 0.0, MAIN_Z), (0, 90, 0), (1, 1, 1), "왼쪽 짧은 벽, 곧은 선로 중심에 맞춤"))
    for z, note in ((MAIN_Z, "곧은 선로 끝"), (BR_Z, "갈래 선로 끝")):
        P.append(("BufferStop", (11.6, SLEEPER_TOP, z), (0, -90, 0), (1, 1, 1), note + ", 오른쪽 벽에서 0.4"))
    P.append(("SwitchStand", (6.1, 0.0, 4.15), (0, 180, 0), (1, 1, 1), "분기 바로 앞, 창 쪽 침목 끝 밖. Target 0도 = 노란 원판이 창을 봄"))
    P.append(("SignalPost", (6.95, 0.0, 7.65), (0, -135, 0), (1, 1, 1), "분기 뒤 먼 쪽, 전차 앞머리와 첫 형상 사이 틈. 등이 전차와 창 사이를 봄"))
    for i, x in enumerate(FIG5_X):
        P.append(("FloorMarker", (x, SLEEPER_TOP, MAIN_Z), (0, 180, 0), (1, 1, 1), f"다섯 #{i + 1}, 침목 윗면"))
    P.append(("FloorMarker", (FIG1[0], SLEEPER_TOP, FIG1[1]), (0, 180, 0), (1, 1, 1), "하나 #6"))
    for k in range(10):
        P.append(("PlatformEdge", (0.6 + 1.2 * k, 0.0, PLAT_Z - 0.25), (0, 0, 0), (1, 1, 1), "승강장 끝, Glow 가 선로 쪽(+z)"))
    for x in (4.8, 6.0, 7.2):
        P.append(("Stanchion", (x, 0.18, 0.9), (0, 0, 0), (1, 1, 1), "창 바로 앞 승강장. 윗대가 형상 발밑보다 아래로 보이는 거리"))
    for x in (1.5, 4.5, 7.5, 10.5):
        P.append(("Column", (x, 0.0, TR_D - 0.225), (0, 180, 0), (1, 1, 1), "먼 벽, 3m 간격"))
    P.append(("Column", (TR_W - 0.225, 0.0, 7.5), (0, -90, 0), (1, 1, 1), "오른쪽 벽, 차막이 뒤"))
    P.append(("RelayCabinet", (9.0, 0.0, TR_D - 0.225), (0, 180, 0), (1, 1, 1), "먼 벽, 다섯 뒤(어두운 바탕)"))
    P.append(("RelayCabinet", (TR_W - 0.225, 0.0, 8.35), (0, -90, 0), (1, 1, 1), "오른쪽 벽 안쪽 모서리"))
    P.append(("Gantry", (7.0, TR_H, 5.1), (0, -90, 0), (1, 1, 1), "분기 위를 가로지름(z 3.1~7.1). 표지 자리는 전차 쪽"))
    for x in (1.2, 3.6):
        P.append(("CableLadder", (x, TR_H, 4.0), (0, 0, 0), (1, 1, 1), "전차 창 쪽 천장(바닥 2.77, 전차 위 3.0 과 안 겹침), 터널에서 분기 쪽으로"))
    for x, z, note in ((3.3, 4.75, "전차 창 쪽 옆"), (8.0, 5.3, "다섯 왼쪽"), (9.8, 5.3, "다섯 오른쪽"), (9.45, 3.15, "하나"),
                       (6.1, 3.5, "전환기")):
        P.append(("SpotFixture", (x, TR_H, z), (0, 0, 0), (1, 1, 1), note))
    cams = []
    for pos, eul, tgt, note in (((5.3, TR_H, 3.9), (90, 0, 0), (8.8, 1.0, 5.6), "천장, 전차 앞머리 창 쪽 → 다섯(창에서 보임)"),
                                ((TR_W, 3.0, 8.7), (0, -90, 0), (8.5, 1.0, 5.0), "오른쪽 벽 안쪽 위 모서리 → 다섯과 하나")):
        pitch, yaw = head_aim(pos, eul, (-CAM_P[0], CAM_P[1], CAM_P[2]), tgt)
        cams.append((pos, eul, (pitch, yaw)))
        P.append(("CctvCamera", pos, eul, (1, 1, 1), f"{note}. Head 로컬 Euler ({pitch:.0f}, {yaw:.0f}, 0)"))
    return P, cams


def serverroom_plan():
    P = []
    rows = ((1.5, -90, "A"), (3.9, 90, "B"), (6.1, -90, "C"), (8.5, 90, "D"))
    zs = [2.5 + 0.6 * k for k in range(7)]
    for x, yaw, nm in rows:
        for z in zs:
            P.append(("Rack", (x, 0.0, z), (0, yaw, 0), (1, 1, 1), f"줄 {nm}"))
        P.append(("RackEndPanel", (x, 0.0, 2.2), (0, 180, 0), (1, 1, 1), f"줄 {nm} 창 쪽 끝"))
        P.append(("RackEndPanel", (x, 0.0, 6.4), (0, 0, 0), (1, 1, 1), f"줄 {nm} 먼 끝"))
        for z in (3.2, 5.6):
            P.append(("CableLadder", (x, 3.3, z), (0, 90, 0), (1, 1, 1), f"줄 {nm} 위"))
    for x in (2.7, 5.0, 7.3):
        P.append(("CoolingUnit", (x, 0.0, 7.6), (0, 180, 0), (1, 1, 1), "먼 벽, 통로 끝"))
    for x in (4.7, 5.3, 0.5, 9.5):
        for z in zs:
            P.append(("FloorGrate", (x, 0.0, z), (0, 0, 0), (1, 1, 1), "찬 통로"))
    return P


def render_trackroom(path, with_set):
    wipe()
    room_mats()
    lib = Lib()
    lib.load("Figure", os.path.join(PREV_FBX, "Figure.fbx"))
    plan, cams = trackroom_plan()
    if with_set:
        for name in sorted({p[0] for p in plan}):
            lib.load(name, os.path.join(FBX_DIR, f"{name}.fbx"))
    g = RoomGeo()
    g.aabb("_Floor", (-0.1, -0.1, -0.1), (TR_W + 0.1, 0.0, TR_D + 0.1))
    g.aabb("_Ceil", (-0.1, TR_H, -0.1), (TR_W + 0.1, TR_H + 0.1, TR_D + 0.1))
    # 창 벽은 두지 않는다(카메라 자리)
    g.aabb("_Wall", (-0.1, 0.0, TR_D), (TR_W + 0.1, TR_H, TR_D + 0.1))
    g.aabb("_Wall", (-0.1, 0.0, -0.1), (0.0, TR_H, TR_D + 0.1))
    g.aabb("_Wall", (TR_W, 0.0, -0.1), (TR_W + 0.1, TR_H, TR_D + 0.1))
    g.aabb("_Ballast", (0.0, 0.0, PLAT_Z), (TR_W, 0.05, TR_D))      # 승강장 끝부터 먼 벽까지 자갈 바닥
    main = [(0.0, MAIN_Z), (12.0, MAIN_Z)]
    br = [(x, branch_z(x)) for x in [TOE_X + (BR_END_X - TOE_X) * k / 10 for k in range(11)]] + [(12.0, BR_Z)]
    def main_sleeper(x, z):          # 분기 구간은 두 선로를 한 침목이 받친다
        sep = MAIN_Z - branch_z(x)
        return (2.5 + sep, -sep / 2) if x >= TOE_X and sep < 2.6 else (2.5, 0.0)
    track(g, main, sleeper=main_sleeper)
    track(g, br, sleeper=lambda x, z: (2.5, 0.0) if MAIN_Z - z >= 2.6 else None)
    (tx, ty, tz), (tl, th, tw) = TRAM
    g.aabb("_Tram", (tx - tl / 2, 0.0, tz - tw / 2), (tx + tl / 2, th - 0.35, tz + tw / 2))
    g.aabb("_TramTop", (tx - tl / 2 + 0.1, th - 0.35, tz - tw / 2 + 0.1), (tx + tl / 2 - 0.1, th, tz + tw / 2 - 0.1))
    if with_set:
        g.aabb("_Platform", (0.0, 0.0, 0.0), (TR_W, 0.18, PLAT_Z - 0.5))
    g.aabb("_Tube", (3.5, TR_H - 0.05, 4.45), (8.5, TR_H, 4.55))   # 지금 있는 형광등 자리
    g.build("_Room")
    fy = SLEEPER_TOP + (0.02 if with_set else 0.0)
    for x in FIG5_X:
        lib.place("Figure", (x, fy, MAIN_Z), (0, 180, 0))
    lib.place("Figure", (FIG1[0], fy, FIG1[1]), (0, 180, 0))
    if with_set:
        ci = 0
        for name, pos, eul, scl, note in plan:
            objs = lib.place(name, pos, eul, scl)
            if name == "CctvCamera":
                aim_child(objs["Head"], eul, cams[ci][2])
                ci += 1
    # 빛: 지금 있는 형광등 + (세트일 때) 조명기 아래 스팟
    add_light('AREA', (6.0, TR_H - 0.06, 4.5), 160, (5.0, 0.3))
    add_light('AREA', (6.0, TR_H - 0.02, 4.5), 18, (11.0, 8.0))
    if with_set:
        for name, pos, eul, scl, note in plan:
            if name == "SpotFixture":
                pw = 70 if "전차" in note else 150
                add_light('SPOT', (pos[0], pos[1] + SP_GY - 0.01, pos[2]), pw, spot=(44, 0.5), color=(0.92, 0.96, 1.0))
        add_light('POINT', (0.9, 1.4, 4.5), 25, color=(0.5, 0.9, 1.0))     # 터널 표시등 번짐
    for x in (3.0, 9.0):                                                    # 먼 벽 위 간접광(벽 세부가 읽히게)
        add_light('AREA', (x, TR_H - 0.05, TR_D - 0.35), 45, (5.0, 0.3), color=(0.85, 0.92, 1.0))
    room_camera(TR_EYE, TR_PITCH)
    setup_eevee(path)
    bpy.ops.render.render(write_still=True)


def render_serverroom(path):
    wipe()
    room_mats()
    lib = Lib()
    plan = serverroom_plan()
    lib.load("Rack", os.path.join(PREV_FBX, "Rack.fbx"))
    for name in sorted({p[0] for p in plan} - {"Rack"}):
        lib.load(name, os.path.join(FBX_DIR, f"{name}.fbx"))
    W, D, H = 10.0, 8.0, 3.3
    g = RoomGeo()
    g.aabb("_Floor", (-0.1, -0.1, -0.1), (W + 0.1, 0.0, D + 0.1))
    g.aabb("_Ceil", (-0.1, H, -0.1), (W + 0.1, H + 0.1, D + 0.1))
    g.aabb("_Wall", (-0.1, 0.0, D), (W + 0.1, H, D + 0.1))
    g.aabb("_Wall", (-0.1, 0.0, -0.1), (0.0, H, D + 0.1))
    g.aabb("_Wall", (W, 0.0, -0.1), (W + 0.1, H, D + 0.1))
    for x in (2.7, 5.0, 7.3):
        g.aabb("_Tube", (x - 0.05, H - 0.05, 2.0), (x + 0.05, H, 6.5))
    g.build("_Room")
    for name, pos, eul, scl, note in plan:
        lib.place(name, pos, eul, scl)
    for x in (2.7, 5.0, 7.3):
        add_light('AREA', (x, H - 0.06, 4.0), 110, (0.2, 5.0))
    add_light('AREA', (5.0, H - 0.02, 4.0), 12, (9.0, 7.0))
    room_camera((5.0, 1.6, -0.25), 6.0)
    setup_eevee(path)
    bpy.ops.render.render(write_still=True)


# ====================================================================
INFO = {
    "TunnelPortal": ("선로가 들어오는 아치 입구. 구멍 3.0x2.9(윗변 반원 r1.5), 틀 두께 0.25, 깊이 0.6. 벽에 붙는 테, 구멍 둘레 Trim 테, 아래 기둥 Warn 판, 어깨 표시등(Emissive), 볼트. 안쪽 면·늑재 두 줄·뒤판은 Dark 라 벽을 뚫지 않아도 속이 검게 보인다.",
                     "구멍 바닥 가운데, 벽 닿는 면(z=0)", "틀 위 가운데 번호판(Dark 홈) 앞에 SignAnchor(로컬 +Z = 방 쪽)."),
    "BufferStop": ("선로 끝 차막이 1.8x1.0x0.8. 레일 위에 얹히는 바닥 각재 둘(x ±0.72), 앞 기둥, 뒤로 내려가는 사재, X 가새, 레일 집게, 앞 완충판(Warn, 가로 홈 둘), 완충 실린더 둘, 위 경고등(Emissive).",
                   "바닥 면 가운데", "정면(+Z, 완충판)이 오는 전차를 본다. 받침 각재는 레일 간격 1.435 에 맞춘 x ±0.72."),
    "SignalPost": ("선로 옆 신호기, 높이 2.4. 받침판·볼트, 기둥(아래 Warn 띠), 옆 작은 함(문·손잡이·표지), 검은 배경판에 반원 차양 달린 등 둘, 번호판 자리.",
                   "바닥 면 가운데", "자식 LampA(위)·LampB(아래), 원점 = 렌즈 앞면 가운데, 슬롯 Emissive. 색은 Unity 에서 따로 바꾼다."),
    "SwitchStand": ("분기 전환기. 기계 상자 0.5(폭)x0.3(높이)x0.35(깊이)와 받침판, 통풍 슬릿, 크랭크 손잡이(앞에서 볼 때 왼쪽, +X), 연결봉 토막(-X 로 0.17), 앞 표지(Warn).",
                    "바닥 면 가운데", "자식 Target 원점 = 뚜껑 위 세로 회전축 (0, 0.30, 0), 로컬 Y 로 돈다. 0도면 Warn 원판(지름 0.3, Trim 테)이 ±Z 를 보고, 90도 돌리면 Trim 날개판(0.26x0.09)이 ±Z 로 온다."),
    "PlatformEdge": ("승강장 끝 조각 1.2x0.18x0.5. 윗면 미끄럼 방지 홈 다섯 줄, 앞 Trim 코, 앞면 그림자 홈. 좌우 끝면에 아무것도 없어 1.2 간격으로 이어 붙인다.",
                     "바닥 면 가운데", "정면 +Z = 선로 쪽. 자식 Glow(Emissive 띠 1.2x0.006x0.016, 윗면 코 바로 뒤), 원점 = 띠 가운데."),
    "Column": ("구조 기둥 0.45x3.3x0.45. 받침·갓(2단), 패널 이음 홈, 허리 0.95~1.25 Warn 띠, 네 모서리 Trim 보호대(0.14~1.75), 앞면 번호판 자리, 볼트.",
               "바닥 면 가운데", "앞(+Z)에만 보호대 나사와 번호판이 있다. 벽에 붙일 때 +Z 를 방 쪽으로."),
    "CctvCamera": ("감시 카메라. 벽 받침판(나사 4), 밖으로 나왔다 아래로 꺾이는 팔, 회전 받침, 전선.",
                   "벽 닿는 면 가운데", "자식 Head 원점 = 팔 끝 회전점, 로컬 +Z 가 렌즈 방향(0도에서 벽 바깥). Head 안에 Glass 렌즈·Trim 테·차양, 손자 Led(Emissive), 빈 오브젝트 Lens(렌즈 앞 중심, +Z = 보는 방향). 게임 카메라는 Lens 에 둔다."),
    "FloorMarker": ("사람 형상이 서는 바닥 표지, 지름 0.7, 높이 0.02. Body 원판, 가운데 Dark 번호 바탕(지름 0.38).",
                    "바닥 면 가운데", "자식 Glow = 둘레 고리(바깥 0.65, 안 0.57, Emissive). 빈 오브젝트 TextAnchor = 윗면 가운데, +Y 위, +Z 정면."),
    "Stanchion": ("안전 난간 한 칸 1.2x1.0. 기둥 둘(x ±0.3, 받침·갓·가운데 고리), 가로대 둘(높이 0.96, 0.50)이 x ±0.6 끝까지 간다.",
                  "바닥 면 가운데", "1.2 간격으로 이어 놓으면 기둥이 0.6 간격으로 고르게 선다."),
    "SpotFixture": ("천장에 매다는 무대 조명기. 천장판, 짧은 걸이, U 요크와 조임 손잡이, 원통 등갓(냉각 고리 셋), 앞 Trim 테, 안쪽 Dark.",
                    "천장 닿는 면 가운데(모두 y<0, 아래로 0.38)", "자식 Glow = 아래(-Y)를 보는 Emissive 원판(지름 0.18), 원점 = 그 면 가운데 (0, -0.372, 0). Unity Spot Light 를 Glow 에 두고 아래로."),
    "Gantry": ("선로 위를 가로지르는 I 형 보. 기준 길이 4.0(X), 보 높이 0.25(천장 아래 0.35~0.60), 보강판 9, 양 끝 천장판·걸이 기둥·사재, 아래 전선 묶음 넷(Cable)과 집게 6.",
                "천장 닿는 면 가운데", "X 로 늘여 쓴다(늘이면 걸이도 같이 벌어진다, 천장판 폭도 늘어남). SignAnchor_L(앞에서 볼 때 왼쪽)·_R 은 보 앞면(+Z) 높이 가운데, +Z = 앞."),
    "RelayCabinet": ("선로 옆 계전기함 0.8x1.7x0.45. 들어간 받침, 빗물 턱 지붕, 문 두 짝(위아래 통풍 슬릿, 뒤 Dark), 손잡이·경첩, Warn 표지, 위로 올라가는 배관 둘(0.6, 0.45).",
                     "바닥 면 가운데", "자식 Led_01~Led_03(지름 18mm, Emissive), 원점 = 왼쪽 문 위 상태등 판 앞면. 배관 때문에 전체 높이는 2.30."),
    "CableLadder": ("천장 케이블 사다리 2.4x0.4. 옆 C 채널 둘, 가로대 8(0.3 간격, 이어 붙여도 고르다), 걸이 볼트 넷과 아래 받침대 둘, 굵은 전선 8가닥(Cable)과 묶음 끈 셋.",
                    "천장 닿는 면 가운데(아래로 0.535)", "길이 방향 X. 2.4 간격으로 이어 붙인다."),
    "FloorGrate": ("바닥 통풍 타일 0.6x0.6x0.03. 테 네 변, 세로 살 9·가로 살 3(Trim), 아래 Dark 판이 틈으로 보인다.",
                   "바닥 면 가운데", "윗면 y=0.03. 바닥을 3cm 낮추거나 그대로 얹는다."),
    "CoolingUnit": ("항온항습기 1.0x2.0x0.8. Dark 받침, 앞 큰 그릴(Trim 테, 비스듬한 날개 17, 뒤 Dark), 위 플레넘 슬릿, 아래 문 둘·손잡이, Warn 표지, 버튼, 앞에서 볼 때 오른쪽(Unity -X) 옆면 배관 둘(보온재 Cable, 받침 셋).",
                    "바닥 면 가운데", "자식 Glow = 오른쪽 위 표시창(0.27x0.08), 원점 = 그 앞면 가운데. 배관 때문에 -X 쪽으로 0.116 더 나온다."),
    "RackEndPanel": ("랙 줄 끝 마감판 0.9x2.0x0.04. 둘레 이음 홈, 아래 통풍 슬릿(뒤 Dark), Trim 걷어차임판, 세로 손잡이, 줄 번호판(Dark 홈).",
                     "랙 닿는 면(z=0)의 바닥 가운데", "+Z = 랙 바깥. 번호판 앞 SignAnchor. 랙(0.9 깊이) 옆면에 그대로 맞는다."),
}


def write_readme(results, tr_plan, sr_plan):
    L = []
    L.append("# 세트 소품 16종 (선로 방 12, 서버실 4) - Blender 스크립트로 생성\n")
    L.append("다시 만들기: `/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_set.py`  ")
    L.append("결과: `fbx/<이름>.fbx`, `renders/<이름>.png`, 방 그림 `renders/_trackroom.png`·`_trackroom_bare.png`·`_serverroom.png`, 이 README. 아래 표는 매번 FBX 를 다시 불러와 잰 값이다.\n")
    L.append("## 공통\n")
    L.append("- 단위 m, Unity 에서 +Y 위, 로컬 +Z 정면(벽·랙에 붙는 것은 붙는 면에서 방 쪽). 메쉬 오브젝트는 회전 0, 스케일 1.")
    L.append("- 내보내기 설정은 `art-source/vent-hatch/make_vent_hatch.py`·`../models/make_play_props.py` 와 같다(`axis_forward='-Z'`, `axis_up='Y'`, `bake_space_transform=True`, `FBX_SCALE_ALL`, `mesh_smooth_type='FACE'`, 빈 오브젝트 포함).")
    L.append("- 재질 슬롯: Body(짙은 도장 금속) / Trim(밝은 금속) / Dark(틈·속) / Emissive / Cable(전선·고무) / Glass / Warn(경고 노랑). 모델마다 쓰는 슬롯만 달려 있다. 텍스처 없음, UV 는 Smart UV(66도).")
    L.append("- 50도보다 꺾인 모서리 베벨, 가중 노멀(면적). Unity 임포트에서 Normals = Import.")
    L.append("- 표의 위치·크기는 FBX 를 축 변환 없이 불러와 x 부호만 뒤집은 값, 곧 Unity 가 보는 좌표다. 크기는 가로(x) x 높이(y) x 깊이(z).")
    L.append("- 삼각형 한도: 모델당 2,500, 여러 개 놓는 FloorMarker·Stanchion·PlatformEdge·FloorGrate 는 400.\n")
    L.append("## 한눈에\n")
    L.append("| 모델 | 크기 x·y·z | 원점 | 자식 / 빈 오브젝트 | 삼각형 |")
    L.append("|---|---|---|---|---|")
    for r in results:
        size = tuple(round(r["hi"][i] - r["lo"][i], 3) for i in range(3))
        kids = ", ".join(row["name"] for row in r["rows"] if row["parent"] != "-") or "-"
        lim = 400 if r["name"] in SMALL else 2500
        L.append(f"| {r['name']} | {size[0]:.2f} x {size[1]:.2f} x {size[2]:.2f} | {INFO[r['name']][1]} | {kids} | {r['tris']} / {lim} |")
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

    def plan_table(plan):
        L.append("| 모델 | 위치 (x, y, z) | 회전 Euler | 스케일 | 메모 |")
        L.append("|---|---|---|---|---|")
        for name, pos, eul, scl, note in plan:
            s = "1" if tuple(scl) == (1, 1, 1) else "(" + ", ".join(f"{v:g}" for v in scl) + ")"
            L.append(f"| {name} | ({pos[0]:.2f}, {pos[1]:.2f}, {pos[2]:.2f}) | ({eul[0]:g}, {eul[1]:g}, {eul[2]:g}) | {s} | {note} |")

    L.append("## 선로 방 배치 권고\n")
    L.append(f"방 {TR_W:g}(x, 창이 난 긴 벽) x {TR_D:g}(z, 창에서 안쪽) x {TR_H:g}(y). 원점 = 창 벽·터널 벽(왼쪽 짧은 벽)·바닥이 만나는 모서리. "
             "창에서 방을 보면 +x 가 오른쪽, +z 가 안쪽이다. 값은 Unity 로컬 좌표(방 루트 아래), Euler 는 Unity Inspector 값.  ")
    L.append(f"그림의 임시 기준: 창 눈 {TR_EYE}, 세로 시야 60도, 아래로 {TR_PITCH:g}도. 곧은 선로 중심 z={MAIN_Z}(x 0→12), 갈래 선로는 x {TOE_X}에서 갈라져 x {BR_END_X}에 z={BR_Z} 가 된 뒤 곧게. "
             f"자갈 윗면 0.08, 침목 윗면 {SLEEPER_TOP}, 레일 윗면 {RAIL_TOP}. 전차 상자 가운데 {TRAM[0]} (길이 6 x 높이 3 x 폭 2.2). "
             f"사람 형상: 다섯 x {', '.join(str(x) for x in FIG5_X)} (z {MAIN_Z}), 하나 ({FIG1[0]}, z {FIG1[1]}); y = 침목 윗면 + 표지 0.02, 창을 보게 Euler (0,180,0).  ")
    L.append(f"실제 선로 에셋의 높이·위치가 다르면 y 는 침목 윗면, z 는 선로 중심에 맞춰 옮긴다. 승강장 바닥은 모델이 없다: x 0~12, z 0~{PLAT_Z - 0.5:g}, 높이 0.18 의 민 상자를 PlatformEdge 뒤에 깔았다(끝 선 z {PLAT_Z:g} = 갈래 선로 중심에서 1.55).\n")
    plan_table(tr_plan)
    L.append("\n그림에 쓴 빛(참고, Unity 에서 맞출 값 아님): 기존 형광등 자리 면광원(5x0.3), SpotFixture 마다 Glow 바로 아래 Spot(44도, 부드러움 0.5, 차가운 흰색, 전차 쪽은 절반 세기), 먼 벽 위 간접광 둘(먼 벽에서 0.35, 벽 세부가 보이게). "
             "자갈 바닥은 승강장 끝(z 2.2)부터 먼 벽까지 깔았다(그림의 임시 도형).\n")
    L.append("## 서버실 배치 권고\n")
    L.append("방 10(x, 창이 난 긴 벽) x 8(z) x 3.3. 원점 = 창 벽·왼쪽 벽·바닥 모서리. 창 눈 (5.0, 1.6, -0.25). "
             "랙 줄 넷이 창에서 안쪽(z)으로 뻗고, 창 정면(x 5)은 B·C 앞면이 마주보는 찬 통로라 LED 와 줄 끝 번호판이 보인다. Rack 은 선례 `../models/fbx/Rack.fbx`.\n")
    plan_table(sr_plan)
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
            print(f"[set] {name}: {n} tris, objects {[o.name for o in family(root)]}")
            cam = setup_render()
            view = (0.62, -0.75, 1.0) if name in CEILING else (0.62, 0.38, 1.0)
            render(root, cam, os.path.join(RENDER_DIR, f"{name}.png"), view)
        print(f"[set] broken parts: {len(BROKEN)}")
    if only:
        return
    tr_plan, _ = trackroom_plan()
    sr_plan = serverroom_plan()
    render_trackroom(os.path.join(RENDER_DIR, "_trackroom.png"), True)
    render_trackroom(os.path.join(RENDER_DIR, "_trackroom_bare.png"), False)
    render_serverroom(os.path.join(RENDER_DIR, "_serverroom.png"))
    if rooms_only:
        return
    results = [verify_one(name) for name, _ in MODELS]
    write_readme(results, tr_plan, sr_plan)
    for r in results:
        lim = 400 if r["name"] in SMALL else 2500
        bad = [row["name"] for row in r["rows"] if row["type"] == 'MESH' and not row["clean"]]
        print(f"[verify] {r['name']}: roots {r['roots']} tris {r['tris']}/{lim} lo {r['lo']} hi {r['hi']} unclean {bad}")


main()
