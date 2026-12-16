"""Offscreen PIE. Normal route first, then a separate interruption fixture."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).parent))
import validate_region_puzzle as q
import validate_region_presentation as presentation
import validate_region_recall as recall

q.OUT=Path(__file__).resolve().parents[2]/'Saved/MemoryB'
check,prop=q.check,q.prop


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    for name in ['BP_RegionLoopDirector','BP_RegionHUD']:
        check(name+' compiles',u.BlueprintEditorLibrary.compile_blueprint(u.load_asset(q.BASE+name)))
    yield from recall.begin()
    check('Four audio assets load',all(u.load_asset('/Game/OFFAIR/Region/Recall/S_'+s)
          for s in ('Rise','Recollect','Paper','Ident')))
    yield from q.interact(q.actors['OA_C2_Housing'],(7100,4100))
    yield .6
    q.aim_feed_at(q.actors['OA_C2_Camera'],q.actors['OA_POI_T'].get_actor_location())
    yield 1
    check('C2 confirmed the pattern',prop('PatternObserved'))
    q.key('Q')
    yield .3
    yield from q.tiles(457)
    yield from q.press_submit()
    yield from q.interact(q.actors['OA_MemoryB_Case'],(9200,4400))
    check('Save precedes memory, direct route',prop('CheckpointSaved') and prop('GuideShot')==6
          and prop('CardCollected') and prop('DeathCount')==1 and not prop('DebugPrepared')
          and not prop('PassRevealed') and q.pc.is_move_input_ignored())
    note=prop('Note')
    hidden=note.get_editor_property('hidden')
    original=note.get_actor_location()
    ammo=prop('Ammo')
    q.key('Tab')
    q.key('E')
    q.call('SetRegionFiring',True)
    yield .43
    check('No input leakage',not prop('RecordsOpen') and prop('Ammo')==ammo and prop('SaveSoundCount')==1)
    yield from q.capture_frame('terminal')
    yield from q.until(lambda:q.pc.get_view_target().get_actor_location().x<1000)
    check('Only camera returned to A',q.p.get_actor_location().x>9000 and not prop('VistaActive'))
    yield .56
    yield from q.capture_frame('room')
    u.GameplayStatics.set_global_time_dilation(q.w,.55)
    yield from q.until(lambda:q.pc.get_view_target().get_actor_rotation().pitch < -43)
    yield from q.capture_frame('held')
    yield from q.until(lambda:q.pc.get_view_target().get_actor_location().z<88)
    yield from q.capture_frame('placing')
    yield from q.until(lambda:prop('SubtitleSpeaker')==1)
    check('Opening line recalled','Welcome to the arena' in prop('SubtitleText'))
    yield .46
    yield from q.capture_frame('placed')
    u.GameplayStatics.set_global_time_dilation(q.w,1.)
    yield from q.until(lambda:prop('SubtitleText')=='That note...')
    check('Return to B before recognition',q.pc.get_view_target().get_actor_location().x>9000)
    yield from q.until(lambda:prop('SubtitleText')=='I left it there.')
    check('Recognition is internal',prop('SubtitleSpeaker')==2)
    yield from q.capture_frame('realization')
    yield from q.wait_for_control()
    check('Note restored after memory',note.get_editor_property('hidden')==hidden and
          (note.get_actor_location()-original).length()<.01 and not prop('NoteCollected'))
    check('Control restored, no automatic vista',q.pc.get_view_target()==q.p and not q.pc.is_move_input_ignored()
          and not q.pc.is_look_input_ignored() and not prop('VistaPlayed') and not prop('TitlePlayed'))
    yield .2
    yield from q.capture_frame('to-overlook')
    yield from presentation.walk(u.Vector(9900,4400,100))
    for _ in range(240):
        if prop('VistaActive'): break
        q.p.add_movement_input(u.Vector(1,0,0),1,False)
        yield 0
    check('Walk starts vista once',prop('VistaActive') and prop('VistaPlayCount')==1)
    yield from q.until(lambda:prop('SubtitleText')=='Well done, contestant.')
    yield from q.until(lambda:prop('SubtitleText')=="Now, let's begin.")
    check('Host at panorama, no early title',prop('SubtitleSpeaker')==1 and not prop('TitlePlayed'))
    yield from q.capture_frame('panorama')
    yield from q.until(lambda:prop('TitleActive'))
    check('Live control at title',not q.pc.is_move_input_ignored() and prop('TitleRemaining')>=2.9)
    yield from q.capture_frame('title')
    yield from q.until(lambda:not prop('TitleActive'))
    yield from recall.retry.die()
    check('B recovery never restarts inserts',not prop('GuideShot') and prop('TitlePlayCount')==1
          and prop('HasAccessCard') and prop('HasGun') and prop('CheckpointSaved'))
    yield from presentation.fresh_debug_saved(wait_for_memory=False)
    yield from q.until(lambda:q.pc.get_view_target().get_actor_location().x<1000)
    yield from recall.retry.die()
    check('Interrupted flashback restores saved B and cleans up',prop('CheckpointSaved') and not prop('GuideShot')
          and q.pc.get_view_target()==q.p and not q.pc.is_move_input_ignored()
          and q.p.get_actor_location().x>9000 and not prop('TitlePlayed')
          and not any(c.static_mesh and c.static_mesh.get_name()=='SM_F_Grip_Glove'
                      for c in q.p.get_components_by_class(u.StaticMeshComponent)))


q.run=run
if __name__=='__main__':
    q.start()
