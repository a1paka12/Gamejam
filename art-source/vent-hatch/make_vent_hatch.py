# 환기구 해치 모델을 만들어 VentHatch.blend 와 VentHatch.fbx 로 저장한다.
#
#   /Applications/Blender.app/Contents/MacOS/Blender --background --python make_vent_hatch.py
#   ... --python make_vent_hatch.py -- --render <폴더>     (닫힘 7도 / 열림 105도 확인용 PNG 두 장)
#
# 좌표 약속 (Blender 안): X = 가로, Z = 위, -Y = 벽 바깥(앞).
# FBX 내보내기(-Z 앞, Y 위, Apply Transform)를 거치면 Unity 에서는 앞이 +Z, 위가 +Y 가 된다.
# 원점 = 구멍 중심의 벽면. Lid 오브젝트만 원점이 위쪽 경첩 축에 있다.

import bpy
import bmesh
import math
import os
import sys
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
OUT_FBX = os.path.normpath(os.path.join(HERE, "..", "..", "GameJam", "Assets", "Models", "VentHatch.fbx"))
OUT_BLEND = os.path.join(HERE, "VentHatch.blend")

# ---------------- 치수 (미터) ----------------
W, H = 0.90, 0.60          # 벽에 뚫린 구멍
RIM = 0.05                 # 테두리 굵기
FRAME_F = 0.034            # 테두리 윗면이 벽에서 나온 높이
RECESS = 0.012             # 덮개가 들어앉는 단의 폭(구멍 가장자리에서)
LEDGE_F = 0.016            # 단의 바닥 높이
LID_GAP = 0.002            # 덮개와 단 벽 사이 틈
LID_BACK_F = 0.017         # 덮개 뒷면 높이
LID_BAR = 0.035            # 덮개 틀 굵기
LID_BAND = 0.011           # 덮개 틀 바깥쪽 높은 띠의 폭
LID_INNER_F = 0.030        # 덮개 틀 안쪽 낮은 띠의 높이
SLATS = 5
SLAT_ANGLE = 38.0          # 도. 살의 위쪽 끝이 앞으로 나온다
SLAT_CHORD = 0.076
SLAT_THICK = 0.006
SLAT_F = 0.012             # 살 중심 높이
DUCT_DEPTH = 0.35
HINGE_R = 0.008
HINGE_X = 0.28             # 경첩 두 개의 가로 위치(±)
HINGE_LEN = 0.09
SCREW_R = 0.0075
SMOOTH_ANGLE = 35.0        # 이 각도보다 완만한 모서리는 부드럽게

LHW = W / 2 + RECESS - LID_GAP     # 덮개 바깥 반폭
LHH = H / 2 + RECESS - LID_GAP     # 덮개 바깥 반높이
AXIS_U = LHH + 0.006               # 경첩 축 높이
AXIS_F = FRAME_F + HINGE_R         # 경첩 축이 벽에서 나온 거리


def P(x, u, f):
    """(가로, 위, 벽 바깥) -> Blender 좌표."""
    return Vector((x, -f, u))


# ---------------- 도형 조각 ----------------
def loft_ring(bm, profile, hw, hh):
    """닫힌 단면 (o, f) 를 반폭 hw, 반높이 hh 인 직사각형 둘레로 돌린 틀."""
    loops = []
    for o, f in profile:
        a, b = hw + o, hh + o
        loops.append([bm.verts.new(P(-a, -b, f)), bm.verts.new(P(a, -b, f)),
                      bm.verts.new(P(a, b, f)), bm.verts.new(P(-a, b, f))])
    n = len(loops)
    for i in range(n):
        A, B = loops[i], loops[(i + 1) % n]
        for k in range(4):
            bm.faces.new((A[k], A[(k + 1) % 4], B[(k + 1) % 4], B[k]))


