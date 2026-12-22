"""Rendered Motion Lab punch targets, local hit stop, fault and unassisted knockout."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage, check, prop, down, tap, play_time, first_person_arms, shot

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabReactionsPIE'
stage.report['input']='Staged starts, UE key edges, no GM. Bone positions in camera space.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pc=stage.pc
    arms=first_person_arms(stage.p)
    lens=stage.p.get_component_by_class(u.CameraComponent)
    hp=lambda: prop('LabSentryHealth')
    mesh=lambda: sentry().skeletal_mesh_component
    clock=lambda: u.GameplayStatics.get_time_seconds(stage.w)
    rate=lambda: u.GameplayStatics.get_global_time_dilation(stage.w)
    pose=lambda: mesh().get_position()
    state=lambda: [hp(),prop('LabStance'),prop('LabTactic'),prop('PromptText'),prop('Health')]
    stage.d.set_editor_property('LabAttackDrill',2)
    yield from tap('BackSpace')
    post=sentry().get_actor_location()

    def reset():
        yield from tap('BackSpace',.24)
        stage.pos(post.x+112,post.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:prop('LabAlert')=='Chase',2)

    def wrist(side):
        point=arms.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)-lens.get_world_location()
        return [round(point.dot(axis),2) for axis in (lens.get_forward_vector(),lens.get_right_vector(),lens.get_up_vector())]

    def punch(number,expected,save=False):
        prior=hp()
        start=clock()
        yield from tap('LeftMouseButton',0)
        while hp()==prior and clock()-start<.26:
            yield 0
        check('Beat '+str(number),hp()==expected and prop('Health')==100,state())
        hit=clock()
        side='r' if number%2 else 'l'
        first=wrist(side)
        cursor=pose()
        while abs(pose()-cursor)<.001 and clock()-hit<.15:
            yield 0
        elapsed=clock()-hit
        check('Local contact hold '+str(number),.023<elapsed<.099 and rate()==1 and
              not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),[elapsed,cursor,first,state()])
        if save:
            yield from shot('beat-'+str(number))
        while clock()-start<.38:
            yield 0
        return first

    yield from reset()
    hands=[]
    for n,health in enumerate([82,60,42,20],1):
        hands.append((yield from punch(n,health,True)))
    check('Left body shot below right straight',hands[1][2]<hands[0][2]-3,hands)
    yield from play_time(.95)
    head=mesh().get_socket_location('head').z-post.z
    check('Damaged guard sinks and stops fighting',head<139 and hp()==20 and 'Finish' in prop('PromptText')
          and prop('Health')==100,[head,state()])
    yield from tap('MiddleMouseButton',.12)
    check('Lock follows low guard',pc.is_look_input_ignored() and lens.get_forward_vector().z<-.35,
          [state(),lens.get_forward_vector().z])
    yield from shot('fault')
    yield from tap('LeftMouseButton',.19)
    heights=[]
    for _ in range(9):
        heights.append(round(mesh().get_socket_location('head').z-post.z,1))
        yield 0
    check('Follow-up recoils without standing up',max(heights)<139 and max(heights)-min(heights)>3,heights)
    check('No hidden execution at threshold',hp()==2,state())
    yield from tap('LeftMouseButton',.42)
    check('Punch defeats weak guard without E',hp()==0 and mesh().is_simulating_physics('pelvis')
          and not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),state())

    yield from reset()
    down('LeftMouseButton',True)
    try:
        yield from play_time(.50)
        check('Held mouse never autofires',hp()==82,state())
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.29)
    yield from tap('LeftMouseButton',.20)
    check('Pause restarts on the straight',hp()==64,state())
    yield from reset()
    yield from tap('LeftMouseButton',.045)
    yield from tap('LeftMouseButton',.46)
    check('One buffered click produces one follow-up',hp()==60 and prop('Health')==100,state())
    yield from reset()
    yield from tap('LeftMouseButton',.05)
    yield from tap('BackSpace',.36)
    check('Retry clears the contact pose',hp()==100 and prop('LabStance')=='STAND' and rate()==1,state())


if __name__=='__main__':
    stage.run=run
    stage.start()
