"""Export the Sandbox pawn's actual animation skeleton for local FBX binding."""
from pathlib import Path
import sys
import unreal as ue

sys.path.insert(0, str(Path(__file__).parent))
import validate_region_puzzle as region

region.OUT = Path(__file__).resolve().parents[2] / 'Saved/AvatarBuild'


def run():
    assert region.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Sandbox')
    region.L.editor_request_begin_play()
    yield 2
    region.setup()
    pawn = region.p
    eye = pawn.get_component_by_class(ue.CameraComponent)
    region.report['camera'] = [eye.get_name(), eye.get_attach_parent().get_name(), str(eye.get_attach_socket_name())]
    meshes = pawn.get_components_by_class(ue.SkeletalMeshComponent)
    region.report['meshes'] = [
        [mesh.get_name(), mesh.skeletal_mesh_asset.get_path_name(), mesh.get_attach_parent().get_name(),
         str(mesh.get_editor_property('first_person_primitive_type')), str(mesh.get_relative_transform()),
         mesh.get_anim_instance().get_class().get_name(), mesh.get_num_materials()]
        for mesh in meshes if mesh.skeletal_mesh_asset]
    region.check('Player has a skinned mesh', bool(region.report['meshes']))
    task = ue.AssetExportTask()
    task.object = pawn.mesh.skeletal_mesh_asset
    task.filename = str(region.OUT / 'Reference.fbx')
    task.automated = True
    task.prompt = False
    task.replace_identical = True
    task.options = ue.FbxExportOption()
    task.options.set_editor_property('level_of_detail', False)
    task.options.set_editor_property('export_morph_targets', False)
    region.check('Reference FBX exported', ue.Exporter.run_asset_export_task(task))


if __name__ == '__main__':
    region.run = run
    region.start()
