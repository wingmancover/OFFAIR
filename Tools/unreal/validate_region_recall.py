"""PIE checks for the one-shot retained pass and the remote cutaway. No desktop input."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).parent))
import validate_region_puzzle as q
import validate_security_override as retry

q.OUT=Path(__file__).resolve().parents[2]/'Saved/RegionRecall'
prop,check=q.prop,q.check


def begin():
    q.L.editor_request_begin_play()
    yield 3
    q.setup()
    check('Recall assets available',prop('Initialized') and all(u.load_asset('/Game/OFFAIR/Region/Recall/'+s) for s in
          ['S_OnAir','S_Inner','S_PassDraw','S_Relay','SM_F_Grip_Glove']))
    check('Host starts with broadcast sound',prop('HostCueCount')>0 and not prop('DrawCueCount'))
    yield from q.confirm_ground_note()
    yield from q.wait_for_control()
    check('Only the note intro at first death',not prop('GuideShot') and not prop('PassRevealed')
          and not prop('DrawCueCount') and prop('InnerCueCount')>0)
    yield from q.teaching()


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    for name in ['BP_RegionLoopDirector','BP_RegionHUD']:
        check(name+' compiles',u.BlueprintEditorLibrary.compile_blueprint(u.load_asset(q.BASE+name)))
    yield from begin()
    yield from retry.tap('Tab')
    check('Physical card in inventory',prop('RecordsOpen') and prop('CardCollected'))
    yield from q.shot('inventory-first')
    yield from retry.tap('Tab')
    yield from q.tiles(151)
    yield from q.press_submit()
    yield from q.until(lambda:prop('Transition')==2)
    before=prop('InnerCueCount')
    yield from q.until(lambda:prop('GuideShot')==1)
    check('Body locked, no advance line',q.pc.is_move_input_ignored() and q.pc.is_look_input_ignored()
          and not prop('SubtitleText') and not prop('PassRevealed') and prop('HasAccessCard'))
    clock=lambda:u.GameplayStatics.get_time_seconds(q.w)
    start=clock()
    u.GameplayStatics.set_global_time_dilation(q.w,.45)
    yield from q.until(lambda:clock()-start>=.4)
    camera=q.pc.get_view_target()
    check('Start near floor, no card yet',camera!=q.p and camera.get_actor_location().z<35 and not prop('DrawCueCount'))
    yield from q.capture_frame('floor')
    u.GameplayStatics.set_global_time_dilation(q.w,1.)
    yield from q.until(lambda:clock()-start>=3.31)
    check('Standing height before pickup',camera.get_actor_location().z>130 and not prop('SubtitleText'))
    yield from q.until(lambda:clock()-start>=4.85)
    u.GameplayStatics.set_global_time_dilation(q.w,.45)
    yield from q.capture_frame('lifting')
    yield from q.until(lambda:clock()-start>=5.60)
    check('Card is up before the voice',prop('DrawCueCount')==1 and not prop('SubtitleText')
          and prop('InnerCueCount')==before,[clock()-start,prop('SubtitleText'),prop('DrawCueCount')])
    yield from q.capture_frame('before-line')
    u.GameplayStatics.set_global_time_dilation(q.w,1.)
    yield from q.until(lambda:prop('PassRevealed'))
    yield .27
    yield from q.capture_frame('pass')
    check('One inner cue on the first card line',prop('InnerCueCount')==before+1
          and 'access card' in prop('SubtitleText') and prop('SubtitleSpeaker')==2)
    yield from retry.tap('Tab')
    check('No records over the insert',not prop('RecordsOpen'))
    yield from q.until(lambda:prop('GuideShot')!=1)
    check('Panel insert',prop('GuideShot')==2 and q.pc.get_view_target()!=q.p)
    yield from q.shot('panel')
    yield from q.until(lambda:not prop('GuideShot'))
    check('Control and location restored',not q.pc.is_move_input_ignored() and q.pc.get_view_target()==q.p
          and q.p.get_actor_location().x<600)
    check('No preview mesh or fill left behind',not q.p.get_components_by_class(u.PointLightComponent)
          and not any(c.static_mesh and c.static_mesh.get_name() in ('SM_F_Grip_Glove','SM_CameraBadge')
                      for c in q.p.get_components_by_class(u.StaticMeshComponent)))
    yield from retry.tap('Tab')
    count=prop('InnerCueCount')
    yield from q.shot('backpack')
    yield from retry.tap('Tab')
    check('No replay on record close',count==prop('InnerCueCount'))
    # Deliberately put an opaque barrier between the body and both stands.
    q.pos(4000,2350)
    yield .3
    blocker=u.OffairScriptTestLibrary.spawn_test_actor(q.w,u.StaticMeshActor)
    mesh=blocker.static_mesh_component
    mesh.set_mobility(u.ComponentMobility.MOVABLE)
    mesh.set_static_mesh(u.load_asset('/Engine/BasicShapes/Cube'))
    blocker.set_actor_scale3d(u.Vector(1,30,6))
    blocker.set_actor_location(u.Vector(2450,1800,280),False,True)
    q.look(q.actors['OA_G2_Weapon'])
    yield from q.shot('body-blocked')
    yield from q.interact(q.actors['OA_C1_Housing'],(4000,2350))
    yield .4
    rotation=q.pc.get_control_rotation()
    pos=q.p.get_actor_location()
    q.aim_feed_at(q.actors['OA_C1_Camera'],prop('SecurityPanel'))
    yield from q.until(lambda:prop('SecurityInSight'))
    q.input_down('E',True)
    yield from q.until(lambda:prop('SecurityDisabled'),4)
    q.input_down('E',False)
    check('Relay click once and wait for Q',prop('RelayCueCount')==1 and prop('RemoteActive') and not prop('GuideShot'))
    yield from retry.tap('Q')
    check('Both stands cutaway',prop('GuideShot')==3 and q.pc.get_view_target()!=q.p and q.pc.is_move_input_ignored())
    yield from q.shot('stands-blocked')
    for stage,name in [(4,'amber-safe'),(5,'cyan-safe')]:
        yield from q.until(lambda:prop('GuideShot')==stage,4)
        check(name+' close-up behind cover',q.pc.is_move_input_ignored() and
              (q.pc.get_view_target().get_actor_location()-q.actors['OA_G%d_Weapon'%(stage-3)].get_actor_location()).length()<450)
        yield .45
        yield from q.capture_frame(name)
    blocker.destroy_actor()
    yield from q.until(lambda:not prop('GuideShot'))
    r=q.pc.get_control_rotation()
    check('Return to pre-hack body and aim',q.pc.get_view_target()==q.p and not q.pc.is_look_input_ignored()
          and not q.pc.is_move_input_ignored() and (q.p.get_actor_location()-pos).length()<2
          and abs(r.yaw-rotation.yaw)<.5 and abs(r.pitch-rotation.pitch)<.5,[str(rotation),str(r)])
    yield from retry.die()
    check('No repeat inspection',not prop('GuideShot') and prop('DrawCueCount')==1)
    yield from retry.connect_from_a()
    yield from retry.tap('E')
    yield from retry.tap('Q')
    check('Quick override has no second insert',not prop('GuideShot') and prop('SecurityDisabled')
          and prop('RelayCueCount')==2 and q.pc.get_view_target()==q.p)
    yield from q.interact(q.actors['OA_G2_Weapon'],(1270,1200))
    check('Bypass works',prop('HasGun') and not q.guards())
    yield from q.interact(q.actors['OA_C1_Housing'],(4000,2350))
    yield from q.unlock_lab()
    yield from retry.tap('Q')
    yield from q.tiles(457)
    yield from q.press_submit()
    yield from q.interact(q.actors['OA_MemoryB_Case'],(9200,4400))
    check('Bypass reaches memory B',prop('CheckpointSaved') and prop('GuideShot')==6)
    yield from q.until(lambda:prop('SubtitleText')=='I left it there.',20)
    yield from q.wait_for_control()
    check('Recognition returns control before overlook',not q.pc.is_move_input_ignored()
          and q.pc.get_view_target()==q.p and not prop('VistaPlayed'))
    yield from retry.die()
    check('B keeps inventory, no inspection',prop('CheckpointSaved') and prop('HasAccessCard')
          and prop('HasGun') and not prop('GuideShot') and prop('DrawCueCount')==1)
    q.L.editor_request_end_play()
    yield 1
    yield from begin()
    yield from q.tiles(457)
    yield from q.press_submit()
    yield from q.interact(q.actors['OA_MemoryB_Case'],(9200,4400))
    yield from retry.die()
    check('Direct B path never stages a card reveal',prop('CheckpointSaved') and prop('HasAccessCard')
          and prop('HasGun') and not prop('PassRevealed') and not prop('DrawCueCount') and not prop('GuideShot'))
    yield from retry.tap('Tab')
    yield from q.shot('inventory-b')
    yield from retry.tap('Tab')
    q.L.editor_request_end_play()
    yield 1
    yield from begin()
    q.call('ApplyRegionDamage',10000.,prop('AttemptId'))
    yield from q.until(lambda:prop('GuideShot')==1)
    yield .73
    q.call('ApplyRegionDamage',10000.,prop('AttemptId'))
    check('Interrupted inspection releases temporary props immediately',not prop('GuideShot')
          and not q.p.get_components_by_class(u.PointLightComponent) and not prop('PassRevealed'))
    yield from q.until(lambda:prop('GuideShot')==2,15)
    q.call('ApplyRegionDamage',10000.,prop('AttemptId'))
    yield from q.wait_for_control()
    check('Interrupted panel restores body, no replay after reveal',prop('PassRevealed') and not prop('GuideShot')
          and q.pc.get_view_target()==q.p and not q.pc.is_move_input_ignored())
    yield from retry.connect_from_a()
    q.input_down('E',True)
    yield from q.until(lambda:prop('SecurityDisabled'),4)
    q.input_down('E',False)
    yield from retry.tap('Q')
    check('Regular spawn can frame stands',prop('GuideShot')==3)
    q.call('ApplyRegionDamage',10000.,prop('AttemptId'))
    yield from q.wait_for_control()
    check('Cutaway interrupted by death resets security and input',not prop('GuideShot')
          and not prop('SecurityDisabled') and prop('OverrideLearned') and not prop('RemoteActive')
          and q.pc.get_view_target()==q.p and not q.pc.is_look_input_ignored())


q.run=run
if __name__=='__main__':
    q.start()
