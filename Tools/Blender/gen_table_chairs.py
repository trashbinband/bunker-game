# Генерация стола из досок и стульев для "бункера" (стилизованный low-poly, v2).
# Процедурная текстура дерева -> запекается в PNG для Unity. Превью-рендеры комнаты.
# Запуск: python gen_table_chairs.py   (модуль bpy)   или   blender -b -P gen_table_chairs.py
import bpy, bmesh, random, math, os, sys
from mathutils import Vector

random.seed(7)
bpy.ops.wm.read_factory_settings(use_empty=True)
OUT = os.path.dirname(os.path.abspath(__file__))
FAST = "--fast" in sys.argv          # быстрые черновые рендеры
SAMPLES = 24 if FAST else 72

# ======================= МАТЕРИАЛЫ =======================
def srgb(h):
    h = h.lstrip('#'); c = [int(h[i:i+2], 16)/255 for i in (0, 2, 4)]
    return tuple(((x+0.055)/1.055)**2.4 if x > 0.04045 else x/12.92 for x in c)

def scale_rgb(c, k): return tuple(min(1.0, x*k) for x in c)

def sock(node, name, kind=None, out=False):
    for s in (node.outputs if out else node.inputs):
        if s.name == name and (kind is None or s.type == kind): return s
    raise KeyError(name)

def new_mat(name):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; bsdf = nt.nodes["Principled BSDF"]
    return m, nt, bsdf

def mix_rgb(nt, a, b, fac, blend='MIX'):
    n = nt.nodes.new("ShaderNodeMix"); n.data_type = 'RGBA'; n.blend_type = blend
    L = nt.links
    if isinstance(fac, float): n.inputs[0].default_value = fac
    else: L.new(fac, n.inputs[0])
    for s, v in ((sock(n, "A", 'RGBA'), a), (sock(n, "B", 'RGBA'), b)):
        if isinstance(v, tuple): s.default_value = (*v, 1) if len(v) == 3 else v
        else: L.new(v, s)
    return sock(n, "Result", 'RGBA', out=True)

def ramp(nt, fac, stops, interp='CONSTANT'):
    r = nt.nodes.new("ShaderNodeValToRGB"); cr = r.color_ramp; cr.interpolation = interp
    while len(cr.elements) < len(stops): cr.elements.new(0.5)
    for el, (p, c) in zip(cr.elements, stops):
        el.position = p; el.color = (*c, 1) if len(c) == 3 else c
    nt.links.new(fac, r.inputs[0]); return r.outputs[0]

def ao_grime(nt, color, strength=0.45, dist=0.12):
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion"); ao.inputs["Distance"].default_value = dist
    g = ramp(nt, ao.outputs["AO"], [(0.0, (1-strength,)*3), (1.0, (1, 1, 1))], 'LINEAR')
    return mix_rgb(nt, color, g, 1.0, 'MULTIPLY')

def wood_mat(name, hexc, contrast=1.0, grain=(1.4, 16.0), rough=0.82):
    """Стилизованное дерево: плоские полосы волокон (posterize) + пятна + грязь в углах."""
    m, nt, bsdf = new_mat(name); L = nt.links
    base = srgb(hexc)
    uv = nt.nodes.new("ShaderNodeUVMap"); uv.uv_map = "WoodUV"
    mp = nt.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (grain[0], grain[1], 1)
    L.new(uv.outputs[0], mp.inputs[0])
    wv = nt.nodes.new("ShaderNodeTexWave"); wv.wave_type = 'BANDS'; wv.bands_direction = 'Y'
    wv.inputs["Scale"].default_value = 1.0; wv.inputs["Distortion"].default_value = 5.0
    wv.inputs["Detail"].default_value = 3.0; wv.inputs["Detail Scale"].default_value = 1.2
    L.new(mp.outputs[0], wv.inputs["Vector"])
    k = 0.28*contrast
    grain_col = ramp(nt, wv.outputs["Fac"], [(0.0, scale_rgb(base, 1-k)), (0.30, base),
                                             (0.62, scale_rgb(base, 1+k*0.6)), (0.86, scale_rgb(base, 1-k*0.5))])
    # крупные пятна/потёртости
    nz = nt.nodes.new("ShaderNodeTexNoise"); nz.inputs["Scale"].default_value = 1.6
    nz.inputs["Detail"].default_value = 2.0; L.new(mp.outputs[0], nz.inputs["Vector"])
    stain = ramp(nt, nz.outputs["Fac"], [(0.0, (1, 1, 1)), (0.62, (1, 1, 1)), (0.72, (0.78, 0.74, 0.70))])
    col = mix_rgb(nt, grain_col, stain, 1.0, 'MULTIPLY')
    col = ao_grime(nt, col, 0.5, 0.1)
    L.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = rough
    return m

