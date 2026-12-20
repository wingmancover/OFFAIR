"""Motion Lab melee. Rendered PIE, UE input events, controlled positions."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_lab_vitality import wear_down
from validate_motion_lab import (first_person_arms,stage, check, prop, down, play_time, tap, position, shot, mouse, delta,
                                 throw_for_fists, face, link_camera, mouse_aim)

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabFightPIE'
stage.report['input']='UE key edges, Mouse2D and controlled positions in Lvl_3C_Test'
RMB,LMB='RightMouseButton','LeftMouseButton'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    # This suite exercises the parry branch on both hands, including the second swing.
    stage.d.set_editor_property('LabAttackWeights',u.Vector(0,0,1))
    stage.d.set_editor_property('LabAttackDrill',1)
    # Sample the post before the first patrol leg, independent of PIE startup time.
    yield from tap('BackSpace',.18)
    pawn,pc=stage.p,stage.pc
    lens=pawn.get_component_by_class(u.CameraComponent)
    camera=u.GameplayStatics.get_player_camera_manager(stage.w,0)
    arms=first_person_arms(pawn)
    base=sentry().get_actor_location()
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    set_rate=lambda value:u.GameplayStatics.set_global_time_dilation(stage.w,value)
    real=lambda:u.GameplayStatics.get_real_time_seconds(stage.w)
    stance=lambda:prop('LabStance')
    prompt=lambda:prop('PromptText')
    falling=lambda:sentry().skeletal_mesh_component.is_simulating_physics('pelvis')
    can_execute=lambda:'[E]  Execute' in prompt()
    gap=lambda:pawn.get_actor_location().x-base.x
    free=lambda:pc.get_view_target()==pawn and not pc.is_look_input_ignored() and not pc.is_move_input_ignored()

    def report():
        return [stance(),prompt(),round(rate(),3),round(gap(),1),round(lens.field_of_view,2)]

    def roll():
        return round((camera.get_camera_rotation().roll+180)%360-180,3)

    def lean(side,minimum):
        return roll()*(1 if side[0].upper()=='R' else -1)>minimum and abs(pc.get_control_rotation().roll)<.01

    def joint(name):
        point=arms.get_bone_location_by_name(name,u.BoneSpaces.WORLD_SPACE)-lens.get_world_location()
        view=pc.get_control_rotation()
        return [round(point.dot(v),2) for v in (view.get_forward_vector(),view.get_right_vector(),view.get_up_vector())]

    def wrist(side):
        return joint('hand_'+side)

    def forearm(side):
        arm=[a-b for a,b in zip(wrist(side),joint('lowerarm_'+side))]
        return round(arm[2]/sum(v*v for v in arm)**.5,3)

    def fist_axes(hand):
        def unit(start,end):
            vec=[x-y for x,y in zip(joint(end+'_'+hand),joint(start+'_'+hand))]
            length=math.sqrt(sum(v*v for v in vec))
            return [v/length for v in vec]
        return unit('hand','middle_01'),unit('pinky_01','index_01')

    def grade():
        return lens.get_editor_property('post_process_settings').get_editor_property('vignette_intensity')

    def reset():
        down(LMB,False)
        down(RMB,False)
        yield from tap('BackSpace',.34)
        check('Clean retry',free() and not falling() and abs(rate()-1)<.001 and stance()=='STAND'
              and abs(lens.field_of_view-95)<.2 and abs(grade()-original)<.001 and abs(roll())<.01,report()+[roll()])

        check('Retry restores the blade',held_blade(),report())

    def reset_fists():
        yield from reset()
        yield from throw_for_fists()

    contacts={name:u.load_asset('/Game/OFFAIR/MotionLab/S_Lab'+name) for name in ('Jab','Block','Uppercut','JabAir','JabCrack')}
    check('Fist contacts are separate short sounds',all(c and .1<c.duration<.55 for c in contacts.values()))

    def playing(name):
        return any(c.get_editor_property('sound')==contacts[name] and c.is_playing()
                   for c in u.ObjectIterator(u.AudioComponent))

    sound=u.load_asset('/Game/OFFAIR/MotionLab/S_LabHeartbeat')
    check('Dedicated heartbeat has full window duration',sound and abs(sound.duration-1.6)<.01)

    def heartbeat():
        return any(c.get_editor_property('sound')==sound and c.is_playing()
                   for c in u.ObjectIterator(u.AudioComponent))

    original=grade()
    openings=[]

    def approach(distance=112,unlit=False):
        stage.d.set_editor_property('LabAttackWeights',u.Vector(int(unlit),0,int(not unlit)))
        # Isolate the punch choreography from patrol phase. The player and guard
        # start at the same marks for each exchange. Detection and attacks run normally.
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        stage.pos(base.x+distance,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:' punch' in prompt(),1.9)
        opening=prompt().split()[0]
        openings.append(opening)
        return opening

    def timed(side=None,weak=False):
        if prop('LabDiscReady'):
            yield from throw_for_fists()
        # Either hand can now be the opener. A red held block can no
        # longer skip a beat, so wait out unwanted openers outside reach.
        if weak:
            yield from approach(unlit=True)
            yield from wear_down()
        for attempt in range(24):
            first=yield from approach()
            if side is None or first==side:
                side=first
                break
            stage.pos(base.x+370,base.y)
            yield from play_time(1.23)
        else:
            raise AssertionError('Requested punch side did not appear')
        yield from stage.until(lambda:'Parry now' in prompt(),.91)
        down(RMB,True)
        yield from play_time(.05)
        down(RMB,False)
        yield from stage.until(lambda:stance()=='PERFECT' or gap()>122,.30)
        check(side+' tap opens combo',stance()=='PERFECT' and .24<rate()<.26 and abs(gap()-112)<2
              and 'Jab  /  jab  /  uppercut' in prompt() and free() and abs(grade()-.78)<.01,report())

    # The same melee state drives both weapons. Strike direction is independent
    # of which hand actually owns the blade.
    blade,=[c for c in pawn.get_components_by_class(u.StaticMeshComponent)
            if c.static_mesh and c.static_mesh.get_name()=='SM_LabBayonet' and c.get_editor_property('only_owner_see')]
    disc=prop('LabDisc')
    held_blade=lambda:prop('LabTool')==2 and prop('LabDiscReady') and blade.is_visible() and disc.get_editor_property('hidden')
    def cut_pose():
        tip=blade.get_world_location()-lens.get_world_location()
        view=pc.get_control_rotation()
        return [round(tip.dot(view.get_right_vector()),2),round(tip.dot(view.get_up_vector()),2),wrist('r')[2]]

    yield from tap('Two',.45)
    for side in ('R','L'):
        down(LMB,True)
        # Sample both extrema so input and skinning latency do not shift
        # the measurement from the windup into the middle of the stroke.
        samples=[]
        for tick in play_time(.315):
            yield tick
            samples.append(cut_pose())
            if len(samples)==4:
                check(side+' windup keeps blade seated',stance()==side+' CUT' and held_blade(),report())
        peak=max(range(len(samples)),key=lambda i:samples[i][2])
        start=samples[peak]
        end=min(samples[peak:],key=lambda pose:pose[2])
        check(side+' cut crosses view',held_blade() and (start[0]-end[0] if side=='R' else end[0]-start[0])>22
              and not playing('JabCrack'),[start,end,report()])
        check(side+' cut drives both blade and hand down',start[1]-end[1]>20
              and start[2]>-4 and end[2]<-15 and start[2]-end[2]>16,[start,end])
        yield from play_time(.25)
        down(LMB,False)
        check('Hold cannot repeat a slash',not stance().endswith('CUT') and held_blade(),report())
        yield from play_time(.14)
    yield from tap(LMB,0)
    yield from tap('One',0)
    check('Melee alias does not stow a slash',held_blade() and stance().endswith('CUT'),report())
    yield from reset()

    # A held guard must not coexist with a cut or come back on recovery.
    yield from tap('Two',.43)
    down('LeftAlt',True)
    try:
        yield from play_time(.26)
        check('Alt raises blade guard',stance()=='GUARD' and wrist('l')[2]>-10,report())
        yield from shot('bayonet-guard')
        yield from tap(LMB,.05)
        check('Slash lowers off hand with Alt held',stance()=='R CUT' and wrist('l')[2]<-15
              and held_blade(),[report(),wrist('l')])
        yield from play_time(.76)
        check('Consumed Alt stays down after cut',stance()=='STAND' and held_blade(),report())
        yield from approach(unlit=True)
        yield from play_time(.7)
        check('Held Alt after slash takes an actual punch',gap()>122 and rate()==1 and
              stance() not in ('BLOCK','GUARD','PERFECT'),report())
    finally:
        down('LeftAlt',False)
    yield from play_time(.12)
    down('LeftAlt',True)
    try:
        yield from play_time(.23)
        check('Fresh Alt restores blade guard',stance()=='GUARD' and held_blade(),report())
    finally:
        down('LeftAlt',False)
    yield from reset()

    for armed in (False,True):
        mode='Blade' if armed else 'Hands'
        if not armed:
            yield from throw_for_fists()
        yield from approach(unlit=True)
        down('LeftAlt',True)
        try:
            yield from play_time(.65)
            check(mode+' early Alt blocks normally',stance()=='BLOCK' and rate()==1 and abs(gap()-112)<2
                  and (not armed or held_blade()),report())
        finally:
            down('LeftAlt',False)
        yield from reset()
        if not armed:
            yield from throw_for_fists()
        yield from approach(unlit=True)
        yield from wear_down()
        first=yield from approach()
        yield from stage.until(lambda:'Parry now' in prompt(),.91)
        yield from tap('LeftAlt',0)
        yield from stage.until(lambda:stance()=='PERFECT' or gap()>122,.31)
        check(mode+' timed Alt parries',stance()=='PERFECT' and .24<rate()<.26 and heartbeat()
              and ('Jab  /  jab  /  slash' if armed else 'Jab  /  jab  /  uppercut') in prompt(),report())
        yield from tap(LMB,0)
        check(mode+' first counter jab',rate()==1 and stance()=='L JAB',report())
        yield from stage.until(lambda:stance() in ('COUNTER CUT','R UPPER'),.69)
        check(mode+' counter on LMB',rate()==1 and stance()==('COUNTER CUT' if armed else 'R UPPER')
              and (not armed or held_blade()),report())
        if not armed:
            yield from stage.until(can_execute,.45)
            check('Uppercut leaves live execution target',not falling() and not prop('LabDiscReady'),report())
        else:
            yield from play_time(.55)
            check('Counter stops before execution',free() and can_execute() and prop('LabSentryHealth')==1,report())
            yield from tap('E',0)
            check('Only E starts knee execution',stance()=='RIPOSTE' and not free(),report())
            core=next(b for b in sentry().get_components_by_class(u.BoxComponent) if b.get_unscaled_box_extent().z==12)
            panel=core.get_attach_parent()
            def powered():
                return sum(c.is_visible() for c in sentry().get_components_by_class(u.StaticMeshComponent)
                           if c.get_attach_parent()==panel and abs(c.get_relative_transform().scale3d.x-.07)<.001)
            def projected(point,fov):
                view=camera.get_camera_rotation()
                ray=point-camera.get_camera_location()
                scale=ray.dot(view.get_forward_vector())*math.tan(math.radians(fov*.5))
                return [ray.dot(axis)/scale for axis in (view.get_right_vector(),view.get_up_vector())]
            def insertion():
                return blade.get_material(0).get_scalar_parameter_value('InsertionCm')
            def entry_error(depth):
                face=panel.get_world_location()-panel.get_right_vector()*5.85
                entry=blade.get_world_location()-blade.get_forward_vector()*(1.14*depth)
                return math.dist(projected(face,lens.field_of_view),projected(entry,
                                 lens.get_editor_property('first_person_field_of_view')))
            def capture(label):
                set_rate(.12)
                try:
                    yield from shot('riposte-'+label)
                finally:
                    set_rate(1)
            started=u.GameplayStatics.get_time_seconds(stage.w)
            def at(t):
                yield from stage.until(lambda:u.GameplayStatics.get_time_seconds(stage.w)-started>=t,1)
            mesh=sentry().skeletal_mesh_component
            def height(bone):
                return mesh.get_socket_location(bone).z-base.z
            def left_hand(bone):
                point=arms.get_bone_location_by_name(bone+'_l',u.BoneSpaces.WORLD_SPACE)
                return projected(point,lens.get_editor_property('first_person_field_of_view'))
            def on_shoulder():
                # Same left shoulder before and after turning, even though its screen side swaps.
                cap=mesh.get_socket_location('upperarm_l')+u.Vector(0,0,6)
                wrist_uv=left_hand('hand')
                palm=[a+.75*(b-a) for a,b in zip(wrist_uv,left_hand('middle_01'))]
                return math.dist(palm,projected(cap,lens.field_of_view))
            # A projected match alone can put the entire hand in front of the shell.
            # First-person FOV changes the transverse axes only. Compare actual view
            # depth after UE's first-person scale with the left upper-arm socket.
            fp_scale=lens.get_editor_property('first_person_scale') if lens.get_editor_property('enable_first_person_scale') else 1
            def left_depth(bone):
                return joint(bone+'_l')[0]*fp_scale
            def check_grip(label):
                depth=(mesh.get_socket_location('upperarm_l')-lens.get_world_location()).dot(pc.get_control_rotation().get_forward_vector())
                thumb,knuckle,tip=[round(left_depth(b)-depth,2) for b in ('thumb_03','middle_01','middle_03')]
                check(label+' thumb opposes fingers at the left shoulder',
                      -15<thumb<-5 and -11<knuckle<-2 and -5<tip<5 and tip-thumb>6 and on_shoulder()<.115,
                      [thumb,knuckle,tip,on_shoulder()])
            def core_clearance():
                face=projected(panel.get_world_location()-panel.get_right_vector()*5.85,lens.field_of_view)
                return min(math.dist(face,left_hand(bone)) for bone in
                           ('hand','middle_01','pinky_03','index_03','middle_03','ring_03','thumb_03'))
            def forward_grip():
                across=arms.get_bone_location_by_name('index_01_r',u.BoneSpaces.WORLD_SPACE)-arms.get_bone_location_by_name('pinky_01_r',u.BoneSpaces.WORLD_SPACE)
                return blade.get_forward_vector().dot(across)/across.length()
            check('Catch frontal punch with a live target',sentry().get_actor_right_vector().x>.96
                  and not free() and held_blade() and powered()==1 and not heartbeat(),report())
            clearance=[]
            while u.GameplayStatics.get_time_seconds(stage.w)-started<.20:
                eye=camera.get_camera_location()
                clearance.extend((mesh.get_socket_location(hand)-eye).length() for hand in ('hand_l','hand_r'))
                yield 0
            check('Caught fist clears the advancing camera',min(clearance)>15,min(clearance))
            # Time zero here follows the 80 ms input tap.
            yield from at(.22)
            yield from capture('grip')
            check('Catch left shoulder facing player',on_shoulder()<.115,on_shoulder())
            latched=left_depth('hand')
            shoulder=mesh.get_socket_location('upperarm_l').x-sentry().get_actor_location().x
            yield from at(.50)
            yield from capture('pull')
            check_grip('Pull')
            pulled=left_depth('hand')
            near=sentry().get_actor_location().x-base.x
            check('Grip pulls shoulder and left wrist toward player first',
                  near>21 and pulled<latched-10 and sentry().get_actor_right_vector().x>.99,
                  [latched,pulled,near])
            shoulder_lead=mesh.get_socket_location('upperarm_l').x-sentry().get_actor_location().x-shoulder
            check('Shoulder yields before feet pivot',shoulder_lead>7,shoulder_lead)
            yield from at(.815)
            yield from capture('push')
            away=sentry().get_actor_location().x-base.x
            check('Left arm drives opponent away through turn',near-away>28 and left_depth('hand')>pulled+10,
                  [near,away,pulled,left_depth('hand')])
            check_grip('Push')
            yield from at(1.116)
            yield from capture('back')
            check_grip('Turn')
            check('Turn before kicking',sentry().get_actor_right_vector().x<-.98
                  and height('pelvis')>85 and height('calf_r')>40 and forward_grip()>.75,report())
            yield from at(1.445)
            yield from capture('knee')
            foot=arms.get_bone_location_by_name('ball_r',u.BoneSpaces.WORLD_SPACE)
            boot=projected(foot,lens.get_editor_property('first_person_field_of_view'))
            knee=projected(mesh.get_socket_location('calf_r'),lens.field_of_view)
            check('Player boot meets back of right knee',math.dist(boot,knee)<.19,[boot,knee])
            yield from at(1.676)
            check('Struck knee buckles first',height('calf_r')<height('calf_l')-3,
                  [height('calf_r'),height('calf_l')])
            yield from at(1.93)
            yield from capture('kneel')
            heights=[height(b) for b in ('calf_r','calf_l','pelvis','head')]
            check('Kneeling on both knees, torso upright',all(3<h<16 for h in heights[:2])
                  and 42<heights[2]<56 and heights[3]>98 and powered()==1 and not falling(),heights)
            def eye_z():
                return camera.get_camera_location().z-base.z
            check('Follow knees by looking down at standing height',
                  163<eye_z()<171 and camera.get_camera_rotation().get_forward_vector().z<-.5,eye_z())
            standing=eye_z()
            standing_fov=lens.field_of_view
            def high_view():
                return abs(eye_z()-standing)<.5 and abs(lens.field_of_view-standing_fov)<.5 and standing_fov>88
            check_grip('Kneel')
            yield from at(2.224)
            yield from capture('draw')
            wound=wrist('r')
            check('Right arm winds behind the edge with shoulder still pinned',
                  high_view() and wound[0]<22 and wound[1]>24 and on_shoulder()<.115,[wound,on_shoulder()])
            yield from at(2.453)
            yield from capture('strike')
            yield from at(2.53)
            yield from capture('hold')
            error=entry_error(insertion())
            check_grip('Thrust')
            clearances=[core_clearance()]
            check('Forward grip enters panel, no collapse during thrust',error<.032 and insertion()>7.5 and held_blade()
                  and forward_grip()>.75 and not falling() and not free() and powered()==1 and height('head')>98,
                  [error,forward_grip(),height('head'),report()])
            check('Drive wrist forward at constant eye height and lens',
                  high_view() and wrist('r')[0]-wound[0]>20 and on_shoulder()<.115,
                  [wrist('r'),eye_z(),lens.field_of_view,on_shoulder()])
            # Compare blade roll in the view frame so a camera tilt alone cannot pass.
            def in_view(vector):
                view=camera.get_camera_rotation()
                return u.Vector(*[vector.dot(axis) for axis in
                               (view.get_forward_vector(),view.get_right_vector(),view.get_up_vector())])
            axis=in_view(blade.get_forward_vector())
            rest=in_view(blade.get_up_vector())
            for moment,label,direction in ((2.78,'twist-one',1),(3.22,'twist-two',-1)):
                yield from at(moment)
                yield from capture(label)
                edge=in_view(blade.get_up_vector())
                angle=math.degrees(math.atan2(rest.cross(edge).dot(axis),rest.dot(edge)))
                error=entry_error(insertion())
                check_grip(label)
                clearances.append(core_clearance())
                check(label+' rotates around blade at standing height',
                      direction*angle>21 and axis.dot(in_view(blade.get_forward_vector()))>.985
                      and insertion()>8.5 and entry_error(0)>.05 and error<.035 and forward_grip()>.75 and high_view() and on_shoulder()<.115
                      and held_blade() and powered()==1 and not falling() and not free(),
                      [angle,error,eye_z(),wrist('r'),insertion(),entry_error(0)])
            check('Support hand clears the entry throughout the strike and twists',min(clearances)>.085,clearances)
            yield from stage.until(lambda:powered()==0,.46)
            yield from capture('withdraw')
            check('Power cuts on withdrawal, not before',not falling() and held_blade()
                  and forward_grip()>.75 and insertion()<.001 and high_view(),report())
            yield from stage.until(falling,.38)
            check('Ragdoll starts from knees with player still holding blade',not free() and held_blade()
                  and height('pelvis')<60 and height('head')>65,report())
            yield from play_time(.52)
            yield from capture('collapse')
            yield from stage.until(free,1)
            yield from play_time(.38)
            check('Left chain restored after grip',abs(joint('hand_l')[0])<55 and abs(joint('middle_01_l')[0])<68,wrist('l'))
            check('Powerless sentry on floor after E',held_blade() and falling() and not can_execute()
                  and blade.get_material(0)==blade.static_mesh.get_material(0)
                  and height('head')<54 and panel.is_visible() and powered()==0 and blade.get_forward_vector().z>.55
                  and abs(roll())<.05 and abs(lens.field_of_view-95)<.2,[height('head'),report()])
        yield from reset()

    # A shutter behind the target must block the fall, without locking the player.
    yield from approach(unlit=True)
    yield from wear_down()
    yield from approach()
    yield from stage.until(lambda:'Parry now' in prompt(),.91)
    yield from tap('LeftAlt',0)
    yield from stage.until(lambda:stance()=='PERFECT',.32)
    shutter=prop('TutorialGate')
    saved=shutter.get_actor_transform()
    try:
        shutter.set_actor_location(base+u.Vector(-90,0,195),False,True)
        yield from tap(LMB,1.13)
        yield from tap('E',.12)
        check('No room to fall keeps control and blade',free() and held_blade() and not falling()
              and not can_execute() and prop('LabSentryHealth')==1,report())
    finally:
        shutter.set_actor_transform(saved,False,True)
    yield from reset()

    for interrupted,delay in (('retry',2.05),('loss',2.05),('twist',2.79),('withdrawal',3.57)):
        yield from approach(unlit=True)
        yield from wear_down()
        yield from approach()
        yield from stage.until(lambda:'Parry now' in prompt(),.91)
        yield from tap('LeftAlt',0)
        yield from stage.until(lambda:stance()=='PERFECT',.32)
        yield from tap(LMB,1.14)
        yield from tap('E',delay)
        check(interrupted+' during kneeling execution',not free() and held_blade() and not falling(),report())
        attempt=prop('AttemptId')
        if interrupted!='loss':
            stage.call('RequestRegionDeath',attempt)
        else:
            sentry().destroy_actor()
        yield from play_time(.65)
        check(interrupted+' clears left reach',abs(joint('hand_l')[0])<55 and abs(joint('middle_01_l')[0])<68,wrist('l'))
        check(interrupted+' releases view, inputs and stance',free() and held_blade() and rate()==1
              and blade.get_forward_vector().z>.55 and abs(roll())<.05
              and blade.get_material(0)==blade.static_mesh.get_material(0)
              and (interrupted=='loss' or (prop('AttemptId')==attempt+1 and not falling())),report())
        yield from reset()

    for mixed in (False,True):
        yield from tap('Two',.44)
        yield from approach(unlit=True)
        for hit in (1,2,3):
            if mixed and hit==3:
                # Throw clear of the sentry, then return for the third melee contact.
                yield from position(base.x+400,base.y)
                yield from throw_for_fists()
                # The alerted guard advances during the throw. Return to melee reach of its live position.
                target=sentry().get_actor_location()
                stage.pos(target.x+112,target.y)
                pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
                yield from play_time(.08)
            yield from tap(LMB,.14)
            check(('Mixed' if mixed else 'Blade')+' melee contact '+str(hit),not falling()
                  and not can_execute() and (stance()=='R JAB' if mixed and hit==3 else
                  held_blade() and stance()==('L CUT' if hit==2 else 'R CUT')),report())
            yield from play_time(.245)
        yield from reset()

    yield from position(base.x+320,base.y)
    yield from tap('Two',.45)
    stage.look(base+u.Vector(0,0,134))
    down(RMB,True)
    try:
        yield from play_time(.27)
        yield from tap(LMB,.16)
        check('Release enables fists in melee before rebound ends',prop('LabTool')==2 and not prop('LabDiscReady')
              and not blade.is_visible() and not disc.get_attach_parent_actor(),report())
        yield from tap(LMB,0)
        check('Fresh attack jabs during rebound',stance()=='R JAB' and not prop('LabDiscReady'),report())
        yield from play_time(.56)
        check('No guard inherited from aim',stance() in ('STAND','READY') and not prop('LabDiscReady')
              and all(wrist(side)[2]<-9 for side in 'lr'),report())
    finally:
        down(RMB,False)
    yield from play_time(.15)
    down(RMB,True)
    yield from play_time(.19)
    down(RMB,False)
    check('Fresh RMB guards with empty hand',stance()=='GUARD',report())
    yield from reset_fists()

    for keys in (('LeftAlt',),(RMB,),('LeftAlt',RMB)):
        label='+'.join(keys)
        for key in keys:
            down(key,True)
        try:
            yield from play_time(.25)
            check(label+' raises fist guard',stance()=='GUARD' and wrist('l')[2]>-10,report())
            yield from tap(LMB,.07)
            check(label+' jab lowers guard',stance()=='R JAB' and wrist('l')[2]<-8,[report(),wrist('l')])
            yield from play_time(.66)
            check(label+' held through jab stays unguarded',stance()=='STAND',report())
            yield from approach(unlit=True)
            yield from play_time(.7)
            check(label+' held after jab cannot block a punch',gap()>122 and rate()==1 and
                  stance() not in ('BLOCK','GUARD','PERFECT'),report())
        finally:
            for key in keys:
                down(key,False)
        yield from play_time(.14)
        down(keys[0],True)
        try:
            yield from play_time(.21)
            check(label+' fresh press restores guard',stance()=='GUARD',report())
        finally:
            down(keys[0],False)
        yield from reset_fists()

    # No target required to raise the guard or jab.
    down(RMB,True)
    yield from play_time(.3)
    poses=[[wrist(s),joint('lowerarm_'+s),forearm(s)] for s in 'lr']
    def span(side):
        return (arms.get_bone_location_by_name('middle_01_'+side,u.BoneSpaces.WORLD_SPACE)
                -arms.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)).length()
    guard_span=[span(side) for side in 'lr']
    yield from shot('guard')
    check('Vertical forearms protect both temples',stance()=='GUARD' and rate()==1
          and all(-5<wrist(s)[2]<0 and forearm(s)>.90 for s in 'lr'),poses)
    # Drain the screenshot frame before measuring recovery in game time.
    yield 0
    yield 0
    down(RMB,False)
    yield from play_time(.3)
    check('Release lowers both hands',stance()=='STAND' and max(wrist(s)[2] for s in 'lr')<-19,report())

    ratios=[guard_span[i]/span(side) for i,side in enumerate('lr')]
    check('Fist scale relative to relaxed hand',all(.89<x<.91 for x in ratios),ratios)

    # Unarmed clicks alternate sides. Holding the input must not repeat or strike at range.
    for hand,other in (('r','l'),('l','r')):
        down(LMB,True)
        try:
            yield from stage.until(lambda:stance()==hand.upper()+' JAB',.25)
            check('Jab release swish '+hand,playing('JabAir'))
            set_rate(.12)
            try:
                yield from play_time(.078)
                start_axes=fist_axes(hand)
                yield from play_time(.047)
                mid_axes=fist_axes(hand)
                yield from shot('jab-'+hand)
                check('Free jab '+hand,stance()==hand.upper()+' JAB' and wrist(other)[0]+4<wrist(hand)[0]<27.2
                      and abs(wrist(hand)[1])<9 and -3.5<wrist(hand)[2]<-.6 and -14<wrist(other)[2]<-9,
                      [wrist(hand),wrist(other),joint('lowerarm_'+hand)])
                elbow=joint('lowerarm_'+hand)
                travel=[a-b for a,b in zip(wrist(hand),elbow)]
                check('Forearm drives forward '+hand,travel[0]>20 and abs(travel[2])<.5*travel[0],travel)
                check('Free jab has no impact '+hand,abs(roll())<.01 and not playing('Jab') and not playing('JabCrack'),roll())
                yield from play_time(.039)
                angles=[math.degrees(math.acos(max(-1,min(1,sum(a*b for a,b in zip(u0,u1))))))
                        for axes in (start_axes,fist_axes(hand)) for u0,u1 in zip(axes,mid_axes)]
                # Cross the palm's forward and index-side axes to measure the palm normal.
                # Mirror left and right. A negative Z component faces the floor.
                def palm_z(axes):
                    a,b=axes
                    return (a[0]*b[1]-a[1]*b[0])*(1 if hand=='r' else -1)
                normals=[palm_z(a) for a in (start_axes,mid_axes,fist_axes(hand))]
                check('Palm stays down '+hand,max(normals)<-.90 and max(angles)<5,[angles,normals])
            finally:
                set_rate(1)
            yield from play_time(.62)
            check('Held jab returns to rest',stance()=='STAND' and not falling(),report())
        finally:
            down(LMB,False)
        yield from play_time(.1)
    yield from reset_fists()

    # A visible pair of ready fists is not an automatic block. Aim too high to connect.
    yield from approach(unlit=True)
    pc.set_control_rotation(u.Rotator(yaw=180,pitch=55))
    yield from tap(LMB,.20)
    pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
    yield from play_time(.1)
    check('Both fists settle beside chin',stance()=='READY' and
          all(-14<wrist(s)[2]<-9 and 11<abs(wrist(s)[1])<17 for s in 'lr'),[report(),wrist('r'),wrist('l')])
    yield from play_time(.34)
    check('Ready stance alone does not block',gap()>124 and rate()==1,report())
    yield from reset_fists()

    yield from approach(unlit=True)
    game_time=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    contact_depths=[]
    for hit,hand in enumerate(('R','L','R'),1):
        down(LMB,True)
        yield from stage.until(lambda:stance()==hand+' JAB',.16)
        start=game_time()
        yield from play_time(.048)
        down(LMB,False)
        check('Alternating punch '+str(hit),stance()==hand+' JAB' and rate()==1,report())
        # The render thread may skip the contact timestamp. Bracket the first new
        # signed kick with adjacent game frames instead of timing a stale audio source.
        before=0.
        while not lean(hand,.2) and game_time()-start<.20:
            before=game_time()-start
            yield 0
        now=game_time()-start
        check('Fast contact '+hand,.09<now and before<.145 and playing('Jab') and playing('JabCrack'),
              [before,now,playing('Jab'),playing('JabCrack')])
        contact_depths.append(wrist(hand.lower())[0])
        check('Jab contact kicks then releases '+hand,lean(hand,.45),[roll(),wrist(hand.lower())])
        check('Sentry takes jab '+str(hit),not falling() and not can_execute() and prop('LabSentryHealth')==100-12*hit
              and abs(gap()-112)<2 and abs(sentry().get_actor_location().z-base.z)<1,report())
        if hit==1:
            yield from shot('jab-hit')
        yield from stage.until(lambda:stance()!=hand+' JAB',.25)
        if hit>1:
            check('Short recovery '+hand,.25<game_time()-start<.34,game_time()-start)
        yield from play_time(.045)
        check('Settled between jabs',abs(roll())<.01,roll())
    check('Quick follow-up reaches slightly farther',.15<contact_depths[2]-contact_depths[0]<1,contact_depths)
    yield from tap('E',.06)
    check('Third jab grants no execution',free() and not falling() and not can_execute()
          and prop('LabSentryHealth')==64,report())
    yield from reset_fists()

    # Start three strikes but cancel each before impact. No accumulated strikes on the next hit.
    for cancel in ('turn','distance','cover'):
        yield from approach(unlit=True)
        down(LMB,True)
        yield from play_time(.06)
        down(LMB,False)
        shutter=prop('TutorialGate')
        saved=shutter.get_actor_transform()
        if cancel=='turn':
            pc.set_control_rotation(u.Rotator(yaw=60))
        elif cancel=='distance':
            stage.pos(base.x+190,base.y)
        else:
            shutter.set_actor_location(base+u.Vector(60,0,195),False,True)
        yield from play_time(.21)
        stage.pos(base.x+220,base.y)
        shutter.set_actor_transform(saved,False,True)
        yield from play_time(1.66)
        check('Miss by '+cancel,not falling() and free(),report())
    yield from approach(unlit=True)
    yield from tap(LMB,.27)
    check('Missed strikes add no hits',not falling() and not can_execute() and free(),report())
    yield from reset_fists()
    yield from face(disc)
    yield from tap(LMB,0)
    yield from tap('E',.42)
    check('Picking up blade cancels jab',held_blade() and stance()!='R JAB',report())
    yield from reset_fists()

    for side in ('Right','Left'):
        yield from timed(side,weak=True)
        name=side.lower()
        hand,other=('r','l') if side=='Right' else ('l','r')
        def reach(s):
            return sentry().skeletal_mesh_component.get_socket_location('hand_'+s).x-base.x
        check(side+' fist actually leads',reach(hand)>reach(other)+30,[reach(hand),reach(other)])
        # Sample both the arm and the rendered POV after the previous .44 s response would have ended.
        onset=real()
        yield from stage.until(lambda:real()-onset>=.38,.18)
        check(side+' parry leans away',lean(side,3.7) and playing('Block'),[roll(),playing('Block')])
        check(side+' impact guard stays ahead of camera',wrist(other)[0]>=18 and forearm(other)>.88,
              [wrist(other),forearm(other)])
        check(side+' heartbeat on perfect guard',heartbeat())
        yield from shot('parry-'+name)
        check('Focus tightens during block',lens.field_of_view<86,report())
        yield from stage.until(lambda:real()-onset>=.78,.35)
        check(side+' tilt and arm still loaded',lean(side,2.2) and wrist(other)[2]<-6.3,
              [real()-onset,roll(),wrist(other)])
        yield from stage.until(lambda:real()-onset>=1.43,.25)
        check(side+' paired slow return',.55<abs(roll())<2.1 and -6.4<wrist(other)[2]<-4.7,
              [real()-onset,roll(),wrist(other)])
        check(side+' counter stays open during return',stance()=='PERFECT',report())
        # Don't count the slow screenshot frame as time holding attack.
        yield 0
        yield 0
        down(LMB,True)
        yield from play_time(.05)
        down(LMB,False)
        check(side+' light jab restores time and camera grade',stance()=='L JAB' and rate()==1
              and abs(grade()-original)<.001 and not falling() and free(),report())
        yield from stage.until(lambda:stance()=='R UPPER',.68)
        hand,other='r','l'
        yield from play_time(.03)
        ground=pawn.get_actor_location().z
        set_rate(.12)
        try:
            yield from play_time(.075)
            low=wrist(hand)
            yield from shot('load-'+name)
            check(side+' fist loads below guard',low[2]<-15 and low[2]<wrist(other)[2]-8,
                  [low,wrist(other)])
            # Two left jabs can already bring a 16 HP target to the standing
            # execution threshold. Only the right uppercut starts the fall.
            yield from stage.until(lambda:can_execute() and 'Roll over' in prompt(),.28)
            high=wrist(hand)
            yield from play_time(.023)
            check(side+' uppercut catches at contact',abs(wrist(hand)[2]-high[2])<1.8 and lean('Right',.75)
                  and playing('Uppercut'),[high,wrist(hand),roll(),playing('Uppercut')])
            yield from shot('impact-'+name)
            check(side+' uppercut drives up through centre',abs(high[1])<9 and high[2]-low[2]>13,[low,high,forearm(hand)])
            pelvis=sentry().skeletal_mesh_component.get_socket_location('pelvis')
            yield from play_time(.15)
            airborne=sentry().skeletal_mesh_component.get_socket_location('pelvis')
            rise=airborne.z-pelvis.z
            check(side+' knockback starts while the torso rises',5<pelvis.x-airborne.x<29,
                  [str(pelvis),str(airborne)])
            yield from shot('finish-'+name)
            hop=pawn.get_actor_location().z-ground
            check('Counter lifts both without a knockout',
                  4<hop<60 and rise>18 and not falling() and wrist(hand)[2]>high[2]+12
                  and abs(wrist(hand)[1]-high[1])<4,[rise,hop,wrist(hand),high])
            elbow=joint('lowerarm_'+hand)
            check('Elbow stays below rising fist and forward of lens',elbow[0]>9 and elbow[2]<-7
                  and wrist(hand)[2]>9,[elbow,wrist(hand)])
            check('Counter stops heartbeat',not heartbeat())
        finally:
            set_rate(1)
        yield from play_time(1.03)
        check(side+' uppercut leaves a live stunned guard',can_execute() and not falling() and free() and stance()=='STAND'
              and abs(lens.field_of_view-95)<.2 and abs(pawn.get_actor_location().z-ground)<2,report())
        guard=sentry()
        core,=guard.get_components_by_class(u.BoxComponent)
        socket=core.get_attach_parent().get_attach_parent()
        mesh=guard.skeletal_mesh_component
        panel=core.get_attach_parent()
        def height(name):
            return mesh.get_socket_location(name).z-base.z
        def drawn(bone):
            # Reconstruct the rendered joint using the first-person depth and FOV.
            view=pc.get_control_rotation()
            fp=lens.get_editor_property('first_person_field_of_view')
            scale=lens.get_editor_property('first_person_scale') if lens.get_editor_property('enable_first_person_scale') else 1
            ratio=math.tan(math.radians(lens.field_of_view/2))/math.tan(math.radians(fp/2))
            x,y,z=joint(bone)
            return lens.get_world_location()+(view.get_forward_vector()*x+view.get_right_vector()*(y*ratio)
                                             +view.get_up_vector()*(z*ratio))*scale
        def grips():
            return [(drawn('middle_01_'+hand)-panel.get_world_location()).length() for hand in ('l','r')]
        def travel():
            return (panel.get_world_location()-socket.get_world_location()).length()
        distance=base.x-guard.get_actor_location().x
        check(side+' short knockback lands face up with core underneath',
              24<distance<32 and 8<height('pelvis')<28 and height('head')<35
              and core.get_world_location().z<mesh.get_socket_location('spine_04').z-10,
              [distance,height('head'),height('pelvis'),str(core.get_world_location())])
        if side=='Right':
            check('Fall stays in view before E',-30<(pc.get_control_rotation().pitch+180)%360-180<-18,report())
        if side=='Left':
            pc.set_control_rotation(u.Rotator(yaw=180,pitch=-39))
            yield from play_time(.12)
            check('E also targets the grounded torso',can_execute(),report())
        yield from shot('stun-'+name)
        before=pc.get_control_rotation()
        clock=lambda:u.GameplayStatics.get_time_seconds(stage.w)
        start=clock()
        def until_pin(t):
            yield from stage.until(lambda:clock()-start>=t,1.6)
        yield from tap('E',.20)
        yield from until_pin(.52)
        check(side+' bends over living target with two reaching hands',stance()=='TAKEDOWN' and not free()
              and not pawn.is_crouched and not falling() and camera.get_camera_location().z-base.z<114
              and (drawn('middle_01_l')-mesh.get_socket_location('upperarm_l')).length()<14
              and (drawn('middle_01_r')-mesh.get_socket_location('thigh_l')).length()<24,report())
        yield from until_pin(.89)
        yield from shot('turn-'+name)
        yield from until_pin(1.87)
        back=core.get_world_location().z
        foot=drawn('ball_r')
        check(side+' face down, both grips on panel and boot on lower back',
              height('head')<22 and back>mesh.get_socket_location('spine_04').z+12 and travel()<1
              and all(7<d<16 for d in grips()) and (foot-mesh.get_socket_location('pelvis')).length()<40
              and foot.z>mesh.get_socket_location('pelvis').z+5 and not falling(),[back,grips(),str(foot)])
        yield from shot('pin-'+name)
        # Compare the actual image-space motion, not just a moving socket.
        # Express distances in pixels at 960 px width, with the current lens.
        def on_screen(bone):
            look=pc.get_control_rotation()
            ray=drawn(bone)-lens.get_world_location()
            k=480/(ray.dot(look.get_forward_vector())*math.tan(math.radians(.5*lens.field_of_view)))
            return [ray.dot(v)*k for v in (look.get_right_vector(),look.get_up_vector())]
        yield from until_pin(1.95)
        points=['middle_01_l','middle_01_r','ball_r','foot_r']
        rest=[on_screen(b) for b in points]
        def offsets():
            return [math.dist(start,on_screen(b)) for start,b in zip(rest,points)]
        for i,(peak,rebound) in enumerate(((2.18,2.43),(2.84,3.13))):
            yield from until_pin(peak)
            tug=travel()
            shift=offsets()
            check('Pull %d loads the mount without a kill'%(i+1),
                  (9 if i==0 else 13)<tug<(12 if i==0 else 16) and not falling() and not free()
                  and all(7<d<16 for d in grips()) and (foot-drawn('ball_r')).length()<3,
                  [tug,grips(),str(drawn('ball_r'))])
            check('Alternate leading hands over a steady right foot '+str(i+1),
                  shift[i]>40 and shift[i]>shift[1-i]+12 and max(shift[2:])<10,shift)
            yield from shot('pull-'+str(i+1)+'-'+name)
            yield from until_pin(rebound)
            check('Pull %d springs back'%(i+1),travel()<.3 and not falling() and max(offsets()[:2])<12,
                  [travel(),offsets()])
        yield from tap('E',.08)
        yield from until_pin(3.76)
        check('Only the third pull separates the core',travel()>34 and not free() and not falling()
              and all(7<d<16 for d in grips()) and min(offsets()[:2])>75,[travel(),grips(),offsets()])
        yield from stage.until(falling,.45)
        yield from until_pin(4.50)
        check('Inspect detached face before the throw',not free() and panel.is_visible() and travel()>76
              and panel.get_right_vector().dot(pc.get_control_rotation().get_forward_vector())>.8
              and all(7<d<16 for d in grips()),[travel(),grips(),str(panel.get_right_vector())])
        yield from shot('inspect-'+name)
        held=panel.get_world_location()
        yield from until_pin(5.28)
        check('Throw releases the same module',(panel.get_world_location()-held).length()>88 and not free(),report())
        yield from stage.until(free,1)
        check('Single extraction returns control and view',falling() and not core.get_attach_parent().is_visible()
              and max(map(abs,delta(before,pc.get_control_rotation())))<.2
              and abs(lens.field_of_view-95)<.3 and not can_execute() and rate()==1,
              report()+[delta(before,pc.get_control_rotation()),falling(),core.get_attach_parent().is_visible()])
        if side=='Right':
            yield from stage.until(lambda:sentry()!=guard,5.5)
            check('Pin respawns one live guard',not falling() and free() and not can_execute()
                  and (sentry().get_actor_location()-base).length()<1,report())
        yield from reset_fists()

    # Both directions in the same combo. Check the rendered POV separately from mouse aim.
    down(RMB,True)
    first=yield from approach(unlit=True)
    yield from stage.until(lambda:stance()=='BLOCK',.8)
    yield from play_time(.04)
    check('First block leans away',lean(first,2.2) and playing('Block'),[first,roll(),playing('Block')])
    yield from stage.until(lambda:' punch' in prompt() and not prompt().startswith(first),1.35)
    second=prompt().split()[0]
    # The second cue now overlaps the previous 250 ms block recoil. Require
    # that overlap, then verify the lens settles before the next release.
    check('Second warning overlaps first block',stance()=='BLOCK' and second!=first,report())
    yield from play_time(.17)
    check('Recenter before second punch',abs(roll())<.01 and prompt().startswith(second+' punch')
          and 'Parry now' not in prompt(),[roll(),prompt()])
    yield from stage.until(lambda:stance()=='BLOCK',.8)
    yield from play_time(.04)
    check('Second block leans the other way',lean(second,2.2) and second!=first,[second,roll()])
    check('Basic guard has no heartbeat',not heartbeat())
    check('Hold blocks both with controlled recoil',stance()=='BLOCK' and 113<gap()<118
          and rate()==1 and not falling(),report())
    yield from reset_fists()
    incoming=yield from approach(unlit=True)
    yield from tap(RMB,.56)
    check('Unguarded hit has a stronger kick',lean(incoming,4.3) and playing('Jab'),
          [incoming,roll(),playing('Jab')])
    check('An early tap released before contact misses',gap()>124 and rate()==1,report())
    yield from reset_fists()
    incoming=yield from approach(unlit=True)
    yield from stage.until(lambda:gap()>113,.8)
    yield from play_time(.045)
    check('Hurt without raised hands',lean(incoming,4.3) and gap()>124,[incoming,roll(),gap()])
    yield from shot('hurt')
    yield from play_time(.4)
    check('Hurt settles with aim unlocked',abs(roll())<.01 and free(),report()+[roll()])
    yield from reset_fists()
    # Measure on consecutive game frames. Retry once if an editor stall spans the deadline.
    for attempt in range(2):
        down(LMB,True)
        yield from play_time(.61)
        yield from timed()
        start=real()
        while rate()<.99 and real()-start<2.5:
            last=real()-start
            yield 0
        elapsed=real()-start
        if not attempt and last<1.6<elapsed and elapsed-last>.11:
            u.log_warning(f'Guard deadline missed by editor frame {last:.3f} -> {elapsed:.3f}')
            yield from reset_fists()
            continue
        check('Held attack cannot consume counter, window expires',1.50<elapsed<1.71
              and not falling() and free() and rate()==1,[last,elapsed,report()])
        yield from reset_fists()
        break

    # A late response still has two left jabs and a right finisher for either incoming side.
    for side in ('Left','Right'):
        yield from timed(side,weak=True)
        start=real()
        yield from stage.until(lambda:real()-start>=1.42,1)
        check(side+' counter is available late',stance()=='PERFECT' and 'Jab  /  jab  /  uppercut' in prompt()
              and rate()==.25 and abs(gap()-112)<2,report())
        down(LMB,True)
        yield from play_time(.07)
        down(LMB,False)
        check(side+' late counter opens left',stance()=='L JAB' and rate()==1,report())
        yield from stage.until(lambda:stance()=='R UPPER',.68)
        yield from play_time(.32)
        check('Late counter stuns',can_execute() and 'Roll over' in prompt() and not falling() and free(),report())
        if side=='Left':
            yield from tap('E',.09)
            check('Tap during ascent waits for landing',free() and not falling(),report())
            yield from stage.until(lambda:stance()=='TAKEDOWN',1)
            check('Buffered pin starts on landing',not free() and not pawn.character_movement.is_falling(),report())
            attempt=prop('AttemptId')
            yield from play_time(2.82)
            stage.call('RequestRegionDeath',attempt)
            yield from play_time(.4)
            check('Death cancels pin and pending core removal',free() and prop('AttemptId')==attempt+1
                  and not can_execute() and not falling() and abs(lens.field_of_view-95)<.2,report())
        else:
            yield from tap('E',.015)
            pc.set_control_rotation(u.Rotator(yaw=45))
            yield from play_time(.8)
            check('Turning away drops buffered pin',not can_execute() and free() and not falling(),report())
        yield from reset_fists()
        check('Retry cancels ascent',abs(pawn.get_actor_location().z-98)<4 and not heartbeat(),report())

    # E must be pressed after contact. A held key, distance and occlusion cannot pull a target in.
    yield from timed(weak=True)
    down('E',True)
    try:
        yield from tap(LMB,1.61)
        check('Pre-held E never executes',free() and can_execute() and not falling(),report())
    finally:
        down('E',False)
    yield from tap('F',.06)
    check('F cannot take over a frontal stun',can_execute() and free(),report())
    stage.pos(base.x+210,base.y)
    yield from tap('E',.07)
    check('No distant pin',free() and not can_execute(),report())
    stage.pos(base.x+112,base.y)
    gate=prop('TutorialGate')
    saved=gate.get_actor_transform()
    try:
        gate.set_actor_location(base+u.Vector(55,0,195),False,True)
        yield from tap('E',.08)
        check('Cover blocks pin',free() and not can_execute(),report())
    finally:
        gate.set_actor_transform(saved,False,True)
    yield from stage.until(can_execute,.5)
    yield from stage.until(lambda:' punch' in prompt(),3.4)
    check('Recovered guard resumes attacks and retains last-point execution',free() and not falling() and can_execute()
          and prop('LabSentryHealth')==1
          and (sentry().get_actor_location()-base).length()<2,report())
    yield from reset_fists()
    yield from timed(weak=True)
    yield from tap(LMB,1.82)
    stage.pos(base.x+65,base.y)
    yield from play_time(3.26)
    clearance=sum(a.get_component_by_class(u.CapsuleComponent).get_scaled_capsule_radius()
                  for a in (pawn,sentry()))
    separation=pawn.get_actor_location().x-sentry().get_actor_location().x
    check('Standing up never pushes the approaching player',abs(gap()-65)<2 and free() and not falling()
          and clearance<separation<clearance+5 and prop('LabSentryHealth')==1
          and 'Roll over' not in prompt(),report()+[separation,clearance])
    yield from reset_fists()
    yield from timed(weak=True)
    yield from tap(LMB,1.60)
    yield from tap('E',.37)
    check('Pin starts before target loss',not free() and not falling(),report())
    sentry().destroy_actor()
    yield from play_time(.35)
    check('Lost pin target restores input',free() and rate()==1 and not can_execute()
          and abs(lens.field_of_view-95)<.2,report())
    yield from reset_fists()

    # Free look must stay put until the player selects a target.
    stage.pos(base.x+136,base.y)
    pc.set_control_rotation(u.Rotator(yaw=165,pitch=-8))
    first=pc.get_control_rotation()
    yield from play_time(.27)
    drift=delta(first,pc.get_control_rotation())[0]
    check('No unrequested steering',abs(drift)<.1 and abs(gap()-136)<1 and free(),drift)
    # Reproduce the same physical turn at each player's horizontal sensitivity.
    settings=stage.OUT.parent/'MotionLab/look.cfg'
    values=settings.read_text().splitlines() if settings.exists() else []
    valid=len(values)==4 and all(v.isdigit() and int(v) in range(25,251,5) for v in values)
    mouse(11500/int(values[0]) if valid else 115,0)
    try:
        for _ in range(4):
            yield 0
    finally:
        down('Mouse2D',False)
    yield from play_time(.1)
    released=pc.get_control_rotation()
    yield from play_time(.45)
    check('Broad mouse turn has no pullback',abs(delta(first,released)[0])>55
          and max(map(abs,delta(released,pc.get_control_rotation())))<.2 and free(),
          [delta(first,released),delta(released,pc.get_control_rotation())])
    yield from reset_fists()

    yield from timed()
    pc.set_control_rotation(u.Rotator(yaw=85))
    yield from tap(LMB,.2)
    check('Turning away breaks slow motion and counter',abs(rate()-1)<.001 and free() and not falling(),report())
    yield from reset_fists()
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
    yield from tap('E',.64)
    yield from tap('One',.44)
    yield from timed()
    yield from tap('Two',.1)
    check('Reselecting melee preserves parry',heartbeat() and prop('LabTool')==2 and rate()==.25
          and not prop('LabDiscReady') and stance()=='PERFECT',report())
    yield from tap('Three',.32)
    check('Gear change restores speed',not heartbeat() and prop('LabTool')==3 and rate()==1 and not falling(),report())
    yield from reset_fists()
    yield from timed()
    sentry().destroy_actor()
    yield from play_time(.25)
    check('Target loss releases time and input',rate()==1 and free() and stance()=='STAND',report())
    yield from reset_fists()
    yield from timed()
    attempt=prop('AttemptId')
    stage.call('RequestRegionDeath',attempt)
    yield from play_time(.4)
    check('Death during slow motion',not heartbeat() and prop('AttemptId')==attempt+1 and free() and not falling() and rate()==1,report())
    yield from timed()
    down(LMB,True)
    yield from play_time(.055)
    down(LMB,False)
    yield from reset_fists()
    yield from play_time(.54)
    check('No late counter on new guard',not falling() and free() and rate()==1,report())
    yield from timed()
    yield from reset_fists()

    # Walking into a guarded attack must stop at the torso, not ride the punching arm.
    yield from approach(unlit=True)
    down(RMB,True)
    down('W',True)
    try:
        yield from play_time(.38)
        near=gap()
        yield from play_time(.32)
        check('Standing guard has solid body and stable reach',62<near<92 and abs(gap()-near)<2
              and stance()=='BLOCK',[near,report()])
    finally:
        down('W',False)
        down(RMB,False)
    yield from reset_fists()
    # Close contact and leaving reach after a perfect block.
    yield from approach(83)
    yield from stage.until(lambda:'Parry now' in prompt(),.91)
    down(RMB,True)
    yield from stage.until(lambda:stance()=='PERFECT' or gap()>123,.38)
    down(RMB,False)
    check('Close parry works',stance()=='PERFECT',report())
    yield from shot('close')
    stage.pos(base.x+182,base.y)
    yield from tap(LMB,.24)
    check('Out of reach cancels counter',free() and rate()==1 and not falling(),report())
    yield from reset_fists()
    yield from timed()
    down(LMB,True)
    yield from play_time(.06)
    down(LMB,False)
    shutter=prop('TutorialGate')
    saved=shutter.get_actor_transform()
    try:
        shutter.set_actor_location(base+u.Vector(60,0,195),False,True)
        yield from play_time(.35)
        check('Cover cancels uppercut before contact',abs(pawn.get_actor_location().z-98)<4 and free() and not falling() and rate()==1,report())
    finally:
        shutter.set_actor_transform(saved,False,True)
    yield from reset_fists()

    stage.d.set_editor_property('LabAttackWeights',u.Vector(1,0,0))
    # Looking away or holding a blade cannot turn RMB into an unarmed block.
    for armed in (False,True):
        if armed:
            yield from reset()
        stage.pos(base.x+112,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180 if armed else 0,pitch=-10))
        down(RMB,True)
        try:
            yield from stage.until(lambda:prop('LabAlert')=='Chase',1)
            yield from play_time(.75)
            check('Blade remains aim' if armed else 'Cannot block behind the player',
                  gap()>125 and rate()==1 and not falling() and (not armed or lens.field_of_view<84),report())
            if armed:
                yield from play_time(.26)
                check('Blade aim stays zoomed after recoil',abs(roll())<.01 and lens.field_of_view<84,report()+[roll()])
        finally:
            down(RMB,False)
        yield from reset_fists()

    # An input outside the final window must not become a parry even when held through contact.
    yield from approach(unlit=True)
    yield from play_time(.275)
    down(RMB,True)
    try:
        yield from play_time(.36)
        check('Press before window gives ordinary block',stance()=='BLOCK' and rate()==1
              and abs(gap()-112)<2,report())
    finally:
        down(RMB,False)
    yield from reset_fists()
    yield from timed()
    start=real()
    down('Tab',True)
    try:
        yield from stage.until(pc.is_look_input_ignored,.35)
        check('Wheel cancels counter before timeout',rate()==1 and not falling() and real()-start<.42,
              [real()-start,report()])
    finally:
        down('Tab',False)
    yield from reset_fists()
    set_rate(.6)
    try:
        yield from approach()
        yield from stage.until(lambda:'Parry now' in prompt(),.91)
        down(RMB,True)
        yield from stage.until(lambda:stance()=='PERFECT',.32)
        down(RMB,False)
        check('Slow motion scales existing time',abs(rate()-.15)<.001,report())
        yield from tap('BackSpace',.28)
        check('Restore pre-existing rate',abs(rate()-.6)<.001 and free(),report())
    finally:
        down(RMB,False)
        set_rate(1)
    check('Both opening hands observed',set(openings)=={'Left','Right'},openings)
    yield from timed()
    stage.d.destroy_actor()
    yield from play_time(.13)
    check('Removing director clears focus and tilt',not heartbeat() and rate()==1 and abs(roll())<.01,[rate(),roll()])


if __name__=='__main__':
    stage.run=run
    stage.start()
