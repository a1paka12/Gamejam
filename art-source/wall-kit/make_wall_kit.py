# "인간 실격" 복도 벽 키트 19종을 만들어 fbx/<이름>.fbx, renders/<이름>.png 로 저장하고
# 임시 복도(4 x 3.3 x 12 m)에 붙인 그림 renders/_corridor.png, _corridor_bare.png,
# 문 가까이 본 그림 renders/_door.png, _door_bare.png 를 뜬다. 끝에 FBX 를 다시 불러와
# 이름·원점·크기·슬롯·삼각형 수를 verify.md 로 적는다.
#
#   /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_wall_kit.py
#   ... -- --no-corridor        부품 fbx·그림·확인만
#   ... -- --only WallPanel,Baseboard   일부 부품만(복도·확인 생략)
#   ... -- --samples 64         복도 그림 표본 수
#
# 좌표 약속 (Blender 안): X = 가로, Z = 위, -Y = 벽(닿는 면)에서 나오는 쪽.
# 도형은 P(x, u, f) = (가로, 위, 벽에서 나온 거리) 로 짓는다.
# 내보내기는 art-source/vent-hatch/make_vent_hatch.py 와 같다(-Z 앞, Y 위, Apply Transform).
# 그래서 Unity 에서는 +Z 가 벽에서 나오는 쪽, +Y 가 위가 된다.

import bpy
import bmesh
import math
import os
import sys
import time
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
FBX_DIR = os.path.join(HERE, "fbx")
REN_DIR = os.path.join(HERE, "renders")
R = math.radians
SMOOTH_DEG = 50.0

SLOTS = ("Body", "Trim", "Dark", "Emissive", "Cable", "Glass")
# 확인용 그림에만 쓰는 값. Unity 에서는 재질을 새로 입힌다.
MAT_DEF = {
    "Body":     dict(view=(0.23, 0.25, 0.27), base=(0.050, 0.055, 0.062), metal=0.45, rough=0.42),
    "Trim":     dict(view=(0.46, 0.48, 0.51), base=(0.30, 0.31, 0.33), metal=0.55, rough=0.38),
    "Dark":     dict(view=(0.04, 0.045, 0.05), base=(0.008, 0.009, 0.010), metal=0.0, rough=0.8),
    "Emissive": dict(view=(0.80, 0.92, 1.00), base=(0.8, 0.9, 1.0), metal=0.0, rough=0.4,
                     emit=(0.70, 0.86, 1.00), strength=7.0),
    "Cable":    dict(view=(0.07, 0.07, 0.08), base=(0.012, 0.012, 0.014), metal=0.0, rough=0.6),
    "Glass":    dict(view=(0.12, 0.17, 0.20), base=(0.010, 0.016, 0.020), metal=0.0, rough=0.06),
}
MATS = {}


def P(x, u, f):
    return Vector((x, -f, u))


def log(*a):
    print("[kit]", *a, flush=True)


# ====================================================================
# 도형 조각. 모두 닫힌 덩어리로 짓고, Part.add 가 노멀을 바깥으로 맞춘다.
# ====================================================================
def ring_pts(hw, hh, o, corner=0.0, rseg=0):
    """반폭 hw, 반높이 hh 사각형을 o 만큼 안으로 줄인 고리(앞에서 봐서 반시계)."""
    a, c = hw - o, hh - o
    if corner <= 0:
        return [(-a, -c), (a, -c), (a, c), (-a, c)]
    if rseg <= 1:
        k = min(corner, a * 0.45, c * 0.45)
        return [(-a + k, -c), (a - k, -c), (a, -c + k), (a, c - k),
                (a - k, c), (-a + k, c), (-a, c - k), (-a, -c + k)]
    r = min(max(corner - o, 0.004), a * 0.95, c * 0.95)
    pts = []
    for cx, cy, start in ((a - r, -c + r, -90), (a - r, c - r, 0), (-a + r, c - r, 90), (-a + r, -c + r, 180)):
        for i in range(rseg + 1):
            t = R(start + 90.0 * i / rseg)
            pts.append((cx + r * math.cos(t), cy + r * math.sin(t)))
    return pts


def plate(bm, mi, cx, cu, hw, hh, prof, mats, cap, corner=0.0, rseg=0):
    """prof = [(안으로 들어간 거리, 벽에서 나온 거리), ...] 를 바깥->안 순서로. 마지막 고리를 cap 재질로 막는다."""
    if isinstance(mats, str):
        mats = [mats] * (len(prof) - 1)
    rings = [[bm.verts.new(P(cx + x, cu + u, f)) for x, u in ring_pts(hw, hh, o, corner, rseg)] for o, f in prof]
    n = len(rings[0])
    for i in range(len(rings) - 1):
        A, B = rings[i], rings[i + 1]
        for k in range(n):
            fc = bm.faces.new((A[k], A[(k + 1) % n], B[(k + 1) % n], B[k]))
            fc.material_index = mi(mats[i])
    bm.faces.new(rings[-1]).material_index = mi(cap)
    bm.faces.new(list(reversed(rings[0]))).material_index = mi(mats[0])


def box(bm, mi, x0, x1, u0, u1, f0, f1, mat, ch=0.003, corner=0.0, rseg=0):
    """앞쪽 모서리만 ch 로 깎은 상자."""
    ch = min(ch, (f1 - f0) * 0.45)
    prof = [(0.0, f0), (0.0, f1 - ch), (ch, f1)] if ch > 0 else [(0.0, f0), (0.0, f1)]
    plate(bm, mi, (x0 + x1) / 2, (u0 + u1) / 2, (x1 - x0) / 2, (u1 - u0) / 2, prof, mat, mat, corner, rseg)


def cyl(bm, mi, mat, x, u, f, axis, r, length, segs, rot=0.0, caps=True):
    """axis: 'X' 가로, 'U' 위, 'F' 벽에서 나오는 쪽."""
    if axis == 'X':
        rm = Matrix.Rotation(R(90), 4, 'Y')
    elif axis == 'F':
        rm = Matrix.Rotation(R(90), 4, 'X')
    else:
        rm = Matrix.Identity(4)
    m = Matrix.Translation(P(x, u, f)) @ rm @ Matrix.Rotation(rot, 4, 'Z')
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                                radius1=r, radius2=r, depth=length, matrix=m)
    faces = set()
    for v in res['verts']:
        faces.update(v.link_faces)
    for fc in faces:
        fc.material_index = mi(mat)
    if not caps:
        bmesh.ops.delete(bm, geom=[fc for fc in faces if len(fc.verts) == segs], context='FACES_ONLY')


def bolt(bm, mi, x, u, f, r=0.008, h=0.005, mat="Trim"):
    cyl(bm, mi, mat, x, u, f + h / 2, 'F', r, h, 6, rot=R(30))