def box(bm, x0, x1, u0, u1, f0, f1):
    c = P((x0 + x1) / 2, (u0 + u1) / 2, (f0 + f1) / 2)
    m = Matrix.Translation(c) @ Matrix.Diagonal((x1 - x0, f1 - f0, u1 - u0, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)


def cyl(bm, x, u, f, axis, r, length, segs, rot=0.0):
    """axis: 'X' 가로 방향 원통, 'F' 벽 바깥 방향 원통."""
    if axis == 'X':
        rm = Matrix.Rotation(math.radians(90), 4, 'Y') @ Matrix.Rotation(rot, 4, 'Z')
    else:
        rm = Matrix.Rotation(math.radians(90), 4, 'X') @ Matrix.Rotation(rot, 4, 'Z')
    m = Matrix.Translation(P(x, u, f)) @ rm
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                          radius1=r, radius2=r, depth=length, matrix=m)


def slat(bm, u_center):
    """살 하나: 모서리를 깎은 납작한 단면을 가로로 뽑고 끝을 막는다."""
    c, t = SLAT_CHORD / 2, SLAT_THICK / 2
    k = t * 0.7
    prof = [(-c, -t + k * 0.3), (-c + k, -t), (c - k, -t), (c, -t + k * 0.3),
            (c, t - k * 0.3), (c - k, t), (-c + k, t), (-c, t - k * 0.3)]
    ang = math.radians(SLAT_ANGLE)
    x0 = -(LHW - LID_BAR) - 0.004
    x1 = -x0
    rings = []
    for x in (x0, x1):
        ring = []
        for (s, n) in prof:
            # s: 살 폭 방향(세웠을 때 위), n: 두께 방향(앞)
            u = s * math.cos(ang) - n * math.sin(ang)
            f = s * math.sin(ang) + n * math.cos(ang)
            ring.append(bm.verts.new(P(x, u_center + u, SLAT_F + f)))
        rings.append(ring)
    m = len(prof)
    for i in range(m):
        j = (i + 1) % m
        bm.faces.new((rings[0][i], rings[0][j], rings[1][j], rings[1][i]))
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[1])))


# ---------------- 오브젝트 만들기 ----------------
MATS = {}


def get_mat(name, rgb):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1.0)
    m.roughness = 0.5
    m.metallic = 0.6 if name != "Hatch_Inside" else 0.0
    MATS[name] = m
    return m


def bevelled_mesh(build, width, segments=2, angle=30.0):
    """조각 하나를 만들고 Bevel 모디파이어를 적용한 메쉬를 돌려준다."""
    me = bpy.data.meshes.new("_part")
    bm = bmesh.new()
    build(bm)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    if width <= 0:
        return me
    ob = bpy.data.objects.new("_part", me)
    bpy.context.scene.collection.objects.link(ob)
    mod = ob.modifiers.new("Bevel", 'BEVEL')
    mod.width = width
    mod.segments = segments
    mod.limit_method = 'ANGLE'
    mod.angle_limit = math.radians(angle)
    mod.use_clamp_overlap = True
    mod.harden_normals = False
    dg = bpy.context.evaluated_depsgraph_get()
    out = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    return out


def make_object(name, parts, origin=Vector((0, 0, 0))):
    """parts: (build, 재질 이름, 베벨 폭[, 세그먼트]) 목록. 원점을 origin 에 둔 오브젝트 하나로 합친다."""
    mat_names = []
    bm = bmesh.new()
    for part in parts:
        build, mat_name, width = part[0], part[1], part[2]
        segs = part[3] if len(part) > 3 else 2
        if mat_name not in mat_names:
            mat_names.append(mat_name)
        me = bevelled_mesh(build, width, segs)
        before = len(bm.faces)
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        for i in range(before, len(bm.faces)):
            bm.faces[i].material_index = mat_names.index(mat_name)
        bpy.data.meshes.remove(me)
    bmesh.ops.translate(bm, verts=bm.verts, vec=-origin)
    # 스무스 셰이딩 + 각도 기준 자동 스무스(날카로운 모서리 표시)
    lim = math.radians(SMOOTH_ANGLE)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(math.pi) < lim
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for mn in mat_names:
        me.materials.append(MATS[mn])
    ob = bpy.data.objects.new(name, me)
    ob.location = origin
    bpy.context.scene.collection.objects.link(ob)
    return ob


