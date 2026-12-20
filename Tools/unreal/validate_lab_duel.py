"""Adaptive footwork in rendered Lvl_3C_Test. Force jabs to isolate spacing and pressure."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import position,face as face_target,link_camera,mouse_aim
from validate_motion_lab import stage,check,prop,down,tap,play_time,shot,throw_for_fists

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabDuelPIE'
stage.report['input']='Adaptive AI, controlled jab weights, positions and occlusion, UE key edges'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc=stage.p,stage.pc
    yield from tap('BackSpace',.2)
    base=sentry().get_actor_location()
    now=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    tactic=lambda:prop('LabTactic')
    mode=lambda:prop('LabStance')
    hp=lambda:prop('Health')
    hint=lambda:prop('PromptText')
    here=lambda:sentry().get_actor_location()
    def gap():
        d=here()-pawn.get_actor_location()
        return (d.x*d.x+d.y*d.y)**.5
    def lights():
        core=next(b for b in sentry().get_components_by_class(u.BoxComponent) if b.get_unscaled_box_extent().z==12)
        panel=core.get_attach_parent()
        return sum(c.is_visible() for c in sentry().get_components_by_class(u.StaticMeshComponent)
                   if c.get_attach_parent()==panel and abs(c.get_relative_transform().scale3d.x-.07)<.001)
    def info():
        return [prop('LabAlert'),tactic(),mode(),hint(),hp(),round(gap(),1),str(here()-base)]
    def wait(name,timeout=2.4):
        end=now()+timeout
        while tactic()!=name and now()<end:
            yield 0
        check('Reached '+name,tactic()==name,info())
    def face():
        pc.set_control_rotation(u.MathLibrary.find_look_at_rotation(u.GameplayStatics.get_player_camera_manager(stage.w,0).get_camera_location(),
                                here()+u.Vector(0,0,132)))
    def place(x,y=0):
        stage.pos(base.x+x,base.y+y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
    def reset(dist,fists=False):
        yield from tap('BackSpace',.26)
        if fists:
            yield from throw_for_fists()
        check('No tactics or locks survive reset',tactic()=='None' and hp()==100 and rate()==1
              and lights()==3 and not pc.is_move_input_ignored(),info())
        place(dist)
        yield from wait('Watch',1.8)
        check('No hit on detection',hp()==100 and not 'RED' in hint() and 'BLUE' not in hint(),info())

    check('Defaults',prop('LabAttackDrill')==0 and prop('LabAttackWeights').length()==0)
    for clip in ('Ready','In','Out','Left','Right','Feint','Brace','Catch'):
        asset=u.load_asset('/Game/OFFAIR/MotionLab/AS_LabDuel'+clip)
        check('Saved motion '+clip,asset and abs(asset.get_play_length()-1)<.01)
    stage.d.set_editor_property('LabAttackWeights',u.Vector(1,0,0))
    yield from reset(238)
    yield from wait('Circle')
    yield from play_time(.34)
    check('Offsets before closing',abs((here()-base).y)>20 and gap()>180,info())
    yield from shot('lateral')
    yield from wait('Close')
    deadline=now()+1.8
    while tactic()=='Close' and now()<deadline:
        face()
        yield 0
    check('Starts a step before contact',tactic()=='Attack' and 133<gap()<=165.1 and hp()==100,info())
    down('LeftAlt',True)
    try:
        yield from stage.until(lambda:'Quick punch' in hint(),.28)
        check('Range check is unlit','BLUE' not in hint() and 'RED' not in hint(),info())
        yield from stage.until(lambda:mode()=='BLOCK',.7)
        check('Probe actually advances before impact',103<=gap()<125 and hp()==100,info())
        yield from wait('Break')
        start=gap()
        yield from play_time(.26)
        check('Reset spacing after contact',gap()>start+23 and hp()==100,info())
    finally:
        down('LeftAlt',False)

    # 40 Hz. Block a solo jab and the next opener, deflect the straight,
    # then keep Alt down for the hook. Its recoil should be block two
    # (3.8 cm), not block one (1.2) or three (6.4).
    yield from reset(112)
    down('LeftAlt',True)
    try:
        deadline=now()+7
        while 'Right punch' not in hint() and now()<deadline:
            face()
            yield 0
        check('Reached straight after two blocks','Right punch' in hint() and hp()==100,info())
        down('LeftAlt',False)
        for _ in range(17):
            yield 0
        down('LeftAlt',True)
        yield from stage.until(lambda:mode()=='DEFLECT' or hp()<100,.23)
        check('Redirect without a counter',rate()==1 and hp()==100 and
              prop('LabSentryHealth')==100 and tactic()=='Attack',info())
        yield from stage.until(lambda:'Left punch' in hint(),.36)
        yield from stage.until(lambda:mode()=='BLOCK',.78)
        start=pawn.get_actor_location()
        yield from play_time(.16)
        travel=(pawn.get_actor_location()-start).length()
        check('Deflection removes one pressure step',abs(travel-3.8)<.4 and
              rate()==1 and hp()==100,[travel,info()])
    finally:
        down('LeftAlt',False)

    # The solo jab and the first jab of the string queue the breaker.
    # The two remaining punches must still land before the feint.
    for parry in (False,True):
        yield from reset(112)
        down('LeftAlt',True)
        try:
            blocks=0
            moves=[]
            previous=''
            deadline=now()+7
            while tactic()!='Feint' and now()<deadline:
                face()
                if ' punch' in hint() and len(moves)==blocks:
                    moves.append(hint().split('   /')[0].strip())
                if mode()=='BLOCK' and previous!='BLOCK':
                    blocks+=1
                previous=mode()
                yield 0
            check('Solo jab and full combination before pressure feint',
                  tactic()=='Feint' and blocks==4 and hp()==100 and
                  moves==['Quick punch','Quick punch','Right punch','Left punch'],[blocks,moves,info()])
            face()
            yield from play_time(.18)
            check('Feint has no warning or damage',tactic()=='Feint' and hp()==100
                  and 'RED' not in hint() and 'BLUE' not in hint(),info())
            yield from shot('feint')
            yield from wait('Attack')
            face()
            yield from stage.until(lambda:'RED' in hint(),.4)
            check('Readable breaker with guard prompt','[ALT]' in hint() and 'SHIFT' not in hint(),info())
            if parry:
                down('LeftAlt',False)
                yield from stage.until(lambda:'Parry now' in hint(),1.1)
                yield from tap('LeftAlt',.10)
                yield from stage.until(lambda:mode()=='PERFECT',.28)
                check('Fresh guard stops breaker',hp()==100 and rate()==.25,info())
            else:
                yield from stage.until(lambda:hp()<100,1.12)
                check('Holding guard takes full damage and stun',hp()==70 and mode()=='STUNNED',info())
        finally:
            down('LeftAlt',False)

    for fists in (False,True):
        yield from reset(112,fists)
        yield from tap('LeftMouseButton',.235 if fists else .37)
        loss=12 if fists else 16
        remaining=100-2*loss
        check('One hit does not arm the shield',prop('LabSentryHealth')==100-loss and tactic()=='Watch',info())
        yield from tap('LeftMouseButton',.235 if fists else .37)
        check('Both hit points count before the guard',prop('LabSentryHealth')==remaining
              and lights()==3 and tactic()=='Guard',info())
        yield from shot('guard-'+('fist' if fists else 'blade'))
        yield from tap('LeftMouseButton',.235 if fists else .37)
        check('Third strike hits the forearms',prop('LabSentryHealth')==remaining and hp()==100
              and tactic()=='Catch',info())
        yield from play_time(.48)
        check('No return during the hold',tactic()=='Catch' and hp()==100,info())
        yield from wait('StepOut',.4)
        yield from wait('Attack',.48)
        yield from stage.until(lambda:'Quick punch' in hint(),.18)
        check('Return only after spacing out',gap()>125 and 'BLUE' not in hint() and 'RED' not in hint()
              and prop('LabSentryHealth')==remaining and hp()==100,info())
        down('LeftAlt',True)
        try:
            yield from stage.until(lambda:mode()=='BLOCK',.72)
            check('Backing off the attack to block works',hp()==100 and rate()==1 and
                  prop('LabSentryHealth')==remaining and not pc.is_move_input_ignored(),info())
        finally:
            down('LeftAlt',False)

    # Block a probe with a wall immediately behind the guard. He must
    # re-engage, not retreat through it or cycle between brace and retreat.
    yield from reset(98)
    wall=prop('TutorialGate')
    saved=wall.get_actor_transform()
    try:
        wall.set_actor_location(base+u.Vector(-62,0,196),False,True)
        yield from wait('Attack')
        down('LeftAlt',True)
        yield from stage.until(lambda:mode()=='BLOCK',.75)
        down('LeftAlt',False)
        yield from wait('Break')
        yield from wait('Brace')
        yield from wait('Attack',1.35)
        check('Contests close range with back to wall',hp()==100 and here().x>base.x-23
              and gap()<125 and 'Quick punch' in hint(),info())
    finally:
        down('LeftAlt',False)
        wall.set_actor_transform(saved,False,True)

    yield from reset(172)
    yield from tap('LeftMouseButton',.13)
    check('Miss does not cause an instant answer',tactic()=='Watch' and lights()==3,info())
    yield from wait('Reply',.4)
    yield from wait('Attack')
    yield from stage.until(lambda:'Quick punch' in hint(),.2)
    check('Closes on a fresh whiff without blue',gap()<=165.1 and 'BLUE' not in hint() and lights()==3,info())
    place(230)
    yield from wait('Recover')
    check('Backing out clears a committed swing',hp()==100 and rate()==1,info())

    yield from reset(220)
    yield from wait('Circle')
    gate=prop('TutorialGate')
    saved=gate.get_actor_transform()
    try:
        gate.set_actor_location(base+u.Vector(125,0,196),False,True)
        yield from play_time(.24)
        check('Cover ends duel',tactic()=='None' and prop('LabAlert')=='Investigate',info())
        place(-420,-150)
        yield from wait('None')
        yield from play_time(.9)
        check('No tracking behind cover',here().x>=base.x-2 and hp()==100,info())
    finally:
        gate.set_actor_transform(saved,False,True)
    # Get a real HUSH and start a visible reload, without forcing a counter.
    yield from tap('BackSpace',.25)
    yield from position(2070,0)
    yield from face_target(prop('LabReceiver'))
    yield from tap('E')
    yield from face_target(prop('TutorialCameraTarget'))
    yield from link_camera()
    yield from mouse_aim(prop('TutorialCamera'),prop('LabRelay').get_actor_location())
    yield from tap('E',.94)
    yield from tap('Q',.36)
    yield from position(3915,0)
    yield from face_target(prop('LabUnlock'))
    yield from tap('E',.65)
    check('Equipped empty HUSH',prop('LabTool')==3 and prop('Ammo')==0,info())
    sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
    place(209)
    yield from wait('Watch',2.5)
    start=now()
    yield from tap('I',.045)
    check('No instant input read on reload',tactic()=='Watch',info())
    yield from wait('Reply',.48)
    check('Waits for visible reload',.2<now()-start<.52 and prop('Ammo')==0,info())
    yield from wait('Attack',.94)
    check('Steps into the reload',gap()<=165.1 and prop('Ammo')==0 and hp()==100,info())
    yield from stage.until(lambda:gap()<125,.56)
    check('Steps within reach before hitting',hp()==100 and 101<gap()<125,info())

    yield from reset(205)
    place(1380)
    yield from play_time(.27)
    check('Stops pursuit outside the post',tactic()=='None' and prop('LabAlert')!='Chase',info())
    yield from reset(112)
    attempt=prop('AttemptId')
    stage.call('RequestRegionDeath',attempt)
    yield from play_time(.56)
    check('Death clears combat decisions',prop('AttemptId')==attempt+1 and tactic()=='None'
          and prop('LabAlert')=='Patrol' and hp()==100 and rate()==1,info())


if __name__=='__main__':
    stage.run=run
    stage.start()