def extrude_x(bm, mi, prof, x0, x1, mats, cap=None):
    """(위, 벽에서 나온 거리) 다각형 단면을 x0..x1 로 뽑는다."""
    n = len(prof)
    if isinstance(mats, str):
        mats = [mats] * n
    A = [bm.verts.new(P(x0, u, f)) for u, f in prof]
    B = [bm.verts.new(P(x1, u, f)) for u, f in prof]
    for k in range(n):
        bm.faces.new((A[k], A[(k + 1) % n], B[(k + 1) % n], B[k])).material_index = mi(mats[k])
    bm.faces.new(A).material_index = mi(cap or mats[0])
    bm.faces.new(list(reversed(B))).material_index = mi(cap or mats[0])


def extrude_u(bm, mi, prof, u0, u1, mats, cap=None):
    """(가로, 벽에서 나온 거리) 다각형 단면을 위로 u0..u1 뽑는다."""
    n = len(prof)
    if isinstance(mats, str):
        mats = [mats] * n
    A = [bm.verts.new(P(x, u0, f)) for x, f in prof]
    B = [bm.verts.new(P(x, u1, f)) for x, f in prof]
    for k in range(n):
        bm.faces.new((A[k], A[(k + 1) % n], B[(k + 1) % n], B[k])).material_index = mi(mats[k])
    bm.faces.new(A).material_index = mi(cap or mats[0])
    bm.faces.new(list(reversed(B))).material_index = mi(cap or mats[0])


def slat(bm, mi, x0, x1, u, f, chord, thick, tilt_deg, mat):
    """가로로 긴 기울어진 살. 위쪽 끝이 벽에서 더 나온다."""
    a = R(tilt_deg)
    c, t = chord / 2, thick / 2
    pts = []
    for s, n in ((-c, -t), (c, -t), (c, t), (-c, t)):
        pts.append((u + s * math.cos(a) - n * math.sin(a), f + s * math.sin(a) + n * math.cos(a)))
    extrude_x(bm, mi, pts, x0, x1, mat)


# ====================================================================
# 부품 하나를 모으는 그릇
# ====================================================================
class Part:
    def __init__(self, name, contact):
        """contact: 'wall'(벽쪽을 보는 면 지움), 'floor'(바닥 높이 0 에서 아래를 보는 면 지움),
        'ceiling'(위를 보는 면 지움), 'ground'(아래를 보는 면 지움)."""
        self.name = name
        self.contact = set(contact.split('+')) if contact else set()
        self.bm = bmesh.new()
        self.mats = []

    def mi(self, m):
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def add(self, fn, *a, **k):
        tmp = bmesh.new()
        fn(tmp, self.mi, *a, **k)
        bmesh.ops.remove_doubles(tmp, verts=tmp.verts, dist=1e-6)
        bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)
        vmap = {v: self.bm.verts.new(v.co) for v in tmp.verts}
        for fc in tmp.faces:
            nf = self.bm.faces.new([vmap[v] for v in fc.verts])
            nf.material_index = fc.material_index
        tmp.free()

    def finish(self, parent=None):
        bm = self.bm
        bm.normal_update()
        kill = []
        for fc in bm.faces:
            n = fc.normal
            if 'wall' in self.contact and n.y > 0.99:
                kill.append(fc)
            elif 'ceiling' in self.contact and n.z > 0.99:
                kill.append(fc)
            elif 'ground' in self.contact and n.z < -0.99:
                kill.append(fc)
            elif 'floor' in self.contact and n.z < -0.99 and all(abs(v.co.z) < 1e-5 for v in fc.verts):
                kill.append(fc)
        bmesh.ops.delete(bm, geom=kill, context='FACES')
        bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
        # 쓴 슬롯만 SLOTS 순서로
        used = sorted({fc.material_index for fc in bm.faces}, key=lambda i: SLOTS.index(self.mats[i]))
        remap = {old: new for new, old in enumerate(used)}
        lim = R(SMOOTH_DEG)
        for fc in bm.faces:
            fc.material_index = remap[fc.material_index]
            fc.smooth = True
        for e in bm.edges:
            e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(math.pi) < lim
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me)
        bm.free()
        for old in used:
            me.materials.append(MATS[self.mats[old]])
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        wn = ob.modifiers.new("WN", 'WEIGHTED_NORMAL')
        wn.mode = 'FACE_AREA'
        wn.weight = 50
        wn.keep_sharp = True
        dg = bpy.context.evaluated_depsgraph_get()
        me2 = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
        ob.modifiers.clear()
        ob.data = me2
        bpy.data.meshes.remove(me)
        me2.name = self.name
        # 기본 언랩
        bpy.ops.object.select_all(action='DESELECT')
        ob.select_set(True)
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(angle_limit=R(66), island_margin=0.01)
        bpy.ops.object.mode_set(mode='OBJECT')
        if parent is not None:
            ob.parent = parent
        return ob


def make_empty(name, x, u, f, parent):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'ARROWS'
    e.empty_display_size = 0.05
    bpy.context.scene.collection.objects.link(e)
    e.location = P(x, u, f)
    e.parent = parent
    return e


# ====================================================================
# 부품들. 치수는 미터.
# ====================================================================
EDGE = [(0.0, 0.0), (0.0, 0.016), (0.007, 0.016), (0.010, 0.027), (0.013, 0.030)]   # 벽판 둘레 단
EDGE_M = ["Dark", "Dark", "Body", "Body"]


def build_WallPanel():
    p = Part("WallPanel", "wall+floor")
    # 아래 판(0~1.0)과 위 판(1.0~2.4). 두 판의 둘레 단이 만나 가로 이음선이 된다.
    p.add(plate, 0.0, 0.5, 0.6, 0.5, EDGE, EDGE_M, "Body")
    up = EDGE + [(0.085, 0.030), (0.089, 0.024)]
    p.add(plate, 0.0, 1.7, 0.6, 0.7, up, EDGE_M + ["Body", "Body"], "Body")
    for x in (-0.545, 0.545):
        for u in (0.055, 0.945, 1.055, 2.345):
            p.add(bolt, x, u, 0.030)
    return [p.finish()]


def build_WallPanelUpper():
    p = Part("WallPanelUpper", "wall+floor")
    prof = EDGE + [(0.075, 0.030), (0.079, 0.026), (0.079, 0.008)]
    p.add(plate, 0.0, 0.3, 0.6, 0.3, prof, EDGE_M + ["Body", "Body", "Dark"], "Dark")
    xi = 0.6 - 0.079
    for k in range(5):
        p.add(slat, -xi, xi, 0.14 + 0.08 * k, 0.018, 0.052, 0.006, 38.0, "Body")
    return [p.finish()]


def build_Pilaster():
    p = Part("Pilaster", "wall+floor")
    foot = [(0.0, 0.0), (0.0, 0.095), (0.005, 0.100)]
    p.add(plate, 0.0, 0.09, 0.08, 0.09, foot, "Trim", "Trim")
    p.add(plate, 0.0, 2.91, 0.08, 0.09, foot, "Trim", "Trim")
    shaft = [(0.0, 0.0), (0.0, 0.072), (0.004, 0.076), (0.034, 0.076), (0.037, 0.072), (0.037, 0.060)]
    p.add(plate, 0.0, 1.5, 0.06, 1.32, shaft, ["Body", "Body", "Body", "Body", "Dark"], "Dark")
    for u in (0.09, 2.91):
        for x in (-0.05, 0.05):
            p.add(bolt, x, u, 0.100, r=0.007)
    return [p.finish()]


