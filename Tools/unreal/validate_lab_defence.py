"""Lab pressure, precise aim and interruption. Physical samples, no state writes."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_lab_vitality import wear_down
from validate_motion_lab import stage,check,prop,down,tap,play_time,shot,throw_for_fists,first_person_arms

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabDefencePIE'
stage.report['input']='UE input events, fixed drill marks. Read recoil from wrists, camera and pawn.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc=stage.p,stage.pc
    arms=first_person_arms(pawn)
    camera=u.GameplayStatics.get_player_camera_manager(stage.w,0)
    now=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    armor=lambda:prop('LabSentryHealth')
    health=lambda:prop('Health')
    hint=lambda:prop('PromptText')
    mode=lambda:prop('LabStance')
    x=lambda:pawn.get_actor_location().x
    info=lambda:[mode(),hint(),armor(),health(),rate(),x()-base.x]
    def tune(colour):
        stage.d.set_editor_property('LabAttackWeights',u.Vector(*{'plain':(1,0,0),'blue':(0,1,0),'red':(0,0,1)}[colour]))
    yield from tap('BackSpace',.22)
    base=sentry().get_actor_location()
    def start(colour,drill=1,fists=False):
        tune(colour)
        stage.d.set_editor_property('LabAttackDrill',drill)
        yield from tap('BackSpace',.25)
        if fists:
            yield from throw_for_fists()
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        stage.pos(base.x+112,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:'BLUE' in hint() or 'RED' in hint() or 'Guard' in hint() and ' punch' in hint(),1.5)

    def aim(bone):
        stage.look(sentry().skeletal_mesh_component.get_socket_location(bone))
    def shoulder():
        return 'upperarm_r' if hint().startswith('Right') else 'upperarm_l'
    def track(bone):
        # A new attack can replace the idle pose after the first sample.
        end=now()+.35
        while now()<end:
            aim(bone)
            yield 0
            if 'BLUE' in hint() and 'Strike now' in hint():
                return
        raise AssertionError([bone,info()])

    def measure():
        before=x()
        yield from stage.until(lambda:mode()=='BLOCK',1.7)
        end=now()+.16
        roll=drop=0
        while now()<end:
            roll=max(roll,abs((camera.get_camera_rotation().roll+180)%360-180))
            for side in 'lr':
                pos=arms.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)
                drop=max(drop,(camera.get_camera_location()-pos).dot(pc.get_control_rotation().get_up_vector()))
            yield 0
        result=[round(i,3) for i in (x()-before,roll,drop)]
        yield from stage.until(lambda:mode()!='BLOCK',.32)
        return result

    yield from start('plain',3,True)
    down('F',True)
    try:
        steps=[]
        for i in range(3):
            steps.append((yield from measure()))
        check('Three blocks increase swept displacement',steps[0][0]>.4 and steps[0][0]+1<steps[1][0]<steps[2][0]-1 and health()==100,steps)
        check('Roll and wrist compression build',steps[2][1]>steps[0][1]+.35 and steps[2][2]>steps[0][2]+.2,steps)
        fourth=yield from measure()
        fifth=yield from measure()
        check('Fourth and fifth blocks cap at nine centimetres',
              abs(fourth[0]-9)<.2 and abs(fifth[0]-9)<.2 and health()==100,[fourth,fifth])
    finally:
        down('F',False)

    # Pressure crosses the recovery between combos. Deflect the next hit to unload.
    yield from start('plain',1,True)
    down('F',True)
    try:
        one=yield from measure()
        two=yield from measure()
        three=yield from measure()
        check('New chain retains pressure',three[0]>two[0]>one[0], [one,two,three])
        # Second beat starts .125 s after contact. Time the fresh press
        # from the previous block's recovery (about .22 s after contact).
        # Only this short release can contribute passive decay.
        yield from play_time(.34)
        down('F',False)
        yield from play_time(.075)
        down('F',True)
        yield from stage.until(lambda:mode()=='DEFLECT',.25)
        check('Timed block unloads without slowing time',health()==100 and rate()==1,info())
        recovered=yield from measure()
        check('Two charges released on deflect',abs(recovered[0]-two[0])<.7,[two,recovered])
    finally:
        down('F',False)

    stage.pos(base.x+645,base.y)
    yield from play_time(2.5)
    sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
    stage.pos(base.x+112,base.y)
    pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
    down('F',True)
    try:
        after_rest=yield from measure()
        check('Lowering arms restores the light response',abs(after_rest[0]-one[0])<.45,[after_rest,one])
    finally:
        down('F',False)

    yield from start('plain',1,True)
    down('F',True)
    try:
        clean=yield from measure()
        check('Restart clears pressure',abs(clean[0]-one[0])<.5,[clean,one])
    finally:
        down('F',False)

    yield from start('blue')
    warning=now()
    yield from play_time(.12)
    joint=shoulder()
    static=pc.get_control_rotation()
    yield from play_time(.18)
    check('Blue window does not pull the camera',abs(pc.get_control_rotation().pitch-static.pitch)<.05,info())
    # Keep following the moving shoulder. There is less time left than a
    # full .175 s knife wind-up when the attack button goes down.
    while now()-warning<.60:
        aim(joint)
        yield 0
    check('Aimed during late blue wind-up','Strike now' in hint(),[now()-warning,info()])
    yield from tap('LeftMouseButton',.26)
    check('Correct late click still interrupts',armor()==72 and health()==100 and rate()==1,info())

    yield from start('blue')
    yield from track(shoulder())
    pc.set_control_rotation(u.Rotator(yaw=110,pitch=0))
    yield from tap('LeftMouseButton',.32)
    check('Turning away cancels previous aim',armor()==100 and rate()==1,info())

    yield from start('blue')
    yield from track(shoulder())
    down('LeftMouseButton',True)
    try:
        yield 0
        yield 0
        gate=prop('TutorialGate')
        saved=gate.get_actor_transform()
        try:
            gate.set_actor_location(base+u.Vector(59,0,195),False,True)
            yield from play_time(.81)
            check('Cover cancels pending target and punch',armor()==100 and health()==100 and rate()==1,info())
        finally:
            gate.set_actor_transform(saved,False,True)
    finally:
        down('LeftMouseButton',False)

    for drill,bone,pitch in ((6,'spine_04',0),(7,'spine_02',-23),(5,'calf_l',-39),(5,'spine_04',-6)):
        if drill==6:
            yield from start('blue',6,True)
        else:
            yield from start('plain',drill,True)
            tune('blue')
            down('F',True)
            try:
                yield from stage.until(lambda:mode()=='BLOCK',1)
                # Keep low joints in frame before selection. An offscreen
                # limb deliberately falls back to the chest for that beat.
                pc.set_control_rotation(u.Rotator(yaw=180,pitch=pitch))
                yield from stage.until(lambda:'BLUE' in hint(),.5)
            finally:
                down('F',False)
        yield from play_time(.12)
        yield from track(bone)
        yield from tap('LeftMouseButton',.05)
        check('Joint move '+str(drill)+' '+bone,mode()=='LOW KICK' if bone=='calf_l' else 'JAB' in mode(),info())
        yield from play_time(.29)
        check('Joint interrupt '+str(drill)+' '+bone,armor()==72 and health()==100 and rate()==1,info())

    yield from start('plain')
    yield from wear_down()
    tune('blue')
    yield from stage.until(lambda:'BLUE' in hint(),2)
    yield from track(shoulder())
    yield from tap('LeftMouseButton',.53)
    check('Low before blue enables E without auto execution',armor()==1 and '[E]  Execute' in hint()
          and not pc.is_move_input_ignored() and rate()==1,info())
    yield from tap('E',.29)
    check('Fresh E launches knife finish',mode()=='RIPOSTE',info())
    yield from start('blue')
    yield from tap('BackSpace',.32)
    check('Retry removes square and counter',mode()=='STAND' and rate()==1 and armor()==health()==100 and 'BLUE' not in hint(),info())


if __name__=='__main__':
    stage.run=run
    stage.start()
