"""Isolated ring. Real dodge, grab and restart inputs, controlled opponent marks."""
from pathlib import Path
import math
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

    def arrange(i,back=False,gap=112,x0=360):
        y=(i-2)*213
        stage.pos(x0,y)
        pc.set_control_rotation(u.Rotator(yaw=0,pitch=-9))
        for j,actor in enumerate(team[i:],i):
            x,side=(x0+gap,y) if j==i else (1230,(j-2)*215)
            angle=-90 if j==i and back else 90
            actor.set_actor_location_and_rotation(u.Vector(x,side,marks[0].z),u.Rotator(yaw=angle),False,True)

    def sample(actor,name,frame,bone,target=None,suffix=""):
        m=mesh(actor)
        yield from stage.until(lambda:m.get_position()*60>=frame-.5,1.25)
        at=m.get_position()
        clip='InchStrike' if name=='ShortPunch' else name
        expected=u.load_asset('/Game/OFFAIR/MotionLab/AS_LabFinish'+clip)
        pose=expected.get_anim_pose_at_time(at,u.AnimPoseEvaluationOptions())
        errors=[]
        for joint in ('head','hand_l','hand_r'):
            ref=pose.get_bone_pose(joint,u.AnimPoseSpaces.WORLD).translation
            pos=u.MathLibrary.transform_location(actor.get_actor_transform(),ref)
            errors.append(round((pos-m.get_socket_location(joint)).length(),2))
        arms=first_person_arms(stage.p)
        point=arms.get_bone_location_by_name(bone,u.BoneSpaces.WORLD_SPACE)-lens.get_world_location()
        visible=[round(point.dot(axis),2) for axis in (lens.get_forward_vector(),lens.get_right_vector(),lens.get_up_vector())]
        # Reserve space for the cinema bars in the actual 16:9 viewport.
        half=math.tan(math.radians(lens.get_editor_property('first_person_field_of_view')/2))
        check(name+' paired pose '+str(frame),max(errors)<7 and abs(at*60-frame)<2 and
              visible[0]>15 and abs(visible[1])<visible[0]*half*.94
              and abs(visible[2])<visible[0]*half*.51 and pc.is_move_input_ignored()
              and pc.is_look_input_ignored(),[round(at*60,2),errors,visible,state()])
        if target:
            # Compare contact on screen at the two actual fields of view.
            goal=m.get_socket_location(target)-lens.get_world_location()
            scale=math.tan(math.radians(lens.field_of_view/2))/math.tan(math.radians(
                lens.get_editor_property('first_person_field_of_view')/2))
            z=goal.dot(lens.get_forward_vector())
            error=math.hypot(*(visible[k+1]*scale/visible[0]-goal.dot(axis)/z for k,axis in
                               enumerate((lens.get_right_vector(),lens.get_up_vector()))))
            check(name+' contact '+bone+' to '+target,z>0 and error<.15,[frame,round(error,3),visible])
        if name=='ShortPunch' and frame in (18,27,35,38,41):
            def joint(b):
                return arms.get_bone_location_by_name(b+'_r',u.BoneSpaces.WORLD_SPACE)
            span=joint('middle_03')-joint('hand')
            if frame<36:
                # The open hand points into the chest, with the index finger above
                # the little finger. A flat palm against the guard fails both.
                def angle(a,b):
                    cosine=a.dot(b)/max(1.e-6,a.length()*b.length())
                    return round(math.degrees(math.acos(min(1,max(-1,cosine)))),3)
                forearm=joint('hand')-joint('lowerarm')
                line=[angle(forearm,joint('middle_01')-joint('hand'))]
                for digit in ('index','middle','ring','pinky'):
                    root,mid,end=[joint(digit+'_'+n) for n in ('01','02','03')]
                    line.extend((angle(forearm,mid-root),angle(forearm,end-mid)))
                check('Straight wrist and fingers '+str(frame),max(line)<1.0,line)
                shoulders=m.get_socket_location('upperarm_r')-m.get_socket_location('upperarm_l')
                spine=m.get_socket_location('spine_05')-m.get_socket_location('spine_01')
                normal=spine.cross(shoulders)
                delta=angle(forearm,normal)
                check('Blade hand normal to chest '+str(frame),delta<3,delta)
                along=span.dot(lens.get_forward_vector())
                edge=(joint('index_01')-joint('pinky_01')).dot(lens.get_up_vector())
                check('Edge-on hand '+str(frame),along>9 and edge>3 and span.length()>12
                      and prop('LabSentryHealth')==48,[round(along,2),round(edge,2),round(span.length(),2)])
            elif frame==41:
                check('Hand closed at impact',span.length()<9,round(span.length(),2))
        stamp=u.GameplayStatics.get_time_seconds(stage.w)
        yield from shot(name.lower()+'-'+str(frame)+suffix)
        return visible,stamp

    def flight(actor,origin,wall=False):
        yield from stage.until(lambda:fallen(actor),.44)
        body=mesh(actor)
        hip=lambda:body.get_socket_location('pelvis')
        # Bone motion relative to impact, independent of the mesh root.
        step=lambda:[round(hip().x-origin.x),round(hip().z-origin.z),
                     round(min(body.get_socket_location(b).z for b in ('foot_l','foot_r'))-marks[0].z)]
        trace=[step()]
        lead=[]
        for i in range(1,50):
            yield 0
            trace.append(step())
            if not wall and i<=30:
                feet=(body.get_socket_location('foot_l')+body.get_socket_location('foot_r'))*.5
                lead.append(round(body.get_socket_location('spine_04').x-feet.x))
            if i in (10,21,30,44):
                yield from shot(('wall' if wall else 'flight')+'-'+str(i))
        label='Corner' if wall else 'Open ring'
        stage.report[label]=trace
        check(label+' keeps the body inside the ropes',
              max(x for x,_,_ in trace)+origin.x<1200 and min(z for _,z,_ in trace)>-115,
              [round(origin.x),trace[::6]])
        if wall:
            check('Ropes shorten launch',0<max(x for x,_,_ in trace)<145,trace[::6])
        else:
            check('Whole body leaves the deck and travels at least 4.5 m',
                  max(h for _,h,_ in trace)>23 and max(z for _,_,z in trace)>19
                  and max(x for x,_,_ in trace)>450,trace[::6])
            check('Chest leads the trailing boots in flight',max(lead)>55,lead[::3])

    def counter(i,drill,label,x0=360,move=1):
        stage.d.set_editor_property('LabFinishDrill',move)
        victim=team[i]
        # Bring this guard to 48 HP with real punches before dodging.
        stage.d.set_editor_property('LabAttackDrill',2)
        arrange(i,x0=x0)
        yield from play_time(.05)
        for _ in range(3):
            yield from tap('LeftMouseButton',.31)
        check(label+' before dodge',prop('LabSentryHealth')==48 and 'Finish' not in prop('PromptText'),state())
        stage.d.set_editor_property('LabAttackDrill',drill)
        yield from stage.until(lambda:mesh(victim).get_position()>.91,.75)
        yield from stage.until(lambda:mesh(victim).get_position()<.12,.85)
        yield from play_time(.31 if drill==2 else .41)
        down('LeftControl',True)
        try:
            yield from stage.until(lambda:mode()=='STEP IN',.28)
        finally:
            down('LeftControl',False)
        check(label+' auto entry',not prop('PromptText') and rate()==1,state())
        check(label+' steps straight in',rate()==1 and mode()=='STEP IN'
              and prop('LabSentryHealth')==48,state())
        yield from stage.until(lambda:pc.is_move_input_ignored() and mode() in ('TAKEDOWN','THROW','CLASH'),.40)
        check(label+' owns camera and victim',pc.is_look_input_ignored() and rate()==1 and
              prop('LabSentryHealth')==48 and not fallen(victim),state())
        check(label+' uses the shared execution pool',mode() in ('TAKEDOWN','THROW','CLASH'),state())

    def finish(i,label):
        yield from stage.until(lambda:not pc.is_move_input_ignored(),4.3)
        yield from play_time(.09)
        check(label+' releases controller and only drops intended guards',
              not pc.is_look_input_ignored() and rate()==1 and
              [j for j,g in enumerate(team) if fallen(g)]==list(range(i+1)),state())

    def throw(victim,label):
        m=mesh(victim)
        check(label+' starts shoulder throw',mode()=='THROW' and not fallen(victim),state())
        if label=='white':
            arms=first_person_arms(stage.p)
            grip=[]
            for frame in (10,19,26,33,42,47):
                yield from stage.until(lambda:m.get_position()*60>=frame-.3,.35)
                eye=lens.get_world_location()
                def project(point,fov):
                    ray=point-eye
                    k=ray.dot(lens.get_forward_vector())*math.tan(math.radians(fov/2))
                    return [ray.dot(a)/max(1,k) for a in (lens.get_right_vector(),lens.get_up_vector())]
                def gap(side,weight):
                    hand=arms.get_bone_location_by_name('middle_01_'+side,u.BoneSpaces.WORLD_SPACE)
                    wrist=m.get_socket_location('hand_l')
                    guard=wrist+(m.get_socket_location('lowerarm_l')-wrist)*weight
                    return round(math.dist(project(hand,lens.get_editor_property('first_person_field_of_view')),
                                           project(guard,lens.field_of_view)),3)
                grip.append([frame,gap('l',.13),gap('r',.79)])
                yield from shot('pivot-'+str(frame))
            # Units are fractions of half the viewport width. The right palm
            # seats after the catch and remains just below the elbow.
            check('Wrist catch and elbow support through release',
                  grip[0][1]<.13 and all(l<.13 and r<.18 for _,l,r in grip[1:]),grip)
        yield from stage.until(lambda:m.get_position()>=.84,1.)
        heights=[m.get_socket_location(joint).z for joint in ('head','pelvis','foot_l','foot_r')]
        check(label+' passes over shoulder',heights[1]>heights[0]+28 and min(heights[2:])>heights[1],heights)
        yield from shot(label+'-cast')
        if label=='white':
            for frame in (56,61,65):
                yield from stage.until(lambda:m.get_position()*60>=frame-.3,.25)
                yield from shot('pivot-'+str(frame))
        yield from stage.until(lambda:m.get_position()>=1.26,.62)
        check(label+' lands alive before chain',m.get_socket_location('pelvis').z<38 and not fallen(victim),state())
        arms=first_person_arms(stage.p)
        peaks=[]
        deadline=u.GameplayStatics.get_time_seconds(stage.w)+1.8
        while mode()=='THROW' and m.get_position()<2.54 and not fallen(victim) and u.GameplayStatics.get_time_seconds(stage.w)<deadline:
            depths=[(arms.get_bone_location_by_name('middle_01_'+s,u.BoneSpaces.WORLD_SPACE)-
                     lens.get_world_location()).dot(lens.get_forward_vector()) for s in 'lr']
            leading='lr'[depths.index(max(depths))]
            if max(depths)>40 and (not peaks or peaks[-1]!=leading):
                peaks.append(leading)
            yield 0
        check(label+' eleven alternating ground punches',''.join(peaks)=='lr'*5+'l',peaks)
        check(label+' guard alive after punch eleven',prop('LabSentryHealth')>0 and not fallen(victim),state())
        low=lens.get_world_location().z
        side=victim.get_actor_forward_vector()
        yield from stage.until(lambda:m.get_position()>=2.68,.38)
        if label=='white':
            yield from shot('kick-load')
        # The toe can land on the correct pixel even with the knee facing
        # sideways. Measure the anatomical plane before and after impact.
        samples=[]
        approach=[]
        clock=lambda:u.GameplayStatics.get_time_seconds(stage.w)
        def sample_leg():
            space=u.BoneSpaces.WORLD_SPACE
            names=('thigh_r','calf_r','foot_r','ball_r')
            a,b,c,d=[arms.get_bone_location_by_name(n,space) for n in names]
            upper,lower,toe=[ray/ray.length() for ray in (b-a,c-b,d-c)]
            hinge=upper.cross(lower)
            hinge/=max(.001,hinge.length())
            roll=min(hinge.dot(arms.get_bone_rotation_by_name(n,space).get_up_vector()) for n in names[:3])
            samples.append((roll,upper.dot(lower),lower.dot(toe),abs(hinge.dot(toe))))
        def impact():
            sample_leg()
            approach.append((clock(),samples[-1][1],lens.get_world_location()))
            return prop('LabSentryHealth')==0
        yield from stage.until(impact,.49)
        contact=clock()
        def before(seconds):
            return min(approach,key=lambda s:abs(contact-seconds-s[0]))
        # At 60 Hz check that the hip holds over the plant before the shin
        # opens in the final tenth. The camera also travels with the body.
        _,loaded,plant=before(.20)
        _,start,drive=before(.10)
        _,end,seat=approach[-1]
        check(label+' plant then late extension',abs(loaded-start)<.06 and end-start>.31
              and (drive-plant).length()<4 and (seat-drive).length()>9,
              [round(v,3) for v in (loaded,start,end,(drive-plant).length(),(seat-drive).length())])
        eye=lens.get_world_location()
        head=m.get_socket_location('head')
        def foot_delta():
            eye=lens.get_world_location()
            foot=arms.get_bone_location_by_name('ball_r',u.BoneSpaces.WORLD_SPACE)
            def xy(p,fov):
                ray=p-eye
                half=ray.dot(lens.get_forward_vector())*math.tan(math.radians(fov/2))
                return [ray.dot(a)/half for a in (lens.get_right_vector(),lens.get_up_vector())]
            return [round(x-y,3) for x,y in zip(xy(foot,lens.get_editor_property('first_person_field_of_view')),
                                                 xy(head,lens.field_of_view))]
        delta=foot_delta()
        knee=arms.get_bone_location_by_name('calf_r',u.BoneSpaces.WORLD_SPACE)-eye
        lateral=knee.dot(lens.get_right_vector())/max(1,knee.dot(lens.get_forward_vector()))
        check(label+' knee stays outside the contact',lateral>.18,round(lateral,3))
        check(label+' instep at head before launch',not fallen(victim) and math.hypot(*delta)<.14
              and eye.z>low+24,[delta,round(eye.z-low,2),state()])
        if label=='white':
            yield from shot('kick-hit')
        yield from stage.until(lambda:fallen(victim),.24)
        check(label+' kick holds locally before launch',.105<=clock()-contact<.16,
              round(clock()-contact,3))
        def sample_for(seconds):
            end=clock()+seconds
            while clock()<end:
                sample_leg()
                yield 0
        yield from sample_for(.08)
        across=foot_delta()[0]
        if label=='white':
            yield from shot('kick-follow')
        yield from sample_for(.16)
        roll,flex,ankle,twist=zip(*samples)
        check(label+' hip knee and boot share hinge through recovery',min(roll)>.97 and max(twist)<.08,
              [len(samples),round(min(roll),3),round(max(twist),3)])
        check(label+' knee extends without locking and boot stays flexed',
              min(flex)<.75 and .92<max(flex)<.995 and .38<min(ankle)<=max(ankle)<.77,
              [round(x,3) for x in (min(flex),max(flex),min(ankle),max(ankle))])
        displacement=m.get_socket_location('head')-head
        travel=-displacement.dot(side)
        check(label+' sweeps across and launches guard',across<delta[0]-.10 and travel>24 and displacement.z>6,
              [across,round(travel,2),round(displacement.z,2)])
        if label=='white':
            yield from shot('kick-flight')

    def hook(victim):
        body=mesh(victim)
        arms=first_person_arms(stage.p)
        hand=lambda:arms.get_bone_location_by_name('middle_01_r',u.BoneSpaces.WORLD_SPACE)-lens.get_world_location()
        side=lambda:hand().dot(lens.get_right_vector())
        hip=lambda:body.get_socket_location('pelvis')
        def angle():
            across=body.get_socket_location('upperarm_l')-body.get_socket_location('upperarm_r')
            return math.degrees(math.atan2(across.y,across.x))
        yield from play_time(.65)
        check('Eleven punches leave the hook target alive',prop('LabSentryHealth')==48 and not fallen(victim),state())
        yield from stage.until(lambda:side()>16,.22)
        yield from shot('hook-load')
        yield from stage.until(lambda:prop('LabSentryHealth')==0,.36)
        # The kill flag changes on the game tick before the view mesh publishes
        # that pose. Sample the locked contact with physics still suspended.
        yield from play_time(.032)
        eye=lens.get_world_location()
        def project(ray,fov):
            scale=ray.dot(lens.get_forward_vector())*math.tan(math.radians(fov/2))
            return [ray.dot(axis)/scale for axis in (lens.get_right_vector(),lens.get_up_vector())]
        a=project(hand(),lens.get_editor_property('first_person_field_of_view'))
        b=project(body.get_socket_location('head')-eye,lens.field_of_view)
        yield from shot('hook-hit')
        check('Right knuckles cross cheek before ragdoll',not fallen(victim) and math.dist(a,b)<.19,[a,b,state()])
        origin=hip()
        last=angle()
        yaw=0
        physics=[]
        tilt=[]
        travel=[]
        sweep=[]
        for frame in range(60):
            yield 0
            delta=hip()-origin
            physics.append(fallen(victim))
            spine=body.get_socket_location('spine_05')-hip()
            tilt.append(round(math.degrees(math.atan2(math.hypot(spine.x,spine.y),spine.z))))
            # Unwrap the shoulder line across each +/- 180 degree boundary.
            current=angle()
            yaw+=(current-last+180)%360-180
            last=current
            travel.append([round(delta.x),round(delta.y),round(delta.z),round(yaw)])
            if mode()=='TAKEDOWN': sweep.append(round(side(),1))
            if frame in (12,24,40):
                yield from shot('hook-flight-'+str(frame))
        stage.report['hook']=travel
        check('Right fist clears the centre to the left',min(sweep)<-7,sweep)
        landing=next((p for p in travel[20:] if p[2]<-25),travel[-1])
        distance=math.hypot(*landing[:2])
        check('Physics takes over at release and the shoulders turn and tilt in flight',
              all(physics[9:]) and max(abs(row[3]) for row in travel[:27])>60
              and max(tilt[:38])-tilt[0]>24,[travel[::4],tilt[::4],physics[:10]])
        check('Hook releases physics and drops the guard about four metres away',
              fallen(victim) and 335<distance<480 and max(row[2] for row in travel)>24
              and travel[-1][2]<-43,[round(distance),travel[::4]])

    team=fresh()
    for i,(drill,name) in enumerate(((2,'Chain'),(2,'Throw'),(6,'ShortPunch'),(6,'Chain'),(6,'Throw'))):
        yield from counter(i,drill,name,move={'Chain':1,'Throw':2,'ShortPunch':3}[name])
        victim=team[i]
        if name=='Throw':
            yield from throw(victim,'white' if drill==2 else 'red')
        elif name=='ShortPunch':
            yield from sample(victim,name,13,'middle_01_l','hand_r')
            body=mesh(victim)
            pressed,touch=yield from sample(victim,name,18,'middle_03_r','spine_04')
            middle,_=yield from sample(victim,name,27,'middle_03_r','spine_04')
            loaded,_=yield from sample(victim,name,35,'middle_03_r','spine_04')
            yield from stage.until(lambda:body.get_position()*60>=36,.2)
            held=u.GameplayStatics.get_time_seconds(stage.w)-touch
            check('Fingertips stay out until release',.41<=held<=.49 and
                  min(pressed[0],middle[0],loaded[0])>50 and prop('LabSentryHealth')==48,
                  [round(held,3),pressed,middle,loaded])
            moving,_=yield from sample(victim,name,38,'middle_01_r')
            driven,at=yield from sample(victim,name,41,'middle_01_r','spine_04')
            check('Strike directly from edge without drawing back',moving[0]>46 and
                  driven[0]>60 and driven[0]>moving[0] and .05<=at-touch-held<.12,
                  [round(at-touch-held,3),moving,driven])
            origin=body.get_socket_location('pelvis')
            head=body.get_socket_location('head')
            chest=body.get_socket_location('spine_04')
            check('Punch commits before physics',prop('LabSentryHealth')==0 and not fallen(victim),state())
            yield from stage.until(lambda:body.get_position()*60>=45 or fallen(victim),.32)
            yield from shot('inch-drive')
            # At double rate the socket transforms are one update behind
            # the sampled clip time. Check the last pose before physics.
            yield from stage.until(lambda:body.get_position()*60>=50.9 or fallen(victim),.32)
            drift=[round((at-body.get_socket_location(b)).dot(victim.get_actor_right_vector()),2)
                   for at,b in ((head,'head'),(chest,'spine_04'))]
            check('Authored chest and head recoil before release',not fallen(victim)
                  and drift[0]>32 and drift[1]>22,[drift,body.get_position()])
            yield from shot('inch-recoil')
            yield from flight(victim,origin)
        else:
            yield from play_time(.83)
            check('Standing chain '+str(i),mode()=='TAKEDOWN' and mesh(victim).get_position()<.2
                  and not fallen(victim),state())
            if i==0: yield from hook(victim)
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
        if i==0:
            yield from sample(team[i],'Chop',12,'middle_01_l','upperarm_l')
            yield from sample(team[i],'Chop',40,'middle_01_r','neck_01')
        if i==1:
            yield from sample(team[i],'Knee',14,'middle_01_r','upperarm_r')
            yield from sample(team[i],'Knee',30,'middle_01_l','upperarm_l')
            yield from sample(team[i],'Knee',39,'calf_r','spine_03')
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
    check('Standing chain available after restart',mode()=='TAKEDOWN' and
          mesh(team[0]).get_position()<.2 and not fallen(team[0]),state())
    yield from finish(0,'Restart')

    # Check the inch strike under the east barrier. An attempted throw
    # at this same mark is tested separately below. The real east ring barrier leaves
    # room for a punch but no safe 160 cm landing strip behind this guard.
    yield from counter(1,2,'Wall punch',x0=975,move=3)
    check('Near-wall inch strike',mode()=='TAKEDOWN' and team[1].get_actor_location().x>1040,state())
    # Track the wrist continuously through hand closure without screenshot ticks.
    body=mesh(team[1])
    yield from stage.until(lambda:body.get_position()*60>=33,1.)
    arms=first_person_arms(stage.p)
    avatar,=[part for part in stage.p.get_components_by_class(u.PoseableMeshComponent)
             if part.get_editor_property('first_person_primitive_type')==u.FirstPersonPrimitiveType.WORLD_SPACE_REPRESENTATION]
    base=stage.p.get_actor_location()
    axis=team[1].get_actor_location()-base
    axis.z=0
    axis=axis/axis.length()
    depths=[]
    drive=[]
    for _ in range(20):
        wrist=arms.get_bone_location_by_name('hand_r',u.BoneSpaces.WORLD_SPACE)
        depths.append(round((wrist-lens.get_world_location()).dot(lens.get_forward_vector()),2))
        points=[lens.get_world_location(),stage.p.get_actor_location()]
        points.extend(avatar.get_bone_location_by_name(b,u.BoneSpaces.WORLD_SPACE)
                      for b in ('pelvis','upperarm_r','foot_l','foot_r'))
        drive.append([round((p-base).dot(axis),2) for p in points])
        if body.get_position()*60>=40.5:
            break
        yield 0
    check('Wrist goes forward without a windup',len(depths)>5 and depths[-1]-depths[0]>10
          and all(b>=a-1 for a,b in zip(depths,depths[1:])),depths)
    eye,pawn,hips,shoulder,left,right=[round(b-a,2) for a,b in zip(drive[0],drive[-1])]
    check('Drive through the shoulder with feet planted',
          eye>24 and hips>6 and shoulder>hips+10 and abs(pawn)<1 and max(abs(left),abs(right))<5,
          [eye,pawn,hips,shoulder,left,right,drive])
    yield from sample(team[1],'ShortPunch',41,'middle_01_r','spine_04','-wall')
    yield from flight(team[1],mesh(team[1]).get_socket_location('pelvis'),wall=True)
    yield from finish(1,'Wall punch')
    yield from counter(2,2,'Chain',x0=975)
    yield from play_time(.83)
    check('Can return to chain',mode()=='TAKEDOWN' and mesh(team[2]).get_position()<.2,state())
    yield from stage.until(lambda:prop('LabSentryHealth')==0,1.4)
    wall_hip=lambda:mesh(team[2]).get_socket_location('pelvis')
    start=wall_hip()
    yield from play_time(.88)
    check('Near ropes the hook lands inside the ring',fallen(team[2]) and
          wall_hip().x<1200 and wall_hip().x-start.x<145,[str(start),str(wall_hip())])
    yield from finish(2,'Chain')

    yield from tap('BackSpace',.25)
    team=fresh()
    yield from counter(0,2,'Spin restart')
    yield from stage.until(lambda:prop('LabSentryHealth')==0,2)
    yield from play_time(.27)
    check('Reset during aerial spin',mode()=='TAKEDOWN' and fallen(team[0])
          and mesh(team[0]).get_socket_location('pelvis').z>115,state())
    yield from tap('BackSpace',.6)
    team=fresh()
    check('Reset clears ragdoll motion and restores controls',len(team)==5 and
          not any(fallen(g) for g in team) and not pc.is_move_input_ignored()
          and not pc.is_look_input_ignored() and rate()==1,state())

    # Cancel the delayed physics hand-off before a new team spawns.
    yield from tap('BackSpace',.25)
    team=fresh()
    yield from counter(0,2,'Recoil setup')
    yield from finish(0,'Recoil setup')
    yield from counter(1,2,'Recoil restart',x0=975,move=3)
    yield from stage.until(lambda:prop('LabSentryHealth')==0,1.4)
    check('Restart during punch stop',not fallen(team[1]) and mode()=='TAKEDOWN',state())

    # Repeat the E throw fixture on two different targets.
    stage.d.set_editor_property('LabFinishDrill',2)
    yield from tap('BackSpace',.25)
    team=fresh()
    yield from play_time(.30)
    check('Restart discards deferred impulse and restores controls',len(team)==5 and
          not any(fallen(g) for g in team) and not pc.is_move_input_ignored() and
          not pc.is_look_input_ignored() and rate()==1,state())
    for i in range(2):
        arrange(i)
        yield from play_time(.06)
        for _ in range(4):
            yield from tap('LeftMouseButton',.31)
        yield from play_time(.50)
        victim=team[i]
        mark=victim.get_actor_location()
        stage.pos(mark.x-94,mark.y)
        stage.look(mark+u.Vector(0,0,117))
        yield from play_time(.05)
        yield from tap('LeftMouseButton',.38)
        mark=victim.get_actor_location()
        stage.pos(mark.x-94,mark.y)
        yield from play_time(.05)
        check('Weak guard '+str(i),prop('LabSentryHealth')==50 and 'Finish' in prop('PromptText'),state())
        yield from tap('E',.06)
        yield from throw(victim,'close'+str(i))
        yield from finish(i,'Close '+str(i))
    yield from counter(2,2,'Windup setup')
    yield from finish(2,'Windup setup')
    yield from counter(3,2,'Windup restart',x0=975,move=3)
    yield from sample(team[3],'ShortPunch',33,'middle_03_r',suffix='-cancel')
    yield from tap('BackSpace',.25)
    team=fresh()
    yield from play_time(.65)
    check('Restart during hand set clears pending punch',len(team)==5 and not any(fallen(g) for g in team)
          and not pc.is_move_input_ignored() and not pc.is_look_input_ignored() and rate()==1,state())
    # A cancelled kick must not hit the next set of sentries.
    yield from counter(0,2,'Kick setup')
    yield from finish(0,'Kick setup')
    yield from counter(1,2,'Kick cancel',move=2)
    yield from stage.until(lambda:mesh(team[1]).get_position()>=2.67,3.2)
    check('Kick armed before restart',mode()=='THROW' and prop('LabSentryHealth')==48,state())
    yield from tap('BackSpace',.25)
    team=fresh()
    yield from play_time(.65)
    check('Cancel kick restores input and no pending launch',len(team)==5 and not any(fallen(g) for g in team)
          and not pc.is_move_input_ignored() and not pc.is_look_input_ignored() and rate()==1,state())
    # The east barrier starts at X=1198. The sentry sweeps a radius of
    # 36 cm in substeps of at most 5 cm. Reset again mid-step in open space.
    for wall in (True,False):
        stage.d.set_editor_property('LabAttackDrill',2)
        yield from tap('BackSpace',.25)
        team=fresh()
        arrange(0,x0=1038 if wall else 360)
        yield from play_time(.06)
        for _ in range(3):
            yield from tap('LeftMouseButton',.31)
        yield from tap('LeftMouseButton',.08)
        yield from stage.until(lambda:prop('LabSentryHealth')==20,.35)
        start=team[0].get_actor_location().x
        # At 20 HP the guard can step off the ropes again after the stagger.
        # Measure peak displacement, not his position after he resumes fighting.
        stop=u.GameplayStatics.get_time_seconds(stage.w)+(.68 if wall else .25)
        end=start
        while u.GameplayStatics.get_time_seconds(stage.w)<stop:
            yield 0
            end=max(end,team[0].get_actor_location().x)
        if wall:
            check('Heavy cross stops at the rope barrier',1156.9<end<=1162.1 and 0<end-start<60,
                  [start,end,state()])
        else:
            check('Heavy cross step in progress',0<end-start<60,[start,end,state()])
    yield from tap('BackSpace',.62)
    team=fresh()
    check('Retry clears pending heavy cross travel',prop('LabSentryHealth')==100 and len(set(team))==5 and
          all((a.get_actor_location()-mark).length()<3 for a,mark in zip(team,marks)),state())
    yield from counter(0,2,'Blocked throw',x0=975,move=2)
    check('Ropes prevent a throw and offer another move',mode() in ('CLASH','TAKEDOWN'),state())
    yield from finish(0,'Blocked throw')
    # No fixture override here. The four moves must be reachable from
    # either colour. Classify paired animations from the actual clip cursor.
    for colour in (6,2):
        yield from tap('BackSpace',.35)
        team=fresh()
        order=[]
        for i in range(4):
            yield from counter(i,colour,'Free '+str(colour)+' '+str(i),move=0)
            kind=mode()
            if kind=='TAKEDOWN':
                yield from play_time(.76)
                kind='Chain' if mesh(team[i]).get_position()<.2 else 'Inch'
            order.append(kind)
            yield from finish(i,'Free '+kind)
        check('All four moves without repeat '+str(colour),set(order)=={'Chain','Inch','CLASH','THROW'},order)
    stage.d.set_editor_property('LabAttackDrill',0)


if __name__=='__main__':
    stage.run=run
    stage.start()