def build_Baseboard():
    p = Part("Baseboard", "wall+floor")
    prof = [(0.0, 0.0), (0.0, 0.032), (0.003, 0.035), (0.028, 0.035), (0.028, 0.027), (0.036, 0.027),
            (0.036, 0.035), (0.098, 0.035), (0.102, 0.032), (0.140, 0.008), (0.140, 0.0)]
    mats = ["Trim", "Trim", "Trim", "Dark", "Dark", "Dark", "Trim", "Trim", "Trim", "Trim", "Trim"]
    p.add(extrude_x, prof, -0.597, 0.597, mats, "Trim")
    # 양 끝 3mm 는 낮춰서, 이어 붙이면 6mm 이음 홈이 된다(벽판 이음과 같은 자리)
    low = [(0.0, 0.0), (0.0, 0.022), (0.10, 0.022), (0.136, 0.004), (0.136, 0.0)]
    p.add(extrude_x, low, -0.6, -0.597, "Dark")
    p.add(extrude_x, low, 0.597, 0.6, "Dark")
    return [p.finish()]


def build_ConduitRun():
    p = Part("ConduitRun", "wall")
    L = 1.2
    p.add(cyl, "Trim", 0.0, 0.055, 0.050, 'X', 0.030, 2 * L - 0.03, 12, caps=False)
    p.add(cyl, "Cable", 0.0, -0.012, 0.042, 'X', 0.018, 2 * L, 10)
    p.add(cyl, "Trim", 0.0, -0.060, 0.036, 'X', 0.012, 2 * L, 8)
    for s in (-1, 1):   # 이음 커플러 반쪽(이어 붙이면 한 개)
        p.add(cyl, "Trim", s * (L - 0.0075), 0.055, 0.050, 'X', 0.035, 0.015, 12)
    for x in (-1.12, 0.0, 1.12):
        p.add(box, x - 0.024, x + 0.024, -0.095, 0.100, 0.0, 0.014, "Trim", 0.003)
        p.add(box, x - 0.013, x + 0.013, -0.085, 0.092, 0.014, 0.088, "Trim", 0.003)
        for u in (-0.072, 0.074):
            p.add(bolt, x, u, 0.088, r=0.007, h=0.004)
    return [p.finish()]


def build_VentGrille():
    p = Part("VentGrille", "wall")
    prof = [(0.0, 0.0), (0.0, 0.036), (0.004, 0.040), (0.032, 0.040), (0.036, 0.036), (0.036, 0.006)]
    p.add(plate, 0.0, 0.0, 0.30, 0.15, prof, ["Trim", "Trim", "Trim", "Trim", "Dark"], "Dark", corner=0.010)
    xi = 0.30 - 0.036
    for k in range(6):
        p.add(slat, -xi, xi, -0.095 + 0.038 * k, 0.022, 0.034, 0.005, 40.0, "Body")
    for x in (-0.282, 0.282):
        for u in (-0.132, 0.132):
            p.add(bolt, x, u, 0.040, r=0.006, h=0.004)
    return [p.finish()]


def build_SignPlate():
    p = Part("SignPlate", "wall")
    prof = [(0.0, 0.0), (0.0, 0.017), (0.003, 0.020), (0.018, 0.020), (0.021, 0.017), (0.021, 0.012)]
    p.add(plate, 0.0, 0.0, 0.30, 0.10, prof, ["Trim", "Trim", "Trim", "Trim", "Body"], "Body", corner=0.008)
    for x in (-0.2895, 0.2895):
        p.add(bolt, x, 0.0, 0.020, r=0.005, h=0.003)
    ob = p.finish()
    make_empty("TextAnchor", 0.0, 0.0, 0.012 + 0.002, ob)
    return [ob]


def build_JunctionBox():
    p = Part("JunctionBox", "wall")
    prof = [(0.0, 0.0), (0.0, 0.085), (0.005, 0.090), (0.016, 0.090), (0.0175, 0.081), (0.019, 0.081),
            (0.0205, 0.090)]
    p.add(plate, 0.0, 0.0, 0.12, 0.16, prof, ["Body", "Body", "Body", "Dark", "Dark", "Dark"], "Body")
    p.add(box, 0.066, 0.090, -0.022, 0.022, 0.090, 0.101, "Trim", 0.003)          # 잠금 자리
    p.add(cyl, "Dark", 0.078, 0.0, 0.1015, 'F', 0.006, 0.002, 8)                    # 열쇠 구멍
    for u in (-0.10, 0.10):                                                         # 경첩
        p.add(cyl, "Trim", -0.104, u, 0.091, 'U', 0.006, 0.05, 8)
    for s in (-1, 1):                                                               # 위아래 배관 토막
        p.add(cyl, "Trim", 0.0, s * 0.170, 0.045, 'U', 0.022, 0.020, 10)
        p.add(cyl, "Trim", 0.0, s * 0.200, 0.045, 'U', 0.016, 0.080, 10)
    return [p.finish()]


def build_WallLight():
    p = Part("WallLight", "wall")
    p.add(box, -0.43, 0.43, -0.012, 0.040, 0.0, 0.070, "Trim", 0.004)
    p.add(box, -0.43, 0.43, -0.040, -0.012, 0.0, 0.022, "Trim", 0.002)
    for s in (-1, 1):
        x0, x1 = (0.43, 0.45) if s > 0 else (-0.45, -0.43)
        p.add(box, x0, x1, -0.040, 0.040, 0.0, 0.072, "Body", 0.004)
    ob = p.finish()
    g = Part("Glow", "wall")
    g.add(box, -0.43, 0.43, -0.038, -0.012, 0.022, 0.066, "Emissive", 0.003)
    g.finish(parent=ob)
    return [ob]


