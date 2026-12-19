# "인간 실격" 플레이 소품 9종을 만들어 fbx/<이름>.fbx, renders/<이름>.png, README.md 로 저장한다.
#
#   /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_play_props.py
#   ... --python make_play_props.py -- --only Kiosk,Lever     (일부만, README 는 쓰지 않는다)
#
# 좌표 약속: 모델은 "게임 좌표"(x = 오른쪽, y = 위, z = 정면/보는 사람 쪽)로 짓고,
# Blender 로 넘길 때 (x, y, z) -> (x, -z, y) 로 돌린다. 즉 Blender 안에서는 -Y 가 정면, Z 가 위다.
# 내보내기 설정은 art-source/vent-hatch/make_vent_hatch.py 와 같다
# (-Z 앞, Y 위, Apply Transform). 그 해치는 Unity 에서 앞 +Z, 위 +Y 로 들어왔다.
# 빈 오브젝트도 같은 규칙: Unity 로컬 +Z = Blender 로컬 -Y, Unity 로컬 +Y = Blender 로컬 +Z.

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
VENT_HATCH = "/Users/kyuchan/Contest/Gamejam/GameJam/Assets/Models/VentHatch.fbx"

SLOTS = ("Body", "Trim", "Screen", "Emissive", "Glass")
SLOT_COLOR = {   # 확인용 그림에만 쓰는 색. Unity 에서는 재질을 새로 입힌다.
    "Body": (0.155, 0.165, 0.185),
    "Trim": (0.46, 0.48, 0.51),
    "Screen": (0.025, 0.035, 0.045),
    "Emissive": (0.40, 0.88, 0.92),
    "Glass": (0.28, 0.40, 0.46),
}
BEVEL_ANGLE = 50.0     # 이 각도보다 꺾인 모서리만 베벨
SMOOTH_ANGLE = 50.0    # 이 각도보다 완만한 모서리는 부드럽게 (8각 원통, 2단 베벨은 부드럽게)
U1 = 0.0445            # 랙 1U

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
# 도형 조각 (게임 좌표, bmesh 에 바로 쌓는다)
# ====================================================================
class Piece:
    """with Piece(bm, M): 안에서 원점 기준으로 만든 꼭짓점을 끝날 때 M 으로 옮긴다.
    bmesh 는 지운 자리를 다시 쓰므로 "뒤에 붙은 것 = 새것"이 아니다. 들어갈 때 있던 것을 기억해 뺀다."""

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
    """모서리 좌표로 주는 상자."""
    box(bm, x1 - x0, y1 - y0, z1 - z0, M @ T((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), slot)


def cyl(bm, r, h, segs, M=I4, slot="Body", axis='Y', r2=None, rot=0.0):
    """가운데가 원점인 원통. axis 방향으로 길이 h."""
    A = {'Y': RX(-90), 'Z': I4, 'X': RY(90)}[axis]
    with Piece(bm, M @ A @ RZ(rot)) as p:
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                              radius1=r, radius2=r if r2 is None else r2, depth=h)
        set_slot(p.faces(), slot)


def screw(bm, x, y, z, M=I4, r=0.0045, slot="Trim", axis='Z'):
    """판 위에 얹힌 육각 나사 머리(높이 2mm). (x,y,z) 는 판 면 위 점."""
    off = {'Z': (0, 0, 0.001), 'Y': (0, 0.001, 0), 'X': (0.001, 0, 0)}[axis]
    cyl(bm, r, 0.002, 6, M @ T(x + off[0], y + off[1], z + off[2]), slot, axis, rot=30.0)


def box_recess(bm, sx, sy, sz, rect, M=I4, slot="Body"):
    """앞면(+z)에 직사각 홈이 있는 상자. rect = (cx, cy, w, h, depth, 홈 바닥 재질).
    bmesh 연산(inset/extrude)은 꼭짓점 순서가 실행마다 달라져서, 면을 하나하나 직접 만든다."""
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
            faces.append(bm.faces.new((back[k], back[j], front[j], front[k])))     # 옆면
            faces.append(bm.faces.new((front[k], front[j], lip[j], lip[k])))       # 앞 테
            faces.append(bm.faces.new((lip[k], lip[j], floor[j], floor[k])))      # 홈 벽
        set_slot(faces, slot)
        set_slot([bm.faces.new(floor)], inner)


def prism(bm, pts, z0, z1, M=I4, slot="Body"):
    """xy 평면 다각형(반시계)을 z0..z1 로 뽑는다."""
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
    """가운데가 뚫린 직사각 테(앞뒤 z0..z1)."""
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


def lathe(bm, rings, segs, M=I4, slot="Body"):
    """rings = [(y, rx, rz[, 초타원 지수])] 아래에서 위로. 첫 고리는 바닥 면으로 막고 마지막은 꼭짓점 하나로 모은다."""
    with Piece(bm, M) as p:
        loops = []
        for ring in rings[:-1]:
            y, rx, rz = ring[:3]
            e = 2.0 / (ring[3] if len(ring) > 3 else 2.0)     # 초타원 지수: 2 = 타원, 클수록 네모에 가깝다
            def sp(t):
                return math.copysign(abs(t) ** e, t)
            loops.append([bm.verts.new((rx * sp(math.sin(2 * math.pi * k / segs)), y, rz * sp(math.cos(2 * math.pi * k / segs))))
                          for k in range(segs)])
        top = bm.verts.new((0.0, rings[-1][0], 0.0))
        bm.faces.new(list(reversed(loops[0])))
        for A, B in zip(loops, loops[1:]):
            for k in range(segs):
                bm.faces.new((A[k], A[(k + 1) % segs], B[(k + 1) % segs], B[k]))
        L = loops[-1]
        for k in range(segs):
            bm.faces.new((L[k], L[(k + 1) % segs], top))
        set_slot(p.faces(), slot)


# ====================================================================
# 조각 -> 메쉬 -> 오브젝트
# ====================================================================
SC = None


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
    # 불리언은 슬롯이 없는 메쉬의 재질 번호를 0 으로 되돌린다. 다섯 슬롯을 다 달아 두면 번호가 그대로 남는다.
    for sl in SLOTS:
        me.materials.append(MATS[sl])
    return me


