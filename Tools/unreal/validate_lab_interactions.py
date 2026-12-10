"""PIE regression for the C1 handoff, angled tile shots and console artwork."""
import sys
from pathlib import Path
import unreal as u

sys.path.insert(0,str(Path(__file__).parent))
import validate_region_puzzle as q

q.OUT = Path(__file__).resolve().parents[2]/'Saved/LabInteractions'


def test_door():
    gate = q.actors['OA_TutorialGate']
    camera = q.actors['OA_C1_Camera']
    q.aim_feed_at(camera,gate)
    yield from q.until(lambda:q.prop('DoorInSight'))
    q.input_down('E',True)
    yield from q.until(lambda:q.prop('DoorCharge')>.85)
    q.input_down('E',False)
    yield from q.until(lambda:q.prop('DoorCharge')==0)
    q.check('Early release leaves door retryable',gate.get_actor_enable_collision() and not q.prop('CameraLearned'))
    q.input_down('E',True)
    yield from q.until(lambda:q.prop('DoorOpening'))
    q.check('Charge completion does not announce a closed door',
            not q.prop('CameraLearned') and gate.get_actor_enable_collision() and 'Lab is yours' not in q.prop('HostText'))
    q.input_down('E',False)
    q.input_down('Q',True)
    yield from q.until(lambda:not q.prop('RemoteActive'))
    q.input_down('Q',False)
    yield from q.until(lambda:q.prop('CameraLearned'),2)
    q.check('Exit feed on first opening frame still completes the door',
            not q.prop('DoorOpening') and not gate.get_actor_enable_collision() and gate.get_editor_property('hidden')
            and 'Lab is yours' in q.prop('HostText'))
    q.pos(4530,1800)
    for _ in range(500):
        if q.p.get_actor_location().x>4950:break
        q.p.add_movement_input(u.Vector(1,0,0),1,False)
        yield 0
    q.check('Character traverses the open C1 doorway',q.p.get_actor_location().x>4950)


def shot(tile,index,dy,dz):
    target=tile.get_actor_location()
    q.look(u.Vector(target.x-4,target.y+dy,target.z+dz))
    yield .2
    before=q.prop('PuzzleMask')
    q.input_down('LeftMouseButton',True)
    yield .065
    q.input_down('LeftMouseButton',False)
    yield .40
    after=q.prop('PuzzleMask')
    expected_material=q.prop('PuzzleOnMaterial' if after & (1<<index) else 'PuzzleOffMaterial')
    q.check(f'Single click at {index} offset ({dy},{dz}) updates that face only',
            (before^after)==1<<index and tile.static_mesh_component.get_material(0)==expected_material,
            dict(before=before,after=after,position=str(q.p.get_actor_location())))


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play();yield 3;q.setup()
    yield from q.confirm_ground_note();yield from q.wait_for_control()
    yield from q.reach_training_camera()
    yield from test_door()
    tiles=q.prop('PuzzleTiles')
    for x,y in [(6290,3910),(6430,3990),(6518,3800)]:
        q.pos(x,y);yield .4
        for i in range(9):
            yield from shot(tiles[i],i,0,0)
            if i in (4,5):
                for dy,dz in [(-26,25),(26,-25),(0,0)]:
                    yield from shot(tiles[i],i,dy,dz)
    q.pos(6220,3400);yield .4;q.look(q.actors['OA_PuzzleClearButton'])
    yield from q.shot('clear-arrow')
    q.check('One clear glyph and no old segmented arrow',
            'OA_ClearReturnGlyph' in q.actors and not any(n.startswith(('OA_ClearArrowArc','OA_ClearArrowHead')) for n in q.actors))


q.run=run
q.start()
