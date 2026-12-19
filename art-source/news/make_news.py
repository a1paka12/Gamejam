"""
인간 실격 - TV 뉴스 스튜디오 반복 영상 / 정지 그림 생성.

Blender 5.3 (Eevee) 백그라운드 실행:
  B=/Applications/Blender.app/Contents/MacOS/Blender
  $B --background --factory-startup --python make_news.py -- --variant A --still out/still_A.png
  $B --background --factory-startup --python make_news.py -- --variant A --video
  $B --background --factory-startup --python make_news.py -- --variant A --preview 0,96 --res 640

움직임은 전부 frame/192 의 정수배 주파수 사인 곡선이라 0프레임과 192프레임이 같다(반복 이음매 없음).
"""
import bpy, bmesh, sys, os, math, argparse, subprocess, shutil, time
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")
LOOP = 192
FPS = 24

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--variant", default="A", choices=["A", "B"])
ap.add_argument("--anchor", default="none", help="none | primitive | blend:<.blend 경로>")
ap.add_argument("--still", default=None, help="1920x1080 정지 그림 경로(0프레임)")
ap.add_argument("--video", action="store_true")
ap.add_argument("--preview", default=None, help="쉼표로 구분한 프레임 번호, 작은 해상도로")
ap.add_argument("--res", type=int, default=640)
ap.add_argument("--samples", type=int, default=0)
ap.add_argument("--save", default=None)
args = ap.parse_args(argv)
VAR = args.variant

TAU = "(2*pi*frame/192)"

# --------------------------------------------------------------------------
# 기본
# --------------------------------------------------------------------------
scene = bpy.context.scene
for ob in list(bpy.data.objects):
    bpy.data.objects.remove(ob, do_unlink=True)
for m in list(bpy.data.meshes):
    bpy.data.meshes.remove(m)
COL = scene.collection


def srgb(h):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def link(ob):
    COL.objects.link(ob)
    return ob


def mesh_obj(name, bm, mats=()):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    for m in mats:
        me.materials.append(m)
    return link(ob)


def smooth(ob):
    ob.data.shade_smooth()
    return ob


def add_subsurf(ob, lv=2):
    md = ob.modifiers.new("sub", "SUBSURF")
    md.levels = lv
    md.render_levels = lv
    return md


def add_bevel(ob, w, seg=3, harden=True):
    md = ob.modifiers.new("bev", "BEVEL")
    md.width = w
    md.segments = seg
    md.limit_method = "ANGLE"
    md.harden_normals = harden
    return md


def drive(owner, path, expr, index=-1):
    fc = owner.driver_add(path, index) if index >= 0 else owner.driver_add(path)
    fc.driver.type = "SCRIPTED"
    fc.driver.expression = expr
    for m in list(fc.modifiers):
        fc.modifiers.remove(m)
    return fc


def empty(name, loc, parent=None):
    e = bpy.data.objects.new(name, None)
    e.location = loc
    link(e)
    if parent:
        set_parent(e, parent)
    return e


def set_parent(ob, parent):
    bpy.context.view_layer.update()
    mw = ob.matrix_world.copy()
    ob.parent = parent
    ob.matrix_parent_inverse = parent.matrix_world.inverted()
    ob.matrix_world = mw


# --------------------------------------------------------------------------
# 형상 도구
# --------------------------------------------------------------------------
def catmull(rings, step):
    """링 목록(z, rx, ry, n, dy)을 z 방향으로 촘촘히 보간(부드러운 곡면)."""
    out = []
    P = [rings[0]] + list(rings) + [rings[-1]]
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        k = max(1, int(abs(p2[0] - p1[0]) / step))
        for j in range(k):
            t = j / k
            t2, t3 = t * t, t * t * t
            out.append(tuple(
                0.5 * ((2 * p1[c]) + (-p0[c] + p2[c]) * t + (2 * p0[c] - 5 * p1[c] + 4 * p2[c] - p3[c]) * t2
                       + (-p0[c] + 3 * p1[c] - 3 * p2[c] + p3[c]) * t3) for c in range(5)))
    out.append(rings[-1])
    return out


def sup_pt(rx, ry, n, a):
    c, s = math.cos(a), math.sin(a)
    x = rx * math.copysign(abs(c) ** (2 / n), c)
    y = ry * math.copysign(abs(s) ** (2 / n), s)
    return x, y


def lathe(rings, segs=64, cap_bottom=True):
    bm = bmesh.new()
    loops = []
    for (z, rx, ry, n, dy) in rings:
        if rx <= 1e-5:
            loops.append([bm.verts.new((0, dy, z))])
            continue
        loops.append([bm.verts.new((sup_pt(rx, ry, n, 2 * math.pi * i / segs)[0],
                                    sup_pt(rx, ry, n, 2 * math.pi * i / segs)[1] + dy, z)) for i in range(segs)])
    for a, b in zip(loops, loops[1:]):
        if len(a) == 1:
            for i in range(segs):
                bm.faces.new((a[0], b[(i + 1) % segs], b[i]))
        elif len(b) == 1:
            for i in range(segs):
                bm.faces.new((a[i], a[(i + 1) % segs], b[0]))
        else:
            for i in range(segs):
                bm.faces.new((a[i], a[(i + 1) % segs], b[(i + 1) % segs], b[i]))
    if cap_bottom and len(loops[0]) > 1:
        bm.faces.new(list(reversed(loops[0])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def ring_at(dense, z):
    for a, b in zip(dense, dense[1:]):
        if a[0] <= z <= b[0]:
            t = (z - a[0]) / max(1e-9, b[0] - a[0])
            return tuple(a[c] + (b[c] - a[c]) * t for c in range(5))
    return dense[-1] if z > dense[-1][0] else dense[0]


def front_y(dense, x, z):
    _, rx, ry, n, dy = ring_at(dense, z)
    u = min(0.999, abs(x) / max(rx, 1e-6))
    return dy - ry * (1 - u ** n) ** (1 / n)


def conform(dense, rows, cols=8, lift=0.0):
    """몸통 앞면에 붙는 얇은 판. rows=[(z, x_left, x_right)] 아래에서 위로."""
    bm = bmesh.new()
    grid = []
    for (z, xl, xr) in rows:
        line = []
        for j in range(cols + 1):
            x = xl + (xr - xl) * j / cols
            line.append(bm.verts.new((x, front_y(dense, x, z) - lift, z)))
        grid.append(line)
    for a, b in zip(grid, grid[1:]):
        for j in range(cols):
            bm.faces.new((a[j], a[j + 1], b[j + 1], b[j]))
    return bm


def capsule(p0, p1, r0, r1, segs=24, rings=6):
    """p0→p1 축의 둥근 원통(양끝 반구)."""
    p0, p1 = Vector(p0), Vector(p1)
    L = (p1 - p0).length
    rs = []
    for i in range(rings + 1):
        a = math.pi / 2 * i / rings
        rs.append((-r0 * math.cos(a), r0 * math.sin(a)))
    for i in range(1, 6):
        t = i / 6
        rs.append((L * t, r0 + (r1 - r0) * t))
    for i in range(rings + 1):
        a = math.pi / 2 * i / rings
        rs.append((L + r1 * math.sin(a), r1 * math.cos(a)))
    rings_ = [(z, r, r, 2.0, 0.0) for z, r in rs]
    rings_[0] = (rings_[0][0], 0, 0, 2, 0)
    rings_[-1] = (rings_[-1][0], 0, 0, 2, 0)
    bm = lathe(rings_, segs, cap_bottom=False)
    q = Vector((0, 0, 1)).rotation_difference((p1 - p0).normalized())
    M = Matrix.Translation(p0) @ q.to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=M, verts=bm.verts)
    return bm


def rbox(c, size, rot_z=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=size, verts=bm.verts)
    bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(rot_z, 3, "Z"), verts=bm.verts)
    bmesh.ops.translate(bm, vec=c, verts=bm.verts)
    return bm


