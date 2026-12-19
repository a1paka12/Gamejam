# "인간 실격" 사무 소품 14종을 만들어 fbx/<이름>.fbx, renders/<이름>.png, README.md 로 저장하고,
# 임시 방 한 구석에 늘어놓은 조합 그림 renders/_office.png, _office_dark.png 를 그린다.
#
#   /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_office.py
#   ... --python make_office.py -- --only Desk,Chair    (일부 모델만, README·조합 그림은 쓰지 않는다)
#   ... --python make_office.py -- --rooms              (모델은 두고 조합 그림만 다시)
#
# 도우미·내보내기·다시 불러오기 확인은 ../set/make_set.py 와 같다(손자 오브젝트 축 버그를 고친 내보내기 포함).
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
# 1·2. ShelfLow / ShelfTall
# ====================================================================
SH_T, SH_TP, SH_DV, SH_BK, SH_PL = 0.03, 0.025, 0.022, 0.015, 0.06   # 띠 두께, 선반판, 칸막이, 뒤판, 받침 높이


def shelf_cells(W, H, D, cols, rows):
    xi0, xi1 = -W / 2 + SH_T, W / 2 - SH_T
    cw = (xi1 - xi0 - SH_DV * (cols - 1)) / cols
    y0 = SH_PL + SH_TP
    ch = (H - SH_T - y0 - SH_TP * (rows - 1)) / rows
    return xi0, xi1, cw, y0, ch


def build_shelf(name, W, H, D, cols, rows, R):
    parts = []
    xi0, xi1, cw, y0, ch = shelf_cells(W, H, D, cols, rows)

    def band(bm):
        prism(bm, u_band_pts(W, H, SH_T, R, 9), 0.0, D)
    parts.append(part(band, 0.012, 3))

    def back(bm):
        prism(bm, band_inner_pts(W, H, SH_T, R, SH_PL, 9), 0.0, SH_BK, slot="Body")
    parts.append(part(back, 0.0, 1))

    def plates(bm):
        bx(bm, xi0, xi1, SH_PL, SH_PL + SH_TP, SH_BK, D - 0.006)
        for r in range(1, rows):
            y = y0 + r * ch + (r - 1) * SH_TP
            bx(bm, xi0, xi1, y, y + SH_TP, SH_BK, D - 0.006)
        for c in range(1, cols):
            x = xi0 + c * cw + (c - 1) * SH_DV
            bx(bm, x, x + SH_DV, SH_PL + SH_TP, H - SH_T + 0.002, SH_BK, D - 0.006)
    parts.append(part(plates, 0.005, 2))

    def kick(bm):
        bx(bm, xi0 + 0.01, xi1 - 0.01, 0.0, SH_PL, SH_BK + 0.02, D - 0.04, "Dark")
        for s in (-1, 1):      # 옆판 바닥 미끄럼 받침
            bx(bm, *sorted((s * (W / 2 - 0.004), s * (W / 2 - SH_T + 0.004))), -0.0, 0.006, 0.04, D - 0.04, "Dark")
    parts.append(part(kick, 0.002, 1))
    root = make_object(name, parts)

    k = 1
    for r in range(rows):
        for c in range(cols):
            x = xi0 + c * (cw + SH_DV) + cw / 2
            y = y0 + r * (ch + SH_TP)
            make_empty(f"Slot_{k:02d}", (x, y, SH_BK + (D - SH_BK) / 2), I4, root)
            k += 1
    make_empty("Top", (0.0, H, D / 2), I4, root)
    return root


def build_shelf_low():
    return build_shelf("ShelfLow", 1.80, 0.92, 0.42, 3, 2, 0.16)


def build_shelf_tall():
    return build_shelf("ShelfTall", 0.92, 2.05, 0.42, 1, 5, 0.17)


# ====================================================================
# 3. BinderRow
# ====================================================================
BD_TH, BD_H, BD_D = 0.06, 0.32, 0.28


def binder(bm_parts, x_pivot, lean_deg, slot):
    """바인더 한 권(등이 +z). x_pivot = 기댈 때 도는 아래 왼쪽 모서리, 서 있을 때는 왼쪽 면."""
    M = T(x_pivot, 0, 0) @ RZ(lean_deg) @ T(BD_TH / 2, 0, 0)

    def body(bm):
        bx(bm, -BD_TH / 2, BD_TH / 2, 0.0, BD_H, -BD_D / 2, BD_D / 2, slot, M)
    def body_cut(bm):
        bx(bm, -BD_TH / 2 + 0.0035, BD_TH / 2 - 0.0035, 0.006, BD_H - 0.006, -BD_D / 2 - 0.01, -BD_D / 2 + 0.03, "Paper", M)  # 뒤 열린 쪽
        cyl(bm, 0.0135, 0.03, 12, M @ T(0, BD_H * 0.2, BD_D / 2), "Dark", 'Z')                                          # 손가락 구멍
    bm_parts.append(part(body, 0.004, 2, cut=body_cut))

    def inside(bm):
        bx(bm, -BD_TH / 2 + 0.005, BD_TH / 2 - 0.005, 0.008, BD_H - 0.01, -BD_D / 2 + 0.006, -BD_D / 2 + 0.032, "Paper", M)
        bx(bm, -BD_TH / 2 + 0.009, BD_TH / 2 - 0.009, BD_H * 0.48, BD_H * 0.82, BD_D / 2 - 0.001, BD_D / 2 + 0.0015, "Paper", M)   # 라벨 칸
        bx(bm, -BD_TH / 2 + 0.007, BD_TH / 2 - 0.007, BD_H * 0.47, BD_H * 0.83, BD_D / 2 - 0.0015, BD_D / 2 + 0.0008, "Trim", M)   # 라벨 테
    bm_parts.append(part(inside, 0.0, 1))


