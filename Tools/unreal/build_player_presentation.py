"""Import bound meshes and author a dedicated material and short movement cues."""
import math
from pathlib import Path
import random
import struct
import wave

import unreal as ue

OUT = Path(__file__).resolve().parents[2] / 'Saved/AvatarBuild'
ROOT = '/Game/OFFAIR/Region/Recall/Player'
TOOLS = ue.AssetToolsHelpers.get_asset_tools()
LIB = ue.EditorAssetLibrary


def import_file(name, extension, options=None):
    path = ROOT + '/' + name
    if LIB.does_asset_exist(path):
        return ue.load_asset(path)
    task = ue.AssetImportTask()
    task.set_editor_properties(dict(filename=str(OUT / (name + extension)), destination_path=ROOT,
                                    destination_name=name, automated=True, save=False))
    if options:
        task.options = options
    TOOLS.import_asset_tasks([task])
    objects = task.get_objects()
    assert objects, (name, task.imported_object_paths)
    asset = objects[0]
    assert asset.get_name() == name, asset.get_path_name()
    return asset


def costume():
    if LIB.does_asset_exist(ROOT + '/M_OA_Player'):
        return ue.load_asset(ROOT + '/M_OA_Player')
    texture = import_file('T_OA_Player', '.jpg')
    assert LIB.save_loaded_asset(texture, False)
    path = ROOT + '/M_OA_Player'
    material = TOOLS.create_asset('M_OA_Player', ROOT, ue.Material, ue.MaterialFactoryNew())
    editor = ue.MaterialEditingLibrary
    editor.delete_all_material_expressions(material)
    material.set_editor_property('used_with_skeletal_mesh', True)
    sample = editor.create_material_expression(material, ue.MaterialExpressionTextureSample, -400, 0)
    sample.texture = texture
    assert editor.connect_material_property(sample, 'RGB', ue.MaterialProperty.MP_BASE_COLOR)
    roughness = editor.create_material_expression(material, ue.MaterialExpressionConstant, -250, 250)
    roughness.set_editor_property('r', .63)
    assert editor.connect_material_property(roughness, '', ue.MaterialProperty.MP_ROUGHNESS)
    editor.recompile_material(material)
    assert LIB.save_loaded_asset(material, False)
    return material


def mesh(name, material):
    if LIB.does_asset_exist(ROOT + '/' + name):
        return
    skeleton = ue.load_asset('/Game/Characters/Mannequins/Meshes/SK_Mannequin')
    options = ue.FbxImportUI()
    options.set_editor_properties(dict(automated_import_should_detect_type=False,
        mesh_type_to_import=ue.FBXImportType.FBXIT_SKELETAL_MESH, import_as_skeletal=True,
        import_mesh=True, import_materials=False, import_textures=False, import_animations=False,
        create_physics_asset=False, skeleton=skeleton))
    options.skeletal_mesh_import_data.set_editor_property('update_skeleton_reference_pose', False)
    options.skeletal_mesh_import_data.set_editor_property('normal_import_method', ue.FBXNormalImportMethod.FBXNIM_IMPORT_NORMALS)
    model = import_file(name, '.fbx', options)
    assert isinstance(model, ue.SkeletalMesh) and model.skeleton == skeleton
    slots = list(model.materials)
    for slot in slots:
        slot.set_editor_property('material_interface', material)
    model.set_editor_property('materials', slots)
    assert model.materials[0].material_interface == material
    assert LIB.save_loaded_asset(model, False)
    ue.log('OA bound ' + model.get_path_name() + ' ' + str(model.get_bounds()))


def cue(name, seed, kind):
    if LIB.does_asset_exist(ROOT + '/' + name):
        return
    rate = 48000
    rng = random.Random(seed)
    length = dict(step=.28, land=.43, cloth=.31)[kind]
    samples = []
    low = mid = air = 0.
    pitch = rng.uniform(.92, 1.08)
    for index in range(round(rate * length)):
        time = index / rate
        noise = rng.uniform(-1, 1)
        low += .023 * (noise - low)
        mid += .18 * (noise - mid)
        air += .58 * (noise - air)
        fabric = (mid - low) * math.sin(math.pi * time / length) ** 2
        if kind == 'cloth':
            value = fabric * (.55 + .35 * math.sin(38 * time)) + .09 * (air - mid) * math.sin(19 * time)
        else:
            mass = 1.45 if kind == 'land' else 1
            heel = math.exp(-time * 29 / mass)
            toe = max(0, time - .052 * pitch)
            sole = toe * 58 * math.exp(-toe * 35 / mass)
            thud = math.sin(math.tau * pitch * (74 * time + .86 * (1 - math.exp(-time * 110))) / mass)
            value = (low * 3.1 + thud * .24 + mid * .22) * heel
            value += (low * 1.7 + (mid - low) * .33) * sole + .15 * fabric
            value += (air - mid) * .34 * math.exp(-time * 115)
        samples.append(value * min(1, time / .002, (length - time) / .032))
    peak = max(map(abs, samples))
    with wave.open(str(OUT / (name + '.wav')), 'wb') as stream:
        stream.setparams((1, 2, rate, 0, 'NONE', ''))
        stream.writeframes(struct.pack(f'<{len(samples)}h', *(round(sample * 25000 / peak) for sample in samples)))
    sound = import_file(name, '.wav')
    assert abs(sound.duration - length) < .01 and LIB.save_loaded_asset(sound, False)


def build():
    ue.SystemLibrary.execute_console_command(None, 'Interchange.FeatureFlags.Import.FBX 0')
    for index in range(4):
        cue('S_OA_Sole' + str(index), 703 + index, 'step')
    cue('S_OA_Landing', 311, 'land')
    cue('S_OA_Fabric', 888, 'cloth')
    material = costume()
    for name in ('SK_OA_Player', 'SK_OA_View', 'SK_OA_StrideHands'):
        mesh(name, material)
    ue.log('OA player presentation ready')


if __name__ == '__main__':
    build()
