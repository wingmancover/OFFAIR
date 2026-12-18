"""Motion Lab shoulder carry, using engine input and controlled positions in PIE."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry, behind_patrol
from validate_motion_lab import first_person_arms, stage, check, prop, down, play_time, tap, position, face, shot, quick_throw, link_camera, mouse_aim

stage.OUT = Path(__file__).resolve().parents[2]/'Saved/LabCarryPIE'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    # Sample the post before the first patrol leg, independent of PIE startup time.
    yield from tap('BackSpace',.18)
    pawn,pc = stage.p,stage.pc
    mesh = lambda: sentry().skeletal_mesh_component
    hip = lambda: mesh().get_socket_location('pelvis')
    falling = lambda: mesh().is_simulating_physics('pelvis')
    stance = lambda: prop('LabStance')
    prompt = lambda: prop('PromptText')
    post = sentry().get_actor_location()
    disc = prop('LabDisc')
    gate = prop('TutorialGate')

    arms = first_person_arms(pawn)
    body, = [m for m in pawn.get_components_by_class(u.PoseableMeshComponent)
             if m.get_editor_property('first_person_primitive_type')==u.FirstPersonPrimitiveType.WORLD_SPACE_REPRESENTATION]
    lens = pawn.get_component_by_class(u.CameraComponent)

    def support():
        # Compare in real centimetres, after the owner lens transforms the arm.
        eye = lens.get_world_location()
        forward = pc.get_control_rotation().get_forward_vector()
        scale = lens.get_editor_property('first_person_scale') if lens.get_editor_property('enable_first_person_scale') else 1
        ratio = math.tan(math.radians(lens.field_of_view/2))/math.tan(math.radians(lens.get_editor_property('first_person_field_of_view')/2))
        space = u.BoneSpaces.WORLD_SPACE

        def rendered(bone):
            ray = arms.get_bone_location_by_name(bone,space)-eye
            return eye+(ray*ratio+forward*(ray.dot(forward)*(1-ratio)))*scale

        def hand_contact(side,top,end):
            cap = mesh().get_socket_location(top)
            shaft = mesh().get_socket_location(end)-cap
            axis = shaft*(1/shaft.length())
            wrist = rendered('hand_'+side)
            knuckle = rendered('middle_01_'+side)
            palm = (wrist+knuckle)*.5-cap
            offset = palm.dot(axis)
            radius = (palm-axis*offset).length()
            mismatch = max((rendered(b+side)-body.get_bone_location_by_name(b+side,space)).length()
                           for b in ('lowerarm_','hand_','middle_01_'))
            elbow = rendered('lowerarm_'+side)
            a,b = knuckle-wrist,wrist-elbow
            bend = math.degrees(math.acos(max(-1,min(1,a.dot(b)/max(.001,a.length()*b.length())))))
            wrap = (rendered('middle_03_'+side)-rendered('thumb_03_'+side)).length()
            return radius,offset/shaft.length(),mismatch,bend,wrap,wrist.z-elbow.z

        return hand_contact('l','lowerarm_r','hand_r'),hand_contact('r','thigh_r','calf_r')

    def contact(label,samples):
        for name,values,lo,hi,spread in [('left grip on wrist',[s[0] for s in samples],4.4,6.1,6),
                                         ('right support above knee',[s[1] for s in samples],6.7,8.7,12)]:
            radii,along,error,bend,wrap,drop = zip(*values)
            detail = dict(frames=len(samples),radius=[min(radii),max(radii)],along=[min(along),max(along)],
                          max_error_cm=max(error),max_wrist_deg=max(bend),min_wrap_cm=min(wrap),
                          min_elbow_drop_cm=min(drop))
            check(label+' '+name,min(radii)>lo and max(radii)<hi and min(along)>.67 and max(along)<.87
                  and max(error)<.55 and max(bend)<38 and min(wrap)>spread and min(drop)>-4,detail)

    def across_shoulders(label):
        right = pawn.get_actor_right_vector()
        eye = lens.get_world_location()
        def lateral(bone):
            return (mesh().get_socket_location(bone)-eye).dot(right)
        # The abdomen crosses behind the neck. Head to the left, knees to the right.
        chest = mesh().get_socket_location('spine_04')-eye
        check(label+' load crosses both shoulders',
              lateral('head')<-25 and lateral('hand_r')<-15 and lateral('calf_r')>25
              and lateral('calf_l')>25 and 9<lateral('pelvis')<27
              and -20<chest.z<12 and chest.dot(pawn.get_actor_forward_vector())<-8,
              [str(chest),lateral('head'),lateral('calf_r'),lateral('calf_l')])

    def blade_kill():
        stage.pos(post.x-330,post.y)
        yield from play_time(.1)
        if prop('LabTool')!=2:
            yield from tap('Two',.37)
        core = next(b for b in sentry().get_components_by_class(u.BoxComponent)
                    if b.get_unscaled_box_extent().z==12)
        stage.look(core.get_world_location())
        yield from play_time(.1)
        yield from quick_throw(.23)
        yield from play_time(1.25)
        check('Knife embedded in fallen guard',falling() and disc.get_attach_parent_actor()==sentry())
        yield from position(hip().x-115,hip().y)
        yield from face(hip())
        check('Aim at ragdoll to carry','Carry sentry' in prompt(),[str(hip()),prompt()])

    def hold(label):
        down('E',True)
        try:
            yield from play_time(.77)
            check('Committed lift',stance()=='LIFT' and not falling(),[stance(),str(hip())])
            yield from shot(label+'-lift-start')
            feet = [mesh().get_socket_location('foot_'+side).z for side in ('l','r')]
            check('Feet clear mat at lift',min(feet)>0,feet)
            yield from play_time(.17)
            yield from shot(label+'-lift-mid')
            feet = [mesh().get_socket_location('foot_'+side).z for side in ('l','r')]
            check('Feet clear mat mid lift',min(feet)>0,feet)
            yield from play_time(.64)
            check('Holding original key cannot drop',stance()=='CARRY' and not falling(),stance())
        finally:
            down('E',False)
        yield from play_time(.12)

    yield from position(post.x-132,post.y)
    yield from face(post+u.Vector(0,0,103))
    down('E',True)
    yield from play_time(.85)
    down('E',False)
    check('Living sentry cannot be lifted',not falling() and stance()=='STAND')
    yield from tap('BackSpace',.42)
    yield from blade_kill()
    yield from shot('aim')
    old = sentry()
    down('E',True)
    yield from play_time(.23)
    yield from shot('hold')
    pc.set_control_rotation(u.Rotator())
    yield from play_time(.7)
    check('Turning away cancels',falling() and not prompt() and old==sentry(),prompt())
    yield from face(hip())
    yield from play_time(.7)
    check('Re-aim requires a fresh press',falling() and stance()!='LIFT')
    down('E',False)
    yield from tap('BackSpace',.45)

    yield from blade_kill()
    old = sentry()
    yield from hold('knife')
    pc.set_control_rotation(u.Rotator())
    yield from play_time(.3)
    start = pawn.get_actor_location()
    across_shoulders('Standing')
    check('Pelvis at shoulder height',abs(hip().z-start.z-76)<20,str(hip()-start))
    check('Knife follows the carried core',disc.get_attach_parent_actor()==old and
          not prop('LabDiscReady') and (disc.get_actor_location()-hip()).length()<85)
    contact('Standing',[support()])
    yield from shot('carry')

    # Observe the actual world pose without initiating a hack or changing the map.
    cam = prop('TutorialCamera')
    saved = cam.get_actor_transform()
    fov = cam.camera_component.field_of_view
    eye = lens.get_world_location()
    try:
        pc.set_view_target_with_blend(cam,0)
        cam.camera_component.set_field_of_view(47.)
        for name,offset,target in [('carry-front',u.Vector(402,0,-40),u.Vector(0,0,-76)),
                                   ('carry-knee',u.Vector(140,110,-6),u.Vector(12,34,-24)),
                                   ('carry-wrist',u.Vector(140,-110,-26),u.Vector(22,-29,-42))]:
            center = eye+target
            loc = center+offset
            cam.set_actor_location_and_rotation(loc,u.MathLibrary.find_look_at_rotation(loc,center),False,True)
            yield from play_time(.28)
            def palm(side):
                return (body.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)
                        +body.get_bone_location_by_name('middle_01_'+side,u.BoneSpaces.WORLD_SPACE))*.5
            left = (palm('l')-mesh().get_socket_location('hand_r')).length()
            right = (palm('r')-mesh().get_socket_location('calf_r')).length()
            check(name+' both hands on sentry',pc.get_view_target()==cam and stance()=='CARRY'
                  and left<12 and right<17,[left,right])
            yield from shot(name)
    finally:
        pc.set_view_target_with_blend(pawn,0)
        cam.set_actor_transform(saved,False,True)
        cam.camera_component.set_field_of_view(fov)
    yield from play_time(.25)
    check('Return from observer keeps carry',pc.get_view_target()==pawn and stance()=='CARRY')
    contact('Returning to player',[support()])
    down('Tab',True)
    yield from play_time(.38)
    down('Tab',False)
    check('Wheel cannot take over',not pc.is_look_input_ignored() and stance()=='CARRY')
    pc.set_control_rotation(u.Rotator(0,38,0))
    yield from play_time(.25)
    contact('Looking up',[support()])
    yield from shot('look-up')
    pc.set_control_rotation(u.Rotator(0,-24,0))
    yield from play_time(.18)
    contact('Looking at shoulder',[support()])
    yield from shot('shoulder-contact')
    pc.set_control_rotation(u.Rotator(0,-52,90))
    yield from play_time(.25)
    across_shoulders('Turn and look down')
    contact('Turn and look down',[support()])
    yield from shot('look-down')
    samples = []
    for i in range(33):
        pc.set_control_rotation(u.Rotator(0,-76+3.5*i,90+4*i))
        yield 0
        samples.append(support())
    contact('Turning through pitch sweep',samples)
    pc.set_control_rotation(u.Rotator())
    down('LeftShift',True)
    down('W',True)
    try:
        samples = []
        end = u.GameplayStatics.get_time_seconds(stage.w)+1.14
        while u.GameplayStatics.get_time_seconds(stage.w)<end:
            yield 0
            samples.append(support())
        contact('Walking',samples)
        speed = pawn.get_velocity().length()
        check('Carry walk, no sprint',stance()=='CARRY' and 125<speed<310 and
              (pawn.get_actor_location()-start).length()>170,[speed,str(pawn.get_actor_location())])
    finally:
        down('W',False)
        down('LeftShift',False)
    yield from play_time(.35)
    yield from tap('LeftControl',.34)
    check('Can sneak with body',pawn.is_crouched and stance()=='CARRY' and 88<hip().z<124,str(hip()))
    across_shoulders('Crouching')
    contact('Crouching',[support()])
    yield from shot('sneak')
    yield from tap('LeftControl',.34)
    for key in ('LeftMouseButton','Q','F','Three'):
        yield from tap(key)
        check(key+' does not interrupt carry',stance()=='CARRY' and not prop('RemoteActive') and
              prop('LabTool')==2 and sentry()==old)
    yield from play_time(2)
    check('Respawn suspended beyond five seconds',sentry()==old and stance()=='CARRY')
    saved = gate.get_actor_transform()
    try:
        gate.set_actor_location(pawn.get_actor_location()+u.Vector(94,0,95),False,True)
        yield from tap('E',.56)
        check('Wall prevents drop',stance()=='CARRY' and not falling())
    finally:
        gate.set_actor_transform(saved,False,True)
    yield from tap('E',.15)
    check('Fresh E lowers',stance()=='LOWER',stance())
    yield from shot('lowering')
    yield from play_time(1.12)
    check('Physics restored ahead on mat',falling() and hip().z<42 and
          (hip()-post).length()>180,[str(post),str(hip()),stance()])
    yield from face(hip())
    yield from shot('put-down')
    check('Moved body can be picked up again','Carry sentry' in prompt(),prompt())
    yield from play_time(2.6)
    check('Drop restarts full delay',sentry()==old)
    yield from play_time(1.65)
    check('Fresh guard, blade left at drop',sentry()!=old and not falling() and
          not disc.get_attach_parent_actor() and not prop('LabDiscReady') and
          (disc.get_actor_location()-post).length()>175,str(disc.get_actor_location()))
    yield from face(disc)
    yield from tap('E',.34)
    check('One recoverable knife',prop('LabDiscReady'))
    yield from tap('BackSpace',.45)

    stage.pos(post.x-120,post.y)
    yield from play_time(.12)
    yield from tap('LeftControl',.35)
    stage.look(post+u.Vector(0,0,120))
    yield from play_time(.1)
    yield from tap('F',.42)
    yield from stage.until(lambda: falling() and not pc.is_move_input_ignored(),6)
    yield from play_time(.65)
    yield from position(hip().x-104,hip().y)
    yield from face(hip())
    check('Takedown leaves carryable body','Carry sentry' in prompt(),[prompt(),str(hip())])
    yield from tap('E',.23)
    check('Tap alone leaves body on ground',falling() and stance()!='LIFT')
    yield from hold('crouch')
    contact('Crouched takedown',[support()])
    old = sentry()
    yield from tap('BackSpace',.43)
    check('Retry clears carry and input',sentry()!=old and not falling() and
          stance()=='STAND' and prop('LabDiscReady') and not pc.is_move_input_ignored())

    yield from blade_kill()
    saved = gate.get_actor_transform()
    try:
        gate.set_actor_location(hip()+u.Vector(-60,0,245),False,True)
        yield from play_time(.12)
        down('E',True)
        yield from play_time(.84)
        check('Obstruction blocks lift',falling() and 'Carry sentry' not in prompt(),prompt())
        down('E',False)
    finally:
        gate.set_actor_transform(saved,False,True)
    yield from face(hip())
    check('Restored line of sight','Carry sentry' in prompt(),prompt())
    yield from hold('unblocked')
    old = sentry()
    stage.pos(post.x,post.y,-360)
    yield from play_time(.5)
    check('Death resets carried blade and body',sentry()!=old and not falling() and stance()=='STAND'
          and prop('LabDiscReady') and not disc.get_attach_parent_actor())

    yield from blade_kill()
    yield from hold('first')
    yield from tap('E',1.3)
    yield from face(hip())
    check('Dropped body still in reach',falling() and 'Carry sentry' in prompt(),[str(hip()),prompt()])
    yield from hold('repeat')
    contact('Lift after drop',[support()])
    sentry().destroy_actor()
    yield from play_time(.42)
    check('Destroyed carrier leaves blade on the floor',not disc.get_attach_parent_actor() and
          not prop('LabDiscReady') and abs(disc.get_actor_location().z-post.z)<10,str(disc.get_actor_location()))
    check('Lost target releases shoulder',stance()=='STAND' and not falling() and
          not pc.is_move_input_ignored() and not pc.is_look_input_ignored(),stance())

    yield from tap('BackSpace',.42)
    yield from blade_kill()
    yield from face(disc)
    check('Both actions offered on embedded knife','HOLD E' in prompt() and 'Recover' in prompt(),prompt())
    yield from tap('E',.34)
    check('Short press recovers blade without lifting',prop('LabDiscReady') and
          not disc.get_attach_parent_actor() and falling() and stance()=='STAND')

    # Leave the pistol selected through a carry, using the actual camera and pickups.
    yield from tap('BackSpace',.42)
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
    yield from behind_patrol(post)
    core = next(b for b in sentry().get_components_by_class(u.BoxComponent)
                if b.get_unscaled_box_extent().z==12)
    stage.look(core.get_world_location())
    yield from play_time(.12)
    down('RightMouseButton',True)
    try:
        yield from play_time(.29)
        yield from tap('LeftMouseButton',.35)
    finally:
        down('RightMouseButton',False)
    yield from play_time(.78)
    check('Pistol kill',falling() and prop('Ammo')==2)
    yield from position(hip().x-115,hip().y)
    yield from face(hip())
    yield from hold('hush')
    contact('HUSH stowed',[support()])
    yield from tap('LeftMouseButton')
    yield from tap('One')
    yield from tap('R')
    check('Carrying stows HUSH without firing, reloading or switching',
          prop('Ammo')==2 and prop('LabTool')==3 and stance()=='CARRY')
    yield from tap('E',1.12)
    check('Put down restores HUSH',falling() and prop('LabTool')==3 and prop('Ammo')==2)
    yield from tap('LeftMouseButton')
    check('Restored pistol can fire',prop('Ammo')==1)
    yield from tap('BackSpace',.42)


if __name__=='__main__':
    stage.run=run
    stage.start()