def part(build, bevel=0.0, segs=2, cut=None, cut_first=False, angle=BEVEL_ANGLE):
    """조각 하나: (홈 파기) + 베벨 + (홈 파기) 를 적용한 메쉬."""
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
    # 베벨·불리언이 망가지면(튀어나온 꼭짓점, 사라진 면) 바로 알린다
    def bounds(m):
        if not len(m.vertices):
            return None
        return [(min(v.co[i] for v in m.vertices), max(v.co[i] for v in m.vertices)) for i in range(3)]
    b0, b1 = bounds(me), bounds(out)
    if b1 is None or any(b1[i][0] < b0[i][0] - 0.002 or b1[i][1] > b0[i][1] + 0.002 for i in range(3)) \
            or len(out.polygons) < len(me.polygons) * 0.5:
        print(f"[props] WARNING part broke: in {b0} out {b1} faces {len(me.polygons)}->{len(out.polygons)}")
        BROKEN.append((b0, b1))
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    if cutter:
        cme = cutter.data
        bpy.data.objects.remove(cutter)
        bpy.data.meshes.remove(cme)
    return out


MATS = {}
BROKEN = []


def get_mats():
    for s in SLOTS:
        m = bpy.data.materials.get(s) or bpy.data.materials.new(s)
        m.diffuse_color = (*SLOT_COLOR[s], 1.0)
        m.metallic = 0.0 if s in ("Screen", "Emissive", "Glass") else 0.7
        m.roughness = 0.45
        MATS[s] = m


def make_object(name, parts, pivot=(0.0, 0.0, 0.0), parent=None):
    """parts(메쉬 목록)를 하나로 합쳐 오브젝트로. pivot(게임 좌표)이 오브젝트 원점."""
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
    # 가중 노멀: 큰 평면은 평평하게, 베벨 띠가 휘어짐을 받는다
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
    ob.location = C @ Vector(pivot)
    if parent is not None:
        ob.parent = parent
        ob.location = C @ Vector(pivot) - parent.matrix_world.translation
    return ob


def make_empty(name, pos, R=I4, parent=None):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'ARROWS'
    e.empty_display_size = 0.06
    _link(e)
    e.matrix_basis = C @ T(*pos) @ R @ CI
    if parent is not None:
        e.parent = parent
    return e


# ====================================================================
# 1. Kiosk
# ====================================================================
def build_kiosk():
    tilt = -15.0                     # 위가 뒤로 간다
    HW, HH, HD = 0.60, 0.35, 0.10    # 머리 가로, 세로, 깊이
    SW, SH, SD = 0.50, 0.281, 0.008  # 화면 홈
    s_cy = 0.012                     # 머리 안에서 화면 가운데 높이(아래 테를 조금 넓게)
    R = RX(tilt)
    screen_local = Vector((0.0, s_cy, HD / 2 - SD))
    screen_world = Vector((0.0, 1.18, 0.035))
    head_c = screen_world - (R.to_3x3() @ screen_local)
    MH = T(*head_c) @ R
    col_z = -0.035

    parts = []
    # 받침: 위 판 + 들어간 걸레받이
    parts.append(part(lambda bm: (bx(bm, -0.21, 0.21, 0.022, 0.07, -0.18, 0.18),
                                  bx(bm, -0.195, 0.195, 0.0, 0.026, -0.165, 0.165)), 0.005, 2))
    # 받침 윗면 덮개판 + 볼트
    def base_cover(bm):
        bx(bm, -0.15, 0.15, 0.069, 0.074, -0.13, 0.11, "Trim")
        for x in (-0.125, 0.125):
            for z in (-0.105, 0.085):
                screw(bm, x, 0.074, z, axis='Y', r=0.006)
    parts.append(part(base_cover, 0.0015, 1))
    # 기둥: 앞면 점검 패널 홈 + 아래 통풍 슬릿
    def column(bm):
        box_recess(bm, 0.16, 0.95, 0.12, (0.0, 0.04, 0.124, 0.62, 0.0025, "Body"),
                   T(0, 0.07 + 0.475, col_z))
    def column_slits(bm):
        for i in range(5):
            y = 0.13 + i * 0.022
            bx(bm, -0.05, 0.05, y, y + 0.008, col_z + 0.04, col_z + 0.08)
    parts.append(part(column, 0.005, 2, cut=column_slits))
    def column_screws(bm):
        fz = col_z + 0.06 - 0.0025
        for x in (-0.05, 0.05):
            for y in (0.07 + 0.475 + 0.04 - 0.29, 0.07 + 0.475 + 0.04 + 0.29):
                screw(bm, x, y, fz, r=0.004)
    parts.append(part(column_screws, 0.0006, 1))
    # 머리 받침 목(기둥 위 -> 머리 뒤)
    parts.append(part(lambda bm: bx(bm, -0.065, 0.065, 0.99, 1.10, col_z - 0.045, col_z + 0.035), 0.004, 2))
    # 머리: 화면 홈 + 뒤 덮개(통풍 슬릿)
    parts.append(part(lambda bm: box_recess(bm, HW, HH, HD, (0.0, s_cy, SW, SH, SD, "Screen"), MH), 0.005, 2))
    def head_back(bm):
        bx(bm, -0.24, 0.24, -0.13, 0.13, -HD / 2 - 0.035, -HD / 2 + 0.01, M=MH)
    def head_back_slits(bm):
        for i in range(6):
            x = -0.125 + i * 0.05
            bx(bm, x - 0.006, x + 0.006, 0.02, 0.10, -HD / 2 - 0.06, -HD / 2 - 0.028, M=MH)
    parts.append(part(head_back, 0.008, 2, cut=head_back_slits))
    # 아래 테의 상태 띠(Emissive), 위 테의 카메라(Glass + Trim 테)
    bot_y = (-HH / 2 + (s_cy - SH / 2)) / 2
    top_y = (HH / 2 + (s_cy + SH / 2)) / 2
    parts.append(part(lambda bm: bx(bm, -0.09, 0.09, bot_y - 0.0025, bot_y + 0.0025, HD / 2 - 0.002, HD / 2 + 0.0015,
                                    "Emissive", MH), 0.001, 1))
    def cam(bm):
        tube(bm, 0.011, 0.0065, 0.003, 16, MH @ T(0, top_y, HD / 2) @ RX(90), "Trim")
        cyl(bm, 0.0068, 0.004, 16, MH @ T(0, top_y, HD / 2), "Glass", 'Z')
    parts.append(part(cam, 0.0, 1))

    root = make_object("Kiosk", parts)
    anchor = screen_world + R.to_3x3() @ Vector((0, 0, 0.002))
    make_empty("ScreenAnchor", tuple(anchor), R, root)
    return root


