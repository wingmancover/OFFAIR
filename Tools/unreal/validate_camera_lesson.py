"""Offscreen normal route, then a real walk through the shutter/turn and one puzzle shot."""
import sys
import math
from pathlib import Path
import unreal as u
sys.path.insert(0,str(Path(__file__).parent))
import validate_region_puzzle as q

q.OUT=Path(__file__).resolve().parents[2]/'Saved/CameraLesson'


def walk(x,y):
    start=u.GameplayStatics.get_time_seconds(q.w)
    q.input_down('W',True)
    try:
        while True:
            pos=q.p.get_actor_location(); dx=x-pos.x; dy=y-pos.y
            if math.hypot(dx,dy)<100: return
            assert u.GameplayStatics.get_time_seconds(q.w)-start < 12, f'Walk blocked at {pos} en route to {x},{y}'
            q.pc.set_control_rotation(u.Rotator(yaw=math.degrees(math.atan2(dy,dx))))
            yield 0
    finally:
        q.input_down('W',False)


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play();yield 4;q.setup()
    q.check('Director initialized from saved level',q.prop('Initialized') and not q.prop('FailureText'))
    yield from q.confirm_ground_note();yield from q.wait_for_control()
    yield from q.teaching(True)
    for x,y in [(4250,1800),(5050,1800),(6000,1800),(6000,3000)]:
        yield from walk(x,y)
    q.check('Walked through D1 and turned into Signal Lab',q.prop('InPuzzleRoom') and not q.prop('RemoteActive'))
    yield from q.tiles(1)
    q.check('Straight player round toggles exactly one tile',q.prop('PuzzleMask')==1)
    q.call('RequestRegionDeath',q.prop('AttemptId'));yield from q.wait_for_control()
    q.check('Unsaved retry closes shutter and resets charge and lamp',
        not q.prop('HasAccessCard') and not q.prop('CameraLearned') and q.prop('DoorCharge')==0 and
        q.actors['OA_TutorialGate'].get_actor_enable_collision() and q.actors['OA_C1_AccessIndicator'].get_editor_property('hidden'))
    yield from q.teaching()
    q.check('Remembered remote lesson survives retry',q.prop('CameraLessonNarrated'))


q.run=run
if __name__=='__main__':
    q.start()