def build_CeilingTray():
    # 원점 = 천장 닿는 면 가운데, 아래로 매달림. 여기서 u(=Z)는 음수로 내려가고 f 는 폭 방향.
    p = Part("CeilingTray", "ceiling")
    L = 1.2
    for s in (-1, 1):   # 옆 레일(L 자)
        rail = [(-0.170, 0.150), (-0.250, 0.150), (-0.250, 0.120), (-0.244, 0.120), (-0.244, 0.144), (-0.170, 0.144)]
        if s < 0:
            rail = [(u, -f) for u, f in reversed(rail)]
        p.add(extrude_x, rail, -L, L, "Trim")
        sp = [(-0.235, 0.150), (-0.235, 0.155), (-0.180, 0.155), (-0.180, 0.150)]   # 가운데 이음판
        if s < 0:
            sp = [(u, -f) for u, f in reversed(sp)]
        p.add(extrude_x, sp, -0.06, 0.06, "Trim")
    for k in range(8):   # 가로대
        x = -1.05 + 0.30 * k
        rung = [(-0.236, -0.144), (-0.247, -0.144), (-0.250, -0.140), (-0.250, 0.140), (-0.247, 0.144), (-0.236, 0.144)]
        p.add(extrude_x, rung, x - 0.014, x + 0.014, "Trim")
    for f, r, du in ((-0.095, 0.016, 0.0), (-0.055, 0.020, 0.0), (-0.012, 0.013, 0.0), (0.022, 0.018, 0.0),
                     (0.060, 0.012, 0.0), (0.092, 0.015, 0.0), (-0.030, 0.011, 0.026)):
        p.add(cyl, "Cable", 0.0, -0.236 + r + du, f, 'X', r, 2 * L, 8)
    for x in (-0.6, 0.6):   # 걸이: 천장판, 봉 둘, 아래 받침대
        for f in (-0.172, 0.172):
            p.add(extrude_x, [(0.0, f - 0.025), (-0.008, f - 0.025), (-0.010, f - 0.022), (-0.010, f + 0.022),
                              (-0.008, f + 0.025), (0.0, f + 0.025)], x - 0.025, x + 0.025, "Trim")
            p.add(cyl, "Trim", x, -0.135, f, 'U', 0.0055, 0.27, 6)
            p.add(cyl, "Trim", x, -0.271, f, 'U', 0.010, 0.008, 6)
        p.add(extrude_x, [(-0.250, -0.195), (-0.266, -0.195), (-0.270, -0.191), (-0.270, 0.191), (-0.266, 0.195),
                          (-0.250, 0.195)], x - 0.021, x + 0.021, "Trim")
    return [p.finish()]


def build_FloorStrip():
    # 원점 = 바닥 면 가운데. u = 위, f = 폭 방향.
    p = Part("FloorStrip", "ground")
    prof = [(0.0, -0.030), (0.004, -0.030), (0.012, -0.016), (0.012, -0.009), (0.005, -0.009),
            (0.005, 0.009), (0.012, 0.009), (0.012, 0.016), (0.004, 0.030), (0.0, 0.030)]
    p.add(extrude_x, prof, -0.585, 0.585, ["Trim", "Trim", "Trim", "Dark", "Dark", "Dark", "Trim", "Trim", "Trim", "Trim"])
    end = [(0.0, -0.030), (0.004, -0.030), (0.012, -0.020), (0.012, 0.020), (0.004, 0.030), (0.0, 0.030)]
    p.add(extrude_x, end, -0.6, -0.585, "Trim")
    p.add(extrude_x, end, 0.585, 0.6, "Trim")
    ob = p.finish()
    g = Part("Glow", "ground")
    g.add(extrude_x, [(0.005, -0.0085), (0.010, -0.0085), (0.0115, -0.006), (0.0115, 0.006), (0.010, 0.0085),
                      (0.005, 0.0085)], -0.585, 0.585, "Emissive")
    g.finish(parent=ob)
    return [ob]


def build_DoorHeader():
    # 원점 = 벽 닿는 면의 아래 가운데(문 윗변 높이에 맞춘다)
    p = Part("DoorHeader", "wall")
    prof = [(0.0, 0.0), (0.0, 0.115), (0.005, 0.120), (0.024, 0.120), (0.027, 0.112)]
    p.add(plate, 0.0, 0.11, 1.2, 0.11, prof, ["Body", "Trim", "Trim", "Dark"], "Body")
    bez = [(0.0, 0.112), (0.0, 0.122), (0.003, 0.125), (0.012, 0.125), (0.014, 0.118)]
    p.add(plate, 0.0, 0.11, 0.15, 0.055, bez, ["Trim", "Trim", "Trim", "Dark"], "Dark", corner=0.008)
    for x in (-0.6, 0.6):
        p.add(box, x - 0.012, x + 0.012, 0.03, 0.19, 0.112, 0.121, "Trim", 0.003)
    for x in (-1.12, 1.12):
        p.add(bolt, x, 0.11, 0.112, r=0.008)
    ob = p.finish()
    g = Part("Glow", "wall")
    g.add(box, -0.125, 0.125, 0.11 - 0.033, 0.11 + 0.033, 0.117, 0.1205, "Emissive", 0.001)
    g.finish(parent=ob)
    return [ob]


# ---------------- 문 부품 ----------------
def build_DoorSkin():
    # 원점 = 닿는 면 한가운데. X·Y 로 늘어나도 되게 둥근 것 없이 직선 홈만.
    # 밝은 테두리 틀(Trim) 안에 판 셋(아래 1/3, 가운데, 위 1/3 에서 나뉨). 벽판과 다르게 읽히도록 틀을 밝게 둔다.
    p = Part("DoorSkin", "wall")
    W, H = 1.0, 2.2
    rim = [(0.0, 0.0), (0.0, 0.017), (0.003, 0.020), (0.040, 0.020), (0.043, 0.016), (0.043, 0.008)]
    p.add(plate, 0.0, 0.0, W / 2, H / 2, rim, ["Trim", "Trim", "Trim", "Trim", "Dark"], "Dark")
    hw = W / 2 - 0.047
    top = H / 2 - 0.047
    cuts = [-top, -H / 2 + H / 3, -H / 2 + 2 * H / 3, top]
    for i in range(3):
        u0 = cuts[i] + (0.004 if i > 0 else 0.0)
        u1 = cuts[i + 1] - (0.004 if i < 2 else 0.0)
        prof = [(0.0, 0.008), (0.0, 0.015), (0.003, 0.018)]
        mats = ["Body", "Body"]
        if i == 1:   # 가운데 판은 안쪽을 한 단 낮춘다
            prof += [(0.05, 0.018), (0.053, 0.013)]
            mats += ["Body", "Dark"]
        p.add(plate, 0.0, (u0 + u1) / 2, hw, (u1 - u0) / 2, prof, mats, "Body")
    return [p.finish()]


def build_DoorWindow():
    p = Part("DoorWindow", "wall")
    prof = [(0.0, 0.0), (0.0, 0.026), (0.004, 0.030), (0.030, 0.030), (0.034, 0.026), (0.034, 0.010)]
    p.add(plate, 0.0, 0.0, 0.12, 0.18, prof, ["Trim", "Trim", "Trim", "Trim", "Dark"], "Glass", corner=0.045, rseg=3)
    for x in (-0.103, 0.103):
        for u in (-0.125, 0.125):
            p.add(bolt, x, u, 0.030, r=0.0055, h=0.003)
    return [p.finish()]


def build_DoorHandle():
    p = Part("DoorHandle", "wall")
    for x in (-0.22, 0.22):
        p.add(box, x - 0.028, x + 0.028, -0.030, 0.030, 0.0, 0.008, "Trim", 0.003, corner=0.008)
        p.add(cyl, "Trim", x, 0.0, 0.022, 'F', 0.011, 0.028, 10)
    p.add(cyl, "Trim", 0.0, 0.0, 0.036, 'X', 0.014, 0.50, 12)
    for x in (-0.12, 0.12):   # 손 닿는 고무 띠 경계
        p.add(cyl, "Cable", x, 0.0, 0.036, 'X', 0.0155, 0.006, 12)
    return [p.finish()]


