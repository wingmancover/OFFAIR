"""Isolated ring. Real dodge, grab and restart inputs, controlled opponent marks."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import stage,prop,check,tap,down,play_time,shot,first_person_arms
from validate_lab_squad import guards

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabFinishesPIE'
stage.OUT.mkdir(exist_ok=True)
stage.report['input']='UE input events in the arena. Staged distances and move selection. No calls to finish handlers.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_Melee_Arena')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pc=stage.pc
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    mode=lambda:prop('LabStance')
    state=lambda:[mode(),prop('LabSentryHealth'),prop('PromptText'),rate(),pc.is_move_input_ignored(),pc.is_look_input_ignored()]
    mesh=lambda actor:actor.skeletal_mesh_component
    fallen=lambda actor:mesh(actor).is_simulating_physics('pelvis')
    lens=stage.p.get_component_by_class(u.CameraComponent)
    marks=[g.get_actor_location() for g in prop('GuardSpawnPoints')]
    def fresh():
        return [min(guards(),key=lambda g:(g.get_actor_location()-p).length()) for p in marks]

    def arrange(i,back=False,gap=112):
        y=(i-2)*213
        stage.pos(360,y)
        pc.set_control_rotation(u.Rotator(yaw=0,pitch=-9))
        for j,actor in enumerate(team[i:],i):
            x,side=(360+gap,y) if j==i else (1230,(j-2)*215)
            angle=-90 if j==i and back else 90
            actor.set_actor_location_and_rotation(u.Vector(x,side,marks[0].z),u.Rotator(yaw=angle),False,True)

    def sample(actor,name,frame,bone,suffix=''):
        m=mesh(actor)
        yield from stage.until(lambda:m.get_position()*60>=frame-.5,1.25)
        at=m.get_position()
        expected=u.load_asset('/Game/OFFAIR/MotionLab/AS_LabFinish'+name)
        pose=expected.get_anim_pose_at_time(at,u.AnimPoseEvaluationOptions())
        errors=[]
        for joint in ('head','hand_l','hand_r'):
            ref=pose.get_bone_pose(joint,u.AnimPoseSpaces.WORLD).translation
            pos=u.MathLibrary.transform_location(actor.get_actor_transform(),ref)
            errors.append(round((pos-m.get_socket_location(joint)).length(),2))
        arms=first_person_arms(stage.p)
        point=arms.get_bone_location_by_name(bone,u.BoneSpaces.WORLD_SPACE)-lens.get_world_location()
        visible=[round(point.dot(axis),2) for axis in (lens.get_forward_vector(),lens.get_right_vector(),lens.get_up_vector())]
        check(name+' paired pose '+str(frame),max(errors)<7 and abs(at*60-frame)<2 and
              visible[0]>15 and max(map(abs,visible[1:]))<visible[0]*.85 and pc.is_move_input_ignored()
              and pc.is_look_input_ignored(),[round(at*60,2),errors,visible,state()])
        yield from shot(name.lower()+'-'+str(frame)+suffix)

    def counter(i,drill,label):
        victim=team[i]
        stage.d.set_editor_property('LabAttackDrill',drill)
        arrange(i)
        yield from play_time(.31 if drill==2 else .78)
        down('LeftControl',True)
        try:
            yield from stage.until(lambda:rate()<.8,.28)
        finally:
            down('LeftControl',False)
        check(label+' perfect window',mode()=='PERFECT' and '[E]  Finish' in prop('PromptText'),state())
        down('E',True)
        try:
            yield from stage.until(lambda:pc.is_move_input_ignored() and mode() in ('CLASH','TAKEDOWN'),.40)
        finally:
            down('E',False)
        check(label+' owns camera and victim',pc.is_look_input_ignored() and rate()==1 and
              prop('LabSentryHealth')==100 and not fallen(victim),state())
        if drill==6:
            yield from stage.until(lambda:mesh(victim).get_position()>=1,.48)
            check(label+' retains knuckle collision',mode()=='CLASH',state())

    def finish(i,label):
        yield from stage.until(lambda:not pc.is_move_input_ignored(),3.)
        yield from play_time(.09)
        check(label+' releases controller and only drops intended guards',
              not pc.is_look_input_ignored() and rate()==1 and
              [j for j,g in enumerate(team) if fallen(g)]==list(range(i+1)),state())

    team=fresh()
    for i,(drill,name) in enumerate(((2,'Chain'),(2,'Lift'),(2,'Crush'),(6,'Clash'),(6,'Drive'))):
        yield from counter(i,drill,name)
        victim=team[i]
        if name=='Lift':
            yield from sample(victim,name,13,'middle_01_l')
            yield from sample(victim,name,29,'middle_01_r')
            yield from sample(victim,name,54,'middle_01_l')
        elif name=='Crush':
            yield from sample(victim,name,24,'lowerarm_r')
            yield from sample(victim,name,57,'middle_01_r')
        elif name=='Drive':
            yield from stage.until(lambda:mesh(victim).get_position()<.2,.6)
            yield from sample(victim,name,18,'middle_01_r')
            yield from sample(victim,name,45,'middle_01_l')
        yield from finish(i,name)
    stage.d.set_editor_property('LabAttackDrill',2)
    yield from tap('BackSpace',.25)
    team=fresh()
    yield from tap('C',.25)
    for i in range(4):
        arrange(i,True,99)
        stage.look(team[i].get_actor_location()+u.Vector(0,0,128))
        yield from play_time(.046)
        check('Rear available '+str(i),'Silent takedown' in prop('PromptText'),state())
        yield from tap('F',.04)
        check('Rear owns input '+str(i),mode()=='TAKEDOWN' and pc.is_move_input_ignored(),state())
        if i==1:
            yield from sample(team[i],'Sweep',27,'middle_01_r')
            yield from sample(team[i],'Sweep',37,'middle_01_l')
        if i==3:
            yield from play_time(.26)
            check('Alive before release',not fallen(team[i]),state())
            break
        yield from finish(i,'Rear '+str(i))
    yield from tap('BackSpace',.30)
    team=fresh()
    check('Cancel before final contact restores five and controls',len(team)==5 and
          not any(fallen(g) for g in team) and not pc.is_move_input_ignored() and
          not pc.is_look_input_ignored() and rate()==1,state())
    yield from counter(0,2,'Restart')
    yield from play_time(.95)
    check('Restart restores the original standing chain',mode()=='TAKEDOWN' and
          mesh(team[0]).get_position()<.2 and not fallen(team[0]),state())
    yield from finish(0,'Restart')

    # Two close low-health executions in a row. A throw ends in ground
    # chain punches, so the next finish should have a different rhythm.
    yield from tap('BackSpace',.25)
    team=fresh()
    for i in range(2):
        arrange(i)
        yield from play_time(.06)
        for _ in range(4):
            yield from tap('LeftMouseButton',.31)
        victim=team[i]
        mark=victim.get_actor_location()
        stage.pos(mark.x-94,mark.y)
        stage.look(mark+u.Vector(0,0,117))
        yield from play_time(.05)
        check('Weak guard '+str(i),prop('LabSentryHealth')==20 and 'Finish' in prop('PromptText'),state())
        yield from tap('E',.06)
        check('Close sequence '+str(i),mode()==('THROW' if i==0 else 'TAKEDOWN') and
              pc.is_move_input_ignored() and not fallen(victim),state())
        if i==1:
            yield from sample(victim,'Lift',29,'middle_01_r','-weak')
        yield from finish(i,'Close '+str(i))
    stage.d.set_editor_property('LabAttackDrill',0)


if __name__=='__main__':
    stage.run=run
    stage.start()