def arc_sweep(profile, a0, a1, center, segs=96):
    """평면도 호를 따라 (r, z) 단면을 쓸기. 각 a 의 점 = center + (r sin a, -r cos a)."""
    bm = bmesh.new()
    cx, cy = center
    loops = []
    for i in range(segs + 1):
        a = a0 + (a1 - a0) * i / segs
        loops.append([bm.verts.new((cx + r * math.sin(a), cy - r * math.cos(a), z)) for r, z in profile])
    n = len(profile)
    for A, B in zip(loops, loops[1:]):
        for j in range(n):
            bm.faces.new((A[j], A[(j + 1) % n], B[(j + 1) % n], B[j]))
    bm.faces.new(loops[0])
    bm.faces.new(list(reversed(loops[-1])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


# --------------------------------------------------------------------------
# 노드 도구
# --------------------------------------------------------------------------
class NB:
    def __init__(self, mat):
        self.nt = mat.node_tree
        self.nt.nodes.clear()

    def node(self, t, **kw):
        n = self.nt.nodes.new(t)
        for k, v in kw.items():
            setattr(n, k, v)
        return n

    def put(self, sock, v):
        if isinstance(v, bpy.types.NodeSocket):
            self.nt.links.new(v, sock)
        else:
            sock.default_value = v

    def m(self, op, a, b=0.0, c=0.0):
        n = self.node("ShaderNodeMath", operation=op)
        self.put(n.inputs[0], a)
        self.put(n.inputs[1], b)
        self.put(n.inputs[2], c)
        return n.outputs[0]

    def add(self, a, b): return self.m("ADD", a, b)
    def sub(self, a, b): return self.m("SUBTRACT", a, b)
    def mul(self, a, b): return self.m("MULTIPLY", a, b)
    def div(self, a, b): return self.m("DIVIDE", a, b)
    def fract(self, a): return self.m("FRACT", a)
    def floor(self, a): return self.m("FLOOR", a)
    def absv(self, a): return self.m("ABSOLUTE", a)
    def sin(self, a): return self.m("SINE", a)
    def mx(self, a, b): return self.m("MAXIMUM", a, b)
    def mn(self, a, b): return self.m("MINIMUM", a, b)
    def madd(self, a, b, c): return self.m("MULTIPLY_ADD", a, b, c)

    def ss(self, x, e0, e1):
        """smoothstep(e0→e1). e0>e1 이면 거꾸로."""
        n = self.node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP", clamp=True)
        # (x-e0)/(e1-e0) 를 0..1 로 자른 뒤 smoothstep: e0>e1 이어도 그대로 거꾸로 동작
        self.put(n.inputs["Value"], x)
        self.put(n.inputs["From Min"], e0)
        self.put(n.inputs["From Max"], e1)
        n.inputs["To Min"].default_value = 0.0
        n.inputs["To Max"].default_value = 1.0
        return n.outputs["Result"]

    def hash(self, i, k=12.9898):
        return self.fract(self.mul(self.sin(self.mul(i, k)), 43758.5453))

    def dist_line(self, x, period):
        """x 에서 가장 가까운 period 간격 선까지 거리."""
        f = self.fract(self.div(x, period))
        return self.mul(self.sub(0.5, self.absv(self.sub(f, 0.5))), period)

    def time(self):
        n = self.node("ShaderNodeValue")
        drive(n.outputs[0], "default_value", "frame/192")
        return n.outputs[0]

    def pos(self):
        g = self.node("ShaderNodeNewGeometry")
        s = self.node("ShaderNodeSeparateXYZ")
        self.nt.links.new(g.outputs["Position"], s.inputs[0])
        return s.outputs[0], s.outputs[1], s.outputs[2]

    def uv(self):
        t = self.node("ShaderNodeTexCoord")
        s = self.node("ShaderNodeSeparateXYZ")
        self.nt.links.new(t.outputs["UV"], s.inputs[0])
        return s.outputs[0], s.outputs[1]

    def layer(self, acc, color, mask, gain=1.0):
        """acc + color*mask*gain (벡터)."""
        v = self.node("ShaderNodeVectorMath", operation="SCALE")
        v.inputs[0].default_value = tuple(c * gain for c in color)
        self.put(v.inputs[3], mask)
        if acc is None:
            return v.outputs[0]
        a = self.node("ShaderNodeVectorMath", operation="ADD")
        self.nt.links.new(acc, a.inputs[0])
        self.nt.links.new(v.outputs[0], a.inputs[1])
        return a.outputs[0]

    def emit_out(self, col, strength=1.0, base=None):
        out = self.node("ShaderNodeOutputMaterial")
        if base is None:
            em = self.node("ShaderNodeEmission")
            self.nt.links.new(col, em.inputs["Color"])
            em.inputs["Strength"].default_value = strength
            self.nt.links.new(em.outputs[0], out.inputs["Surface"])
        else:
            self.nt.links.new(col, base.inputs["Emission Color"])
            base.inputs["Emission Strength"].default_value = strength
            self.nt.links.new(base.outputs[0], out.inputs["Surface"])
        return out


def pbr(name, color, rough, metal=0.0, spec=0.5, coat=0.0, sheen=0.0, sss=0.0, emit=None, estr=0.0):
    m = bpy.data.materials.new(name)
    nt = m.node_tree
    p = nt.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value = (*color, 1)
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    p.inputs["Specular IOR Level"].default_value = spec
    p.inputs["Coat Weight"].default_value = coat
    p.inputs["Coat Roughness"].default_value = 0.25
    p.inputs["Sheen Weight"].default_value = sheen
    p.inputs["Sheen Roughness"].default_value = 0.4
    if sss:
        p.inputs["Subsurface Weight"].default_value = sss
        p.inputs["Subsurface Radius"].default_value = (0.02, 0.02, 0.025)
        p.inputs["Subsurface Scale"].default_value = 0.2
    if emit:
        p.inputs["Emission Color"].default_value = (*emit, 1)
        p.inputs["Emission Strength"].default_value = estr
    return m


# --------------------------------------------------------------------------
# 색
# --------------------------------------------------------------------------
NAVY0 = srgb("#04070F")
PALE = srgb("#C9D3E4")
COOL = srgb("#8FA4CC")
RED = srgb("#C8543F")

if VAR == "A":
    M_SKIN = pbr("Porcelain", srgb("#1E2126"), 0.5, spec=0.5, coat=0.0)
    M_SUIT = pbr("Suit", srgb("#0E1014"), 0.38, spec=0.5, sheen=0.15)
    M_SHIRT = pbr("Shirt", srgb("#7A808A"), 0.55, sheen=0.2)
    M_TIE = pbr("Tie", srgb("#1B2236"), 0.4, spec=0.6, sheen=0.3)
else:
    M_SKIN = pbr("Porcelain", srgb("#C3C5C8"), 0.5, spec=0.35, sss=0.12)
    M_SUIT = pbr("Suit", srgb("#14171D"), 0.72, spec=0.3, sheen=0.35)
    M_SHIRT = pbr("Shirt", srgb("#D4D7DC"), 0.7, sheen=0.2)
    M_TIE = pbr("Tie", srgb("#202A44"), 0.45, spec=0.5, sheen=0.3)
M_PAPER = pbr("Paper", srgb("#C9CDD3"), 0.8, spec=0.3)
M_PEN = pbr("Pen", srgb("#0E1014"), 0.25, metal=0.6)
M_DESKTOP = pbr("DeskTop", srgb("#151A24"), 0.16, spec=0.6, coat=0.6)
M_DESKLIP = pbr("DeskLip", srgb("#7A8191"), 0.3, metal=1.0)
M_DESKFRONT = pbr("DeskFront", srgb("#0C1019"), 0.55, spec=0.4)
M_DESKGAP = pbr("DeskGap", (0.002, 0.002, 0.003), 0.9)
M_GLOW = pbr("Glow", (0, 0, 0), 0.5, emit=srgb("#D9E2F2"), estr=6.0)
M_FRAME = pbr("Frame", srgb("#0B0E15"), 0.35, metal=0.7)
M_BACK = pbr("Back", srgb("#05070C"), 0.7)
M_PILLAR = pbr("Pillar", srgb("#0D111A"), 0.25, spec=0.6, coat=0.4)
M_STRIP = pbr("Strip", (0, 0, 0), 0.5, emit=srgb("#B9C8E6"), estr=4.0)
M_STRIP_DIM = pbr("StripDim", (0, 0, 0), 0.5, emit=srgb("#6F86B6"), estr=2.0)


def glass_mat():
    m = bpy.data.materials.new("Glass")
    m.surface_render_method = "BLENDED"
    nb = NB(m)
    X, Y, Z = nb.pos()
    # 유리에 가로로 새긴 반투명 띠(에칭) 두 줄 + 얇은 선
    band = nb.add(nb.mul(nb.ss(nb.absv(nb.sub(Z, 1.05)), 0.075, 0.068), 0.22),
                  nb.mul(nb.ss(nb.absv(nb.sub(Z, 1.20)), 0.006, 0.003), 0.3))
    fac = nb.add(0.06, band)
    tr = nb.node("ShaderNodeBsdfTransparent")
    pr = nb.node("ShaderNodeBsdfPrincipled")
    pr.inputs["Base Color"].default_value = (*srgb("#4A5672"), 1)
    pr.inputs["Roughness"].default_value = 0.12
    pr.inputs["Specular IOR Level"].default_value = 0.35
    pr.inputs["Emission Color"].default_value = (*srgb("#6E7FA6"), 1)
    nb.put(pr.inputs["Emission Strength"], nb.mul(band, 0.10))
    mix = nb.node("ShaderNodeMixShader")
    nb.put(mix.inputs[0], fac)
    nb.nt.links.new(tr.outputs[0], mix.inputs[1])
    nb.nt.links.new(pr.outputs[0], mix.inputs[2])
    out = nb.node("ShaderNodeOutputMaterial")
    nb.nt.links.new(mix.outputs[0], out.inputs["Surface"])
    return m


M_GLASS = glass_mat()


def wall_mat(gain):
    """영상 벽 전체 무늬: 왼쪽 흐르는 가로줄, 가운데 점 지도, 오른쪽 막대 그래프. 세계 좌표 X,Z 기준."""
    m = bpy.data.materials.new("Wall")
    nb = NB(m)
    T = nb.time()
    tau = nb.mul(T, 2 * math.pi)
    X, Y, Z = nb.pos()

    # 바탕: 아래가 조금 밝은 남색 그라데이션
    col = nb.layer(None, srgb("#0B1630"), nb.add(0.55, nb.mul(nb.ss(Z, 2.6, 0.4), 0.45)))

    # ---- 가운데: 점 지도 (X -1.45 ~ 1.55)
    rm = nb.mul(nb.ss(X, -1.47, -1.43), nb.ss(X, 1.57, 1.53))
    g = 0.05
    cx = nb.mul(nb.add(nb.floor(nb.div(X, g)), 0.5), g)
    cz = nb.mul(nb.add(nb.floor(nb.div(Z, g)), 0.5), g)
    dx = nb.sub(X, cx)
    dz = nb.sub(Z, cz)
    d = nb.m("SQRT", nb.add(nb.mul(dx, dx), nb.mul(dz, dz)))
    cv = nb.node("ShaderNodeCombineXYZ")
    nb.put(cv.inputs[0], nb.mul(cx, 0.85))
    nb.put(cv.inputs[1], nb.mul(cz, 1.1))
    cv.inputs[2].default_value = 3.7
    nz = nb.node("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 1.25
    nz.inputs["Detail"].default_value = 3.0
    nz.inputs["Roughness"].default_value = 0.55
    nb.nt.links.new(cv.outputs[0], nz.inputs["Vector"])
    land = nb.mul(nb.ss(nz.outputs["Fac"], 0.50, 0.515), nb.mul(nb.ss(Z, 0.55, 0.65), nb.ss(Z, 2.35, 2.25)))
    dot = nb.mul(nb.ss(d, 0.0125, 0.0085), land)
    sea = nb.mul(nb.ss(d, 0.004, 0.0025), nb.sub(1.0, land))
    # 천천히 좌우로 훑는 스캔 띠
    sx = nb.add(0.05, nb.mul(nb.sin(tau), 1.25))
    sd = nb.absv(nb.sub(X, sx))
    scan = nb.ss(sd, 0.35, 0.0)
    scanline = nb.mul(nb.ss(sd, 0.008, 0.002), nb.mul(nb.ss(Z, 0.5, 0.6), nb.ss(Z, 2.45, 2.35)))
    grat = nb.mul(nb.mx(nb.ss(nb.dist_line(X, 0.40), 0.003, 0.0008), nb.ss(nb.dist_line(Z, 0.40), 0.003, 0.0008)), 0.35)
    col = nb.layer(col, COOL, nb.mul(rm, nb.mul(dot, nb.add(0.55, nb.mul(scan, 0.9)))), 0.7)
    col = nb.layer(col, COOL, nb.mul(rm, sea), 0.18)
    col = nb.layer(col, COOL, nb.mul(rm, grat), 0.22)
    col = nb.layer(col, PALE, nb.mul(rm, scanline), 0.9)
    # 붉은 표지 세 개: 점 + 퍼지는 고리 (fract(2T) 이라 이음매 없음)
    for (mxp, mzp, ph) in ((0.55, 1.75, 0.0), (-1.15, 1.05, 0.33), (1.15, 1.18, 0.66)):
        ddx = nb.sub(X, mxp)
        ddz = nb.sub(Z, mzp)
        r = nb.m("SQRT", nb.add(nb.mul(ddx, ddx), nb.mul(ddz, ddz)))
        p = nb.fract(nb.add(nb.mul(T, 2.0), ph))
        ring = nb.mul(nb.ss(nb.absv(nb.sub(r, nb.mul(p, 0.18))), 0.007, 0.002), nb.sub(1.0, p))
        core = nb.ss(r, 0.017, 0.011)
        col = nb.layer(col, RED, nb.add(core, nb.mul(ring, 0.8)), 1.6)

    # ---- 왼쪽: 흐르는 가로줄 (X < -1.45)
    lm = nb.ss(X, -1.43, -1.47)
    row = nb.floor(nb.div(Z, 0.085))
    h = nb.hash(row)
    k = nb.add(1.0, nb.floor(nb.mul(h, 3.0)))
    rz = nb.dist_line(nb.add(Z, 0.0425), 0.085)
    thin = nb.ss(rz, 0.0045, 0.002)
    f = nb.fract(nb.add(nb.sub(nb.div(X, 0.55), nb.mul(T, k)), h))
    dash = nb.mul(nb.ss(f, 0.0, 0.03), nb.ss(f, nb.add(0.35, nb.mul(h, 0.4)), nb.add(0.32, nb.mul(h, 0.4))))
    lines = nb.mul(nb.mul(thin, dash), nb.add(0.35, nb.mul(h, 0.65)))
    lines = nb.mul(lines, nb.mul(nb.ss(Z, 0.5, 0.6), nb.ss(Z, 2.4, 2.3)))
    col = nb.layer(col, COOL, nb.mul(lm, lines), 0.9)
    col = nb.layer(col, COOL, nb.mul(lm, nb.ss(rz, 0.0015, 0.0005)), 0.12)

    # ---- 오른쪽: 막대 그래프 (X > 1.55)
    bm_ = nb.ss(X, 1.53, 1.57)
    xb = nb.div(nb.sub(X, 1.62), 0.13)
    i = nb.floor(xb)
    u = nb.fract(xb)
    barx = nb.mul(nb.ss(u, 0.10, 0.13), nb.ss(u, 0.74, 0.71))
    hb = nb.hash(i, 78.233)
    kk = nb.add(1.0, nb.floor(nb.mul(nb.hash(i, 39.17), 2.0)))
    H = nb.add(nb.add(1.05, nb.mul(hb, 0.6)), nb.mul(nb.sin(nb.add(nb.mul(tau, kk), nb.mul(hb, 6.283))), 0.22))
    bar = nb.mul(barx, nb.mul(nb.ss(Z, nb.add(H, 0.004), H), nb.ss(Z, 0.70, 0.71)))
    cap = nb.mul(barx, nb.ss(nb.absv(nb.sub(Z, H)), 0.007, 0.002))
    isred = nb.m("COMPARE", i, 3.0, 0.1)
    notred = nb.sub(1.0, isred)
    gl = nb.mul(nb.ss(nb.dist_line(Z, 0.2), 0.0018, 0.0006), nb.ss(Z, 0.69, 0.72))
    col = nb.layer(col, COOL, nb.mul(bm_, nb.mul(bar, notred)), 0.35)
    col = nb.layer(col, PALE, nb.mul(bm_, nb.mul(cap, notred)), 0.9)
    col = nb.layer(col, RED, nb.mul(bm_, nb.mul(nb.add(nb.mul(bar, 0.45), cap), isred)), 1.4)
    col = nb.layer(col, COOL, nb.mul(bm_, gl), 0.15)

    base = nb.node("ShaderNodeBsdfPrincipled")
    base.inputs["Base Color"].default_value = (0.004, 0.005, 0.008, 1)
    base.inputs["Roughness"].default_value = 0.28
    base.inputs["Specular IOR Level"].default_value = 0.5
    nb.emit_out(col, gain, base=base)
    return m


def ots_mat():
    """어깨걸이 칸 안쪽: 얼굴 없는 형상 실루엣 + 천천히 도는 고리 + 오른쪽 격자."""
    m = bpy.data.materials.new("OTS")
    nb = NB(m)
    T = nb.time()
    tau = nb.mul(T, 2 * math.pi)
    U, V = nb.uv()
    X = nb.mul(U, 16 / 9)
    Y = V
    col = nb.layer(None, srgb("#0E1A36"), nb.add(0.55, nb.mul(V, 0.45)))
    # 격자(전체, 오른쪽으로 갈수록 진하게)
    gr = nb.mx(nb.ss(nb.dist_line(X, 1 / 9), 0.0022, 0.0008), nb.ss(nb.dist_line(Y, 1 / 9), 0.0022, 0.0008))
    col = nb.layer(col, COOL, nb.mul(gr, nb.add(0.12, nb.mul(nb.ss(X, 0.8, 1.5), 0.35))), 0.8)
    # 격자 칸 몇 개가 숨쉬듯 밝아짐 (오른쪽)
    ci = nb.floor(nb.mul(X, 9.0))
    cj = nb.floor(nb.mul(Y, 9.0))
    hc = nb.hash(nb.add(ci, nb.mul(cj, 17.0)), 4.1414)
    on = nb.mul(nb.ss(hc, 0.72, 0.74), nb.ss(X, 1.05, 1.1))
    pul = nb.mul(nb.add(0.5, nb.mul(nb.sin(nb.add(tau, nb.mul(hc, 25.0))), 0.5)), on)
    col = nb.layer(col, COOL, pul, 0.22)
    # 실루엣 (머리 + 목 + 어깨)
    HX, HY = 0.58, 0.60
    ddx = nb.sub(X, HX)
    ddy = nb.sub(Y, HY)
    rh = nb.m("SQRT", nb.add(nb.mul(ddx, ddx), nb.mul(nb.mul(ddy, ddy), 0.78)))
    head = nb.ss(rh, 0.118, 0.112)
    sdx = nb.div(nb.sub(X, HX), 0.34)
    sdy = nb.div(nb.sub(Y, -0.02), 0.33)
    rs = nb.m("POWER", nb.add(nb.m("POWER", nb.absv(sdx), 2.6), nb.m("POWER", nb.absv(sdy), 2.6)), 1 / 2.6)
    sh = nb.ss(rs, 1.0, 0.97)
    neck = nb.mul(nb.ss(nb.absv(ddx), 0.055, 0.05), nb.ss(Y, 0.55, 0.54))
    sil = nb.mx(nb.mx(head, sh), neck)
    shade = nb.add(0.55, nb.mul(nb.ss(Y, 0.0, 0.75), 0.45))
    col = nb.layer(col, srgb("#5D6B88"), nb.mul(sil, shade), 1.0)
    # 테두리 빛(왼쪽 위에서)
    rim = nb.mul(nb.mul(head, nb.ss(rh, 0.095, 0.112)), nb.ss(nb.add(ddx, ddy), 0.05, -0.05))
    col = nb.layer(col, PALE, rim, 0.6)
    # 고리: 24개 대시(1/24 바퀴/8초), 48 눈금(반대 방향), 4개 호(1/4 바퀴/8초)
    ang = nb.div(nb.m("ARCTAN2", ddy, ddx), 2 * math.pi)
    rr = nb.m("SQRT", nb.add(nb.mul(ddx, ddx), nb.mul(ddy, ddy)))
    d1 = nb.ss(nb.fract(nb.add(nb.mul(ang, 24.0), T)), 0.62, 0.58)
    r1 = nb.mul(nb.ss(nb.absv(nb.sub(rr, 0.19)), 0.0035, 0.0012), d1)
    d2 = nb.ss(nb.fract(nb.sub(nb.mul(ang, 48.0), nb.mul(T, 2.0))), 0.18, 0.12)
    r2 = nb.mul(nb.mul(nb.ss(rr, 0.222, 0.225), nb.ss(rr, 0.243, 0.240)), d2)
    d3 = nb.ss(nb.fract(nb.add(nb.mul(ang, 4.0), T)), 0.40, 0.37)
    r3 = nb.mul(nb.ss(nb.absv(nb.sub(rr, 0.275)), 0.0025, 0.0008), d3)
    col = nb.layer(col, PALE, nb.add(nb.add(r1, nb.mul(r2, 0.6)), nb.mul(r3, 0.8)), 0.75)
    # 오른쪽 격자 위 가로 스캔선
    sy = nb.add(0.5, nb.mul(nb.sin(tau), 0.36))
    scl = nb.mul(nb.ss(nb.absv(nb.sub(Y, sy)), 0.004, 0.0012), nb.ss(X, 1.0, 1.12))
    col = nb.layer(col, PALE, scl, 0.55)
    # 안쪽 비네트
    vg = nb.mul(nb.ss(nb.absv(nb.sub(U, 0.5)), 0.5, 0.3), nb.ss(nb.absv(nb.sub(V, 0.5)), 0.5, 0.3))
    em = nb.node("ShaderNodeEmission")
    vm = nb.node("ShaderNodeVectorMath", operation="SCALE")
    nb.nt.links.new(col, vm.inputs[0])
    nb.put(vm.inputs[3], nb.add(0.6, nb.mul(vg, 0.4)))
    nb.nt.links.new(vm.outputs[0], em.inputs["Color"])
    em.inputs["Strength"].default_value = 1.0
    out = nb.node("ShaderNodeOutputMaterial")
    nb.nt.links.new(em.outputs[0], out.inputs["Surface"])
    return m


M_WALL = wall_mat(1.25 if VAR == "A" else 0.8)
M_OTS = ots_mat()
M_OTS_BORDER = pbr("OTSBorder", (0, 0, 0), 0.5, emit=srgb("#C9D3E4"), estr=1.0)

# --------------------------------------------------------------------------
# 앵커 (갈아 끼울 수 있음: --anchor none | primitive | blend:<경로>)
#
# 기준점 AnchorSeat (빈 오브젝트) = 의자에 앉은 사람의 골반(엉덩관절 중간) 위치.
#   세계 좌표 (AX, AY, SEAT_Z) = (-0.24, 0.86, 0.62). 축: +Z 위, 앵커의 정면 = -Y(카메라 쪽),
#   카메라 화면의 오른쪽 = +X (따라서 앵커 자신의 오른손은 -X 쪽). 1 단위 = 1m.
#   blend: 로 불러오는 모델은 컬렉션 "Anchor" 안에 있어야 하고, 모델 좌표의 원점이 골반,
#   정면 -Y, 위 +Z 인 상태로 저장돼 있으면 그대로 기준점에 붙는다.
# --------------------------------------------------------------------------
AX, AY = -0.24, 0.86          # 앵커 몸통 중심(평면)
SEAT_Z = 0.62                 # 앉은 골반 높이
DESK_Z = 0.765                # 책상 윗면 높이
seat = empty("AnchorSeat", (AX, AY, SEAT_Z))


def build_primitive_anchor(seat):
    """도형으로 만든 얼굴 없는 마네킹 앵커(시험용). (메시 목록, 초점 오브젝트, 머리 위치) 반환."""
    root = empty("Anchor", (AX, AY, 0.0), seat)
    chest = empty("Chest", (AX, AY, 0.62), root)


    # 몸통: (z, 반폭 rx, 반깊이 ry, 단면 지수, 앞뒤 치우침 dy). 앞=-y(카메라 쪽)
    TORSO = [
        (0.58, 0.165, 0.112, 2.4, 0.0),
        (0.78, 0.172, 0.116, 2.4, 0.0),
        (0.92, 0.183, 0.121, 2.5, -0.004),
        (1.02, 0.198, 0.124, 2.6, -0.006),
        (1.09, 0.212, 0.122, 2.6, -0.006),
        (1.135, 0.222, 0.116, 2.5, -0.004),
        (1.165, 0.224, 0.108, 2.3, -0.002),
        (1.185, 0.214, 0.100, 2.2, 0.000),
        (1.203, 0.188, 0.092, 2.2, 0.002),
        (1.218, 0.150, 0.082, 2.2, 0.004),
        (1.232, 0.108, 0.072, 2.2, 0.006),
        (1.245, 0.074, 0.066, 2.0, 0.008),
        (1.252, 0.066, 0.062, 2.0, 0.008),
    ]
    DT = catmull(TORSO, 0.006)
    torso = smooth(mesh_obj("Torso", lathe(DT, 72), [M_SUIT]))
    torso.location = (AX, AY, 0)
    add_subsurf(torso, 1)
    set_parent(torso, chest)

    # 셔츠 V, 넥타이, 옷깃(라펠) - 몸통 앞면에 붙인다
    VB, VT = 0.965, 1.236      # V 아래/위 높이


    def vhalf(z):
        return 0.062 * max(0.0, (z - VB) / (VT - VB)) ** 0.9


    def zr(a, b, n):
        return [a + (b - a) * i / n for i in range(n + 1)]


    shirt_rows = [(z, -vhalf(z) - 0.012, vhalf(z) + 0.012) for z in zr(VB - 0.01, VT, 30)]
    shirt = mesh_obj("Shirt", conform(DT, shirt_rows, 10, 0.0015), [M_SHIRT])
    md = shirt.modifiers.new("sol", "SOLIDIFY"); md.thickness = 0.003; md.offset = 0
    smooth(shirt)


    def tie_half(z):
        if z > 1.205:
            return 0.021 - (z - 1.205) * 0.12       # 매듭
        if z > 1.195:
            return 0.013
        return 0.013 + (1.195 - z) * 0.075


    tie_rows = [(z, -tie_half(z), tie_half(z)) for z in zr(1.03, 1.236, 24)]
    tie = mesh_obj("Tie", conform(DT, tie_rows, 6, 0.0065), [M_TIE])
    md = tie.modifiers.new("sol", "SOLIDIFY"); md.thickness = 0.004; md.offset = 0
    add_bevel(tie, 0.0012, 2)
    smooth(tie)


    def lapel_rows(side):
        rows = []
        for z in zr(VB - 0.02, VT + 0.012, 36):
            xi = vhalf(z)
            t = (z - VB) / (VT - VB)
            if t < 0.70:
                w = 0.018 + 0.060 * (t / 0.70)          # 아래에서 넓어짐
            elif t < 0.74:
                w = 0.040                                # 노치(깎인 자리)
            else:
                w = 0.040 - 0.012 * (t - 0.74) / 0.26
            a, b = xi - 0.004, xi + w
            rows.append((z, a, b) if side > 0 else (z, -b, -a))
        return rows


    lapels = []
    for s in (-1, 1):
        lp = mesh_obj("Lapel", conform(DT, lapel_rows(s), 10, 0.009), [M_SUIT])
        md = lp.modifiers.new("sol", "SOLIDIFY"); md.thickness = 0.008; md.offset = 0
        add_bevel(lp, 0.003, 3)
        smooth(lp)
        lapels.append(lp)

    collar = mesh_obj("Collar", lathe([(1.228, 0.067, 0.066, 2.0, 0.006), (1.240, 0.066, 0.064, 2.0, 0.005),
                                       (1.256, 0.062, 0.062, 2.0, 0.004), (1.259, 0.061, 0.061, 2.0, 0.004)], 64, False), [M_SHIRT])
    smooth(collar)
    md = collar.modifiers.new("sol", "SOLIDIFY"); md.thickness = 0.004
    for ob in [shirt, tie, collar] + lapels:
        ob.location = (AX, AY, 0)
        set_parent(ob, chest)

    # 머리 + 목 (머리 피벗은 목 아래)
    HEAD = [   # 목 약 6cm 보임, 턱~정수리 약 22cm, 폭 16cm, 깊이 20cm
        (0.000, 0.058, 0.061, 2.0, 0.004),
        (0.040, 0.054, 0.057, 2.0, 0.002),
        (0.085, 0.053, 0.056, 2.0, -0.002),
        (0.102, 0.057, 0.062, 2.0, -0.005),
        (0.118, 0.066, 0.080, 2.0, -0.012),
        (0.134, 0.073, 0.090, 2.0, -0.016),
        (0.162, 0.076, 0.096, 2.0, -0.017),
        (0.196, 0.078, 0.099, 2.0, -0.016),
        (0.230, 0.079, 0.099, 2.0, -0.014),
        (0.262, 0.076, 0.095, 2.0, -0.011),
        (0.290, 0.068, 0.086, 2.0, -0.009),
        (0.312, 0.053, 0.068, 2.0, -0.007),
        (0.326, 0.030, 0.040, 2.0, -0.005),
        (0.331, 0.0, 0.0, 2.0, -0.005),
    ]
    NECK_Z = 1.212
    headpiv = empty("HeadPivot", (AX, AY + 0.008, NECK_Z), chest)
    hb = lathe(catmull(HEAD, 0.005), 64)
    bmesh.ops.translate(hb, vec=(0, 0, NECK_Z), verts=hb.verts)
    head = smooth(mesh_obj("Head", hb, [M_SKIN]))
    head.location = (AX, AY + 0.008, 0)
    add_subsurf(head, 1)
    set_parent(head, headpiv)

    # 팔: 윗팔(어깨→팔꿈치)은 가슴에, 아래팔·손은 책상에 고정
    arm_parts = []
    for s in (-1, 1):
        sh = (AX + s * 0.185, AY + 0.0, 1.115)
        el = (AX + s * 0.232, AY - 0.215, 0.825)
        wr = (AX + s * 0.092, AY - 0.53, DESK_Z + 0.045)
        up = smooth(mesh_obj("UpperArm", capsule(sh, el, 0.052, 0.046, 32), [M_SUIT]))
        add_subsurf(up, 1)
        set_parent(up, chest)
        fo = smooth(mesh_obj("Forearm", capsule(el, wr, 0.045, 0.038, 32), [M_SUIT]))
        add_subsurf(fo, 1)
        wv = Vector(wr) - Vector(el)
        cuff_a = Vector(wr) + wv.normalized() * 0.010
        cuff_b = Vector(wr) + wv.normalized() * 0.028
        cuff = smooth(mesh_obj("Cuff", capsule(cuff_a, cuff_b, 0.034, 0.033, 32, 3), [M_SHIRT]))
        arm_parts += [fo, cuff]

    # 손: 벙어리장갑 형태(둥근 판 + 엄지 덩어리). 왼손(화면 왼쪽) 아래, 오른손이 그 위에 살짝 겹침
    def mitten(c, ang, top=False):
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        bmesh.ops.subdivide_edges(bm, edges=bm.edges, cuts=2, use_grid_fill=True)
        for v in bm.verts:
            x, y, z = v.co
            w = 0.5 - 0.10 * (y + 0.5)            # 손끝으로 갈수록 좁게
            v.co = Vector((x * 2 * w * 0.080, y * 0.170, z * 0.027 * (1.0 - 0.40 * (y + 0.5))))
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ang, 3, "Z"), verts=bm.verts)
        bmesh.ops.translate(bm, vec=c, verts=bm.verts)
        ob = smooth(mesh_obj("Hand", bm, [M_SKIN]))
        add_subsurf(ob, 3)
        return ob


    L_C = (AX - 0.042, AY - 0.62, DESK_Z + 0.022)
    R_C = (AX + 0.040, AY - 0.635, DESK_Z + 0.044)
    hl = mitten(L_C, math.radians(-58))
    hr = mitten(R_C, math.radians(62))
    for s, c, a in ((-1, L_C, -58), (1, R_C, 62)):
        # 엄지: 손 안쪽 옆에 붙은 작은 캡슐
        d = Matrix.Rotation(math.radians(a), 3, "Z") @ Vector((-s * 0.040, -0.005, 0.0))
        p0 = Vector(c) + d + Vector((0, 0.035, 0.004))
        p1 = p0 + Matrix.Rotation(math.radians(a), 3, "Z") @ Vector((s * 0.010, -0.055, 0.0))
        th = smooth(mesh_obj("Thumb", capsule(p0, p1, 0.016, 0.013, 24, 4), [M_SKIN]))
        add_subsurf(th, 1)

    # ---- 움직임 (모두 frame/192 정수배 주파수 사인 → 감속 곡선, 이음매 없음)
    # 호흡: 어깨가 2회/8초 오르내림
    drive(chest, "location", f"0.62+0.0032*sin(2*{TAU}-0.6)", 2)
    drive(chest, "rotation_euler", f"0.006*sin(2*{TAU}-1.2)", 0)
    # 고개: 작은 끄덕임(3회) + 말하는 박자의 미세 흔들림(7회) + 느린 좌우 돌림
    drive(headpiv, "rotation_euler",
          f"0.022*sin(3*{TAU}+0.3)*(0.7+0.3*sin({TAU}))+0.006*sin(7*{TAU}+1.1)+0.008*sin({TAU}+2.0)", 0)
    drive(headpiv, "rotation_euler", f"0.010*sin(2*{TAU}+2.0)+0.004*sin(5*{TAU})", 1)
    drive(headpiv, "rotation_euler", f"0.030*sin({TAU}+0.7)+0.008*sin(2*{TAU}+0.2)", 2)

    meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.name.split(".")[0] in (
        "Torso", "Shirt", "Tie", "Lapel", "Collar", "Head", "UpperArm", "Forearm", "Cuff", "Hand", "Thumb")]
    return meshes, headpiv, Vector((AX, AY, 1.33))