# ====================================================================
# 2. Lever
# ====================================================================
def build_lever():
    PIV_Y = 0.028
    SLOT_W, SLOT_L = 0.034, 0.104
    parts = []

    def base(bm):
        bx(bm, -0.11, 0.11, 0.0, 0.05, -0.08, 0.08)
    def base_cut(bm):
        bx(bm, -SLOT_W / 2, SLOT_W / 2, 0.010, 0.07, -SLOT_L / 2, SLOT_L / 2)
        # 옆면 아래 띠 홈(패널 라인)
        for s in (-1, 1):
            bx(bm, s * 0.11 - 0.002, s * 0.11 + 0.002, 0.012, 0.015, -0.09, 0.09)
        bx(bm, -0.12, 0.12, 0.012, 0.015, 0.078, 0.082)
        bx(bm, -0.12, 0.12, 0.012, 0.015, -0.082, -0.078)
    parts.append(part(base, 0.004, 2, cut=base_cut, cut_first=True))

    # 홈 둘레 덮개판(Trim) + 눈금(0, ±35도 자리)
    def plate(bm):
        bx(bm, -0.040, 0.040, 0.05, 0.054, -0.07, 0.07, "Trim")
    def plate_cut(bm):
        bx(bm, -SLOT_W / 2, SLOT_W / 2, 0.04, 0.06, -SLOT_L / 2, SLOT_L / 2, "Trim")
        for z in (-0.044, 0.0, 0.044):
            for s in (-1, 1):
                bx(bm, s * 0.0215, s * 0.0335, 0.0525, 0.06, z - 0.0012, z + 0.0012, "Trim")
    parts.append(part(plate, 0.0012, 1, cut=plate_cut, cut_first=True))

    def bolts(bm):
        for x in (-0.085, 0.085):
            for z in (-0.055, 0.055):
                screw(bm, x, 0.05, z, axis='Y', r=0.006)
        # 축 끝 마개(양옆)
        for s in (-1, 1):
            cyl(bm, 0.013, 0.004, 16, T(s * 0.112, PIV_Y, 0.0), "Trim", 'X')
    parts.append(part(bolts, 0.0008, 1))
    root = make_object("Lever", parts)

    # Arm: 원점 = 회전축(로컬 X)
    arm = []
    def hub(bm):
        cyl(bm, 0.0125, 0.028, 16, T(0, PIV_Y, 0), "Body", 'X')
        cyl(bm, 0.004, SLOT_W + 0.03, 8, T(0, PIV_Y, 0), "Trim", 'X')   # 축 핀
    arm.append(part(hub, 0.0015, 1))
    def bar(bm):
        # 아래가 굵고 위로 가늘어지는 팔
        pts = [(-0.011, 0.0), (0.011, 0.0), (0.008, 0.31), (-0.008, 0.31)]
        prism(bm, pts, -0.0075, 0.0075, T(0, PIV_Y, 0))
    arm.append(part(bar, 0.002, 2))
    def grip(bm):
        cyl(bm, 0.0145, 0.105, 16, T(0, PIV_Y + 0.322, 0), "Trim", 'X')
        cyl(bm, 0.009, 0.03, 12, T(0, PIV_Y + 0.322, 0), "Body", 'X')   # 손잡이 가운데 목
    arm.append(part(grip, 0.003, 2))
    def latch(bm):
        # 팔 앞에 붙은 잠금 막대 + 손잡이 밑 집게
        cyl(bm, 0.0028, 0.22, 8, T(0, PIV_Y + 0.17, 0.0115), "Trim", 'Y')
        bx(bm, -0.009, 0.009, PIV_Y + 0.27, PIV_Y + 0.296, 0.006, 0.019, "Trim")
        bx(bm, -0.006, 0.006, PIV_Y + 0.055, PIV_Y + 0.066, 0.006, 0.016, "Trim")
    arm.append(part(latch, 0.0012, 1))
    make_object("Arm", arm, pivot=(0.0, PIV_Y, 0.0), parent=root)
    return root


# ====================================================================
# 3. DoorFrame / 4. DoorLeaf
# ====================================================================
OW, OH = 1.10, 2.20      # 구멍
FT, FD = 0.09, 0.22      # 틀 두께, 깊이
SLOT_T = 0.034           # 문짝이 지나가는 홈 반폭(문짝은 앞뒤 ±0.032 안에 든다)


def build_door_frame():
    hw = OW / 2
    parts = []
    U = [(-hw - FT, 0.0), (-hw, 0.0), (-hw, OH), (hw, OH), (hw, 0.0), (hw + FT, 0.0), (hw + FT, OH + FT), (-hw - FT, OH + FT)]

    def frame(bm):
        prism(bm, U, -FD / 2, FD / 2)
    def frame_cut(bm):
        # 문짝이 오르내리는 홈(양옆 안쪽 면, 위 틀은 끝까지 뚫어 문짝이 들어갈 자리)
        for s in (-1, 1):
            bx(bm, s * hw - 0.014, s * hw + 0.014, -0.05, OH + 0.01, -SLOT_T, SLOT_T)
        bx(bm, -hw - 0.014, hw + 0.014, OH - 0.01, OH + FT + 0.05, -SLOT_T, SLOT_T)
        # 틀 앞면 가로 패널 라인
        for z in (FD / 2, -FD / 2):
            for s in (-1, 1):
                bx(bm, s * (hw + FT / 2) - 0.06, s * (hw + FT / 2) + 0.06, 1.10 - 0.002, 1.10 + 0.002, z - 0.003, z + 0.003)
    parts.append(part(frame, 0.005, 2, cut=frame_cut))

    L = 0.035   # 앞뒤 벽에 닿는 테(아키트레이브) 폭
    U2 = [(-hw - FT - L, 0.0), (-hw - FT + 0.012, 0.0), (-hw - FT + 0.012, OH + FT - 0.012), (hw + FT - 0.012, OH + FT - 0.012),
          (hw + FT - 0.012, 0.0), (hw + FT + L, 0.0), (hw + FT + L, OH + FT + L), (-hw - FT - L, OH + FT + L)]
    def lips(bm):
        prism(bm, U2, FD / 2 - 0.002, FD / 2 + 0.014)
        prism(bm, U2, -FD / 2 - 0.014, -FD / 2 + 0.002)
    parts.append(part(lips, 0.004, 2))

    def threshold(bm):
        bx(bm, -hw, hw, 0.0, 0.006, -FD / 2 + 0.004, FD / 2 - 0.004, "Trim")
    def threshold_cut(bm):
        bx(bm, -hw - 0.1, hw + 0.1, 0.003, 0.02, -SLOT_T, SLOT_T, "Trim")
        for z in (-0.075, -0.06, 0.06, 0.075):
            bx(bm, -hw + 0.03, hw - 0.03, 0.0045, 0.02, z - 0.002, z + 0.002, "Trim")
    parts.append(part(threshold, 0.0015, 1, cut=threshold_cut))

    def lip_screws(bm):
        zf = FD / 2 + 0.014
        for s in (-1, 1):
            x = s * (hw + FT + L / 2 - 0.02)
            for y in (0.25, 1.10, 1.95):
                screw(bm, x, y, zf, r=0.0055)
        for x in (-0.45, 0.45):
            screw(bm, x, OH + FT + L / 2 - 0.02, zf, r=0.0055)
    parts.append(part(lip_screws, 0.0008, 1))

    # 표지판 자리: 0.5 x 0.18 판, 앞면은 Screen 홈
    SIGN_Y = OH + FT + L + 0.025 + 0.09
    SZ = FD / 2 + 0.002
    def sign(bm):
        box_recess(bm, 0.50, 0.18, 0.024, (0.0, 0.0, 0.47, 0.15, 0.003, "Screen"), T(0, SIGN_Y, SZ + 0.012))
    parts.append(part(sign, 0.003, 2))
    def sign_screws(bm):
        for x in (-0.2425, 0.2425):
            screw(bm, x, SIGN_Y, SZ + 0.024, r=0.0035)
    parts.append(part(sign_screws, 0.0006, 1))

    root = make_object("DoorFrame", parts)
    make_empty("SignAnchor", (0.0, SIGN_Y, SZ + 0.024 - 0.003 + 0.002), I4, root)
    return root


