"""Focused rendered framing check after camera-only edits; explicit GM setup, not progression proof."""
import sys
from pathlib import Path
import unreal as u
sys.path.insert(0,str(Path(__file__).parent))
import validate_region_presentation as presentation
q=presentation.q
q.OUT=Path(__file__).resolve().parents[2]/'Saved/PresentationFix/Vista'
q.report={'status':'running','checks':[],'captures':[],
          'input':'Explicit GM fixture for final authored camera framing; no physical keys'}

def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play();yield 3;q.setup()
    yield from q.confirm_ground_note();yield from q.wait_for_control()
    q.key('F1');q.key('Two');q.key('Three');q.key('F1');yield .2;q.key('E');yield .3
    q.check('B fixture explicitly saved',q.prop('CheckpointSaved'))
    yield from q.wait_for_control()
    q.pos(10400,4400);yield .2
    q.check('Authored vista starts',q.prop('VistaActive'))
    camera=q.prop('VistaCamera');component=camera.get_component_by_class(u.CameraComponent)
    q.check('No camera aspect lock',not component.get_editor_property('constrain_aspect_ratio'))
    q.check('Wider overview lens',abs(component.get_editor_property('field_of_view')-95)<.01)
    yield from q.until(lambda:q.prop('VistaProgress')==1)
    q.check('Panorama high and behind both rooms',camera.get_actor_location().z>=14499 and camera.get_actor_location().x<=-999)
    yield from presentation.shot('vista-final-16x9','1600x900')
    yield from presentation.shot('vista-final-wide','2560x1080')
    yield from q.until(lambda:q.prop('AudiencePhase')==3,10)
    yield from presentation.shot('gallery-wide','2560x1080')
    yield from q.until(lambda:not q.prop('VistaActive'),15)
    q.check('Returns to body with controls restored',not q.prop('VistaActive') and q.pc.get_view_target()==q.p and not q.pc.is_move_input_ignored())
    q.check('Memory and weapon preserved',q.prop('CheckpointSaved') and q.prop('HasGun'))
    for branch in ('skip','death','lost camera'):
        yield from presentation.fresh_debug_saved()
        sky=q.actors['OA_Dome_Shell'].static_mesh_component
        original=sky.get_material(0)
        q.pos(10400,4400)
        yield from q.until(lambda:q.prop('AudiencePhase')==3,16)
        q.check('Open before '+branch,q.prop('GalleryOpen')>.99 and sky.get_material(0)!=original)
        if branch=='skip':
            q.key('SpaceBar')
            yield from q.until(lambda:q.prop('TitleActive'))
            initial=u.GameplayStatics.get_time_seconds(q.w)
            start=q.p.get_actor_location()
            while u.GameplayStatics.get_time_seconds(q.w)-initial<.35:
                q.p.add_movement_input(u.Vector(-1,0,0),1,False)
                yield 0
            q.check('Player moves during title',(q.p.get_actor_location()-start).length()>10)
            yield from q.until(lambda:not q.prop('TitleActive'))
            elapsed=u.GameplayStatics.get_time_seconds(q.w)-initial
            q.check('One three-second title after skip',q.prop('TitlePlayCount')==1 and 2.9<=elapsed<=3.15,elapsed)
        elif branch=='death':
            old=q.prop('AttemptId')
            q.call('ApplyRegionDamage',10000.,old)
            yield from q.until(lambda:q.prop('AttemptId')!=old)
            yield from q.wait_for_control()
        else:
            q.prop('VistaCamera').destroy_actor()
            yield 1.5
        q.check('Restore sky and release effects on '+branch,sky.get_material(0)==original
                and not q.prop('GalleryOpen') and not q.prop('AudiencePhase')
                and not q.d.get_components_by_class(u.InstancedStaticMeshComponent)
                and not q.d.get_components_by_class(u.SpotLightComponent))
        q.check('Restore saved body on '+branch,q.prop('CheckpointSaved') and not q.prop('VistaActive')
                and q.pc.get_view_target()==q.p and not q.pc.is_move_input_ignored()
                and not q.pc.is_look_input_ignored() and q.prop('TitlePlayed')==(branch=='skip'))

q.run=run
if __name__=='__main__':q.start()
