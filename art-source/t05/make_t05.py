# 5번 과제 그림: "비 오는 버스 정류장. 벤치에 접힌 우산 하나. 사람은 없다."
#
#   /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python make_t05.py
#   ... -- --preview        (800x450, 표본 적게: 구도·빛 확인용)
#
# 결과: out/t05_picture.png (1600x900), out/t05_picture_4x3.png (가운데 1200x900).
# Blender 좌표: x = 보도 방향, y = 도로 쪽(+), z = 위. 글자·숫자·로고·사람 없음.
import bpy, bmesh, math, os, sys, random, time
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")
ARGV = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW = "--preview" in ARGV
RNG = random.Random(5)


def srgb(h):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


AMBER = srgb("#FFB35A")
COOL = (0.62, 0.72, 0.92)

# 장면 배치 -------------------------------------------------------------
SH_X0, SH_X1 = -2.0, 2.0          # 쉘터 좌우
SH_YB, SH_YF = -0.55, 1.05        # 뒤 유리, 지붕 앞끝
ROOF_Z = 2.45
SEAT_Z = 0.46
CURB_Y = 1.5
LAMP = Vector((-3.9, 2.05, 5.0))  # 가로등 머리(빛). 카메라에서 보면 x 가 작을수록 오른쪽
CAM = Vector((1.45, 9.5, 1.0))
AIM = Vector((-0.55, -0.2, 1.38))
FOCUS = Vector((0.35, 0.1, 0.5))


# ----------------------------------------------------------------------
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def link(ob):
    bpy.context.scene.collection.objects.link(ob)
    return ob


def mesh_ob(name, bm, mat, bevel=0.0, smooth=False):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    ob = link(bpy.data.objects.new(name, me))
    if isinstance(mat, list):
        for m in mat:
            me.materials.append(m)
    else:
        me.materials.append(mat)
    if bevel > 0:
        md = ob.modifiers.new("bev", 'BEVEL')
        md.width = bevel
        md.segments = 2
        md.limit_method = 'ANGLE'
        md.harden_normals = True
    return ob