def build_binder_row():
    parts = []
    x = -0.23
    for slot in ("Accent", "Dark", "Accent", "Accent"):
        binder(parts, x, 0.0, slot)
        x += BD_TH + 0.0015
    th = 17.0
    xb = x + BD_H * math.sin(math.radians(th)) + 0.002
    binder(parts, xb, th, "Accent")
    binder(parts, xb + (BD_TH + 0.001) / math.cos(math.radians(th)), th, "Dark")
    return make_object("BinderRow", parts)


# ====================================================================
# 4. FileBox (500 이하)
# ====================================================================
def build_file_box():
    W2, D2 = 0.055, 0.135
    FH = 0.11      # 앞 높이
    prof = [(-D2, 0.0), (D2, 0.0), (D2, FH), (-0.07, 0.32), (-D2, 0.32)]   # (z, y)
    parts = []

    def shell(bm):
        for s in (-1, 1):
            slab_side(bm, prof, *sorted((s * W2, s * (W2 - 0.004))))
        bx(bm, -W2 + 0.0035, W2 - 0.0035, 0.0, 0.004, -D2, D2)
        bx(bm, -W2 + 0.0035, W2 - 0.0035, 0.0, 0.32, -D2, -D2 + 0.004)
        bx(bm, -W2 + 0.0035, W2 - 0.0035, 0.0, FH, D2 - 0.004, D2)
    parts.append(part(shell, 0.0015, 1))

    def papers(bm):
        for i, (dx, up, z0) in enumerate(((-0.03, 0.008, -0.128), (0.0, 0.013, -0.126), (0.03, 0.005, -0.127))):
            sl = (0.32 - FH) / (-0.07 - D2)
            pts = [(z0, 0.006), (D2 - 0.012, 0.006), (D2 - 0.012, FH + up + sl * (D2 - 0.012 - D2)), (-0.08, 0.32 + up - 0.004), (z0, 0.32 + up - 0.01)]
            slab_side(bm, pts, dx - 0.0012, dx + 0.0012, "Paper")
        bx(bm, -0.035, 0.035, 0.04, 0.08, D2, D2 + 0.0015, "Paper")    # 앞 이름표
    parts.append(part(papers, 0.0, 1))
    return make_object("FileBox", parts)


# ====================================================================
# 5. PaperPile (500 이하)
# ====================================================================
def build_paper_pile():
    import random
    rnd = random.Random(11)
    parts = []

    def pile(bm):
        y = 0.0
        layers = [0.011, 0.009, 0.012, 0.01, 0.008, 0.011, 0.01, 0.012]
        for i, th in enumerate(layers):
            dx, dz, a = rnd.uniform(-0.006, 0.006), rnd.uniform(-0.006, 0.006), rnd.uniform(-2.0, 2.0)
            slot = "Accent" if i == 3 else ("Dark" if i == 6 else "Paper")
            w, d = (0.302, 0.214) if slot != "Paper" else (0.292, 0.205)
            box(bm, w, th, d, T(dx, y + th / 2, dz) @ RY(a), slot)
            y += th
        box(bm, 0.292, 0.003, 0.205, T(0.008, y + 0.0015, 0.004) @ RY(5.0), "Paper")    # 맨 위 비뚤어진 한 장
    parts.append(part(pile, 0.0012, 1))
    return make_object("PaperPile", parts)


# ====================================================================
# 6. Desk
# ====================================================================
def build_desk():
    W, H, D, TT = 1.40, 0.74, 0.70, 0.03
    parts = []

    def top(bm):
        slab_plan(bm, rrect_pts(W, D, 0.06, 6, 0.0, D / 2), H - TT, H, "Accent")
    parts.append(part(top, 0.009, 3))

    def sides(bm):
        for s in (-1, 1):
            x0, x1 = sorted((s * (W / 2 - 0.02), s * (W / 2 - 0.05)))
            slab_side(bm, rrect_pts(D - 0.06, H - TT + 0.04, 0.05, 5, 0.02 + (D - 0.06) / 2, (H - TT - 0.04) / 2), x0, x1)
        bx(bm, -W / 2 + 0.05, W / 2 - 0.05, 0.30, H - TT, 0.03, 0.05)              # 뒤 가림판
    def sides_cut(bm):
        bx(bm, -W, W, -0.1, 0.0, -0.1, D)                                           # 둥근 아래 모서리를 바닥에서 자름
    parts.append(part(sides, 0.006, 2, cut=sides_cut, cut_first=True))

    def drawer(bm):
        bx(bm, 0.16, W / 2 - 0.05, 0.56, H - TT, 0.05, D - 0.07)
        bx(bm, 0.165, W / 2 - 0.055, 0.565, H - TT - 0.008, D - 0.07, D - 0.05)
    def drawer_cut(bm):
        bx(bm, 0.30, 0.52, 0.62, 0.636, D - 0.056, D - 0.04)                        # 손잡이 홈
    parts.append(part(drawer, 0.005, 2, cut=drawer_cut))

    def bits(bm):
        bx(bm, 0.30, 0.52, 0.623, 0.627, D - 0.058, D - 0.054, "Dark")
        for s in (-1, 1):
            for z in (0.06, D - 0.06):
                bx(bm, s * (W / 2 - 0.035) - 0.012, s * (W / 2 - 0.035) + 0.012, 0.0, 0.01, z - 0.02, z + 0.02, "Dark")
    parts.append(part(bits, 0.0, 1))
    root = make_object("Desk", parts)
    make_empty("Top", (0.0, H, D / 2), I4, root)
    return root