def build_DoorKick():
    # 원점 = 닿는 면의 아래 가운데. X 로 늘인다.
    p = Part("DoorKick", "wall+floor")
    edge = [(0.0, 0.0), (0.0, 0.005), (0.003, 0.005), (0.006, 0.012)]
    n = 4
    h = 0.22 / n
    for i in range(n):
        p.add(plate, 0.0, h * (i + 0.5), 0.5, h / 2, edge, ["Dark", "Dark", "Trim"], "Trim")
    return [p.finish()]


def build_DoorJamb():
    # 원점 = 벽 닿는 면의 아래 가운데. 로컬 +X 쪽이 문 구멍(고무 띠). 반대편 문설주는 X 스케일 -1.
    p = Part("DoorJamb", "wall+floor")
    prof = [(0.0, 0.0), (0.0, 0.074), (0.004, 0.078), (0.026, 0.078), (0.029, 0.072), (0.029, 0.064)]
    p.add(plate, -0.0125, 1.2, 0.0475, 1.2, prof, ["Trim", "Trim", "Trim", "Trim", "Dark"], "Dark")
    p.add(plate, -0.0125, 0.06, 0.0485, 0.06, [(0.0, 0.0), (0.0, 0.077), (0.004, 0.081)], "Trim", "Trim")
    rub = [(0.035, 0.0), (0.060, 0.0), (0.060, 0.062), (0.054, 0.072), (0.045, 0.076), (0.035, 0.076)]
    p.add(extrude_u, rub, 0.0, 2.4, "Cable")
    return [p.finish()]


def build_DoorPanelBox():
    p = Part("DoorPanelBox", "wall")
    p.add(plate, 0.0, 0.0, 0.07, 0.11, [(0.0, 0.0), (0.0, 0.046), (0.004, 0.050)], "Body", "Body", corner=0.010)
    win = [(0.0, 0.049), (0.0, 0.054), (0.003, 0.057), (0.008, 0.057), (0.010, 0.053)]
    p.add(plate, 0.0, 0.050, 0.052, 0.035, win, ["Trim", "Trim", "Trim", "Dark"], "Dark", corner=0.006)
    pad = [(0.0, 0.049), (0.0, 0.054), (0.003, 0.057), (0.009, 0.057), (0.012, 0.051)]
    p.add(plate, 0.0, -0.040, 0.050, 0.050, pad, ["Trim", "Trim", "Trim", "Dark"], "Dark", corner=0.010)
    p.add(box, -0.030, 0.030, -0.042, -0.038, 0.050, 0.0535, "Trim", 0.001)      # 카드 그림 자리 띠
    ob = p.finish()
    g = Part("Glow", "wall")
    g.add(box, -0.040, 0.040, 0.050 - 0.023, 0.050 + 0.023, 0.052, 0.0545, "Emissive", 0.001)
    g.finish(parent=ob)
    return [ob]


def build_ThresholdStrip():
    # 원점 = 바닥 면 가운데. X 로 늘인다. u = 위, f = 폭 방향.
    p = Part("ThresholdStrip", "ground")
    pts = [(0.0, -0.080), (0.003, -0.080), (0.012, -0.050)]
    mats = ["Trim", "Trim", "Trim"]
    f = -0.050
    for k in range(6):   # 미끄럼 방지 홈 6줄
        f += 0.009
        pts += [(0.012, f), (0.008, f + 0.001), (0.008, f + 0.004), (0.012, f + 0.005)]
        mats += ["Dark", "Dark", "Dark", "Trim"]
        f += 0.005 + 0.002
    pts += [(0.012, 0.050), (0.003, 0.080), (0.0, 0.080)]
    mats += ["Trim", "Trim", "Trim"]
    p.add(extrude_x, pts, -0.5, 0.5, mats[:len(pts)], "Trim")
    return [p.finish()]


BUILDERS = [
    ("WallPanel", build_WallPanel), ("WallPanelUpper", build_WallPanelUpper), ("Pilaster", build_Pilaster),
    ("Baseboard", build_Baseboard), ("ConduitRun", build_ConduitRun), ("VentGrille", build_VentGrille),
    ("SignPlate", build_SignPlate), ("JunctionBox", build_JunctionBox), ("WallLight", build_WallLight),
    ("CeilingTray", build_CeilingTray), ("FloorStrip", build_FloorStrip), ("DoorHeader", build_DoorHeader),
    ("DoorSkin", build_DoorSkin), ("DoorWindow", build_DoorWindow), ("DoorHandle", build_DoorHandle),
    ("DoorKick", build_DoorKick), ("DoorJamb", build_DoorJamb), ("DoorPanelBox", build_DoorPanelBox),
    ("ThresholdStrip", build_ThresholdStrip),
]
CONTACT = {"CeilingTray": "ceiling", "FloorStrip": "floor", "ThresholdStrip": "floor"}


# ====================================================================
# 씬, 재질, 내보내기
# ====================================================================
def clear_scene():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.images):
        for d in list(coll):
            coll.remove(d)


def setup_materials():
    for name in SLOTS:
        d = MAT_DEF[name]
        m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        m.diffuse_color = (*d["view"], 1.0)
        m.metallic = d["metal"]
        m.roughness = d["rough"]
        try:
            m.use_nodes = True
        except Exception:
            pass
        nt = m.node_tree
        bsdf = nt.nodes.get("Principled BSDF") if nt else None
        if bsdf is not None:
            bsdf.inputs["Base Color"].default_value = (*d["base"], 1.0)
            bsdf.inputs["Metallic"].default_value = d["metal"]
            bsdf.inputs["Roughness"].default_value = d["rough"]
            if "emit" in d:
                bsdf.inputs["Emission Color"].default_value = (*d["emit"], 1.0)
                bsdf.inputs["Emission Strength"].default_value = d["strength"]
        MATS[name] = m


def tree(ob):
    out = [ob]
    for c in ob.children:
        out += tree(c)
    return out


def export_fbx(root):
    bpy.ops.object.select_all(action='DESELECT')
    for o in tree(root):
        o.select_set(True)
    path = os.path.join(FBX_DIR, root.name + ".fbx")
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
    return path


def tri_count(ob):
    n = 0
    for o in tree(ob):
        if o.type == 'MESH':
            o.data.calc_loop_triangles()
            n += len(o.data.loop_triangles)
    return n


# ====================================================================
# 부품별 확인 그림 (Workbench)
# ====================================================================
def bbox_world(objs):
    lo = Vector((1e9, 1e9, 1e9))
    hi = -lo
    for o in objs:
        if o.type != 'MESH':
            continue
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            lo = Vector(map(min, lo, w))
            hi = Vector(map(max, hi, w))
    return lo, hi


def look_at(cam, target):
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()