def box(name, x0, x1, y0, y1, z0, z1, mat, bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector(((x0 + x1) / 2 + v.co.x * (x1 - x0), (y0 + y1) / 2 + v.co.y * (y1 - y0), (z0 + z1) / 2 + v.co.z * (z1 - z0)))
    return mesh_ob(name, bm, mat, bevel)


def frame_of(t):
    t = t.normalized()
    a = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
    n = t.cross(a).normalized()
    b = t.cross(n).normalized()
    return n, b


def tube(name, pts, r, mat, segs=16, cap=True, rfun=None):
    """점 열을 따라가는 관. rfun(i) 로 반지름을 바꿀 수 있다."""
    bm = bmesh.new()
    rings = []
    n_prev = None
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        if n_prev is None:
            n, b = frame_of(t)
        else:
            b = t.cross(n_prev).normalized()
            n = b.cross(t).normalized()
        n_prev = n
        rr = rfun(i) if rfun else r
        ring = [bm.verts.new(p + (n * math.cos(a) + b * math.sin(a)) * rr) for a in (2 * math.pi * k / segs for k in range(segs))]
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(segs):
            bm.faces.new((r0[k], r0[(k + 1) % segs], r1[(k + 1) % segs], r1[k]))
    if cap:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return mesh_ob(name, bm, mat, smooth=True)


def cyl(name, p0, p1, r, mat, segs=20):
    p0, p1 = Vector(p0), Vector(p1)
    return tube(name, [p0, p1], r, mat, segs)


# ----------------------------------------------------------------------
# 재질
# ----------------------------------------------------------------------
def nodes_mat(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    return m, nt, out


def principled(name, color, rough, metal=0.0, coat=0.0, coat_rough=0.05, spec=0.5):
    m, nt, out = nodes_mat(name)
    b = nt.nodes.new("ShaderNodeBsdfPrincipled")
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    b.inputs["Coat Weight"].default_value = coat
    b.inputs["Coat Roughness"].default_value = coat_rough
    nt.links.new(b.outputs[0], out.inputs[0])
    return m, nt, b


def wet_metal(name, color, rough=0.35):
    """젖은 도장 금속: 물막(코트)과 물방울 범프."""
    m, nt, b = principled(name, color, rough, metal=0.6, coat=0.8, coat_rough=0.04)
    tc = nt.nodes.new("ShaderNodeTexCoord")
    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.inputs["Scale"].default_value = 140.0
    nt.links.new(tc.outputs["Object"], vor.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeMapRange")
    ramp.inputs["From Min"].default_value = 0.0
    ramp.inputs["From Max"].default_value = 0.35
    ramp.inputs["To Min"].default_value = 1.0
    ramp.inputs["To Max"].default_value = 0.0
    nt.links.new(vor.outputs["Distance"], ramp.inputs["Value"])
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.25
    bump.inputs["Distance"].default_value = 0.002
    nt.links.new(ramp.outputs[0], bump.inputs["Height"])
    nt.links.new(bump.outputs[0], b.inputs["Coat Normal"])
    return m


def emission(name, color, strength):
    m, nt, out = nodes_mat(name)
    e = nt.nodes.new("ShaderNodeEmission")
    e.inputs["Color"].default_value = (*color, 1)
    e.inputs["Strength"].default_value = strength
    nt.links.new(e.outputs[0], out.inputs[0])
    return m


def glass_mat():
    """빗물 맺힌 유리: 거의 투명, 물방울(보로노이)과 흘러내린 자국(세로로 늘린 잡음)이 범프와 거칠기로."""
    m, nt, b = principled("Glass", (0.85, 0.9, 0.95), 0.02)
    b.inputs["Transmission Weight"].default_value = 1.0
    b.inputs["IOR"].default_value = 1.5
    tc = nt.nodes.new("ShaderNodeTexCoord")
    # 물방울
    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.inputs["Scale"].default_value = 55.0
    nt.links.new(tc.outputs["Object"], vor.inputs["Vector"])
    drop = nt.nodes.new("ShaderNodeMapRange")
    drop.inputs["From Min"].default_value = 0.0
    drop.inputs["From Max"].default_value = 0.3
    drop.inputs["To Min"].default_value = 1.0
    drop.inputs["To Max"].default_value = 0.0
    drop.clamp = True
    nt.links.new(vor.outputs["Distance"], drop.inputs["Value"])
    # 흘러내린 자국: z 로 길게 늘린 잡음
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (90.0, 90.0, 2.5)
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 1.0
    nz.inputs["Detail"].default_value = 2.0
    nt.links.new(mp.outputs[0], nz.inputs["Vector"])
    st = nt.nodes.new("ShaderNodeMapRange")
    st.inputs["From Min"].default_value = 0.62
    st.inputs["From Max"].default_value = 0.70
    st.clamp = True
    nt.links.new(nz.outputs["Fac"], st.inputs["Value"])
    mx = nt.nodes.new("ShaderNodeMath")
    mx.operation = 'MAXIMUM'
    nt.links.new(drop.outputs[0], mx.inputs[0])
    nt.links.new(st.outputs[0], mx.inputs[1])
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.6
    bump.inputs["Distance"].default_value = 0.004
    nt.links.new(mx.outputs[0], bump.inputs["Height"])
    nt.links.new(bump.outputs[0], b.inputs["Normal"])
    # 젖은 얼룩: 물 없는 곳이 약간 뿌옇게
    rr = nt.nodes.new("ShaderNodeMapRange")
    rr.inputs["To Min"].default_value = 0.10
    rr.inputs["To Max"].default_value = 0.0
    nt.links.new(mx.outputs[0], rr.inputs["Value"])
    nt.links.new(rr.outputs[0], b.inputs["Roughness"])
    return m


def ground_mat(name, base, tiles=False):
    """젖은 바닥: 큰 잡음으로 물웅덩이(거울에 가까운 반사), 나머지는 거친 젖은 면. 웅덩이엔 빗방울 물결."""
    m, nt, b = principled(name, base, 0.3)
    tc = nt.nodes.new("ShaderNodeTexCoord")
    # 웅덩이 마스크
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 0.55
    nz.inputs["Detail"].default_value = 6.0
    nz.inputs["Roughness"].default_value = 0.55
    nt.links.new(tc.outputs["Object"], nz.inputs["Vector"])
    pm = nt.nodes.new("ShaderNodeMapRange")
    pm.inputs["From Min"].default_value = 0.45
    pm.inputs["From Max"].default_value = 0.48
    pm.clamp = True
    nt.links.new(nz.outputs["Fac"], pm.inputs["Value"])
    # 거친 면 결
    fn = nt.nodes.new("ShaderNodeTexNoise")
    fn.inputs["Scale"].default_value = 90.0
    fn.inputs["Detail"].default_value = 8.0
    nt.links.new(tc.outputs["Object"], fn.inputs["Vector"])
    hard = fn.outputs["Fac"]
    if tiles:
        br = nt.nodes.new("ShaderNodeTexBrick")
        br.inputs["Scale"].default_value = 1.0
        br.inputs["Mortar Size"].default_value = 0.008
        br.inputs["Brick Width"].default_value = 0.6
        br.inputs["Row Height"].default_value = 0.3
        br.offset = 0.5
        br.inputs["Color1"].default_value = (*base, 1)
        br.inputs["Color2"].default_value = tuple(c * 0.8 for c in base) + (1,)
        br.inputs["Mortar"].default_value = (0.01, 0.01, 0.012, 1)
        nt.links.new(tc.outputs["Object"], br.inputs["Vector"])
        mixc = nt.nodes.new("ShaderNodeMix")
        mixc.data_type = 'RGBA'
        nt.links.new(pm.outputs[0], mixc.inputs["Factor"])
        nt.links.new(br.outputs["Color"], mixc.inputs[6])
        mixc.inputs[7].default_value = tuple(c * 0.5 for c in base) + (1,)
        nt.links.new(mixc.outputs[2], b.inputs["Base Color"])
        hsum = nt.nodes.new("ShaderNodeMath")
        hsum.operation = 'SUBTRACT'
        nt.links.new(fn.outputs["Fac"], hsum.inputs[0])
        nt.links.new(br.outputs["Fac"], hsum.inputs[1])
        hard = hsum.outputs[0]
    else:
        mixc = nt.nodes.new("ShaderNodeMix")
        mixc.data_type = 'RGBA'
        nt.links.new(pm.outputs[0], mixc.inputs["Factor"])
        mixc.inputs[6].default_value = (*base, 1)
        mixc.inputs[7].default_value = tuple(c * 0.45 for c in base) + (1,)
        nt.links.new(mixc.outputs[2], b.inputs["Base Color"])
    # 거칠기: 웅덩이 0.02, 나머지 0.22~0.45
    rgh = nt.nodes.new("ShaderNodeMapRange")
    rgh.inputs["To Min"].default_value = 0.05
    rgh.inputs["To Max"].default_value = 0.18
    nt.links.new(fn.outputs["Fac"], rgh.inputs["Value"])
    rmix = nt.nodes.new("ShaderNodeMix")
    nt.links.new(pm.outputs[0], rmix.inputs["Factor"])
    nt.links.new(rgh.outputs[0], rmix.inputs[2])
    rmix.inputs[3].default_value = 0.015
    nt.links.new(rmix.outputs[0], b.inputs["Roughness"])
    # 범프: 마른 쪽은 결, 웅덩이는 빗방울 물결
    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.inputs["Scale"].default_value = 7.0
    nt.links.new(tc.outputs["Object"], vor.inputs["Vector"])
    rip = nt.nodes.new("ShaderNodeMath")
    rip.operation = 'MULTIPLY'
    rip.inputs[1].default_value = 160.0
    nt.links.new(vor.outputs["Distance"], rip.inputs[0])
    sn = nt.nodes.new("ShaderNodeMath")
    sn.operation = 'SINE'
    nt.links.new(rip.outputs[0], sn.inputs[0])
    fade = nt.nodes.new("ShaderNodeMapRange")
    fade.inputs["From Min"].default_value = 0.0
    fade.inputs["From Max"].default_value = 0.09
    fade.inputs["To Min"].default_value = 1.0
    fade.inputs["To Max"].default_value = 0.0
    fade.clamp = True
    nt.links.new(vor.outputs["Distance"], fade.inputs["Value"])
    ring = nt.nodes.new("ShaderNodeMath")
    ring.operation = 'MULTIPLY'
    nt.links.new(sn.outputs[0], ring.inputs[0])
    nt.links.new(fade.outputs[0], ring.inputs[1])
    hmix = nt.nodes.new("ShaderNodeMix")
    nt.links.new(pm.outputs[0], hmix.inputs["Factor"])
    nt.links.new(hard, hmix.inputs[2])
    nt.links.new(ring.outputs[0], hmix.inputs[3])
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.12
    bump.inputs["Distance"].default_value = 0.002
    nt.links.new(hmix.outputs[0], bump.inputs["Height"])
    nt.links.new(bump.outputs[0], b.inputs["Normal"])
    return m


def water_mat():
    m, nt, b = principled("Water", (0.02, 0.022, 0.026), 0.01, coat=0.0)
    b.inputs["IOR"].default_value = 1.33
    return m


def fabric_mat():
    """우산 천: 옅은 회색 나일론, 젖어서 물막과 물방울."""
    m, nt, b = principled("Umbrella", (0.15, 0.165, 0.20), 0.45, coat=1.0, coat_rough=0.03)
    b.inputs["Sheen Weight"].default_value = 0.4
    tc = nt.nodes.new("ShaderNodeTexCoord")
    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.inputs["Scale"].default_value = 220.0
    nt.links.new(tc.outputs["Object"], vor.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeMapRange")
    ramp.inputs["From Min"].default_value = 0.0
    ramp.inputs["From Max"].default_value = 0.3
    ramp.inputs["To Min"].default_value = 1.0
    ramp.inputs["To Max"].default_value = 0.0
    ramp.clamp = True
    nt.links.new(vor.outputs["Distance"], ramp.inputs["Value"])
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.5
    bump.inputs["Distance"].default_value = 0.0015
    nt.links.new(ramp.outputs[0], bump.inputs["Height"])
    nt.links.new(bump.outputs[0], b.inputs["Coat Normal"])
    return m


def rain_mat():
    """빗줄기 띠: 꼭짓점 색(빛 받은 정도)을 발광으로, 길이 방향으로 양 끝이 사라지는 투명."""
    m, nt, out = nodes_mat("Rain")
    at = nt.nodes.new("ShaderNodeAttribute")
    at.attribute_name = "rc"
    em = nt.nodes.new("ShaderNodeEmission")
    nt.links.new(at.outputs["Color"], em.inputs["Color"])
    em.inputs["Strength"].default_value = 1.0
    uv = nt.nodes.new("ShaderNodeUVMap")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(uv.outputs[0], sep.inputs[0])
    mul = nt.nodes.new("ShaderNodeMath")
    mul.operation = 'MULTIPLY'
    mul.inputs[1].default_value = math.pi
    nt.links.new(sep.outputs["Y"], mul.inputs[0])
    sn = nt.nodes.new("ShaderNodeMath")
    sn.operation = 'SINE'
    nt.links.new(mul.outputs[0], sn.inputs[0])
    tr = nt.nodes.new("ShaderNodeBsdfTransparent")
    mix = nt.nodes.new("ShaderNodeMixShader")
    nt.links.new(sn.outputs[0], mix.inputs[0])
    nt.links.new(tr.outputs[0], mix.inputs[1])
    nt.links.new(em.outputs[0], mix.inputs[2])
    nt.links.new(mix.outputs[0], out.inputs[0])
    return m


def ad_mat():
    """광고판 빛 상자: 글자 없는 추상 그림(옅은 남회색 빛에 어두운 사선 띠와 큰 원)."""
    m, nt, out = nodes_mat("AdPanel")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Generated"], sep.inputs[0])
    # 위에서 아래로 옅어지는 바탕
    grad = nt.nodes.new("ShaderNodeMapRange")
    grad.inputs["To Min"].default_value = 0.55
    grad.inputs["To Max"].default_value = 1.0
    nt.links.new(sep.outputs["Z"], grad.inputs["Value"])
    # 큰 원
    vec = nt.nodes.new("ShaderNodeVectorMath")
    vec.operation = 'DISTANCE'
    nt.links.new(tc.outputs["Generated"], vec.inputs[0])
    vec.inputs[1].default_value = (0.5, 0.45, 0.62)
    circ = nt.nodes.new("ShaderNodeMapRange")
    circ.inputs["From Min"].default_value = 0.26
    circ.inputs["From Max"].default_value = 0.27
    circ.inputs["To Min"].default_value = 0.35
    circ.inputs["To Max"].default_value = 1.0
    circ.clamp = True
    nt.links.new(vec.outputs["Value"], circ.inputs["Value"])
    mul = nt.nodes.new("ShaderNodeMath")
    mul.operation = 'MULTIPLY'
    nt.links.new(grad.outputs[0], mul.inputs[0])
    nt.links.new(circ.outputs[0], mul.inputs[1])
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = (0.70, 0.76, 0.88, 1)
    sm = nt.nodes.new("ShaderNodeMath")
    sm.operation = 'MULTIPLY'
    sm.inputs[1].default_value = 0.22
    nt.links.new(mul.outputs[0], sm.inputs[0])
    nt.links.new(sm.outputs[0], em.inputs["Strength"])
    nt.links.new(em.outputs[0], out.inputs[0])
    return m


def volume_mat():
    m, nt, out = nodes_mat("Mist")
    v = nt.nodes.new("ShaderNodeVolumePrincipled")
    v.inputs["Color"].default_value = (0.75, 0.8, 0.9, 1)
    v.inputs["Density"].default_value = 0.016
    v.inputs["Anisotropy"].default_value = 0.45
    nt.links.new(v.outputs[0], out.inputs["Volume"])
    return m


# ----------------------------------------------------------------------
# 장면
# ----------------------------------------------------------------------
def build():
    M = {}
    M["side"] = ground_mat("Sidewalk", (0.09, 0.095, 0.105), tiles=True)
    M["road"] = ground_mat("Road", (0.035, 0.037, 0.042))
    M["curb"] = ground_mat("Curb", (0.16, 0.165, 0.175))
    M["steel"] = wet_metal("Steel", (0.10, 0.11, 0.125), 0.35)
    M["steel_d"] = wet_metal("SteelDark", (0.03, 0.033, 0.04), 0.4)
    M["glass"] = glass_mat()
    M["water"] = water_mat()
    M["fabric"] = fabric_mat()
    M["umb_grip"] = principled("UmbGrip", (0.05, 0.035, 0.025), 0.3, coat=0.8)[0]
    M["grip"] = principled("Grip", (0.02, 0.02, 0.022), 0.35, coat=0.6)[0]
    M["chrome"] = principled("Chrome", (0.7, 0.72, 0.75), 0.15, metal=1.0)[0]
    M["strip"] = emission("RoofStrip", (0.75, 0.85, 1.0), 6.0)
    M["lens"] = emission("LampLens", AMBER, 60.0)
    M["ad"] = ad_mat()
    M["map_bg"] = principled("MapBoard", (0.07, 0.075, 0.085), 0.4)[0]
    M["map_ln"] = principled("MapLine2", (0.16, 0.17, 0.19), 0.5)[0]
    M["bldg"] = principled("Building", (0.02, 0.022, 0.026), 0.7)[0]
    M["win_w"] = emission("WinWarm", (1.0, 0.7, 0.45), 0.10)
    M["win_c"] = emission("WinCool", (0.55, 0.65, 0.85), 0.06)
    M["rain"] = rain_mat()

    # 바닥: 보도(타일), 연석, 도로
    box("Sidewalk", -40, 30, -6, CURB_Y, -0.15, 0.0, M["side"])
    box("Curb", -40, 30, CURB_Y, CURB_Y + 0.16, -0.15, 0.0, M["curb"], 0.02)
    box("Road", -40, 30, CURB_Y + 0.16, 40, -0.3, -0.15, M["road"])
    # 도로 가장자리 흰 선 대신 어두운 배수 홈 줄(글자 없음)
    box("Drain", -40, 30, CURB_Y + 0.16, CURB_Y + 0.45, -0.152, -0.149, principled("Gutter", (0.02, 0.02, 0.024), 0.06)[0])

    # 쉘터 ---------------------------------------------------------------
    st = M["steel"]
    for x in (SH_X0, SH_X1):
        box(f"PostB{x}", x - 0.04, x + 0.04, SH_YB - 0.08, SH_YB, 0.0, ROOF_Z, st, 0.006)
        box(f"PostF{x}", x - 0.04, x + 0.04, 0.82, 0.90, 0.0, ROOF_Z, st, 0.006)
        box(f"Beam{x}", x - 0.04, x + 0.04, SH_YB - 0.08, SH_YF, ROOF_Z - 0.1, ROOF_Z, st, 0.006)
    box("Roof", SH_X0 - 0.15, SH_X1 + 0.15, SH_YB - 0.2, SH_YF, ROOF_Z, ROOF_Z + 0.06, M["steel_d"], 0.01)
    box("RoofFascia", SH_X0 - 0.15, SH_X1 + 0.15, SH_YF - 0.05, SH_YF + 0.02, ROOF_Z - 0.12, ROOF_Z + 0.08, st, 0.008)
    box("RoofStrip", SH_X0 + 0.2, SH_X1 - 0.2, 0.12, 0.17, ROOF_Z - 0.012, ROOF_Z, M["strip"])
    # 지붕 앞끝 물받이에서 떨어지는 물줄기는 비 메쉬에서
    # 뒤 유리 벽(세 칸)과 아래 금속 판, 위아래 레일
    box("BackKick", SH_X0, SH_X1, SH_YB - 0.05, SH_YB - 0.02, 0.0, 0.16, st, 0.004)
    for i in range(3):
        x0 = SH_X0 + i * (SH_X1 - SH_X0) / 3
        x1 = x0 + (SH_X1 - SH_X0) / 3
        box(f"Glass{i}", x0 + 0.03, x1 - 0.03, SH_YB - 0.04, SH_YB - 0.03, 0.18, ROOF_Z - 0.12, M["glass"])
        if i:
            box(f"Mullion{i}", x0 - 0.025, x0 + 0.025, SH_YB - 0.06, SH_YB - 0.01, 0.0, ROOF_Z - 0.1, st, 0.004)
    for z in (0.16, ROOF_Z - 0.14):
        box(f"Rail{z}", SH_X0, SH_X1, SH_YB - 0.06, SH_YB - 0.01, z, z + 0.035, st, 0.004)
    # 오른쪽 옆 유리
    box("SideGlass", SH_X1 - 0.005, SH_X1 + 0.005, SH_YB, 0.82, 0.18, ROOF_Z - 0.12, M["glass"])
    box("SideRail", SH_X1 - 0.02, SH_X1 + 0.02, SH_YB, 0.82, 0.16, 0.195, st, 0.004)
    # 왼쪽 끝 광고 빛 상자(글자 없음)
    box("AdFrame", SH_X0 - 0.07, SH_X0 + 0.07, SH_YB - 0.02, 0.80, 0.12, 2.25, st, 0.01)
    ad = box("AdFace", SH_X0 + 0.07, SH_X0 + 0.075, SH_YB + 0.06, 0.72, 0.22, 2.15, M["ad"])
    # 노선도 판(선과 점만)
    mx0, mx1, mz0, mz1 = -1.35, -0.70, 1.05, 1.75
    yb = SH_YB - 0.02
    box("MapBoard", mx0, mx1, yb, yb + 0.012, mz0, mz1, M["map_bg"], 0.003)
    rr = random.Random(11)
    for k in range(4):
        z = mz0 + 0.12 + k * 0.15
        box(f"MapLine{k}", mx0 + 0.06, mx1 - 0.06, yb + 0.012, yb + 0.015, z - 0.004, z + 0.004, M["map_ln"])
        for j in range(6):
            x = mx0 + 0.08 + j * (mx1 - mx0 - 0.16) / 5
            cyl(f"MapDot{k}{j}", (x, yb + 0.012, z), (x, yb + 0.017, z), 0.011, M["map_ln"], 12)
    box("MapLink", mx0 + 0.30, mx0 + 0.308, yb + 0.012, yb + 0.015, mz0 + 0.12, mz0 + 0.57, M["map_ln"])

    # 벤치: 금속 받침 둘 + 타공 느낌의 가는 판 7장
    bx0, bx1, by0, by1 = -1.15, 0.95, -0.47, -0.05
    for x in (-0.95, 0.75):
        box(f"BenchArm{x}", x - 0.03, x + 0.03, by0 - 0.06, by1 - 0.06, SEAT_Z - 0.07, SEAT_Z - 0.03, M["steel_d"], 0.006)
        box(f"BenchLeg{x}", x - 0.03, x + 0.03, by0 - 0.06, by0 - 0.0, 0.0, SEAT_Z - 0.03, M["steel_d"], 0.006)
    n = 7
    w = (by1 - by0) / n
    for i in range(n):
        y0 = by0 + i * w + 0.006
        box(f"Slat{i}", bx0, bx1, y0, y0 + w - 0.012, SEAT_Z - 0.03, SEAT_Z, st, 0.008)
    box("BenchRail", bx0, bx1, by1 - 0.02, by1, SEAT_Z - 0.06, SEAT_Z - 0.03, M["steel_d"], 0.004)
    for x in (-0.95, 0.75):                                                          # 등받이 받침
        box(f"BackPost{x}", x - 0.025, x + 0.025, by0 - 0.06, by0 - 0.02, SEAT_Z - 0.05, 0.92, M["steel_d"], 0.006)
    for z in (0.64, 0.80):                                                           # 등받이 판 둘
        box(f"BackSlat{z}", bx0, bx1, by0 - 0.02, by0 + 0.01, z - 0.06, z + 0.06, st, 0.008)

    build_umbrella(M, bx0, bx1, by0, by1)

    # 정류장 표지 기둥: 쉘터 오른쪽(화면), 가로등 빛 안. 판은 도로를 향해 은은히 빛나는 빈 판.
    px, py = -2.42, 1.22
    cyl("SignPole", (px, py, 0.0), (px, py, 2.95), 0.04, st, 20)
    cyl("SignCap", (px, py, 2.95), (px, py, 2.99), 0.05, M["steel_d"], 20)
    # 기둥 옆(화면 왼쪽, 쉘터 쪽)에 매단 깃발형 판. 글자 없이 둥근 표시와 가로 띠만.
    sx0, sx1 = px + 0.07, px + 0.47
    box("SignBlade", sx0, sx1, py - 0.02, py + 0.02, 2.28, 2.84, M["steel_d"], 0.012)
    for z in (2.36, 2.76):
        box(f"SignBracket{z}", px, sx0 + 0.01, py - 0.012, py + 0.012, z - 0.02, z + 0.02, st, 0.004)
    sign = emission("SignGlow", (0.62, 0.70, 0.86), 0.28)
    box("SignFace", sx0 + 0.03, sx1 - 0.03, py + 0.02, py + 0.024, 2.31, 2.81, sign)
    cx = (sx0 + sx1) / 2
    cyl("SignDisc", (cx, py + 0.024, 2.66), (cx, py + 0.028, 2.66), 0.09, M["steel_d"], 28)
    box("SignBar", sx0 + 0.07, sx1 - 0.07, py + 0.024, py + 0.028, 2.44, 2.47, M["steel_d"])
    box("SignBar2", sx0 + 0.07, sx1 - 0.16, py + 0.024, py + 0.028, 2.38, 2.40, M["steel_d"])
    box("SignBox", px - 0.07, px + 0.07, py - 0.05, py + 0.05, 1.25, 1.75, st, 0.01)

    # 가로등
    lx, ly = LAMP.x, CURB_Y + 0.25
    cyl("LampPole", (lx, ly, 0.0), (lx, ly, LAMP.z + 0.35), 0.07, M["steel_d"], 20)
    arm = [Vector((lx, ly, LAMP.z + 0.3)), Vector((lx, ly + 0.15, LAMP.z + 0.38)), Vector((lx, LAMP.y - 0.1, LAMP.z + 0.25)), Vector((lx, LAMP.y + 0.2, LAMP.z + 0.15))]
    tube("LampArm", arm, 0.035, M["steel_d"], 12)
    box("LampHead", lx - 0.16, lx + 0.16, LAMP.y - 0.3, LAMP.y + 0.3, LAMP.z + 0.04, LAMP.z + 0.16, M["steel_d"], 0.02)
    box("LampLens", lx - 0.13, lx + 0.13, LAMP.y - 0.26, LAMP.y + 0.26, LAMP.z + 0.025, LAMP.z + 0.04, M["lens"])

    # 먼 배경: 길 건너 건물(어두운 덩어리와 드문 창), 멀리 가로등
    rr = random.Random(3)
    x = -40
    while x < 30:
        w = rr.uniform(6, 14)
        h = rr.uniform(8, 22)
        y0 = -rr.uniform(9.0, 11.0)
        box(f"Bldg{x:.0f}", x, x + w - 0.5, y0 - 10, y0, -0.3, h, M["bldg"])
        for _ in range(rr.randint(1, 4)):
            wx = rr.uniform(x + 0.5, x + w - 2.0)
            wz = rr.uniform(1.5, min(h - 1.5, 6.0))
            if -9.0 < wx < 7.0:                     # 화면 안(쉘터 뒤·표지판 뒤)엔 네모 창을 두지 않는다
                continue
            box(f"Win{x:.0f}_{wx:.1f}", wx, wx + 1.2, y0 + 0.02, y0 + 0.05, wz, wz + 0.9, M["win_w"] if rr.random() < 0.15 else M["win_c"])
        x += w
    # 보도 뒤 쪽(쉘터 뒤) 낮은 벽
    box("BackWall", -40, 30, -6.0, -5.8, 0.0, 1.1, M["steel_d"], 0.01)          # 보도 뒤 낮은 벽
    for k, fx in enumerate((-12.0, -24.0, -36.0, 14.0)):
        cyl(f"FarPole{k}", (fx, CURB_Y + 0.25, 0.0), (fx, CURB_Y + 0.25, 5.3), 0.07, M["steel_d"], 12)
        box(f"FarLens{k}", fx - 0.13, fx + 0.13, LAMP.y - 0.26, LAMP.y + 0.26, 5.0, 5.03, M["lens"])
        L = bpy.data.lights.new(f"FarLamp{k}", 'SPOT')
        L.energy = 900
        L.color = AMBER
        L.spot_size = math.radians(95)
        L.spot_blend = 0.6
        L.shadow_soft_size = 0.15
        o = link(bpy.data.objects.new(f"FarLamp{k}", L))
        o.location = (fx, LAMP.y, 4.98)

    build_rain(M)

    # 안개 상자
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((-5 + v.co.x * 50, 6 + v.co.y * 30, 4 + v.co.z * 8.6))
    mesh_ob("Mist", bm, volume_mat())
    # 가로등 아래 짙은 안개 원뿔(빛기둥이 보이게)
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=40, radius1=3.0, radius2=0.25, depth=LAMP.z + 0.15)
    for v in bm.verts:
        v.co += Vector((LAMP.x, LAMP.y, (LAMP.z - 0.15) / 2))
    m, nt, out = nodes_mat("LampMist")
    vv = nt.nodes.new("ShaderNodeVolumePrincipled")
    vv.inputs["Color"].default_value = (0.85, 0.85, 0.85, 1)
    vv.inputs["Density"].default_value = 0.05
    vv.inputs["Anisotropy"].default_value = 0.5
    nt.links.new(vv.outputs[0], out.inputs["Volume"])
    mesh_ob("LampMist", bm, m)


def build_umbrella(M, bx0, bx1, by0, by1):
    """끈으로 묶은 장우산. 지역 +X = 손잡이 → 끝."""
    parts = []
    # 접힌 천: 8 주름, 살짝 감긴(비틀린) 별 단면
    L0, L1 = 0.17, 0.80
    NS, NT = 64, 40
    bm = bmesh.new()
    rings = []
    for i in range(NT + 1):
        t = i / NT
        x = L0 + (L1 - L0) * t
        if t < 0.12:
            r = 0.012 + (0.040 - 0.012) * math.sin(t / 0.12 * math.pi / 2)
        else:
            r = 0.040 * (1 - (t - 0.12) / 0.88) ** 0.85 + 0.006
        tw = t * 1.1
        ring = []
        for k in range(NS):
            a = 2 * math.pi * k / NS
            fold = 1 + 0.16 * abs(math.cos(4 * (a + tw)))
            sag = 1 + 0.08 * math.sin(a + 1.3)     # 한쪽이 처진 천
            rr = r * fold * sag
            ring.append(bm.verts.new((x, math.cos(a) * rr, math.sin(a) * rr)))
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(NS):
            bm.faces.new((r0[k], r0[(k + 1) % NS], r1[(k + 1) % NS], r1[k]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    canopy = mesh_ob("UmbrellaCanopy", bm, M["fabric"], smooth=True)
    parts.append(canopy)
    # 끈: 가운데쯤 띠 + 똑딱이
    t = 0.42
    xs = L0 + (L1 - L0) * t
    rs = 0.040 * (1 - (t - 0.12) / 0.88) ** 0.85 + 0.006
    band = [Vector((xs + 0.004 * math.sin(3 * a), math.cos(a) * rs * 1.2, math.sin(a) * rs * 1.2)) for a in (2 * math.pi * k / 40 for k in range(41))]
    parts.append(tube("UmbrellaStrap", band, 0.006, M["grip"], 8, cap=False))
    parts.append(cyl("UmbrellaSnap", (xs, 0, rs * 1.2), (xs, 0, rs * 1.2 + 0.006), 0.008, M["chrome"], 12))
    # 위쪽 꼭지(쇠), 아래 손잡이 쪽 대롱
    parts.append(tube("UmbrellaTip", [Vector((L1 - 0.01, 0, 0)), Vector((L1 + 0.07, 0, 0))], 0.006, M["chrome"], 12, rfun=lambda i: 0.006 if i == 0 else 0.0025))
    parts.append(cyl("UmbrellaShaft", (0.10, 0, 0), (L0 + 0.02, 0, 0), 0.007, M["chrome"], 12))
    # J 손잡이: 곧은 손잡이 0..0.11, 고리는 x<=0 쪽으로 반원(지역 +Y 쪽으로 휜다)
    R = 0.05
    pts = [Vector((0.11 - 0.11 * s, 0, 0)) for s in (0.0, 0.5, 1.0)]
    for k in range(1, 15):
        a = math.pi * k / 14
        pts.append(Vector((-R * math.sin(a), R - R * math.cos(a), 0)))
    pts.append(Vector((0.015, 2 * R, 0)))
    parts.append(tube("UmbrellaHandle", pts, 0.015, M["umb_grip"], 16))

    # 놓기: 꼭지는 벤치 앞 바닥, 몸통은 판 앞 모서리에 기대고, 손잡이는 판 위로 올라온다.
    T = Vector((0.52, 0.30, 0.004))            # 꼭지 끝
    C = Vector((0.36, by1 + 0.035, SEAT_Z + 0.03))   # 판 모서리에 닿는 곳(축)
    up = (C - T).normalized()                  # 꼭지 -> 손잡이
    X = -up                                    # 지역 +X = 손잡이 -> 꼭지
    w = Vector((1, 0, 0))
    Y = (w - w.dot(X) * X).normalized()        # 고리가 화면 왼쪽(+x)으로 휘어 옆모습이 보인다
    Z = X.cross(Y)
    rotm = Matrix((X, Y, Z)).transposed().to_4x4()
    H = T - X * 0.87                           # 지역 원점(손잡이 시작)
    Mw = Matrix.Translation(H) @ rotm
    for ob in parts:
        ob.matrix_world = Mw
    # 우산 밑 물 고임(판 위)과 벤치 앞 바닥으로 떨어진 물
    puddle(M, "SeatWater", Vector((0.30, -0.16, SEAT_Z + 0.0012)), 0.16, 0.07, 10)
    puddle(M, "FloorWater", Vector((0.52, 0.32, 0.0012)), 0.30, 0.17, -8)


def puddle(M, name, c, rx, ry, rot_deg):
    rr = random.Random(hash(name) & 0xffff)
    bm = bmesh.new()
    n = 48
    ph = [rr.uniform(0, 6.28) for _ in range(4)]
    vs = []
    for k in range(n):
        a = 2 * math.pi * k / n
        f = 1 + 0.18 * math.sin(2 * a + ph[0]) + 0.12 * math.sin(3 * a + ph[1]) + 0.08 * math.sin(5 * a + ph[2])
        vs.append(bm.verts.new((math.cos(a) * rx * f, math.sin(a) * ry * f, 0)))
    bm.faces.new(vs)
    ob = mesh_ob(name, bm, M["water"])
    ob.location = c
    ob.rotation_euler = (0, 0, math.radians(rot_deg))


def build_rain(M):
    """빗줄기: 카메라를 향한 가는 띠 수천 개. 가로등 원뿔 안은 호박빛으로 밝게, 밖은 옅은 남회색."""
    rr = random.Random(7)
    verts, faces, uvs, cols = [], [], [], []
    wind = Vector((0.10, -0.05, -1.0)).normalized()
    lamp_dir = Vector((0, 0, -1))
    N = 2500 if PREVIEW else 6000
    k = 0
    tries = 0
    while k < N and tries < N * 6:
        tries += 1
        p = Vector((rr.uniform(-9, 6), rr.uniform(-0.2, 7.5), rr.uniform(-0.15, 6.5)))
        # 지붕 아래(비가 들이치지 않는 곳)와 카메라 바로 앞 제외
        if SH_X0 - 0.2 < p.x < SH_X1 + 0.2 and p.y < SH_YF and p.z < ROOF_Z:
            continue
        if (p - CAM).length < 3.0:
            continue
        # 빛: 가로등 원뿔
        d = p - LAMP
        cosang = d.normalized().dot(lamp_dir)
        cone = max(0.0, (cosang - math.cos(math.radians(36))) / (1 - math.cos(math.radians(36))))
        lamp_term = cone ** 0.8 * min(1.0, 14.0 / max(d.length_squared, 1.0))
        # 쉘터 등 근처(지붕 앞끝 아래로 떨어지는 줄)
        near_sh = 0.0
        if SH_X0 < p.x < SH_X1 and SH_YF - 0.1 < p.y < SH_YF + 1.2 and p.z < ROOF_Z:
            near_sh = 0.5
        # 빛이 거의 없는 곳은 덜 뽑는다(보이지도 않으니)
        vis = lamp_term + near_sh * 0.3 + 0.02
        if rr.random() > min(1.0, vis * 2.0):
            continue
        L = rr.uniform(0.12, 0.24)
        wdt = (p - CAM).length * 0.000225 * rr.uniform(0.45, 0.75)      # 화면에서 1~1.5px
        to_cam = (CAM - p).normalized()
        side = wind.cross(to_cam).normalized() * wdt
        a = p
        b = p + wind * L
        base = len(verts)
        verts += [a - side, a + side, b + side, b - side]
        faces.append((base, base + 1, base + 2, base + 3))
        uvs += [(0, 0), (1, 0), (1, 1), (0, 1)]
        c = Vector((0.85, 0.90, 1.0)) * (lamp_term * 1.6 + near_sh * 0.10 + 0.012)
        cols += [c, c, c, c]
        k += 1
    # 지붕 앞끝에서 떨어지는 물줄기(굵고 촘촘한 줄)
    for i in range(40):
        x = rr.uniform(SH_X0 - 0.1, SH_X1 + 0.1)
        z = rr.uniform(0.1, ROOF_Z - 0.2)
        p = Vector((x, SH_YF + 0.03 + rr.uniform(0, 0.03), z))
        L = rr.uniform(0.22, 0.45)
        to_cam = (CAM - p).normalized()
        side = Vector((0, 0, -1)).cross(to_cam).normalized() * 0.0012
        base = len(verts)
        verts += [p - side, p + side, p + side + Vector((0, 0, -L)), p - side + Vector((0, 0, -L))]
        faces.append((base, base + 1, base + 2, base + 3))
        uvs += [(0, 0), (1, 0), (1, 1), (0, 1)]
        c = Vector((0.85, 0.90, 1.0)) * 0.10
        cols += [c, c, c, c]
    me = bpy.data.meshes.new("Rain")
    me.from_pydata([tuple(v) for v in verts], [], faces)
    uv = me.uv_layers.new(name="UVMap")
    for li, loop in enumerate(me.loops):
        uv.data[li].uv = uvs[loop.vertex_index]
    ca = me.color_attributes.new("rc", 'FLOAT_COLOR', 'POINT')
    for i, c in enumerate(cols):
        ca.data[i].color = (c.x, c.y, c.z, 1.0)
    me.materials.append(M["rain"])
    ob = link(bpy.data.objects.new("Rain", me))
    ob.visible_shadow = False
    print(f"[t05] rain streaks {len(faces)}")


def lights():
    # 가로등(호박빛 스폿)
    L = bpy.data.lights.new("Streetlamp", 'SPOT')
    L.energy = 3400
    L.color = AMBER
    L.spot_size = math.radians(80)
    L.spot_blend = 0.45
    L.shadow_soft_size = 0.18
    o = link(bpy.data.objects.new("Streetlamp", L))
    o.location = LAMP
    # 쉘터 지붕 아래 등(차가운 흰빛)
    A = bpy.data.lights.new("ShelterLight", 'AREA')
    A.shape = 'RECTANGLE'
    A.size, A.size_y = SH_X1 - SH_X0 - 0.4, 0.06
    A.energy = 60
    A.color = (0.78, 0.86, 1.0)
    o = link(bpy.data.objects.new("ShelterLight", A))
    o.location = (0.0, 0.145, ROOF_Z - 0.02)
    # 우산과 벤치에 떨어지는 지붕 아래 작은 등(차가운 흰빛, 좁은 원)
    S = bpy.data.lights.new("BenchSpot", 'SPOT')
    S.energy = 120
    S.color = (0.80, 0.87, 1.0)
    S.spot_size = math.radians(55)
    S.spot_blend = 0.8
    S.shadow_soft_size = 0.12
    o = link(bpy.data.objects.new("BenchSpot", S))
    o.location = (0.15, 0.15, ROOF_Z - 0.05)
    o.rotation_euler = (math.radians(-12), 0, 0)
    # 광고판이 뿜는 빛
    A = bpy.data.lights.new("AdGlow", 'AREA')
    A.shape = 'RECTANGLE'
    A.size, A.size_y = 1.1, 1.8
    A.energy = 8
    A.color = (0.7, 0.78, 0.92)
    o = link(bpy.data.objects.new("AdGlow", A))
    o.location = (SH_X0 + 0.09, 0.08, 1.2)
    o.rotation_euler = (0, math.radians(90), 0)
    # 도시 하늘빛(뒤에서 오는 약한 차가운 테두리 빛)
    A = bpy.data.lights.new("CityRim", 'AREA')
    A.size = 12
    A.energy = 500
    A.color = (0.45, 0.55, 0.8)
    o = link(bpy.data.objects.new("CityRim", A))
    o.location = (-4, -9, 7)
    o.rotation_euler = (math.radians(-55), 0, math.radians(15))


def camera():
    cd = bpy.data.cameras.new("Cam")
    cd.lens = 52
    cd.sensor_width = 36
    cd.dof.use_dof = True
    cd.dof.focus_distance = (FOCUS - CAM).length
    cd.dof.aperture_fstop = 2.2
    cd.dof.aperture_blades = 7
    cam = link(bpy.data.objects.new("Cam", cd))
    cam.location = CAM
    d = AIM - CAM
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    bpy.context.scene.camera = cam


def world():
    w = bpy.data.worlds.new("Night")
    w.use_nodes = True
    bg = w.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.003, 0.004, 0.007, 1)
    bg.inputs["Strength"].default_value = 1.0
    bpy.context.scene.world = w


def setup_render(path):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    p = bpy.context.preferences.addons['cycles'].preferences
    p.compute_device_type = 'METAL'
    p.get_devices()
    for d in p.devices:
        d.use = True
    sc.cycles.device = 'GPU'
    sc.cycles.samples = 96 if PREVIEW else 640
    sc.cycles.use_adaptive_sampling = True
    sc.cycles.adaptive_threshold = 0.02 if PREVIEW else 0.008
    sc.cycles.use_denoising = True
    sc.cycles.denoiser = 'OPENIMAGEDENOISE'
    sc.cycles.max_bounces = 8
    sc.cycles.transmission_bounces = 8
    sc.cycles.transparent_max_bounces = 24
    sc.cycles.volume_bounces = 0
    sc.cycles.caustics_reflective = False
    sc.cycles.caustics_refractive = False
    sc.cycles.volume_step_rate = 4.0 if PREVIEW else 2.0
    sc.cycles.blur_glossy = 1.0
    sc.render.resolution_x = 800 if PREVIEW else 1600
    sc.render.resolution_y = 450 if PREVIEW else 900
    sc.render.resolution_percentage = 100
    sc.view_settings.view_transform = 'AgX'
    for look in ("AgX - Medium High Contrast", "AgX - Base Contrast"):
        try:
            sc.view_settings.look = look
            break
        except TypeError:
            pass
    sc.view_settings.exposure = 0.0
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_depth = '8'
    sc.render.filepath = path


# ----------------------------------------------------------------------
# 후처리(numpy): 번짐(블룸), 가장자리 어둡게, 약한 필름 결
# ----------------------------------------------------------------------
def box_blur(a, r):
    if r < 1:
        return a
    for ax in (0, 1):
        c = np.cumsum(np.pad(a, [(r + 1, r) if i == ax else (0, 0) for i in range(a.ndim)], mode='edge'), axis=ax)
        hi = np.take(c, np.arange(2 * r + 1, c.shape[ax]), axis=ax)
        lo = np.take(c, np.arange(0, c.shape[ax] - 2 * r - 1), axis=ax)
        a = (hi - lo) / (2 * r + 1)
    return a


def post(src, dst, w, h):
    img = bpy.data.images.load(src)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)[..., :3]
    bpy.data.images.remove(img)
    lum = px.mean(axis=2, keepdims=True)
    hi = np.clip(px - 0.55, 0, None)
    bloom = np.zeros_like(px)
    for r, wgt in ((max(1, w // 400), 0.5), (max(2, w // 120), 0.35), (max(4, w // 40), 0.25)):
        b = hi
        for _ in range(3):
            b = box_blur(b, r)
        bloom += b * wgt
    out = px + bloom
    yy, xx = np.mgrid[0:h, 0:w]
    dx = (xx - w / 2) / (w / 2)
    dy = (yy - h / 2) / (h / 2)
    vig = 1 - 0.38 * np.clip((dx * dx * 0.8 + dy * dy) - 0.15, 0, None) ** 1.2
    out *= vig[..., None]
    grain = np.random.default_rng(5).normal(0, 0.012, (h, w, 1)).astype(np.float32)
    out = out + grain * (0.4 + lum)
    out = np.clip(out, 0, 1)
    im = bpy.data.images.new("post", w, h, alpha=True)
    rgba = np.concatenate([out, np.ones((h, w, 1), np.float32)], axis=2)
    im.pixels = rgba.ravel()
    im.filepath_raw = dst
    im.file_format = 'PNG'
    im.save()
    bpy.data.images.remove(im)


def main():
    os.makedirs(OUT, exist_ok=True)
    reset()
    build()
    lights()
    camera()
    world()
    raw = os.path.join(OUT, "_raw_preview.png" if PREVIEW else "_raw.png")
    setup_render(raw)
    t0 = time.time()
    bpy.ops.render.render(write_still=True)
    dt = time.time() - t0
    sc = bpy.context.scene
    w, h = sc.render.resolution_x, sc.render.resolution_y
    dst = os.path.join(OUT, "t05_preview.png" if PREVIEW else "t05_picture.png")
    post(raw, dst, w, h)
    if not PREVIEW:
        img = bpy.data.images.load(dst)
        px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
        cw = h * 4 // 3
        x0 = (w - cw) // 2
        crop = np.ascontiguousarray(px[:, x0:x0 + cw, :])
        im = bpy.data.images.new("crop", cw, h, alpha=True)
        im.pixels = crop.ravel()
        im.filepath_raw = os.path.join(OUT, "t05_picture_4x3.png")
        im.file_format = 'PNG'
        im.save()
    print(f"[t05] render {dt:.1f}s -> {dst}")


main()
