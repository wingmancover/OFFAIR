"""Short melee rules in the isolated map. UE input edges, fixed starts, no GM."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import solo_drill
from validate_motion_lab import (stage, check, prop, down, play_time, tap, position, face,
                                 shot, link_camera, mouse_aim, wheel_select, first_person_arms)

stage.OUT = Path(__file__).resolve().parents[2]/'Saved/LabSlipPIE'
stage.report['input'] = 'PIE key edges, staged positions and drill selection. No physical keyboard.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from solo_drill()
    pc = stage.pc
    rate = lambda: u.GameplayStatics.get_global_time_dilation(stage.w)
    mode = lambda: prop('LabStance')
    hp = lambda: prop('LabSentryHealth')
    mesh = lambda: sentry().skeletal_mesh_component
    free = lambda: not pc.is_look_input_ignored() and not pc.is_move_input_ignored()
    state = lambda: [mode(), prop('LabTactic'), prop('PromptText'), hp(), prop('Health'), rate()]
    yield from tap('BackSpace', .18)
    post = sentry().get_actor_location()
    check('No battery hit box', not sentry().get_components_by_class(u.BoxComponent))
    check('Fists at spawn', prop('LabTool')==1 and not prop('LabDiscReady'))
    yield from tap('Two')
    check('No melee blade shortcut', prop('LabTool')==1)
    yield from wheel_select('wheel-fists', -30, 0, 1)
    yield from wheel_select('wheel-locked', 30, 0, 1)
    yield from play_time(.12)
    lens = stage.p.get_component_by_class(u.CameraComponent)
    fov = lens.field_of_view
    view_scale = lens.get_editor_property('first_person_scale')
    down('RightMouseButton', True)
    try:
        yield from play_time(.35)
        check('No knife zoom', abs(lens.field_of_view-fov)<.5)
        yield from tap('LeftMouseButton', .10)
        check('RMB and LMB still punch', 'JAB' in mode() and prop('LabTool')==1, state())
        yield from play_time(.65)
        check('No thrown pickup or follow-through', not prop('LabDiscReady') and
              prop('LabDisc').get_editor_property('hidden') and not prop('LabDisc').get_actor_enable_collision())
    finally:
        down('RightMouseButton', False)

    def reset(drill, gap=112, *, sample_pose=False):
        stage.d.set_editor_property('LabAttackDrill', drill)
        yield from tap('BackSpace', .20)
        if sample_pose and 'nullrhi' in u.SystemLibrary.get_command_line().lower():
            # Set this before starting the attack. Editing it during playback
            # reinitializes the animation instance on this component.
            mesh().set_editor_property('visibility_based_anim_tick_option',
                                       u.VisibilityBasedAnimTickOption.ALWAYS_TICK_POSE_AND_REFRESH_BONES)
        stage.pos(post.x+gap, post.y)
        pc.set_control_rotation(u.Rotator(yaw=180, pitch=-10))
        yield from stage.until(lambda: prop('LabAlert')=='Chase', 2)

    yield from tap('BackSpace', .17)
    stage.pos(post.x-150, post.y)
    pc.set_control_rotation(u.Rotator(yaw=180))
    yield from tap('LeftMouseButton', .04)
    check('Nearby whiff prompts investigation', prop('LabAlert')=='Investigate' and hp()==100, state())

    arms=first_person_arms(stage.p)
    bone=lambda name: arms.get_bone_location_by_name(name,u.BoneSpaces.WORLD_SPACE)
    clock=lambda: u.GameplayStatics.get_time_seconds(stage.w)

    def joint(name):
        ray=bone(name)-lens.get_world_location()
        return (ray.dot(lens.get_forward_vector()),ray.dot(lens.get_right_vector()),ray.dot(lens.get_up_vector()))

    def dodge_pose(label):
        side='r' if label=='D' else 'l'
        other='l' if side=='r' else 'r'
        lead=joint('hand_'+side)
        trail=joint('hand_'+other)
        spread=(bone('middle_03_'+side)-bone('hand_'+side)).length()
        check('Low open sweep '+label, lead[0]>25 and lead[2]<-9 and
              trail[2]<-23 and spread>10, [lead,trail,spread])

    def travel(direction, x=400):
        yield from tap('BackSpace', .24)
        stage.pos(x,0)
        pc.set_control_rotation(u.Rotator())
        yield from play_time(.14)
        start = stage.p.get_actor_location()
        base_fov=lens.field_of_view
        label=direction or 'neutral'
        if direction:
            down(direction, True)
        down('LeftControl', True)
        try:
            yield from play_time(.09)
            if direction:
                down(direction, False)
            check('Dodge begins '+label, mode()=='DODGE', state())
            if direction in ('A','D','S','W'):
                dodge_pose(direction)
                check('Burst widens view '+direction,lens.field_of_view>base_fov+7,
                      [base_fov,lens.field_of_view])
                yield from shot('dodge-'+direction)
            yield from play_time(.28)
            move = stage.p.get_actor_location()-start
            if direction in ('A','D'):
                check('Real lateral travel '+label, 118<move.y*(1 if direction=='D' else -1)<137
                      and abs(move.x)<10 and free(), str(move))
            elif x<100:
                check('Wall stops swept movement', -38<move.x<0 and free(), str(move))
            elif direction=='W':
                check('Real forward travel', 118<move.x<137 and abs(move.y)<10 and free(), str(move))
            else:
                check('Real backward travel '+label, -137<move.x<-118 and abs(move.y)<10 and free(), str(move))
            yield from play_time(.55)
            check('Dodge view recovers '+label,abs(lens.field_of_view-base_fov)<.6 and
                  abs(pc.get_control_rotation().yaw)<.01,[base_fov,lens.field_of_view,str(pc.get_control_rotation())])
            check('Held Ctrl does not repeat '+label,
                  (stage.p.get_actor_location()-start-move).length()<4 and free(),state())
        finally:
            down('LeftControl',False)
            if direction:
                down(direction,False)

    yield from tap('BackSpace', .24)
    still=stage.p.get_actor_location()
    yield from tap('LeftAlt', .06)
    check('Alt retired', mode()!='DODGE' and (stage.p.get_actor_location()-still).length()<2,state())
    yield from tap('C', .24)
    check('C enters sneak without a dodge', mode()=='SNEAK' and stage.p.is_crouched,state())
    yield from tap('C', .24)
    check('C stands back up', not stage.p.is_crouched and mode()=='STAND',state())
    yield from tap('RightControl', .065)
    check('Right Ctrl also dodges',mode()=='DODGE' and not stage.p.is_crouched,state())

    for direction in ('A','D','S','','W'):
        yield from travel(direction)
    yield from travel('',88)

    yield from tap('BackSpace', .24)
    yield from tap('LeftControl', .33)
    mark = stage.p.get_actor_location()
    yield from tap('LeftControl', .08)
    check('Cooldown rejects a second press', (stage.p.get_actor_location()-mark).length()<3 and free(),state())
    yield from tap('BackSpace', .24)
    yield from tap('LeftControl', .01)
    yield from tap('BackSpace', .20)
    check('Reset during dodge restores movement',free() and prop('LabTool')==1, state())

    yield from reset(2)
    yield from play_time(.55)
    check('An undodged punch still hits', prop('Health')==82 and rate()==1, state())

    def slip(auto=False):
        down('LeftControl', True)
        try:
            yield from stage.until(lambda: mode()==('STEP IN' if auto else 'PERFECT'), .28)
        finally:
            down('LeftControl', False)

    def warning():
        lights=sentry().get_components_by_class(u.PointLightComponent)
        return max((light.get_editor_property('intensity') for light in lights
                    if light.get_editor_property('light_color').r>light.get_editor_property('light_color').b),
                   default=0)

    # Drill 6 is the only red chain. Check the other starts and a non-red heavy follow-up.
    for drill in range(1,18):
        if drill==6:
            continue
        yield from reset(drill)
        yield from play_time(.10)
        yield from tap('LeftMouseButton',.52)
        check('Cancel unlit opener '+str(drill), hp()==86 and prop('Health')==100 and warning()==0, state())

    yield from reset(17)
    yield from play_time(.77)
    stage.pos(post.x+112,post.y)
    yield from tap('LeftMouseButton',.65)
    check('Cancel second-beat front kick', hp()==86 and prop('Health')==82 and warning()==0, state())

    yield from reset(14)
    pc.set_control_rotation(u.Rotator(yaw=180, pitch=-29))
    movement=stage.p.get_component_by_class(u.CharacterMovementComponent)
    down('SpaceBar',True)
    try:
        yield from stage.until(lambda: movement.is_falling(),.2)
    finally:
        down('SpaceBar',False)
    yield from tap('LeftMouseButton',.035)
    check('Air uses normal jab',mode()=='L JAB' and movement.is_falling(),state())
    yield from shot('air-jab')
    yield from play_time(.18)
    check('No extra aerial damage',hp() in (100,86),state())
    yield from tap('BackSpace',.56)
    check('Reset clears air punch',hp()==100 and mode()=='STAND' and free() and rate()==1,state())

    # Test the step-in before the opponent reaches the normal contact distance.
    yield from reset(3,141)
    yield from play_time(.09)
    yield from tap('LeftMouseButton',.40)
    check('Interrupt approaching combo',hp()==86 and prop('Health')==100, state())

    # Inside the extended normal reach, a jab should still interrupt an unlit start.
    yield from reset(3,128)
    yield from play_time(.11)
    check('No red cue on plain combo', warning()==0 and '[CTRL]' in prop('PromptText'),state())
    yield from tap('LeftMouseButton',.12)
    yield from play_time(.34)
    check('Jab interrupts combo before first contact',hp()==86 and prop('Health')==100 and rate()==1,state())

    def eyes():
        return [light.intensity for light in sentry().get_components_by_class(u.PointLightComponent)
                if str(light.get_attach_socket_name())=='head']
    check('No eye flash on white strike',eyes()==[0,0],eyes())
    yield from reset(6)
    samples=[]
    start=clock()
    while clock()-start<.60:
        samples.append([round(clock()-start,3),round(warning(),3),*[round(x,4) for x in eyes()]])
        yield 0
    stage.report['eyes']=samples
    peak=max(range(len(samples)),key=lambda i:samples[i][2])
    boundary=next(i for i,row in enumerate(samples) if row[1]>=39.5)
    check('Two red eyes peak at the perfect dodge opening and fade by contact',
          abs(peak-boundary)<=1 and samples[peak][2]>1.5 and samples[-1][2:]==[0,0]
          and all(row[2]==row[3] for row in samples)
          and all(a[2]<=b[2] for a,b in zip(samples,samples[1:peak+1]))
          and all(a[2]>=b[2] for a,b in zip(samples[peak:],samples[peak+1:])),samples[::3])
    yield from reset(6)
    yield from play_time(.19)
    early=warning()
    yield from shot('red-early')
    yield from tap('LeftMouseButton',.08)
    check('Hammer takes damage and continues',hp()==86 and warning()>early>0,state())
    yield from stage.until(lambda: warning()>33,.62)
    yield from shot('red-release')
    yield from play_time(.32)
    check('Hammer connects and light goes out',warning()==0 and prop('Health')==72,state())
    yield from shot('red-hurt')

    # An ordinary dodge avoids contact but never grants a step, slow-mo or counter.
    for drill, wait, forward in [(2,.194,False), (2,.194,True), (6,.304,False)]:
        label=('forward ' if forward else 'back ')+str(drill)
        yield from reset(drill)
        yield from play_time(wait)
        if forward:
            down('W',True)
        down('LeftControl', True)
        try:
            yield from stage.until(lambda: mode()=='DODGE',.10)
            yield from play_time(.25)
            check('Ordinary dodge avoids only '+label,rate()==1 and prop('Health')==100
                  and mode()!='PERFECT' and 'Counter' not in prop('PromptText'),state())
        finally:
            down('LeftControl', False)
            if forward:
                down('W',False)
        yield from tap('LeftMouseButton', .045)
        check('No ordinary bonus strike '+label,free() and rate()==1 and
              mode() not in ('STEP IN','COUNTER','TAKEDOWN','THROW','CLASH'),state())

    # Three real hits leave 48 HP. Wait for the next animation to start.
    def prime(drill):
        yield from reset(2, sample_pose=drill==6)
        for _ in range(3):
            yield from tap('LeftMouseButton',.31)
        check('Before counter '+str(drill),hp()==48 and 'Finish' not in prop('PromptText'),state())
        stage.d.set_editor_property('LabAttackDrill',drill)
        yield from stage.until(lambda:mesh().get_position()>.91,.67)
        yield from stage.until(lambda:mesh().get_position()<.12,.55)

    yield from reset(2)
    yield from play_time(.325)
    original_grade=lens.get_editor_property('post_process_settings').get_editor_property('vignette_intensity')
    yield from slip()
    check('Perfect dodge slows to one fifth',mode()=='PERFECT' and .19<rate()<.21,state())
    start=clock()
    yield from play_time(.051)
    check('Focus persists without an attack',rate()<.21 and prop('Health')==100,state())
    yield from shot('perfect-dodge-2')
    yield from stage.until(lambda:rate()==1,.4)
    interval=(clock()-start)/.2
    grade=lens.get_editor_property('post_process_settings').get_editor_property('vignette_intensity')
    check('Timeout restores speed and grade',abs(interval-.65)<.035 and
          abs(grade-original_grade)<.001 and not pc.is_look_input_ignored(),[interval,grade,original_grade,state()])
    # The 215 ms physical dodge can outlast the last slow frame by up
    # to 85 ms. It must still release movement on the original schedule.
    yield from stage.until(free,.10)
    check('Dodge releases movement',free() and rate()==1,state())
    yield from tap('E',.04)
    check('Expired dodge does not pull back',hp()==100 and free()
          and mode() not in ('STEP IN','COUNTER','TAKEDOWN','THROW','CLASH') and
          'Slap' not in prop('PromptText'),state())

    yield from reset(6,190)
    down('W',True)
    try:
        yield from tap('LeftControl',.025)
    finally:
        down('W',False)
    yield from play_time(.19)
    yield from tap('LeftMouseButton',0)
    yield from stage.until(lambda:hp()<100,.14)
    check('Early forward dodge only allows a jab',hp()==86 and free() and rate()==1,state())
    yield from stage.until(lambda:prop('Health')<100,.22)
    check('Early dodge and jab leave the red strike live',
          hp()==86 and prop('Health')==72 and mode()=='STAGGER',state())

    yield from reset(2)
    yield from play_time(.325)
    down('W', True)
    try:
        yield from slip()
    finally:
        down('W', False)
    gap=stage.p.get_actor_location()-sentry().get_actor_location()
    check('Forward stops at the sentry and earns a slap',64<math.hypot(gap.x,gap.y)<102
          and prop('Health')==100 and 'Slap' in prop('PromptText'),[str(gap),state()])
    mark=stage.p.get_actor_location()
    yield from tap('E',.01)
    check('Perfect E at full health cannot kill',mode()=='PERFECT' and hp()==100 and .19<rate()<.21,state())
    yield from tap('LeftMouseButton',.08)
    delta=stage.p.get_actor_location()-mark
    check('Forward counter stays in place',mode()=='COUNTER' and rate()==1 and delta.length()<4,[str(delta),state()])
    yield from play_time(.44)
    check('White perfect counter leaves 60',hp()==60 and 'Finish' not in prop('PromptText'),state())

    stage.d.set_editor_property('LabFinishDrill',4)
    # The red fist clash does not require a free shoulder-throw landing lane.
    yield from prime(6)
    yield from play_time(.41)
    yield from slip(auto=True)
    shutter=prop('TutorialGate')
    saved=shutter.get_actor_transform()
    try:
        shutter.set_actor_location(post+u.Vector(-105,0,195),False,True)
        yield from play_time(.34)
        check('Blocked landing still allows fist clash',mode()=='CLASH' and hp()==48 and not free(),state())
        yield from stage.until(lambda:hp()==0 and free(),2.8)
        check('Wall clash completes once and releases input',hp()==0 and rate()==1 and free(),state())
    finally:
        shutter.set_actor_transform(saved,False,True)

    yield from reset(2)
    yield from play_time(.30)
    down('LeftControl', True)
    try:
        yield from stage.until(lambda:stage.p.get_actor_location().x>post.x+162,.10)
        down('E', True)
        try:
            check('E held before perfect contact',rate()==1 and mode()=='DODGE',state())
            yield from stage.until(lambda:mode()=='PERFECT',.18)
            yield from play_time(.05)
            check('Held E cannot spend perfect dodge',hp()==100 and mode()=='PERFECT',state())
        finally:
            down('E', False)
    finally:
        down('LeftControl', False)
    yield from play_time(.012)
    down('E',True)
    yield from play_time(.018)
    down('E',False)
    check('Fresh E also respects the HP gate',mode()=='PERFECT' and .19<rate()<.21 and hp()==100,state())

    # Cover appearing after contact cannot be crossed by the step.
    yield from reset(2)
    yield from play_time(.325)
    yield from slip()
    yield from play_time(.08)
    start=stage.p.get_actor_location()
    try:
        shutter.set_actor_location(post+u.Vector(112,0,195),False,True)
        yield from tap('LeftMouseButton',.12)
        check('Screened attacker blocks counter',hp()==100 and free() and rate()==1
              and stage.p.get_actor_location().x>=start.x-1 and mode()!='TAKEDOWN',state())
    finally:
        shutter.set_actor_transform(saved,False,True)

    # An attack held across the dodge cannot spend the new opportunity.
    yield from reset(2)
    yield from play_time(.325)
    down('LeftMouseButton', True)
    try:
        yield from slip()
        yield from play_time(.085)
        check('Held LMB cannot spend the slap',hp()==100 and mode()=='PERFECT',state())
    finally:
        down('LeftMouseButton', False)

    def punches(label,duration):
        half=math.tan(math.radians(lens.get_editor_property('first_person_field_of_view')/2))
        peaks=[]
        hits=[]
        pitch=[]
        xs=[]
        ys=[]
        gaps=[]
        initial=before=hp()
        end=clock()+duration
        while clock()<end:
            if hp()!=before:
                hits.append(before-hp())
                before=hp()
            l,r=joint('middle_01_l'),joint('middle_01_r')
            lead='l' if l[0]>r[0] else 'r'
            if max(l[0],r[0])>40 and (not peaks or peaks[-1][0]!=lead):
                peaks.append((lead,round(clock()+duration-end,3)))
            if peaks and len(peaks)<11 and min(l[0],r[0])>0:
                pitch.append((pc.get_control_rotation().pitch+180)%360-180)
                xs.append(max(abs(a[1]/(a[0]*half)) for a in (l,r)))
                ys.append(max(abs(a[2]/(a[0]*half)) for a in (l,r)))
                gaps.append((r[1]/r[0]-l[1]/l[0])/half)
            yield 0
        expected='lr'*5+'l' if label=='mat' else 'lr'*6
        check('Alternating chain '+label, ''.join(s for s,t in peaks)==expected
              and peaks[9][1]-peaks[0][1]<.92 and peaks[10][1]-peaks[9][1]>.16
              and (label=='mat' or peaks[11][1]-peaks[10][1]>.22),peaks)
        check('Both hands in frame '+label, len(xs)>30 and max(xs)<.68 and max(ys)<.34 and min(gaps)>.04,
              [len(xs),max(xs,default=0),max(ys,default=0),min(gaps,default=0)])
        check('Stable focus '+label, max(pitch)-min(pitch)<5, [min(pitch),max(pitch)])
        check('One lethal hit '+label, hits==[initial], hits)

    for drill, wait in [(2,.325), (14,.44), (6,.41)]:
        stage.d.set_editor_property('LabFinishDrill',4 if drill==6 else 1)
        yield from prime(drill)
        yield from play_time(wait)
        yield from slip(auto=True)
        check('Automatic low-health entry '+str(drill), prop('Health')==100 and rate()==1 and
              not prop('PromptText'),state())
        expected='CLASH' if drill==6 else 'TAKEDOWN'
        check('No punch before '+expected,mode()=='STEP IN' and hp()==48 and rate()==1,state())
        yield from stage.until(lambda:mode()==expected,.22)
        check('Correct finisher '+str(drill),
              mode()==expected and rate()==1 and hp()==48 and not free(), state())
        if drill!=6:
            yield from punches('white-'+str(drill),2.38)
            check('Standing chain releases control '+str(drill),hp()==0 and free() and rate()==1,state())
            continue
        yield from stage.until(lambda:mesh().get_position()>=1,.48)
        contact=clock()
        yield from play_time(.032)
        eye=lens.get_world_location()
        ray=bone('middle_01_r')-eye
        view=pc.get_control_rotation().get_forward_vector()
        scale=math.tan(math.radians(lens.field_of_view/2))/math.tan(math.radians(lens.get_editor_property('first_person_field_of_view')/2))
        ray=ray*scale+view*(ray.dot(view)*(1-scale))
        target=mesh().get_socket_location('middle_01_r')-eye
        error=(target-ray*(target.dot(view)/ray.dot(view))).length()
        check('Right fists align '+str(drill),error<3 and target.dot(view)>12 and hp()==48,
              [round(error,2),round(target.dot(view),1),state()])
        yield from shot('fist-contact-'+str(drill))
        yield from play_time(.245)
        check('Clash sustains contact before the kick',abs(mesh().get_position()-1)<.002
              and hp()==48 and mode()=='CLASH',[clock()-contact,state()])
        yield from stage.until(lambda:mesh().get_position()>=1.22,.45)
        yield from shot('clash-load')
        # Use the rendered, dipped camera. The control aim stays level, so
        # a bone-space rise alone also passed when the knee hid the boot.
        def shin():
            ankle=bone('foot_r')
            return ankle+(bone('calf_r')-ankle)*.26
        def kick_frame():
            camera=pc.player_camera_manager
            rot=camera.get_camera_rotation()
            origin=camera.get_camera_location()
            def project(point,fov):
                ray=point-origin
                scale=480/(max(1,ray.dot(rot.get_forward_vector()))*math.tan(math.radians(fov/2)))
                return (round(480+scale*ray.dot(rot.get_right_vector()),1),
                        round(270-scale*ray.dot(rot.get_up_vector()),1))
            fp=lens.get_editor_property('first_person_field_of_view')
            contact=project(shin(),fp)
            pelvis=project(mesh().get_socket_location('pelvis'),lens.field_of_view)
            return [*contact,project(bone('calf_r'),fp)[1],*pelvis,project(bone('ball_r'),fp)[1]]
        # Sample the shoe while it is visible, before it passes behind the
        # hips. The shin is closer to the knee than the ball of the foot.
        yield from stage.until(lambda:mesh().get_position()>=1.25,.28)
        start=kick_frame()
        yield from stage.until(lambda:mesh().get_position()>=1.365,.16)
        low=shin()
        mid=kick_frame()
        yield from stage.until(lambda:mesh().get_position()>=88/60-.0001,.4)
        hit=kick_frame()
        rise=shin()-low
        check('Lower shin rises vertically at contact',rise.z>20 and
              math.hypot(rise.x,rise.y)<rise.z*.4,str(rise))
        check('Shin enters below the guard before contact',
              350<start[1]<525 and start[1]-start[4]>115 and mid[1]-mid[4]>95 and
              all(p[2]>p[1]>p[5] and p[2]-p[5]>50 for p in (start,mid,hit))
              and hit[2]-hit[1]>50,[start,mid,hit])
        check('Shin sweeps up the centre line',start[1]>mid[1]>hit[1] and start[1]-hit[1]>90
              and max(abs(p[0]-p[3]) for p in (start,mid,hit))<40,[start,mid,hit])
        check('Right shin reaches below pelvis after clash',hp()==48 and mode()=='CLASH' and
              .83<clock()-contact<1.01 and 24<hit[1]-hit[4]<100 and abs(hit[0]-hit[3])<22,
              [round(clock()-contact,3),hit,state()])
        joint_at=lambda b:mesh().get_socket_location(b)
        pelvis=joint_at('pelvis')
        foot_z=lambda:min(joint_at('foot_'+s).z for s in ('l','r'))
        floor=foot_z()
        def hips():
            return (joint_at('thigh_l')+joint_at('thigh_r'))*.5
        def aim_error():
            surface=hips()+mesh().get_right_vector()*4-u.Vector(0,0,3)
            return (shin()-surface).length()
        def check_shoe(phase):
            toe=bone('ball_r')-hips()
            ankle=bone('foot_r')-hips()
            rear=mesh().get_right_vector()*-1
            across=toe.dot(mesh().get_forward_vector())
            check('Foot clears the hips behind the shin '+phase,
                  3<ankle.dot(rear)<12 and 16<toe.dot(rear)<30 and abs(across)<8
                  and -20<toe.z<0,[ankle.dot(rear),toe.dot(rear),across,toe.z])
        center=joint_at('calf_l')-joint_at('calf_r')
        center.z=0
        line=(shin()-joint_at('calf_r')).dot(center)/center.dot(center)
        check('Shoe has world depth at impact',abs(lens.get_editor_property('first_person_scale')-1)<.001)
        check('Shin passes between thighs',.25<line<.75 and aim_error()<2,[round(line,2),aim_error()])
        check_shoe('on contact')
        yield from shot('clash-kick')
        yield from stage.until(lambda:mesh().get_position()>=92/60-.0001,.15)
        yield from play_time(.04)
        spread=(joint_at('hand_r')-joint_at('hand_l')).length()
        fold=joint_at('head')-joint_at('pelvis')
        check('Held contact has an extended leg and folded silhouette',
              abs(mesh().get_position()-92/60)<.001 and aim_error()<2 and spread>100
              and fold.z<46 and fold.dot(mesh().get_right_vector())>36
              and (bone('foot_r')-bone('thigh_r')).length()>83,
              [aim_error(),spread,str(fold),mesh().get_position()])
        check_shoe('in the hold')
        yield from shot('clash-snap')
        yield from play_time(.042)
        check('Kick stays seated during impact pause',abs(mesh().get_position()-92/60)<.001
              and aim_error()<2 and not free(),[aim_error(),mesh().get_position()])
        yield from stage.until(lambda:mesh().get_position()>=1.66,.40)
        lift=joint_at('pelvis').z-pelvis.z
        check('Pelvis pops up and both feet clear the deck',lift>15 and foot_z()-floor>18
              and hp()==48 and not free(),[round(lift,1),round(foot_z()-floor,1),state()])
        yield from shot('clash-air')
        for frame in (1.82,1.97,2.20):
            yield from stage.until(lambda:mesh().get_position()>=frame,.36)
            delta=[joint_at('middle_01_'+s)-joint_at('pelvis') for s in ('l','r')]
            front=mesh().get_right_vector()
            check('Both hands cover the lower pelvis '+str(frame),all(
                d.length()<26 and abs(d.z)<12 and d.dot(front)>5 for d in delta)
                and hp()==48 and not free(),[str(d) for d in delta])
            if frame==1.97:
                check('Lands bent over before collapse',abs(foot_z()-floor)<3 and
                      joint_at('head').z-joint_at('pelvis').z<48,state())
                yield from shot('clash-fold')
        yield from stage.until(lambda:hp()==0,.30)
        yield from play_time(.21)
        check('Clash follows fall before releasing control',not free() and
              mesh().is_simulating_physics('pelvis') and joint_at('pelvis').z<pelvis.z-25,state())
        yield from shot('clash-fall')
        yield from stage.until(free,.55)
        check('Finish and return '+str(drill),free() and hp()==0 and mesh().is_simulating_physics('pelvis') and
              abs(lens.get_editor_property('first_person_scale')-view_scale)<.001 and
              prop('Health')==100 and rate()==1,state())

    yield from prime(6)
    yield from play_time(.41)
    yield from slip(auto=True)
    yield from stage.until(lambda:mode()=='CLASH' and mesh().get_position()>=1.459,1.65)
    check('Kick still owns input on contact', hp()==48 and mode()=='CLASH' and not free(), state())
    yield from tap('BackSpace', .21)
    yield from play_time(1.28)
    check('Reset during clash clears controls and contacts', free() and hp()==100 and rate()==1 and
          abs(lens.get_editor_property('first_person_scale')-view_scale)<.001,state())

    yield from reset(2)
    yield from tap('MiddleMouseButton', .22)
    start = stage.p.get_actor_location()
    down('A', True)
    try:
        yield from slip()
    finally:
        down('A', False)
    move = stage.p.get_actor_location()-start
    check('Locked sidestep clears lane', move.y>48 and abs(move.x)<10 and prop('Health')==100,
          [str(move),state()])
    dodge_pose('locked')
    yield from tap('LeftMouseButton', .56)
    check('Locked sidestep counters without an execution',hp()==60 and rate()==1
          and mode()=='COUNTER' and pc.is_look_input_ignored() and not pc.is_move_input_ignored(),state())

    # A late retreat can put the player inside enemy reach but outside grab range.
    yield from reset(6,118)
    yield from play_time(.21)
    stage.pos(post.x+165,post.y)
    yield from play_time(.20)
    yield from slip(auto=True)
    mark=stage.p.get_actor_location()
    progress=[]
    for _ in range(16):
        yield 0
        progress.append([mode(),round((stage.p.get_actor_location()-mark).length(),1)])
        if mode()=='CLASH':
            break
    gap=stage.p.get_actor_location()-sentry().get_actor_location()
    moved=(stage.p.get_actor_location()-mark).length()
    check('Long red auto entry closes smoothly',mode()=='CLASH' and hp()==100 and not free()
          and moved>90 and abs(math.hypot(gap.x,gap.y)-114)<2
          and 4<=sum(m=='STEP IN' for m,x in progress)<=10
          and max(abs(a[1]-b[1]) for a,b in zip(progress,progress[1:]))<38,[progress,str(gap),state()])
    yield from stage.until(lambda:hp()==0 and free(),2.8)
    check('Long red entry releases controls',hp()==0 and free(),state())

    yield from reset(2)
    yield from play_time(.325)
    yield from slip()
    check('Slap offered in focus', .19<rate()<.21 and 'Slap' in prop('PromptText'), state())
    down('LeftMouseButton',True)
    try:
        yield from stage.until(lambda:mode()=='STEP IN',.07)
    finally:
        down('LeftMouseButton',False)
    check('Entry restores speed before contact',rate()==1 and hp()==100 and pc.is_move_input_ignored(),state())
    yield from tap('BackSpace', .28)
    check('Reset restores time and control', hp()==100 and free() and rate()==1, state())

    def seek_guard(gap,label,minimum=1):
        # Sample fresh exchanges, including those where the third or fourth
        # light lands. For the heavy + jab test keep enough HP to avoid stun.
        counts=[]
        for attempt in range(minimum+24):
            yield from reset(0,gap=gap)
            yield from tap('MiddleMouseButton',.03)
            for n,expected in enumerate((86,68,48,20),1):
                yield from tap('LeftMouseButton',.31)
                if hp()!=expected:
                    raise AssertionError((label,attempt,n,counts,state()))
                if prop('LabTactic')=='Guard': break
            else:
                raise AssertionError(('No defence after four lights',label,counts,state()))
            yield from stage.until(lambda:prop('PromptText').startswith('[Hold LMB]'),.46)
            counts.append(n)
            if len(counts)>=minimum and (minimum==1 or hp()>=68):
                break
        check('Raised guard after one to four contacts '+label,
              prop('LabTactic')=='Guard' and (minimum==1 or hp()>=68),counts)
        stage.report['guard-'+label]=counts
        return hp()

    check('Lab defaults to elite guard',not prop('LabStandardGuard'),state())
    for basic,gap in ((True,112),(False,94)):
        stage.d.set_editor_property('LabStandardGuard',basic)
        label='standard' if basic else 'elite'
        guarded=yield from seek_guard(gap,label,12)
        yield from tap('E',.10)
        check('E cannot break guard '+label,hp()==guarded and prop('LabTactic')=='Guard' and
              not pc.is_move_input_ignored() and prop('PromptText').startswith('[Hold LMB]'),state())
        for i in range(9):
            yield from tap('LeftMouseButton',.25)
            check('No chip, sidestep or reply '+label+' '+str(i),hp()==guarded and
                  prop('LabTactic')=='Catch' and prop('Health')==100,state())
        yield from play_time(.51)
        check('Guard stays raised for a deliberate heavy '+label,prop('LabTactic')=='Catch' and
              prop('PromptText').startswith('[Hold LMB]'),state())
        yield from shot('hold-heavy-'+label)
        down('LeftMouseButton',True)
        try:
            yield from play_time(.84)
            check('Guard tracks charge '+label,mode()=='CHARGED' and prop('LabTactic')=='Catch' and
                  prop('PromptText').startswith('[Release LMB]') and hp()==guarded,state())
        finally:
            down('LeftMouseButton',False)
        yield from play_time(.21)
        check('Power strike opens guard '+label,mode()=='HEAVY' and hp()==guarded-32 and
              prop('LabTactic') not in ('Guard','Catch','Brace') and prop('Health')==100,state())
        yield from shot('heavy-break-'+label)
        # Buffer a light during the hit pause. It should beat the guard's recovery.
        before=clock()
        yield from tap('LeftMouseButton',0)
        yield from stage.until(lambda:hp()<guarded-32,.48)
        check('Buffered jab after guard break '+label,hp()==guarded-46 and prop('Health')==100 and
              clock()-before<.48,[clock()-before,state()])

    counts=stage.report['guard-standard']+stage.report['guard-elite']
    check('Defence varies and can wait past two hits',len(set(counts))>1 and max(counts)>2,counts)
    guarded=yield from seek_guard(112,'stop')
    yield from play_time(.52)
    check('Short pause keeps guard',hp()==guarded and prop('LabTactic')=='Guard',state())
    yield from stage.until(lambda: prop('LabTactic') in ('Reply','Attack'),1.1)
    check('Stopping frees the opponent',hp()==guarded and prop('LabTactic') in ('Reply','Attack'),state())

    def follow_drive(gap):
        for i in range(4):
            yield from tap('LeftMouseButton', .31)
        yield from play_time(.50)
        mark=sentry().get_actor_location()
        stage.pos(mark.x+gap,mark.y)
        yield from play_time(.05)
        check('Four punches do not unlock E',hp()==20 and 'Finish' not in prop('PromptText'),state())
        yield from tap('LeftMouseButton',.38)
        # The jab and the guard's approach can change the distance.
        mark=sentry().get_actor_location()
        stage.pos(mark.x+gap,mark.y)
        yield from play_time(.05)

    yield from reset(2)
    yield from follow_drive(112)
    yield from play_time(.6)
    yield from tap('MiddleMouseButton',.30)
    head=lambda:mesh().get_socket_location('head').z-post.z
    check('Standing dizzy guard still exposed',hp()==50 and head()>145 and '[E]  Finish' in prop('PromptText'),
          [head(),mesh().get_position(),str(sentry().get_actor_location()),state()])
    yield from shot('dizzy')
    yield from play_time(6.10)
    check('Still open in final second of dizziness',hp()==50 and head()>145 and 'Finish' in prop('PromptText')
          and prop('Health')==100,[head(),state()])
    low=pc.get_control_rotation().pitch
    heights=[]
    # Watch head height and lock pitch through recovery.
    until=clock()+1.25
    while 'Finish' in prop('PromptText') and clock()<until:
        heights.append(round(head(),1))
        yield 0
    assert len(heights)>1,heights
    check('Recovery closes finish and restores 25',hp()==25 and min(heights)>145
          and max(abs(b-a) for a,b in zip(heights,heights[1:]))<6 and 'Finish' not in prop('PromptText')
          and abs((pc.get_control_rotation().pitch-low+180)%360-180)<6,[heights,low,pc.get_control_rotation().pitch,state()])
    yield from shot('stood-up')
    yield from stage.until(lambda:prop('Health')<100,1.8)
    check('Recovered guard can land the next attack',hp()==25 and prop('Health')==82
          and 'Finish' not in prop('PromptText'),state())

    stage.d.set_editor_property('LabFinishDrill',1)
    yield from reset(2)
    yield from follow_drive(112)
    check('Stunned at 50 without counter', hp()==50 and 'Finish' in prop('PromptText'), state())
    yield from tap('E', .18)
    check('Front finisher begins', not free() and hp()==50, state())
    yield from punches('standing',2.18)
    check('Front finisher releases input', hp()==0 and free(), state())

    yield from reset(2, sample_pose=True)
    yield from follow_drive(94)
    stage.d.set_editor_property('LabFinishDrill',2)
    yield from tap('E', .06)
    check('Close weak E loads shoulder',mode()=='THROW' and hp()==50 and not free(),state())
    start=clock()
    heights=[]
    yaws=[]
    depths=[]
    sight=-sentry().get_actor_right_vector()
    for name, at in [('grip',0),('step',.20),('load',.48),('lift',.61),('cast',.70),
                     ('invert',.77),('drop',.87),('impact',.97)]:
        while clock()-start<at:
            yield 0
        heights.append([round(mesh().get_socket_location(b).z) for b in ('head','pelvis','foot_l','foot_r')])
        yaws.append(round((pc.get_control_rotation().yaw%360)-180,1))
        eye=lens.get_world_location()
        depths.append([round((mesh().get_socket_location(b)-eye).dot(sight)) for b in ('pelvis','foot_l','foot_r')])
        yield from shot('shoulder-'+name)
    check('Hips pass above head, both boots follow',
          any(hip>head+36 and min(l,r)>hip+17 for head,hip,l,r in heights),heights)
    check('Back reaches mat before punches',heights[-1][1]<38 and hp()==50,heights)
    check('Hips and both feet pass from behind the shoulder to the front',
          max(depths[2])<-24 and min(depths[-1])>90 and
          all(a[0]<b[0] for a,b in zip(depths[2:6],depths[3:7])),depths)
    check('Camera keeps original heading through the throw',max(map(abs,yaws))<35,yaws)
    yield from play_time(.22)
    yield from punches('mat',2.54)
    check('Shoulder releases control',hp()==0 and free(),state())

    yield from reset(2)
    yield from follow_drive(94)
    stage.d.set_editor_property('LabFinishDrill',4)
    yield from tap('E', .32)
    check('Stunned E also permits right clash',mode()=='CLASH' and not free(),state())
    yield from shot('front-finish')
    yield from play_time(.09)
    yield from shot('front-return')
    yield from tap('BackSpace', .21)
    yield from play_time(2.36)
    check('Reset mid-chain cancels pending hits', hp()==100 and rate()==1 and free(), state())
    # A full throw exceeds the opening patrol pause. Approach the live guard
    # from behind instead of assuming it is still on its spawn marker.
    yield from tap('C', .25)
    rear=sentry().get_actor_location()-sentry().get_actor_right_vector()*99
    stage.pos(rear.x,rear.y,stage.p.get_actor_location().z)
    stage.look(sentry().get_actor_location()+u.Vector(0,0,128))
    yield from play_time(.13)
    check('Rear sneak prompt', 'Silent takedown' in prop('PromptText'), state())
    yield from tap('F', .39)
    yield from shot('quiet-finish')
    yield from play_time(.75)
    check('Rear finisher from full', hp()==0 and free(), state())
    stage.pos(218,0)
    yield from stage.until(lambda: hp()==100, 6)
    check('Single intact respawn', not mesh().is_simulating_physics('pelvis') and free())
    stage.d.set_editor_property('LabAttackDrill', 0)
    yield from tap('BackSpace', .3)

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
    check('HUSH and ammo via relay',prop('LabTool')==3)
    down('RightMouseButton', True)
    try:
        yield from play_time(.32)
        for bone, remaining in [('spine_04',66),('head',0)]:
            here = sentry().get_actor_location()-sentry().get_actor_right_vector()*350
            stage.pos(here.x,here.y)
            for _ in range(7):
                stage.look(mesh().get_socket_location(bone)+u.Vector(0,0,5))
                yield 0
            yield from tap('LeftMouseButton',.19)
            check('Rear shot '+bone, hp()==remaining, state())
        check('Two rounds spent',prop('Ammo')==1)
        stage.pos(218, 0)
        yield from stage.until(lambda: hp()==100, 6)
        stage.pos(post.x-340, post.y)
        for _ in range(7):
            stage.look(mesh().get_socket_location('head')+u.Vector(0,0,5))
            yield 0
        check('Full health before shot', hp()==100 and prop('Ammo')==1, state())
        yield from tap('LeftMouseButton', .19)
        check('One headshot from full', hp()==0 and prop('Ammo')==0, state())
    finally:
        down('RightMouseButton',False)

    yield from play_time(.8)
    hip = mesh().get_socket_location('pelvis')
    yield from position(hip.x-115,hip.y)
    yield from face(hip)
    check('Body offers carry after headshot', 'Carry sentry' in prop('PromptText'), state())
    down('E',True)
    try:
        yield from play_time(1.58)
        check('Long E carries without retrieving a blade', mode()=='CARRY' and hp()==0, state())
    finally:
        down('E',False)
    yield from play_time(.12)
    yield from tap('E',1)
    check('Set down restores HUSH', mesh().is_simulating_physics('pelvis') and prop('LabTool')==3
          and mode()!='CARRY' and free(), state())


if __name__=='__main__':
    stage.run=run
    stage.start()