def build_all():
    # 빈 씬
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob)
    for me in list(bpy.data.meshes):
        bpy.data.meshes.remove(me)
    for m in list(bpy.data.materials):
        bpy.data.materials.remove(m)
    sc = bpy.context.scene
    sc.unit_settings.system = 'METRIC'
    sc.unit_settings.scale_length = 1.0

    get_mat("Hatch_Frame", (0.20, 0.22, 0.24))
    get_mat("Hatch_Slat", (0.30, 0.32, 0.34))
    get_mat("Hatch_Inside", (0.02, 0.03, 0.03))

    hw, hh = W / 2, H / 2

    # ---- Frame: 벽에 붙는 테두리, 안쪽 단, 나사, 걸쇠 받이 ----
    frame_profile = [(RIM, 0.0), (RIM, FRAME_F), (RECESS, FRAME_F), (RECESS, LEDGE_F),
                     (0.0, LEDGE_F), (0.0, 0.0)]
    sx, sy = hw + (RECESS + RIM) / 2, hh + (RECESS + RIM) / 2
    frame_parts = [(lambda bm: loft_ring(bm, frame_profile, hw, hh), "Hatch_Frame", 0.003)]
    for cx in (-sx, sx):
        for cy in (-sy, sy):
            frame_parts.append((lambda bm, cx=cx, cy=cy: cyl(bm, cx, cy, FRAME_F + 0.001, 'F', 0.011, 0.002, 16),
                                "Hatch_Slat", 0.0006, 1))
            frame_parts.append((lambda bm, cx=cx, cy=cy: cyl(bm, cx, cy, FRAME_F + 0.0045, 'F', SCREW_R, 0.005, 6, math.radians(30)),
                                "Hatch_Slat", 0.0012))
    # 걸쇠 받이 (아래 테두리 가운데)
    frame_parts.append((lambda bm: box(bm, -0.032, 0.032, -hh - 0.046, -hh - 0.030, FRAME_F - 0.001, FRAME_F + 0.006),
                        "Hatch_Slat", 0.0015))
    frame = make_object("Frame", frame_parts)

    # ---- Duct: 구멍 안쪽 덕트(안쪽을 향한 면) ----
    def duct(bm):
        box(bm, -hw, hw, -hh, hh, -DUCT_DEPTH, 0.0)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
        front = [f for f in bm.faces if abs(f.calc_center_median().y) < 1e-6]
        bmesh.ops.delete(bm, geom=front, context='FACES_ONLY')
        # 깊이 방향으로 두 번 잘라 이음매를 둔다
        for d in (0.12, 0.24):
            bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:],
                                   plane_co=(0, d, 0), plane_no=(0, 1, 0))
    duct_me = bpy.data.meshes.new("_duct")
    bm = bmesh.new()
    duct(bm)
    lim = math.radians(SMOOTH_ANGLE)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(math.pi) < lim
    bm.to_mesh(duct_me)
    bm.free()
    duct_me.materials.append(MATS["Hatch_Inside"])
    duct_me.name = "Duct"
    duct_ob = bpy.data.objects.new("Duct", duct_me)
    sc.collection.objects.link(duct_ob)

    # ---- Lid: 덮개 틀, 살, 경첩 날개(가운데 마디), 걸쇠 ----
    ohw, ohh = LHW - LID_BAR, LHH - LID_BAR   # 덮개 안쪽 구멍 반폭/반높이
    lid_profile = [(0.0, LID_BACK_F), (LID_BAR, LID_BACK_F), (LID_BAR, FRAME_F),
                   (LID_BAR - LID_BAND, FRAME_F), (LID_BAR - LID_BAND, LID_INNER_F), (0.0, LID_INNER_F)]
    lid_parts = [(lambda bm: loft_ring(bm, lid_profile, ohw, ohh), "Hatch_Frame", 0.0025)]
    step = 2 * ohh / SLATS
    for i in range(SLATS):
        uc = -ohh + step * (i + 0.5)
        lid_parts.append((lambda bm, uc=uc: slat(bm, uc), "Hatch_Slat", 0.0))
    for hx in (-HINGE_X, HINGE_X):
        k = 0.014
        lid_parts.append((lambda bm, hx=hx: cyl(bm, hx, AXIS_U, AXIS_F, 'X', HINGE_R, 2 * k - 0.001, 12),
                          "Hatch_Frame", 0.001))
        lid_parts.append((lambda bm, hx=hx: box(bm, hx - HINGE_LEN / 2, hx + HINGE_LEN / 2, LHH - 0.030, AXIS_U - 0.002,
                                                 LID_INNER_F, FRAME_F + 0.003), "Hatch_Frame", 0.0012))
    # 걸쇠: 아래 틀 가운데 판 + 앞으로 젖힌 손잡이 턱
    lid_parts.append((lambda bm: box(bm, -0.036, 0.036, -LHH + 0.004, -LHH + 0.030, FRAME_F - 0.002, FRAME_F + 0.004),
                      "Hatch_Slat", 0.0012))
    lid_parts.append((lambda bm: box(bm, -0.026, 0.026, -LHH - 0.014, -LHH + 0.010, FRAME_F + 0.004, FRAME_F + 0.012),
                      "Hatch_Slat", 0.0015))
    lid = make_object("Lid", lid_parts, origin=P(0.0, AXIS_U, AXIS_F))

    # ---- Hinge: 고정 쪽 마디 두 개, 날개, 핀, 날개 나사 ----
    hinge_parts = []
    for hx in (-HINGE_X, HINGE_X):
        kl = (HINGE_LEN / 2 - 0.016)
        for s in (-1, 1):
            cx = hx + s * (0.016 + kl / 2)
            hinge_parts.append((lambda bm, cx=cx: cyl(bm, cx, AXIS_U, AXIS_F, 'X', HINGE_R, kl, 12),
                                "Hatch_Frame", 0.001))
        hinge_parts.append((lambda bm, hx=hx: box(bm, hx - HINGE_LEN / 2, hx + HINGE_LEN / 2, AXIS_U + 0.002, hh + RIM - 0.008,
                                                   FRAME_F - 0.001, FRAME_F + 0.003), "Hatch_Frame", 0.0012))
        hinge_parts.append((lambda bm, hx=hx: cyl(bm, hx, AXIS_U, AXIS_F, 'X', 0.0035, HINGE_LEN + 0.006, 8),
                            "Hatch_Slat", 0.0))
        for s in (-1, 1):
            hinge_parts.append((lambda bm, hx=hx, s=s: cyl(bm, hx + s * 0.028, (AXIS_U + hh + RIM) / 2 + 0.002, FRAME_F + 0.004,
                                                        'F', 0.004, 0.003, 8), "Hatch_Slat", 0.0008))
    hinge = make_object("Hinge", hinge_parts)

    objs = [frame, duct_ob, lid, hinge]

    # 스마트 UV
    for ob in objs:
        bpy.ops.object.select_all(action='DESELECT')
        ob.select_set(True)
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.01)
        bpy.ops.object.mode_set(mode='OBJECT')
    return objs