def render_part(root):
    sc = bpy.context.scene
    keep = set(tree(root))
    hidden = []
    for o in sc.objects:
        if o not in keep and not o.hide_render:
            o.hide_render = True
            hidden.append(o)
    lo, hi = bbox_world(keep)
    c = (lo + hi) / 2
    size = max((hi - lo).length, 0.25)
    contact = CONTACT.get(root.name, "wall")
    # 받침면
    bme = bpy.data.meshes.new("_back")
    bm = bmesh.new()
    s = size * 3
    if contact == "wall":
        vs = [bm.verts.new((c.x + a * s, 0.0005, c.z + b * s)) for a, b in ((-1, -1), (-1, 1), (1, 1), (1, -1))]
    elif contact == "ceiling":
        vs = [bm.verts.new((c.x + a * s, c.y + b * s, 0.0005)) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    else:
        vs = [bm.verts.new((c.x + a * s, c.y + b * s, -0.0005)) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    bm.faces.new(vs)
    bm.to_mesh(bme)
    bm.free()
    back = bpy.data.objects.new("_back", bme)
    back.color = (0.30, 0.31, 0.32, 1.0)
    sc.collection.objects.link(back)
    if contact == "wall":
        d = Vector((0.55, -1.0, 0.38))
    elif contact == "ceiling":
        d = Vector((0.55, -0.75, -0.75))
    else:
        d = Vector((0.45, -0.8, 0.7))
    cam = sc.camera
    cam.data.lens = 35
    cam.data.sensor_fit = 'AUTO'
    tall = (hi.z - lo.z) > 1.0
    cam.location = c + d.normalized() * size * (1.6 if tall else 1.25)
    look_at(cam, c)
    sc.render.filepath = os.path.join(REN_DIR, root.name + ".png")
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(back)
    bpy.data.meshes.remove(bme)
    for o in hidden:
        o.hide_render = False


def setup_workbench():
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'MATERIAL'
    sh.show_cavity = True
    sh.cavity_type = 'BOTH'
    sh.show_shadows = True
    sh.show_backface_culling = True   # 뒤집힌 면이 있으면 구멍으로 보인다
    sc.render.resolution_x = 960
    sc.render.resolution_y = 720
    sc.render.film_transparent = False
    if sc.world is None:
        sc.world = bpy.data.worlds.new("_World")
    sc.world.color = (0.05, 0.055, 0.06)
    if sc.camera is None:
        cam = bpy.data.objects.new("_Cam", bpy.data.cameras.new("_Cam"))
        sc.collection.objects.link(cam)
        sc.camera = cam


# ====================================================================
# 임시 복도 (Cycles)
# ====================================================================
CW, CH, CL = 4.0, 3.3, 12.0          # 폭, 높이, 길이
DOOR_W, DOOR_H = 1.2, 2.3            # 끝벽 문 구멍


def quad(bm, pts):
    return bm.faces.new([bm.verts.new(p) for p in pts])


def simple_mat(name, rgb, rough=0.6, metal=0.2, emit=None, strength=0.0):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*rgb, 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1.0)
        b.inputs["Emission Strength"].default_value = strength
    m.diffuse_color = (*rgb, 1.0)
    return m


def mesh_obj(name, build, mat):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    build(bm)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def build_shell(coll_objs):
    """바닥, 천장, 양 벽, 끝벽(문 구멍), 문짝, 형광등. 법선은 복도 안쪽."""
    wall_m = simple_mat("_WallBare", (0.055, 0.06, 0.066), rough=0.55, metal=0.3)
    floor_m = simple_mat("_Floor", (0.030, 0.032, 0.035), rough=0.45, metal=0.2)
    ceil_m = simple_mat("_Ceil", (0.035, 0.037, 0.040), rough=0.7, metal=0.1)
    door_m = simple_mat("_DoorLeaf", (0.045, 0.05, 0.056), rough=0.45, metal=0.45)
    lamp_m = simple_mat("_Lamp", (0.9, 0.95, 1.0), emit=(0.85, 0.93, 1.0), strength=12.0)
    hw = CW / 2

    def walls(bm):
        quad(bm, [(-hw, -1, 0), (hw, -1, 0), (hw, CL, 0), (-hw, CL, 0)])                    # 바닥 위로
        quad(bm, [(-hw, -1, CH), (-hw, CL, CH), (hw, CL, CH), (hw, -1, CH)])                # 천장 아래로
        quad(bm, [(-hw, -1, 0), (-hw, CL, 0), (-hw, CL, CH), (-hw, -1, CH)])                # 왼벽 +X
        quad(bm, [(hw, -1, 0), (hw, -1, CH), (hw, CL, CH), (hw, CL, 0)])                    # 오른벽 -X
        dw = DOOR_W / 2
        for x0, x1, z0, z1 in ((-hw, -dw, 0, CH), (dw, hw, 0, CH), (-dw, dw, DOOR_H, CH)):  # 끝벽 -Y
            quad(bm, [(x0, CL, z0), (x0, CL, z1), (x1, CL, z1), (x1, CL, z0)])
        # 문 구멍 안쪽 벽 두께(0.2)
        for a, b in (((-dw, CL, 0), (-dw, CL + 0.2, DOOR_H)), ((dw, CL, 0), (dw, CL + 0.2, DOOR_H))):
            x = a[0]
            pts = [(x, CL, 0), (x, CL + 0.2, 0), (x, CL + 0.2, DOOR_H), (x, CL, DOOR_H)]
            f = quad(bm, pts if x < 0 else list(reversed(pts)))
        quad(bm, [(-dw, CL, DOOR_H), (-dw, CL + 0.2, DOOR_H), (dw, CL + 0.2, DOOR_H), (dw, CL, DOOR_H)])
        quad(bm, [(-dw, CL, 0), (dw, CL, 0), (dw, CL + 0.2, 0), (-dw, CL + 0.2, 0)])
    shell = mesh_obj("_Shell", walls, wall_m)
    # 바닥·천장 재질 따로
    shell.data.materials.append(floor_m)
    shell.data.materials.append(ceil_m)
    shell.data.polygons[0].material_index = 1
    shell.data.polygons[1].material_index = 2
    coll_objs.append(shell)

    def leaf(bm):   # 문짝: 구멍 안 0.06 들어간 곳에 두께 0.06 짙은 판
        d = 0.06
        y0 = CL + d
        bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation((0, y0 + 0.03, DOOR_H / 2)) @
                              Matrix.Diagonal((DOOR_W - 0.01, 0.06, DOOR_H - 0.005, 1)))
    coll_objs.append(mesh_obj("_DoorLeaf", leaf, door_m))

    for y in (2.4, 6.6, 10.6):   # 천장 형광등 세 개
        def lamp(bm, y=y):
            bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation((-0.35, y, CH - 0.03)) @
                                  Matrix.Diagonal((0.10, 1.25, 0.04, 1)))
        coll_objs.append(mesh_obj("_Lamp", lamp, lamp_m))
        ld = bpy.data.lights.new("_Tube", 'AREA')
        ld.shape = 'RECTANGLE'
        ld.size = 0.10
        ld.size_y = 1.2
        ld.energy = 70.0
        ld.color = (0.86, 0.93, 1.0)
        lo = bpy.data.objects.new("_Tube", ld)
        lo.location = (-0.35, y, CH - 0.055)
        bpy.context.scene.collection.objects.link(lo)
        coll_objs.append(lo)


