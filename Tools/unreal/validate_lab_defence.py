"""Lab guard pressure, blue interruption, red break and injury feedback."""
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
    down('LeftAlt',True)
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
        down('LeftAlt',False)

    # Pressure crosses the recovery between combos. Deflect the next hit to unload.
    yield from start('plain',1,True)
    down('LeftAlt',True)
    try:
        one=yield from measure()
        two=yield from measure()
        three=yield from measure()
        check('New chain retains pressure',three[0]>two[0]>one[0], [one,two,three])
        # Second beat starts .125 s after contact. Time the fresh press
        # from the previous block's recovery (about .22 s after contact).
        # Only this short release can contribute passive decay.
        # 17 frames at 40 Hz from block recovery, with three released.
        for _ in range(14):
            yield 0
        down('LeftAlt',False)
        for _ in range(3):
            yield 0
        down('LeftAlt',True)
        yield from stage.until(lambda:mode()=='PERFECT',.25)
        check('Timed block unloads and opens counter',health()==100 and rate()==.25,info())
        yield from stage.until(lambda:rate()==1,.4)
        recovered=yield from measure()
        check('Two charges released on deflect',abs(recovered[0]-two[0])<.7,[two,recovered])
    finally:
        down('LeftAlt',False)

    stage.pos(base.x+645,base.y)
    yield from play_time(2.5)
    sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
    stage.pos(base.x+112,base.y)
    pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
    down('LeftAlt',True)
    try:
        after_rest=yield from measure()
        check('Lowering arms restores the light response',abs(after_rest[0]-one[0])<.45,[after_rest,one])
    finally:
        down('LeftAlt',False)

    yield from start('plain',1,True)
    down('LeftAlt',True)
    try:
        clean=yield from measure()
        check('Restart clears pressure',abs(clean[0]-one[0])<.5,[clean,one])
    finally:
        down('LeftAlt',False)

    yield from start('blue')
    warning=now()
    yield from play_time(.12)
    static=pc.get_control_rotation()
    yield from play_time(.18)
    check('Blue window does not pull the camera',abs(pc.get_control_rotation().pitch-static.pitch)<.05,info())
    # Deliberately leave the crosshair well to the side of the guard.
    # Click late enough that a full knife swing would normally trade.
    pc.set_control_rotation(u.Rotator(yaw=153,pitch=-7))
    yield from stage.until(lambda:now()-warning>=.60,.45)
    check('Blue needs no target alignment','Interrupt' in hint() and 'Guard' in hint(),info())
    yield from tap('LeftMouseButton',.26)
    check('Correct late click still interrupts',armor()==72 and health()==100 and rate()==.25,info())

    yield from start('blue')
    pc.set_control_rotation(u.Rotator(yaw=110,pitch=0))
    yield from tap('LeftMouseButton',.32)
    check('Turning away prevents a free interrupt',armor()==100 and rate()==1,info())

    yield from start('blue')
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

    for drill in (6,7,5):
        if drill==6:
            yield from start('blue',6,True)
        else:
            yield from start('plain',drill,True)
            tune('blue')
            down('LeftAlt',True)
            try:
                yield from stage.until(lambda:mode()=='BLOCK',1)
                yield from stage.until(lambda:'BLUE' in hint(),.5)
            finally:
                down('LeftAlt',False)
        yield from play_time(.12)
        yield from tap('LeftMouseButton',0)
        check('Automatic reaction '+str(drill),mode()=='LOW KICK' if drill==5 else 'JAB' in mode(),info())
        yield from play_time(.18)
        check('Interrupt '+str(drill),armor()==72 and health()==100 and rate()==.25,info())

    yield from start('plain')
    yield from wear_down()
    tune('blue')
    yield from stage.until(lambda:'BLUE' in hint(),2)
    yield from tap('LeftMouseButton',.53)
    check('Low before blue enables E without auto execution',armor()==1 and '[E]  Execute' in hint()
          and not pc.is_move_input_ignored() and rate()==1,info())
    yield from tap('E',.29)
    check('Fresh E launches knife finish',mode()=='RIPOSTE',info())
    yield from start('blue')
    yield from tap('BackSpace',.32)
    check('Retry removes warning and counter',mode()=='STAND' and rate()==1 and armor()==health()==100 and 'BLUE' not in hint(),info())

    # The blue hold uses the same pressure curve. No automatic slow time.
    yield from start('blue',3,True)
    down('RightMouseButton',True)
    try:
        blue_one=yield from measure()
        blue_two=yield from measure()
        check('RMB holds through two blue strikes',health()==100 and armor()==100 and rate()==1
              and blue_two[0]>blue_one[0]+1 and not pc.is_move_input_ignored(),[blue_one,blue_two])
    finally:
        down('RightMouseButton',False)

    # One blue plus two unlit contacts leave three charges. After a red swing
    # the next ordinary block should feel like the second, not the first or fourth.
    for event in ('miss','parry','break'):
        yield from start('blue',3,True)
        tune('plain')
        down('LeftAlt',True)
        try:
            mixed=[]
            for _ in range(3):
                mixed.append((yield from measure())[0])
            check('Blue and ordinary blocks share pressure',
                  all(abs(d-s[0])<.3 for d,s in zip(mixed,steps)),mixed)
            tune('red')
            yield from stage.until(lambda:'RED' in hint(),1.65)
            tune('plain')
            if event=='break':
                yield from stage.until(lambda:mode()=='STUNNED',1.02)
                down('LeftAlt',False)
                yield from stage.until(lambda:mode()!='STUNNED',.7)
                guard=sentry().get_actor_location()
                stage.pos(guard.x+112,guard.y)
                pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
                down('LeftAlt',True)
            elif event=='parry':
                yield from stage.until(lambda:'Parry now' in hint(),.87)
                down('LeftAlt',False)
                yield from play_time(.05)
                down('LeftAlt',True)
                yield from stage.until(lambda:mode()=='PERFECT',.32)
                yield from stage.until(lambda:rate()==1,.7)
            else:
                stage.pos(base.x+310,base.y)
                yield from play_time(.96)
                stage.pos(base.x+112,base.y)
                pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
            result=yield from measure()
            if event=='break':
                # Lowered arms also passively unload during the stagger.
                check('Red guard break releases pressure despite taking damage',
                      health()==70 and mixed[0]-.1<=result[0]<=mixed[1]+.1,[result,mixed,info()])
            else:
                check(('Red parry' if event=='parry' else 'Missed red')+' releases pressure exactly once',
                      abs(result[0]-mixed[1])<.65 and health()==100,[result,mixed,info()])
        finally:
            down('LeftAlt',False)

    yield from start('red',6,True)
    down('LeftAlt',True)
    try:
        origin=x()
        yield from stage.until(lambda:mode()=='STUNNED',1.1)
        contact=now()
        yield from play_time(.09)
        tilt=abs((camera.get_camera_rotation().roll+180)%360-180)
        check('Red breaks guard with heavier impact',health()==70 and tilt>6 and x()-origin>26 and
              pc.is_move_input_ignored() and not pc.is_look_input_ignored(),[tilt,x()-origin,info()])
        yield from shot('broken')
        yield from stage.until(lambda:mode()!='STUNNED',.68)
        check('Hands stay open through break, movement returns',.48<now()-contact<.64
              and not pc.is_move_input_ignored() and mode()!='GUARD' and health()==70,[now()-contact,info()])
    finally:
        down('LeftAlt',False)

    yield from start('red',6)
    stage.call('ApplyRegionDamage',45.,prop('AttemptId'))
    pc.set_control_rotation(u.Rotator(yaw=90))
    yield from stage.until(lambda:mode()=='STUNNED',1.1)
    check('Unprotected red also staggers',health()==25 and pc.is_move_input_ignored(),info())
    yield from play_time(.055)
    yield from shot('critical-right')
    pc.set_control_rotation(u.Rotator(yaw=0))
    yield from play_time(.06)
    yield from shot('critical-behind')
    stage.pos(base.x+675,base.y)
    yield from play_time(1.18)
    check('After flash, critical health persists',health()==25 and rate()==1 and not pc.is_move_input_ignored(),info())
    yield from shot('critical-faded')
    yield from tap('BackSpace',.21)
    check('Restart clears critical state',health()==100 and mode()=='STAND',info())
    yield from shot('fresh')

if __name__=='__main__':
    stage.run=run
    stage.start()
