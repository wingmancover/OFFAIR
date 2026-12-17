"""Build only the Motion Lab bayonet and its finish. Run in UE Python, no level save."""
import math
import unreal as u

ASSET = '/Game/OFFAIR/MotionLab/SM_LabBayonet'
SLOTS = ('metal', 'seam', 'ivory', 'cyan', 'amber')


def bayonet_finish(embedded=False):
    """One Lab-only surface. Integer V bands select finishes on the same mesh."""
    assets = u.get_editor_subsystem(u.EditorAssetSubsystem)
    name = 'M_LabEmbeddedBlade' if embedded else 'M_LabBayonet'
    path = '/Game/OFFAIR/MotionLab/'+name
    if assets.does_asset_exist(path):
        material = u.load_asset(path)
    else:
        material = u.AssetToolsHelpers.get_asset_tools().create_asset(
            name, '/Game/OFFAIR/MotionLab', u.Material, u.MaterialFactoryNew())
    lib = u.MaterialEditingLibrary
    lib.delete_all_material_expressions(material)
    uv = lib.create_material_expression(material, u.MaterialExpressionTextureCoordinate, -780, 0)
    prop = u.MaterialProperty
    color = """
        float2 p = float2(st.x,frac(st.y))*float2(24,10);
        float2 q = floor(p*float2(4,34));
        float3 h = frac(q.xyx*float3(.1031,.103,.0973));
        h += dot(h,h.yzx+33.33);
        float brush = frac((h.x+h.y)*h.z)-.5;
        float fade = 1-smoothstep(.08,.45,length(fwidth(p)));
        float3 base = k<.5 ? float3(.031,.036,.041) :
                      k<1.5 ? float3(.16,.185,.20) :
                      k<2.5 ? float3(.32,.36,.38) :
                      k<3.5 ? float3(.71,.75,.74) :
                      k<4.5 ? float3(.061,.073,.045) :
                      k<5.5 ? float3(.53,.27,.065) : float3(.012,.014,.016);
        return base*(1+brush*fade*.26);
    """
    for index, (target, code) in enumerate((
            (prop.MP_BASE_COLOR, color),
            (prop.MP_METALLIC, 'return k>3.5 && k<4.5 ? .06 : .74;'),
            (prop.MP_ROUGHNESS, 'return k>3.5 && k<4.5 ? .64 : k<.5 ? .46 : k<2.5 ? .38 : .29;'))):
        node = lib.create_material_expression(material, u.MaterialExpressionCustom, -360, index*185)
        pin = u.CustomInput()
        pin.set_editor_property('input_name', 'st')
        node.set_editor_property('inputs', [pin])
        node.set_editor_property('output_type', u.CustomMaterialOutputType.CMOT_FLOAT1 if index
                                 else u.CustomMaterialOutputType.CMOT_FLOAT3)
        node.set_editor_property('code', 'float k=floor(st.y);\n'+code)
        assert lib.connect_material_expressions(uv, '', node, 'st')
        assert lib.connect_material_property(node, '', target)
    if embedded:
        # UV0.x is local distance from the point divided by 24. A first-person
        # primitive bypasses the world's depth at the core, so clip only the
        # steel beyond the entry plane. Leave the thrown blade opaque.
        material.set_editor_property('blend_mode', u.BlendMode.BLEND_MASKED)
        depth = lib.create_material_expression(material, u.MaterialExpressionScalarParameter, -780, 540)
        depth.set_editor_property('parameter_name', 'InsertionCm')
        mask = lib.create_material_expression(material, u.MaterialExpressionCustom, -360, 560)
        pins = []
        for key in ('st', 'inset'):
            pin = u.CustomInput()
            pin.set_editor_property('input_name', key)
            pins.append(pin)
        mask.set_editor_property('inputs', pins)
        mask.set_editor_property('output_type', u.CustomMaterialOutputType.CMOT_FLOAT1)
        mask.set_editor_property('code', 'return step(inset, -24.0 * st.x + .001);')
        assert lib.connect_material_expressions(uv, '', mask, 'st')
        assert lib.connect_material_expressions(depth, '', mask, 'inset')
        assert lib.connect_material_property(mask, '', prop.MP_OPACITY_MASK)
    lib.recompile_material(material)
    assert assets.save_loaded_asset(material, False)
    return material


