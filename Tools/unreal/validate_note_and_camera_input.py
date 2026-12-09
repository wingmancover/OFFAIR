"""PIE input regression. Run with audio enabled to sample the live camera cues."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
import validate_region_puzzle as q

q.OUT = Path(__file__).resolve().parents[2] / 'Saved/NoteCameraInput'
q.report['input'] = 'E, Tab and Q via Enhanced Input. No desktop input.'


def tap(name):
    q.input_down(name, True)
    yield .06
    q.input_down(name, False)
    yield .06


def first_read(label, hold):
    q.L.editor_request_begin_play()
    yield 3
    q.setup()
    q.pos(600, 1800)
    yield .2
    q.look(q.actors['OA_RedNote'])
    yield .2
    q.input_down('E', True)
    yield from q.until(lambda: q.prop('RecordsOpen'), 2)
    # Even a second dispatch from the same pickup is refused while the key is down.
    q.key('E')
    if hold:
        yield 4.1
    q.check(label + ' pickup leaves reading open', q.prop('RecordsOpen') and not q.prop('RedNoteRead'))
    q.input_down('E', False)
    yield .08
    q.check(label + ' release does not confirm', q.prop('RecordsOpen') and q.prop('Transition') == 0)
    yield from tap('E')
    q.check(label + ' new press confirms', not q.prop('RecordsOpen') and q.prop('Transition') == 1)
    yield from q.wait_for_control()
    q.check(label + ' causes one reset', q.prop('DeathCount') == 1 and q.prop('RedNoteRead'))


def audio_sample():
    u.SystemLibrary.execute_console_command(q.w, 'au.DumpActiveSounds', q.pc)


def remote():
    return q.prop('PuzzleRemote') and q.pc.get_view_target() == q.actors['OA_C2_Camera']


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    yield from first_read('Tap', False)
    q.L.editor_request_end_play()
    yield 1
    yield from first_read('Hold', True)
    yield from q.teaching()
    q.pos(7100, 4100)
    yield .25
    q.look(q.actors['OA_C2_Housing'])
    yield .4
    u.log('NOTE_CAMERA_AUDIO entry')
    q.input_down('E', True)
    yield from q.until(lambda: q.prop('RemoteActive'), 2)
    q.check('First active frame identifies C2', remote() and not q.prop('DoorInSight'), q.prop('FeedConnection'))
    audio_sample()
    q.input_down('E', False)
    yield .05
    yield from tap('E')  # During handshaking.
    q.check('E during connection keeps C2 active', remote())
    yield .5
    yield from q.capture_frame('C2-feed')
    u.log('NOTE_CAMERA_AUDIO ignored-E')
    for _ in range(3):
        q.input_down('E', True)
        yield .05
        audio_sample()
        q.check('E does not restart a connected feed', remote() and q.prop('FeedConnection') == 1)
        q.input_down('E', False)
        yield .05
    cam = q.actors['OA_C2_Camera']
    q.aim_feed_at(cam, q.actors['OA_POI_T'].get_actor_location())
    yield .28
    q.check('Aligned but observation incomplete', q.prop('PatternAligned') and not q.prop('PatternObserved'))
    yield from tap('Tab')
    yield 1.1
    q.check('Covered pattern is not learned', q.prop('RecordsOpen') and remote()
            and not q.prop('PatternAligned') and not q.prop('PatternObserved'))
    yield from tap('Tab')
    yield .32
    q.check('Visible observation restarts from zero', not q.prop('RecordsOpen') and q.prop('PatternAligned')
            and not q.prop('PatternObserved'))
    yield from q.until(lambda: q.prop('PatternObserved'), 2)
    q.check('Visible L recognized without submitting', remote() and not q.prop('PuzzleSolved'))
    u.log('NOTE_CAMERA_AUDIO exit')
    q.input_down('Q', True)
    yield from q.until(lambda: not q.prop('RemoteActive'), 2)
    audio_sample()
    q.check('Q immediately clears C2 and restores pawn', not q.prop('PuzzleRemote')
            and q.pc.get_view_target() == q.p and not q.pc.is_look_input_ignored())
    q.input_down('Q', False)
    yield .5
    u.log('NOTE_CAMERA_AUDIO reentry')
    yield from tap('E')
    audio_sample()
    q.check('E reconnects from pawn', remote())


if __name__ == '__main__':
    q.run = run
    q.start()