def paint_mat(name, hexc, chip_hex="#3b3530", chip=0.70, scale=9.0, rough=0.65):
    """Крашеный металл со сколами (каркасы стульев, трубы)."""
    m, nt, bsdf = new_mat(name); L = nt.links
    tc = nt.nodes.new("ShaderNodeTexCoord")
    nz = nt.nodes.new("ShaderNodeTexNoise"); nz.inputs["Scale"].default_value = scale
    nz.inputs["Detail"].default_value = 6.0; nz.inputs["Roughness"].default_value = 0.65
    L.new(tc.outputs["Object"], nz.inputs["Vector"])
    base = srgb(hexc)
    col = ramp(nt, nz.outputs["Fac"], [(0.0, scale_rgb(base, 0.9)), (0.45, base),
                                       (chip, srgb(chip_hex))])
    col = ao_grime(nt, col, 0.4, 0.08)
    L.new(col, bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = rough
    return m

def flat_mat(name, rgb, rough=0.8, metal=0.0, emit=None, strength=0.0):
    m, nt, bsdf = new_mat(name)
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Roughness"].default_value = rough; bsdf.inputs["Metallic"].default_value = metal
    if emit:
        bsdf.inputs["Emission Color"].default_value = (*emit, 1)
        bsdf.inputs["Emission Strength"].default_value = strength
    return m

def concrete_mat(name, hexc, scale=1.2, var=0.18):
    m, nt, bsdf = new_mat(name); L = nt.links
    tc = nt.nodes.new("ShaderNodeTexCoord")
    nz = nt.nodes.new("ShaderNodeTexNoise"); nz.inputs["Scale"].default_value = scale
    nz.inputs["Detail"].default_value = 4.0
    L.new(tc.outputs["Object"], nz.inputs["Vector"])
    b = srgb(hexc)
    col = ramp(nt, nz.outputs["Fac"], [(0.0, scale_rgb(b, 1-var)), (0.4, b), (0.6, scale_rgb(b, 1+var*0.5)),
                                       (0.75, scale_rgb(b, 1-var*1.4))])
    col = ao_grime(nt, col, 0.55, 0.35)
    L.new(col, bsdf.inputs["Base Color"]); bsdf.inputs["Roughness"].default_value = 0.95
    return m

WOOD = [wood_mat("Wood_A", "#9a6a3c"), wood_mat("Wood_B", "#7f5530"),
        wood_mat("Wood_C", "#a87a4b"), wood_mat("Wood_Dark", "#5a3b21", 0.8)]
NAIL = flat_mat("Metal_Nail", srgb("#2e2a27"), 0.5, 0.8)
PAINT_GREEN = paint_mat("Paint_Green", "#5c7760")
PAINT_TEAL = paint_mat("Paint_Teal", "#6d8d87", chip=0.72)
PLY = wood_mat("Plywood", "#b98b57", 0.45, grain=(0.8, 6.0))
PLY_PAINT = paint_mat("Plywood_Painted", "#83a08a", chip_hex="#b48a58", chip=0.74, scale=5.0, rough=0.8)

# ======================= ГЕОМЕТРИЯ =======================
def wood_uv(bm, size):
    """UV, где U идёт вдоль длинной оси детали -> волокна вдоль доски."""
    lay = bm.loops.layers.uv.get("WoodUV") or bm.loops.layers.uv.new("WoodUV")
    a = max(range(3), key=lambda i: size[i])
    off = (random.uniform(0, 10), random.uniform(0, 10))
    bm.normal_update()
    for f in bm.faces:
        k = max(range(3), key=lambda i: abs(f.normal[i]))
        if k == a: u, v = [i for i in range(3) if i != a]
        else: u, v = a, [i for i in range(3) if i not in (a, k)][0]
        for lp in f.loops:
            lp[lay].uv = (lp.vert.co[u] + off[0], lp.vert.co[v] + off[1])

def link_mesh(name, bm, loc, rot, material):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.location = loc; ob.rotation_euler = rot
    if material: me.materials.append(material)
    return ob

def box(name, size, loc, rot=(0, 0, 0), material=None, cuts=0, jitter=0.0, bevel=0.006):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if cuts:
        axis = max(range(3), key=lambda i: size[i])
        edges = [e for e in bm.edges if abs((e.verts[0].co - e.verts[1].co)[axis]) > 1e-6]
        bmesh.ops.subdivide_edges(bm, edges=edges, cuts=cuts, use_grid_fill=True)
    if jitter:
        for v in bm.verts:
            v.co += Vector([random.uniform(-jitter, jitter) for _ in range(3)])
    wood_uv(bm, size)
    ob = link_mesh(name, bm, loc, rot, material)
    if bevel:
        md = ob.modifiers.new("bevel", 'BEVEL'); md.width = bevel; md.segments = 1
        md.limit_method = 'ANGLE'
    return ob

def cyl(name, r, depth, loc, rot=(0, 0, 0), material=None, verts=8, r2=None, caps=True):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, segments=verts, radius1=r, radius2=r if r2 is None else r2, depth=depth)
    wood_uv(bm, (r, r, depth))
    return link_mesh(name, bm, loc, rot, material)

def torus(name, R, r, loc, rot, material, seg=12, rseg=6):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r, major_segments=seg,
                                     minor_segments=rseg, location=loc, rotation=rot)
    ob = bpy.context.active_object; ob.name = name; ob.data.materials.append(material)
    for l in list(ob.data.uv_layers): ob.data.uv_layers.remove(l)
    ob.data.uv_layers.new(name="WoodUV")
    return ob

def tube(name, pts, r, material):
    cu = bpy.data.curves.new(name, 'CURVE'); cu.dimensions = '3D'
    sp = cu.splines.new('POLY'); sp.points.add(len(pts)-1)
    for p, c in zip(sp.points, pts): p.co = (*c, 1)
    cu.bevel_depth = r; cu.bevel_resolution = 1; cu.use_fill_caps = True
    ob = bpy.data.objects.new(name, cu); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(material)
    for o in bpy.context.selected_objects: o.select_set(False)
    bpy.context.view_layer.objects.active = ob; ob.select_set(True)
    bpy.ops.object.convert(target='MESH')
    ob = bpy.context.active_object
    for l in list(ob.data.uv_layers): ob.data.uv_layers.remove(l)
    ob.data.uv_layers.new(name="WoodUV")
    return ob

def join(parts, name):
    for o in bpy.context.selected_objects: o.select_set(False)
    for p in parts:
        p.select_set(True); bpy.context.view_layer.objects.active = p
        bpy.ops.object.convert(target='MESH')
        p.select_set(False)
    for p in parts: p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    ob = bpy.context.active_object; ob.name = name; ob.data.name = name
    for poly in ob.data.polygons: poly.use_smooth = False
    zmin = min((ob.matrix_world @ v.co).z for v in ob.data.vertices)
    c = sum((ob.matrix_world @ v.co for v in ob.data.vertices), Vector()) / len(ob.data.vertices)
    bpy.context.scene.cursor.location = (c.x, c.y, zmin)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.context.scene.cursor.location = (0, 0, 0)
    ob.select_set(False)
    return ob

def wood(): return random.choice(WOOD[:3])