def import_blend_anchor(path, seat):
    """다른 .blend 의 컬렉션 "Anchor" 를 불러와 AnchorSeat 에 붙인다. 머리 위치는 뼈대의 head 뼈로 찾는다."""
    path = os.path.abspath(path)
    with bpy.data.libraries.load(path, link=False) as (src, dst):
        if "Anchor" not in src.collections:
            raise RuntimeError(f"{path} 에 컬렉션 'Anchor' 가 없다: {list(src.collections)}")
        dst.collections = ["Anchor"]
    col = dst.collections[0]
    scene.collection.children.link(col)
    for o in [o for o in col.all_objects if o.parent is None]:
        local = o.matrix_basis.copy()          # 부모 없는 최상위라 basis = 모델 좌표(원점=골반). 그대로 기준점 아래로
        o.parent = seat
        o.matrix_parent_inverse = Matrix.Identity(4)
        o.matrix_basis = local
    bpy.context.view_layer.update()
    head = None
    for arm in [o for o in col.all_objects if o.type == "ARMATURE"]:
        names = [b.name for b in arm.pose.bones]
        pick = [n for n in names if n.lower() in ("head", "def-head", "mixamorig:head", "cc_base_head", "head_jnt")]
        pick = pick or [n for n in names if "head" in n.lower() and "end" not in n.lower() and "top" not in n.lower()]
        if pick:
            pb = arm.pose.bones[pick[0]]
            head = arm.matrix_world @ ((pb.head + pb.tail) / 2)
            break
    meshes = [o for o in col.all_objects if o.type == "MESH"]
    if head is None:                           # 뼈가 없으면 메시 꼭대기에서 12cm 아래를 얼굴 높이로
        top = max((o.matrix_world @ Vector(c)).z for o in meshes for c in o.bound_box)
        head = Vector((seat.location.x, seat.location.y, top - 0.12))
    focus = empty("FocusHead", head, seat)
    print(f"ANCHOR blend: {len(meshes)} meshes, head at {tuple(round(c, 3) for c in head)}")
    return meshes, focus, head


