"""Incremental Signal Lab tutorial art. Keeps placed gameplay actors, references and layout."""
import math
import sys
from pathlib import Path
import unreal as u

sys.path.insert(0,str(Path(__file__).parent))
import build_two_room_layout as layout


def build(reimport_badge=False):
    assert layout.LEVELS.load_level(layout.MAP)
    actors={a.get_actor_label():a for a in layout.ACTORS.get_all_level_actors()}
    assets=layout.ASSETS
    folder='/Game/OFFAIR/Region/Props'
    badge_path=folder+'/SM_CameraBadge/StaticMeshes/SM_CameraBadge'
    if reimport_badge or not assets.does_asset_exist(badge_path):
        source=layout.ROOT/'Saved/CameraLesson/SM_CameraBadge.glb'
        assert source.exists(),'Generate the badge with Tools/art/build_camera_badge.py first.'
        task=u.AssetImportTask()
        for k,v in dict(filename=str(source),destination_path=folder,automated=True,save=True,
                        replace_existing=reimport_badge).items():
            task.set_editor_property(k,v)
        u.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
    badge=u.load_asset(badge_path)
    assert isinstance(badge,u.StaticMesh),assets.list_assets(folder,True)
    card=actors['OA_CameraAccessCard']
    card.static_mesh_component.set_static_mesh(badge)
    card.static_mesh_component.set_material(0,badge.get_material(0))
    card.set_actor_scale3d(u.Vector(1,1,1))
    extent=badge.get_bounds().box_extent
    assert extent.z>20,(extent,badge_path)
    for key in ('ivory','metal','seam','cyan','white'):
        layout.MATS[key]=u.load_asset(layout.MAT_DIR+'/M_Lay_'+key)
    tracer=layout.MATS['white']
    if not tracer.get_editor_property('used_with_nanite'):
        u.MaterialEditingLibrary.set_material_usage(tracer,u.MaterialUsage.MATUSAGE_NANITE)
        assert assets.save_loaded_asset(tracer,False)
    def piece(name,pos,size,mat,yaw=0,cylinder=False):
        actor=actors.get('OA_'+name)
        if not actor:
            mesh=u.load_asset('/Engine/BasicShapes/Cylinder') if cylinder else None
            actor=layout.box(name,pos,size,mat,False,(0,yaw,0),'POI_Props',mesh)
            actors['OA_'+name]=actor
        return actor
    for key in ('C1','C2'):
        housing=actors['OA_'+key+'_Housing']; at=housing.get_actor_location()
        x,y=at.x,at.y; yaw=housing.get_actor_rotation().yaw
        angle=math.radians(yaw)
        def swivel(front,side,z):
            return (x+front*math.cos(angle)-side*math.sin(angle),
                    y+front*math.sin(angle)+side*math.cos(angle),z)
        base=actors['OA_'+key+'_Base']
        base.set_actor_scale3d(u.Vector(.86,.68,.085))
        base.set_actor_location(u.Vector(x,y,4.25),False,True)
        post=actors['OA_'+key+'_Post']
        post.set_actor_scale3d(u.Vector(.25,.28,2.76))
        post.set_actor_location(u.Vector(x,y,148),False,True)
        piece(key+'_EquipmentFoot',(x,y,32),(42,40,48),'seam',yaw)
        for i,(dx,dy) in enumerate([(-35,-26),(-35,26),(35,-26),(35,26)]):
            piece(key+'_Bolt'+str(i),(x+dx,y+dy,9.5),(6,6,4),'ivory',cylinder=True)
        piece(key+'_YokeBridge',swivel(0,0,290),(29,58,10),'seam',yaw)
        for side in (-1,1):
            piece(key+('_LeftArm' if side<0 else '_RightArm'),swivel(0,side*25,307),(22,8,35),'metal',yaw)
            piece(key+('_LeftBearing' if side<0 else '_RightBearing'),swivel(0,side*30,320),(12,4,12),'ivory',yaw)
        piece(key+'_LensHood',swivel(6,0,338),(76,42,4),'metal',yaw)
    lamp=piece('C1_AccessIndicator',(4300,2700,283),(32,35,9),'cyan')
    lamp.set_actor_hidden_in_game(True)
    gate=actors['OA_TutorialGate']
    gate.static_mesh_component.set_material(0,layout.MATS['seam'])
    for y in (1505,2095):
        piece('LabDoorJamb'+str(y),(4780,y,242),(32,18,484),'metal')
        piece('LabDoorLight'+str(y),(4762,y,268),(3,8,305),'cyan')
    # Start with the shutter just off-centre. Players have a short pan to find it.
    actors['OA_C1_Camera'].set_actor_rotation(u.Rotator(pitch=-8,yaw=-100),False)
    director=actors['OA_RegionLoopDirector']
    director.set_editor_property('CameraReadyLamp',lamp)
    director.set_editor_property('PlayerTracerMaterial',layout.MATS['white'])
    assert layout.LEVELS.save_current_level()
    u.log(f'OFFAIR_CAMERA_LESSON_SAVED badge bounds={extent} material={badge.get_material(0)}')
    import build_region_feedback
    build_region_feedback.build()


if __name__=='__main__':
    build()