def export(objs):
    bpy.context.preferences.filepaths.save_version = 0   # .blend1 백업을 만들지 않는다
    bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objs:
        ob.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=OUT_FBX,
        use_selection=True,
        object_types={'MESH'},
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
    print("[hatch] saved", OUT_BLEND)
    print("[hatch] exported", OUT_FBX)


# ---------------- 확인용 렌더 ----------------
def render(objs, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    sc = bpy.context.scene
    lid = bpy.data.objects["Lid"]

    # 벽(구멍 뚫린 판) - 렌더 전용, 저장하지 않는다
    wme = bpy.data.meshes.new("_wall")
    bm = bmesh.new()
    a, b = 1.3, 0.8
    hw, hh = W / 2, H / 2
    outer = [(-a, -b), (a, -b), (a, b), (-a, b)]
    inner = [(-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh)]
    vo = [bm.verts.new(P(x, u, 0.0)) for x, u in outer]
    vi = [bm.verts.new(P(x, u, 0.0)) for x, u in inner]
    for k in range(4):
        bm.faces.new((vo[k], vo[(k + 1) % 4], vi[(k + 1) % 4], vi[k]))
    floor = [bm.verts.new(P(x, -b, f)) for x, f in ((-a, 0.0), (a, 0.0), (a, 1.2), (-a, 1.2))]
    bm.faces.new(floor)
    for f in bm.faces:
        f.normal_update()
        want = Vector((0, -1, 0)) if abs(f.normal.z) < 0.5 else Vector((0, 0, 1))
        if f.normal.dot(want) < 0:
            f.normal_flip()
    bm.to_mesh(wme)
    bm.free()
    wmat = bpy.data.materials.new("_WallMat")
    wmat.diffuse_color = (0.42, 0.42, 0.40, 1.0)
    wme.materials.append(wmat)
    wall = bpy.data.objects.new("_Wall", wme)
    sc.collection.objects.link(wall)

    cam_data = bpy.data.cameras.new("_Cam")
    cam_data.lens = 40
    cam = bpy.data.objects.new("_Cam", cam_data)
    sc.collection.objects.link(cam)
    cam.location = P(1.25, 0.45, 2.3)
    target = P(0.0, 0.12, 0.15)
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam

    try:
        sc.render.engine = 'BLENDER_WORKBENCH'
        sh = sc.display.shading
        sh.light = 'STUDIO'
        sh.color_type = 'MATERIAL'
        sh.show_cavity = True
        sh.cavity_type = 'BOTH'
        sh.show_shadows = True
        sh.show_backface_culling = True   # 뒤집힌 면이 있으면 구멍으로 보인다
        sh.background_type = 'VIEWPORT' if hasattr(sh, 'background_type') else None
        sh.background_color = (0.05, 0.055, 0.06)
    except Exception as ex:
        print("[hatch] workbench setup:", ex)
    if sc.world is None:
        sc.world = bpy.data.worlds.new("_World")
    sc.world.color = (0.05, 0.055, 0.06)
    sc.render.resolution_x = 1280
    sc.render.resolution_y = 900
    sc.render.film_transparent = False
    sc.render.image_settings.file_format = 'PNG'

    for label, deg in (("closed_7deg", 7.0), ("open_105deg", 105.0)):
        # Blender 의 X 축 기준 음의 회전 = 덮개 아랫단이 벽 바깥(-Y)으로 나온다
        lid.rotation_euler = (math.radians(-deg), 0.0, 0.0)
        sc.render.filepath = os.path.join(out_dir, f"hatch_{label}.png")
        bpy.ops.render.render(write_still=True)
        print("[hatch] rendered", sc.render.filepath)
    lid.rotation_euler = (0.0, 0.0, 0.0)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    objs = build_all()
    tris = 0
    for ob in objs:
        ob.data.calc_loop_triangles()
        n = len(ob.data.loop_triangles)
        tris += n
        print(f"[hatch] {ob.name}: {n} tris, origin {tuple(round(c, 4) for c in ob.location)}")
    print(f"[hatch] total tris {tris}")
    export(objs)
    if "--render" in argv:
        render(objs, argv[argv.index("--render") + 1])


main()