def inst(root, loc, rz=0.0, scale=(1, 1, 1), out=None):
    """부품 사본(메쉬 공유). rz: Z 축 회전(도). 왼벽 +90, 오른벽 -90, 끝벽 0."""
    def dup(o, parent):
        n = o.copy()
        bpy.context.scene.collection.objects.link(n)
        n.hide_render = False
        n.parent = parent
        if parent is None:
            n.matrix_world = Matrix.Translation(loc) @ Matrix.Rotation(R(rz), 4, 'Z') @ Matrix.Diagonal((*scale, 1))
        out.append(n)
        for c in o.children:
            dup(c, n)
    dup(root, None)


def layout_kit(K, out):
    """K: 이름 -> 원본 루트. 배치 리듬은 README 와 같다."""
    hw = CW / 2
    n = int(round(CL / 1.2))   # 벽판 칸 수(10)
    sides = {"L": (-hw, 90.0, 1.0), "R": (hw, -90.0, -1.0)}
    bare = {"L": {6}, "R": {2}}   # 맨벽으로 비우는 칸

    def at(side, along, z, inset=0.0):
        x, rz, s = sides[side]
        return Vector((x + s * inset, along, z)), rz

    for side in "LR":
        for i in range(n):
            y = 0.6 + 1.2 * i
            loc, rz = at(side, y, 0.0)
            inst(K["Baseboard"], loc, rz, out=out)
            if i in bare[side]:
                continue
            inst(K["WallPanel"], loc, rz, out=out)
            loc, rz = at(side, y, 2.4)
            inst(K["WallPanelUpper"], loc, rz, out=out)
        for y in (4.8, 9.6):   # 벽판 4장마다 기둥, 천장까지(Y 스케일 1.1)
            loc, rz = at(side, y, 0.0)
            inst(K["Pilaster"], loc, rz, (1, 1, CH / 3.0), out=out)
        for i in range(5):     # 바닥 안내등 2.4 m 마다
            y = 1.2 + 2.4 * i
            loc, rz = at(side, y, 0.0, inset=0.035 + 0.05)
            inst(K["FloorStrip"], loc, 90.0, out=out)

    # 왼벽: 배관 2.6 m, 배선함, 벽등, 환기구
    for i in range(5):
        loc, rz = at("L", 1.2 + 2.4 * i, 2.6)
        inst(K["ConduitRun"], loc, rz, out=out)
    loc, rz = at("L", 7.8, 2.6 - 0.072 - 0.24)
    inst(K["JunctionBox"], loc, rz, out=out)
    loc, rz = at("L", 3.0, 2.2)
    inst(K["WallLight"], loc, rz, out=out)
    loc, rz = at("L", 10.2, 0.40, inset=0.03)
    inst(K["VentGrille"], loc, rz, out=out)
    # 오른벽: 환기구, 표지판, 벽등
    loc, rz = at("R", 4.2, 0.40, inset=0.03)
    inst(K["VentGrille"], loc, rz, out=out)
    loc, rz = at("R", 6.6, 1.75, inset=0.03)
    inst(K["SignPlate"], loc, rz, out=out)
    loc, rz = at("R", 10.2, 2.2, inset=0.03)
    inst(K["WallLight"], loc, rz, out=out)
    # 천장 트레이: 오른쪽으로 치우쳐
    for i in range(5):
        inst(K["CeilingTray"], Vector((1.15, 1.2 + 2.4 * i, CH)), 90.0, out=out)

    # 끝벽 문
    dw = DOOR_W / 2
    leaf_y = CL + 0.06
    inst(K["DoorHeader"], Vector((0, CL, DOOR_H)), 0.0, out=out)
    inst(K["DoorJamb"], Vector((-dw - 0.06 + 0.0125, CL, 0)), 0.0, (1, 1, DOOR_H / 2.4), out=out)
    inst(K["DoorJamb"], Vector((dw + 0.06 - 0.0125, CL, 0)), 0.0, (-1, 1, DOOR_H / 2.4), out=out)
    inst(K["DoorSkin"], Vector((0, leaf_y, DOOR_H / 2)), 0.0, (DOOR_W / 1.0, 1, DOOR_H / 2.2), out=out)
    inst(K["DoorKick"], Vector((0, leaf_y - 0.02, 0.0)), 0.0, (DOOR_W / 1.0, 1, 1), out=out)
    inst(K["DoorWindow"], Vector((0, leaf_y - 0.02, 1.55)), 0.0, out=out)
    inst(K["DoorHandle"], Vector((0, leaf_y - 0.02, 1.05)), 0.0, out=out)
    inst(K["ThresholdStrip"], Vector((0, CL + 0.02, 0)), 0.0, (DOOR_W / 1.0, 1, 1), out=out)
    inst(K["DoorPanelBox"], Vector((dw + 0.42, CL - 0.03, 1.30)), 0.0, out=out)
    for x in (-1.32, 1.32):   # 끝벽 문 양옆 벽판·걸레받이
        inst(K["WallPanel"], Vector((x, CL, 0)), 0.0, out=out)
        inst(K["WallPanelUpper"], Vector((x, CL, 2.4)), 0.0, out=out)
        inst(K["Baseboard"], Vector((x, CL - 0.03, 0)), 0.0, out=out)


def setup_cycles(samples):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences
        prefs.compute_device_type = 'METAL'
        prefs.get_devices()
        for d in prefs.devices:
            d.use = True
        sc.cycles.device = 'GPU'
    except Exception as ex:
        log("GPU off:", ex)
    sc.cycles.samples = samples
    sc.cycles.use_denoising = True
    sc.cycles.max_bounces = 6
    sc.render.resolution_x = 1280
    sc.render.resolution_y = 720
    sc.world.color = (0.002, 0.002, 0.0025)
    try:
        sc.world.use_nodes = True
        bg = sc.world.node_tree.nodes.get("Background")
        bg.inputs["Color"].default_value = (0.002, 0.002, 0.0025, 1)
        bg.inputs["Strength"].default_value = 1.0
    except Exception:
        pass
    sc.view_settings.view_transform = 'AgX'
    sc.view_settings.look = 'None'
    sc.view_settings.exposure = 0.6


def shot(name, loc, target, vfov=60.0):
    sc = bpy.context.scene
    cam = sc.camera
    cam.data.sensor_fit = 'VERTICAL'
    cam.data.angle_y = R(vfov)
    cam.location = loc
    look_at(cam, target)
    sc.render.filepath = os.path.join(REN_DIR, name + ".png")
    t = time.time()
    bpy.ops.render.render(write_still=True)
    log("rendered", name, f"{time.time() - t:.1f}s")


