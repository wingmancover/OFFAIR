"""Record the isolated sparring drill using -AudioMixer -DeterministicAudio at 60 Hz."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage, prop, check, down, tap, play_time, solo_drill

stage.OUT = Path(__file__).resolve().parents[2] / 'Saved/LabBoxMix'
stage.report['input'] = 'PIE key edges, controlled positions in a single-guard drill.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from solo_drill()
    stage.d.set_editor_property('LabAttackDrill', 2)
    yield from tap('BackSpace')
    post = sentry().get_actor_location()

    def reset(settle=.03):
        yield from tap('BackSpace', .24)
        stage.pos(post.x + 112, post.y)
        stage.pc.set_control_rotation(u.Rotator(yaw=180, pitch=-10))
        yield from stage.until(lambda: prop('LabAlert') == 'Chase', 2)
        yield from play_time(settle)

    # A completed one-shot can remain in the UObject list until GC.
    # Count each component once across idle frames and Backspace resets.
    seen = set()
    mechanical = []

    def collect(frames, presses, releases):
        # Exclude components already present before this input (including
        # the charge-ready sound and another actor's windup before reset).
        seen.update(c.get_path_name() for c in u.ObjectIterator(u.AudioComponent) if c.get_world()==stage.w)
        events = []
        try:
            for i in range(frames):
                if i in presses:
                    down('LeftMouseButton', True)
                if i in releases:
                    down('LeftMouseButton', False)
                yield 0
                for comp in u.ObjectIterator(u.AudioComponent):
                    if comp.get_world() != stage.w or comp.get_path_name() in seen:
                        continue
                    wave = comp.get_editor_property('sound')
                    if not wave:
                        continue
                    cue = wave.get_name()
                    if cue == 'S_LabGuardServo' or cue.startswith('S_LabReact'):
                        seen.add(comp.get_path_name())
                        mechanical.append([i, cue, prop('LabStance')])
                    if cue == 'S_LabSlapHeavy' or cue.startswith(('S_LabBox', 'S_LabPak', 'S_LabFoley')):
                        seen.add(comp.get_path_name())
                        events.append([i, cue, prop('LabStance')])
        finally:
            down('LeftMouseButton', False)
        return events

    def sounds(events):
        return [cue.removeprefix('S_LabBox') for _, cue, _ in events]

    yield from tap('BackSpace', .24)
    stage.pos(post.x + 670, post.y)
    stage.pc.set_control_rotation(u.Rotator(yaw=0))
    miss = yield from collect(30, (2,), (7,))
    check('Miss only plays a sleeve', sounds(miss) == ['SleeveA'], miss)
    yield from reset()
    mixer = u.AudioMixerLibrary
    mixer.start_recording_output(stage.w, 6.)
    # Stop after the fourth punch and recoil, before the next enemy windup.
    combo = yield from collect(120, (4, 27, 50, 73), (9, 32, 55, 78))
    mixer.stop_recording_output(stage.w, u.AudioRecordingExportType.WAV_FILE, 'Ring', str(stage.OUT))
    yield from play_time(.55)
    u.log('FOLEY ' + str(combo))
    seq = sounds(combo)
    sleeves = [c for c in seq if c.startswith('Sleeve')]
    hits = [c[:-1] for c in seq if not c.startswith('Sleeve')]
    check('Sleeves rotate independently and restart on reset',
          sleeves == ['SleeveA', 'SleeveB', 'SleeveC', 'SleeveA'], combo)
    check('Head contacts, planted chest shot, catch step',
          len(hits) == 5 and hits[0] == 'Jab' and hits[1] == 'Hook'
          and hits[2] in ('Hook', 'Jab') and hits[3:] == ['Body', 'Skid'], combo)
    check('Combo damage unchanged', prop('LabSentryHealth') == 20, prop('LabSentryHealth'))
    # Face the target before winding up. A charged palm limits fast turns.
    yield from tap('BackSpace', .24)
    stage.pc.set_control_rotation(u.Rotator(yaw=180, pitch=-10))
    down('LeftMouseButton', True)
    try:
        yield from play_time(.76)
        stage.pos(post.x + 112, post.y)
        stage.pc.set_control_rotation(u.Rotator(yaw=180, pitch=-10))
        yield from stage.until(lambda: prop('LabAlert') == 'Chase', 2)
        yield from play_time(.09)
        check('Slap fully charged before recording',prop('LabStance')=='CHARGED')
        mixer.start_recording_output(stage.w, 2.)
        charged = yield from collect(34, (), (1,))
    finally:
        down('LeftMouseButton', False)
    mixer.stop_recording_output(stage.w, u.AudioRecordingExportType.WAV_FILE, 'Slap', str(stage.OUT))
    yield from play_time(.30)
    # Keep the wind of the interrupted guard and the foot skid distinct
    # from the three copies of the same recording (dry, 92 ms, 163 ms).
    hits = [c for c in sounds(charged) if not c.startswith(('Sleeve','Skid'))]
    frames = [i for i,c,_ in charged if c=='S_LabSlapHeavy']
    check('One loaded slap and no extra punch layer',
          hits == ['S_LabSlapHeavy']*3 and 5<=frames[1]-frames[0]<=7 and 9<=frames[2]-frames[0]<=11
          and prop('LabSentryHealth') == 68 and prop('Health')==100, charged)
    check('No motor or metallic layers on contact, stagger or wind-up', not mechanical, mechanical)


if __name__ == '__main__':
    stage.run = run
    stage.start()