# ====================================================================
# 7. Chair
# ====================================================================
def build_chair():
    parts = []

    def base(bm):
        cyl(bm, 0.055, 0.05, 16, T(0, 0.105, 0), "Body", 'Y')
        for k in range(5):
            a = math.radians(90 + 72 * k)
            c, s_ = math.cos(a), -math.sin(a)
            beam(bm, (0.04 * c, 0.105, 0.04 * s_), (0.296 * c, 0.078, 0.296 * s_), 0.045, 0.028)
            cyl(bm, 0.02, 0.03, 8, T(0.304 * c, 0.07, 0.304 * s_), "Body", 'Y')
    parts.append(part(base, 0.006, 1))

    def wheels(bm):
        for k in range(5):
            a = math.radians(90 + 72 * k)
            c, s_ = math.cos(a), -math.sin(a)
            yaw = 90 + 72 * k
            cyl(bm, 0.03, 0.024, 8, T(0.316 * c, 0.03, 0.316 * s_) @ RY(yaw), "Dark", 'X', rot=22.5)
            bx(bm, -0.016, 0.016, 0.045, 0.062, -0.014, 0.014, "Body", T(0.304 * c, 0.0, 0.304 * s_) @ RY(yaw))
    parts.append(part(wheels, 0.004, 1))

    def column(bm):
        cyl(bm, 0.03, 0.15, 12, T(0, 0.205, 0), "Dark", 'Y')
        cyl(bm, 0.021, 0.16, 12, T(0, 0.34, 0), "Trim", 'Y')
        bx(bm, -0.11, 0.11, 0.405, 0.44, -0.12, 0.10, "Body")
        beam(bm, (0, 0.42, -0.10), (0, 0.47, -0.25), 0.05, 0.022)       # 등받이 지지대
        beam(bm, (0, 0.46, -0.247), (0, 0.66, -0.262), 0.05, 0.022)
    parts.append(part(column, 0.005, 2))

    def seat(bm):
        slab_plan(bm, rrect_pts(0.49, 0.46, 0.09, 4, 0.0, 0.0), 0.465, 0.52, "Dark")
    parts.append(part(seat, 0.02, 2))

    def seat_shell(bm):     # 방석 밑 밝은 받침 껍데기(어두운 방에서 윤곽)
        slab_plan(bm, rrect_pts(0.50, 0.47, 0.09, 4, 0.0, 0.0), 0.44, 0.47, "Body")
    parts.append(part(seat_shell, 0.008, 1))

    def back(bm):
        prism(bm, rrect_pts(0.46, 0.36, 0.08, 4, 0.0, 0.0), -0.018, 0.018, slot="Dark")
        bisect_x(bm, (-0.15, -0.075, 0.0, 0.075, 0.15))
        R = RX(-9.0)
        for v in bm.verts:
            v.co.z += 0.95 * v.co.x * v.co.x
            v.co = (R @ v.co.to_4d()).to_3d() + Vector((0.0, 0.765, -0.275))
    parts.append(part(back, 0.012, 2))
    return make_object("Chair", parts)


# ====================================================================
# 8. MonitorOff
# ====================================================================
def build_monitor():
    PW, PH, PD = 0.56, 0.33, 0.022
    PY, PZ = 0.42 - PH / 2, 0.01
    parts = []

    def panel(bm):
        box_recess(bm, PW, PH, PD, (0.0, 0.012, PW - 0.016, PH - 0.032, 0.002, "Screen"), T(0, PY, PZ))
        slab_side(bm, rrect_pts(0.035, 0.20, 0.012, 3, PZ - PD / 2 - 0.016, PY - 0.01), -0.15, 0.15)   # 뒤 혹
    parts.append(part(panel, 0.004, 2))

    def stand(bm):
        slab_plan(bm, rrect_pts(0.24, 0.18, 0.04, 5, 0.0, 0.0), 0.0, 0.012)
        beam(bm, (0, 0.008, -0.035), (0, PY - 0.02, PZ - PD / 2 - 0.03), 0.06, 0.018)
    parts.append(part(stand, 0.004, 2))

    def logo(bm):
        bx(bm, -0.015, 0.015, PY - PH / 2 + 0.006, PY - PH / 2 + 0.012, PZ + PD / 2, PZ + PD / 2 + 0.001, "Trim")
        cyl(bm, 0.003, 0.002, 8, T(PW / 2 - 0.02, PY - PH / 2 + 0.009, PZ + PD / 2 + 0.0005), "Emissive", 'Z')
    parts.append(part(logo, 0.0, 1))
    return make_object("MonitorOff", parts)


# ====================================================================
# 9. Keyboard (500 이하)
# ====================================================================
def build_keyboard():
    parts = []

    def base(bm):
        slab_plan(bm, rrect_pts(0.44, 0.14, 0.012, 3, 0.0, 0.0), 0.0, 0.019, "Body")
    parts.append(part(base, 0.003, 1))

    def keys(bm):
        rows = [(0.050, ((-0.205, -0.09), (-0.085, 0.10), (0.11, 0.205))),
                (0.028, ((-0.205, -0.13), (-0.125, 0.13), (0.14, 0.205))),
                (0.006, ((-0.205, -0.15), (-0.145, 0.13), (0.14, 0.205))),
                (-0.016, ((-0.205, -0.16), (-0.155, 0.13), (0.14, 0.205))),
                (-0.040, ((-0.205, -0.10), (-0.095, 0.06), (0.065, 0.13), (0.14, 0.205)))]
        for z, segs in rows:
            for x0, x1 in segs:
                bx(bm, x0, x1, 0.017, 0.027, z - 0.0085, z + 0.0085, "Dark")
        bx(bm, -0.205, -0.10, 0.017, 0.026, 0.062, 0.068, "Dark")     # 맨 위 기능키 줄(얇게)
    parts.append(part(keys, 0.0, 1))
    return make_object("Keyboard", parts)