ANCHOR = args.anchor
if ANCHOR == "primitive":
    ANCHOR_MESHES, FOCUS, HEADW = build_primitive_anchor(seat)
elif ANCHOR.startswith("blend:"):
    ANCHOR_MESHES, FOCUS, HEADW = import_blend_anchor(ANCHOR[len("blend:"):], seat)
elif ANCHOR == "none":
    ANCHOR_MESHES, HEADW = [], Vector((AX, AY, 1.33))
    FOCUS = empty("FocusHead", HEADW, seat)     # 앵커가 없어도 초점은 앵커 자리에
else:
    raise SystemExit(f"--anchor 값이 잘못됨: {ANCHOR}")

# 원고 종이와 펜
for i, (dx, dy, rz) in enumerate(((0.0, -0.66, 4), (0.03, -0.655, -3))):
    pp = mesh_obj("Paper", rbox((AX + dx, AY + dy, DESK_Z + 0.0012 + i * 0.0012), (0.215, 0.29, 0.0012), math.radians(rz)), [M_PAPER])
    add_bevel(pp, 0.0005, 1)
pen = smooth(mesh_obj("Pen", capsule((AX + 0.23, AY - 0.70, DESK_Z + 0.006), (AX + 0.18, AY - 0.56, DESK_Z + 0.006), 0.0055, 0.0055, 16, 3), [M_PEN]))

