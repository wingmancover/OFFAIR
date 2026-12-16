"""Offscreen PIE review of the player-facing HUD. No desktop input or asset saves."""
import sys
from pathlib import Path
import unreal as u

sys.path.insert(0,str(Path(__file__).parent))
import validate_region_puzzle as q
import validate_security_override as retry
import validate_region_presentation as presentation

q.OUT=Path(__file__).resolve().parents[2]/'Saved/RegionHUD'


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    for name in ['BP_RegionLoopDirector','BP_RegionHUD']:
        q.check(name+' compiles',u.BlueprintEditorLibrary.compile_blueprint(u.load_asset(q.BASE+name)))
    q.L.editor_request_begin_play()
    yield 3
    q.setup()
    q.check('Region ready',q.prop('Initialized') and not q.prop('FailureText'))
    yield from q.capture_frame('stage')
    yield from q.interact(q.actors['OA_RedNote'],(600,1800))
    q.check('Note waits for confirmation',q.prop('RecordsOpen') and not q.prop('RedNoteRead'))
    yield from q.shot('note')
    yield from retry.tap('E')
    yield from q.capture_frame('overload')
    yield from q.until(lambda:q.prop('Transition')==2)
    yield .45
    yield from q.capture_frame('rewind')
    yield from q.wait_for_control()
    yield from q.reach_training_camera()
    yield from q.unlock_lab(True)
    yield from q.capture_frame('door')
    yield from retry.tap('Q')
    yield from q.interact(q.actors['OA_C2_Housing'],(7100,4100))
    yield from q.shot('lab-feed')
    q.aim_feed_at(q.actors['OA_C2_Camera'],q.actors['OA_POI_T'].get_actor_location())
    yield from q.until(lambda:q.prop('PatternObserved'))
    yield from q.shot('pattern')
    yield from retry.tap('Q')
    yield from q.tiles(151)
    yield from q.press_submit()
    q.check('Wrong answer pending',q.prop('PuzzleSubmitting'))
    yield from q.capture_frame('wrong')
    yield from q.until(lambda:q.prop('AttemptId')==3)
    yield from q.wait_for_control()
    yield from q.shot('choice')
    yield from presentation.shot('choice-wide','2560x1080')
    yield from presentation.shot('choice-small','1280x720')
    yield from retry.tap('Tab')
    q.check('Records with retained card',q.prop('RecordsOpen') and q.prop('HasAccessCard'))
    yield from q.shot('records')
    yield from retry.tap('Tab')
    yield from retry.connect_from_a()
    q.input_down('E',True)
    try:
        yield from q.until(lambda:q.prop('SecurityCharge')>=.65)
        yield from q.capture_frame('override')
        yield from q.until(lambda:q.prop('SecurityDisabled'),4)
    finally:
        q.input_down('E',False)
    yield from q.shot('offline')
    yield from retry.tap('Q')
    yield from retry.die()
    yield from retry.connect_from_a()
    yield from q.shot('quick')
    yield from retry.tap('E')
    q.check('Learned override uses a single press',q.prop('SecurityDisabled'))
    yield from retry.tap('Q')
    yield from q.interact(q.actors['OA_G1_Weapon'],(1270,2400))
    q.check('Bypass',q.prop('HasGun') and not q.prop('LivingGuards'))
    q.look(q.actors['OA_C1_Housing'])
    yield from q.shot('armed')
    yield from q.interact(q.actors['OA_C1_Housing'],(4000,2350))
    yield from q.unlock_lab()
    yield from retry.tap('Q')
    yield from q.tiles(457)
    q.pos(6190,3410)
    yield .3
    q.look(q.actors['OA_PuzzleSubmitButton'])
    yield from q.shot('submit')
    yield from q.press_submit()
    yield from q.capture_frame('correct')
    yield from q.interact(q.actors['OA_MemoryB_Case'],(9200,4400))
    q.check('B without GM',q.prop('CheckpointSaved') and not q.prop('DebugPrepared'))
    yield from q.wait_for_control()
    yield from q.shot('memory')
    yield from presentation.walk(u.Vector(9900,4400,100))
    for _ in range(240):
        if q.prop('VistaActive'):
            break
        q.p.add_movement_input(u.Vector(1,0,0),1,False)
        yield 0
    q.check('Vista',q.prop('VistaActive'))
    yield from q.shot('vista')
    yield from q.until(lambda:q.prop('TitleActive'),14)
    yield from q.capture_frame('title')
    yield from q.until(lambda:not q.prop('TitleActive'))
    q.check('Control after title',not q.pc.is_move_input_ignored() and not q.prop('FailureText'))


q.run=run
if __name__=='__main__':
    q.start()
