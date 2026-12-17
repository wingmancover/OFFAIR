"""Build only the Motion Lab signal prop. Run in UE Python, no level save."""
import math
import unreal as u

ASSET = '/Game/OFFAIR/MotionLab/SM_LabSignalBlade'
SLOTS = ('metal', 'seam', 'ivory', 'cyan', 'amber')


def build():
    faces = {name: [] for name in SLOTS}

    def loft(rings, colors):
        # Sections wind around local X. The mesh origin is also the gameplay contact point.
        for left, right in zip(rings, rings[1:]):
            for j in range(len(left)):
                faces[colors[j % len(colors)]].append((left[j-1], left[j], right[j], right[j-1]))
        faces[colors[0]].extend((rings[0][::-1], rings[-1]))

    def shell(profile, colors):
        def ring(x, y, width, height):
            return [(x, y + width*a, height*b) for a,b in
                    ((1,0),(.72,1),(-.56,1),(-1,0),(-.56,-1),(.72,-1))]
        loft([ring(*section) for section in profile], colors)

    # Two-tone ceramic silhouette with a narrow light line and a raised graphite graphic.
    shell([(-10.6,0,1.66,.38),(-9.8,0,1.91,.38),(-5.4,.04,1.74,.38),
           (-2.6,.31,1.23,.28),(-.26,.07,.18,.075),(0,0,.025,.02)],
          ('seam','seam','ivory','seam','seam','ivory'))

    def badge(color, outline, depth):
        for side in (1,-1):
            points = [(x,y,depth*side) for x,y in outline]
            faces[color].append(points if side == 1 else points[::-1])

    def indicator(color, x, y, r, depth):
        badge(color,[(x+r*math.cos(k*math.tau/20), y+r*math.sin(k*math.tau/20))
                     for k in range(20)],depth)

    badge('metal',[(-10.5,-.68),(-5.54,-.68),(-5.54,.45),(-6.14,.91),(-10.5,.91)],.39)
    badge('cyan',[(-9.98,-.51),(-5.78,-.51),(-6.09,-.22),(-9.98,-.22)],.405)
    # Continue the signal stripe over the sloped facet and break up the large flat face.
    for side in (1,-1):
        for color, path in (
            ('metal',[(-5.4,-.65),(-2.7,.055),(-3.65,.29),(-5.4,.26)]),
            ('cyan',[(-5.4,-.51),(-2.92,.05),(-5.4,-.22)]),
            ('ivory',[(-5.28,.59),(-3.62,.46),(-4.04,.60),(-5.28,.76)])):
            overlay = .025 if color == 'cyan' else .011
            points = [(x,y,side*(.38 - (x+5.4)*.1/2.8 + overlay)) for x,y in path]
            faces[color].append(points if side == 1 else points[::-1])
    for x in (-6.3,-6.75,-7.2):
        badge('ivory',[(x-.22,.07),(x-.06,.07),(x+.16,.55),(x,.55)],.41)
    indicator('seam',-8.94,.33,.49,.41)
    indicator('amber',-8.94,.33,.34,.425)
    indicator('metal',-8.94,.33,.18,.44)

    def cuff(profile, color):
        def ring(x,w,h):
            return [(x,w*math.cos(k*math.tau/16),h*math.sin(k*math.tau/16)) for k in range(16)]
        loft([ring(*entry) for entry in profile], [color])

    cuff([(-22.8,.82,1.12),(-22.3,1.04,1.48),(-19.8,1.01,1.41),
          (-14.6,.96,1.32),(-11.3,1.03,1.42),(-10.58,1.15,1.47)], 'metal')
    for k in range(8):
        x = -21.45 + k*1.19
        cuff([(x,1.02,1.43),(x+.11,1.065,1.49),(x+.23,1.02,1.43)], 'seam')
    cuff([(-11.32,1.1,1.56),(-11.06,1.37,1.78),(-10.56,1.37,1.78),(-10.4,1.28,1.67)], 'amber')
    cuff([(-10.42,1.32,1.72),(-10.15,1.31,1.67),(-9.96,1.13,1.32)], 'metal')
    cuff([(-22.84,.82,1.18),(-22.56,1.05,1.44),(-22.26,1.09,1.55)], 'cyan')

    save_lab_mesh(ASSET,faces)


def save_lab_mesh(asset,faces):
    dyn = u.DynamicMesh()
    total = 0
    for slot, color in enumerate(SLOTS):
        vertices, triangles, uv = [], [], []
        for polygon in faces[color]:
            first = len(vertices)
            points = [u.Vector(*v) for v in polygon]
            normal = (points[1]-points[0]).cross(points[2]-points[0])
            assert normal.length() > 1e-6
            axis = points[1]-points[0]
            axis = axis/axis.length()
            across = (normal/normal.length()).cross(axis)
            for p in points:
                vertices.append(p)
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
    materials = [u.load_asset('/Game/OFFAIR/Materials/Layout/M_Lay_'+name) for name in SLOTS]
    assert all(materials)
    if assets.does_asset_exist(asset):
        mesh = u.load_asset(asset)
    else:
        create = u.GeometryScriptCreateNewStaticMeshAssetOptions()
        create.set_editor_properties(dict(enable_collision=False, enable_nanite=False, enable_recompute_normals=False))
        mesh, outcome = u.GeometryScript_NewAssetUtils.create_new_static_mesh_asset_from_mesh(dyn,asset,create)
        assert mesh and 'SUCCESS' in str(outcome), outcome
    copy = u.GeometryScriptCopyMeshToAssetOptions()
    copy.set_editor_properties(dict(replace_materials=True, new_materials=materials, new_material_slot_names=list(SLOTS),
                                    enable_recompute_normals=False))
    _, outcome = u.GeometryScript_AssetUtils.copy_mesh_to_static_mesh(dyn,mesh,copy,u.GeometryScriptMeshWriteLOD())
    assert 'SUCCESS' in str(outcome), outcome
    assert all(mesh.get_material(i)==m for i,m in enumerate(materials))
    assert assets.save_loaded_asset(mesh,False)
    u.log(f'LAB_SIGNAL_MESH {mesh.get_path_name()} {total} triangles, {len(SLOTS)} materials')


if __name__ == '__main__':
    build()