# --------------------------------------------------------------------------
# 책상 (곡선, 앞면 발광 띠)
# --------------------------------------------------------------------------
DCX, DCY = -0.10, 3.14
A0, A1 = math.radians(-30), math.radians(30)
top = mesh_obj("DeskTop", arc_sweep([(2.48, DESK_Z - 0.045), (3.04, DESK_Z - 0.045), (3.04, DESK_Z), (2.48, DESK_Z)], A0, A1, (DCX, DCY), 160), [M_DESKTOP])
add_bevel(top, 0.012, 4)
lip = mesh_obj("DeskLip", arc_sweep([(3.035, DESK_Z - 0.044), (3.044, DESK_Z - 0.044), (3.044, DESK_Z - 0.004), (3.035, DESK_Z - 0.004)], A0, A1, (DCX, DCY), 160), [M_DESKLIP])
add_bevel(lip, 0.002, 2)
gap = mesh_obj("DeskGap", arc_sweep([(2.6, 0.0), (2.985, 0.0), (2.985, DESK_Z - 0.04), (2.6, DESK_Z - 0.04)], A0, A1, (DCX, DCY), 160), [M_DESKGAP])
glow = mesh_obj("DeskGlow", arc_sweep([(2.988, DESK_Z - 0.082), (2.996, DESK_Z - 0.082), (2.996, DESK_Z - 0.076), (2.988, DESK_Z - 0.076)], A0, A1, (DCX, DCY), 160), [M_GLOW])
NP = 9
for i in range(NP):
    a0 = A0 + (A1 - A0) * i / NP + math.radians(0.12)
    a1 = A0 + (A1 - A0) * (i + 1) / NP - math.radians(0.12)
    pnl = mesh_obj("DeskPanel", arc_sweep([(2.95, 0.0), (2.995, 0.0), (2.995, DESK_Z - 0.095), (2.95, DESK_Z - 0.095)], a0, a1, (DCX, DCY), 24), [M_DESKFRONT])
    add_bevel(pnl, 0.004, 3)