# ---------- СТОЛ ----------
def make_table(L=3.2, W=1.1, H=0.78):
    parts = []; n = 6; gap = 0.009; t = 0.045
    pw = (W - gap*(n-1)) / n; top_z = H - t/2
    cleats = (-L/2+0.18, -0.55, 0.55, L/2-0.18)
    for i in range(n):
        y = -W/2 + pw/2 + i*(pw+gap)
        l = L + random.uniform(-0.04, 0.04); x = random.uniform(-0.02, 0.02)
        parts.append(box(f"plank{i}", (l, pw*random.uniform(0.94, 1.0), t), (x, y, top_z + random.uniform(-0.004, 0.004)),
                         (random.uniform(-0.006, 0.006), random.uniform(-0.004, 0.004), random.uniform(-0.004, 0.004)),
                         wood(), cuts=4, jitter=0.0035, bevel=0.007))
        for cx in cleats:
            for dy in (-pw*0.25, pw*0.25):
                parts.append(cyl("nail", 0.006, 0.004, (cx+x, y+dy, top_z+t/2+0.001), material=NAIL, verts=6))
    for cx in cleats:
        parts.append(box("cleat", (0.09, W-0.06, 0.05), (cx, 0, H-t-0.025), material=WOOD[3], jitter=0.002))
    for sy in (-1, 1):
        parts.append(box("apron", (L-0.3, 0.035, 0.11), (0, sy*(W/2-0.12), H-t-0.07), material=wood(), cuts=3, jitter=0.002))
    leg = 0.095
    for sx in (-1, 1):
        for sy in (-1, 1):
            parts.append(box("leg", (leg, leg, H-t-0.01), (sx*(L/2-0.24), sy*(W/2-0.16), (H-t)/2),
                             (random.uniform(-0.01, 0.01), random.uniform(-0.01, 0.01), random.uniform(-0.04, 0.04)),
                             wood(), cuts=3, jitter=0.002, bevel=0.01))
        parts.append(box("stretcher", (0.06, W-0.32, 0.06), (sx*(L/2-0.24), 0, 0.16), material=wood(), jitter=0.002))
    parts.append(box("stretcher_long", (L-0.48, 0.07, 0.06), (0, 0, 0.16), material=WOOD[3], cuts=3, jitter=0.003))
    return join(parts, "Table_Planks")

# ---------- СТУЛ 1: деревянный ----------
def make_chair_wood():
    parts = []; S = 0.44; h = 0.45; leg = 0.045
    for i in range(3):
        y = -S/2 + S/6 + i*S/3
        parts.append(box("seat", (S+random.uniform(-0.01, 0.015), S/3-0.008, 0.028),
                         (random.uniform(-0.005, 0.005), y, h), (0, 0, random.uniform(-0.02, 0.02)), wood(), jitter=0.002))
    for sx in (-1, 1):
        for sy in (-1, 1):
            hh = 0.92 if sy > 0 else h-0.014
            parts.append(box("leg", (leg, leg, hh), (sx*(S/2-0.03), sy*(S/2-0.03), hh/2),
                             (random.uniform(-0.015, 0.015), 0, 0), wood(), jitter=0.0015))
        parts.append(box("rung", (0.03, S-0.06, 0.03), (sx*(S/2-0.03), 0, 0.17), material=WOOD[3]))
    for z in (0.66, 0.84):
        parts.append(box("back", (S+0.02, 0.022, 0.08), (0, S/2, z),
                         (0, random.uniform(-0.05, 0.05), 0), wood(), jitter=0.002))
    parts.append(box("rung_f", (S-0.06, 0.03, 0.03), (0, -(S/2-0.03), 0.24), material=WOOD[3]))
    return join(parts, "Chair_Wood")

# ---------- СТУЛ 2: металл + фанера ----------
def make_chair_metal(name, frame_mat, ply):
    parts = []; S = 0.42; h = 0.46; r = 0.011
    for sx in (-1, 1):
        x = sx*(S/2-0.02)
        parts.append(tube("side", [(x, -S/2+0.02, 0.0), (x, -S/2+0.02, h-0.02), (x, S/2-0.02, h-0.02),
                                    (x, S/2-0.02, 0.0)], r, frame_mat))
        parts.append(tube("backpost", [(x, S/2-0.02, h-0.02), (x, S/2+0.03, 0.84)], r, frame_mat))
    for yy in (-S/2+0.02, S/2-0.02):
        parts.append(tube("rung", [(-S/2+0.02, yy, 0.16), (S/2-0.02, yy, 0.16)], r*0.8, frame_mat))
    parts.append(box("seat", (S+0.02, S+0.02, 0.018), (0, 0, h), material=ply, bevel=0.005))
    parts.append(box("back", (S+0.02, 0.016, 0.2), (0, S/2+0.022, 0.73), (math.radians(-8), 0, 0), ply, bevel=0.005))
    for sx in (-1, 1):
        for yy in (-0.12, 0.12):
            parts.append(cyl("rivet", 0.008, 0.004, (sx*(S/2-0.02), yy, h+0.01), material=NAIL, verts=6))
    return join(parts, name)

# ======================= ЗАПЕКАНИЕ ДЛЯ UNITY =======================
def bake_and_export(ob, res):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 16
    me = ob.data
    bu = me.uv_layers.new(name="BakeUV"); me.uv_layers.active = bu
    for o in bpy.context.selected_objects: o.select_set(False)
    bpy.context.view_layer.objects.active = ob; ob.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.004)
    bpy.ops.object.mode_set(mode='OBJECT')
    img = bpy.data.images.new(f"{ob.name}_Albedo", res, res)
    added = []
    for m in me.materials:
        n = m.node_tree.nodes.new("ShaderNodeTexImage"); n.image = img
        m.node_tree.nodes.active = n; added.append((m, n))
    bpy.ops.object.bake(type='DIFFUSE', pass_filter={'COLOR'}, margin=8, use_clear=True)
    path = os.path.join(OUT, f"{ob.name}_Albedo.png")
    img.filepath_raw = path; img.file_format = 'PNG'; img.save()
    for m, n in added: m.node_tree.nodes.remove(n)
    # копия для экспорта: один материал, одна UV
    dup = ob.copy(); dup.data = me.copy(); bpy.context.collection.objects.link(dup)
    dup.data.uv_layers.remove(dup.data.uv_layers["WoodUV"])
    bm_mat, nt, bsdf = new_mat(f"M_{ob.name}")
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = img
    nt.links.new(tex.outputs[0], bsdf.inputs["Base Color"]); bsdf.inputs["Roughness"].default_value = 0.8
    dup.data.materials.clear(); dup.data.materials.append(bm_mat)
    for p in dup.data.polygons: p.material_index = 0
    dup.location = (0, 0, 0)
    for o in bpy.context.selected_objects: o.select_set(False)
    dup.select_set(True); bpy.context.view_layer.objects.active = dup
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, f"{ob.name}.fbx"), use_selection=True,
                             apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             mesh_smooth_type='FACE', path_mode='COPY', embed_textures=True)
    bpy.data.objects.remove(dup)
    me.uv_layers.active = me.uv_layers["WoodUV"]