# ====================================================================
# 10. Bin (500 이하)
# ====================================================================
def build_bin():
    parts = []
    n = 20

    def shell(bm):
        def loop(r, y):
            return [bm.verts.new((r * math.cos(2 * math.pi * k / n), y, -r * math.sin(2 * math.pi * k / n))) for k in range(n)]
        ob, ot, it, ib = loop(0.128, 0.0), loop(0.146, 0.366), loop(0.140, 0.366), loop(0.123, 0.01)
        f = [bm.faces.new(list(reversed(ob)))]
        for A, B in ((ob, ot), (ot, it), (it, ib)):
            for k in range(n):
                f.append(bm.faces.new((A[k], A[(k + 1) % n], B[(k + 1) % n], B[k])))
        f.append(bm.faces.new(ib))
        set_slot(f, "Dark")
    parts.append(part(shell, 0.0, 1))

    def rim(bm):
        torus(bm, 0.146, 0.0075, n, 6, T(0, 0.368, 0), "Body")
    parts.append(part(rim, 0.0, 1))
    return make_object("Bin", parts)


# ====================================================================
# 11. Intercom (500 이하)
# ====================================================================
def build_intercom():
    parts = []

    def body(bm):
        prism(bm, rrect_pts(0.24, 0.36, 0.035, 4), 0.0, 0.01, slot="Dark")
        prism(bm, rrect_pts(0.22, 0.34, 0.03, 4), 0.01, 0.068, slot="Body")
    parts.append(part(body, 0.004, 1))

    def face(bm):
        bx(bm, -0.075, 0.075, 0.055, 0.145, 0.066, 0.0695, "Screen")        # 작은 화면
        for r in range(2):
            for c in range(3):
                x, y = -0.06 + c * 0.06, -0.025 - r * 0.05
                bx(bm, x - 0.02, x + 0.02, y - 0.016, y + 0.016, 0.066, 0.075, "Trim")
        for i in range(4):
            bx(bm, -0.04 + i * 0.027 - 0.008, -0.04 + i * 0.027 + 0.008, -0.142, -0.136, 0.066, 0.0692, "Dark")   # 송화 구멍
        bx(bm, -0.075, -0.03, 0.155, 0.162, 0.066, 0.0685, "Warn")
    parts.append(part(face, 0.0, 1))
    root = make_object("Intercom", parts)

    def led(bm):
        cyl(bm, 0.006, 0.006, 8, T(0.07, 0.158, 0.069), "Emissive", 'Z')
    make_object("Led", [part(led, 0.0, 1)], pivot=(0.07, 0.158, 0.068), parent=root)
    return root


# ====================================================================
# 12. Locker
# ====================================================================
def build_locker():
    W2, H, D = 0.45, 1.90, 0.452      # 문 면 깊이. 손잡이까지 0.48
    parts = []

    LR = 0.07     # 위 모서리 반지름(선반 띠와 같은 말투)

    def body(bm):
        pts = [(-W2, 0.06), (W2, 0.06)] + arc_pts(LR, W2 - LR, H - LR, 0, 90, 6) + arc_pts(LR, -W2 + LR, H - LR, 90, 180, 6)
        prism(bm, pts, 0.0, D - 0.012)
        bx(bm, -W2 + 0.02, W2 - 0.02, 0.0, 0.06, 0.02, D - 0.05, "Dark")
    parts.append(part(body, 0.012, 3))

    def doors(bm):
        for s in (-1, 1):
            x0, x1 = sorted((s * 0.0035, s * (W2 - 0.012)))
            bx(bm, x0, x1, 0.08, H - 0.035, D - 0.014, D)
    def door_cut(bm):
        for s in (-1, 1):
            for y0 in (0.16, 1.60):
                for i in range(6):
                    y = y0 + i * 0.03
                    bx(bm, *sorted((s * 0.09, s * 0.36)), y, y + 0.012, D - 0.03, D + 0.01)
    parts.append(part(doors, 0.006, 2, cut=door_cut))

    def detail(bm):
        for s in (-1, 1):
            for y0 in (0.16, 1.60):
                bx(bm, *sorted((s * 0.085, s * 0.365)), y0 - 0.01, y0 + 0.18, D - 0.03, D - 0.026, "Dark")
            x = s * 0.045
            for y in (0.92, 1.10):
                bx(bm, x - 0.01, x + 0.01, y - 0.012, y + 0.012, D, D + 0.025, "Trim")
            bx(bm, x - 0.009, x + 0.009, 0.9, 1.12, D + 0.016, D + 0.03, "Trim")
            bx(bm, *sorted((s * 0.12, s * 0.30)), 1.42, 1.48, D, D + 0.002, "Trim")     # 이름표 테
            bx(bm, *sorted((s * 0.125, s * 0.295)), 1.425, 1.475, D + 0.001, D + 0.003, "Paper")
            cyl(bm, 0.01, 0.006, 8, T(s * 0.20, 1.02, D + 0.003), "Trim", 'Z')         # 열쇠 구멍 테
    parts.append(part(detail, 0.002, 1))
    return make_object("Locker", parts)


