"""Fixed warm-up robot on the isolated melee apron. No combat shortcuts."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import stage, prop, check, down, tap, play_time, shot, first_person_arms
from validate_lab_squad import guards

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabDummyPIE'
stage.report['input']='UE keys from spawn, controlled facing, skeletal and impact samples.'


def bags():
    return [a for a in u.GameplayStatics.get_all_actors_of_class(stage.w,u.SkeletalMeshActor)
            if a.get_owner()==stage.d and a.actor_has_tag('OFFAIR_PRACTICE_BAG')]


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_Melee_Arena')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from play_time(.30)
    here=stage.p.get_actor_location
    check('One practice body outside the squad',len(bags())==1 and len(guards())==5,[len(bags()),len(guards())])
    bag,=bags()
    mesh=bag.skeletal_mesh_component
    flash=bag.get_component_by_class(u.PointLightComponent)
    start=bag.get_actor_location()
    pose={b:mesh.get_socket_location(b) for b in ('head','hand_l','hand_r','spine_05','foot_r')}
    team={g:g.get_actor_location() for g in guards()}
    def fixed():
        return (bag.get_actor_location()-start).length()<.1 and all(
            (mesh.get_socket_location(k)-v).length()<.1 for k,v in pose.items())
    def look(yaw=90):
        stage.pc.set_control_rotation(u.Rotator(yaw=yaw,pitch=-9))
    check('On right before stripe',start.x<0 and start.y>200 and abs(here().x-start.x)<5,str(start))
    yield from shot('spawn')
    look()
    yield from tap('LeftMouseButton',.13)
    check('Out of reach stays dark',flash.intensity==0,flash.intensity)
    yield from play_time(.7)
    look(0)
    down('D',True)
    try:
        yield from stage.until(lambda:here().y>111,1.5)
    finally:
        down('D',False)
    look()
    yield from play_time(.38)
    check('Strafe reaches warm-up without aggro',here().x<0 and prop('LabStance')=='READY' and
          prop('LabAlert')!='Chase',[str(here()),prop('LabStance'),prop('LabAlert')])
    yield from shot('ready')
    yield from tap('E')
    yield from tap('MiddleMouseButton')
    check('No takedown or lock',not stage.pc.is_look_input_ignored() and
          not stage.pc.is_move_input_ignored() and fixed(),prop('LabStance'))
    look(-90)
    yield from tap('LeftMouseButton',.13)
    check('Punching away misses',flash.intensity==0,flash.intensity)
    yield from play_time(.72)
    look()
    yield from play_time(.2)
    arms=first_person_arms(stage.p)
    lens=stage.p.get_component_by_class(u.CameraComponent)
    punches=[]
    for i in range(12):
        yield from tap('LeftMouseButton',0)
        yield from stage.until(lambda:flash.intensity>0,.44)
        check('Immobile with contact '+str(i+1),fixed() and prop('LabSentryHealth')==100,
              [flash.intensity,prop('LabStance')])
        move=prop('LabStance')
        punches.append(move)
        side='l' if i%2==0 else 'r'
        def bone(b):
            return arms.get_bone_location_by_name(b+'_'+side,u.BoneSpaces.WORLD_SPACE)
        axis=bone('hand')-bone('lowerarm')
        palm=bone('middle_01')-bone('hand')
        f,r,h=[axis.dot(v)/axis.length() for v in (lens.get_forward_vector(),lens.get_right_vector(),lens.get_up_vector())]
        inward=r if side=='l' else -r
        edge=bone('index_01')-bone('pinky_01')
        roll=edge.dot(lens.get_up_vector())/edge.length()
        shape=h>.49 and inward>.31 if move.endswith('HOOK') else (
            inward>.79 and h<.22 if move.endswith('SWING') else f>.82)
        check('Warm-up form '+str(i+1),move.startswith(side.upper()+' ') and shape and
              axis.dot(palm)>.95*axis.length()*palm.length() and abs(roll)<.38,[move,f,r,h,roll])
        if i<4: yield from shot('contact-'+str(i+1))
        yield from play_time(.58 if i%4==3 else .24)
    check('Every string starts with a jab and ends with a heavy cross',
          punches[::4]==['L JAB']*3 and punches[3::4]==['R DRIVE']*3,punches)
    check('Three combinations cover all middle punches without repeats',
          set(punches[1::4])=={'R CROSS','R HOOK','R SWING'} and
          set(punches[2::4])=={'L JAB','L HOOK','L SWING'} and
          all(a[2:]!=b[2:] for a,b in zip(punches[1::4],punches[2::4])),punches)
    clock=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    started=clock()
    down('LeftMouseButton',True)
    try:
        yield from play_time(.24)
        yield from shot('slap-open')
        yield from stage.until(lambda:clock()-started>=.46,.30)
        check('Hand is still winding up',prop('LabStance')=='CHARGING',prop('LabStance'))
        def palm_height():
            return (arms.get_bone_location_by_name('hand_r',u.BoneSpaces.WORLD_SPACE)
                    -lens.get_world_location()).dot(lens.get_up_vector())
        # Sample the dip around 87.5% of the hold. Screenshot latency
        # must not dictate which frame of the snap we measure.
        heights=[]
        while clock()-started<.57:
            heights.append(palm_height())
            yield 0
        dip=min(heights)
        yield from shot('slap-gather')
        yield from play_time(.18)
        check('Visible snap up marks full charge',palm_height()-dip>1.1,[dip,palm_height()])
        check('Slap can wait in the loaded stance',prop('LabStance')=='CHARGED'
              and fixed() and flash.intensity==0,prop('LabStance'))
        yield from shot('slap-loaded')
        def wrist_z(side):
            return (arms.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)
                    -lens.get_world_location()).dot(lens.get_up_vector())
        hold=[]
        for _ in range(20):
            yield 0
            hold.append((wrist_z('l'),wrist_z('r'),lens.get_world_location().z))
        left,right,view=zip(*hold)
        span=lambda s:max(s)-min(s)
        check('Charged slap trembles only in the raised hand',max(left)<-21 and min(right)>-4
              and .42<span(right)<1.8 and span(left)<.12 and span(view)<.4,
              [max(left),min(right),span(right),span(left),span(view)])
    finally:
        down('LeftMouseButton',False)
    yield from stage.until(lambda:flash.intensity>0,.3)
    check('Heavy connects without displacement',fixed() and prop('LabStance')=='HEAVY',prop('LabStance'))
    yield from shot('slap-contact')
    left_track=[wrist_z('l')]
    yield from play_time(.14)
    yield from shot('slap-through')
    while prop('LabStance')=='HEAVY' and len(left_track)<45:
        left_track.append(wrist_z('l'))
        yield 0
    check('No off-hand pop through sweep and recovery',len(left_track)>12 and max(left_track)<-22,
          [len(left_track),min(left_track),max(left_track)])
    yield from play_time(.6)
    check('Lead hand returns to guard after recovery',wrist_z('l')>-18,wrist_z('l'))
    check('No pursuit, retaliation, knockdown or activation',fixed() and flash.intensity==0 and
          all((g.get_actor_location()-mark).length()<1 for g,mark in team.items()) and
          prop('LabAlert')!='Chase' and prop('Health')==100 and prop('LabSentryHealth')==100,str(here()))
    yield from shot('after')
    # Recovery starts at contact. Both actors freeze for .115 s on a solid hit.
    stance=lambda:prop('LabStance')
    def release_palm():
        down('LeftMouseButton',True)
        try:
            yield from stage.until(lambda:stance()=='CHARGED',.74)
        finally:
            down('LeftMouseButton',False)
        yield from stage.until(lambda:stance()=='HEAVY',.08)

    yield from release_palm()
    released=clock()
    yield from stage.until(lambda:stance()!='HEAVY',.83)
    check('Unchained contact plus pause and full recovery',.67<=clock()-released<=.74,clock()-released)

    # Begin the next hold while the jab is still retracting. A fresh tap
    # during palm hit-stop must queue one jab, not a second palm.
    yield from tap('LeftMouseButton',.08)
    check('Lead jab hits before a buffered charge',flash.intensity>0 and stance()=='L JAB',stance())
    down('LeftMouseButton',True)
    try:
        yield from stage.until(lambda:stance()=='CHARGED',.95)
        check('Light chains into held heavy',fixed() and flash.intensity==0,stance())
    finally:
        down('LeftMouseButton',False)
    yield from stage.until(lambda:flash.intensity>0,.22)
    at=clock()
    yield from tap('LeftMouseButton',0)
    yield from stage.until(lambda:stance()=='L JAB',.41)
    check('Early jab only on contact',.31<clock()-at<.43,clock()-at)
    yield from stage.until(lambda:flash.intensity>0,.16)
    check('Jab connects before normal palm recovery ends',clock()-at<.54,clock()-at)
    yield from shot('slap-link')
    yield from play_time(.39)
    check('Single click ends after one jab',stance()=='READY' and flash.intensity==0,stance())

    look(-90)
    yield from release_palm()
    released=clock()
    yield from play_time(.22)
    yield from tap('LeftMouseButton',0)
    left_miss=[]
    while stance()=='HEAVY' and clock()-released<1:
        left_miss.append(wrist_z('l'))
        yield 0
    check('Off hand stays down even on a miss',len(left_miss)>20 and max(left_miss)<-22,max(left_miss))
    check('Miss pays full recovery even when tapped',.86<clock()-released<.93 and
          stance()!='L JAB' and flash.intensity==0,[clock()-released,stance()])
    yield from play_time(.15)
    check('No stored jab after a miss',stance()!='L JAB',stance())

    yield from tap('BackSpace',.32)
    check('Retry replaces the target once',not u.SystemLibrary.is_valid(bag) and
          len(bags())==1 and len(guards())==5,[len(bags()),len(guards())])
    down('W',True)
    try:
        yield from stage.until(lambda:here().x>0,1.5)
    finally:
        down('W',False)
    yield from play_time(.12)
    check('Entry clears dummy and keeps all five fighters',not bags() and len(guards())==5 and
          prop('LabAlert')=='Chase',[len(bags()),len(guards()),prop('LabAlert')])
    yield from tap('BackSpace',.25)
    check('Warm-up returns on retry',len(bags())==1 and len(guards())==5 and here().x<0,str(here()))


if __name__=='__main__':
    stage.run=run
    stage.start()
