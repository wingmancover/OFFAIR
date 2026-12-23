"""Rendered Motion Lab punch targets, local hit stop, fault and unassisted knockout."""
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
        yield from tap('LeftMouseButton',0)
        low=wrist('l')[2]
        def joint(name):
            return arms.get_bone_location_by_name(name,u.BoneSpaces.WORLD_SPACE)
        def span(s):
            return (joint('middle_03_'+s)-joint('hand_'+s)).length()
        check_out=0
        open_span=0
        while hp()==prior and clock()-start<.33:
            low=min(low,wrist('l')[2])
            if number==1:
                check_out=max(check_out,-wrist('l')[1])
                open_span=max(open_span,span('l'))
            yield 0
        check('Beat '+str(number),hp()==expected and prop('Health')==100,state())
        hit=clock()
        side='r' if number%2 else 'l'
        first=wrist(side)
        guard=wrist('l' if side=='r' else 'r')
        elbow=joint('lowerarm_'+side)
        axis=joint('hand_'+side)-elbow
        palm=joint('middle_01_'+side)-joint('hand_'+side)
        line=axis.dot(palm)/max(.01,axis.length()*palm.length())
        edge=joint('index_01_'+side)-joint('pinky_01_'+side)
        vertical=edge.dot(lens.get_up_vector())/max(.01,edge.length())
        tip=joint('middle_03_'+side)-joint('hand_'+side)
        if number in (1,4):
            check('Stacked vertical fist '+str(number),line>.93 and vertical>.7 and span(side)<10.5,
                  [line,vertical,span(side)])
        elif number==2:
            across=tip.dot(lens.get_right_vector())
            check('Open cutting edge crosses the torso',line>.78 and across>9 and
                  abs(tip.dot(lens.get_up_vector()))<5 and span(side)>11,[line,across,span(side),first])
        else:
            rise=tip.dot(lens.get_up_vector())
            check('Rising palm below the chin',line>.60 and rise>8 and span(side)>11,
                  [line,rise,span(side),first])
        rear='r' if side=='l' else 'l'
        if number==1:
            check('Left palm checks the incoming arm',open_span>11 and guard[1]<-12 and guard[0]>25,
                  [guard,check_out,open_span])
        else:
            check('Support hand draws low on lift and high on cut and short punch '+str(number),
                  (guard[2]<-10 if number==3 else guard[2]>-8) and abs(guard[1])>8 and
                  guard[0]>28 and span(rear)>11, [guard,first,span(rear)])
        if number==4:
            clearance=(joint('middle_03_r')-joint('middle_01_l')).dot(lens.get_right_vector())
            check('Right palm leaves the short punch clear',clearance>6,clearance)
            check('Coil then drive into the chest',low<first[2]-2 and first[0]>36,[low,first])
        if save:
            yield from shot('contact-'+str(number))
        cursor=pose()
        while abs(pose()-cursor)<.001 and clock()-hit<.15:
            yield 0
        elapsed=clock()-hit
        target=(.040,.055,.067,.100)[number-1]
        check('Local contact hold '+str(number),abs(elapsed-target)<.021 and rate()==1 and
              not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),[elapsed,cursor,first,state()])
        if number==2:
            furthest=first[1]
            while clock()-hit<target+.082:
                furthest=max(furthest,wrist('l')[1])
                yield 0
            check('Cut carries right after impact',furthest>first[1]+3,[first,furthest])
        if number==3:
            width=0
            high=first[2]
            while clock()-hit<target+.18:
                high=max(high,wrist('r')[2])
                width=max(width,(mesh().get_socket_location('hand_l')-mesh().get_socket_location('hand_r')).length())
                yield 0
            check('Palm carries upward and opens the guard',high>first[2]+2 and width>48,[first,high,width])
            check('Left chambers and right stays open for last beat',span('l')<10.5 and span('r')>11,
                  [span('l'),span('r')])
        if save:
            yield from shot('beat-'+str(number))
        while clock()-start<.38:
            yield 0
        return first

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
                if move not in ('R JAB','L CUT','R PALM','L SHORT'): continue
                if not samples or samples[-1][0]!=move:
                    samples.append([move,0,0,hp()])
                entry=samples[-1]
                # Measure the guard on the same frame as the striking wrist's
                # furthest reach. The lead hand extends again during recovery.
                pair=(wrist('r')[0],wrist('l')[0])
                striking=0 if move.startswith('R ') else 1
                if pair[striking]>entry[1+striking]:
                    entry[1:3]=pair
                entry[3]=hp()
                # Sample the full short punch, not the first tick past 30 cm.
                if len(samples)==4 and entry[2]>36 and (miss or hp()==20): break
        finally:
            down('LeftMouseButton',False)
        check('Rapid clicks alternate both hands '+('on misses' if miss else 'on hits'),
              [row[0] for row in samples[:4]]==['R JAB','L CUT','R PALM','L SHORT'] and
              all(row[1+i%2]>35 and row[1+i%2]>row[2-i%2]+1 for i,row in enumerate(samples[:4]))
              and hp()==(100 if miss else 20),samples)
        if miss:
            check('No outward palm check when swinging into space',samples[0][2]<26,samples[0])

    # Let the alert transition settle before measuring the open guard.
    yield from reset()
    yield from stage.until(lambda:prop('LabStance')=='READY',.45)
    yield from play_time(.08)
    left,right=wrist('l'),wrist('r')
    check('Lead hand forward and higher than rear guard',left[0]>right[0]+8 and left[2]>right[2]+2
          and left[1]<-6 and right[1]>6,[left,right])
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
        check('Open fingers and supported wrist '+side,span.length()>12 and rise>6 and align>.82,
              [round(x,2) for x in (span.length(),rise,align)])
        # Test in camera space. The rear hand crosses the centre line only
        # below the opponent's shoulders. Keep its fingers inside the frame.
        pos=[round(x,2) for x in (depth,lateral,height)]
        if side=='l':
            normal=(joint('index_01')-joint('pinky_01')).cross(along)
            tilt=normal.dot(lens.get_up_vector())/normal.length()
            check('Lead palm up and clear of aim',depth>42 and lateral<-.27*depth
                  and height<-.09*depth and tilt>.25,pos+[round(tilt,2)])
        else:
            check('Rear guard crosses low towards lead arm',depth>24 and lateral<0
                  and -.32*depth<height<-.16*depth,pos)
    yield from shot('ready-centre')
    yield from mash(True)
    yield from mash(False)
    yield from reset()
    yield from play_time(.22)
    hands=[]
    for n,health in enumerate([86,68,48,20],1):
        hands.append((yield from punch(n,health,True)))
    check('Ground punches carry well past the ready hand',min(w[0] for w in hands)>30,hands)
    check('High opening, lower cut and rising palm above final strike',
          hands[0][2]>hands[1][2]+2 and hands[2][2]>hands[3][2]+1.5 and
          hands[1][1]<-3 and hands[2][1]>0,hands)
    yield from play_time(.95)
    landed=sentry().get_actor_location()
    check('Short punch moves the actual guard back on clear floor',55<post.x-landed.x<65 and abs(landed.y-post.y)<3,
          [str(post),str(landed)])
    check('Short punch leaves the player outside grapple reach','Finish' not in prop('PromptText'),state())
    stage.pos(landed.x+112,landed.y)
    yield from play_time(.08)
    head=mesh().get_socket_location('head').z-post.z
    check('Damaged guard sinks and stops fighting',head<139 and hp()==20 and 'Finish' in prop('PromptText')
          and prop('Health')==100,[head,state()])
    yield from tap('MiddleMouseButton',.12)
    check('Lock follows low guard',pc.is_look_input_ignored() and lens.get_forward_vector().z<-.35,
          [state(),lens.get_forward_vector().z])
    yield from shot('fault')
    yield from tap('LeftMouseButton',.19)
    heights=[]
    for _ in range(9):
        heights.append(round(mesh().get_socket_location('head').z-post.z,1))
        yield 0
    check('Follow-up recoils without standing up',max(heights)<139 and max(heights)-min(heights)>3,heights)
    check('No hidden execution at threshold',hp()==6,state())
    yield from tap('LeftMouseButton',.42)
    check('Punch defeats weak guard without E',hp()==0 and mesh().is_simulating_physics('pelvis')
          and not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),state())

    stage.pos(post.x+155,post.y)
    down('LeftMouseButton',True)
    try:
        yield from play_time(.55)
        check('Can wind while the sentry is down',hp()==0 and prop('LabStance')=='CHARGED',state())
        yield from stage.until(lambda:hp()==100,5.5)
        check('Respawn cancels winding without releasing a jab',
              prop('LabStance') not in ('R JAB','CHARGED','HEAVY'),state())
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.2)
    check('Old charge cannot hit a new sentry',hp()==100,state())

    yield from reset()
    yield from tap('LeftMouseButton',.26)
    down('LeftMouseButton',True)
    try:
        yield from play_time(.46)
        loaded=wrist('l')
        check('Second beat chambers the left fist',hp()==86 and prop('LabStance')=='CHARGED',
              [loaded,state()])
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.035)
    start=wrist('l')
    check('Release keeps the left wrist on its arc',max(abs(x-y) for x,y in zip(loaded,start))<4,
          [loaded,start,state()])
    yield from play_time(.16)
    check('Charged follow-up hits once',hp()==54 and prop('Health')==100,[wrist('l'),state()])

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
    yield from play_time(.16)
    check('Early release jabs once',hp()==86 and prop('Health')==100,state())

    stage.d.set_editor_property('LabAttackDrill',6)
    yield from reset()
    yield from play_time(.22)
    yield from tap('LeftMouseButton',0)
    yield from stage.until(lambda:hp()<100,.25)
    cover=wrist('l')
    span=(arms.get_bone_location_by_name('middle_03_l',u.BoneSpaces.WORLD_SPACE)-
          arms.get_bone_location_by_name('hand_l',u.BoneSpaces.WORLD_SPACE)).length()
    check('Red windup keeps the lead hand closed in cover',
          hp()==86 and cover[0]<26 and span<10.5,[cover,span,state()])
    yield from play_time(.80)
    check('No free parry on red after a straight',prop('Health')==72,state())

    yield from reset()
    down('LeftMouseButton',True)
    try:
        yield from play_time(.49)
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
    yield from play_time(.35)
    check('Power strike cannot cancel a red hammer',hp()==68 and prop('Health')==72,state())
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