def build():
    # +X ends at the impact pivot, +Y is the cutting edge, -Y the sawback.
    faces = {name: [] for name in ('oxide','steel','grind','edge','grip','brass','recess')}

    def strip(a, b, color, flip=False):
        quad = (a[0], b[0], b[1], a[1])
        faces[color].append(quad[::-1] if flip else quad)

    # Longitudinal sections. The two strips bordering the aperture are
    # continuously bevelled. Omit the web only inside the through-hole.
    sections = []
    def station(x, back=-1.52, edge=1.60, height=.24, groove=.31, web=.24):
        root = -1.52 if x<-7 else back
        w = edge-root
        mid = root+.415*w
        half = min(groove, .17*w)
        lip = min(.075, .035*w)
        teeth = back > -1.45 and x < -7
        z = height*(.66 if teeth else .87)
        rows = [(back,z), (back+.038*w,height),
                (mid-half-lip,height), (mid-half, min(web or .12,height)),
                (mid+half, min(web or .12,height)), (mid+half+lip,height),
                (root+.658*w,height), (edge-.045*w,.24*height), (edge,.06*height)]
        sections.append((x, rows, web==0))

    station(-13.22)
    station(-12.25)
    station(-12.08,groove=.12,web=.19)
    for tooth in range(11):
        x = -11.86+tooth*.43
        for dx, y in ((0,-1.52),(.115,-1.30),(.195,-1.30),(.24,-1.52)):
            station(x+dx,y,web=.17)
    station(-7.08,groove=.15,web=.19)
    station(-6.92)
    station(-6.27)
    for i in range(17):
        a = math.pi*i/16
        station(-5.12-.96*math.cos(a),groove=.075+.33*math.sin(a),web=0)
    station(-4.02)
    station(-3.74, -1.51, 1.55, .235)
    station(-3.25, -1.14, 1.51, .215)
    station(-2.18, -.59, 1.32, .18)
    station(-1.18, -.28, .91, .135)
    station(-.47, -.105, .43, .074)
    station(0, -.024, .024, .018)

    def point(s, j, sign):
        y,z = s[1][j]
        return (s[0],y,sign*z)

    for a,b in zip(sections,sections[1:]):
        opening = a[2] and b[2]
        for sign in (1,-1):
            for j,color in enumerate(('grind','steel','grind','steel','grind','steel','grind','edge')):
                if j==3 and opening:
                    continue
                if j==3 and a[0]<-7 and b[0]>-12.25:
                    color = 'oxide'
                def band(s):
                    return point(s,j,sign),point(s,j+1,sign)
                strip(band(a),band(b),color,sign<0)
        for j,flip in ((0,True),(8,False),(3,False),(4,True)):
            if j in (3,4) and not opening:
                continue
            def wall(s):
                return point(s,j,1),point(s,j,-1)
            strip(wall(a),wall(b),'oxide' if j!=8 else 'edge',flip)
        if a[2]!=b[2]:
            s = a if a[2] else b
            cap = [point(s,j,k) for j,k in ((3,1),(3,-1),(4,-1),(4,1))]
            faces['oxide'].append(cap if b[2] else cap[::-1])
    for s in (sections[0],sections[-1]):
        for j in range(8):
            cap = [point(s,k,sign) for k,sign in ((j,1),(j,-1),(j+1,-1),(j+1,1))]
            faces['steel'].append(cap if s is sections[-1] else cap[::-1])

    def loft(rings, color, hollow=False):
        for a,b in zip(rings,rings[1:]):
            for j in range(len(a)):
                strip((a[j-1],a[j]), (b[j-1],b[j]), color, True)
        if not hollow:
            faces[color].extend((rings[0][::-1],rings[-1]))

    def circle(x, ry, rz, y=0):
        return [(x,y+ry*math.cos(i*math.tau/32),rz*math.sin(i*math.tau/32)) for i in range(32)]

    def barrel(profile, color):
        loft([circle(x,ry,rz) for x,ry,rz in profile],color)

    # Rounded polymer grip, recessed ribs, ferrules and a metal locking pommel.
    barrel([(-22.83,.89,.82),(-22.65,1.30,1.13),(-21.94,1.32,1.14),
            (-21.82,1.19,1.07)],'oxide')
    barrel([(-21.94,1.29,1.11),(-21.82,1.34,1.17),(-21.72,1.29,1.11)],'steel')
    barrel([(-21.76,1.24,1.05),(-14,1.24,1.05)],'recess')
    for i in range(6):
        x = -21.74+1.29*i
        barrel([(x,1.26,1.08),(x+.09,1.37,1.18),(x+1.06,1.37,1.18),
                (x+1.16,1.26,1.08)],'grip')
    barrel([(-14.1,1.29,1.11),(-13.94,1.45,1.20),(-13.52,1.45,1.2)],'oxide')
    barrel([(-13.99,1.42,1.18),(-13.92,1.46,1.22),(-13.83,1.46,1.22)],'brass')

    # Crossguard and open muzzle ring on the spine side.
    def guard(x, inset):
        w = .51-inset
        return [(x,y,z) for y,z in ((2.38-inset,0),(2.21-inset,w),(-1.48,w),
                                      (-1.56,0),(-1.48,-w),(2.21-inset,-w))]
    loft([guard(-13.65,.08),guard(-13.56,0),guard(-13.11,0),guard(-13.03,.08)],'oxide')
    hoops = [circle(x,r,r,-2.28) for x,r in (
        (-13.61,1.08),(-13.54,1.15),(-13.14,1.15),(-13.06,1.08),
        (-13.06,.86),(-13.13,.79),(-13.54,.79),(-13.61,.86))]
    loft(hoops+[hoops[0]],'oxide',True)
    # Small stamped registration bars on both sides of the ricasso.
    for i in range(3):
        x = -12.85+.185*i
        for sign in (1,-1):
            stamp = [(x+u,y,.245*sign) for u,y in ((0,-.77),(.09,-.77),(.09,-.52+.14*i),(0,-.52+.14*i))]
            faces['brass'].append(stamp if sign>0 else stamp[::-1])

    save_lab_mesh(ASSET,faces,bayonet_finish())