def build_door_leaf():
    hw, T2 = OW / 2, 0.025
    WIN_Y, WW, WH = 1.66, 0.22, 0.34
    parts = []

    def leaf(bm):
        bx(bm, -hw, hw, 0.0, OH, -T2, T2)
    def leaf_cut(bm):
        bx(bm, -WW / 2, WW / 2, WIN_Y - WH / 2, WIN_Y + WH / 2, -0.1, 0.1)   # 창 구멍
        g = 0.002   # 패널 라인 반폭
        for z in (T2, -T2):
            m = 0.07
            bx(bm, -hw + m - g, hw - m + g, OH - m - g, OH - m + g, z - 0.003, z + 0.003)    # 위
            bx(bm, -hw + m - g, hw - m + g, 0.30 - g, 0.30 + g, z - 0.003, z + 0.003)        # 아래(걷어차임판 위)
            bx(bm, -hw + m - g, hw - m + g, 1.30 - g, 1.30 + g, z - 0.003, z + 0.003)        # 허리
            for s in (-1, 1):
                bx(bm, s * (hw - m) - g, s * (hw - m) + g, 0.30 - g, OH - m + g, z - 0.003, z + 0.003)
    parts.append(part(leaf, 0.004, 2, cut=leaf_cut))

    def window(bm):
        bx(bm, -WW / 2 - 0.006, WW / 2 + 0.006, WIN_Y - WH / 2 - 0.006, WIN_Y + WH / 2 + 0.006, -0.004, 0.004, "Glass")
        for z0, z1 in ((T2 - 0.001, T2 + 0.005), (-T2 - 0.005, -T2 + 0.001)):
            rect_ring(bm, WW + 0.05, WH + 0.05, WW, WH, z0, z1, T(0, WIN_Y, 0), "Trim")
    parts.append(part(window, 0.0015, 1))

    # 허리 손잡이 띠: 문짝이 틀 위로 올라가야 하므로 튀어나온 막대 대신 3mm 덧댄 띠에 손가락 홈
    def grip(bm):
        for s in (1, -1):
            z0, z1 = (T2 - 0.001, T2 + 0.004) if s > 0 else (-T2 - 0.004, -T2 + 0.001)
            bx(bm, -0.40, 0.40, 0.955, 1.045, z0, z1, "Trim")
    def grip_cut(bm):
        for s in (1, -1):
            bx(bm, -0.36, 0.36, 0.988, 1.012, *sorted((s * (T2 + 0.01), s * (T2 + 0.0005))), "Trim")
    parts.append(part(grip, 0.0015, 1, cut=grip_cut))
    def grip_screws(bm):
        for s in (1, -1):
            for x in (-0.385, 0.385):
                cyl(bm, 0.004, 0.002, 6, T(x, 1.00, s * (T2 + 0.005)), "Trim", 'Z', rot=30.0)
    parts.append(part(grip_screws, 0.0006, 1))

    def kick(bm):
        for s in (1, -1):
            z0, z1 = (T2 - 0.001, T2 + 0.003) if s > 0 else (-T2 - 0.003, -T2 + 0.001)
            bx(bm, -hw + 0.04, hw - 0.04, 0.035, 0.265, z0, z1, "Trim")
    parts.append(part(kick, 0.0015, 1))
    def kick_screws(bm):
        for s in (1, -1):
            for x in (-hw + 0.06, -0.18, 0.18, hw - 0.06):
                for y in (0.055, 0.245):
                    screw(bm, x, y, s * (T2 + 0.003), r=0.004) if s > 0 else \
                        cyl(bm, 0.004, 0.002, 6, T(x, y, -T2 - 0.004), "Trim", 'Z', rot=30.0)
    parts.append(part(kick_screws, 0.0006, 1))
    return make_object("DoorLeaf", parts)


# ====================================================================
# 5. Terminal14
# ====================================================================
def build_terminal14():
    tilt = -8.0
    R = RX(tilt)
    BH = 0.035                         # 받침 높이
    HW, HH, HD = 0.68, 0.41, 0.036     # 화면 몸통
    SW, SH, SD = 0.62, 0.349, 0.006
    head_c = Vector((0.0, BH + 0.085 + HH / 2, -0.055))
    MH = T(*head_c) @ R
    BTN = (0.0, BH, 0.085)
    parts = []

    def base(bm):
        bx(bm, -0.37, 0.37, 0.004, BH, -0.15, 0.15)
        bx(bm, -0.35, 0.35, 0.0, 0.008, -0.135, 0.135)          # 들어간 밑받침
    def base_cut(bm):
        cyl(bm, 0.0375, 0.04, 32, T(BTN[0], BH, BTN[2]), "Body", 'Y')   # 버튼 구멍
        for i in range(7):                                        # 앞 모서리 통풍 슬릿
            x = 0.20 + i * 0.016
            bx(bm, x - 0.003, x + 0.003, BH - 0.004, BH + 0.01, 0.04, 0.125)
        bx(bm, -0.33, -0.17, BH - 0.0015, BH + 0.01, 0.06, 0.12)  # 이름표 자리 얕은 홈
    parts.append(part(base, 0.005, 2, cut=base_cut))
    def ring(bm):
        tube(bm, 0.049, 0.0375, 0.007, 32, T(BTN[0], BH - 0.001, BTN[2]), "Trim")
    parts.append(part(ring, 0.0015, 1))
    # 목: 받침 뒤 -> 화면 뒤
    def neck(bm):
        bx(bm, -0.085, 0.085, BH - 0.002, BH + 0.20, -0.125, -0.085)
        bx(bm, -0.11, 0.11, BH - 0.002, BH + 0.012, -0.14, -0.07)
    parts.append(part(neck, 0.004, 2))
    def head(bm):
        box_recess(bm, HW, HH, HD, (0.0, 0.0, SW, SH, SD, "Screen"), MH)
    parts.append(part(head, 0.005, 2))
    def head_back(bm):
        bx(bm, -0.22, 0.22, -0.14, 0.14, -HD / 2 - 0.022, -HD / 2 + 0.01, M=MH)
    def head_back_cut(bm):
        for i in range(8):
            x = -0.14 + i * 0.04
            bx(bm, x - 0.005, x + 0.005, 0.03, 0.11, -HD / 2 - 0.05, -HD / 2 - 0.016, M=MH)
    parts.append(part(head_back, 0.006, 2, cut=head_back_cut))
    def head_led(bm):
        y = -HH / 2 + (HH - SH) / 4
        bx(bm, 0.26, 0.29, y - 0.002, y + 0.002, HD / 2 - 0.002, HD / 2 + 0.0015, "Emissive", MH)
    parts.append(part(head_led, 0.0008, 1))
    root = make_object("Terminal14", parts)

    anchor = head_c + R.to_3x3() @ Vector((0, 0, HD / 2 - SD + 0.002))
    make_empty("ScreenAnchor", tuple(anchor), R, root)

    def cap(bm):
        cyl(bm, 0.035, 0.02, 32, T(BTN[0], BTN[1] + 0.01, BTN[2]), "Emissive", 'Y')
    make_object("Button", [part(cap, 0.004, 3)], pivot=BTN, parent=root)
    return root