# --------------------------------------------------------------------------
# 뒤: 유리 칸막이(중간층), 기둥, 영상 벽(먼 층)
# --------------------------------------------------------------------------
LENS = 33
CAM_POS = Vector((0.06, -1.75, 1.22))
CAM_AIM = Vector((-0.02, 0.86, 0.92))

# 유리 칸막이: 앵커 뒤 약 1.6m, 프레임 가는 금속
GY = 2.55
for (x0, x1) in ((-2.4, -0.95), (-0.93, 0.62), (0.64, 2.2)):
    g = mesh_obj("Glass", rbox(((x0 + x1) / 2, GY, 1.3), (x1 - x0, 0.012, 2.6)), [M_GLASS])
    g.visible_shadow = False
    for xm in (x0, x1):
        mf = mesh_obj("Mullion", rbox((xm, GY, 1.3), (0.035, 0.05, 2.6)), [M_FRAME])
        add_bevel(mf, 0.004, 2)
rail = mesh_obj("Rail", rbox((0, GY, 0.42), (5.0, 0.05, 0.03)), [M_FRAME])
add_bevel(rail, 0.004, 2)

# 기둥(유리와 벽 사이) + 세로 빛줄
for (px, py) in ((-1.95, 3.4), (1.85, 3.4)):
    pl = mesh_obj("Pillar", rbox((px, py, 1.6), (0.36, 0.36, 3.2)), [M_PILLAR])
    add_bevel(pl, 0.01, 3)
    for sx in (-0.13, 0.13):
        st = mesh_obj("PillarStrip", rbox((px + sx, py - 0.182, 1.6), (0.012, 0.006, 3.0)), [M_STRIP_DIM])

