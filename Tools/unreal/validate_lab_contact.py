"""Contact checks for the isolated lab. Real inputs, controlled spawns, no HP writes."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage,check,prop,down,tap,play_time,shot,first_person_arms,throw_for_fists

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabContactPIE'
stage.report['input']='Unreal input events, fixed marks, live AI and forced attacks'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc=stage.p,stage.pc
    arms=first_person_arms(pawn)
    lens=pawn.get_component_by_class(u.CameraComponent)
    hp=lambda:prop('Health')
    armor=lambda:prop('LabSentryHealth')
    hint=lambda:prop('PromptText')
    stance=lambda:prop('LabStance')
    tactic=lambda:prop('LabTactic')
    here=lambda:sentry().get_actor_location()
    gap=lambda:pawn.get_actor_location().x-here().x
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    detail=lambda:[stance(),tactic(),hint(),round(gap(),1),hp(),armor()]
    def heights():
        up=pc.get_control_rotation().get_up_vector()
        eye=lens.get_world_location()
        return [round((arms.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)-eye).dot(up),2)
                for side in 'lr']
    def place(x,y=0):
        stage.pos(base.x+x,base.y+y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
    def start(x,color,drill=1,fists=False):
        stage.d.set_editor_property('LabAttackDrill',drill)
        weights={'plain':(1,0,0),'blue':(0,1,0),'red':(0,0,1),'auto':(0,0,0)}
        stage.d.set_editor_property('LabAttackWeights',u.Vector(*weights[color]))
        yield from tap('BackSpace',.25)
        if fists:
            yield from throw_for_fists()
        check('Fresh stance on reset',stance()=='STAND' and hp()==100 and armor()==100 and rate()==1,detail())
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        place(x)
        if drill==0:
            yield from stage.until(lambda:tactic()=='Watch',2)
        else:
            yield from stage.until(lambda:' punch' in hint(),1.85)
    yield from tap('BackSpace',.24)
    base=here()

    # Compare the actual bone positions, not just the state string.
    yield from start(155,'auto',0,True)
    yield from play_time(.24)
    ready=heights()
    check('Both fists come up before input',stance()=='READY' and all(-15<h<-9 for h in ready),[ready,detail()])
    yield from shot('ready')
    down('LeftAlt',True)
    try:
        yield from play_time(.16)
        guard=heights()
        check('Guard above ready on both sides',stance()=='GUARD' and
              all(h-r>4 for h,r in zip(guard,ready)),[ready,guard,detail()])
        yield from shot('high')
    finally:
        down('LeftAlt',False)
    place(480)
    yield from play_time(.43)
    check('Disengage lowers hands',stance()=='STAND' and max(heights())<min(ready)-1,[heights(),detail()])

    for fists in (False,True):
        for color in ('plain','red','blue'):
            yield from start(112,color,1,fists)
            yield from tap('LeftMouseButton',.17)
            check('Early contact '+color,armor()==(72 if color=='blue' else 88 if fists else 84) and hp()==100,detail())
            yield from play_time(.74 if color=='red' else .59 if color=='blue' else .39)
            check(('Fists ' if fists else 'Knife ')+color+' response',
                  hp()==(70 if color=='red' else 100) and rate()==1,detail())
        for color in ('plain','red'):
            yield from start(112,color,1,fists)
            yield from play_time((.34 if fists else .28)+(.32 if color=='red' else 0))
            yield from tap('LeftMouseButton',.32)
            check('Late trade '+color,armor()==(88 if fists else 84) and hp()==(70 if color=='red' else 80)
                  and rate()==1,detail())

    # Measure the approach: the extra reach must actually be traversed.
    for distance,drill,color in ((161,1,'plain'),(200,6,'red')):
        yield from start(distance,color,drill)
        check('Windup at distance '+str(distance),gap()>distance-7 and hp()==100,detail())
        yield from stage.until(lambda:gap()<124,.83)
        check('Advance before damage '+str(distance),hp()==100 and 101<gap()<124,detail())
        yield from stage.until(lambda:hp()<100,.42)
        check('Step hits '+str(distance),hp()==(80 if color=='plain' else 70),detail())
        yield from start(distance,color,drill)
        yield from play_time(.16)
        place(distance+125)
        yield from play_time(.78)
        check('Retreat beats committed step '+str(distance),hp()==100 and gap()>175 and rate()==1,detail())

    yield from start(112,'auto',0)
    yield from tap('LeftMouseButton',.37)
    check('First cut lands before guarding',tactic()=='Watch' and armor()==84,detail())
    yield from tap('LeftMouseButton',.37)
    check('Second cut lands and raises guard',tactic()=='Guard' and armor()==68,detail())
    yield from shot('brace')
    yield from tap('LeftMouseButton',.16)
    check('Raised guard stops third cut',tactic()=='Catch' and armor()==68,detail())
    yield from shot('caught')
    yield from play_time(.27)
    yield from tap('LeftMouseButton',.37)
    check('The next cut extends defence',armor()==68 and hp()==100 and tactic()=='Catch',detail())
    yield from stage.until(lambda:tactic()=='StepOut',.78)
    check('Hands drop before backing out',hp()==100 and armor()==68 and gap()<125,detail())
    yield from tap('LeftMouseButton',.14)
    check('Immediate stationary cut falls short',armor()==68 and hp()==100 and gap()>125,detail())
    yield from stage.until(lambda:' punch' in hint(),.55)
    damage=30 if 'RED' in hint() else 20
    yield from stage.until(lambda:hp()<100,1)
    check('An unanswered step-in can land',hp()==100-damage and armor()==68,detail())

    yield from start(112,'auto',0)
    yield from tap('LeftMouseButton',.37)
    yield from tap('LeftMouseButton',.37)
    check('Guard is active before changing sides',tactic()=='Guard' and armor()==68,detail())
    # Leave room for the sentry to step toward the last sighting during the cut.
    place(-84)
    pc.set_control_rotation(u.Rotator(yaw=0,pitch=-10))
    yield from tap('LeftMouseButton',.15)
    check('No rear autoguard',tactic()!='Catch' and armor()==52,detail())
    yield from tap('BackSpace',.26)
    check('Reset clears reaction and stance',stance()=='STAND' and armor()==100 and tactic()=='None',detail())


if __name__=='__main__':
    stage.run=run
    stage.start()
