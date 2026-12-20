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

    for fists in (False,True):
        for interval in (.14,.34 if fists else .475,.57,.82):
            yield from reset(fists)
            start=now()
            events=[]
            last=None
            pressed=False
            try:
                while now()-start<5.5 and hp()==100 and armor()>1:
                    elapsed=now()-start
                    click=elapsed%interval<.07
                    if click!=pressed:
                        down('LeftMouseButton',click)
                        pressed=click
                    current=(tactic(),armor())
                    if current!=last:
                        events.append([round(elapsed,2),*current,hint() if tactic()=='Attack' else ''])
                        last=current
                    yield 0
            finally:
                down('LeftMouseButton',False)
            label=('Fist' if fists else 'Blade')+' cadence '+str(interval)
            check(label+' returns damage before a third clean hit',
                  hp()==80 and armor()>=(76 if fists else 68) and now()-start<2.9,[hp(),armor(),events])
            if interval<=.57:
                check(label+' protects the whole reply',armor()==(88 if fists else 84)
                      and sum(e[1]=='Catch' for e in events)==1,[hp(),armor(),events])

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
        yield from tap('LeftMouseButton',.13)
        yield from stage.until(lambda:tactic()=='Catch',.18)
        yield from stage.until(lambda:tactic()=='Attack',.6)
        started=now()
        yield from stage.until(lambda:' punch' in hint(),.15)
        observed.append(hint().split('   /')[0])
        check('Covered return '+str(n+1),'BLUE' not in hint() and 'RED' not in hint()
              and armor()==100-16*(n+1),[hint(),hp(),armor()])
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
    check('A committed whiff draws a spaced blue reply',hp()==100 and armor()==52,hint())
    face()
    yield from tap('LeftMouseButton',.28)
    check('Blue remains interruptible',hp()==100 and armor()==24,[hint(),hp(),armor()])

    # Change the distance on the second return. Guard both beats and
    # confirm that the usual two-block red breaker still follows.
    yield from reset(False)
    for n in (1,2):
        if n==2:
            pos=sentry().get_actor_location()
            stage.pos(pos.x+98,pos.y)
        face()
        yield from tap('LeftMouseButton',.37)
        yield from tap('LeftMouseButton',.13)
        yield from stage.until(lambda:tactic()=='Catch',.2)
        yield from stage.until(lambda:tactic()=='Attack',.6)
        if n==1:
            yield from play_time(.29)
            yield from tap('F',.10)
            yield from stage.until(lambda:prop('LabStance')=='DEFLECT',.32)
            yield from play_time(.1)
    yield from stage.until(lambda:'Backfist punch' in hint(),.14)
    check('Second answer changes at close range',hp()==100 and armor()==68 and 'BLUE' not in hint(),hint())
    down('F',True)
    try:
        yield from stage.until(lambda:prop('LabStance')=='BLOCK',.65)
        yield from stage.until(lambda:'Elbow strike' in hint(),.4)
        check('Backfist goes into the elbow','BLUE' not in hint() and hp()==100,hint())
        yield from stage.until(lambda:tactic()=='Feint',1.2)
        yield from stage.until(lambda:'RED' in hint(),.7)
        check('Blocking both beats invites red',hp()==100 and armor()==68,hint())
    finally:
        down('F',False)


if __name__=='__main__':
    stage.run=run
    stage.start()
