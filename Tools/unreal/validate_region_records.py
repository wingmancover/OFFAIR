"""Offscreen PIE. Inject E, Tab and W into Unreal's input system, never the desktop."""
import sys
from pathlib import Path
import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
import validate_region_puzzle as q

q.OUT = Path(__file__).resolve().parents[2] / 'Saved/RegionRecords'
q.report = {'status': 'running', 'checks': [], 'captures': []}


def input_key(name, down):
    command = 'Input.' + ('+key ' if down else '-key ') + name
    u.SystemLibrary.execute_console_command(q.w, command, q.pc)


def press(name):
    input_key(name, True)
    yield .10
    input_key(name, False)
    yield .15


def wait_for(predicate, timeout=12):
    deadline = u.GameplayStatics.get_time_seconds(q.w) + timeout
    while not predicate():
        assert u.GameplayStatics.get_time_seconds(q.w) < deadline, 'Timed out waiting for region state'
        yield 0


def rewind_duration(first):
    yield from wait_for(lambda: q.prop('Transition') == 2)
    start = u.GameplayStatics.get_time_seconds(q.w)
    previous = start
    frame = 0
    while q.prop('Transition') == 2:
        yield 0
        now = u.GameplayStatics.get_time_seconds(q.w)
        frame = max(frame, now - previous)
        previous = now
        assert now - start < 5, 'Rewind did not finish'
    elapsed = u.GameplayStatics.get_time_seconds(q.w) - start
    expected = 2.0 if first else 1.2
    q.check(f'Rewind screen lasts {expected}s within one sampled frame',
            abs(elapsed - expected) <= frame + .04, round(elapsed, 3))


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play()
    yield 4
    q.setup()
    note = q.actors['OA_RedNote']
    cue = q.prop('LoopSound')
    q.check('Director uses new two-second radio cue', cue.get_name() == 'S_RegionRewind' and abs(cue.duration-2.) < .01)
    q.check('New session has no record', q.prop('Initialized') and not q.prop('RedNoteRead'))
    yield from press('Tab')
    q.check('Unread note cannot be learned from Records', not q.prop('RecordsOpen'))
    q.pos(600, 1800)
    q.look(note)
    yield .3
    input_key('E', True)
    yield 4.5
    q.check('Holding pickup E beyond overload time leaves first reading open',
            q.prop('RecordsOpen') and not q.prop('RedNoteRead') and q.prop('DeathCount') == 0,
            {k:q.prop(k) for k in ('RecordsOpen','RedNoteRead','NoteCollected','PromptText','DeathCount')})
    input_key('E', False)
    yield .15
    q.check('Reading locks move and look', q.pc.is_move_input_ignored() and q.pc.is_look_input_ignored())
    origin = q.p.get_actor_location()
    yield from press('W')
    yield from press('Tab')
    q.check('Movement and Tab cannot skip first read', q.prop('RecordsOpen') and (q.p.get_actor_location()-origin).length()<2)
    yield from q.shot('first-read')
    yield from press('E')
    q.check('Fresh E confirms and starts overload', q.prop('RedNoteRead') and q.prop('Transition') == 1 and not q.prop('RecordsOpen'))
    yield from rewind_duration(True)
    origin = q.p.get_actor_location()
    q.check('First return locks body in first person', q.prop('FirstReturnActive') and q.pc.is_move_input_ignored()
            and q.pc.is_look_input_ignored() and q.pc.get_view_target()==q.p)
    def on_screen(actor):
        bounds = actor.get_actor_bounds(False)[0]
        screen = q.pc.project_world_location_to_screen(bounds, True)
        w,h = q.pc.get_viewport_size()
        return screen and 0 < screen.x < w and 0 < screen.y < h
    q.check('First return opens on the reset letter', bool(on_screen(note)) and q.pc.get_control_rotation().pitch % 360 > 300)
    q.check('Host speaks before inner voice', q.prop('SubtitleSpeaker') == 1)
    yield from press('Tab')
    yield from press('W')
    q.check('Input cannot bypass the guided view', not q.prop('RecordsOpen') and (q.p.get_actor_location()-origin).length()<2)
    yield from wait_for(lambda: 'remember that note' in q.prop('SubtitleText'))
    yield from q.shot('return-note')
    yield from wait_for(lambda: not q.prop('FirstReturnActive'))
    q.check('Gun thought and both choices visible on handoff', 'guns' in q.prop('SubtitleText') and
            all(on_screen(q.actors[n]) for n in ('OA_G1_Weapon','OA_G2_Weapon')) and not q.pc.is_look_input_ignored())
    yield from q.shot('return-guns-controls')
    q.check('First death restores note and body, retaining record', q.prop('DeathCount') == 1 and q.prop('MemoryExperienced')
            and not q.prop('NoteCollected') and not note.get_editor_property('hidden') and not q.pc.is_move_input_ignored())
    yield from press('Tab')
    q.check('Tab opens saved record without recollecting', q.prop('RecordsOpen') and not q.prop('NoteCollected'))
    yield from q.shot('records')
    yield from press('Tab')
    q.check('Tab closes and restores controls', not q.prop('RecordsOpen') and not q.pc.is_move_input_ignored())
    origin = q.p.get_actor_location()
    input_key('W', True)
    yield from wait_for(lambda: (q.p.get_actor_location()-origin).length()>2, timeout=2)
    input_key('W', False)
    q.check('Character moves again after closing Records', (q.p.get_actor_location()-origin).length()>2)
    yield from q.teaching()
    q.check('Gun, combat, card and camera work while skipping note', not q.prop('NoteCollected') and q.prop('HasAccessCard'))
    yield from q.interact(q.actors['OA_PuzzleSubmitButton'], (6150,3370))
    yield from rewind_duration(False)
    q.check('First carried retry shows the pass instead of the note intro',
            not q.prop('FirstReturnActive') and q.prop('GuideShot')==1 and q.pc.is_move_input_ignored())
    yield from q.wait_for_control()
    q.check('Inspection returns control',q.prop('PassRevealed') and not q.pc.is_move_input_ignored())
    q.check('Puzzle death keeps record and resets world', q.prop('DeathCount') == 2 and q.prop('RedNoteRead')
            and not q.prop('HasGun') and q.prop('HasAccessCard') and not q.prop('CameraLearned')
            and q.prop('PuzzleMask') == 0 and not note.get_editor_property('hidden'))
    yield from q.interact(note, (600,1800))
    q.check('Ground reread opens existing record', q.prop('RecordsOpen') and q.prop('NoteCollected'))
    yield from press('E')
    yield 4
    q.check('Ground reread never repeats first death', q.prop('DeathCount') == 2 and not q.prop('RecordsOpen'))
    yield from q.interact(q.actors['OA_G2_Weapon'], (1270,1200))
    yield from press('Tab')
    q.check('Records available with weapon equipped', q.prop('RecordsOpen') and q.prop('HasGun'))
    ammo = q.prop('Ammo')
    yield from press('LeftMouseButton')
    q.check('Reading blocks weapon fire', q.prop('Ammo') == ammo and q.prop('RecordsOpen'))
    q.call('ApplyRegionDamage', 10000., q.prop('AttemptId'))
    yield from rewind_duration(False)
    q.check('Lethal combat damage closes record and releases controls', q.prop('DeathCount') == 3 and q.prop('RedNoteRead')
            and not q.prop('HasGun') and not q.prop('RecordsOpen') and not q.pc.is_move_input_ignored())
    yield from press('Tab')
    q.check('Records still accessible after combat death', q.prop('RecordsOpen'))
    yield from press('Tab')
    q.key('F1')
    q.key('One')
    yield from rewind_duration(False)
    q.check('GM retry has no first-return camera', not q.prop('FirstReturnActive') and not q.pc.is_look_input_ignored())
    q.key('F1')
    q.pos(600,1800)
    q.look(note)
    yield .3
    q.check('World interaction prompt available after retry', bool(q.prop('PromptText')))
    yield from q.shot('retry-controls-with-prompt')
    q.L.editor_request_end_play()
    yield 1
    q.L.editor_request_begin_play()
    yield 3
    q.setup()
    q.check('New play session forgets the record', not q.prop('RedNoteRead') and not q.prop('RecordsOpen'))


q.run = run
if __name__ == '__main__':
    q.start()