# ====================================================================
# 6. Figure
# ====================================================================
FIG_RINGS = [  # (높이, 가로 반지름, 앞뒤 반지름, 단면 지수). 어깨·몸통은 둥근 네모, 머리는 타원.
    (0.000, 0.160, 0.146, 2.0),
    (0.010, 0.167, 0.152, 2.0),
    (0.024, 0.161, 0.147, 2.0),
    (0.044, 0.128, 0.115, 2.0),
    (0.075, 0.104, 0.092, 2.0),
    (0.200, 0.099, 0.084, 2.2),
    (0.450, 0.114, 0.088, 2.4),
    (0.700, 0.132, 0.096, 2.6),
    (0.880, 0.144, 0.102, 2.7),
    (1.000, 0.152, 0.102, 2.8),
    (1.120, 0.168, 0.106, 2.9),
    (1.235, 0.194, 0.112, 3.0),
    (1.315, 0.214, 0.116, 3.0),
    (1.365, 0.214, 0.114, 3.0),
    (1.398, 0.202, 0.108, 2.8),
    (1.418, 0.176, 0.099, 2.5),
    (1.432, 0.136, 0.088, 2.2),
    (1.444, 0.090, 0.074, 2.0),
    (1.458, 0.064, 0.064, 2.0),
    (1.474, 0.060, 0.066, 2.0),
    (1.497, 0.073, 0.082, 2.0),
    (1.533, 0.085, 0.095, 2.0),
    (1.570, 0.087, 0.097, 2.0),
    (1.604, 0.079, 0.088, 2.0),
    (1.629, 0.059, 0.065, 2.0),
    (1.644, 0.031, 0.035, 2.0),
    (1.650, 0.0, 0.0),
]


def build_figure():
    return make_object("Figure", [part(lambda bm: lathe(bm, FIG_RINGS, 28), 0.0)])


# ====================================================================
# 7. Rack
# ====================================================================
RACK_STACK = [  # (U, 종류) 위에서 아래로. 남는 칸은 맨 아래 빈 칸(gap)으로 채운다.
    (1, "blank"), (1, "switch"), (1, "switch"), (1, "patch"), (2, "gap"),
    (2, "server"), (2, "server"), (1, "server1"), (1, "server1"), (2, "gap"),
    (4, "storage"), (1, "blank"), (2, "server"), (2, "server"), (2, "gap"),
    (2, "storage2"), (1, "server1"), (1, "blank"), (3, "gap"), (3, "ups"), (1, "blank"),
]


