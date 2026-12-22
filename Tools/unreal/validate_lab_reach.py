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
    for name in ('AS_LabOverheadDrive','AS_LabOverheadShort'):
        check_helmet(name)


def check_helmet(name):
    clip=u.load_asset(FOLDER+'/'+name)
    closest=1000
    for frame in range(90):
        sample=pose(clip,frame/FPS)
        # Bone-segment clearance to a helmet reference, not an exact mesh intersection test.
        helmet=world(sample,'head').translation+u.Vector(0,4,9)
        for side in 'lr':
            a=world(sample,'lowerarm_'+side).translation
            ray=world(sample,'hand_'+side).translation-a
            t=max(0,min(1,ray.dot(helmet-a)/ray.dot(ray)))
            closest=min(closest,(a+ray*t-helmet).length())
    check('Clasp clears the helmet reference on lift and downswing '+name,closest>16,round(closest,2))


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

    # Strike the stationary guard from behind to isolate the reach from his step-in.
    for dist,hp_after in [(142,82),(153,100)]:
        yield from reset(2,-dist)
        yield from tap('LeftMouseButton',.11)
        check('Player jab at '+str(dist),hp()==hp_after,[gap(),hp()])
    yield from reset(2,-142)
    down('LeftMouseButton',True)
    try:
        yield from play_time(.47)
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.18)
    check('Charged fist at 142',hp()==68,[gap(),hp()])
    yield from reset(2,-142)
    shutter=prop('TutorialGate')
    saved=shutter.get_actor_transform()
    try:
        shutter.set_actor_location(post+u.Vector(-65,0,195),False,True)
        yield from tap('LeftMouseButton',.14)
        check('Longer fist still stops at cover',hp()==100,hp())
    finally:
        shutter.set_actor_transform(saved,False,True)
    yield from reset(3,158)
    yield from tap('LeftMouseButton',.16)
    check('Extended interrupt at 158',hp()==82 and prop('Health')==100,[gap(),hp()])

    for d,dist in [(2,112),(6,112),(6,82),(2,185),(6,225)]:
        yield from reset(d,dist)
        m=sentry().skeletal_mesh_component
        first=gap()
        ready=36 if d==2 else 54
        samples=[]
        for f in ([24,32,36] if d==2 else [24,40,47,53,68]):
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
        yield from stage.until(lambda:m.get_position()*FPS>=52,2)
        depth=stage.p.get_actor_location().x-m.get_socket_location('middle_01_r').x
        check('Wall forces short hammer before contact',gap()<92 and 14<depth<37,[gap(),round(depth,1)])
        yield from shot('wall-release')
        yield from play_time(.15)
        check('Short hammer applies one hit',prop('Health')==72,prop('Health'))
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
