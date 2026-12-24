"""Fixed warm-up robot on the isolated melee apron. No combat shortcuts."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import stage, prop, check, down, tap, play_time, shot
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
    for i in range(8):
        yield from tap('LeftMouseButton',0)
        yield from stage.until(lambda:flash.intensity>0,.44)
        check('Immobile with contact '+str(i+1),fixed() and prop('LabSentryHealth')==100,
              [flash.intensity,prop('LabStance')])
        check('Warm-up form '+str(i+1),prop('LabStance')==
              ('L JAB','R CROSS','L HOOK','R DRIVE')[i%4],prop('LabStance'))
        if i<4: yield from shot('contact-'+str(i+1))
        yield from play_time(.58 if i%4==3 else .24)
    down('LeftMouseButton',True)
    try:
        yield from play_time(.52)
    finally:
        down('LeftMouseButton',False)
    yield from stage.until(lambda:flash.intensity>0,.3)
    check('Heavy connects without displacement',fixed() and prop('LabStance')=='HEAVY',prop('LabStance'))
    yield from play_time(1.1)
    check('No pursuit, retaliation, knockdown or activation',fixed() and flash.intensity==0 and
          all((g.get_actor_location()-mark).length()<1 for g,mark in team.items()) and
          prop('LabAlert')!='Chase' and prop('Health')==100 and prop('LabSentryHealth')==100,str(here()))
    yield from shot('after')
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
