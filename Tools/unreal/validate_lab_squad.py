"""Rendered group sparring in the isolated Motion Lab. No map edits or GM skips."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import stage, prop, check, tap, down, play_time, shot, face, position, link_camera, mouse_aim

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabSquadPIE'
stage.report['input']='Default trio, controlled player starts, UE key events, direct damage and death probes.'


def guards():
    return [a for a in u.GameplayStatics.get_all_actors_of_class(stage.w,u.SkeletalMeshActor)
            if a.get_owner()==stage.d and not a.actor_has_tag("OFFAIR_PRACTICE_BAG")]


def run():
    settings=stage.OUT.parent/'MotionLab/look.cfg'
    original=settings.read_bytes() if settings.exists() else None
    try:
        yield from verify()
    finally:
        if original is not None:
            settings.write_bytes(original)
        elif settings.exists():
            settings.unlink()


def verify():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc=stage.p,stage.pc
    attempt=lambda:prop('AttemptId')
    hp=lambda:prop('LabSentryHealth')
    clock=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    mesh=lambda a:a.skeletal_mesh_component
    downed=lambda a:mesh(a).is_simulating_physics('pelvis')
    state=lambda:[prop(k) for k in ('LabStance','LabTactic','LabAlert','LabSentryHealth','Health','AttemptId')]
    def aim(a,z=140):
        stage.look(a.get_actor_location()+u.Vector(0,0,z))

    def roles():
        return tuple(int(item.split('=')[1]) for item in prop('LabFormation').split())

    def ranges():
        p=pawn.get_actor_location()
        return [round(u.Vector(a.get_actor_location().x-p.x,a.get_actor_location().y-p.y,0).length()) for a in trio]

    def arrange(points,center_y=-775):
        stage.pos(3100,center_y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-9))
        for a,(x,y) in zip(trio,points):
            mark=u.Vector(3100+x,center_y+y,posts[0].z)
            yaw=u.MathLibrary.find_look_at_rotation(mark,pawn.get_actor_location()).yaw-90
            a.set_actor_location_and_rotation(mark,u.Rotator(yaw=yaw),False,True)

    def reset():
        yield from tap('BackSpace',.20)
        check('Exactly three guards after retry',len(guards())==3 and all(not downed(a) for a in guards()),state())
        return sorted(guards(),key=lambda a:a.get_actor_location().x)

    check('Default trio starts with damage enabled',len(guards())==3 and not prop('LabSoloDrill')
          and prop('LabDamageEnabled') and prop('Health')==100,state())
    original=attempt()
    deaths=prop('DeathCount')
    stage.call('ApplyRegionDamage',18.,original)
    check('Health is spent',prop('Health')==82 and attempt()==original,state())
    stage.call('ApplyRegionDamage',82.,original)
    check('Lethal hit creates one fresh life',prop('Health')==100 and attempt()==original+1
          and prop('DeathCount')==deaths+1 and prop('LabDamageEnabled'),state())
    stage.call('ApplyRegionDamage',250.,original)
    stage.call('RequestRegionDeath',original)
    check('Old attack and death requests ignored',attempt()==original+1 and prop('DeathCount')==deaths+1
          and prop('Health')==100,state())
    stage.pos(320,-90,-350)
    yield from play_time(.15)
    check('Fall costs one life',pawn.get_actor_location().z>0 and attempt()==original+2 and
          prop('DeathCount')==deaths+2 and prop('Health')==100 and prop('LabDamageEnabled'),state())
    deaths=prop('DeathCount')

    # Restrict the old endless sparring behavior to extended multi-hit drills.
    stage.d.set_editor_property('LabDamageEnabled',False)
    trio=yield from reset()
    posts=[a.get_actor_location() for a in trio]
    stage.pos(3380,-795)
    pc.set_control_rotation(u.Rotator(yaw=180,pitch=-7))
    yield from play_time(.35)
    yield from shot('detect')
    # At 8.3 m, full standing detection takes about two seconds before pursuit.
    yield from play_time(2.32)
    shifts=[round((a.get_actor_location()-p).length()) for a,p in zip(trio,posts)]
    check('All three close on the same player',min(shifts)>60,shifts)
    yield from shot('pursuit')
    current=attempt()
    changes=[]
    spread=[]
    sample=[]
    hits=[]
    minimum=10000
    start=clock()
    prev=False
    # Seven hits can include combos by just two guards. Wait for all three
    # to take point and form up, including delays from a proactive guard.
    leads=set()
    while clock()-start<30 and (len(hits)<7 or len(leads)<3 or not spread):
        jobs=roles()
        assert len(set(j for j in jobs if j>=0))==sum(j>=0 for j in jobs),jobs
        gaps=ranges()
        if not changes or jobs!=changes[-1][1]:
            changes.append((round(clock()-start,2),jobs,gaps))
        if not sample or clock()-start>sample[-1][0]+.35:
            sample.append([round(clock()-start,2),jobs,gaps])
        if min(jobs)>=0:
            leads.add(jobs[0])
            l,w,o=(gaps[i] for i in jobs)
            if 85<=l<=185 and 195<=w<=310 and 335<=o<=505 and not spread:
                spread=[jobs,l,w,o]
                yield from shot('formation')
        v=pawn.get_velocity()
        struck=v.length()>155
        if struck and not prev:
            hits.append([round(clock()-start,2),round(v.x),round(v.y),prop('Health')])
        prev=struck
        loc=[a.get_actor_location() for a in trio]
        minimum=min(minimum,*[(loc[i]-loc[j]).length() for i,j in [(0,1),(0,2),(1,2)]])
        assert prop('Health')==100 and attempt()==current and prop('DeathCount')==deaths,state()
        yield 0
    yield from shot('surrounded')
    stage.report['formation_samples']=sample
    check('Guard capsules keep separate',minimum>75,minimum)
    check('Repeated impacts leave the player alive at full health',len(hits)>=6 and prop('Health')==100
          and attempt()==current,[hits,state()])

    check('Leader, wing and reserve occupy different ranges',bool(spread),spread or sample)
    check('Wing takes point and reserve moves in',any(min(a[1])>=0 and b[1]==(a[1][1],a[1][2],a[1][0])
          for a,b in zip(changes,changes[1:])),changes)
    check('Each guard gets a lead turn',leads=={0,1,2},changes)
    check('Different guard contacts stay separated',all(b[0]-a[0]>.29 for a,b in zip(hits,hits[1:])),hits)

    # Form up early enough for the jab to land during Watch. A red wind-up
    # starting before contact correctly resists interruption and cannot test handoff.
    trio=yield from reset()
    arrange([(-112,0),(-85,120),(-106,-140)])
    yield from stage.until(lambda:min(roles())>=0,.62)
    before=roles()
    yield from tap('LeftMouseButton',.10)
    yield from stage.until(lambda:roles()!=before,.24)
    after=roles()
    check('Pressed guard yields to the wing',before==(0,1,2) and after==(1,2,0) and hp()==86,
          [before,after,ranges(),state()])
    near=ranges()[1]
    yield from play_time(.53)
    check('New lead closes while former lead gives space',ranges()[1]<near and ranges()[0]>133,
          [near,ranges(),roles()])

    # A single fighter outside the view must wind up audibly before contact.
    trio=yield from reset()
    arrange([(-112,0),(-685,390),(-699,-359)])
    pc.set_control_rotation(u.Rotator(yaw=18))
    start=clock()
    yield from play_time(1.045)
    yield from shot('blind-warning')
    yield from stage.until(lambda:pawn.get_velocity().length()>155,1.9)
    delay=clock()-start
    check('Rear attack leaves a warning interval',delay>1.58 and prop('Health')==100,[delay,roles(),state()])

    # Shift view by 108 degrees before the opener commits. The left guard now
    # has the clear approach while the reserve is up against the outer wall.
    trio=yield from reset()
    arrange([(-182,0),(-150,170),(-214,-198)],-1335)
    yield from play_time(.86)
    before=roles()
    pc.set_control_rotation(u.Rotator(yaw=72,pitch=-9))
    yield from play_time(.27)
    check('Turn hands the approach to a visible wing',before==(0,1,2) and roles()==(1,2,0),
          [before,roles(),ranges()])
    start=clock()
    wall=0
    spacing=10000
    while clock()-start<3.2:
        loc=[a.get_actor_location() for a in trio]
        wall=min(wall,*(p.y for p in loc))
        spacing=min(spacing,*[(loc[i]-loc[j]).length() for i,j in [(0,1),(0,2),(1,2)]])
        yield 0
    check('Wall-side exchange stays on deck and separated',wall>-1565 and spacing>75 and prop('Health')==100,
          [round(wall),round(spacing),roles()])
    yield from shot('wall-turn')

    stage.d.set_editor_property('LabDamageEnabled',True)
    # Use actual UE Mouse2D events under IgnoreLookInput. Marks to screen
    # right have negative Y with the camera pointing toward negative X.
    from validate_remote_look import mouse
    # Keep red stun from blocking wheel input during the gesture checks.
    stage.d.set_editor_property('LabAttackDrill',1)
    yield from tap('O')
    yield from tap('Home')
    yield from tap('Enter')
    trio=yield from reset()
    arrange([(-205,0),(-195,166),(-195,-166)])
    yield from stage.until(lambda:prop('LabAlert')=='Chase',1.1)
    yield from tap('MiddleMouseButton',.015)
    def verify_lock(name,i):
        target=trio[i].get_actor_location()+u.Vector(0,0,146)
        eye=pawn.get_component_by_class(u.CameraComponent).get_world_location()
        ray=u.MathLibrary.find_look_at_rotation(eye,target)
        error=abs((ray.yaw-pc.get_control_rotation().yaw+180)%360-180)
        check(name,pc.is_look_input_ignored() and error<4,[i,error,state(),ranges()])
    def flick(x,y=0,n=3,pause=.24):
        trace=[]
        start=pc.get_control_rotation().yaw
        turns=[0]
        def sample():
            turns.append(round((pc.get_control_rotation().yaw-start+180)%360-180,2))
        stage.report.setdefault('lockMouseSamples',[]).append([x,y,trace])
        mouse(x,y)
        try:
            for _ in range(n):
                yield 0
                trace.append(list(pc.get_input_mouse_delta()))
                sample()
        finally:
            down('Mouse2D',False)
        end=clock()+pause
        while clock()<end:
            yield 0
            sample()
        return turns
    verify_lock('Middle button keeps hard lock',0)
    yield from flick(172,n=3,pause=.12)
    verify_lock('Fast swipe disabled by default',0)
    # Input.+key repeats wheel presses every frame. Send one detent, not a held key.
    def notch(key):
        down(key,True)
        try:
            yield 0
        finally:
            down(key,False)
        yield from play_time(.24)
    yield from notch('MouseScrollDown')
    verify_lock('Wheel down switches right with flick disabled',2)
    yield from notch('MouseScrollUp')
    verify_lock('Wheel up returns to center',0)
    yield from tap('MiddleMouseButton',.04)
    yield from tap('O')
    yield from tap('Up',.05)
    yield from tap('Right',.05)
    yield from tap('Enter')
    trio=yield from reset()
    arrange([(-205,0),(-195,166),(-195,-166)])
    yield from stage.until(lambda:prop('LabAlert')=='Chase',1.1)
    yield from tap('MiddleMouseButton',.015)
    yield from flick(2,1,pause=.015)
    verify_lock('Small drift ignored',0)
    yield from flick(8,39,pause=.03)
    verify_lock('Vertical motion ignored',0)
    yield from flick(28,n=2,pause=.12)
    verify_lock('Small horizontal nudge stays on center',0)
    yield from flick(10,n=24,pause=.045)
    verify_lock('Long slow drift never builds into a swipe',0)

    trio=yield from reset()
    arrange([(-205,0),(-195,166),(-195,-166)])
    yield from stage.until(lambda:prop('LabAlert')=='Chase',1.1)
    yield from tap('MiddleMouseButton',.015)
    turns=yield from flick(66,n=4)
    verify_lock('Right flick selects right guard',2)
    steps=[b-a for a,b in zip(turns,turns[1:])]
    check('Camera accelerates and brakes over the short arc across 180',
          turns[-1]>25 and sum(d>.3 for d in steps)>=7 and min(steps)>-1.5
          and max(steps)<turns[-1]*.22 and max(steps)>steps[-1]+2,turns)
    yield from flick(-78,0,7)
    verify_lock('Sustained left flick only advances one',0)
    yield from flick(-150,n=2)
    verify_lock('Left flick selects left guard',1)
    yield from tap('MiddleMouseButton',.04)
    check('Middle button still unlocks',not pc.is_look_input_ignored(),state())

    # Lateral guards can be outside the former 350 cm limit. A change of
    # direction should register even without waiting for the mouse to settle.
    trio=yield from reset()
    arrange([(-245,0),(-300,290),(-295,-305)])
    yield from stage.until(lambda:prop('LabAlert')=='Chase',1.1)
    yield from play_time(.63)
    arrange([(-245,0),(-300,290),(-295,-305)])
    yield from tap('MiddleMouseButton',.015)
    verify_lock('Hard lock on center before wider switch',0)
    check('Switch crosses former limit',ranges()[2]>370,ranges())
    yield from flick(165,n=2)
    verify_lock('One short flick reaches a far wing',2)
    yield from flick(-165,n=2)
    verify_lock('Reversing direction returns to center',0)
    # Reverse while the camera is moving. Neither gesture can snap it.
    out=yield from flick(155,n=2,pause=.055)
    back=yield from flick(-155,n=2)
    verify_lock('Reverse during the turn returns to center',0)
    check('Mid-turn reversal uses current heading',3<out[-1]<40 and
          max(abs(b-a) for a,b in zip(back,back[1:]))<10,[out,back])
    # Reset the marks after the wide turns. Both wings must be on screen
    # at punch contact for a flick to have a valid destination.
    arrange([(-154,0),(-215,132),(-215,-132)])
    yield from play_time(.04)
    yield from tap('LeftMouseButton',.012)
    yield from flick(-158,n=2,pause=.36)
    verify_lock('Flick during a punch waits for contact',1)
    yield from flick(-158,n=2)
    verify_lock('No guard further left keeps the lock',1)
    # A fresh group keeps this test separate from the next heavy impact.
    trio=yield from reset()
    arrange([(-205,0),(-195,166),(-195,-166)])
    yield from stage.until(lambda:prop('LabAlert')=='Chase',1.1)
    yield from tap('MiddleMouseButton',.015)
    partial=yield from flick(164,n=2,pause=.045)
    check('Unlock probe starts partway through a turn',4<partial[-1]<30,partial)
    def unlock_frame():
        return [round(pc.get_control_rotation().yaw%360-180,2),pc.is_look_input_ignored(),
                round(pc.get_input_mouse_delta()[0],2)]
    frames=[unlock_frame()]
    down('MiddleMouseButton',True)
    try:
        for _ in range(5):
            yield 0
            frames.append(unlock_frame())
    finally:
        down('MiddleMouseButton',False)
    yield from play_time(.2)
    frames.append(unlock_frame())
    released=[angle for angle,locked,_ in frames if not locked]
    check('Unlock stops the turn immediately',len(released)>=3 and 4<released[0]<35 and
          max(released)-min(released)<.2,frames)

    # Finish the focused guard at low health and verify lock transfer.
    stage.d.set_editor_property('LabFinishDrill',1)
    stage.d.set_editor_property('LabAttackDrill',2)
    trio=yield from reset()
    # Keep live wings outside strike range through the fifth punch and E.
    arrange([(-112,0),(-690,280),(-700,-305)])
    yield from stage.until(lambda:prop('LabAlert')=='Chase',1.1)
    yield from tap('MiddleMouseButton',.01)
    impacts=[]
    # The short punch pushes the target back 60 cm. A hit from a wing
    # can put it beyond reach. Follow on foot with the lock still held.
    try:
        for i in range(9):
            down('W',0<hp()<=20 and ranges()[0]>115)
            yield from tap('LeftMouseButton',.29)
            impacts.append([hp(),ranges(),pc.is_look_input_ignored(),prop('LabStance')])
            # First stun replenishes a temporary 50 HP pool before the E prompt.
            if hp()==50:
                down('W',False)
                victim=trio[0].get_actor_location()
                stage.pos(victim.x+112,victim.y)
                yield from play_time(.10)
                check('Low health keeps the lock until E',not downed(trio[0]) and
                      pc.is_look_input_ignored() and 'Finish' in prop('PromptText'),state())
                yield from tap('E',.10)
                check('E starts the front finish',prop('LabStance')=='TAKEDOWN',state())
                yield from play_time(2.35)
                break
    finally:
        down('W',False)
    stage.report['knockout']=impacts
    check('Maintain focus until impact',all(row[2] for row in impacts),impacts)
    check('E finish transfers to a living opponent',downed(trio[0]) and hp()==100 and
          sum(downed(a) for a in trio)==1 and pc.is_look_input_ignored() and
          not pc.is_move_input_ignored(),[state(),ranges()])
    yield from tap('MiddleMouseButton',.025)
    check('Single toggle after a KO restores free look',not pc.is_look_input_ignored(),state())

    # Pin the test marks only in this drill. Isolate the three attack clocks from pushback.
    stage.d.set_editor_property('LabAttackDrill',6)
    trio=yield from reset()
    arrange([(-112,0),(-52,100),(-52,-100)])

    def warned(actor):
        return any(c.get_editor_property('intensity')>.1 for c in actor.get_components_by_class(u.PointLightComponent)
                   if c.get_editor_property('light_color').r>c.get_editor_property('light_color').b)

    turns=[]
    start=clock()
    overlap=False
    while clock()-start<7 and len(turns)<3:
        stage.pos(3100,-775)
        active=[i for i,a in enumerate(trio) if warned(a)]
        if len(active)>1:
            overlap=True
        if active and (not turns or turns[-1]!=active[0]):
            turns.append(active[0])
        yield 0
    check('Three distinct red windups do not overlap',not overlap and turns==[0,1,2],turns)
    check('Two red hits before the third windup',prop('Health')==44 and prop('LabDamageEnabled'),state())
    stage.d.set_editor_property('LabAttackDrill',2)
    trio=yield from reset()
    victim=trio[1]
    p=victim.get_actor_location()
    stage.pos(p.x+112,p.y)
    aim(victim)
    yield from stage.until(lambda:prop('LabAlert')=='Chase',2)
    yield from play_time(.325)
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    down('LeftControl',True)
    try:
        yield from stage.until(lambda:prop('LabStance')=='PERFECT',.28)
    finally:
        down('LeftControl',False)
    check('Side guard earns perfect dodge',prop('LabStance')=='PERFECT' and .19<rate()<.21,state())
    aim(trio[0])
    yield from play_time(.025)
    yield from tap('E',.01)
    check('Perfect dodge cannot bypass health',hp()==100 and .19<rate()<.21,state())
    yield from tap('LeftMouseButton',.58)
    check('Only the dodged guard receives the slap',hp()==60 and not any(downed(a) for a in trio)
          and rate()==1 and not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),state())
    # Place the other guard during contact stop. Both can then move,
    # so check the actual closest approach and not a static obstacle.
    trio=yield from reset()
    arrange([(-112,0),(-620,240),(-690,-320)])
    yield from stage.until(lambda:prop('LabAlert')=='Chase',2)
    for _ in range(3):
        yield from tap('LeftMouseButton',.31)
    yield from tap('LeftMouseButton',.08)
    yield from stage.until(lambda:hp()==20,.35)
    origin=trio[0].get_actor_location()
    trio[1].set_actor_location_and_rotation(origin-u.Vector(118,0,0),u.Rotator(yaw=-90),False,True)
    clearance=118
    for _ in range(33):
        pos=trio[0].get_actor_location()
        clearance=min(clearance,(pos-trio[1].get_actor_location()).length())
        yield 0
    travel=origin.x-pos.x
    check('Short punch stops short of another guard',hp()==20 and -.01<=travel<26 and 92.99<=clearance<98.01,
          [round(travel,2),round(clearance,2),state()])
    # The recovery clock belongs to the guard, even while the player
    # watches somebody else. Restore real squad decisions before he rises.
    trio=yield from reset()
    victim=trio[1]
    p=victim.get_actor_location()
    stage.pos(p.x+112,p.y)
    aim(victim)
    yield from stage.until(lambda:prop('LabAlert')=='Chase',2)
    for _ in range(4):
        yield from tap('LeftMouseButton',.31)
    yield from play_time(.45)
    landed=victim.get_actor_location()
    stage.pos(landed.x+112,landed.y)
    aim(victim)
    yield from play_time(.05)
    yield from tap('LeftMouseButton',.95)
    check('Low guard offers a timed E',hp()==50 and '[E]  Finish' in prop('PromptText'),state())
    stage.d.set_editor_property('LabAttackDrill',0)
    aim(trio[0])
    yield from play_time(.20)
    check('Dizzy teammate yields role off focus',hp()==100 and 1 not in roles()
          and mesh(victim).get_socket_location('head').z-p.z>145,[state(),roles()])
    # The two active guards can otherwise kill the stationary observer
    # and replace the very squad whose recovery clock we are measuring.
    same_life=attempt()
    stage.d.set_editor_property('LabDamageEnabled',False)
    try:
        yield from stage.until(lambda:1 in roles(),8.2)
    finally:
        stage.d.set_editor_property('LabDamageEnabled',True)
    check('Recovery tested on the original life',attempt()==same_life and prop('LabDamageEnabled'),state())
    check('Recovered teammate rejoins formation',not downed(victim)
          and mesh(victim).get_socket_location('head').z-p.z>145,[state(),roles()])
    aim(victim)
    yield from play_time(.10)
    check('Recovered target has 25 HP and loses E',hp()==25 and 'Finish' not in prop('PromptText'),state())

    trio=yield from reset()
    first,second,third=trio
    here=first.get_actor_location()+u.Vector(112,0,0)
    stage.pos(here.x,here.y)
    aim(first)
    yield from stage.until(lambda:prop('LabAlert')=='Chase',2)
    yield from tap('MiddleMouseButton',.04)
    check('Front target locked',pc.is_look_input_ignored(),state())
    yield from tap('LeftMouseButton',.25)
    check('Only first takes jab',hp()==86,state())
    yield from tap('MiddleMouseButton',.03)
    check('Manual unlock',not pc.is_look_input_ignored(),state())
    aim(second)
    yield from play_time(.07)
    check('Looking at second shows untouched health',hp()==100,state())
    aim(first)
    yield from play_time(.07)
    check('Original guard keeps damage',hp()==86,state())

    trio=yield from reset()
    victim=trio[1]
    yield from tap('C',.25)
    spot=victim.get_actor_location()-victim.get_actor_right_vector()*100
    stage.pos(spot.x,spot.y,pawn.get_actor_location().z)
    aim(victim,121)
    yield from play_time(.11)
    check('Rear prompt selects a side guard','Silent takedown' in prop('PromptText'),state())
    yield from tap('F',1.25)
    check('Rear takedown disables one guard',downed(victim) and sum(downed(a) for a in trio)==1
          and not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),state())
    stage.pos(218,0)
    yield from stage.until(lambda:victim not in guards(),6.5)
    check('Only the fallen guard respawns',len(guards())==3 and trio[0] in guards() and trio[2] in guards()
          and all(not downed(a) for a in guards()),state())

    trio=yield from reset()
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
    down('RightMouseButton',True)
    try:
        yield from play_time(.33)
        for index in (2,1):
            a=trio[index]
            if index==2:
                arrange([(-174,254),(-129,-168),(-140,0)])
                yield from stage.until(lambda:roles()==(2,1,0),1.3)
            else:
                behind=a.get_actor_location()-a.get_actor_right_vector()*265
                stage.pos(behind.x,behind.y)
            for _ in range(9):
                stage.look(mesh(a).get_socket_location('head')+u.Vector(0,0,5))
                yield 0
            yield from tap('LeftMouseButton',.24)
            check('HUSH targets guard '+str(index),downed(a) and not downed(trio[0]),state())
            if index==2:
                check('Fallen lead is replaced by wing and reserve fills the vacant wing',
                      roles()==(1,0,-1),[roles(),ranges()])
    finally:
        down('RightMouseButton',False)
    check('Two fallen guards, one still standing',sum(downed(a) for a in trio)==2 and prop('Ammo')==1,state())
    a=trio[0]
    p=a.get_actor_location()+a.get_actor_right_vector()*180
    stage.pos(p.x,p.y)
    aim(a)
    yield from stage.until(lambda:roles()==(0,-1,-1),2)
    check('Last fighter owns only the lead role',roles()==(0,-1,-1),roles())
    current=attempt()
    fresh=yield from reset()
    check('Retry clears every formation assignment',roles()==(-1,-1,-1),roles())
    check('Retry destroys old actors and restores inputs',attempt()==current+1 and
          not any(a in fresh for a in trio) and not pc.is_look_input_ignored() and not pc.is_move_input_ignored()
          and prop('Health')==100 and u.GameplayStatics.get_global_time_dilation(stage.w)==1,state())


if __name__=='__main__':
    stage.run=run
    stage.start()
