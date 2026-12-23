"""Fixed-start rendered PIE checks for Motion Lab striking ranges and fist arcs."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage, prop, tap, down, solo_drill, play_time, shot, check
from build_lab_flows import FOLDER, FPS, PLAIN, flow_name, plans, pose, world

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabReachPIE'
stage.report['input']='UE key events, fixed start distances, loaded sequences and rendered guard positions.'


def animation_checks():
    for route in [PLAIN]+[r for r in plans() if r[0]=='Jab']:
        clip=u.load_asset(FOLDER+'/'+flow_name(route))
        sample=pose(clip,36/FPS)
        elbow,wrist,knuckle=[world(sample,b).translation for b in ('lowerarm_l','hand_l','middle_01_l')]
        check('Fist leads elbow at contact '+flow_name(route),
              knuckle.y>wrist.y+6 and wrist.y>elbow.y+20 and abs(knuckle.x)<13,
              [round(v.y,2) for v in (elbow,wrist,knuckle)])
    for name,z in (('Standing',164),('Crouched',106)):
        clip=u.load_asset(FOLDER+'/AS_Lab'+name+'Jab')
        for side,f in (('l',36),('r',96)):
            sample=pose(clip,f/FPS)
            elbow,wrist,fist=[world(sample,b+'_'+side).translation for b in ('lowerarm','hand','middle_01')]
            check(name+' fist leads at eye height '+side,
                  fist.y>wrist.y+6 and wrist.y>elbow.y+20 and abs(fist.x)<13 and abs(fist.z-z)<6,
                  [round(v.y,1) for v in (elbow,wrist,fist)]+[round(fist.z,1)])
    drive=u.load_asset(FOLDER+'/AS_LabBlueClash')
    load,hit,catch=[pose(drive,f/FPS) for f in (26,36,60)]
    wrist=lambda p:world(p,'hand_r').translation
    check('Right fist drives forward',wrist(hit).y>wrist(load).y+48 and
          wrist(hit).y>world(hit,'hand_l').translation.y+20,[str(wrist(load)),str(wrist(hit))])
    check('Contact and catch share the same pose',all(
          (world(hit,b).translation-world(catch,b).translation).length()<1
          for b in ('hand_r','middle_01_r','lowerarm_r','head')),str(wrist(catch)))


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    animation_checks()
    yield from solo_drill()
    post=sentry().get_actor_location()
    hp=lambda:prop('LabSentryHealth')
    gap=lambda:round(stage.p.get_actor_location().x-sentry().get_actor_location().x,1)
    def reset(d,dist):
        stage.d.set_editor_property('LabAttackDrill',d)
        yield from tap('BackSpace',.20)
        stage.pos(post.x+dist,post.y)
        stage.pc.set_control_rotation(u.Rotator(yaw=180 if dist>0 else 0,pitch=-9))
        if dist>0:
            yield from stage.until(lambda:prop('LabAlert')=='Chase',2)

    # The same opponent crosses both sides and the rear of the lens.
    for d,offset in [(2,0),(2,-75),(2,75),(6,0),(6,166)]:
        yield from reset(d,112)
        stage.pc.set_control_rotation(u.Rotator(yaw=180+offset,pitch=-9))
        yield from play_time(.30 if d==2 else .755)
        yield from shot(f'tell-{d}-{offset}')
        check('Telegraph precedes impact '+str((d,offset)),prop('Health')==100,prop('Health'))
        if offset==0:
            yield from play_time(.17)
            yield from shot(f'hurt-{d}')

    for t,label in [(.12,'early'),(.44,'mid'),(.69,'closing'),(.76,'perfect'),(.84,'release')]:
        yield from reset(6,112)
        yield from play_time(t)
        yield from shot('timing-'+label)
        check('Red timing '+label,prop('Health')==100 and prop('LabAlert')=='Chase',prop('Health'))
    # A retreat after commitment tests contact range independently of step-in.
    for dist,health in ((164,72),(177,100)):
        yield from reset(6,118)
        yield from play_time(.53)
        mark=sentry().get_actor_location()
        stage.pos(mark.x+dist,mark.y)
        before=gap()
        yield from play_time(.47)
        check('Strike boundary '+str(dist),abs(before-dist)<1 and prop('Health')==health,
              [before,gap(),prop('Health')])
    # Strike the stationary guard from behind to isolate the reach from his step-in.
    for dist,hp_after in [(142,82),(153,82),(169,82),(176,82),(184,82),(189,100)]:
        yield from reset(2,-dist)
        yield from tap('LeftMouseButton',.11)
        check('Player jab at '+str(dist),hp()==hp_after,[gap(),hp()])
    yield from reset(2,-184)
    down('LeftMouseButton',True)
    try:
        yield from play_time(.47)
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.18)
    check('Charged fist at 184',hp()==68,[gap(),hp()])
    yield from reset(2,-169)
    shutter=prop('TutorialGate')
    saved=shutter.get_actor_transform()
    try:
        shutter.set_actor_location(post+u.Vector(-65,0,195),False,True)
        yield from tap('LeftMouseButton',.14)
        check('Longer fist still stops at cover',hp()==100,hp())
    finally:
        shutter.set_actor_transform(saved,False,True)
    # Commit from a stationary start, then reposition. A lunge from 196
    # would already have closed to normal jab range before the fist lands.
    for dist,expected in ((196,82),(207,100)):
        yield from reset(3,118)
        yield from play_time(.07)
        mark=sentry().get_actor_location()
        stage.pos(mark.x+dist,mark.y)
        yield from tap('LeftMouseButton',0)
        before=gap()
        if expected<100:
            yield from stage.until(lambda:hp()<100,.15)
        else:
            yield from play_time(.13)
        # Measure on contact, relative to the actual fighter rather than its spawn mark.
        check('Interrupt boundary '+str(dist),abs(before-dist)<1 and
              (186<gap()<202 if expected<100 else gap()>=202) and hp()==expected and prop('Health')==100,
              [before,gap(),hp()])

    for d,dist in [(2,112),(6,112),(6,82),(2,185),(6,225),(2,215),(6,258)]:
        yield from reset(d,dist)
        m=sentry().skeletal_mesh_component
        first=gap()
        ready=36
        samples=[]
        for f in ([24,32,36] if d==2 else [12,24,30,36,43]):
            yield from stage.until(lambda:m.get_position()*FPS>=f-.8,2)
            samples.append([f,gap()])
            if dist<=112:
                yield from shot(f'attack-{d}-{dist}-{f}')
        yield from play_time(.12)
        tag=f'{d} from {dist} cm'
        check('First beat connects '+tag,prop('Health')==(82 if d==2 else 72),[prop('Health'),samples])
        impact=next(g for f,g in samples if f==ready or f==ready-1)
        check('Step fits the strike '+tag,abs(first-dist)<4 and 108<=impact<=134,[first,impact])
    # Trap the guard with the existing shutter to leave no room for a full swing.
    yield from reset(6,82)
    shutter=prop('TutorialGate')
    saved=shutter.get_actor_transform()
    try:
        shutter.set_actor_location(post+u.Vector(-72,0,195),False,True)
        m=sentry().skeletal_mesh_component
        # Snapshot the strike plane before the heavy hit launches the player.
        strike_x=stage.p.get_actor_location().x
        yield from stage.until(lambda:prop('Health')<100,1.2)
        distance=strike_x-sentry().get_actor_location().x
        frame=m.get_position()*FPS
        yield 0  # let the skeletal component evaluate the contact pose
        depth=strike_x-m.get_socket_location('middle_01_r').x
        check('Wall shortens drive before contact',distance<92 and 34<=frame<36 and 14<depth<37,
              [round(n,1) for n in (distance,frame,depth)])
        yield from shot('wall-release')
        yield from play_time(.15)
        check('Short drive applies one hit',prop('Health')==72,prop('Health'))
    finally:
        shutter.set_actor_transform(saved,False,True)
    # Once committed, a step cannot home in on a retreating player.
    yield from reset(6,225)
    yield from play_time(.3)
    stage.pos(post.x+315,post.y)
    yield from play_time(.73)
    check('Retreat makes a long red attack miss',prop('Health')==100 and gap()>180,[gap(),prop('Health')])


if __name__=='__main__':
    stage.run=run
    stage.start()