def build_rack():
    W, H, D = 0.60, 2.00, 0.90
    hw, hd = W / 2, D / 2
    CAP = 0.065
    SIDE = 0.022
    FZ = hd - 0.035                 # 장비 앞면 높이
    parts = []

    def shell(bm):
        bx(bm, -hw, hw, H - CAP, H, -hd, hd)                    # 위 뚜껑
        bx(bm, -hw, hw, 0.012, CAP, -hd, hd)                    # 아래 받침
        bx(bm, -hw + 0.02, hw - 0.02, 0.0, 0.014, -hd + 0.02, hd - 0.02)   # 들어간 걸레받이
    def shell_cut(bm):
        for i in range(4):                                     # 받침 앞 통풍
            x = -0.18 + i * 0.12
            bx(bm, x - 0.025, x + 0.025, 0.027, 0.047, hd - 0.01, hd + 0.02)
        for z in (hd - 0.003, -hd + 0.003):                    # 뚜껑 앞뒤 패널 라인
            bx(bm, -hw + 0.03, hw - 0.03, H - CAP / 2 - 0.0015, H - CAP / 2 + 0.0015, z - 0.004, z + 0.004)
    parts.append(part(shell, 0.005, 2, cut=shell_cut))

    def sides(bm):
        for s in (-1, 1):
            bx(bm, *sorted((s * hw, s * (hw - SIDE))), CAP - 0.002, H - CAP + 0.002, -hd, hd)
    def sides_cut(bm):
        for s in (-1, 1):
            for y0 in (1.45, 0.38):
                for i in range(4):
                    y = y0 + i * 0.05
                    bx(bm, *sorted((s * (hw - 0.007), s * (hw + 0.01))), y, y + 0.016, -0.22, 0.22)
            bx(bm, *sorted((s * (hw - 0.003), s * (hw + 0.01))), CAP - 0.01, H - CAP + 0.01, -0.0015, 0.0015)
    parts.append(part(sides, 0.005, 2, cut=sides_cut))

    # 안쪽: 뒤판(빈 칸에서 보이는 어두운 바닥) + 앞 기둥 레일
    RX0 = hw - SIDE
    def inner(bm):
        bx(bm, -RX0, RX0, CAP, H - CAP, -hd + 0.01, -hd + 0.03)
        for s in (-1, 1):
            bx(bm, *sorted((s * (RX0 - 0.0), s * (RX0 - 0.03))), CAP, H - CAP, FZ - 0.05, FZ - 0.013, "Trim")
    parts.append(part(inner, 0.0, 1))

    PW = 2 * RX0 - 0.006           # 장비 앞판 폭
    stack = list(RACK_STACK)
    used = sum(n for n, _ in stack)
    room = int((H - 2 * CAP - 0.008) / U1)
    assert used <= room, (used, room)
    if room > used:
        stack.append((room - used, "blank"))   # 맨 아래 남는 칸은 막음판 하나
    led_pos, plates, bodies = [], [], []
    y = H - CAP - 0.004
    for n, kind in stack:
        y1, y0 = y, y - n * U1
        y = y0
        if kind == "gap":
            continue
        yc = (y0 + y1) / 2
        plates.append((y0, y1, n, kind, yc))
        if kind not in ("blank", "patch") and len(led_pos) < 8:
            led_pos.append((-PW / 2 + 0.03, yc + (0.012 if n > 1 else 0.0), FZ))

    def bodies_build(bm):
        for y0, y1, n, kind, yc in plates:
            bx(bm, -0.215, 0.215, y0 + 0.004, y1 - 0.004, -hd + 0.05, FZ - 0.011)
    parts.append(part(bodies_build, 0.0, 1))

    def plates_build(bm):
        for y0, y1, n, kind, yc in plates:
            bx(bm, -PW / 2, PW / 2, y0 + 0.0012, y1 - 0.0012, FZ - 0.012, FZ)
    def plates_cut(bm):
        zz = (FZ - 0.004, FZ + 0.01)
        for y0, y1, n, kind, yc in plates:
            if kind in ("server", "server1", "ups"):
                rows = 1 if n == 1 else 2
                for r in range(rows):
                    ry = yc + (r - (rows - 1) / 2) * (0.026 if n == 2 else 0.05)
                    for i in range(3):
                        x = 0.09 + i * 0.045
                        bx(bm, x, x + 0.034, ry - 0.005, ry + 0.005, *zz)
            elif kind == "switch":
                for i in range(8):                     # 포트 줄
                    x = -0.09 + i * 0.026
                    bx(bm, x, x + 0.017, yc - 0.0065, yc + 0.0065, FZ - 0.008, FZ + 0.01)
            elif kind == "patch":
                for i in range(8):
                    x = -0.17 + i * 0.048
                    bx(bm, x, x + 0.012, yc - 0.005, yc + 0.005, FZ - 0.006, FZ + 0.01)
            elif kind in ("storage", "storage2"):
                rows = 2 if n >= 4 else 1
                bh = (y1 - y0 - 0.02) / rows
                for r in range(rows):
                    by = y0 + 0.01 + r * bh
                    for i in range(6):
                        x = -0.17 + i * 0.066
                        bx(bm, x, x + 0.058, by + 0.004, by + bh - 0.004, FZ - 0.005, FZ + 0.01)
    parts.append(part(plates_build, 0.0015, 1, cut=plates_cut))
    root = make_object("Rack", parts)

    # 표시등 8개: 위쪽 장비부터 왼쪽 위 구석
    for i, (x, yc, z) in enumerate(led_pos):
        make_object(f"Led_{i + 1:02d}", [part(lambda bm, x=x, yc=yc, z=z: cyl(bm, 0.0035, 0.004, 8, T(x, yc, z + 0.001), "Emissive", 'Z', rot=22.5),
                                             0.0, 1)], pivot=(x, yc, z), parent=root)
    return root


# ====================================================================
# 8. DoorLamp
# ====================================================================
def build_door_lamp():
    PT = 0.014
    LY = 0.013
    parts = []

    def plate(bm):
        box_recess(bm, 0.06, 0.10, PT, (0.0, -0.036, 0.036, 0.012, 0.0015, "Body"), T(0, 0, PT / 2))
    parts.append(part(plate, 0.003, 2))
    def deco(bm):
        tube(bm, 0.0205, 0.0158, 0.004, 24, T(0, LY, PT - 0.001) @ RX(90), "Trim")    # 렌즈 테
        bx(bm, -0.024, 0.024, LY + 0.020, LY + 0.0235, PT - 0.001, PT + 0.022, "Trim")  # 차양
        for x in (-0.021, 0.021):
            screw(bm, x, -0.036, PT, r=0.003)
    parts.append(part(deco, 0.0008, 1))
    root = make_object("DoorLamp", parts)

    def lens(bm):
        cyl(bm, 0.0158, 0.010, 32, T(0, LY, PT + 0.005), "Emissive", 'Z')
    make_object("Lens", [part(lens, 0.0045, 3)], pivot=(0.0, LY, PT), parent=root)
    return root


# ====================================================================
# 9. ScreenFrame
# ====================================================================
def build_screen_frame():
    OW_, OH_, D = 1.56, 0.96, 0.05
    SW, SH, SD = 1.44, 0.81, 0.014
    parts = []

    def frame(bm):
        box_recess(bm, OW_, OH_, D - 0.012, (0.0, 0.0, SW, SH, SD, "Screen"), T(0, 0, 0.012 + (D - 0.012) / 2))
        bx(bm, -0.70, 0.70, -0.40, 0.40, 0.0, 0.013)          # 벽과 사이 그림자 틈을 만드는 뒷받침
    def frame_cut(bm):
        for i in range(10):                                   # 아래 테 아랫면 통풍
            x = -0.36 + i * 0.08
            bx(bm, x - 0.025, x + 0.025, -OH_ / 2 - 0.01, -OH_ / 2 + 0.004, 0.022, 0.040)
    parts.append(part(frame, 0.005, 2, cut=frame_cut))
    LB = (0.0, OH_ / 2 + 0.036, 0.118)       # 막대 가운데: 위 테보다 조금 높고 앞으로 나와 있다
    def brackets(bm):
        for x in (-0.56, 0.56):
            # 위 테 윗면에 붙은 발 + 앞으로 뻗어 막대를 잡는 팔
            bx(bm, x - 0.016, x + 0.016, OH_ / 2 - 0.002, OH_ / 2 + 0.006, 0.014, 0.046, "Trim")
            arm = [(0.020, OH_ / 2 + 0.004), (0.046, OH_ / 2 + 0.004), (LB[2] + 0.004, LB[1] - 0.002), (LB[2] - 0.010, LB[1] + 0.010)]
            # 옆에서 본 팔 모양(z, y)을 x 방향 두께로 뽑는다
            with Piece(bm, I4) as p:
                lo = [bm.verts.new((x - 0.006, yy, zz)) for zz, yy in arm]
                hi = [bm.verts.new((x + 0.006, yy, zz)) for zz, yy in arm]
                bm.faces.new(lo)
                bm.faces.new(list(reversed(hi)))
                for i in range(4):
                    j = (i + 1) % 4
                    bm.faces.new((lo[i], hi[i], hi[j], lo[j]))
                set_slot(p.faces(), "Trim")
            for z in (0.022, 0.038):
                screw(bm, x, OH_ / 2 + 0.006, z, r=0.003, axis='Y')
    parts.append(part(brackets, 0.0015, 1))
    root = make_object("ScreenFrame", parts)
    make_empty("ScreenAnchor", (0.0, 0.0, D - SD + 0.002), I4, root)

    def bar(bm):
        bx(bm, -0.66, 0.66, -0.012, 0.012, -0.016, 0.016, "Trim", T(*LB) @ RX(28))
    def diffuser(bm):
        bx(bm, -0.645, 0.645, -0.0145, -0.010, -0.010, 0.010, "Emissive", T(*LB) @ RX(28))
    make_object("LightBar", [part(bar, 0.003, 2), part(diffuser, 0.001, 1)], pivot=LB, parent=root)
    return root


