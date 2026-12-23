"""Controlled PIE mouse/keyboard checks for the Motion Lab look panel."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import solo_drill
from validate_motion_lab import (stage, check, prop, down, play_time, tap, position, face,
                                 shot, link_camera, mouse, delta)
from validate_remote_look import swipe, aim as aim_feed

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabSettingsPIE'
stage.report['input']='UE keys, Mouse2D axes and controlled positions in Lvl_3C_Test'
settings=stage.OUT.parent/'MotionLab/look.cfg'


def run():
    original=settings.read_bytes() if settings.exists() else None
    try:
        yield from verify()
    finally:
        if original is not None:
            settings.write_bytes(original)
        elif settings.exists():
            settings.unlink()


def verify():
    def start():
        assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
        stage.L.editor_request_begin_play()
        yield 3
        stage.setup()
        yield from solo_drill()
        yield from play_time(.65)

    def read():
        return [int(line) for line in settings.read_text().splitlines()[:4]]

    def flick():
        return settings.read_text().splitlines()[4]

    def free():
        return not stage.pc.is_look_input_ignored() and not stage.pc.is_move_input_ignored()

    def compare(name,actual,xy):
        ratios=[a/b for a,b in zip(actual,reference)]
        check(name,all(abs(a-b)<.035 for a,b in zip(ratios,xy)),[actual,ratios])

    def body():
        stage.pc.set_control_rotation(u.Rotator())
        yield from play_time(.15)
        return (yield from swipe(stage.pc.get_control_rotation))

    settings.parent.mkdir(parents=True,exist_ok=True)
    settings.write_text("95\n90\n85\n80\n")
    yield from start()
    yield from tap('O')
    yield from tap('Enter')
    check('Legacy preferences keep all four scales, wheel only',read()==[95,90,85,80] and flick()=='0')
    yield from tap('O')
    check('Options holds look and movement',not free() and stage.pc.is_look_input_ignored()
          and stage.pc.is_move_input_ignored(),[stage.pc.is_look_input_ignored(),
          stage.pc.is_move_input_ignored(),prop('LabStance'),settings.exists()])
    yield from tap('Home')
    yield from shot('look')
    yield from tap('Enter')
    check('Defaults and unlock',free() and settings.exists() and read()==[100]*4 and flick()=='0')
    reference=yield from body()
    check('Mouse moves both axes',min(reference)>1,reference)
    yield from tap('O')
    before=stage.pc.get_control_rotation()
    # Move to the top slider, drag to its far right and test the clamped maximum.
    mouse(25,0)
    for _ in range(6): yield 0
    mouse(0,0)
    down('LeftMouseButton',True)
    yield from play_time(.15)
    mouse(32,0)
    for _ in range(8): yield 0
    mouse(0,0)
    down('LeftMouseButton',False)
    yield from play_time(.15)
    check('Menu consumes mouse and attack',max(map(abs,delta(before,stage.pc.get_control_rotation())))<.05
          and 'JAB' not in prop('LabStance'))
    yield from tap('Enter')
    check('Drag reaches maximum',read()==[250,100,100,100],read())
    yield from tap('O')
    yield from tap('Home')
    for row,key in enumerate(('Right','Left','Left','Right')):
        if row: yield from tap('Down',.06)
        for _ in range(4): yield from tap(key,.06)
    yield from tap('Down',.06)
    yield from tap('Right',.06)
    yield from shot('changed')
    yield from tap('O')
    check('Independent edits',[120,80,80,120]==read() and free() and flick()=='1',read())
    compare('Body turn and pitch', (yield from body()),(1.2,.8))
    yield from tap('O')
    yield from tap('Home')
    yield from tap('Tab')
    check('Cancel preserves prior values',free() and read()==[120,80,80,120] and flick()=='1')
    yield from tap('O')
    yield from tap('Enter')
    check('Reopen discards cancelled defaults',free() and read()==[120,80,80,120],read())
    # Fists no longer use the removed blade's aim multiplier.
    down('RightMouseButton',True)
    try:
        yield from play_time(.5)
        compare('Unarmed RMB keeps body sensitivity',(yield from body()),(1.2,.8))
    finally:
        down('RightMouseButton',False)
    yield from tap('BackSpace',.48)
    compare('Retry keeps preference',(yield from body()),(1.2,.8))
    yield from position(2070,0)
    yield from face(prop('LabReceiver'))
    yield from tap('E')
    yield from face(prop('TutorialCameraTarget'))
    yield from link_camera()
    cam=prop('TutorialCamera')
    cam.set_actor_rotation(u.Rotator(),True)
    compare('Remote independent of body and aim',(yield from swipe(cam.get_actor_rotation)),(1.08,1.08))
    yield from aim_feed(cam,prop('LabRelay').get_actor_location())
    yield from tap('E')
    yield from tap('Q',.9)
    check('Return restores control',free() and not prop('RemoteActive'))
    compare('Return restores body preference',(yield from body()),(1.2,.8))
    yield from position(3915,0)
    yield from face(prop('LabUnlock'))
    yield from tap('E',.62)
    check('HUSH unlocked after adjusted pan',prop('SecurityDisabled') and prop('LabTool')==3)
    down('RightMouseButton',True)
    try:
        yield from play_time(.5)
        compare('HUSH sight uses the aim multiplier',(yield from body()),(.96,.64))
    finally:
        down('RightMouseButton',False)
    yield from play_time(.35)
    yield from tap('O')
    check('In settings before death',not free() and read()==[120,80,80,120],read())
    stage.call('RequestRegionDeath',prop('AttemptId'))
    yield from play_time(.4)
    check('Death releases menu lock',free() and read()==[120,80,80,120],read())
    compare('Death keeps preference',(yield from body()),(1.2,.8))
    stage.L.editor_request_end_play()
    yield 2
    yield from start()
    compare('New PIE loads settings',(yield from body()),(1.2,.8))
    yield from tap('O')
    down('MouseScrollUp',True)
    yield 0
    down('MouseScrollUp',False)
    yield from play_time(.12)
    yield from tap('Enter')
    check('Wheel increases one step',read()==[125,80,80,120],read())
    yield from tap('O')
    check('New PIE preserves optional flick switching',flick()=='1')
    yield from tap('Up',.05)
    yield from tap('Left',.05)
    yield from tap('Enter')
    check('Disable flick without changing scales',flick()=='0' and read()==[125,80,80,120])
    yield from tap('O')
    stage.d.destroy_actor()
    yield from play_time(.35)
    check('Director removal releases input',free())
    compare('Director removal restores original scale',(yield from body()),(1,1))


if __name__=='__main__':
    stage.run=run
    stage.start()
