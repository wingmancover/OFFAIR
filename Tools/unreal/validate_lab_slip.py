"""Short melee rules in the isolated map. UE input edges, fixed starts, no GM."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import (stage, check, prop, down, play_time, tap, position, face,
                                 shot, link_camera, mouse_aim, wheel_select)

stage.OUT = Path(__file__).resolve().parents[2]/'Saved/LabSlipPIE'
stage.report['input'] = 'PIE key edges, staged positions and drill selection. No physical keyboard.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pc = stage.pc
    rate = lambda: u.GameplayStatics.get_global_time_dilation(stage.w)
    mode = lambda: prop('LabStance')
    hp = lambda: prop('LabSentryHealth')
    mesh = lambda: sentry().skeletal_mesh_component
    free = lambda: not pc.is_look_input_ignored() and not pc.is_move_input_ignored()
    state = lambda: [mode(), prop('LabTactic'), prop('PromptText'), hp(), prop('Health'), rate()]
    yield from tap('BackSpace', .18)
    post = sentry().get_actor_location()
    check('No battery hit box', not sentry().get_components_by_class(u.BoxComponent))
    yield from wheel_select('wheel-fists', 0, 30, 1)
    yield from wheel_select('wheel-blade', -30, 0, 2)
    yield from play_time(.12)
    lens = stage.p.get_component_by_class(u.CameraComponent)
    fov = lens.field_of_view
    down('RightMouseButton', True)
    try:
        yield from play_time(.35)
        check('No knife zoom', abs(lens.field_of_view-fov)<.5)
        yield from tap('LeftMouseButton', .10)
        check('RMB and LMB still cut', 'CUT' in mode() and prop('LabTool')==2, state())
        yield from play_time(.65)
        check('No thrown pickup or follow-through', prop('LabDiscReady') and
              prop('LabDisc').get_editor_property('hidden') and not prop('LabDisc').get_actor_enable_collision())
    finally:
        down('RightMouseButton', False)

    def reset(drill, fists=True, gap=112):
        stage.d.set_editor_property('LabAttackDrill', drill)
        yield from tap('BackSpace', .20)
        if fists:
            yield from tap('One', .38)
        stage.pos(post.x+gap, post.y)
        pc.set_control_rotation(u.Rotator(yaw=180, pitch=-10))
        yield from stage.until(lambda: prop('LabAlert')=='Chase', 2)

    yield from tap('BackSpace', .17)
    stage.pos(post.x-150, post.y)
    pc.set_control_rotation(u.Rotator(yaw=180))
    yield from tap('LeftMouseButton', .04)
    check('Nearby whiff prompts investigation', prop('LabAlert')=='Investigate' and hp()==100, state())

    yield from reset(2)
    check('Hands independent of blade', prop('LabTool')==1 and prop('LabDiscReady'))
    down('LeftAlt', True)
    try:
        yield from play_time(.16)
        check('Alt slip', mode()=='SLIP', state())
        yield from play_time(.40)
        check('Held Alt does not guard', prop('Health')==82 and rate()==1, state())
    finally:
        down('LeftAlt', False)

    def slip():
        down('LeftAlt', True)
        try:
            yield from stage.until(lambda: rate()<.8, .28)
        finally:
            down('LeftAlt', False)

    for drill, wait, fists in [(2,.325,True), (14,.44,False), (6,.77,True)]:
        yield from reset(drill, fists)
        yield from play_time(wait)
        yield from slip()
        check('Timed slip '+str(drill), prop('Health')==100 and rate()<.8, state())
        yield from tap('LeftMouseButton', .07)
        check('One counter input '+str(drill), mode()==('THROW' if drill==6 else 'COUNTER') and rate()==1, state())
        yield from play_time(1)
        check('Hit and return '+str(drill), hp()==64 and free() and prop('Health')==100, state())

    yield from reset(2)
    yield from play_time(.325)
    yield from slip()
    check('Counter window', rate()<1, state())
    yield from tap('BackSpace', .28)
    check('Reset restores time and control', hp()==100 and free() and rate()==1, state())

    for gap, kind in [(112, 'KNEE'), (94, 'ELBOW')]:
        yield from reset(0, gap=gap)
        yield from tap('MiddleMouseButton', .03)
        check('Optional hard lock '+kind, pc.is_look_input_ignored() and not pc.is_move_input_ignored())
        for i in range(5):
            yield from tap('LeftMouseButton', .24)
            if 'Break guard' in prop('PromptText'):
                break
        check('Adaptive guard '+kind, 'Break guard' in prop('PromptText'), state())
        before = hp()
        yield from tap('E', .24)
        check('Grapple starts '+kind, mode()==kind, state())
        yield from play_time(.13)
        yield from shot('guard-break-'+kind)
        yield from play_time(.36)
        check('Break exposes guard '+kind, hp()==before-12 and 'Break guard' not in prop('PromptText'), state())
        yield from tap('LeftMouseButton', .16)
        check('Follow-up lands '+kind, hp()==before-26, state())

    yield from reset(0)
    yield from tap('MiddleMouseButton', .03)
    presses = []
    for i in range(9):
        before = hp()
        yield from tap('LeftMouseButton', .01)
        presses.append(state())
        if prop('LabTactic')=='Slip':
            break
        yield from play_time(.235)
        presses.append(state())
    check('Guard steps past repeated swings', prop('LabTactic')=='Slip', presses)
    yield from play_time(.24)
    yield from tap('LeftMouseButton', .25)
    check('Whiff leaves time for a reply', hp()==before and prop('Health')<100, state())

    yield from reset(2)
    for i in range(6):
        yield from tap('LeftMouseButton', .24)
    check('Weak at 16 without counter', hp()==16 and 'Finish' in prop('PromptText'), state())
    yield from tap('E', .34)
    check('Front finisher begins', not free() and hp()==16, state())
    yield from shot('front-finish')
    yield from play_time(.82)
    check('Front finisher releases input', hp()==0 and free(), state())

    yield from tap('BackSpace', .21)
    stage.pos(post.x-110, post.y)
    pc.set_control_rotation(u.Rotator())
    yield from tap('LeftControl', .25)
    stage.look(post+u.Vector(0,0,128))
    yield from play_time(.13)
    check('Rear sneak prompt', 'Silent takedown' in prop('PromptText'), state())
    yield from tap('F', .39)
    yield from shot('quiet-finish')
    yield from play_time(.75)
    check('Rear finisher from full', hp()==0 and free(), state())
    stage.pos(218,0)
    yield from stage.until(lambda: hp()==100, 6)
    check('Single intact respawn', not mesh().is_simulating_physics('pelvis') and free())
    stage.d.set_editor_property('LabAttackDrill', 0)
    yield from tap('BackSpace', .3)

    yield from position(2070,0)
    yield from face(prop('LabReceiver'))
    yield from tap('E')
    yield from face(prop('TutorialCameraTarget'))
    yield from link_camera()
    yield from mouse_aim(prop('TutorialCamera'),prop('LabRelay').get_actor_location())
    yield from tap('E')
    yield from tap('Q',1)
    yield from position(3915,0)
    yield from face(prop('LabUnlock'))
    yield from tap('E',.45)
    yield from position(4010,-332)
    yield from face(prop('LabCells')[0])
    yield from tap('E')
    yield from stage.until(lambda:prop('Ammo')==3,2)
    check('HUSH and ammo via relay',prop('LabTool')==3)
    down('RightMouseButton', True)
    try:
        yield from play_time(.32)
        for bone, remaining in [('spine_04',66),('head',0)]:
            here = sentry().get_actor_location()-sentry().get_actor_right_vector()*350
            stage.pos(here.x,here.y)
            for _ in range(7):
                stage.look(mesh().get_socket_location(bone)+u.Vector(0,0,5))
                yield 0
            yield from tap('LeftMouseButton',.19)
            check('Rear shot '+bone, hp()==remaining, state())
        check('Two rounds spent',prop('Ammo')==1)
        stage.pos(218, 0)
        yield from stage.until(lambda: hp()==100, 6)
        stage.pos(post.x-340, post.y)
        for _ in range(7):
            stage.look(mesh().get_socket_location('head')+u.Vector(0,0,5))
            yield 0
        check('Full health before shot', hp()==100 and prop('Ammo')==1, state())
        yield from tap('LeftMouseButton', .19)
        check('One headshot from full', hp()==0 and prop('Ammo')==0, state())
    finally:
        down('RightMouseButton',False)

    yield from play_time(.8)
    hip = mesh().get_socket_location('pelvis')
    yield from position(hip.x-115,hip.y)
    yield from face(hip)
    check('Body offers carry after headshot', 'Carry sentry' in prop('PromptText'), state())
    down('E',True)
    try:
        yield from play_time(1.58)
        check('Long E carries without retrieving a blade', mode()=='CARRY' and hp()==0, state())
    finally:
        down('E',False)
    yield from play_time(.12)
    yield from tap('E',1)
    check('Set down restores HUSH', mesh().is_simulating_physics('pelvis') and prop('LabTool')==3
          and mode()!='CARRY' and free(), state())


if __name__=='__main__':
    stage.run=run
    stage.start()
