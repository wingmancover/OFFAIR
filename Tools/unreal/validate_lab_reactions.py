"""Motion Lab contact, first knockdown, recovery and second-life knockout."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import solo_drill
from validate_motion_lab import stage, check, prop, down, tap, play_time, first_person_arms, shot

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabReactionsPIE'
stage.report['input']='Staged starts, UE key edges, no GM. Bone positions in camera space.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from solo_drill()
    pc=stage.pc
    arms=first_person_arms(stage.p)
    lens=stage.p.get_component_by_class(u.CameraComponent)
    hp=lambda: prop('LabSentryHealth')
    mesh=lambda: sentry().skeletal_mesh_component
    clock=lambda: u.GameplayStatics.get_time_seconds(stage.w)
    rate=lambda: u.GameplayStatics.get_global_time_dilation(stage.w)
    pose=lambda: mesh().get_position()
    state=lambda: [hp(),prop('LabStance'),prop('LabTactic'),prop('PromptText'),prop('Health')]
    stage.d.set_editor_property('LabAttackDrill',2)
    yield from tap('BackSpace')
    post=sentry().get_actor_location()

    def reset():
        yield from tap('BackSpace',.24)
        stage.pos(post.x+112,post.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:prop('LabAlert')=='Chase',2)

    def wrist(side):
        point=arms.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)-lens.get_world_location()
        return [round(point.dot(axis),2) for axis in (lens.get_forward_vector(),lens.get_right_vector(),lens.get_up_vector())]

    def punch(number,expected,save=False):
        prior=hp()
        start=clock()
        # A tap holds for 80 ms. Measure from before the shoulder starts to load.
        eye_start=lens.get_world_location()
        root=stage.p.get_actor_location()
        look=lens.get_forward_vector()
        yield from tap('LeftMouseButton',0)
        side='l' if number%2 else 'r'
        rear='r' if side=='l' else 'l'
        low=wrist(side)[2]
        outside=0
        dip=0
        travel=0
        def joint(name):
            return arms.get_bone_location_by_name(name,u.BoneSpaces.WORLD_SPACE)
        def span(s):
            return (joint('middle_03_'+s)-joint('hand_'+s)).length()
        while hp()==prior and clock()-start<.33:
            low=min(low,wrist(side)[2])
            delta=lens.get_world_location()-eye_start
            dip=max(dip,-delta.z)
            travel=max(travel,delta.dot(lens.get_forward_vector()))
            outside=max(outside,abs(wrist(side)[1]))
            yield 0
        check('Beat '+str(number),hp()==expected and prop('Health')==100,state())
        hit=clock()
        first=wrist(side)
        root_depth=(arms.get_bone_location_by_name('upperarm_'+side,u.BoneSpaces.WORLD_SPACE)
                    -lens.get_world_location()).dot(lens.get_forward_vector())
        check('Punch shoulder seam stays behind view '+str(number),root_depth<-3,[root_depth,first])
        guard=wrist(rear)
        elbow=joint('lowerarm_'+side)
        axis=joint('hand_'+side)-elbow
        palm=joint('middle_01_'+side)-joint('hand_'+side)
        line=axis.dot(palm)/max(.01,axis.length()*palm.length())
        edge=joint('index_01_'+side)-joint('pinky_01_'+side)
        knuckle=edge.dot(lens.get_up_vector())/max(.01,edge.length())
        forward=axis.dot(lens.get_forward_vector())/max(.01,axis.length())
        across=axis.dot(lens.get_right_vector())/max(.01,axis.length())
        check('Closed fist aligned to forearm '+str(number),line>.95 and span(side)<10.5 and abs(knuckle)<.38,
              [line,span(side),knuckle,forward,across])
        check('Other fist protects the chin '+str(number),abs(guard[1])>9 and guard[2]>-12.5
              and 15<guard[0]<26 and span(rear)<10.5, [guard,first,span(rear)])
        move=prop('LabStance')
        inward=across if side=='l' else -across
        delta=lens.get_world_location()-eye_start
        travel=max(travel,delta.dot(look))
        check('Weight leads impact '+str(number),travel>(6,10,8,16)[number-1] and
              (stage.p.get_actor_location()-root).length()<1,[move,travel,low,dip])
        if move.endswith('SWING'):
            check('Swing crosses from outside',outside>18 and inward>.82 and abs(first[1])<15,[move,outside,inward,first])
        elif move.endswith('HOOK'):
            check('Hook angles up under the chin',axis.dot(lens.get_up_vector())>.48*axis.length()
                  and low<first[2]-4 and inward>.3,[move,low,inward,first])
        else:
            check('Direct extension '+str(number),forward>.84 and first[0]>34,[forward,first])
        if number==4:
            check('Drop and drive through the chest',low<first[2]-2 and dip>3 and travel>16 and first[0]>38,
                  [low,dip,travel,first])
        if save:
            yield from shot('contact-'+str(number))
        cursor=pose()
        while abs(pose()-cursor)<.001 and clock()-hit<.15:
            yield 0
        elapsed=clock()-hit
        target=(.038,.058,.072,.100)[number-1]
        check('Local contact hold '+str(number),abs(elapsed-target)<.021 and rate()==1 and
              not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),[elapsed,cursor,first,state()])
        # Measure the head relative to this sentry, independently of camera travel.
        furthest=0
        while clock()-hit<target+.095:
            w=wrist(side)
            follow=(w[2]-first[2] if move.endswith('HOOK') else
                    (w[1]-first[1])*(1 if side=='l' else -1))
            furthest=max(furthest,follow)
            yield 0
        if move.endswith(('HOOK','SWING')):
            check('Fist follows the curve after impact '+str(number),furthest>2,[move,first,furthest])
        # Manny faces local +Y. Use the common ready frame as the origin.
        ready=u.load_asset('/Game/OFFAIR/MotionLab/AS_LabReactSnapJab').get_anim_pose_at_time(
            0.,u.AnimPoseEvaluationOptions()).get_bone_pose('head',u.AnimPoseSpaces.WORLD).translation
        head=mesh().get_socket_location('head')-mesh().get_world_location()
        sideways=(head.dot(mesh().get_forward_vector())-ready.x)*(1 if side=='l' else -1)
        back=ready.y-head.dot(mesh().get_right_vector())
        reaction=sideways>28 if move.endswith('SWING') else (
            sideways>15 and back>24 if move.endswith('HOOK') else
            back>(40 if number==4 else 27 if move.endswith('CROSS') else 17))
        check('Directional reaction '+str(number),reaction,[move,sideways,back,pose()])
        if save:
            yield from shot('beat-'+str(number))
        while clock()-start<.38:
            yield 0
        return first

    # A cancelled windup followed by short clicks must not share a hold clock.
    # Exercise a release that lasts a single sample and a release/re-press
    # delivered in one input frame. Both can happen at low frame rates.
    for gap in (1,0):
        yield from tap('BackSpace',.24)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        moves=[]
        def sample_click():
            pose_name=prop('LabStance')
            if not moves or moves[-1]!=pose_name:
                moves.append(pose_name)
        try:
            down('LeftMouseButton',True)
            yield from play_time(.15)
            check('Prime short windup '+str(gap),prop('LabStance')=='CHARGING',state())
            for _ in range(15):
                down('LeftMouseButton',False)
                if gap:
                    yield 0
                down('LeftMouseButton',True)
                for _ in range(4):
                    yield 0
                    sample_click()
        finally:
            down('LeftMouseButton',False)
        for _ in range(50):
            yield 0
            sample_click()
        check('Click burst never becomes a palm '+str(gap),not any(
              x in moves for x in ('CHARGED','HEAVY')) and 'L JAB' in moves and
              any(x.startswith('R ') for x in moves) and moves[-1] in ('STAND','READY'),moves)

    # Alternate down/up with a single released frame. Test both a miss and
    # actual contacts, including both wrists and the combo damage schedule.
    def mash(miss):
        yield from reset()
        if miss:
            stage.pos(post.x+670,post.y)
            pc.set_control_rotation(u.Rotator(yaw=0,pitch=0))
        samples=[]
        try:
            for i in range(106):
                if i%5 in (0,4):
                    down('LeftMouseButton',i%5==0)
                yield 0
                move=prop('LabStance')
                if move not in ('L JAB','R CROSS','L HOOK','R DRIVE','R HOOK','L SWING','R SWING'): continue
                if not samples or samples[-1][0]!=move:
                    samples.append([move,0,0,hp()])
                entry=samples[-1]
                # Measure the guard on the same frame as the striking wrist's
                # furthest reach. The lead hand extends again during recovery.
                pair=(wrist('l')[0],wrist('r')[0])
                striking=0 if move.startswith('L ') else 1
                if pair[striking]>entry[1+striking]:
                    entry[1:3]=pair
                entry[3]=hp()
                # Sample the drive through contact.
                if len(samples)==4 and entry[2]>36 and (miss or hp()==20): break
        finally:
            down('LeftMouseButton',False)
        check('Rapid clicks alternate both hands '+('on misses' if miss else 'on hits'),
              len(samples)>=4 and samples[0][0]=='L JAB' and samples[3][0]=='R DRIVE'
              and samples[1][0] in ('R CROSS','R HOOK','R SWING')
              and samples[2][0] in ('L JAB','L HOOK','L SWING')
              and samples[1][0][2:]!=samples[2][0][2:] and
              all(row[1+i%2]>(30 if row[0].endswith(('HOOK','SWING')) else 35)
                  and row[1+i%2]>row[2-i%2]+6 for i,row in enumerate(samples[:4]))
              and hp()==(100 if miss else 20),samples)
        if miss:
            check('Rear guard stays back on a miss',samples[0][2]<26,samples[0])
            yield from shot('wind-miss')
            # Rapid input may have buffered another jab. Wait for the guard
            # instead of treating that next swing as a lingering trail.
            yield from stage.until(lambda:prop('LabStance') in ('READY','STAND'),.85)
            yield from play_time(.08)
            check('Queued miss returns to rest',prop('LabStance') in ('READY','STAND') and hp()==100,state())
            yield from shot('wind-clear')

    # Let the alert transition settle before measuring the boxing guard.
    yield from reset()
    yield from stage.until(lambda:prop('LabStance')=='READY',.45)
    yield from play_time(.08)
    left,right=wrist('l'),wrist('r')
    check('Staggered boxing guard',left[0]>right[0]+5 and abs(left[2]-right[2])<4
          and left[1]<-9 and right[1]>9,[left,right])
    for side in ('l','r'):
        def joint(name):
            return arms.get_bone_location_by_name(name+'_'+side,u.BoneSpaces.WORLD_SPACE)
        tip=joint('middle_03')
        span=tip-joint('hand')
        ray=tip-lens.get_world_location()
        depth=ray.dot(lens.get_forward_vector())
        lateral=ray.dot(lens.get_right_vector())
        rise=span.dot(lens.get_up_vector())
        height=ray.dot(lens.get_up_vector())
        fore=joint('hand')-joint('lowerarm')
        along=joint('middle_01')-joint('hand')
        align=fore.dot(along)/(fore.length()*along.length())
        check('Closed fist and supported wrist '+side,span.length()<10.5 and align>.94,
              [round(x,2) for x in (span.length(),rise,align)])
        pos=[round(x,2) for x in (depth,lateral,height)]
        check('Guard stays on screen outside the centre '+side,depth>15 and
              .23*depth<abs(lateral)<.85*depth and -.53*depth<height<.10*depth,pos)
    yield from shot('ready-centre')
    yield from mash(True)
    yield from mash(False)
    yield from reset()
    yield from play_time(.22)
    hands=[]
    for n,health in enumerate([86,68,48,20],1):
        hands.append((yield from punch(n,health,True)))
    check('Ground punches carry well past the ready hand',min(w[0] for w in hands)>30,hands)
    check('Left jab opens high and rear cross finishes lower',
          hands[0][1]<0<hands[1][1] and hands[2][1]<0 and hands[3][1]>0 and
          hands[3][2]<hands[0][2]-2 and hands[3][0]>hands[0][0]+1.5,hands)
    # At 20 HP the guard will close again. Sample the end of the stagger.
    yield from play_time(.29)
    landed=sentry().get_actor_location()
    check('Heavy cross moves the actual guard back on clear floor',55<post.x-landed.x<65 and abs(landed.y-post.y)<3,
          [str(post),str(landed)])
    check('Heavy cross leaves the player outside grapple reach','Finish' not in prop('PromptText'),state())
    stage.pos(landed.x+112,landed.y)
    yield from play_time(.04)
    check('20 HP has no finish',hp()==20 and 'Finish' not in prop('PromptText'),state())
    yield from tap('LeftMouseButton',0)
    yield from stage.until(lambda:hp()==50,.36)
    yield from stage.until(lambda:pose()>.90,.65)
    yield from stage.until(lambda:pose()<.10,.20)
    dizzy_start=clock()
    yield from play_time(.54)
    head=mesh().get_socket_location('head').z-post.z
    check('Standing dizzy guard has a fresh pool',head>145 and hp()==50 and 'Finish' in prop('PromptText')
          and prop('Health')==100,[head,state()])
    yield from tap('MiddleMouseButton',.12)
    check('Lock stays upright',pc.is_look_input_ignored() and lens.get_forward_vector().z>-.30,
          [state(),lens.get_forward_vector().z])
    yield from shot('dizzy-birds')
    sway=[]
    for _ in range(61):
        p=mesh().get_socket_location('head')-sentry().get_actor_location()
        sway.append([round(p.y,2),round(p.z,2)])
        yield 0
    check('Planted guard sways from side to side',min(h for _,h in sway)>145 and
          max(y for y,_ in sway)-min(y for y,_ in sway)>36,sway)
    yield from tap('LeftMouseButton',.32)
    check('Dizzy guard takes a jab and still offers E',hp()==36 and 'Finish' in prop('PromptText')
          and not mesh().is_simulating_physics('pelvis'),state())
    yield from stage.until(lambda:clock()-dizzy_start>=7.78,7.)
    check('Stays vulnerable after seven seconds',hp()==36 and 'Finish' in prop('PromptText'),[clock()-dizzy_start,state()])
    yield from stage.until(lambda:hp()==25,.55)
    check('Eight seconds with one contact pause',7.96<=clock()-dizzy_start<=8.13,[clock()-dizzy_start,state()])
    check('Missed opening restores 25 only once',hp()==25 and 'Finish' not in prop('PromptText'),state())
    yield from tap('LeftMouseButton',.24)
    check('Recovered guard takes normal damage',hp()==11 and 'Finish' not in prop('PromptText'),state())
    yield from tap('LeftMouseButton',.53)
    check('Second-life KO without E',hp()==0 and mesh().is_simulating_physics('pelvis')
          and not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),state())

    stage.pos(post.x+155,post.y)
    down('LeftMouseButton',True)
    try:
        yield from play_time(.87)
        check('Can wind while the sentry is down',hp()==0 and prop('LabStance')=='CHARGED',state())
        yield from stage.until(lambda:hp()==100,5.5)
        check('Respawn cancels winding without releasing a jab',
              prop('LabStance') not in ('L JAB','R JAB','CHARGED','HEAVY'),state())
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.2)
    check('Old charge cannot hit a new sentry',hp()==100,state())

    # Two white counters cross half health. The second blow must not also
    # finish the attacker. A fresh perfect at exactly 50 should finish.
    def perfect(auto=False):
        down('LeftControl',True)
        try:
            yield from stage.until(lambda:prop('LabStance')==('STEP IN' if auto else 'PERFECT'),.26)
        finally:
            down('LeftControl',False)

    slap_cue=u.load_asset('/Game/OFFAIR/MotionLab/S_LabSlapHeavy')
    check('Dedicated SoundMaster13 slap sound',isinstance(slap_cue,u.SoundWave) and .44<slap_cue.duration<.46)
    def slap_sound():
        playing=[c.get_editor_property('sound') for c in u.ObjectIterator(u.AudioComponent) if c.is_playing()]
        return playing.count(slap_cue)==1 and not any(s and s.get_name().startswith('S_LabBoxHeavy') for s in playing)

    def slap_levels():
        return sorted([round(c.get_editor_property('volume_multiplier'),2)
                       for c in u.ObjectIterator(u.AudioComponent) if c.is_playing()
                       and c.get_editor_property('sound')==slap_cue],reverse=True)

    def guard_span():
        return (arms.get_bone_location_by_name('middle_03_l',u.BoneSpaces.WORLD_SPACE)-
                arms.get_bone_location_by_name('hand_l',u.BoneSpaces.WORLD_SPACE)).length()

    def palm_sample():
        def joint(name):
            return arms.get_bone_location_by_name(name+'_r',u.BoneSpaces.WORLD_SPACE)
        def unit(v):
            return v/max(.001,v.length())
        wrist=joint('hand')
        long_axis=unit(joint('middle_01')-wrist)
        edge=joint('index_01')-joint('pinky_01')
        # The right palm faces across the cheek towards the player's left.
        inward=-unit(long_axis.cross(edge)).dot(lens.get_right_vector())
        fingers=[unit(joint(f+'_03')-joint(f+'_01')).dot(long_axis)
                 for f in ('index','middle','ring','pinky')]
        straight=long_axis.dot(unit(wrist-joint('lowerarm')))
        facing=unit(long_axis.cross(edge)).dot(unit(wrist-lens.get_world_location()))
        return [round(n,3) for n in (inward,min(fingers),straight,facing)]

    def slap(before,after):
        yield from perfect()
        check('Focus at '+str(before),hp()==before and .19<rate()<.21 and
              'Slap' in prop('PromptText'),state())
        down('LeftMouseButton',True)
        try:
            yield from stage.until(lambda:prop('LabStance')=='COUNTER',.30)
        finally:
            down('LeftMouseButton',False)
        check('Full speed before hit '+str(after),rate()==1 and hp()==before,state())
        yield from play_time(.1)
        wide=[wrist(side) for side in 'lr']
        yield from stage.until(lambda:hp()<before,.28)
        contact=[wrist(side) for side in 'lr']
        palm=palm_sample()
        check('One dry slap sound for dodge counter '+str(after),slap_sound(),state())
        check('Open right hand and closed left guard '+str(after),
              palm[0]>.88 and palm[1]>.90 and palm[2]>.76 and guard_span()<10.5,[palm,guard_span()])
        check('Right hand reaches across the cheek '+str(after),contact[1][0]>wide[1][0]+4 and
              contact[1][1]<wide[1][1]-3 and contact[0][1]<-10 and contact[0][0]<30,[wide,contact])
        check('Strong single transient '+str(after),slap_levels()==[2.0],slap_levels())
        yield from play_time(.12)
        check('First reflection '+str(after),.38 in slap_levels(),slap_levels())
        yield from play_time(.095)
        check('Quiet reflection '+str(after),.16 in slap_levels(),slap_levels())
        check('Right hand passes through to the left '+str(after),wrist('r')[1]<-6 and
              wide[1][1]-wrist('r')[1]>25,[wide[1],wrist('r')])
        check('One slap '+str(after),hp()==after and rate()==1 and prop('LabStance')=='COUNTER',state())

    yield from reset()
    yield from play_time(.325)
    yield from slap(100,60)
    yield from stage.until(lambda:pose()>.91,.9)
    # The catch step moves this guard, so re-establish the same distance
    # and camera angle for the second, otherwise identical, counter.
    moved=sentry().get_actor_location()
    stage.pos(moved.x+112,moved.y)
    pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
    yield from stage.until(lambda:pose()<.12,1.05)
    yield from play_time(.325)
    yield from slap(60,20)

    # This check times the standing chain. Other finishes have different
    # stances and durations and are exercised by the slip and arena tests.
    stage.d.set_editor_property('LabFinishDrill',1)
    # Use the normal three-punch string to cross half health.
    yield from reset()
    for _ in range(3):
        yield from tap('LeftMouseButton',.31)
    check('Third punch crosses half',hp()==48,state())
    yield from stage.until(lambda:pose()>.91,.67)
    yield from stage.until(lambda:pose()<.12,1.2)
    yield from play_time(.31)
    yield from perfect(auto=True)
    check('Below half skips slow motion and input',hp()==48 and rate()==1 and
          not prop('PromptText'),state())
    yield from stage.until(lambda:prop('LabStance')=='TAKEDOWN',.25)
    check('White direct finish at half',hp()==48 and pc.is_move_input_ignored(),state())
    yield from play_time(2.38)
    check('Lethal frame and release at half',hp()==0 and mesh().is_simulating_physics('pelvis')
          and not pc.is_move_input_ignored(),state())

    stage.d.set_editor_property('LabFinishDrill',0)
    yield from tap('BackSpace',.24)
    pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
    down('LeftMouseButton',True)
    try:
        started=clock()
        yield from play_time(.52)
        check('Palm still winds after half a second',prop('LabStance')=='CHARGING',state())
        yield from stage.until(lambda:prop('LabStance')=='CHARGED',.17)
        check('Shortened charge takes six tenths',.59<=clock()-started<=.65,clock()-started)
        stage.pos(post.x+112,post.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:prop('LabAlert')=='Chase',2)
        yield from play_time(.09)
        before_slap=sentry().get_actor_location()
        loaded=[wrist(side) for side in 'lr']
        palm=palm_sample()
        check('Full charge raises palm and lowers fist',hp()==100 and prop('LabStance')=='CHARGED'
              and loaded[0][2]<-21 and loaded[1][2]>-4 and loaded[1][1]>18 and palm[3]>.36 and palm[2]>.86
              and palm[1]>.90 and guard_span()<10.5 and not slap_sound(),
              [loaded,palm,guard_span(),state()])
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.035)
    start=[wrist(side) for side in 'lr']
    check('Release continues from both loaded wrists',
          all(max(abs(x-y) for x,y in zip(a,b))<4 for a,b in zip(loaded,start)),[loaded,start,state()])
    yield from play_time(.16)
    contact=[wrist(side) for side in 'lr']
    palm=palm_sample()
    check('Heavy contact from the right with the left below the lens',
          contact[0][1]<-10 and contact[0][2]<-22 and guard_span()<10.5 and contact[1][0]>loaded[1][0]+4
          and contact[1][1]<loaded[1][1]-3 and palm[0]>.88 and palm[1]>.90 and palm[2]>.76,
          [loaded,contact,palm,guard_span(),state()])
    check('Charged slap replaces the heavy punch sound',slap_sound() and slap_levels()==[2.0],slap_levels())
    check('Active slap uses one heavy hit at full speed',hp()==68 and prop('Health')==100
          and rate()==1 and prop('LabStance')=='HEAVY',state())
    yield from play_time(.116)
    check('Charged slap reflects',.38 in slap_levels(),slap_levels())
    follow=wrist('r')
    check('Wide slap crosses the centre while left fist stays tucked',
          follow[1]<-6 and loaded[1][1]-follow[1]>25 and guard_span()<10.5,[follow,guard_span()])
    check('Palm drops below the face on follow-through',follow[2]<contact[1][2]-4,[contact[1],follow])
    # Locate the peak just after contact freeze, independent of the input sample phase.
    def recoil_offset():
        return mesh().get_socket_location('head')-sentry().get_actor_location()
    yield from stage.until(lambda:recoil_offset().dot(lens.get_right_vector())<-40,.085)
    lean=recoil_offset()
    check('Slap carries the head over the outside hip',lean.dot(lens.get_right_vector())<-40,str(lean))
    yield from shot('slap-reaction')
    yield from play_time(.30)
    recoil=sentry().get_actor_location()-before_slap
    check('Slap makes guard take a diagonal catch step',recoil.x < -15 and recoil.y > 13 and
          22<recoil.length()<26,str(recoil))
    check('Recovery still active after the old return',prop('LabStance')=='HEAVY',state())
    yield from stage.until(lambda:prop('LabStance')!='HEAVY',.18)
    check('No automatic second hit or counter',hp()==68 and prop('LabStance') not in ('COUNTER','HEAVY'),state())

    yield from reset()
    yield from tap('LeftMouseButton',.63)
    yield from tap('LeftMouseButton',.20)
    check('Pause restarts on the straight',hp()==72,state())

    yield from reset()
    down('LeftMouseButton',True)
    try:
        yield from play_time(.20)
        check('Partial hold waits for release',hp()==100 and prop('LabStance')=='CHARGING',state())
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.067)
    check('Partial hold cancels without contact',hp()==100 and prop('Health')==100 and
          prop('LabStance')=='READY' and not slap_levels(),state())
    yield from tap('LeftMouseButton',.18)
    check('Tap after cancellation still jabs once',hp()==86 and prop('Health')==100,state())

    yield from tap('BackSpace',.24)
    down('LeftMouseButton',True)
    try:
        yield from play_time(.55)
        check('Near-full hold has not loaded yet',prop('LabStance')=='CHARGING',state())
    finally:
        down('LeftMouseButton',False)
    trace=[]
    for _ in range(24):
        yield 0
        trace.append(prop('LabStance'))
    check('No ghost release just below full charge',set(trace[:2])<=set(('CHARGING','READY','STAND'))
          and set(trace[2:])<=set(('READY','STAND')) and not slap_levels(),trace)

    stage.d.set_editor_property('LabAttackDrill',6)
    yield from reset()
    yield from play_time(.22)
    yield from tap('LeftMouseButton',0)
    yield from stage.until(lambda:hp()<100,.25)
    cover=wrist('r')
    span=(arms.get_bone_location_by_name('middle_03_r',u.BoneSpaces.WORLD_SPACE)-
          arms.get_bone_location_by_name('hand_r',u.BoneSpaces.WORLD_SPACE)).length()
    check('Red windup keeps rear fist in cover',hp()==86 and cover[0]<26 and span<10.5,[cover,span,state()])
    yield from play_time(.80)
    check('No free parry on red after a straight',prop('Health')==72,state())

    # Take both kinds of blow while charging, holding and swinging.
    for drill,contact,damage in ((2,.43,18),(6,.54,28)):
        stage.d.set_editor_property('LabAttackDrill',drill)
        for phase in ('CHARGING','CHARGED','HEAVY'):
            yield from tap('BackSpace',.24)
            try:
                if phase!='CHARGING':
                    pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
                    down('LeftMouseButton',True)
                    yield from play_time(.87)
                stage.pos(post.x+112,post.y)
                pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
                yield from stage.until(lambda:prop('LabAlert')=='Chase',2)
                origin=stage.p.get_actor_location()
                if phase=='CHARGING':
                    down('LeftMouseButton',True)
                if phase=='HEAVY':
                    yield from play_time(contact-.085)
                    down('LeftMouseButton',False)
                yield from stage.until(lambda:prop('Health')<100,.80)
                case=phase+' / '+str(drill)
                if drill==2:
                    check('White deals damage without launching or cancelling '+case,
                          prop('Health')==82 and hp()==100 and prop('LabStance')==phase
                          and not pc.is_move_input_ignored() and not stage.p.character_movement.is_falling(),state())
                    if phase!='HEAVY':
                        yield from stage.until(lambda:prop('LabStance')=='CHARGED',.35)
                        down('LeftMouseButton',False)
                    yield from stage.until(lambda:hp()<100,.30)
                    check('White allows one full palm '+case,hp()==68 and prop('LabStance')=='HEAVY',state())
                    continue
                check('Interrupted '+case,prop('Health')==100-damage and hp()==100 and
                      prop('LabStance') not in ('CHARGING','CHARGED','HEAVY') and
                      pc.is_move_input_ignored()==(drill==6),state())
                yield from play_time(.12)
                check('Hold cannot resume on its own '+case,
                      prop('LabStance') not in ('CHARGING','CHARGED','HEAVY') and hp()==100,state())
            finally:
                down('LeftMouseButton',False)
            yield from play_time(.34)
            check('No ghost punch on release '+case,hp()==100 and not pc.is_move_input_ignored()
                  and prop('LabStance') not in ('HEAVY','L JAB','CHARGING','CHARGED'),state())

    # Chain 17 ends in a heavy white front kick. It does heavy damage but
    # must not punch through the same armour that covered the opener.
    stage.d.set_editor_property('LabAttackDrill',17)
    yield from reset()
    down('LeftMouseButton',True)
    try:
        yield from stage.until(lambda:prop('Health')<100,.84)
        check('White combo opener keeps the windup',prop('Health')==82 and
              prop('LabStance') in ('CHARGING','CHARGED'),state())
        yield from stage.until(lambda:prop('Health')<82,1.25)
        check('Heavy white kick is still white',prop('Health')==54 and prop('LabStance')=='CHARGED'
              and not pc.is_move_input_ignored() and not stage.p.character_movement.is_falling(),state())
    finally:
        down('LeftMouseButton',False)
    yield from stage.until(lambda:hp()<100,.30)
    check('One charged palm after both hits',hp()==68 and prop('LabStance')=='HEAVY',state())
    stage.d.set_editor_property('LabAttackDrill',6)

    # A full charge plus release takes longer than the new red opener.
    # Begin charging before entering reach, then release into the live warning.
    yield from tap('BackSpace',.24)
    pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
    down('LeftMouseButton',True)
    try:
        yield from play_time(.76)
        stage.pos(post.x+112,post.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:prop('LabAlert')=='Chase',2)
        def red_warning():
            return any(light.get_editor_property('intensity')>0 and
                       light.get_editor_property('light_color').r>light.get_editor_property('light_color').b
                       for light in sentry().get_components_by_class(u.PointLightComponent))
        yield from stage.until(red_warning,.40)
        yield from play_time(.095)
        check('Live red warning before release',red_warning(),state())
        loaded=wrist('r')
        check('Full hold never autofires',hp()==100 and prop('LabStance')=='CHARGED',[loaded,state()])
        yield from shot('charge-ready')
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.20)
    hit=wrist('r')
    check('Release drives heavy forward',hp()==68 and prop('LabStance')=='HEAVY' and
          hit[0]>loaded[0]+4 and hit[1]<loaded[1]-3,[loaded,hit,state()])
    yield from shot('charge-hit')
    check('Contact cannot extinguish red',red_warning() and prop('Health')==100,state())
    yield from stage.until(lambda:prop('Health')<100,.48)
    check('Red strikes through a 32 damage slap',hp()==68 and prop('Health')==72 and
          pc.is_move_input_ignored() and prop('LabStance')=='STAGGER',state())
    yield from reset()
    down('LeftMouseButton',True)
    try:
        yield from play_time(.48)
        yield from tap('LeftControl',.05)
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.3)
    check('Dodge abandons held punch',hp()==100 and prop('LabStance') not in ('HEAVY','CHARGED'),state())
    yield from reset()
    down('LeftMouseButton',True)
    try:
        yield from play_time(.48)
        yield from tap('BackSpace',.16)
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.3)
    check('Retry discards a charged strike',prop('LabStance')=='STAND' and hp()==100,state())
    stage.d.set_editor_property('LabAttackDrill',2)
    yield from reset()
    yield from tap('LeftMouseButton',.045)
    yield from tap('LeftMouseButton',.46)
    check('One buffered click produces one follow-up',hp()==68 and prop('Health')==100,state())
    yield from reset()
    yield from tap('LeftMouseButton',.05)
    yield from tap('BackSpace',.36)
    check('Retry clears the contact pose',hp()==100 and prop('LabStance')=='STAND' and rate()==1,state())


if __name__=='__main__':
    stage.run=run
    stage.start()
