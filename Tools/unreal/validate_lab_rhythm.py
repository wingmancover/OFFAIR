"""Default guard, measured with repeated mouse edges and no forced drill or damage."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage,check,prop,down,tap,play_time,throw_for_fists

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabRhythmPIE'
stage.report['input']='Automatic duels. Real UE input events from controlled marks.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    now=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    tactic=lambda:prop('LabTactic')
    hint=lambda:prop('PromptText')
    hp=lambda:prop('Health')
    armor=lambda:prop('LabSentryHealth')
    check('Automatic combat',prop('LabAttackDrill')==0 and prop('LabAttackWeights').length()==0)
    yield from tap('BackSpace',.25)
    base=sentry().get_actor_location()

    def reset(fists):
        yield from tap('BackSpace',.27)
        if fists:
            yield from throw_for_fists()
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        stage.pos(base.x+112,base.y)
        stage.pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:tactic()=='Watch',1.8)

    def gap():
        offset=stage.p.get_actor_location()-sentry().get_actor_location()
        return (offset.x**2+offset.y**2)**.5

    def detail():
        return [hp(),armor(),tactic(),round(gap(),1),hint()]

    for fists in (False,True):
        for interval in (.14,.34 if fists else .475,.57,.82):
            yield from reset(fists)
            start=now()
            events=[]
            last=None
            pressed=False
            held=True
            left=76 if fists else 68
            try:
                while now()-start<4.5 and hp()==100 and armor()>=left:
                    elapsed=now()-start
                    click=elapsed%interval<.07
                    if click!=pressed:
                        down('LeftMouseButton',click)
                        pressed=click
                    current=(tactic(),armor())
                    if current!=last:
                        events.append([round(elapsed,2),*current])
                        last=current
                    if armor()==left and tactic() not in ('Guard','Catch'):
                        held=False
                    yield 0
            finally:
                down('LeftMouseButton',False)
            label=('Fist' if fists else 'Blade')+' cadence '+str(interval)
            check(label+' takes exactly two clean hits',armor()==left and
                  any(e[1]=='Guard' for e in events) and any(e[1]=='Catch' for e in events),[detail(),events])
            check(label+' holds until attacks stop',held and hp()==100 and
                  tactic()=='Catch' and now()-start>=4.5,[detail(),events])
            yield from stage.until(lambda:tactic()=='StepOut',1.35)
            check(label+' releases after silence',hp()==100 and armor()==left,detail())
            yield from tap('LeftMouseButton',.105 if fists else .16)
            check(label+' immediate stationary restart whiffs',
                  armor()==left and gap()>125 and hp()==100,detail())

    # An attacker who actually follows the retreat can interrupt the return.
    yield from reset(False)
    yield from tap('LeftMouseButton',.37)
    yield from tap('LeftMouseButton',.37)
    yield from stage.until(lambda:tactic()=='Attack',1)
    guard=sentry().get_actor_location()
    stage.pos(guard.x+105,guard.y)
    yield from tap('LeftMouseButton',.14)
    check('Pursuit punishes the unprotected return',
          armor()==52 and hp()==100 and tactic()=='Watch',detail())

    # With a wall at its back the guard must still drop its shield and
    # sidestep without clipping through the test gate.
    yield from reset(False)
    wall=prop('TutorialGate')
    saved=wall.get_actor_transform()
    try:
        # Leave room for the 36 cm collision radius, but not the retreat.
        extent=wall.get_actor_bounds(False)[1].x
        wall.set_actor_location(base+u.Vector(-50-extent,0,196),False,True)
        yield from tap('LeftMouseButton',.37)
        yield from tap('LeftMouseButton',.37)
        check('Two contacts also raise guard at a wall',armor()==68 and tactic()=='Guard',[extent,detail()])
        yield from stage.until(lambda:tactic()=='StepOut',.91)
        yield from stage.until(lambda:tactic()=='Attack',.62)
        step=sentry().get_actor_location()-base
        check('Guard chooses a clear side at a wall',step.x>-23 and abs(step.y)>20
              and armor()==68 and hp()==100,[str(step),detail()])
    finally:
        wall.set_actor_transform(saved,False,True)

    # Interrupt on purpose rather than mashing. Three uninterrupted returns
    # are all deflectable, with different timing and attack animations.
    yield from reset(False)
    def face():
        eye=u.GameplayStatics.get_player_camera_manager(stage.w,0).get_camera_location()
        stage.pc.set_control_rotation(u.MathLibrary.find_look_at_rotation(eye,sentry().get_actor_location()+u.Vector(0,0,132)))
    observed=[]
    for n,delay in enumerate((.29,.40,.41)):
        face()
        yield from tap('LeftMouseButton',.37)
        yield from tap('LeftMouseButton',.37)
        yield from stage.until(lambda:tactic()=='Guard',.18)
        yield from stage.until(lambda:tactic()=='Attack',1.2)
        face()
        started=now()
        yield from stage.until(lambda:' punch' in hint(),.15)
        observed.append(hint().split('   /')[0])
        check('Return after guard release '+str(n+1),'BLUE' not in hint() and 'RED' not in hint()
              and armor()==100-32*(n+1),[hint(),hp(),armor()])
        yield from stage.until(lambda:now()-started>=delay,.5)
        yield from tap('F',.10)
        yield from stage.until(lambda:prop('LabStance')=='DEFLECT',.32)
        check('Perfect timing beats the return '+str(n+1),hp()==100 and
              u.GameplayStatics.get_global_time_dilation(stage.w)==1,[hint(),hp(),armor()])
        yield from play_time(.1)
    check('Three distinct opening motions',len(set(observed))==3,observed)

    # After three plain swings, deliberately miss at the edge of reach.
    # The blue opportunity still obeys the normal LMB interrupt rules.
    yield from stage.until(lambda:tactic()=='Circle',1.5)
    pos=sentry().get_actor_location()
    stage.pos(pos.x+178,pos.y)
    face()
    yield from tap('LeftMouseButton',.12)
    yield from stage.until(lambda:tactic()=='Reply',.5)
    yield from stage.until(lambda:'BLUE' in hint(),.65)
    check('A committed whiff draws a spaced blue reply',hp()==100 and armor()==4,hint())
    face()
    yield from tap('LeftMouseButton',.28)
    check('Blue remains interruptible',hp()==100 and armor()==1 and '[E]  Execute' in hint(),[hint(),hp(),armor()])

    # Change the distance on the second return. Guard both beats and
    # confirm that the usual two-block red breaker still follows.
    yield from reset(False)
    for n in (1,2):
        face()
        yield from tap('LeftMouseButton',.37)
        yield from tap('LeftMouseButton',.37)
        yield from stage.until(lambda:tactic()=='StepOut',1)
        if n==2:
            # Follow the exit before the next attack is chosen.
            yield from play_time(.115)
            pos=sentry().get_actor_location()
            stage.pos(pos.x+90,pos.y)
        yield from stage.until(lambda:tactic()=='Attack',.55)
        face()
        if n==1:
            yield from play_time(.29)
            yield from tap('F',.10)
            yield from stage.until(lambda:prop('LabStance')=='DEFLECT',.32)
            yield from play_time(.1)
    yield from stage.until(lambda:'Backfist punch' in hint(),.14)
    check('Second answer changes at close range',hp()==100 and armor()==36 and 'BLUE' not in hint(),hint())
    down('F',True)
    try:
        yield from stage.until(lambda:prop('LabStance')=='BLOCK',.65)
        yield from stage.until(lambda:'Elbow strike' in hint(),.4)
        check('Backfist goes into the elbow','BLUE' not in hint() and hp()==100,hint())
        yield from stage.until(lambda:tactic()=='Feint',1.2)
        yield from stage.until(lambda:'RED' in hint(),.7)
        check('Blocking both beats invites red',hp()==100 and armor()==36,hint())
    finally:
        down('F',False)


if __name__=='__main__':
    stage.run=run
    stage.start()