# ======================= ПРЕВЬЮ-КОМНАТА =======================
def preview_scene():
    floor_m = concrete_mat("Concrete_Floor", "#4d4a45", 1.5, 0.22)
    wall_m = concrete_mat("Concrete_Wall", "#7f7e76", 0.9, 0.16)
    ceil_m = concrete_mat("Concrete_Ceiling", "#5e5a52", 1.0, 0.15)
    green_m = concrete_mat("Wall_Green", "#4c6a57", 1.3, 0.12)
    pipe_m = paint_mat("Pipe_Yellow", "#b38b3f", chip_hex="#5a3f2a", chip=0.68, scale=4.0, rough=0.55)
    pipe_d = paint_mat("Pipe_Grey", "#5c6460", chip=0.75, scale=4.0)
    valve_m = paint_mat("Valve_Red", "#9a2e22", chip=0.7)
    X0, X1, Y, Z = -3.4, 4.4, 3.0, 3.0
    box("Floor", (X1-X0, 2*Y, 0.1), ((X0+X1)/2, 0, -0.05), material=floor_m, bevel=0)
    box("Ceiling", (X1-X0, 2*Y, 0.1), ((X0+X1)/2, 0, Z+0.05), material=ceil_m, bevel=0)
    for sy in (-1, 1):
        box("Wall", (X1-X0, 0.2, Z), ((X0+X1)/2, sy*(Y+0.1), Z/2), material=wall_m, bevel=0)
        box("WallGreen", (X1-X0, 0.04, 1.25), ((X0+X1)/2, sy*(Y-0.02), 0.625), material=green_m, bevel=0)
        # трубы вдоль длинных стен
        cyl("Pipe", 0.085, X1-X0, ((X0+X1)/2, sy*(Y-0.16), 2.68), (0, math.radians(90), 0), pipe_m, 10)
        cyl("Pipe", 0.05, X1-X0, ((X0+X1)/2, sy*(Y-0.12), 2.42), (0, math.radians(90), 0), pipe_d, 8)
        for x in range(-3, 5):
            box("Bracket", (0.05, 0.22, 0.03), (x, sy*(Y-0.1), 2.58), material=pipe_d, bevel=0.004)
    box("WallEnd", (0.2, 2*Y, Z), (X0-0.1, 0, Z/2), material=wall_m, bevel=0)
    box("WallEndGreen", (0.04, 2*Y, 1.25), (X0+0.02, 0, 0.625), material=green_m, bevel=0)
    box("WallBack", (0.2, 2*Y, Z), (X1+0.1, 0, Z/2), material=wall_m, bevel=0)
    cyl("PipeEnd", 0.085, 2*Y, (X0+0.16, 0, 2.68), (math.radians(90), 0, 0), pipe_m, 10)
    cyl("PipeDown", 0.05, 2.4, (X0+0.15, 2.45, 1.4), material=pipe_d, verts=8)
    torus("Valve", 0.12, 0.018, (X0+0.27, 2.45, 1.55), (0, math.radians(90), 0), valve_m)
    cyl("ValveStem", 0.015, 0.12, (X0+0.21, 2.45, 1.55), (0, math.radians(90), 0), pipe_d, 6)
    # подвесная лампа
    shade_m = paint_mat("Lamp_Shade", "#3f4a40", chip=0.78, scale=6.0, rough=0.5)
    bulb_m = flat_mat("Bulb", (1, 0.7, 0.35), emit=(1, 0.6, 0.25), strength=40)
    sh = cyl("LampShade", 0.36, 0.2, (0, 0, 2.2), material=shade_m, verts=14, r2=0.07, caps=False)
    sh.modifiers.new("s", 'SOLIDIFY').thickness = 0.008
    cyl("Cord", 0.006, 0.7, (0, 0, 2.65), material=NAIL, verts=6)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=0.055, location=(0, 0, 2.12))
    bpy.context.active_object.data.materials.append(bulb_m)
    # настенные плафоны
    cage_m = flat_mat("Cage", srgb("#2c2a26"), 0.5, 0.7)
    glass_m = flat_mat("BulkGlass", (1, 0.75, 0.4), emit=(1, 0.62, 0.3), strength=18)
    lamps = [(X0+0.12, -2.3, 2.0), (1.6, Y-0.12, 2.0), (-1.6, -Y+0.12, 2.0)]
    for i, p in enumerate(lamps):
        rot = (0, math.radians(90), 0) if i == 0 else (math.radians(90), 0, 0)
        cyl("BulkLamp", 0.09, 0.12, p, rot, glass_m, 10)
        torus("BulkCage", 0.1, 0.012, p, rot, cage_m, 10, 4)
    def light(kind, loc, energy, color, size=0.1, rot=None, **kw):
        d = bpy.data.lights.new(kind, kind); d.energy = energy; d.color = color
        if kind == 'AREA': d.size = size
        else: d.shadow_soft_size = size
        for k, v in kw.items(): setattr(d, k, v)
        o = bpy.data.objects.new(kind, d); bpy.context.collection.objects.link(o); o.location = loc
        if rot: o.rotation_euler = rot
        return o
    amber = (1.0, 0.58, 0.26)
    light('SPOT', (0, 0, 2.1), 420, amber, 0.12, spot_size=math.radians(110), spot_blend=0.7)
    light('POINT', (0, 0, 2.28), 40, amber, 0.3)              # подсветка потолка над абажуром
    light('POINT', (-0.55, 0.15, 0.9), 14, (1, 0.52, 0.2), 0.04)  # керосинка
    for p in lamps:
        q = Vector(p); q += Vector((0.15 if p[0] < -3 else 0, -0.15 if p[1] > 2 else (0.15 if p[1] < -2 else 0), 0))
        light('POINT', q, 55, amber, 0.12)
    light('AREA', (3.6, 0, 2.9), 45, (0.38, 0.6, 0.68), 2.5, rot=(0, math.radians(-30), 0))  # холодный заполняющий
    # лёгкая дымка
    bpy.ops.mesh.primitive_cube_add(location=((X0+X1)/2, 0, Z/2))
    vol = bpy.context.active_object; vol.name = "Haze"; vol.scale = ((X1-X0)/2-0.05, Y-0.05, Z/2-0.02)
    vm = bpy.data.materials.new("Haze"); vm.use_nodes = True; nt = vm.node_tree
    nt.nodes.remove(nt.nodes["Principled BSDF"])
    pv = nt.nodes.new("ShaderNodeVolumePrincipled"); pv.inputs["Density"].default_value = 0.018
    pv.inputs["Color"].default_value = (0.95, 0.9, 0.85, 1)
    nt.links.new(pv.outputs[0], nt.nodes["Material Output"].inputs["Volume"])
    vol.data.materials.append(vm)
    w = bpy.data.worlds.new("W"); bpy.context.scene.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[1].default_value = 0.0