# 영상 벽: 세로 패널 7장, 카메라 쪽으로 살짝 휜 배치
WR = 6.9
WC = Vector((0.0, -2.2))
PW, PG = 0.94, 0.03
NW = 7
ang_step = (PW + PG) / WR
backing = mesh_obj("WallBack", rbox((0, 4.95, 1.6), (9, 0.1, 4)), [M_BACK])
for i in range(NW):
    a = (i - (NW - 1) / 2) * ang_step
    cx = WC.x + WR * math.sin(a)
    cy = WC.y + WR * math.cos(a)
    pn = mesh_obj("WallPanel", rbox((0, 0, 0), (PW, 0.05, 2.06)), [M_WALL])
    pn.location = (cx, cy, 1.43)
    pn.rotation_euler = (0, 0, -a)
    add_bevel(pn, 0.004, 2)
    bz = mesh_obj("WallBezel", rbox((0, 0, 0), (PW + PG, 0.04, 2.12)), [M_FRAME])
    bz.location = (cx, cy + 0.03, 1.43)
    bz.rotation_euler = (0, 0, -a)
# 위 머리띠(헤더) + 얇은 빛줄
hdr = mesh_obj("Header", rbox((0, 4.62, 2.62), (8.0, 0.2, 0.26)), [M_FRAME])
add_bevel(hdr, 0.01, 3)
mesh_obj("HeaderStrip", rbox((0, 4.515, 2.53), (8.0, 0.01, 0.008)), [M_STRIP])
mesh_obj("FootStrip", rbox((0, 4.62, 0.36), (8.0, 0.01, 0.006)), [M_STRIP_DIM])

# --------------------------------------------------------------------------
# 카메라 + 어깨걸이 칸
# --------------------------------------------------------------------------
cam_data = bpy.data.cameras.new("Cam")
cam_data.lens = LENS
cam_data.sensor_fit = "HORIZONTAL"
cam_data.sensor_width = 36
cam = link(bpy.data.objects.new("Cam", cam_data))
scene.camera = cam
fwd = (CAM_AIM - CAM_POS).normalized()
cam.rotation_mode = "QUATERNION"
cam.rotation_quaternion = fwd.to_track_quat("-Z", "Y")
cam.location = CAM_POS
# 아주 느린 밀고 들어갔다 돌아오기: 4초에 최대 7cm
PUSH = 0.07
for k in range(3):
    drive(cam, "location", f"{CAM_POS[k]:.5f}+{fwd[k] * PUSH:.5f}*(1-cos({TAU}))/2", k)

cam_data.dof.use_dof = True
cam_data.dof.focus_object = FOCUS
cam_data.dof.aperture_fstop = 1.8 if VAR == "A" else 2.4

# 어깨걸이 칸: 1280x720 기준 픽셀 사각형 (바깥 테두리 포함)
OTS_PX = (794, 84, 384, 216)          # x, y(위에서), 폭, 높이
W_, H_ = 1280, 720
OD = (CAM_AIM - CAM_POS).length * 0.98  # 초점 거리 근처라 흐려지지 않는다
half_w = OD * (cam_data.sensor_width / 2) / cam_data.lens
half_h = half_w * H_ / W_


def px2cam(px, py):
    return Vector(((px / W_ - 0.5) * 2 * half_w, (0.5 - py / H_) * 2 * half_h, -OD))


x, y, w, h = OTS_PX
c00, c11 = px2cam(x, y + h), px2cam(x + w, y)
bw = 3 * 2 * half_w / W_       # 테두리 3px
bm = bmesh.new()
v = [bm.verts.new((c00.x + bw, c00.y + bw, -OD)), bm.verts.new((c11.x - bw, c00.y + bw, -OD)),
     bm.verts.new((c11.x - bw, c11.y - bw, -OD)), bm.verts.new((c00.x + bw, c11.y - bw, -OD))]
f = bm.faces.new(v)
uvl = bm.loops.layers.uv.new("UVMap")
for loop, uv in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
    loop[uvl].uv = uv
ots = mesh_obj("OTS", bm, [M_OTS])
bm = bmesh.new()
outer = [(c00.x, c00.y), (c11.x, c00.y), (c11.x, c11.y), (c00.x, c11.y)]
inner = [(c00.x + bw, c00.y + bw), (c11.x - bw, c00.y + bw), (c11.x - bw, c11.y - bw), (c00.x + bw, c11.y - bw)]
vo = [bm.verts.new((a, b, -OD + 0.001)) for a, b in outer]
vi = [bm.verts.new((a, b, -OD + 0.001)) for a, b in inner]
for i in range(4):
    bm.faces.new((vo[i], vo[(i + 1) % 4], vi[(i + 1) % 4], vi[i]))
border = mesh_obj("OTSBorder", bm, [M_OTS_BORDER])
for ob in (ots, border):
    ob.parent = cam
    ob.visible_shadow = False
    ob.visible_glossy = False
    ob.visible_diffuse = False

# --------------------------------------------------------------------------
# 조명
# --------------------------------------------------------------------------
def area(name, loc, aim, power, color, size, shape="RECTANGLE", size_y=None, spec=1.0):
    ld = bpy.data.lights.new(name, "AREA")
    ld.energy = power
    ld.color = color
    ld.shape = shape
    ld.size = size
    if size_y:
        ld.size_y = size_y
    ld.specular_factor = spec
    ld.use_shadow_jitter = True
    ob = link(bpy.data.objects.new(name, ld))
    ob.location = loc
    ob.rotation_mode = "QUATERNION"
    ob.rotation_quaternion = (Vector(aim) - Vector(loc)).normalized().to_track_quat("-Z", "Y")
    return ob


def spot(name, loc, aim, power, color, angle_deg, radius=0.12, blend=0.6):
    ld = bpy.data.lights.new(name, "SPOT")
    ld.energy = power
    ld.color = color
    ld.spot_size = math.radians(angle_deg)
    ld.spot_blend = blend
    ld.shadow_soft_size = radius
    ld.use_shadow_jitter = True
    ob = link(bpy.data.objects.new(name, ld))
    ob.location = loc
    ob.rotation_mode = "QUATERNION"
    ob.rotation_quaternion = (Vector(aim) - Vector(loc)).normalized().to_track_quat("-Z", "Y")
    return ob


ANCHOR_COL = bpy.data.collections.new("AnchorRecv")
for ob in ANCHOR_MESHES:
    ANCHOR_COL.objects.link(ob)


def only_anchor(light_ob):
    """빛 연결: 이 조명은 앵커만 비춘다(책상에 빛 웅덩이가 생기지 않게)."""
    light_ob.light_linking.receiver_collection = ANCHOR_COL
    return light_ob


