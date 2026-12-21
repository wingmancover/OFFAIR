"""Exercise the automatic hammer with UE input events in a disposable PIE world."""
from pathlib import Path
import sys
import math
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_lab_vitality import wear_down
from validate_motion_lab import stage,check,prop,down,tap,play_time,shot,first_person_arms,throw_for_fists

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabHammerPIE'
stage.report['input']='Automatic sentry. Controlled start, red weights, mouse/Alt/E/Backspace events.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc=stage.p,stage.pc
    arms=first_person_arms(pawn)
    clock=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    hp=lambda:prop('LabSentryHealth')
    state=lambda:prop('LabStance')
    hint=lambda:prop('PromptText')
    here=lambda:sentry().get_actor_location()
    point=lambda name:sentry().skeletal_mesh_component.get_socket_location(name)-here()
    gap=lambda:(point('hand_l')-point('hand_r')).length()
    arm=lambda name:arms.get_bone_location_by_name(name,u.BoneSpaces.WORLD_SPACE)
    free=lambda:not pc.is_look_input_ignored() and not pc.is_move_input_ignored()
    info=lambda:[state(),hint(),hp(),prop('Health'),rate(),round(point('head').z,2),free()]
    blade,=[c for c in pawn.get_components_by_class(u.StaticMeshComponent)
            if c.static_mesh and c.static_mesh.get_name()=='SM_LabBayonet' and c.get_editor_property('only_owner_see')]
    click='LeftMouseButton'
    stage.d.set_editor_property('LabAttackWeights',u.Vector(0,0,1))
    yield from tap('BackSpace',.24)
    base=here()

    def setup(empty=False):
        yield from tap('BackSpace',.22)
        if empty: yield from throw_for_fists()
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        stage.pos(base.x+112,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:'RED' in hint(),3)
        check('Red starts at normal speed',hp()==100 and rate()==1 and prop('LabAttackDrill')==0,info())

    def brace():
        yield from stage.until(lambda:'Parry now' in hint(),2.5)
        yield from tap('LeftAlt',.18)
        yield from stage.until(lambda:state()=='PERFECT',.3)
        yield from play_time(.05)
        lateral=pc.get_control_rotation().get_right_vector()
        span=(arm('hand_l')-arm('hand_r')).dot(lateral)
        check('Forearms cross and blade stows',rate()==.25 and span>1 and not blade.is_visible()
              and prop('Health')==100,[round(span,2),info()])

    def attack():
        down(click,True)
        try:
            yield 0
            yield 0
        finally:
            down(click,False)
        check('Manual shoulder throw',state()=='THROW' and rate()==1 and not free(),info())

    yield from setup()
    yield from play_time(.24)
    check('Hands join',gap()<9 and point('hand_l').z>120 and
          (point('middle_01_l')-point('middle_01_r')).dot(point('middle_03_l')-point('middle_03_r'))<0,gap())
    yield from shot('join')
    yield from play_time(.31)
    check('Both wrists above head',gap()<11 and min(point('hand_'+s).z for s in 'lr')>point('head').z+20,info())
    yield from shot('raised')
    yield from brace()
    yield from shot('cross')
    yield from attack()
    start=clock()
    for t,label in ((.13,'grab'),(.32,'pivot'),(.47,'lift'),(.62,'arc'),(.79,'drop'),(.92,'impact'),
                    (1.12,'pin'),(1.20,'left'),(1.28,'right'),(2.11,'load'),(2.23,'final')):
        yield from stage.until(lambda:clock()-start>=t-.026,1.20)
        yield from shot(label)
        if label=='lift':
            hips=point('pelvis')
            lateral=(hips-point('head')).dot(u.Rotator(yaw=180).get_right_vector())
            check('Guard rolls across the shoulder',105<hips.z<135 and lateral>42,
                  [round(hips.z,2),round(lateral,2)])
        if label=='impact':
            check('Supine, slam spends no punch damage',point('head').z<42 and hp()==100,info())
    yield from play_time(.46)
    check('40 total, hands and camera restored',hp()==60 and free() and blade.is_visible()
          and '[E]' not in hint() and abs((pc.get_control_rotation().pitch+190)%360-180)<1,info())
    yield from shot('recover')
    yield from play_time(.87)
    check('Guard gets up',point('head').z>125 and hp()==60 and prop('Health')==100,info())

    lens=pawn.get_component_by_class(u.CameraComponent)
    half=math.tan(math.radians(lens.get_editor_property('first_person_field_of_view')/2))
    for locked in (False,True):
        yield from setup(not locked)
        if locked:
            yield from tap('MiddleMouseButton',.02)
            check('Hard lock before throw',pc.is_look_input_ignored(),info())
        yield from brace()
        yield from attack()
        hits=[]
        projections=[]
        turn=0
        before=hp()
        t0=clock()
        while clock()-t0<2.65:
            view=pc.get_control_rotation()
            turn=max(turn,abs(view.yaw%360-180))
            if state() in ('CHAIN','FINISH') and clock()-t0<2.30:
                eye=lens.get_world_location()
                radius=arms.get_world_location()-eye
                assert arms.is_visible() and math.hypot(radius.x,radius.y)<2, str(radius)
                def project(side):
                    ray=arm('middle_01_'+side)-eye
                    depth=ray.dot(view.get_forward_vector())
                    assert depth>10,depth
                    return (ray.dot(view.get_right_vector())/(depth*half),
                            ray.dot(view.get_up_vector())/(depth*half))
                lx,ly=project('l')
                rx,ry=project('r')
                projections.append((max(abs(lx),abs(rx)),max(abs(ly),abs(ry)),rx-lx))
            if before!=hp():
                hits.append((round(clock()-t0,3),before-hp()))
                before=hp()
            yield 0
        check('Ten quick contacts and one heavy finish',[h[1] for h in hits]==[3]*10+[10]
              and hits[9][0]-hits[0][0]<.91 and hits[-1][0]-hits[9][0]>.16,hits)
        xs,ys,gaps=zip(*projections)
        check('Both fists stay visible, never cross',len(xs)>30 and max(xs)<.68 and max(ys)<.32
              and min(gaps)>.05,[locked,len(xs),max(xs),max(ys),min(gaps)])
        check('Camera stays on the throw',turn<30,turn)
        if locked:
            check('Lock and blade restored',pc.is_look_input_ignored() and not pc.is_move_input_ignored()
                  and blade.is_visible() and hp()==60,info())
            yield from tap('MiddleMouseButton',.1)
            check('One click releases lock',free(),info())
        else:
            check('Blade still thrown',free() and hp()==60 and not prop('LabDiscReady') and not blade.is_visible(),info())
    yield from setup()
    yield from brace()
    yield from play_time(.54)
    check('No click, no throw',hp()==100 and rate()==1 and free() and blade.is_visible(),info())
    # Reduce integrity with ordinary blade inputs, then fight the automatic
    # sentry. A weak counter must allow one manual ground execution.
    stage.d.set_editor_property('LabAttackDrill',1)
    stage.d.set_editor_property('LabAttackWeights',u.Vector(1,0,0))
    yield from tap('BackSpace',.24)
    sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
    stage.pos(base.x+112,base.y)
    pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
    yield from stage.until(lambda:' punch' in hint(),1.5)
    yield from wear_down()
    stage.d.set_editor_property('LabAttackDrill',0)
    stage.d.set_editor_property('LabAttackWeights',u.Vector(0,0,1))
    yield from stage.until(lambda:'RED' in hint(),4)
    yield from brace()
    yield from attack()
    yield from play_time(1.95)
    yield from tap('E',.09)
    check('No early finish',hp()==1 and state()=='CHAIN' and not free(),info())
    yield from play_time(.61)
    check('Manual ground finish available',hp()==1 and free() and 'Roll over' in hint(),info())
    yield from shot('weak')
    yield from tap('E',.35)
    check('E starts extraction',not free() and not blade.is_visible(),info())
    yield from play_time(5.65)
    check('Core removed, control restored',free() and hp()==0 and blade.is_visible(),info())

    for interruption in ('death','despawn'):
        yield from setup()
        yield from brace()
        yield from attack()
        yield from play_time(.63)
        if interruption=='death':
            stage.call('RequestRegionDeath',prop('AttemptId'))
        else:
            sentry().destroy_actor()
        yield from play_time(.48)
        check('Release both inputs after '+interruption,free() and rate()==1 and blade.is_visible()
              and state() not in ('THROW','PIN','CHAIN','FINISH'),
              [state(),free(),rate(),blade.is_visible()])

    for t in (.35,1.67):
        yield from setup()
        yield from brace()
        yield from attack()
        yield from play_time(t)
        yield from tap('BackSpace',.62)
        check('Reset '+str(t),free() and hp()==100 and rate()==1 and blade.is_visible(),info())
    yield from setup()
    down('LeftAlt',True)
    try:
        yield from stage.until(lambda:prop('Health')<100,1.2)
        check('Held block breaks',prop('Health')==70 and rate()==1 and state()=='STUNNED',info())
    finally:
        down('LeftAlt',False)


if __name__=='__main__':
    stage.run=run
    stage.start()
