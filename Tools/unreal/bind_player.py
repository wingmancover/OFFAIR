"""Run with bpy 4.3 and a Mixamo FBX after export_player_reference.py."""
from pathlib import Path
import shutil
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(bpy.__file__).parent / '4.3/scripts/addons_core'))
from io_scene_fbx import parse_fbx

OUT = Path(__file__).resolve().parents[2] / 'Saved/AvatarBuild'


def child(parent, key):
    return next(element for element in parent.elems if element.id == key)


def basis(direction, across):
    axis = direction.normalized()
    normal = axis.cross(across).normalized()
    return Matrix((axis, normal.cross(axis), normal)).transposed()


def bindings(source, target, closeup=False):
    names = dict(Hips='pelvis', Spine='spine_01', Spine1='spine_03', Spine2='spine_05',
                 Neck='neck_01', Head='head')
    rotations = {}
    for side, suffix in [('Left', '_l'), ('Right', '_r')]:
        for part, bone in dict(Arm='upperarm', ForeArm='lowerarm', Hand='hand', Shoulder='clavicle',
                               UpLeg='thigh', Leg='calf', Foot='foot', ToeBase='ball').items():
            names[side + part] = bone + suffix
        hand = side + 'Hand'
        for finger in ('Thumb', 'Index', 'Middle', 'Ring', 'Pinky'):
            for number in range(1, 4):
                names[hand + finger + str(number)] = f'{finger.lower()}_0{number}{suffix}'

        def palm(points, remap):
            return basis(points[remap[hand + 'Middle1']] - points[remap[hand]],
                         points[remap[hand + 'Pinky1']] - points[remap[hand + 'Index1']])

        wrist = palm(target, names) @ palm(source, {key: key for key in names}).transposed()
        for bone in names:
            if bone.startswith(hand):
                rotations[bone] = wrist
        if closeup:
            for finger in ('Thumb', 'Index', 'Middle', 'Ring', 'Pinky'):
                chain = [hand + finger + str(number) for number in range(1, 4)]
                for parent, tip in zip(chain, chain[1:]):
                    before = source[tip] - source[parent]
                    after = target[names[tip]] - target[names[parent]]
                    aligned = (wrist @ before).rotation_difference(after).to_matrix() @ wrist
                    stretch = Matrix.Identity(3) + Matrix([
                        before * (component * (after.length / before.length - 1) / before.length_squared)
                        for component in before])
                    rotations[parent] = aligned @ stretch
                    assert (rotations[parent] @ before - after).length < .001
                rotations[chain[-1]] = aligned
        for start, end in [('Arm', 'ForeArm'), ('ForeArm', 'Hand'), ('UpLeg', 'Leg'), ('Leg', 'Foot')]:
            parent, tip = side + start, side + end
            before = source[tip] - source[parent]
            after = target[names[tip]] - target[names[parent]]
            rotate = before.rotation_difference(after).to_matrix()
            rotations[parent] = rotate @ (Matrix.Identity(3) + Matrix(
                [before * (component * (after.length / before.length - 1) / before.length_squared)
                 for component in before]))
    return names, rotations


def build(filename, closeup):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    local = OUT / 'Player.fbx'
    if Path(filename).resolve() != local:
        shutil.copyfile(filename, local)
    bpy.ops.import_scene.fbx(filepath=str(local), use_anim=False)
    mesh, = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']
    rig = mesh.find_armature()
    image, = [image for image in bpy.data.images if image.packed_file]
    assert image.packed_file.data.startswith(b'\xff\xd8')
    (OUT / 'T_OA_Player.jpg').write_bytes(image.packed_file.data)
    source = {bone.name.split(':')[-1]: (rig.matrix_world @ bone.head_local) * 100 for bone in rig.data.bones}
    root, _ = parse_fbx.parse(str(OUT / 'Reference.fbx'), use_namedtuple=True)
    objects = child(root, b'Objects').elems
    models = {obj.props[0]: obj.props[1].split(b'\0')[0].decode() for obj in objects if obj.id == b'Model'}
    links = {conn.props[2]: models[conn.props[1]] for conn in child(root, b'Connections').elems
             if conn.props[1] in models}
    clusters = {links[obj.props[0]]: obj for obj in objects if obj.id == b'Deformer' and obj.props[2] == b'Cluster'}
    target = {key: Vector(child(cluster, b'TransformLink').props[0][12:15]) for key, cluster in clusters.items()}
    names, rotations = bindings(source, target, closeup)
    weights = {}
    for vertex in mesh.data.vertices:
        rest = (mesh.matrix_world @ vertex.co) * 100
        total = sum(group.weight for group in vertex.groups)
        position = Vector()
        weights[vertex.index] = {}
        for group in vertex.groups:
            key = mesh.vertex_groups[group.group].name.split(':')[-1]
            bone = names[key]
            weight = group.weight / total
            weights[vertex.index][bone] = weight
            if key in rotations:
                point = target[bone] + rotations[key] @ (rest - source[key])
            elif key.startswith('Spine') or key == 'Hips':
                point = rest + Vector((0, -2, 3))
            else:
                point = target[bone] + rest - source[key]
            position += point * weight
        vertex.co = position
    mesh.data.update()
    mesh.data.calc_loop_triangles()
    for asset in (('SK_OA_StrideHands',) if closeup else ('SK_OA_Player', 'SK_OA_View')):
        if closeup:
            bpy.context.view_layer.objects.active = mesh
            mesh.modifiers.clear()
            smooth = mesh.modifiers.new('Closeup', 'SUBSURF')
            smooth.levels = 1
            bpy.ops.object.modifier_apply(modifier=smooth.name)
            mesh.data.calc_loop_triangles()
            weights = {}
            for vertex in mesh.data.vertices:
                raw = {names[mesh.vertex_groups[group.group].name.split(':')[-1]]: group.weight
                       for group in vertex.groups if group.weight > .001}
                total = sum(raw.values())
                weights[vertex.index] = {name: value / total for name, value in raw.items()}
        with (OUT / (asset + '.skin')).open('w', encoding='ascii') as stream:
            for triangle in mesh.data.loop_triangles:
                if asset != 'SK_OA_Player' and any(weights[index].get('head', 0) + weights[index].get('neck_01', 0) > .3
                                                    for index in triangle.vertices):
                    continue
                for loop_index in triangle.loops:
                    index = mesh.data.loops[loop_index].vertex_index
                    vertex = mesh.data.vertices[index]
                    influences = [(bone, weight) for bone, weight in weights[index].items() if weight > 0]
                    print(index, *vertex.co, *vertex.normal, *mesh.data.uv_layers.active.data[loop_index].uv,
                          len(influences), *(value for pair in influences for value in pair), file=stream)


if __name__ == '__main__':
    if '--stride-only' not in sys.argv:
        build(sys.argv[-1], False)
    build(sys.argv[-1], True)
