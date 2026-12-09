"""Compare pawn and camera rotation using mouse-axis events in an offscreen PIE viewport."""
from pathlib import Path
import sys

import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
import validate_region_puzzle as q

q.OUT = Path(__file__).resolve().parents[2] / 'Saved/RemoteLook'
q.report['input'] = 'Enhanced Input Mouse2D, E and Q in PIE. No desktop input.'


def delta(before, after):
    return tuple((b - a + 180) % 360 - 180 for a, b in
                 [(before.yaw, after.yaw), (before.pitch, after.pitch)])


def mouse(x, y):
    u.SystemLibrary.execute_console_command(
        q.w, f'Input.+key Mouse2D X={x:.5f},Y={y:.5f}', q.pc)


def swipe(rotation):
    mouse(12, 6)
    try:
        for _ in range(3):
            yield 0
        start = rotation()
        for _ in range(8):
            yield 0
        return delta(start, rotation())
    finally:
        q.input_down('Mouse2D', False)


def aim(camera, target):
    desired = u.MathLibrary.find_look_at_rotation(camera.get_actor_location(), target)
    try:
        for _ in range(200):
            yaw, pitch = delta(camera.get_actor_rotation(), desired)
            if max(abs(yaw), abs(pitch)) < .35:
                break
            mouse(max(-40, min(40, yaw * 1.2)), max(-40, min(40, pitch * 1.2)))
            yield 0
        else:
            raise AssertionError(f'Mouse could not center target: {yaw}, {pitch}')
    finally:
        q.input_down('Mouse2D', False)
    yield .15
    stopped = camera.get_actor_rotation()
    yield .3
    q.check(camera.get_actor_label() + ' stops when mouse stops',
            max(map(abs, delta(stopped, camera.get_actor_rotation()))) < .02)


def compare(name, measured, reference, scale):
    ratios = [m / b for m, b in zip(measured, reference)]
    q.check(name, all(abs(r - scale) < .015 for r in ratios),
            dict(yaw_pitch_degrees=measured, fraction_of_body=ratios))


def return_to_body(label, entry, reference):
    q.input_down('Q', True)
    try:
        yield from q.until(lambda: not q.prop('RemoteActive'), 2)
    finally:
        q.input_down('Q', False)
    yield .2
    q.check(label + ' Q restores body view and heading',
            q.pc.get_view_target() == q.p and not q.pc.is_look_input_ignored()
            and max(map(abs, delta(entry, q.pc.get_control_rotation()))) < .05)
    compare(label + ' first swipe after Q', (yield from swipe(q.pc.get_control_rotation)),
            reference, 1.0)
    yield .25


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play()
    yield 4
    q.setup()
    reference = yield from swipe(q.pc.get_control_rotation)
    q.check('Pawn actual mouse yaw and pitch', min(reference) > 1, reference)
    yield from q.confirm_ground_note()
    yield from q.wait_for_control()
    yield from q.reach_training_camera()
    for label in ('C1', 'C2'):
        if label == 'C2':
            yield from q.interact(q.actors['OA_C2_Housing'], (7100, 4100))
            q.check('C2 begins outside alignment', not q.prop('PatternObserved'))
        camera = q.actors['OA_' + label + '_Camera']
        q.check(label + ' is the active feed', q.pc.get_view_target() == camera)
        entry = q.pc.get_control_rotation()
        compare(label + ' same mouse swipe', (yield from swipe(camera.get_actor_rotation)),
                reference, .90)
        yield .2
        if label == 'C1':
            gate = q.actors['OA_TutorialGate']
            yield from aim(camera, gate.get_actor_bounds(False)[0])
            q.check('Mouse aimed at D1', q.prop('DoorInSight'))
            q.input_down('E', True)
            try:
                yield from q.until(lambda: q.prop('CameraLearned'), 5)
            finally:
                q.input_down('E', False)
            yield from q.until(lambda: not gate.get_actor_enable_collision())
        else:
            yield from aim(camera, q.actors['OA_POI_T'].get_actor_location())
            yield from q.until(lambda: q.prop('PatternObserved'), 3)
            q.check('Mouse found L without submitting', q.prop('PatternAligned') and not q.prop('PuzzleSolved'))
        yield from return_to_body(label, entry, reference)


if __name__ == '__main__':
    q.run = run
    q.start()