def render(path, cam_loc, target, lens):
    sc = bpy.context.scene
    cam = bpy.data.objects.get("Cam")
    if not cam:
        cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam)
    sc.camera = cam; cam.data.lens = lens; cam.location = cam_loc
    cam.rotation_euler = (Vector(target) - Vector(cam_loc)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = SAMPLES
    sc.cycles.use_denoising = True; sc.cycles.volume_step_rate = 4.0
    sc.cycles.max_bounces = 6
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    sc.view_settings.view_transform = 'AgX'; sc.view_settings.look = 'AgX - Medium High Contrast'
    sc.view_settings.exposure = 0.3
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)

# ======================= ДЕТАЛИ КОМНАТЫ =======================
TEX = os.path.join(OUT, "textures")

def img_mat(name, file, rough=0.85, emit=0.0):
    m, nt, bsdf = new_mat(name)
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(TEX, file))
    uv = nt.nodes.new("ShaderNodeUVMap"); uv.uv_map = "WoodUV"; nt.links.new(uv.outputs[0], t.inputs[0])
    nt.links.new(t.outputs[0], bsdf.inputs["Base Color"]); bsdf.inputs["Roughness"].default_value = rough
    if emit:
        nt.links.new(t.outputs[0], bsdf.inputs["Emission Color"]); bsdf.inputs["Emission Strength"].default_value = emit
    return m

def img_plane(name, w, h, center, u_dir, material, normal_push=0.0, bend=0.0):
    """Плоскость w*h с UV 0..1; u_dir — направление 'вправо' для зрителя, верх — +Z (или задан)."""
    c = Vector(center); u = Vector(u_dir).normalized(); v = Vector((0, 0, 1))
    bm = bmesh.new(); lay = bm.loops.layers.uv.new("WoodUV")
    nx, ny = 4, 4
    grid = [[bm.verts.new(c + u*(w*(i/nx-0.5)) + v*(h*(j/ny-0.5)) +
                          u.cross(v)*(-bend*math.sin(math.pi*i/nx)*0.5)) for j in range(ny+1)] for i in range(nx+1)]
    for i in range(nx):
        for j in range(ny):
            f = bm.faces.new((grid[i][j], grid[i+1][j], grid[i+1][j+1], grid[i][j+1]))
            for lp, (a, b) in zip(f.loops, ((i, j), (i+1, j), (i+1, j+1), (i, j+1))):
                lp[lay].uv = (a/nx, b/ny)
    return link_mesh(name, bm, (0, 0, 0), (0, 0, 0), material)

def flat_img_plane(name, w, d, center, rz, material):
    """Горизонтальная картинка на столе."""
    c = Vector(center); bm = bmesh.new(); lay = bm.loops.layers.uv.new("WoodUV")
    cs, sn = math.cos(rz), math.sin(rz)
    pts = [(-w/2, -d/2), (w/2, -d/2), (w/2, d/2), (-w/2, d/2)]
    vs = [bm.verts.new(c + Vector((x*cs - y*sn, x*sn + y*cs, 0))) for x, y in pts]
    f = bm.faces.new(vs)
    for lp, uv in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): lp[lay].uv = uv
    return link_mesh(name, bm, (0, 0, 0), (0, 0, 0), material)