# ====================================================================
# 13. Cart
# ====================================================================
def build_cart():
    parts = []
    PX, PZ = 0.34, 0.20

    def frame(bm):
        for sx in (-1, 1):
            for sz in (-1, 1):
                top = 0.86 if sx < 0 else 0.70
                cyl(bm, 0.014, top - 0.10, 8, T(sx * PX, 0.10 + (top - 0.10) / 2, sz * PZ), "Trim", 'Y')
        cyl(bm, 0.015, 2 * PZ, 10, T(-PX, 0.885, 0), "Trim", 'Z')                   # 손잡이
        for sz in (-1, 1):
            rod(bm, (-PX, 0.86, sz * PZ), (-PX, 0.885, sz * (PZ - 0.0)), 0.015, 8, "Trim")
            cyl(bm, 0.018, 0.012, 8, T(-PX, 0.885, sz * (PZ - 0.06)), "Dark", 'Z')
        cyl(bm, 0.022, 0.13, 10, T(-PX, 0.885, 0), "Dark", 'Z')                     # 손잡이 고무
    parts.append(part(frame, 0.0, 1))

    def trays(bm):
        for y in (0.16, 0.62):
            slab_plan(bm, rrect_pts(0.78, 0.48, 0.05, 3), y, y + 0.022)
            for s in (-1, 1):                                                          # 턱
                bx(bm, -0.37, 0.37, y + 0.02, y + 0.045, s * 0.225 - 0.006, s * 0.225 + 0.006)
                bx(bm, s * 0.375 - 0.006, s * 0.375 + 0.006, y + 0.02, y + 0.045, -0.2, 0.2)
    parts.append(part(trays, 0.005, 2))

    def wheels(bm):
        for sx in (-1, 1):
            for sz in (-1, 1):
                x, z = sx * PX, sz * PZ
                cyl(bm, 0.045, 0.028, 12, T(x, 0.045, z + 0.012 * sz), "Dark", 'X')
                bx(bm, x - 0.02, x + 0.02, 0.06, 0.10, z - 0.004 * 0 - 0.02, z + 0.02, "Body")
    parts.append(part(wheels, 0.003, 1))

    def box_(bm):
        bx(bm, -0.24, 0.16, 0.182, 0.38, -0.17, 0.17)
        bx(bm, -0.24, 0.16, 0.37, 0.38, -0.0015, 0.0015, "Dark")
    parts.append(part(box_, 0.005, 2))

    def label(bm):
        bx(bm, -0.16, -0.02, 0.24, 0.31, 0.17, 0.1715, "Paper")
        bx(bm, -0.16, -0.06, 0.29, 0.30, 0.1712, 0.1718, "Warn")
    parts.append(part(label, 0.0, 1))
    return make_object("Cart", parts)


# ====================================================================
# 14. NoticeBoard
# ====================================================================
def build_notice_board():
    W, H = 1.20, 0.80
    parts = []

    def frame(bm):
        rect_ring(bm, W, H, W - 0.05, H - 0.05, 0.0, 0.032, T(0, 0, 0), "Trim")
        bx(bm, -W / 2 + 0.02, W / 2 - 0.02, -H / 2 + 0.02, H / 2 - 0.02, 0.0, 0.016, "Dark")
        bx(bm, -0.3, 0.3, -H / 2 - 0.0, -H / 2 + 0.025, 0.02, 0.04, "Trim")           # 아래 받침 턱
    parts.append(part(frame, 0.005, 2))

    sheets = [(-0.44, 0.17, 0.16, 0.22, -4), (-0.24, 0.19, 0.16, 0.22, 3), (-0.05, 0.13, 0.21, 0.15, -2),
              (0.20, 0.18, 0.16, 0.22, 5), (0.42, 0.10, 0.16, 0.22, -3), (-0.40, -0.15, 0.21, 0.15, 2),
              (-0.12, -0.14, 0.16, 0.22, -6), (0.15, -0.16, 0.21, 0.15, 4)]

    def papers(bm):
        for i, (x, y, w, h, a) in enumerate(sheets):
            M = T(x, y, 0.0165 + 0.0006 * i) @ RZ(a)
            bx(bm, -w / 2, w / 2, -h / 2, h / 2, 0.0, 0.0008, "Paper", M)
            for j in range(4 if h > w else 3):           # 글줄 자리
                bx(bm, -w / 2 + 0.02, w / 2 - 0.02 - 0.02 * (j % 2), h / 2 - 0.05 - j * 0.03, h / 2 - 0.044 - j * 0.03, 0.0008, 0.0011, "Body", M)
            if i == 3:
                bx(bm, -w / 2, w / 2, h / 2 - 0.03, h / 2, 0.0008, 0.0012, "Warn", M)
            cyl(bm, 0.006, 0.008, 6, M @ T(0, h / 2 - 0.015, 0.004), "Warn" if i % 3 else "Trim", 'Z')   # 압정
    parts.append(part(papers, 0.0, 1))
    return make_object("NoticeBoard", parts)