def corridor(K, samples):
    sc = bpy.context.scene
    for o in list(sc.objects):
        if o != sc.camera:
            o.hide_render = True
    setup_cycles(samples)
    shell = []
    build_shell(shell)
    eye = Vector((0.2, 0.3, 1.6))
    end = Vector((0.0, CL, 1.45))
    deye = Vector((0.15, CL - 3.4, 1.6))
    dtarget = Vector((0.0, CL, 1.25))
    shot("_corridor_bare", eye, end)
    shot("_door_bare", deye, dtarget)
    placed = []
    layout_kit(K, placed)
    shot("_corridor", eye, end)
    shot("_door", deye, dtarget)
    for o in placed + shell:
        bpy.data.objects.remove(o)


# ====================================================================
# 다시 불러와 확인
# ====================================================================
EXPECT = {   # Unity 기준 (X 가로, Y 위, Z 벽에서 나옴) 최소·최대
    "WallPanel": ((-0.6, 0.6), (0, 2.4), (0, 0.03)),
    "WallPanelUpper": ((-0.6, 0.6), (0, 0.6), (0, 0.03)),
    "Pilaster": ((-0.08, 0.08), (0, 3.0), (0, 0.10)),
    "Baseboard": ((-0.6, 0.6), (0, 0.14), (0, 0.035)),
    "ConduitRun": ((-1.2, 1.2), (-0.10, 0.10), (0, 0.09)),
    "VentGrille": ((-0.3, 0.3), (-0.15, 0.15), (0, 0.04)),
    "SignPlate": ((-0.3, 0.3), (-0.1, 0.1), (0, 0.02)),
    "JunctionBox": ((-0.12, 0.12), (-0.24, 0.24), (0, 0.10)),   # 위아래 배관 토막 포함
    "WallLight": ((-0.45, 0.45), (-0.04, 0.04), (0, 0.07)),
    "CeilingTray": ((-1.2, 1.2), (-0.275, 0), (-0.195, 0.195)),   # 걸이 받침대 포함
    "FloorStrip": ((-0.6, 0.6), (0, 0.012), (-0.03, 0.03)),
    "DoorHeader": ((-1.2, 1.2), (0, 0.22), (0, 0.12)),
    "DoorSkin": ((-0.5, 0.5), (-1.1, 1.1), (0, 0.02)),
    "DoorWindow": ((-0.12, 0.12), (-0.18, 0.18), (0, 0.03)),
    "DoorHandle": ((-0.25, 0.25), (-0.03, 0.03), (0, 0.05)),
    "DoorKick": ((-0.5, 0.5), (0, 0.22), (0, 0.012)),
    "DoorJamb": ((-0.06, 0.06), (0, 2.4), (0, 0.08)),
    "DoorPanelBox": ((-0.07, 0.07), (-0.11, 0.11), (0, 0.05)),
    "ThresholdStrip": ((-0.5, 0.5), (0, 0.012), (-0.08, 0.08)),
}


def verify(names):
    log("verify", len(names))
    rows = []
    for name in names:
        clear_scene()
        bpy.ops.import_scene.fbx(filepath=os.path.join(FBX_DIR, name + ".fbx"))
        objs = list(bpy.context.scene.objects)
        roots = [o for o in objs if o.parent is None]
        root = roots[0] if len(roots) == 1 else None
        lo, hi = bbox_world([o for o in objs])
        # Blender(x, y, z) -> Unity 기준 표기 (X, Y=z, Z=-y)
        ux, uy, uz = (lo.x, hi.x), (lo.z, hi.z), (-hi.y, -lo.y)
        ex = EXPECT[name]
        err = max(abs(a - b) for got, exp in zip((ux, uy, uz), ex) for a, b in zip(got, exp))
        tris = {}
        slots = set()
        for o in objs:
            if o.type == 'MESH':
                o.data.calc_loop_triangles()
                tris[o.name] = len(o.data.loop_triangles)
                slots.update(m.name for m in o.data.materials if m)
        children = []
        for o in objs:
            if o.parent is not None:
                w = o.matrix_world.translation
                children.append(f"{o.name}({o.type.lower()}, {w.x:+.3f},{w.z:+.3f},{-w.y:+.3f})")
        org = root.matrix_world.translation.copy() if root else Vector((9, 9, 9))
        rows.append(dict(name=name, root=root.name if root else "?", org=org, ux=ux, uy=uy, uz=uz, err=err,
                         tris=tris, slots=sorted(slots, key=SLOTS.index), children=children))
    lines = ["| 부품 | 루트 이름 | 원점 | X 범위 | Y 범위 | Z 범위 | 기대와 최대 차 | 슬롯 | 삼각형 | 자식(이름, 종류, 위치 X,Y,Z) |",
             "|---|---|---|---|---|---|---|---|---|---|"]
    for r in rows:
        f = lambda t: f"{t[0]:+.3f}~{t[1]:+.3f}"
        o = r["org"]
        lines.append(f"| {r['name']} | {r['root']} | {o.x:+.0f},{o.z:+.0f},{-o.y:+.0f} | {f(r['ux'])} | {f(r['uy'])} | "
                     f"{f(r['uz'])} | {r['err'] * 1000:.1f} mm | {', '.join(r['slots'])} | "
                     f"{' + '.join(str(v) for v in r['tris'].values())} | {'; '.join(r['children']) or '-'} |")
    txt = "\n".join(lines)
    with open(os.path.join(HERE, "verify.md"), "w") as fh:
        fh.write(txt + "\n")
    print(txt)
    return rows


# ====================================================================
def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = None
    if "--only" in argv:
        only = set(argv[argv.index("--only") + 1].split(","))
    samples = int(argv[argv.index("--samples") + 1]) if "--samples" in argv else 96
    os.makedirs(FBX_DIR, exist_ok=True)
    os.makedirs(REN_DIR, exist_ok=True)
    if "--verify-only" in argv:
        verify([n for n, _ in BUILDERS])
        return
    bpy.context.preferences.filepaths.save_version = 0
    clear_scene()
    sc = bpy.context.scene
    sc.unit_settings.system = 'METRIC'
    sc.unit_settings.scale_length = 1.0
    setup_materials()
    setup_workbench()
    K = {}
    for name, fn in BUILDERS:
        if only and name not in only:
            continue
        root = fn()[0]
        export_fbx(root)
        tc = tri_count(root)
        parts = ", ".join(f"{o.name}={len(o.data.loop_triangles)}" for o in tree(root) if o.type == 'MESH')
        log(f"{name}: {tc} tris ({parts}) slots={[m.name for m in root.data.materials]}")
        for c in root.children:   # 다음 부품의 'Glow' 이름이 겹치지 않게
            c.name = f"{name}_{c.name}"
        K[name] = root
    for root in K.values():
        render_part(root)
    if only is None and "--no-corridor" not in argv:
        corridor(K, samples)
    if only is None:
        verify([n for n, _ in BUILDERS])


main()