H = Vector(HEADW)                      # 얼굴(머리 가운데) 높이 기준
world_col, world_str = srgb("#070B16"), 1.0
if ANCHOR.startswith("blend:") or (ANCHOR == "primitive" and VAR == "B"):
    # 사람 얼굴용 방송 조명: 왼쪽 위 주광(얼굴 높이 기준), 오른쪽 채움, 뒤 양쪽 테두리, 책상에서 올라오는 반사
    # 주광·채움은 앵커와 책상 위만 비춘다(뒤 유리 칸막이가 번쩍이지 않게)
    FRONT_COL = bpy.data.collections.new("FrontRecv")
    for ob in list(ANCHOR_MESHES) + [o for o in bpy.data.objects if o.name.split(".")[0] in
                                     ("DeskTop", "DeskLip", "DeskPanel", "Paper", "Pen")]:
        FRONT_COL.objects.link(ob)
    for lo in (area("Key", H + Vector((-1.25, -1.75, 0.82)), H, 140, srgb("#EEF1F7"), 1.1, "RECTANGLE", 0.9),
               area("Fill", H + Vector((1.74, -1.50, 0.22)), H, 55, srgb("#C7D1E6"), 1.6)):
        lo.light_linking.receiver_collection = FRONT_COL
    only_anchor(spot("RimL", H + Vector((-1.05, 1.05, 0.72)), H + Vector((0.0, 0, -0.12)), 300, srgb("#C6D2EC"), 34, 0.10))
    only_anchor(spot("RimR", H + Vector((1.05, 1.00, 0.67)), H + Vector((0.0, 0, -0.12)), 280, srgb("#C6D2EC"), 34, 0.10))
    only_anchor(area("DeskBounce", Vector((H.x, H.y - 0.55, DESK_Z + 0.03)), H, 14, srgb("#DCE2EC"), 0.6))
else:
    # 역광(도형 앵커 A안) / 앵커 없음: 책상 위는 같은 약한 빛
    if ANCHOR == "primitive":
        only_anchor(spot("RimL", (AX - 0.6, AY + 1.55, 1.75), (AX, AY, 1.15), 1800, srgb("#DCE4F4"), 34, 0.10))
        only_anchor(spot("RimR", (AX + 0.6, AY + 1.5, 1.7), (AX, AY, 1.15), 1600, srgb("#C6D2EC"), 34, 0.10))
        only_anchor(spot("Hair", (AX + 0.1, AY + 1.25, 2.6), H + Vector((0.0, 0, 0.02)), 900, srgb("#E4EAF6"), 18, 0.06))
    area("Top", (AX, AY + 0.45, 2.5), H, 6, srgb("#C9D3E4"), 0.4)
    area("Fill", (CAM_POS.x - 0.6, CAM_POS.y + 0.3, 1.5), H, 3, srgb("#8C9DC4"), 1.5)
    area("DeskKey", (AX - 0.3, AY - 1.0, 2.0), (AX, AY - 0.66, DESK_Z), 8, srgb("#C9D3E4"), 0.6)
# 영상 벽 쪽은 한 단계 어둡게, 기둥에 은은한 빛
area("BgWash", (0, 2.9, 2.9), (0, 4.4, 1.3), 60, srgb("#5D74A8"), 3.0)

world = bpy.data.worlds.new("W")
HAZE = False   # 시험해 보니 탁해져서 끔
scene.world = world
bg = world.node_tree.nodes.get("Background")
bg.inputs["Color"].default_value = (*world_col, 1)
bg.inputs["Strength"].default_value = world_str
if HAZE:
    # 아주 옅은 스튜디오 연무: 테두리 빛 줄기가 살짝 보이게
    vol = world.node_tree.nodes.new("ShaderNodeVolumeScatter")
    vol.inputs["Density"].default_value = 0.012
    vol.inputs["Color"].default_value = (0.8, 0.85, 1.0, 1)
    wo = world.node_tree.nodes.get("World Output")
    world.node_tree.links.new(vol.outputs[0], wo.inputs["Volume"])
    scene.eevee.volumetric_end = 8.0
    scene.eevee.volumetric_tile_size = "8"
    scene.eevee.volumetric_samples = 48

# --------------------------------------------------------------------------
# 렌더 설정
# --------------------------------------------------------------------------
scene.render.engine = "BLENDER_EEVEE"
ee = scene.eevee
ee.taa_render_samples = args.samples or 48
ee.use_raytracing = True
ee.ray_tracing_method = "SCREEN"
ee.use_shadows = True
ee.use_fast_gi = True
ee.bokeh_max_size = 60
scene.render.fps = FPS
scene.frame_start = 0
scene.frame_end = LOOP - 1
scene.render.film_transparent = False
scene.render.use_motion_blur = False
vs = scene.view_settings
vs.view_transform = "AgX"
for lk in ("AgX - Medium High Contrast", "Medium High Contrast"):
    try:
        vs.look = lk
        break
    except TypeError:
        pass
vs.exposure = 0.0 if VAR == "A" else -0.2
scene.render.image_settings.media_type = "IMAGE"
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGB"


# 합성: 발광 띠·영상 벽에 은은한 번짐
ng = bpy.data.node_groups.new("Comp", "CompositorNodeTree")
ng.interface.new_socket("Image", in_out="OUTPUT", socket_type="NodeSocketColor")
rl = ng.nodes.new("CompositorNodeRLayers")
gl = ng.nodes.new("CompositorNodeGlare")
for tv in ("Bloom", "BLOOM"):
    try:
        gl.inputs["Type"].default_value = tv
        break
    except Exception:
        pass
gl.inputs["Highlights Threshold"].default_value = 0.7
gl.inputs["Strength"].default_value = 0.35
gl.inputs["Size"].default_value = 0.6
go = ng.nodes.new("NodeGroupOutput")
ng.links.new(rl.outputs["Image"], gl.inputs["Image"])
ng.links.new(gl.outputs[0], go.inputs[0])
scene.compositing_node_group = ng
scene.render.use_compositing = True


def render_frame(frame, path, w, h):
    scene.render.resolution_x = w
    scene.render.resolution_y = h
    scene.render.resolution_percentage = 100
    scene.frame_set(frame)
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


from bpy_extras.object_utils import world_to_camera_view as w2c
bpy.context.view_layer.update()
for nm, p in (("head_top", (AX, AY, 1.543)), ("shoulder", (AX + 0.224, AY, 1.165)), ("hands", (AX, AY - 0.63, DESK_Z + 0.05)),
              ("desk_front", (DCX, DCY - 3.044, DESK_Z)), ("glow", (DCX, DCY - 2.996, DESK_Z - 0.08))):
    q = w2c(scene, cam, Vector(p))
    print(f"PROJ {nm}: x={q.x:.3f} y_from_top={1 - q.y:.3f}")
os.makedirs(OUT, exist_ok=True)
if args.save:
    bpy.ops.wm.save_as_mainfile(filepath=args.save)

if args.preview:
    pw = args.res
    for fr in [int(x) for x in args.preview.split(",")]:
        tag = ANCHOR.split(":")[0]
        render_frame(fr, os.path.join(OUT, "preview", f"{tag}_{VAR}_{fr:03d}.png"), pw, pw * 9 // 16)

if args.still:
    t0 = time.time()
    render_frame(0, os.path.abspath(args.still), 1920, 1080)
    print(f"STILL {time.time() - t0:.1f}s")

if args.video:
    fdir = os.path.join(HERE, "frames")
    shutil.rmtree(fdir, ignore_errors=True)
    os.makedirs(fdir)
    scene.render.resolution_x, scene.render.resolution_y = 1280, 720
    scene.render.resolution_percentage = 100
    scene.render.filepath = os.path.join(fdir, "f_")
    t0 = time.time()
    bpy.ops.render.render(animation=True)
    print(f"ANIM {time.time() - t0:.1f}s")
    name = "plate" if ANCHOR == "none" else "news"
    mp4 = os.path.join(OUT, f"{name}_loop.mp4")
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-framerate", str(FPS), "-start_number", "0",
                    "-i", os.path.join(fdir, "f_%04d.png"), "-c:v", "libx264", "-profile:v", "high",
                    "-level", "4.0", "-pix_fmt", "yuv420p", "-b:v", "4M", "-maxrate", "5M", "-bufsize", "8M",
                    "-g", "48", "-movflags", "+faststart", "-an", mp4], check=True)
    cdir = os.path.join(OUT, "frames_check")
    os.makedirs(cdir, exist_ok=True)
    for t in ("0", "2", "4", "6", "7.9"):
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-ss", t, "-i", mp4, "-frames:v", "1",
                        os.path.join(cdir, f"{name}_t{t.replace('.', '_')}s.png")], check=True)
    shutil.rmtree(fdir, ignore_errors=True)