# ====================================================================
MODELS = [
    ("ShelfLow", build_shelf_low),
    ("ShelfTall", build_shelf_tall),
    ("BinderRow", build_binder_row),
    ("FileBox", build_file_box),
    ("PaperPile", build_paper_pile),
    ("Desk", build_desk),
    ("Chair", build_chair),
    ("MonitorOff", build_monitor),
    ("Keyboard", build_keyboard),
    ("Bin", build_bin),
    ("Intercom", build_intercom),
    ("Locker", build_locker),
    ("Cart", build_cart),
    ("NoticeBoard", build_notice_board),
]
SMALL = {"FileBox", "PaperPile", "Keyboard", "Bin", "Intercom"}
CONTRACT = {   # 폭 x 높이 x 깊이
    "ShelfLow": (1.80, 0.92, 0.42), "ShelfTall": (0.92, 2.05, 0.42), "BinderRow": (0.46, 0.33, 0.29),
    "FileBox": (0.11, 0.32, 0.27), "PaperPile": (0.32, 0.09, 0.23), "Desk": (1.40, 0.74, 0.70),
    "Chair": (0.62, 0.95, 0.62), "MonitorOff": (0.56, 0.42, 0.18), "Keyboard": (0.44, 0.03, 0.14),
    "Bin": (0.30, 0.38, 0.30), "Intercom": (0.24, 0.36, 0.07), "Locker": (0.90, 1.90, 0.48),
    "Cart": (0.80, 0.90, 0.50), "NoticeBoard": (1.20, 0.80, 0.04),
}
INFO = {
    "ShelfLow": ("둥근 모서리 낮은 선반 3칸x2단. 옆판-윗판이 반지름 0.16 띠로 이어지고(두께 0.03, 앞뒤 모서리 둥글림), 선반판·칸막이·뒤판(띠 안쪽 곡선을 따름), 들어간 Dark 걸레받이.",
                 "바닥의 뒤쪽 가운데(뒷면이 벽, z 0..0.42)", "Slot_01~06 = 칸 바닥 가운데(앞에서 볼 때 왼쪽부터, 아래 단 먼저). 칸 안쪽 0.565 x 0.39 x 0.405. 바깥 두 칸의 위 바깥 구석은 띠 곡선(안쪽 반지름 0.13)이 들어온다. Top = 윗면 가운데."),
    "ShelfTall": ("높은 선반 1칸x5단. 같은 띠(반지름 0.17), 선반판 넷, 뒤판, 걸레받이.",
                  "바닥의 뒤쪽 가운데(뒷면이 벽, z 0..0.42)", "Slot_01~05 = 칸 바닥 가운데(아래부터). 칸 안쪽 0.86 x 0.367 x 0.405. Top = 윗면 가운데."),
    "BinderRow": ("바인더 여섯 권(두께 0.06, 높이 0.32, 깊이 0.28). 넷은 서 있고 둘은 17도 기울어 기댐. Accent 넷, Dark 둘. 등에 Paper 라벨 칸과 Trim 테, Dark 손가락 구멍, 뒤 열린 쪽에 종이 묶음.",
                  "밑면 가운데", "등(라벨)이 +Z. 기울어진 두 권(17도)은 오른쪽 아래 모서리가 1.8cm 들린다."),
    "FileBox": ("잡지꽂이형 파일 상자. 앞 높이 0.11 에서 뒤 0.32 로 비스듬히 잘림, 판 두께 4mm, 안에 종이 세 장이 0.5~1.3cm 튀어나옴, 앞 이름표.",
                "밑면 가운데", "잘린 쪽(낮은 쪽)이 +Z."),
    "PaperPile": ("종이 더미 여덟 묶음(한 묶음은 Accent 표지, 한 묶음은 Dark 표지), 묶음마다 ±6mm·±2도 어긋남, 맨 위 한 장 5도 비뚤게.",
                  "밑면 가운데", "어긋남은 고정 시드라 매번 같다."),
    "Desk": ("책상. Accent 상판(모서리 반지름 0.06, 두께 0.03, 가장자리 둥글림), 앞 위 모서리가 둥근 옆판 둘, 뒤 가림판, 오른쪽(앞에서 볼 때) 서랍 한 단과 손잡이 홈, 발 받침.",
             "바닥의 뒤쪽 가운데(뒷면이 벽, z 0..0.70)", "Top = 상판 윗면 가운데 (0, 0.74, 0.35)."),
    "Chair": ("사무 의자. 다섯 발 받침과 바퀴, 기둥(Trim), 좌판(반지름 0.09 둥근 방석), 가로로 굽고 9도 젖힌 등받이, 지지대.",
              "바닥 가운데", "+Z = 앉은 사람이 보는 쪽(등받이는 -Z)."),
    "MonitorOff": ("꺼진 모니터. 패널 0.56x0.33x0.022(테 8mm, 아래 테 넓게), 화면 Screen, 뒤 혹, 둥근 받침과 목, 아래 테 로고·작은 전원등(Emissive).",
                   "밑면 가운데", "화면이 +Z."),
    "Keyboard": ("키보드. 둥근 모서리 바탕, 키 줄 다섯(줄마다 3~4 덩어리로 끊긴 요철)과 기능키 줄.",
                 "밑면 가운데", "사람 쪽이 +Z."),
    "Bin": ("원통 휴지통(아래 반지름 0.128 → 위 0.146, 벽 두께 6mm, 속 바닥), 위에 말린 테(고리).",
            "바닥 가운데", "-"),
    "Intercom": ("벽 인터폰. Dark 바탕판 위 둥근 모서리 몸통, 작은 화면(Screen), 버튼 2x3(Trim), 송화 구멍, Warn 띠.",
                 "벽면 가운데(z 0..0.07)", "자식 Led(Emissive), 원점 = 몸통 앞면 위."),
    "Locker": ("두 짝 사물함. 몸통 모서리 반지름 14mm, 들어간 받침, 문마다 위아래 통풍 슬릿(뒤 Dark), 손잡이, 이름표 칸(Paper, Trim 테), 열쇠 구멍.",
               "바닥의 뒤쪽 가운데(뒷면이 벽, z 0..0.48)", "-"),
    "Cart": ("2단 손수레. 관 기둥 넷(손잡이 쪽만 높음), 둥근 판 두 단과 턱, 고무 감은 손잡이, 바퀴 넷, 아랫단 상자(Paper 표지에 Warn 줄).",
             "바닥 가운데", "손잡이가 앞에서 볼 때 왼쪽(Unity +X)."),
    "NoticeBoard": ("벽 게시판. Trim 테, Dark 판, 종이 여덟 장이 ±6도 비뚤게(글줄 자리, 한 장은 Warn 띠), 압정, 아래 받침 턱.",
                    "벽면 가운데(z 0..0.04)", "-"),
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
# 조합 그림: 5 x 4 x 2.7 임시 방의 한 구석 (Unity 좌표, 원점 = 앞 왼쪽 바닥 모서리)
# ====================================================================
OF_W, OF_D, OF_H = 5.0, 4.0, 2.7
FILL = {   # 칸 채우기: (모델, Unity 로컬 x, y, z, yaw)
    "binders": [("BinderRow", 0.04, 0, 0.0, 0)],
    "files3": [("FileBox", -0.13, 0, 0.0, 2), ("FileBox", -0.01, 0, 0.0, -1), ("FileBox", 0.11, 0, 0.0, 3)],
    "files2pile": [("FileBox", 0.22, 0, 0.0, 0), ("FileBox", 0.10, 0, 0.0, 2), ("PaperPile", -0.115, 0, 0.02, -3)],
    "pile2": [("PaperPile", 0.0, 0, 0.01, 2), ("PaperPile", -0.01, 0.09, 0.0, -7)],
    "binders_files": [("BinderRow", 0.18, 0, 0.0, 0), ("FileBox", -0.15, 0, 0.0, 1), ("FileBox", -0.27, 0, 0.0, -2)],
    "files_pile_wide": [("FileBox", 0.33, 0, 0, 0), ("FileBox", 0.21, 0, 0, 3), ("FileBox", 0.09, 0, 0, -1), ("PaperPile", -0.2, 0, 0.02, 4)],
    "empty": [],
}
SHELVES = [   # (모델, Unity 위치, yaw, 칸 내용)
    ("ShelfTall", (0.56, 0.0, OF_D), 180, ["pile2", "binders_files", "files_pile_wide", "binders_files", "empty"]),
    ("ShelfLow", (1.98, 0.0, OF_D), 180, ["binders", "files3", "pile2", "files2pile", "empty", "binders"]),
    ("ShelfLow", (3.84, 0.0, OF_D), 180, ["files3", "binders", "files2pile", "binders", "pile2", "empty"]),
]
DESK_Z = 1.55


def office_plan():
    P = []
    P.append(("Desk", (0.0, 0.0, DESK_Z), (0, 90, 0), "왼쪽 벽"))
    P.append(("Chair", (0.98, 0.0, DESK_Z + 0.08), (0, -72, 0), "책상 앞, 조금 돌아감"))
    P.append(("Bin", (0.22, 0.0, DESK_Z - 0.92), (0, 0, 0), "책상 왼쪽 끝 옆"))
    P.append(("NoticeBoard", (0.0, 1.45, DESK_Z), (0, 90, 0), "책상 위 벽"))
    P.append(("Intercom", (0.0, 1.35, 2.62), (0, 90, 0), "책상과 사물함 사이 벽"))
    P.append(("Locker", (0.0, 0.0, 3.05), (0, 90, 0), "왼쪽 벽 안쪽 구석"))
    P.append(("Cart", (1.08, 0.0, 3.22), (0, 8, 0), "안쪽 왼쪽 구석, 사물함 옆·높은 선반 앞"))
    # 책상 위 (Desk Top = 벽에서 0.35, 높이 0.74)
    P.append(("MonitorOff", (0.20, 0.74, DESK_Z + 0.05), (0, 90, 0), "책상 위, 벽 쪽"))
    P.append(("Keyboard", (0.48, 0.74, DESK_Z + 0.02), (0, 92, 0), "책상 위"))
    P.append(("PaperPile", (0.30, 0.74, DESK_Z - 0.48), (0, 98, 0), "책상 위 왼쪽"))
    P.append(("PaperPile", (0.31, 0.83, DESK_Z - 0.47), (0, 84, 0), "그 위"))
    P.append(("PaperPile", (1.12, 0.665, 3.22), (0, 14, 0), "손수레 윗단"))
    return P


def render_office(path, dark):
    wipe()
    room_mats()
    lib = Lib()
    for name, _ in MODELS:
        lib.load(name, os.path.join(FBX_DIR, f"{name}.fbx"))
    g = RoomGeo()
    g.aabb("_Floor", (-0.1, -0.1, -0.1), (OF_W + 0.1, 0.0, OF_D + 0.1))
    g.aabb("_Ceil", (-0.1, OF_H, -0.1), (OF_W + 0.1, OF_H + 0.1, OF_D + 0.1))
    for lo, hi in (((-0.1, 0.0, OF_D), (OF_W + 0.1, OF_H, OF_D + 0.1)), ((-0.1, 0.0, -0.1), (0.0, OF_H, OF_D + 0.1)),
                   ((OF_W, 0.0, -0.1), (OF_W + 0.1, OF_H, OF_D + 0.1))):
        g.aabb("_Wall", lo, (hi[0], 1.85, hi[2]))
        g.aabb("_WallTop", (lo[0], 1.85, lo[2]), hi)
    g.aabb("_Base", (0.0, 0.0, OF_D - 0.012), (OF_W, 0.08, OF_D))
    g.aabb("_Base", (0.0, 0.0, 0.0), (0.012, 0.08, OF_D))
    if not dark:
        for x in (1.5, 3.5):
            g.aabb("_Tube", (x - 0.6, OF_H - 0.02, 2.2), (x + 0.6, OF_H, 2.5))
    g.build("_Room")
    for name, pos, eul, note in office_plan():
        lib.place(name, pos, eul)
    bpy.context.view_layer.update()
    for name, pos, yaw, fill in SHELVES:
        objs = lib.place(name, pos, (0, yaw, 0))
        bpy.context.view_layer.update()
        R = u_rot(0, yaw)
        for k, kind in enumerate(fill):
            sp = QM3.transposed() @ objs[f"Slot_{k + 1:02d}"].matrix_world.translation
            for item, lx, ly, lz, iy in FILL[kind]:
                lib.place(item, tuple(sp + R @ Vector((lx, ly, lz))), (0, yaw + iy, 0))
    if dark:
        add_light('AREA', (2.5, OF_H - 0.05, 2.3), 22, (1.2, 0.3), color=(0.8, 0.88, 1.0))
        add_light('AREA', (2.5, OF_H - 0.02, 2.0), 3, (4.5, 3.5), color=(0.6, 0.7, 1.0))
    else:
        for x in (1.5, 3.5):
            add_light('AREA', (x, OF_H - 0.05, 2.35), 110, (1.2, 0.3), color=(0.9, 0.95, 1.0))
        add_light('AREA', (2.5, OF_H - 0.02, 2.0), 25, (4.5, 3.5), color=(0.8, 0.86, 1.0))
    cam = room_camera((4.45, 1.55, 0.25), 9.0)
    R = u_rot(9.0, -48.0)
    f = QM3 @ (R @ Vector((0, 0, 1)))
    up = QM3 @ (R @ Vector((0, 1, 0)))
    cam.matrix_world = T(*cam.matrix_world.translation) @ Matrix((f.cross(up), up, -f)).transposed().to_4x4()
    setup_eevee(path)
    bpy.ops.render.render(write_still=True)


def write_readme(results):
    L = []
    L.append("# 사무 소품 14종 - Blender 스크립트로 생성\n")
    L.append("다시 만들기: `/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_office.py`  ")
    L.append("결과: `fbx/<이름>.fbx`, `renders/<이름>.png`, 조합 그림 `renders/_office.png`·`_office_dark.png`, 이 README. 아래 표는 매번 FBX 를 다시 불러와 잰 값이다.\n")
    L.append("## 공통\n")
    L.append("- 세트 소품(`../set/`)과 같은 FBX 규칙: 미터, Unity 에서 +Y 위·로컬 +Z 앞, 메쉬는 회전 0·스케일 1. 손자 오브젝트 축 버그를 고친 내보내기 함수를 그대로 쓴다.")
    L.append("- 원점: 벽에 붙여 바닥에 놓는 것(ShelfLow·ShelfTall·Desk·Locker)은 바닥의 뒤쪽 가운데(z 0 = 벽), 벽에 거는 것(Intercom·NoticeBoard)은 벽면 가운데, 다른 것 위에 놓는 것은 밑면 가운데, Chair·Bin·Cart 는 바닥 가운데.")
    L.append("- 재질 슬롯: Body / Trim / Dark / Emissive / Glass / Screen / Warn / Accent(남색 #2B3A5C) / Paper(따뜻한 흰색 #D9D6CC). 모델마다 쓰는 슬롯만 달려 있다. 텍스처 없음, UV 는 Smart UV(66도).")
    L.append("- 눈에 띄는 모서리는 모두 둥글림(큰 판 9~14mm 2~3단, 작은 것 1~6mm). 가중 노멀(면적). Unity 임포트에서 Normals = Import.")
    L.append("- 크기는 가로(x) x 높이(y) x 깊이(z), Unity 좌표(x 부호만 뒤집음). '앞에서 볼 때 왼쪽' = Unity +X.\n")
    L.append("## 한눈에 (계약과 차이)\n")
    L.append("| 모델 | 잰 크기 | 계약 | 최대 차이 | 원점 | 자식 / 빈 오브젝트 | 삼각형 |")
    L.append("|---|---|---|---|---|---|---|")
    for r in results:
        size = tuple(round(r["hi"][i] - r["lo"][i], 3) for i in range(3))
        c = CONTRACT[r["name"]]
        diff = max(abs(size[i] - c[i]) for i in range(3))
        kids = ", ".join(row["name"] for row in r["rows"] if row["parent"] != "-") or "-"
        lim = 500 if r["name"] in SMALL else 2500
        L.append(f"| {r['name']} | {size[0]:.3f} x {size[1]:.3f} x {size[2]:.3f} | {c[0]:.2f} x {c[1]:.2f} x {c[2]:.2f} | {diff * 100:.1f} cm | {INFO[r['name']][1]} | {kids} | {r['tris']} / {lim} |")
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
    L.append("## 조합 그림 배치(참고)\n")
    L.append(f"방 {OF_W:g}(x) x {OF_D:g}(z) x {OF_H:g}. 원점 = 앞 왼쪽 바닥 모서리, 먼 벽 z={OF_D:g}, 왼쪽 벽 x=0. Unity 좌표, Euler 는 Inspector 값. "
             "선반 칸 안 물건은 `Slot_*` 위치 + 선반 회전으로 돌린 로컬 치우침(x, y, z)에 놓았다.\n")
    L.append("| 모델 | 위치 | 회전 | 메모 |")
    L.append("|---|---|---|---|")
    for name, pos, yaw, fill in SHELVES:
        L.append(f"| {name} | ({pos[0]:.2f}, {pos[1]:.2f}, {pos[2]:.2f}) | (0, {yaw}, 0) | 칸(Slot_01 부터): {', '.join(fill)} |")
    for name, pos, eul, note in office_plan():
        L.append(f"| {name} | ({pos[0]:.2f}, {pos[1]:.2f}, {pos[2]:.2f}) | ({eul[0]:g}, {eul[1]:g}, {eul[2]:g}) | {note} |")
    L.append("\n칸 채우기 묶음(로컬 x, y, z, 추가 yaw): " + "; ".join(
        f"{k} = " + (", ".join(f"{m}({x:+.2f},{y:.2f},{z:.2f},{a:+d})" for m, x, y, z, a in v) or "비움") for k, v in FILL.items()) + "\n")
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
            print(f"[office] {name}: {n} tris, objects {[o.name for o in family(root)]}")
            cam = setup_render()
            render(root, cam, os.path.join(RENDER_DIR, f"{name}.png"))
        print(f"[office] broken parts: {len(BROKEN)}")
    if only:
        return
    render_office(os.path.join(RENDER_DIR, "_office.png"), False)
    render_office(os.path.join(RENDER_DIR, "_office_dark.png"), True)
    if rooms_only:
        return
    results = [verify_one(name) for name, _ in MODELS]
    write_readme(results)
    for r in results:
        lim = 500 if r["name"] in SMALL else 2500
        size = tuple(round(r["hi"][i] - r["lo"][i], 3) for i in range(3))
        bad = [row["name"] for row in r["rows"] if row["type"] == 'MESH' and not row["clean"]]
        print(f"[verify] {r['name']}: tris {r['tris']}/{lim} size {size} contract {CONTRACT[r['name']]} unclean {bad}")


main()
