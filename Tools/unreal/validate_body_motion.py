"""Sandbox PIE: injected movement keys, view recovery and camera hand-off."""
from pathlib import Path
import sys

import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
import validate_region_puzzle as region

region.OUT = Path(__file__).resolve().parents[2] / 'Saved/BodyMotion'
region.report['input'] = 'PIE injected keys and runtime fixtures. No physical input.'


def tap_shift(key='LeftShift'):
    region.input_down(key, True)
    try:
        yield .08
    finally:
        region.input_down(key, False)
    yield .05


def run():
    assert region.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Sandbox')
    region.L.editor_request_begin_play()
    yield 3
    region.setup()
    pawn = region.p
    movement = pawn.character_movement
    eye = pawn.get_component_by_class(u.CameraComponent)
    origin = eye.get_editor_property('relative_location').copy()
    base_fov = eye.field_of_view

    def offset():
        return (eye.get_editor_property('relative_location') - origin).length()

    def neutral(label):
        region.check(label, offset() < .02 and abs(eye.field_of_view - base_fov) < .02,
                     [offset(), eye.field_of_view, base_fov])

    def sample_stride(duration):
        heights = []
        end = u.GameplayStatics.get_time_seconds(region.w) + duration
        while u.GameplayStatics.get_time_seconds(region.w) < end:
            heights.append(eye.get_editor_property('relative_location').z - origin.z)
            yield 0
        return max(heights) - min(heights)

    region.check('Cruise at spawn', movement.max_walk_speed == 460, movement.max_walk_speed)
    region.pc.set_control_rotation(u.Rotator())
    region.input_down('W', True)
    try:
        yield .28
        region.check('Short approach stays precise', 360 < pawn.get_velocity().x < 500, pawn.get_velocity().x)
        walk_span = yield from sample_stride(.82)
        region.check('W alone stays at cruise', abs(pawn.get_velocity().x - 460) < 5
                     and abs(eye.field_of_view - base_fov) < .05, pawn.get_velocity().x)
        yield from tap_shift()
        yield .37
        region.check('Sprint after releasing Shift', pawn.get_velocity().x > 640, pawn.get_velocity().x)
        region.check('Bounded FOV increase', 4 < eye.field_of_view - base_fov < 5.6, eye.field_of_view)
        run_span = yield from sample_stride(.45)
        region.check('Stronger bounded stride without aim drift', walk_span * 1.18 < run_span < 2.4
                     and abs(region.pc.get_control_rotation().yaw) < .01
                     and abs(region.pc.get_control_rotation().pitch) < .01, [walk_span, run_span])
        yield from tap_shift()
        yield .58
        region.check('Second tap returns to walking while W stays down', abs(pawn.get_velocity().x - 460) < 5
                     and abs(eye.field_of_view - base_fov) < .05, [pawn.get_velocity().x, eye.field_of_view])
    finally:
        region.input_down('W', False)
    yield 1.2
    neutral('Stop settles without drift')
    region.pos(400, 1800)
    yield .4
    yield from tap_shift('RightShift')
    yield .3
    neutral('Arming sprint while still does not shake')
    region.input_down('D', True)
    try:
        yield .45
        region.check('Strafe weight without running', .25 < offset() < 3 and movement.max_walk_speed == 460,
                     [offset(), movement.max_walk_speed, pawn.get_velocity().y])
    finally:
        region.input_down('D', False)
    yield .8
    region.input_down('W', True)
    try:
        yield .55
        region.check('Right Shift enabled sprint survives idle and strafe', pawn.get_velocity().x > 640,
                     pawn.get_velocity().x)
    finally:
        region.input_down('W', False)
    yield .95
    neutral('Releasing W settles camera while sprint is enabled')
    region.input_down('S', True)
    try:
        yield .48
        region.check('Reverse stays at cruise', abs(pawn.get_velocity().x + 460) < 5, pawn.get_velocity().x)
    finally:
        region.input_down('S', False)
    yield .4
    region.input_down('W', True)
    try:
        yield .6
        region.check('Forward resumes sprint without a new tap', pawn.get_velocity().x > 640, pawn.get_velocity().x)
        region.input_down('RightShift', True)
        yield .85
        region.check('Holding Shift toggles only once', abs(pawn.get_velocity().x - 460) < 5,
                     pawn.get_velocity().x)
    finally:
        region.input_down('RightShift', False)
        region.input_down('W', False)
    yield .7
    region.input_down('SpaceBar', True)
    yield .08
    region.input_down('SpaceBar', False)
    yield from region.until(lambda: movement.is_falling(), 1)
    yield from region.until(lambda: not movement.is_falling(), 2)
    yield .06
    region.check('Landing compression', .3 < offset() < 4, offset())
    yield 1
    neutral('Landing settles')
    region.call('ApplyRegionDamage', 1., region.prop('AttemptId'))
    yield .04
    region.check('Damage impulse shifts eye without changing aim', .02 < offset() < 2
                 and abs(region.pc.get_control_rotation().yaw) < .01, offset())
    yield .7
    neutral('Damage impulse settles')
    yield from region.confirm_ground_note()
    yield from region.wait_for_control()
    yield .3
    neutral('First rewind restores eye')
    yield from tap_shift()
    region.input_down('W', True)
    try:
        yield .65
        region.check('Sprinting before records', movement.max_walk_speed == 660, movement.max_walk_speed)
        region.input_down('Tab', True)
        yield .12
        region.input_down('Tab', False)
        region.check('Records suspend stride', region.prop('RecordsOpen') and movement.max_walk_speed == 600)
        neutral('Records immediately restore eye')
    finally:
        region.input_down('W', False)
    region.input_down('LeftShift', True)
    try:
        yield .1
        region.key('Tab')
        yield .3
        region.input_down('W', True)
        yield .6
        region.check('Shift held across records does not rearm sprint', movement.max_walk_speed == 460
                     and pawn.get_velocity().x > 350, pawn.get_velocity().x)
    finally:
        region.input_down('LeftShift', False)
        region.input_down('W', False)
    yield .4
    yield from region.reach_training_camera()
    region.check('C1 suspends motion', region.prop('RemoteActive') and movement.max_walk_speed == 600)
    neutral('C1 retains neutral body')
    yield from tap_shift()
    neutral('Shift during camera control has no body kick')
    region.key('Q')
    yield .3
    region.check('Q resumes cruise', region.pc.get_view_target() == pawn and movement.max_walk_speed == 460)
    region.call('RequestRegionDeath', region.prop('AttemptId'))
    yield from region.wait_for_control()
    yield .5
    neutral('Card return clears motion')
    region.check('Next attempt starts at cruise', movement.max_walk_speed == 460 and region.prop('CardCollected'))
    region.pc.set_control_rotation(u.Rotator())
    yield from tap_shift()
    region.input_down('W', True)
    try:
        yield 1
        region.check('Running before GM camera entry', eye.field_of_view > base_fov + 2)
        region.key('F1')
        region.key('Seven')
        yield .2
    finally:
        region.input_down('W', False)
    region.check('GM C2 suspends stride', region.prop('PuzzleRemote') and movement.max_walk_speed == 600)
    neutral('C2 clears running FOV')
    previous_attempt = region.prop('AttemptId')
    region.call('RequestRegionDeath', previous_attempt)
    yield from region.wait_for_control()
    yield .3
    region.check('Remote death restores control', region.prop('AttemptId') == previous_attempt + 1
                 and not region.prop('RemoteActive') and region.pc.get_view_target() == pawn
                 and not region.pc.is_move_input_ignored() and movement.max_walk_speed == 460)
    neutral('No residual motion after remote death')
    region.pc.set_control_rotation(u.Rotator())
    region.input_down('W', True)
    try:
        yield .65
        region.check('New attempt has no sprint latch', abs(pawn.get_velocity().x - 460) < 5,
                     pawn.get_velocity().x)
    finally:
        region.input_down('W', False)


if __name__ == '__main__':
    region.run = run
    region.start()