def save_lab_mesh(asset,faces,finish=None):
    dyn = u.DynamicMesh()
    total = 0
    # HUSH retains its original materials and planar UVs. The bayonet uses one draw.
    slots = ('Bayonet',) if finish else SLOTS
    for slot, color in enumerate(slots):
        vertices, triangles, uv = [], [], []
        batch = faces.values() if finish else (faces[color],)
        for band,polygon in ((i,face) for i,group in enumerate(batch) for face in group):
            first = len(vertices)
            points = [u.Vector(*v) for v in polygon]
            normal = (points[1]-points[0]).cross(points[2]-points[0])
            assert normal.length() > 1e-6
            axis = points[1]-points[0]
            axis = axis/axis.length()
            across = (normal/normal.length()).cross(axis)
            for p in points:
                vertices.append(p)
                if finish:
                    uv.append(u.Vector2D(p.x/24,band+.5+(p.y+.15*p.z)/10))
                else:
                    uv.append(u.Vector2D(p.dot(axis)/24,p.dot(across)/24))
            for k in range(2,len(points)):
                triangles.append(u.IntVector(first,first+k,first+k-1))
        buffers = u.GeometryScriptSimpleMeshBuffers()
        buffers.set_editor_properties(dict(vertices=vertices,triangles=triangles,uv0=uv))
        dyn.append_buffers_to_mesh(buffers,slot)
        total += len(triangles)
    assert dyn.get_triangle_count() == total
    dyn.set_per_face_normals()
    assets = u.get_editor_subsystem(u.EditorAssetSubsystem)
    materials = [finish] if finish else [u.load_asset('/Game/OFFAIR/Materials/Layout/M_Lay_'+name) for name in SLOTS]
    assert all(materials)
    if assets.does_asset_exist(asset):
        mesh = u.load_asset(asset)
    else:
        create = u.GeometryScriptCreateNewStaticMeshAssetOptions()
        create.set_editor_properties(dict(enable_collision=False, enable_nanite=False, enable_recompute_normals=False))
        mesh, outcome = u.GeometryScript_NewAssetUtils.create_new_static_mesh_asset_from_mesh(dyn,asset,create)
        assert mesh and 'SUCCESS' in str(outcome), outcome
    copy = u.GeometryScriptCopyMeshToAssetOptions()
    copy.set_editor_properties(dict(replace_materials=True, new_materials=materials, new_material_slot_names=list(slots),
                                    enable_recompute_normals=False))
    _, outcome = u.GeometryScript_AssetUtils.copy_mesh_to_static_mesh(dyn,mesh,copy,u.GeometryScriptMeshWriteLOD())
    assert 'SUCCESS' in str(outcome), outcome
    assert all(mesh.get_material(i)==m for i,m in enumerate(materials))
    assert assets.save_loaded_asset(mesh,False)
    u.log(f'LAB_SIGNAL_MESH {mesh.get_path_name()} {total} triangles, {len(slots)} materials')


if __name__ == '__main__':
    # -LabEmbeddedOnly updates the execution material without rebuilding the mesh.
    if '-LabEmbeddedOnly' not in u.SystemLibrary.get_command_line():
        build()
    bayonet_finish(embedded=True)