def rounded_prism(name, w, h, r, depth, loc, material, seg=5, bevel=0.01):
    """Скруглённый прямоугольник в плоскости YZ, выдавленный по X (для гермодвери)."""
    bm = bmesh.new(); pts = []
    for cx, cz, a0 in ((w/2-r, h/2-r, 0), (-w/2+r, h/2-r, 90), (-w/2+r, -h/2+r, 180), (w/2-r, -h/2+r, 270)):
        for k in range(seg+1):
            a = math.radians(a0 + 90*k/seg); pts.append((cx + r*math.cos(a), cz + r*math.sin(a)))
    vs = [bm.verts.new((0, y, z)) for y, z in pts]
    f = bm.faces.new(vs)
    ext = bmesh.ops.extrude_face_region(bm, geom=[f])
    bmesh.ops.translate(bm, vec=(depth, 0, 0), verts=[e for e in ext["geom"] if isinstance(e, bmesh.types.BMVert)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    wood_uv(bm, (depth, w, h))
    ob = link_mesh(name, bm, loc, (0, 0, 0), material)
    if bevel:
        md = ob.modifiers.new("bevel", 'BEVEL'); md.width = bevel; md.segments = 1; md.limit_method = 'ANGLE'
    return ob

def crate(loc, size, rz=0.0):
    sx, sy, sz = size; parts = []; m = wood()
    parts.append(box("core", (sx-0.03, sy-0.03, sz-0.02), (0, 0, sz/2), material=WOOD[3], bevel=0))
    n = max(2, int(sz/0.12)); hgt = sz/n
    for i in range(n):
        z = hgt*(i+0.5)
        for s in (-1, 1):
            parts.append(box("slat", (sx, 0.02, hgt-0.012), (0, s*(sy/2-0.01), z), material=wood(), jitter=0.002))
            parts.append(box("slat", (0.02, sy, hgt-0.012), (s*(sx/2-0.01), 0, z), material=wood(), jitter=0.002))
    parts.append(box("lid", (sx, sy, 0.02), (0, 0, sz-0.01), material=m, cuts=2, jitter=0.002))
    for s in (-1, 1):
        for t in (-1, 1):
            parts.append(box("post", (0.04, 0.04, sz), (s*(sx/2-0.005), t*(sy/2-0.005), sz/2), material=WOOD[3]))
    ob = join(parts, "Crate"); ob.location = loc; ob.rotation_euler = (0, 0, rz)
    return ob

CAN_MATS = None
def can_stack(x, y, z0, n_x, n_y, layers, rz=0.0):
    global CAN_MATS
    if CAN_MATS is None:
        CAN_MATS = [img_mat(f"Can_{k}", f"can_{k}.png", 0.5) for k in ("meat", "fish", "milk")]
    tin = flat_mat("Tin", srgb("#9a968c"), 0.35, 0.9)
    r, hgt = 0.045, 0.075
    cs, sn = math.cos(rz), math.sin(rz)
    for L in range(layers):
        for i in range(n_x - (L > 0)):
            for j in range(n_y):
                if random.random() < 0.12: continue
                lx, ly = (i - (n_x-1)/2 + L*0.5)*r*2.05, (j - (n_y-1)/2)*r*2.05
                px, py = x + lx*cs - ly*sn, y + lx*sn + ly*cs
                z = z0 + L*hgt + hgt/2
                m = random.choice(CAN_MATS)
                body = cyl_uv("Can", r, hgt*0.86, (px, py, z), m, random.uniform(0, 6.28))
                cyl("CanTop", r*0.98, 0.006, (px, py, z + hgt*0.43), material=tin, verts=10)
                cyl("CanBot", r*0.98, 0.006, (px, py, z - hgt*0.43), material=tin, verts=10)

def cyl_uv(name, r, depth, loc, material, rz=0.0, seg=10):
    """Цилиндр с цилиндрической UV (этикетки)."""
    bm = bmesh.new(); lay = bm.loops.layers.uv.new("WoodUV")
    bot = [bm.verts.new((r*math.cos(2*math.pi*i/seg), r*math.sin(2*math.pi*i/seg), -depth/2)) for i in range(seg)]
    top = [bm.verts.new((v.co.x, v.co.y, depth/2)) for v in bot]
    for i in range(seg):
        j = (i+1) % seg
        f = bm.faces.new((bot[i], bot[j], top[j], top[i]))
        for lp, uv in zip(f.loops, ((i/seg, 0), ((i+1)/seg, 0), ((i+1)/seg, 1), (i/seg, 1))): lp[lay].uv = uv
    return link_mesh(name, bm, loc, (0, 0, rz), material)

def gas_mask(loc, rz):
    """Противогаз (стилизованный), лицом к -Y в локальных координатах."""
    rub = paint_mat("Rubber", "#4c5240", chip_hex="#2f3228", chip=0.62, scale=7, rough=0.7)
    glass = flat_mat("MaskGlass", srgb("#1c2224"), 0.15, 0.3)
    rim = flat_mat("MaskRim", srgb("#6b6a62"), 0.4, 0.8)
    parts = []
    bpy.ops.mesh.primitive_uv_sphere_add(segments=10, ring_count=7, radius=1)
    head = bpy.context.active_object; head.scale = (0.1, 0.085, 0.13); head.data.materials.append(rub)
    for l in list(head.data.uv_layers): head.data.uv_layers.remove(l)
    head.data.uv_layers.new(name="WoodUV"); parts.append(head)
    for ex in (-0.042, 0.042):
        parts.append(cyl("eye", 0.03, 0.02, (ex, -0.07, 0.025), (math.radians(90), 0, 0), glass, 10))
        parts.append(torus("eyerim", 0.031, 0.007, (ex, -0.08, 0.025), (math.radians(90), 0, 0), rim, 10, 4))
    parts.append(cyl("valve", 0.03, 0.04, (0, -0.085, -0.055), (math.radians(80), 0, 0), rim, 8))
    parts.append(cyl("filter", 0.038, 0.09, (0, -0.1, -0.14), (math.radians(20), 0, 0), paint_mat("Filter", "#55603f", chip=0.7), 10))
    parts.append(tube("hose", [(0, -0.09, -0.07), (0.02, -0.11, -0.18), (0, -0.09, -0.3)], 0.016, rub))
    ob = join(parts, "GasMask"); ob.location = loc; ob.rotation_euler = (0, 0, rz)
    return ob

def table_z(x, y):
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    hit, loc, *_ = bpy.context.scene.ray_cast(dg, Vector((x, y, 1.5)), Vector((0, 0, -1)))
    return loc.z if hit else 0.78

def dress_room(X0, Y):
    # --- гермодверь на торцевой стене ---
    door_m = paint_mat("Door_Metal", "#6e7670", chip_hex="#3d3328", chip=0.7, scale=3.0, rough=0.55)
    frame_m = paint_mat("Door_Frame", "#555b56", chip_hex="#3a3027", chip=0.68, scale=3.0, rough=0.6)
    dc = (X0, 0.0, 1.08)
    rounded_prism("DoorFrame", 1.62, 2.16, 0.34, 0.1, (X0, 0, dc[2]), frame_m, 6)
    rounded_prism("Door", 1.32, 1.92, 0.26, 0.2, (X0, 0, dc[2]), door_m, 6, 0.02)
    xf = X0 + 0.2
    torus("Wheel", 0.24, 0.025, (xf + 0.08, 0, dc[2]), (0, math.radians(90), 0), door_m, 16, 6)
    for k in range(3):
        box("Spoke", (0.03, 0.46, 0.03), (xf + 0.08, 0, dc[2]), (math.radians(60*k), 0, 0), door_m, bevel=0.005)
    cyl("Hub", 0.06, 0.12, (xf + 0.04, 0, dc[2]), (0, math.radians(90), 0), door_m, 10)
    for z in (0.45, 1.75):
        cyl("Hinge", 0.05, 0.22, (X0 + 0.15, -0.72, z), material=frame_m, verts=8)
        box("HingePlate", (0.04, 0.22, 0.14), (X0 + 0.19, -0.6, z), material=frame_m)
    for k in range(22):
        a = 2*math.pi*k/22
        y = 0.58*math.cos(a)*1.0; z = dc[2] + 0.88*math.sin(a)
        cyl("Bolt", 0.018, 0.02, (xf + 0.005, y, z), (0, math.radians(90), 0), NAIL, 6)
    box("DoorLever", (0.05, 0.05, 0.3), (xf + 0.03, 0.52, dc[2]), material=paint_mat("Lever_Red", "#9a2e22"))
    # --- табло-счётчик ---
    box("CounterBox", (0.08, 0.86, 0.32), (X0 + 0.04, 1.45, 2.05), material=frame_m, bevel=0.01)
    img_plane("CounterFace", 0.78, 0.25, (X0 + 0.085, 1.45, 2.05), (0, 1, 0), img_mat("Counter", "counter.png", 0.5, 0.15))
    # --- радио на ящике ---
    crate((X0 + 0.4, 1.55, 0), (0.7, 0.55, 0.62), 0.05)
    rz = 0.05
    body_m = wood_mat("Radio_Wood", "#5e3a22", 0.6, rough=0.5)
    box("RadioBody", (0.3, 0.56, 0.3), (X0 + 0.38, 1.55, 0.62 + 0.15), (0, 0, rz), body_m, bevel=0.015)
    img_plane("RadioFace", 0.52, 0.27, (X0 + 0.38 + 0.152, 1.55 + 0.152*math.sin(rz), 0.77), (-math.sin(rz), math.cos(rz), 0),
              img_mat("RadioPanel", "radio_panel.png", 0.6, 0.35))
    for dy in (0.1, 0.2):
        cyl("Knob", 0.022, 0.03, (X0 + 0.55, 1.55 + dy, 0.66), (0, math.radians(90), 0), NAIL, 8)
    cyl("Antenna", 0.004, 0.45, (X0 + 0.3, 1.72, 1.12), (0.25, 0.1, 0), NAIL, 5)
    # --- ящики и консервы по углам ---
    crate((X0 + 0.5, -2.45, 0), (0.75, 0.6, 0.55), 0.08)
    crate((X0 + 0.45, -2.4, 0.55), (0.6, 0.5, 0.42), -0.06)
    can_stack(X0 + 0.45, -2.4, 0.97, 4, 2, 2, -0.06)
    crate((0.6, 2.65, 0), (0.8, 0.55, 0.5), 0.0)
    crate((-1.95, 2.6, 0), (0.7, 0.6, 0.62), 0.12)
    can_stack(-1.95, 2.6, 0.62, 3, 2, 2, 0.12)
    crate((-1.6, -2.65, 0), (0.75, 0.55, 0.45), -0.05)
    can_stack(-1.6, -2.65, 0.45, 5, 2, 1, -0.05)
    can_stack(0.4, 2.6, 0.5, 4, 2, 1)
    # --- шкаф и огнетушитель слева от двери ---
    cab = wood_mat("Cabinet", "#7a5534", 0.8)
    box("Cabinet", (0.55, 0.7, 1.7), (X0 + 0.3, -1.45, 0.85), material=cab, bevel=0.012)
    for dy in (-0.17, 0.17):
        box("CabDoor", (0.02, 0.33, 1.6), (X0 + 0.585, -1.45 + dy, 0.85), material=wood(), cuts=2, jitter=0.002)
        cyl("CabKnob", 0.012, 0.03, (X0 + 0.6, -1.45 + dy*0.15, 0.95), (0, math.radians(90), 0), NAIL, 6)
    ext = paint_mat("Extinguisher", "#b0281e", chip_hex="#3a2a24", chip=0.8, rough=0.35)
    cyl("ExtBody", 0.075, 0.5, (X0 + 0.25, -0.98, 0.25), material=ext, verts=12)
    cyl("ExtTop", 0.075, 0.08, (X0 + 0.25, -0.98, 0.54), material=ext, verts=12, r2=0.03)
    cyl("ExtValve", 0.02, 0.06, (X0 + 0.25, -0.98, 0.6), material=NAIL, verts=6)
    tube("ExtHose", [(X0 + 0.25, -0.98, 0.6), (X0 + 0.33, -0.92, 0.55), (X0 + 0.35, -0.9, 0.3)], 0.012, NAIL)
    # --- противогазы на вешалке (правая стена, +Y) ---
    box("MaskRack", (1.0, 0.04, 0.1), (-1.9, Y - 0.04, 1.75), material=WOOD[3])
    for i, x in enumerate((-2.25, -1.9, -1.55)):
        cyl("Peg", 0.012, 0.08, (x, Y - 0.08, 1.75), (math.radians(90), 0, 0), NAIL, 6)
        gas_mask((x, Y - 0.14, 1.58 - 0.02*i), random.uniform(-0.15, 0.15))
    # --- плакаты и вымпел ---
    img_plane("PosterReady", 0.75, 1.05, (-0.9, -Y + 0.06, 1.65), (-1, 0, 0), img_mat("PosterReady", "poster_ready.png"))
    img_plane("PosterCivil", 0.75, 1.05, (-0.6, Y - 0.06, 1.6), (1, 0, 0), img_mat("PosterCivil", "poster_civil.png"))
    img_plane("Banner", 0.45, 0.78, (X0 + 0.03, -1.45, 2.15), (0, 1, 0), img_mat("Banner", "banner.png", 0.95))
    box("BannerRod", (0.03, 0.55, 0.03), (X0 + 0.05, -1.45, 2.56), material=NAIL)
    # --- кабели/короба на торцевой стене ---
    cab_m = paint_mat("Conduit", "#4a524d", chip=0.75, scale=5)
    for y in (0.88, 0.96):
        cyl("Conduit", 0.018, 2.6, (X0 + 0.04, y, 1.75), material=cab_m, verts=6)
    box("JunctionBox", (0.08, 0.26, 0.32), (X0 + 0.05, 0.92, 1.55), material=cab_m, bevel=0.01)

def table_zmax(x, y, w, d):
    return max(table_z(x + sx*w/2, y + sy*d/2) for sx in (-1, 0, 1) for sy in (-1, 0, 1))

def dress_table():
    img_paper = img_mat("MapTex", "map.png", 0.9)
    mx, my, mr = 0.25, 0.05, 0.1
    mz = table_zmax(mx, my, 0.8, 0.62) + 0.006
    flat_img_plane("Map", 0.78, 0.58, (mx, my, mz), mr, img_paper)
    cyl("Pin", 0.008, 0.035, (mx + 0.12, my + 0.03, mz + 0.017), material=flat_mat("Pin", srgb("#b0281e"), 0.4), verts=6)
    for i, (x, y, r) in enumerate(((-0.9, -0.15, 0.3), (0.95, -0.3, -0.2), (1.25, 0.3, 0.5), (-0.35, 0.35, -0.4))):
        flat_img_plane("Photo", 0.1, 0.127, (x, y, table_zmax(x, y, 0.13, 0.13) + 0.004), r, img_mat(f"Photo{i}", f"photo_{i}.png", 0.6))
    enamel = paint_mat("Enamel", "#e6e0d2", chip_hex="#2a2a2a", chip=0.9, scale=14, rough=0.4)
    for x, y in ((-1.15, -0.32), (0.9, 0.34), (-0.15, -0.38), (1.35, -0.25), (-0.65, 0.4)):
        z = table_z(x, y)
        cyl("Mug", 0.042, 0.09, (x, y, z + 0.045), material=enamel, verts=10)
        torus("MugHandle", 0.028, 0.008, (x + 0.05, y, z + 0.045), (math.radians(90), 0, 0), enamel, 8, 4)
    # книга
    bx, by = 0.9, -0.05; z = table_zmax(bx, by, 0.24, 0.24)
    box("BookCover", (0.22, 0.16, 0.035), (bx, by, z + 0.0175), (0, 0, 0.35), paint_mat("Book", "#6e1f1a", chip=0.85), bevel=0.004)
    box("BookPages", (0.212, 0.15, 0.027), (bx + 0.005, by + 0.002, z + 0.0175), (0, 0, 0.35), flat_mat("Pages", srgb("#e4d6b4")), bevel=0)
    # керосинка
    lant_m = paint_mat("Lantern", "#4a2f22", chip=0.7, scale=10, rough=0.5)
    lglass = flat_mat("LanternGlass", (1, 0.7, 0.35), emit=(1, 0.55, 0.22), strength=14)
    lx, ly = -0.55, 0.15; z = table_z(lx, ly)
    cyl("LanternBase", 0.07, 0.05, (lx, ly, z + 0.025), material=lant_m, verts=10)
    cyl("LanternGlass", 0.05, 0.12, (lx, ly, z + 0.11), material=lglass, verts=10)
    cyl("LanternTop", 0.06, 0.04, (lx, ly, z + 0.19), material=lant_m, verts=10, r2=0.03)
    torus("LanternHandle", 0.06, 0.006, (lx, ly, z + 0.24), (math.radians(90), 0, 0), lant_m, 10, 4)
    # пара карточек персонажей рубашкой вверх
    back = paint_mat("CardBack", "#7a2a22", chip_hex="#d8c8a0", chip=0.82, scale=30)
    for x, y, r in ((-1.2, 0.1, 0.2), (-1.12, 0.12, 0.45), (0.5, -0.4, -0.3)):
        box("Card", (0.063, 0.088, 0.002), (x, y, table_zmax(x, y, 0.1, 0.1) + 0.001), (0, 0, r), back, bevel=0)


# ======================= MAIN =======================
table = make_table()
cw = make_chair_wood()
cm = make_chair_metal("Chair_Metal", PAINT_GREEN, PLY)
cm2 = make_chair_metal("Chair_Metal_Painted", PAINT_TEAL, PLY_PAINT)
for ob, res in ((table, 2048), (cw, 1024), (cm, 1024), (cm2, 1024)):
    ob.location = (0, 0, 0)
    if "--nobake" not in sys.argv: bake_and_export(ob, res)

def place(src, loc, rz):
    o = src.copy(); o.data = src.data; bpy.context.collection.objects.link(o)
    o.location = loc; o.rotation_euler = (0, 0, rz + math.pi + random.uniform(-0.18, 0.18))  # спинкой от стола
    o.hide_render = False; o.hide_viewport = False; return o
W = 1.1
kinds = [cw, cm, cm2]
for i, x in enumerate((-1.05, 0.0, 1.05)):
    place(kinds[i % 3], (x + random.uniform(-0.06, 0.06), -W/2-0.3 - random.uniform(0, 0.1), 0), 0)
    place(kinds[(i+1) % 3], (x + random.uniform(-0.06, 0.06), W/2+0.3 + random.uniform(0, 0.1), 0), math.pi)
place(cw, (-1.95, 0, 0), -math.pi/2)
for ob in (cw, cm, cm2): ob.hide_render = True; ob.hide_viewport = True
place(cm, (1.95, 0.05, 0), math.pi/2)
preview_scene()
dress_room(-3.4, 3.0)
dress_table()
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "table_chairs.blend"))
render(os.path.join(OUT, "preview_room.png"), (3.75, 0.0, 1.8), (-3.4, 0.0, 0.98), 24)
render(os.path.join(OUT, "preview_closeup.png"), (1.55, -1.25, 1.25), (-0.1, 0.0, 0.78), 30)
print("DONE")