# ====================================================================
MODELS = [
    ("Kiosk", build_kiosk),
    ("Lever", build_lever),
    ("DoorFrame", build_door_frame),
    ("DoorLeaf", build_door_leaf),
    ("Terminal14", build_terminal14),
    ("Figure", build_figure),
    ("Rack", build_rack),
    ("DoorLamp", build_door_lamp),
    ("ScreenFrame", build_screen_frame),
]


def wipe():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob)
    for me in list(bpy.data.meshes):
        bpy.data.meshes.remove(me)
    for m in list(bpy.data.materials):
        bpy.data.materials.remove(m)
    for c in list(bpy.data.cameras):
        bpy.data.cameras.remove(c)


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
    """FBX 를 다시 내보내도 같은 바이트가 나오게: 만든 시각 고정, UUID 를 이름 해시(md5)로."""
    import io_scene_fbx.export_fbx_bin as efb
    import io_scene_fbx.fbx_utils as fu
    if not getattr(efb, "_pp_patched", False):
        orig = efb.fbx_header_elements
        fixed = datetime.datetime(2026, 12, 19, 0, 0, 0)
        efb.fbx_header_elements = lambda root, scene_data, time=None: orig(root, scene_data, fixed)
        fu.hash = lambda key: int.from_bytes(hashlib.md5(repr(key).encode()).digest()[:8], "little")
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


# ---------------- 확인용 그림 ----------------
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
    sh.show_backface_culling = True     # 뒤집힌 면이 있으면 구멍으로 보인다
    if sc.world is None:
        sc.world = bpy.data.worlds.new("_World")
    sc.world.color = (0.075, 0.078, 0.085)
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x = 800
    sc.render.resolution_y = 800
    sc.render.film_transparent = False
    sc.render.image_settings.file_format = 'PNG'
    sc.render.use_stamp = False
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


def render(root, cam, path):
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
    d = (C.to_3x3() @ Vector((0.62, 0.38, 1.0))).normalized()   # 앞-오른쪽-위 3/4
    fov = 2 * math.atan(18.0 / cam.data.lens)
    cam.location = ctr + d * (rad / math.sin(fov / 2)) * 0.98
    cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
    cam.data.clip_start = 0.01
    SC.render.filepath = path
    bpy.ops.render.render(write_still=True)


# ---------------- 다시 불러와 확인 ----------------
def U(v):
    """FBX 파일 안 좌표(Y 위, 오른손) -> Unity 좌표. Unity 는 x 부호만 뒤집는다."""
    return tuple(round(c, 4) + 0.0 for c in (-v[0], v[1], v[2]))


def fmt(t):
    return "(" + ", ".join(f"{c:+.3f}" for c in t) + ")"


def import_raw(path):
    """축 변환 없이 불러온다: Blender 좌표 = FBX 파일 안 좌표 그대로."""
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


def hatch_front(path):
    import_raw(path)
    zs = [(o.matrix_world @ v.co).z for o in bpy.data.objects if o.type == 'MESH' for v in o.data.vertices]
    return min(zs), max(zs)


def lever_clearance():
    """Arm 을 ±35도 돌려 받침 윗면(0.054) 아래로 내려간 꼭짓점이 홈 안에 있는지 본다. 축 핀(반지름 4mm)은 뺀다."""
    import_raw(os.path.join(FBX_DIR, "Lever.fbx"))
    arm = bpy.data.objects["Arm"]
    piv = arm.matrix_world.translation.copy()
    worst = 0
    for deg in (-35.0, 35.0):
        R = Matrix.Rotation(math.radians(deg), 3, 'X')
        for v in arm.data.vertices:
            lv = arm.matrix_world.to_3x3() @ v.co
            if math.hypot(lv.y, lv.z) < 0.0046:
                continue
            w = piv + R @ lv
            if w.y < 0.054 and (abs(w.x) > 0.017 or abs(w.z) > 0.052):
                worst += 1
    return worst


