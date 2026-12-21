"""Adaptive blue straight, held contact, manual follow-up and escape. Fixed 60 Hz PIE."""
import math
import sys
from pathlib import Path
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage,check,prop,down,tap,play_time,shot,first_person_arms,throw_for_fists

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabClashPIE'
stage.report['input']='Single guard, controlled start marks and weights. UE mouse, E and Backspace events.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc=stage.p,stage.pc
    lens=pawn.get_component_by_class(u.CameraComponent)
    arms=first_person_arms(pawn)
    clock=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    speed=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    hp=lambda:prop('Health')
    health=lambda:prop('LabSentryHealth')
    state=lambda:prop('LabStance')
    prompt=lambda:prop('PromptText')
    here=lambda:sentry().get_actor_location()
    gap=lambda:pawn.get_actor_location().x-here().x
    mesh=lambda:sentry().get_component_by_class(u.SkeletalMeshComponent)
    point=lambda b:mesh().get_socket_location(b)
    info=lambda:[state(),prompt(),round(gap(),1),hp(),health(),speed()]
    click='LeftMouseButton'
    yield from tap('BackSpace',.2)
    base=here()
    stage.d.set_editor_property('LabAttackWeights',u.Vector(0,1,0))

    # Inspect both the owner-only and shadow meshes. The throwable is a
    # separate actor and must not be spawned, returned or consumed by a clash.
    def check_blade(label,owned=True,stowed=False):
        parts=[part for part in pawn.get_components_by_class(u.StaticMeshComponent)
               if part.static_mesh and part.static_mesh.get_name()=='SM_LabBayonet']
        shown=[part.is_visible() for part in parts]
        check(label,len(shown)==2 and all(v==(owned and not stowed) for v in shown)
              and prop('LabDiscReady')==owned and prop('LabTool')==2
              and prop('LabDisc').get_editor_property('hidden')==owned,[shown,prop('LabDiscReady'),info()])

    def start(fists=False):
        yield from tap('BackSpace',.22)
        if fists:
            yield from throw_for_fists()
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        stage.pos(base.x+112,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:'BLUE' in prompt(),4)
        check('Straight selected',prompt().startswith('Drive punch') and speed()==1 and health()==100,info())

    def contact():
        down(click,True)
        try:
            yield from stage.until(lambda:state()=='PERFECT',.35)
        finally:
            down(click,False)
        yield from play_time(.055)
        check('Only interrupt damage',health()==72 and hp()==100 and speed()==.25,info())

    # Measure alignment on the same viewing plane, accounting for weapon FOV.
    def alignment(bone,target):
        eye=lens.get_world_location()
        ray=arms.get_bone_location_by_name(bone,u.BoneSpaces.WORLD_SPACE)-eye
        view=pc.get_control_rotation().get_forward_vector()
        scale=math.tan(math.radians(lens.field_of_view/2))/math.tan(math.radians(lens.get_editor_property('first_person_field_of_view')/2))
        ray=ray*scale+view*(ray.dot(view)*(1-scale))
        return round(((target-eye)-ray*((target-eye).dot(view)/ray.dot(view))).length(),2)

    yield from start()
    t=clock()
    yield from play_time(.49)
    low=point('hand_r')
    yield from shot('drive-load')
    yield from stage.until(lambda:hp()<100,.42)
    check('Unblocked strike has full lead',abs(clock()-t-.8)<.04 and hp()==80 and
          (point('hand_r')-low).length()>50,[clock()-t,info()])
    yield from start()
    yield from play_time(.68)
    down(click,True)
    try:
        yield from stage.until(lambda:speed()==.25,.30)
        before=gap()
        yield from stage.until(lambda:speed()==1,.40)
        yield from play_time(.34)
        check_blade('Timeout restores both blades')
        check('Late read, holding never confirms, both separate',gap()>before+14 and hp()==100
              and health()==72 and not pc.is_move_input_ignored(),[before,info()])
    finally:
        down(click,False)

    for fists in (False,True):
        label='fists' if fists else 'knife'
        yield from start(fists)
        yield from play_time(.42)
        yield from contact()
        target=point('middle_01_r')
        error=alignment('middle_01_r',target)
        offhand=alignment('middle_01_l',target)
        check('Right fist meets right fist '+label,error<5 and offhand>error+4,[error,offhand,info()])
        check_blade('Both blades hidden at contact '+label,not fists,True)
        joint=lambda bone:arms.get_bone_location_by_name(bone,u.BoneSpaces.WORLD_SPACE)
        fore=joint('hand_r')-joint('lowerarm_r')
        fist=joint('middle_01_r')-joint('hand_r')
        straight=fore.dot(fist)/(fore.length()*fist.length())
        check('Right wrist follows forearm '+label,straight>.94,straight)
        yield from shot(label+'-contact')
        z=point('hand_r').z
        down(click,True)
        try:
            yield from stage.until(lambda:state()=='WRIST PULL',.14)
            check('Manual follow-up restores time',speed()==1 and health()==72,info())
            yield from play_time(.105)
            yield from shot(label+'-grab')
            yield from stage.until(lambda:health()==64,.22)
            check('Wrist pulled down and guard steps in',point('hand_r').z<z-22 and gap()<105,info())
            grip=alignment('middle_01_l',point('hand_r')+u.Vector(0,-1.4,3.1))
            check('Left hand takes wrist '+label,grip<5,[grip,info()])
            check_blade('Blade stays hidden during wrist pull '+label,not fists,True)
            yield from shot(label+'-pull')
            yield from stage.until(lambda:health()==56,.42)
            check('Knee reaction',state()=='KNEE' and hp()==100,info())
            yield from shot(label+'-knee')
            yield from play_time(.16)
            yield from shot(label+'-wind')
            yield from stage.until(lambda:health()==32,.33)
            check_blade('Blade stays hidden for elbow '+label,not fists,True)
            check('Right elbow '+label,state()=='ELBOW' and hp()==100,info())
            yield from shot(label+'-finish')
            yield from play_time(.13)
            first=gap()
            yield from shot(label+'-reel')
            yield from play_time(.48)
            check_blade('Original equipment after recovery '+label,not fists)
            yield from shot(label+'-restored')
            check('Two steps, no repeated damage or free finish',first>102 and gap()>first+9 and health()==32
                  and '[E]' not in prompt() and not pawn.get_movement_component().is_falling(),[first,info()])
        finally:
            down(click,False)

        if not fists:
            # Force another blue in PIE only. The previous exchange left 32 HP.
            yield from stage.until(lambda:'BLUE' in prompt(),5)
            yield from tap(click,.02)
            yield from stage.until(lambda:state()=='PERFECT',.22)
            check('Second clash leaves four HP',health()==4 and speed()==.25,info())
            yield from tap(click,.24)
            yield from tap('E',.23)
            check('Early E cannot skip knee or finisher',health()==1 and state()=='KNEE'
                  and '[E]' not in prompt() and speed()==1,info())
            yield from stage.until(lambda:state()=='ELBOW',.52)
            yield from stage.until(lambda:'[E]  Execute' in prompt(),.95)
            check('Low counter leaves a standing target',health()==1 and state()!='RIPOSTE'
                  and point('head').z-here().z>95 and not pc.is_move_input_ignored(),info())
            yield from tap('E',.24)
            check('Fresh E after recovery begins execution',state()=='RIPOSTE',info())

    yield from start()
    yield from contact()
    yield from tap(click,.06)
    yield from stage.until(lambda:health()==64,.24)
    pc.set_control_rotation(u.Rotator(yaw=20))
    yield from play_time(.91)
    check_blade('Disengaging restores blade')
    check('Disengage cancels remaining hits',health()==64 and speed()==1 and not pc.is_look_input_ignored(),info())
    # Losing the line or leaving melee range on the way in must not
    # reserve a free interrupt. No fake contact or forced camera tracking.
    yield from start()
    down(click,True)
    try:
        yield from stage.until(lambda:state()=='INTERCEPT',.13)
        check_blade('Intercept immediately stows blade',stowed=True)
        stage.pos(here().x+232,here().y)
        yield from play_time(.87)
        check_blade('Whiff restores blade')
        check('Whiff has no clash or damage',speed()==1 and health()==100 and hp()==100,info())
    finally:
        down(click,False)

    yield from start()
    yield from contact()
    yield from tap('BackSpace',.44)
    check('Reset clears clash and dilation',health()==100 and hp()==100 and speed()==1 and
          not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),info())

    yield from start()
    yield from contact()
    yield from tap(click,.08)
    yield from stage.until(lambda:health()==56,.51)
    yield from tap('BackSpace',.80)
    check_blade('Reset restores blade')
    check('Reset during knee cancels finisher',health()==100 and hp()==100 and speed()==1 and
          not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),info())


if __name__=='__main__':
    stage.run=run
    stage.start()