INFO = {
    "Kiosk": ("바닥에 서는 자동 심사 단말. 받침 0.42x0.36, 기둥, 뒤로 15도 젖힌 머리에 16:9 화면 홈(0.50x0.281, 깊이 8mm), 아래 테 상태 띠, 위 테 카메라.",
              "바닥 면 가운데", "화면 면은 Screen 슬롯. ScreenAnchor 로컬 +Z = 화면 바깥 법선(위로 15도 들림)."),
    "Lever": ("창구 위 전환 레버. 받침 0.22x0.16x0.05, 앞뒤로 긴 홈(0.034x0.104), Trim 덮개판에 0/±35도 눈금, 양옆 축 마개.",
              "받침 바닥 면 가운데", "자식 Arm 원점 = 회전축 (0, 0.028, 0), 로컬 X 축으로 돈다. 0도(세움)로 내보냄. ±35도에서도 홈 안."),
    "DoorFrame": ("벽에 끼우는 문틀. 구멍 1.10x2.20, 틀 두께 0.09, 깊이 0.22, 앞뒤 벽 테, 양옆 안쪽에 문짝 홈, 위 틀은 문짝이 올라갈 틈, Trim 문턱, 위에 표지판 판(0.50x0.18, 앞면 Screen).",
                  "구멍 바닥 가운데(깊이 방향 가운데)", "DoorLeaf 를 같은 위치·회전에 두면 홈 안에 맞는다. SignAnchor 로컬 +Z = 바깥."),
    "DoorLeaf": ("위로 열리는 문짝 1.10x2.20x0.05. 위쪽 창(0.22x0.34, Glass)과 Trim 창틀, 허리 가로 손잡이 띠(앞뒤, 3mm 덧댄 Trim 띠에 손가락 홈), 아래 걷어차임판(앞뒤), 앞뒤 패널 라인.",
                 "문짝 바닥 면 가운데(두께 가운데)", "두께 방향으로 ±0.032 안에 들어 있어(띠·창틀·걷어차임판 포함) 위로 올리면 DoorFrame 위 틀의 틈(±0.034)으로 들어간다."),
    "Terminal14": ("선반 위 작은 단말. 낮은 받침, 뒤 목, 뒤로 8도 젖힌 화면 몸통(화면 홈 0.62x0.349), 받침 위 Trim 링과 버튼 구멍.",
                   "받침 바닥 면 가운데", "자식 Button 원점 = 버튼 바닥 가운데(받침 윗면 높이), 갓 Emissive. 받침에 깊이 20mm 구멍이 있어 8mm 내려가도 안 뚫린다. 링은 본체(Trim)."),
    "Figure": ("사람을 추상화한 형상, 키 1.65. 둥근 머리, 목 없이 이어지는 어깨, 엉덩이·허리 굴곡, 아래로 좁아졌다 바닥에서 퍼지는 받침. 단면은 타원(어깨 0.39 x 0.24).",
               "바닥 면 가운데", "정면(+Z)과 뒤가 같은 모양."),
    "Rack": ("서버 랙 0.60x2.00x0.90. 위 뚜껑·아래 받침, 옆판 통풍 슬릿 2묶음, 장비 칸 1U~4U(서버 슬릿, 스위치 포트, 디스크 칸), 빈 칸은 어두운 뒤판이 보인다.",
             "바닥 면 가운데", "자식 Led_01~Led_08(지름 7mm, Emissive), 원점 = 장비 앞판 면 위 LED 가운데."),
    "DoorLamp": ("문 옆 표시등. 바탕판 0.06x0.10, 렌즈 테·차양(Trim), 나사 2개.",
                 "벽에 닿는 면 가운데", "자식 Lens 원점 = 바탕판 앞면 위 렌즈 가운데, 렌즈 Emissive."),
    "ScreenFrame": ("벽에 거는 화면 액자. 바깥 1.56x0.96x0.05, 화면 홈 1.44x0.81(깊이 14mm), 벽과 사이 그림자 틈, 위 테 브래킷 두 개에 매단 간접 조명 막대.",
                    "벽에 닿는 면 가운데", "자식 LightBar(원점 = 막대 가운데) = Trim 몸통 + 아래(화면 쪽)를 보는 Emissive 띠. ScreenAnchor 로컬 +Z = 바깥."),
}


def write_readme(results, hatch_z, lever_bad):
    L = []
    L.append("# 플레이 소품 9종 (Blender 스크립트로 생성)\n")
    L.append("다시 만들기: `/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_play_props.py`  ")
    L.append("결과: `fbx/<이름>.fbx`, `renders/<이름>.png`, 이 README. 아래 표는 매번 FBX 를 다시 불러와 잰 값으로 새로 쓴다.\n")
    L.append("## 공통\n")
    L.append("- 단위 m, 실제 크기. Unity 에서 +Y 위, 로컬 +Z 정면. 메쉬 오브젝트는 회전 0, 스케일 1 (빈 오브젝트만 방향을 가진다).")
    L.append("- 내보내기 설정은 `art-source/vent-hatch/make_vent_hatch.py` 와 같다: `axis_forward='-Z'`, `axis_up='Y'`, `bake_space_transform=True`, `apply_unit_scale=True`, `apply_scale_options='FBX_SCALE_ALL'`, `mesh_smooth_type='FACE'`. 빈 오브젝트를 넣으려고 `object_types` 에 `EMPTY` 만 더했다.")
    L.append("- 재질 슬롯 이름은 Body / Trim / Screen / Emissive / Glass 만 쓴다. 텍스처 없음, UV 는 Smart UV(각도 66도).")
    L.append("- 50도보다 꺾인 모서리는 베벨(큰 면 4~5mm 2단, 작은 부품 1~3mm), 가중 노멀(면적) 적용. Unity 임포트에서 Normals = Import 로 둔다.")
    L.append("- 표의 값은 FBX 를 축 변환 없이 불러온 파일 안 좌표에서 x 부호만 뒤집은 것, 곧 Unity 가 보는 좌표다. 크기는 가로(x) x 높이(y) x 깊이(z).")
    L.append("- 다시 돌려도 같은 FBX 바이트가 나오도록 FBX 머리의 만든 시각과 UUID 해시를 고정했다(`patch_fbx_determinism`).\n")
    L.append("## 모델별\n")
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
        if name == "Lever":
            L.append(f"\nArm 을 ±35도 돌렸을 때 받침 윗면 아래로 홈 밖에 나간 꼭짓점: {lever_bad}개.")
        L.append("")
    L.append("## 축 근거\n")
    L.append(f"선례 `VentHatch.fbx`(Unity 에서 정면 +Z 로 맞게 들어옴)를 같은 방법(축 변환 없이)으로 불러오면 깊이(z) 범위가 "
             f"{hatch_z[0]:+.3f}..{hatch_z[1]:+.3f} 로, 벽 앞으로 나온 테두리·덮개가 +z 쪽, 덕트가 -z 쪽이다. "
             "위 표의 소품들도 같은 설정으로 내보냈고 정면 부품(화면, 렌즈, 손잡이)이 +z 쪽, 빈 오브젝트의 로컬 +Z 가 바깥을 향한다.\n")
    with open(README, "w") as f:
        f.write("\n".join(L))


def main():
    global SC
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = None
    if "--only" in argv:
        only = set(argv[argv.index("--only") + 1].split(","))
    os.makedirs(FBX_DIR, exist_ok=True)
    os.makedirs(RENDER_DIR, exist_ok=True)
    SC = bpy.context.scene
    SC.unit_settings.system = 'METRIC'
    SC.unit_settings.scale_length = 1.0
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
        print(f"[props] {name}: {n} tris, objects {[o.name for o in family(root)]}")
        cam = setup_render()
        render(root, cam, os.path.join(RENDER_DIR, f"{name}.png"))
    print(f"[props] broken parts: {len(BROKEN)}")
    if only:
        return
    results = [verify_one(name) for name, _ in MODELS]
    hatch = hatch_front(VENT_HATCH) if os.path.exists(VENT_HATCH) else (0.0, 0.0)
    bad = lever_clearance()
    write_readme(results, hatch, bad)
    print(f"[verify] lever clearance violations: {bad}, hatch z {hatch}")
    for r in results:
        print(f"[verify] {r['name']}: roots {r['roots']} tris {r['tris']} lo {r['lo']} hi {r['hi']}")
        for row in r["rows"]:
            print("   ", row)


main()
