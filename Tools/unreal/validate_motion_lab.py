"""Rendered Motion Lab PIE. Inject UE keys and reset test positions between stations."""
from pathlib import Path
import sys
import math
import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
import validate_region_puzzle as stage
from validate_remote_look import aim as mouse_aim, mouse, delta

stage.OUT = Path(__file__).resolve().parents[2] / 'Saved/LabPIE'
stage.report['input'] = 'Engine keys and Mouse2D, controlled body positions and death fixture'
check, prop, down = stage.check, stage.prop, stage.input_down


def first_person_arms(pawn):
    arms, = [part for part in pawn.get_components_by_class(u.PoseableMeshComponent)
             if part.get_editor_property('only_owner_see')]
    return arms


def ledge_contacts(arms,lens,obstacle,direction):
    # Compare both rigs at rendered depth, not the unscaled camera-space wrist.
    center,half = obstacle.get_actor_bounds(True)
    edge = center.x-direction*half.x
    top = center.z+half.z+1  # Course_Top
    body, = [c for c in stage.p.get_components_by_class(u.PoseableMeshComponent)
             if c.get_editor_property('first_person_primitive_type')==u.FirstPersonPrimitiveType.WORLD_SPACE_REPRESENTATION]
    eye=lens.get_world_location()
    view=stage.pc.get_control_rotation().get_forward_vector()
    scale=lens.get_editor_property('first_person_scale') if lens.get_editor_property('enable_first_person_scale') else 1
    ratio=math.tan(math.radians(lens.field_of_view/2))/math.tan(math.radians(lens.get_editor_property('first_person_field_of_view')/2))
    def sample(mesh,bone):
        p=mesh.get_bone_location_by_name(bone,u.BoneSpaces.WORLD_SPACE)
        if mesh==arms:
            ray=p-eye
            p=eye+(ray*ratio+view*(ray.dot(view)*(1-ratio)))*scale
        return [round((p.x-edge)*direction,2),round(p.y-center.y,2),round(p.z-top,2)]
    return [[sample(mesh,b+'_'+side) for b in ('hand','middle_01','middle_03','thumb_03','index_03','pinky_03')]
            for mesh in (arms,body) for side in ('l','r')]


def planted(hands):
    for wrist,knuckle,*tips in hands:
        if not (-1<wrist[0]<2.5 and 2<wrist[2]<4 and 5<knuckle[0]<13 and 1<knuckle[2]<3.5):
            return False
        if not all(0<p[0]<24 and .25<p[2]<2.3 for p in tips):
            return False
    return True


def play_time(seconds):
    end = u.GameplayStatics.get_time_seconds(stage.w) + seconds
    while u.GameplayStatics.get_time_seconds(stage.w)<end:
        yield 0


def tap(name, delay=.18):
    down(name,True)
    try:
        yield from play_time(.08)
    finally:
        down(name,False)
    yield from play_time(delay)


def solo_drill():
    """Select the original single-target, damage-enabled fixture in PIE only."""
    stage.d.set_editor_property('LabSoloDrill',True)
    stage.d.set_editor_property('LabDamageEnabled',True)
    yield from tap('BackSpace',.2)


def position(x,y,z=100):
    stage.pos(x,y,z)
    stage.pc.set_control_rotation(u.Rotator())
    yield from play_time(.35)


def face(actor):
    stage.look(actor)
    yield .24


def shot(name):
    if 'nullrhi' in u.SystemLibrary.get_command_line().lower():
        return
    path = stage.OUT/(name+'.png')
    previous = path.stat().st_mtime_ns if path.exists() else 0
    u.SystemLibrary.execute_console_command(stage.w, f'HighResShot 960x540 filename="{path.as_posix()}"')
    yield from stage.until(lambda: path.exists() and path.stat().st_mtime_ns > previous,8)
    stage.report['captures'].append(str(path))


def action_frame(name):
    # Hold the action long enough to render a frame without skipping its recovery.
    u.GameplayStatics.set_global_time_dilation(stage.w,.12)
    try:
        yield from play_time(.018)
        yield from shot(name)
        yield from play_time(.02)
    finally:
        u.GameplayStatics.set_global_time_dilation(stage.w,1)


def wheel_select(name,x,y,expected,click=False,after_release=None):
    pc = stage.pc
    entry = pc.get_control_rotation()
    before = prop('LabTool')
    ammo = prop('Ammo')
    down('Tab',True)
    try:
        yield from play_time(.36)
        check(name+' captures look only',pc.is_look_input_ignored() and not pc.is_move_input_ignored())
        mouse(x,y)
        for _ in range(5):
            yield 0
        # Zero the axis without flushing the held keys in the PIE input fixture.
        mouse(0,0)
        if click:
            down('LeftMouseButton',True)
        yield from play_time(.16)
        check(name+' preview before release',pc.is_look_input_ignored() and prop('LabTool')==before
              and max(map(abs,delta(entry,pc.get_control_rotation())))<.05)
        yield from shot(name)
        yield from play_time(.10)
    finally:
        down('Tab',False)
        down('Mouse2D',False)
        if click:
            down('LeftMouseButton',False)
    if after_release:
        yield from after_release()
    else:
        yield from play_time(.34)
    check(name+' release restores look',prop('LabTool')==expected and not pc.is_look_input_ignored()
          and prop('Ammo')==ammo and max(map(abs,delta(entry,pc.get_control_rotation())))<.05,
          [prop('LabTool'),prop('Ammo')])


def hush_front(mesh):
    rot = mesh.get_world_rotation()
    return mesh.get_world_location()+rot.get_forward_vector()*25.75+rot.get_up_vector()*6.15


def hush_sample(mesh, capture=False):
    # Read the rendered effect's far end before expiry. Values are fractions of the half-view width.
    manager = u.GameplayStatics.get_player_camera_manager(stage.w,0)
    meshes = lambda: set(u.GameplayStatics.get_all_actors_of_class(stage.w,u.StaticMeshActor))
    u.GameplayStatics.set_global_time_dilation(stage.w,.1)
    try:
        yield from play_time(.02)
        existing = meshes()
        view,eye = manager.get_camera_rotation(),manager.get_camera_location()
        before = prop('Ammo')
        down('LeftMouseButton',True)
        yield from stage.until(lambda: prop('Ammo')==before-1,.4)
        created = [a for a in meshes()-existing if a.get_actor_scale3d().x>.5]
        check('HUSH draws one live effect',len(created)==1,len(created))
        fx = created[0]
        def endpoint(sign):
            return fx.get_actor_location()+fx.get_actor_forward_vector()*(sign*50*fx.get_actor_scale3d().x)
        lens = stage.p.get_component_by_class(u.CameraComponent)
        fov = lens.field_of_view
        model_fov = lens.get_editor_property('first_person_field_of_view')
        def error():
            rotation,origin = manager.get_camera_rotation(),manager.get_camera_location()
            def project(point,angle):
                v = point-origin
                scale = v.dot(rotation.get_forward_vector())*math.tan(math.radians(angle*.5))
                return [v.dot(axis)/scale for axis in (rotation.get_right_vector(),rotation.get_up_vector())]
            return math.dist(project(hush_front(mesh),model_fov),project(endpoint(-1),fov))
        offset = endpoint(1)-eye
        errors = [error()]
        yield from play_time(.022)
        errors.append(error())
        check('HUSH light tracks the view mesh during animation',max(errors)<.004,
              [round(e,6) for e in errors])
        if capture:
            yield from shot('pistol-light')
        half = offset.dot(view.get_forward_vector())*math.tan(math.radians(fov*.5))
        return [round(offset.dot(v)/half,5) for v in (view.get_right_vector(),view.get_up_vector())]
    finally:
        u.GameplayStatics.set_global_time_dilation(stage.w,1)


def quick_throw(delay=0):
    # Press aim and attack together for the shortest preparation path.
    down('RightMouseButton',True)
    try:
        yield from tap('LeftMouseButton',delay)
    finally:
        down('RightMouseButton',False)


def throw_for_fists():
    # Put the real blade on the floor within reach. Never grant fists through a debug property.
    look=stage.pc.get_control_rotation()
    stage.pc.set_control_rotation(u.Rotator(pitch=-60,yaw=90))
    yield from play_time(.08)
    yield from quick_throw()
    yield from play_time(.52)
    stage.pc.set_control_rotation(look)
    check('Throw keeps melee selected',prop('LabTool')==2 and not prop('LabDiscReady')
          and not prop('LabDisc').get_editor_property('hidden'))


def check_flight(anchor):
    disc,gate = prop('LabDisc'),prop('TutorialGate')
    world = disc.static_mesh_component
    held = [mesh for mesh in stage.p.get_components_by_class(u.StaticMeshComponent)
            if mesh.get_attach_parent()==anchor]
    check('Both views share the bayonet mesh and finish',len(held)==1 and held[0].static_mesh==world.static_mesh
          and world.static_mesh.get_name()=='SM_LabBayonet' and world.get_num_materials()==1
          and held[0].get_material(0)==world.get_material(0) and world.get_material(0).get_name()=='M_LabBayonet')

    clock = lambda: u.GameplayStatics.get_time_seconds(stage.w)
    def launch(at,target):
        yield from position(*at)
        yield from tap('Two',.3)
        yield from face(target)
        yield from quick_throw()
        yield from stage.until(lambda: not prop('LabDiscReady'),2)

    def reset():
        yield from tap('BackSpace',.35)
        check('Release and reset blade',prop('LabDiscReady') and not disc.get_attach_parent_actor()
              and disc.get_editor_property('hidden') and anchor.is_visible() and prop('LabTool')==2)

    aim = u.Vector(3650,0,166)
    yield from launch((2650,0),aim)
    released = clock()
    start = disc.get_actor_location()
    yield from stage.until(lambda: disc.get_actor_location().x>=3060,2)
    middle = disc.get_actor_location()
    check('Fast release without upward lob',not anchor.is_visible() and not disc.get_attach_parent_actor()
          and start.x<3000 and 3400>middle.x>=3060 and 153<middle.z<start.z<171,
          [start.x,start.z,middle.x,middle.z])
    yield from stage.until(lambda: disc.get_attach_parent_actor() is not None,2)
    end = disc.get_actor_location()
    elapsed = clock()-released
    check('Short flight descends and pins to gate face',disc.get_attach_parent_actor()==gate and
          abs(end.x-3617.5)<1 and abs(end.z-145.9)<2 and middle.z>end.z+6 and .12<elapsed<.31,
          [end.x,end.z,middle.z,elapsed])
    shift = u.Vector(0,0,65)
    gate.set_actor_location(gate.get_actor_location()+shift,False,True)
    yield from play_time(.25)
    check('Pinned blade follows moving gate',(disc.get_actor_location()-end-shift).length()<.1)
    yield from position(3480,110)
    yield from face(disc)
    yield from shot('blade-gate')
    yield from tap('E',.32)
    check('Recovery detaches from gate',prop('LabDiscReady') and not disc.get_attach_parent_actor())
    yield from reset()

    # The same level throw must follow the same path even when the gate moves closer.
    lens = stage.p.get_component_by_class(u.CameraComponent)
    for offset in (0,480):
        yield from position(2650,0)
        yield from tap('Two',.38)
        down('RightMouseButton',True)
        try:
            yield from play_time(.38)
            if offset:
                gate.set_actor_location(gate.get_actor_location()-u.Vector(offset,0,0),False,True)
                yield from play_time(.25)
            yield from shot('blade-aim-near' if offset else 'blade-aim-far')
            yield from play_time(.14)
            check('Aiming zooms without releasing the blade',prop('LabDiscReady') and disc.get_editor_property('hidden')
                  and not disc.get_attach_parent_actor() and abs(lens.field_of_view-82)<.2)
            eye = lens.get_world_location()
            yield from tap('LeftMouseButton',.47)
            check('Held aim does not turn into guard after release',prop('LabTool')==2 and not prop('LabDiscReady')
                  and prop('LabStance') not in ('GUARD','BLOCK','PERFECT') and abs(lens.field_of_view-95)<.2)
            hit = disc.get_actor_location()
            seconds = (3617.5-offset-eye.x-30)/4600
            expected = u.Vector(3617.5-offset,eye.y+8-39*seconds,eye.z-490*seconds**2)
            drop = eye.z-hit.z
            check('Level throw drops without rising, gate offset '+str(offset),
                  4<drop<6 if offset else 19<drop<22,drop)
            check('Fixed release and gravity, gate offset '+str(offset),disc.get_attach_parent_actor()==gate
                  and (hit-expected).length()<1,[hit.x,hit.y,hit.z,(hit-expected).length()])
        finally:
            down('RightMouseButton',False)
        yield from reset()

    # Introduce a blocker after release, outside the original straight sightline.
    target = prop('LabDrones')[1]
    yield from launch((2650,0),aim)
    target.set_actor_location(u.Vector(3190,4,188),False,True)
    yield from play_time(.62)
    check('Arc hits late blocker before gate',disc.get_attach_parent_actor()==target
          and target.get_editor_property('hidden') and 159<disc.get_actor_location().z<165)
    yield from reset()
    check('Hit drone restored',not target.get_editor_property('hidden'))

    # Re-selecting melee during a throw cannot stow it, cancel it or create another blade.
    yield from position(2650,0)
    yield from face(aim)
    yield from quick_throw()
    yield from tap('One',.46)
    check('Melee shortcut cannot stow a pending throw',prop('LabTool')==2 and not prop('LabDiscReady')
          and not disc.get_editor_property('hidden') and not anchor.is_visible())
    yield from reset()

    yield from launch((4950,850),u.Vector(4950,1610,170))
    yield from play_time(.68)
    wall = disc.get_actor_location()
    # At 7.3 m the blade has dropped about 11.3 cm from the sightline.
    check('Pin on visible side panel, not behind it',abs(wall.y-1580)<1 and abs(wall.z-158.7)<2,
          [wall.x,wall.y,wall.z])
    yield from position(4850,1440)
    yield from face(disc)
    yield from shot('blade-panel')
    yield from tap('E',.32)
    check('Recover from cladding',prop('LabDiscReady'))

    yield from launch((4700,1200),u.Vector(5300,1200,0))
    yield from play_time(.6)
    floor = disc.get_actor_location()
    check('Gravity brings the blade down short of the sightline',abs(floor.z)<.2 and abs(floor.x-5273.7)<2,
          [floor.x,floor.z])
    yield from reset()
    yield from tap('Two',.3)
    yield from quick_throw()
    check('Windup keeps blade in hand',prop('LabDiscReady') and anchor.is_visible()
          and disc.get_editor_property('hidden'))
    stage.call('RequestRegionDeath',prop('AttemptId'))
    yield from play_time(.8)
    check('Death cancels pending throw',prop('LabDiscReady') and anchor.is_visible()
          and disc.get_editor_property('hidden'))
    yield from launch((2650,0),aim)
    check('In flight before death',not prop('LabDiscReady') and not disc.get_attach_parent_actor())
    stage.call('RequestRegionDeath',prop('AttemptId'))
    yield from play_time(.8)
    check('Death cancels flight without delayed pin',prop('LabDiscReady') and not disc.get_attach_parent_actor()
          and disc.get_editor_property('hidden'))
    yield from reset()


def link_camera():
    yield from stage.until(lambda:'[E]  Hack camera' in prop('PromptText'),1.25)
    yield from tap('E',.18)
    check('Single E tap connects and stays in camera',prop('RemoteActive'))


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from solo_drill()
    pawn,pc = stage.p,stage.pc
    movement = pawn.character_movement
    lens = pawn.get_component_by_class(u.CameraComponent)
    arms = first_person_arms(pawn)
    def height():
        return lens.get_world_location().z
    def state():
        point = pawn.get_actor_location()
        return [prop('LabStance'),prop('PromptText'),round(point.x),round(point.y),round(point.z),
                round(height()),movement.max_walk_speed,round(lens.field_of_view,2)]
    def hidden(actor):
        return actor.get_editor_property('hidden')
    def joint(bone):
        return arms.get_bone_location_by_name(bone,u.BoneSpaces.WORLD_SPACE) - lens.get_world_location()
    def palm(side):
        def unit(v):
            return v/v.length()
        wrist = joint('hand_'+side)
        forward = unit(joint('middle_01_'+side)-wrist)
        edge = joint('index_01_'+side)-joint('pinky_01_'+side)
        sign = 1 if side=='r' else -1
        inward = unit(forward.cross(edge))*sign
        return wrist, forward, inward, inward.cross(forward)*sign
    def curls():
        result = []
        for side in ('l','r'):
            _,forward,_,_ = palm(side)
            for finger in ('index','middle','ring','pinky'):
                span = joint(finger+'_03_'+side) - joint(finger+'_01_'+side)
                result.append(round(span.dot(forward),2))
        return result
    def held(side,label,anchor=None):
        anchor = anchor or anchors[side]
        origin = anchor.get_world_location()-lens.get_world_location()
        wrist,forward,inward,across = palm(side)
        point = [round((origin-wrist).dot(axis),2) for axis in (forward,inward,across)]
        initial = (6.5,4.9,2.1) if side=='l' else (8.1,3.3,3.1)
        if anchor==pistol:
            initial = (7.85,2.57,0)
        check(label,anchor.is_visible() and max(abs(x-y) for x,y in zip(point,initial))<.25,point)
    def reader_thumb(label):
        _,forward,_,across = palm('l')
        proximal = joint('thumb_03_l')-joint('thumb_02_l')
        proximal /= proximal.length()
        # SK_OA_StrideHands uses local +X for thumb_03_l. Its terminal bone has no child.
        distal = arms.get_bone_rotation_by_name('thumb_03_l',u.BoneSpaces.WORLD_SPACE).get_forward_vector()
        check(label,distal.dot(forward)>.5 and distal.dot(across)<-.25
              and distal.dot(across)<proximal.dot(across) and distal.dot(proximal)>.45,
              [round(v,3) for v in (proximal.dot(across),distal.dot(across),distal.dot(forward))])
    def sample_gait(label,seconds):
        heights, differences, shoulders, segments = [], [], [], []
        wrist_angles = []
        end = u.GameplayStatics.get_time_seconds(stage.w)+seconds
        while u.GameplayStatics.get_time_seconds(stage.w)<end:
            heights.append(height())
            differences.append(joint('hand_l').z-joint('hand_r').z)
            shoulders.append((joint('upperarm_l').z+joint('upperarm_r').z)*.5)
            segments.append((joint('index_01_r')-joint('index_02_r')).length())
            if label == 'Sprint':
                for side in ('l','r'):
                    wrist,forward,_,_ = palm(side)
                    fore = wrist-joint('lowerarm_'+side)
                    cosine = forward.dot(fore)/fore.length()
                    wrist_angles.append(math.degrees(math.acos(max(-1,min(1,cosine)))))
            yield 0
        extent = lambda items: round(max(items)-min(items),2)
        check(label+' shoulders follow eye and fingers preserve length',
              arms.is_visible() and -27<min(shoulders)<=max(shoulders)<-20 and
              min(segments)>.5 and extent(segments)<.06,
              [round(min(shoulders),2),round(max(shoulders),2),extent(segments)])
        check(label+' arms alternate',min(differences)<0<max(differences),[min(differences),max(differences)])
        if label == 'Sprint':
            check('Both sprint fists follow forearms throughout the stride',
                  max(wrist_angles)<12,round(max(wrist_angles),2))
        return extent(heights),extent(differences)
    check('Lab starts',prop('Initialized') and prop('MotionLab'),[prop('FailureText'),state()])
    check('Isolated pawn',pawn.get_class().get_name()=='BP_3C_Pawn_C',pawn.get_class().get_name())
    check('Default profile',movement.max_walk_speed==420 and abs(lens.field_of_view-95)<.1,state())
    hush = next(part for part in pawn.get_components_by_class(u.StaticMeshComponent)
                if part.static_mesh and part.static_mesh.get_name()=='SM_LabHush'
                and part.get_editor_property('only_owner_see'))
    pistol = hush.get_attach_parent()
    check('HUSH has its own right hand socket',pistol.get_attach_parent()==arms
          and str(pistol.get_attach_socket_name())=='hand_r' and not pistol.is_visible())
    check('Bench and hand share HUSH',any(part.static_mesh==hush.static_mesh
          for part in prop('LabUnlock').get_components_by_class(u.StaticMeshComponent)))
    sound = u.load_asset('/Game/OFFAIR/MotionLab/S_LabHush')
    check('Short HUSH cue loads',sound and abs(sound.duration-.24)<.01)
    # Camera children only. Exercise normal input, never set the director's counters.
    roots = set()
    for part in pawn.get_components_by_class(u.StaticMeshComponent):
        parent=part.get_attach_parent()
        if parent and parent.get_attach_parent()==lens:
            roots.add(parent)
    visible_cells = lambda: [root for root in roots if root.is_visible()]
    check('Two reusable reload props start hidden',len(roots)==2 and not visible_cells())
    anchors = {str(part.get_attach_socket_name())[-1]:part for part in pawn.get_components_by_class(u.SceneComponent)
               if part!=pistol and part.get_attach_parent()==arms and str(part.get_attach_socket_name()) in ('hand_l','hand_r')
               and part.get_relative_transform().scale3d.x>.95}
    check('Start in melee with the physical blade',set(anchors)=={'l','r'} and not anchors['l'].is_visible()
          and anchors['r'].is_visible() and prop('LabDiscReady') and prop('LabTool')==2)
    # The view mesh uses its own horizontal FOV even as the world camera zooms.
    blade = next(part for part in pawn.get_components_by_class(u.StaticMeshComponent)
                 if part.get_attach_parent()==anchors['r'])
    def blade_pose():
        wrist,forward,_,_ = palm('r')
        fore = wrist-joint('lowerarm_r')
        angle = math.degrees(math.acos(max(-1,min(1,forward.dot(fore)/fore.length()))))
        view = pc.get_control_rotation()
        tip = blade.get_world_location()-lens.get_world_location()
        focal = .5/math.tan(math.radians(lens.get_editor_property('first_person_field_of_view'))/2)
        scale = focal/tip.dot(view.get_forward_vector())
        x = .5 + scale*tip.dot(view.get_right_vector())
        y = .5 - scale*tip.dot(view.get_up_vector())*16/9
        return round(angle,2),round(x,3),round(y,3)
    def check_blade_pose(label):
        angle,x,y = blade_pose()
        offset = blade.get_world_location()-anchors['r'].get_world_location()
        view = pc.get_control_rotation()
        depth = offset.dot(view.get_forward_vector())
        lateral = offset.dot(view.get_right_vector())
        # The mesh's +Y side is the sharpened edge. Looking only at the
        # tip would also accept a knife rolled 180 degrees in the hand.
        edge = blade.get_world_rotation().get_right_vector().dot(view.get_forward_vector())
        check(label,anchors['r'].is_visible() and angle<1 and .59<x<.70 and .29<y<.46
              and depth>1 and lateral<-3 and edge>.82,
              [angle,x,y,round(depth,2),round(lateral,2),round(edge,3)])
        return x
    def check_bayonet_fingers(label):
        # Measure the wrap in handle space so it also works when the view turns.
        rotation = blade.get_world_rotation()
        right, normal = rotation.get_right_vector(), rotation.get_up_vector()
        tip = blade.get_world_location()-lens.get_world_location()
        def plane(bone):
            delta = joint(bone+'_r')-tip
            return round(delta.dot(right),2),round(delta.dot(normal),2)
        grip = [(plane(f+'_02'),plane(f+'_03')) for f in ('index','middle','ring','pinky')]
        thumb = plane('thumb_03')
        check(label,all(1.6<mid[0]<2.9 and abs(end[0])<1 and -2.6<end[1]<-1.45
                        for mid,end in grip) and -2<thumb[0]<-.7 and -3.5<thumb[1]<-2.5,[grip,thumb])
    def check_draw(label):
        angle,x,_ = blade_pose()
        view = pc.get_control_rotation()
        guide = joint('hand_l')
        distance = guide.dot(view.get_forward_vector())
        height = guide.dot(view.get_up_vector())
        check(label,angle<1 and x>1.05 and distance>29 and -13<height<-6,
              [angle,x,round(distance,2),round(height,2)])
    yield from shot('entry')
    yield from play_time(.2)
    yield from tap('Tab')
    yield from shot('help')
    yield from play_time(.2)
    yield from tap('Tab')
    yield from wheel_select('wheel-locked',22,-12,2)
    yield from wheel_select('wheel-blade',-22,-12,2)
    yield from wheel_select('wheel-center',0,0,2)
    yield from wheel_select('wheel-seam',0,22,2)
    down('Tab',True)
    try:
        yield from play_time(.34)
        check('Wheel open at death',pc.is_look_input_ignored())
        previous=prop('AttemptId')
        stage.call('RequestRegionDeath',previous)
        yield from play_time(.32)
        check('Held Tab cannot reopen on respawn',not pc.is_look_input_ignored()
              and prop('LabTool')==2 and blade.is_visible() and prop('AttemptId')==previous+1)
    finally:
        down('Tab',False)
    yield from play_time(.2)
    yield from throw_for_fists()
    yield from face(prop('LabDisc'))
    yield from tap('E',0)
    check('Recovery starts blade draw',prop('LabDiscReady') and prop('LabTool')==2)
    previous=prop('AttemptId')
    stage.call('RequestRegionDeath',previous)
    yield from play_time(.55)
    check('Death resets a pending recovery draw',prop('AttemptId')==previous+1 and prop('LabTool')==2
          and blade.is_visible() and not hush.is_visible() and prop('LabDiscReady'),state())
    yield from tap('BackSpace',.35)
    yield from check_flight(anchors['r'])
    yield from throw_for_fists()
    yield from position(255,820)
    down('W',True)
    try:
        yield .36
        walk = yield from sample_gait('Walk',.89)
        check('Walk uses relaxed hands',min(curls())>1,curls())
        yield from action_frame('walk')
    finally:
        down('W',False)
    # Two launches now reach the jump block at X=1497.5. Use the clear strip between lanes.
    yield from position(255,420)
    down('W',True)
    try:
        yield from tap('LeftShift',.46)
        check('Quick Shift tap does not latch sprint',abs(pawn.get_velocity().x-420)<5
              and movement.max_walk_speed==420 and lens.field_of_view<95.2,state())
        down('RightShift',True)
        yield from play_time(.48)
        check('Right Shift held while moving starts sprint',pawn.get_velocity().x>720,state())
        down('LeftShift',True)
        yield from play_time(.08)
        down('RightShift',False)
        yield from play_time(.27)
        check('One Shift still held keeps sprinting',pawn.get_velocity().x>720,state())
        down('LeftShift',False)
        yield from play_time(.57)
        check('Last Shift released restores walk while W stays down',
              abs(pawn.get_velocity().x-420)<5 and movement.max_walk_speed==420
              and prop('LabStance')=='WALK' and abs(lens.field_of_view-95)<.2,state())
        check('Releasing Shift opens both hands',min(curls())>1,curls())
    finally:
        down('LeftShift',False)
        down('RightShift',False)
        down('W',False)
    yield from position(255,420)
    down('LeftShift',True)
    yield from play_time(.15)
    down('W',True)
    try:
        yield from play_time(.52)
        check('Holding Left Shift before moving sprints',pawn.get_velocity().x>720 and 102<lens.field_of_view<104,state())
        check('Both sprint fists closed',max(curls())<-1,curls())
        run = yield from sample_gait('Sprint',.53)
        check('Stronger sprint feedback without aim drift',
              walk[0]*1.7<run[0]<4.8 and walk[1]<run[1] and abs(pc.get_control_rotation().pitch)<.01
              and abs(pc.get_control_rotation().yaw)<.01,[walk,run])
        # Capture the fist near the top of a swing instead of an arbitrary frame below the viewport.
        yield from stage.until(lambda: max(joint('hand_l').z,joint('hand_r').z)>-10.5,2)
        yield from action_frame('sprint')
        yield from tap('C',.12)
        check('Sliding',prop('LabSliding') and pawn.is_crouched,state())
    finally:
        down('LeftShift',False)
        down('W',False)
    yield .8
    check('Slide finishes crouched',prop('LabStance')=='SNEAK' and 93<height()<119,state())
    yield from tap('C',.5)
    check('Stand up',not pawn.is_crouched and height()>148,state())
    yield from tap('BackSpace',.35)
    yield from position(255,820)
    standing_grip = curls()[4:]
    down('LeftShift',True)
    down('W',True)
    try:
        yield from play_time(.61)
        held('r','Right prop follows wrist while running')
        check_blade_pose('Running grip follows forearm and stays right')
        check_bayonet_fingers('Sprinting keeps all five digits around the grip')
        fingers = curls()
        check('Only the free hand forms a sprint fist',prop('LabStance')=='SPRINT' and max(fingers[:4])<-1
              and max(abs(a-b) for a,b in zip(fingers[4:],standing_grip))<.25,fingers)
        yield from action_frame('sprint-equipped')
    finally:
        down('W',False)
        down('LeftShift',False)
    yield from tap('One',.4)
    check('One cannot put away a recovered blade',anchors['r'].is_visible() and prop('LabTool')==2)
    yield from position(755,-820)
    down('W',True)
    yield .62
    down('W',False)
    check('Standing capsule blocked',pawn.get_actor_location().x<963,state())
    yield from tap('C',.4)
    down('LeftShift',True)
    down('W',True)
    try:
        yield from play_time(.17)
        check('Holding Shift stays crouched',250<pawn.get_velocity().x<270 and
              movement.max_walk_speed==420 and prop('LabStance')=='SNEAK',state())
        sneak = yield from sample_gait('Sneak',1.43)
        check('Reduced swing while low',sneak[1]<walk[1] and sneak[0]<walk[0],[sneak,walk])
        yield from action_frame('low-walk')
    finally:
        down('LeftShift',False)
        down('W',False)
    yield .2
    check('Sneak enters low pass',1000<pawn.get_actor_location().x<1550 and height()<121,state())
    yield from shot('sneak')
    yield from tap('C',.32)
    check('Ceiling prevents standing',pawn.is_crouched,state())
    down('W',True)
    yield 1.66
    down('W',False)
    yield .4
    check('Walk through and stand',pawn.get_actor_location().x>1640 and not pawn.is_crouched,state())
    yield from position(905,0)
    check('Vault prompt','Vault' in prop('PromptText'),state())
    yield from tap('SpaceBar',.08)
    yield from tap('BackSpace',.35)
    check('Reset interrupts traversal',not pc.is_move_input_ignored() and not movement.is_falling()
          and pawn.get_actor_location().x<310,state())
    yield from position(905,0)
    yield from tap('SpaceBar',.13)
    check('Vault starts',prop('LabStance')=='VAULT',state())
    vault,climb = sorted(prop('LabObstacles'),key=lambda o:o.get_actor_bounds(True)[1].x)
    hands = ledge_contacts(arms,lens,vault,1)
    check('Vault keeps the blade and both hands off the rail',arms.is_visible() and blade.is_visible()
          and min(p[2] for hand in hands for p in hand)>12,hands)
    yield from action_frame('vault')
    yield from play_time(.19)
    check('Vault carries the blade over the rail without bracing',blade.is_visible() and height()>188,state())
    yield from action_frame('vault-cross')
    yield .78
    check('Vault crosses',pawn.get_actor_location().x>1130 and not pc.is_move_input_ignored(),state())
    yield from position(1415,0)
    check('Climb prompt','Climb' in prop('PromptText'),state())
    # Right palm finishes planting at 27% of the 0.86 s climb. Sample inside the hold.
    yield from tap('SpaceBar',.22)
    check('Climb starts',prop('LabStance')=='CLIMB',state())
    hands = ledge_contacts(arms,lens,climb,1)
    check('Climb braces both hands on the lip',arms.is_visible() and planted(hands),hands)
    yield from action_frame('climb')
    yield 1
    check('Climb lands',pawn.get_actor_location().z>235 and not pc.is_move_input_ignored(),state())
    yield from position(2030,0)
    yield from tap('SpaceBar')
    check('Free jump',movement.is_falling(),state())
    yield .95
    bot = prop('LabDrones')[0]
    original = bot.get_actor_transform()
    yield from position(2065,-820)
    yield from face(bot)
    yield from tap('F')
    check('No standing takedown',not hidden(bot) and not pc.is_move_input_ignored(),state())
    yield from tap('C',.4)
    for direction,x,y in [('front',1790,-820),('side',1930,-680)]:
        yield from position(x,y,63)
        yield from face(bot)
        yield from tap('F')
        check('No '+direction+' takedown',not hidden(bot) and not pc.is_move_input_ignored()
              and 'behind' in prop('PromptText'),state())
    yield from position(2065,-820,63)
    bot.set_actor_rotation(u.Rotator(yaw=180),False)
    yield from face(bot)
    yield from tap('F')
    check('Back follows drone rotation',not hidden(bot) and 'behind' in prop('PromptText'),state())
    bot.set_actor_transform(original,False,True)
    yield from face(bot)
    check('Rear interaction available','[F]' in prop('PromptText'),state())
    yield from tap('F',.24)
    check('Takedown reaches before disabling',prop('LabStance')=='TAKEDOWN' and not hidden(bot)
          and pc.is_move_input_ignored() and pc.is_look_input_ignored() and joint('hand_l').z>-10,state())
    yield from action_frame('takedown')
    yield from play_time(.09)
    check('Drone responds to contact',not hidden(bot) and bot.get_actor_location().z<110,state())
    yield from action_frame('takedown-contact')
    yield from tap('BackSpace',.45)
    check('Interrupted takedown restores drone and input',not hidden(bot) and not pc.is_move_input_ignored()
          and not pc.is_look_input_ignored() and abs(bot.get_actor_location().z-124)<.1
          and abs(bot.get_actor_rotation().pitch)<.1,state())
    yield from position(2065,-820)
    yield from tap('C',.35)
    yield from face(bot)
    yield from tap('F',.3)
    check('Takedown active before death',prop('LabStance')=='TAKEDOWN',state())
    attempt = prop('AttemptId')
    stage.call('RequestRegionDeath',attempt)
    yield from play_time(.95)
    check('Death cancels pending contact and releases input',not hidden(bot)
          and prop('AttemptId')==attempt+1 and not pc.is_move_input_ignored() and not pc.is_look_input_ignored()
          and abs(bot.get_actor_location().z-124)<.1 and not pawn.is_crouched,state())
    yield from position(2065,-820)
    yield from tap('C',.35)
    yield from face(bot)
    yield from tap('F')
    yield from tap('F')
    yield .55
    check('Rear takedown finishes once',hidden(bot) and not pc.is_move_input_ignored()
          and not pc.is_look_input_ignored() and prop('LabStance')=='SNEAK',state())
    yield from tap('C',.4)
    yield from position(2070,0)
    receiver = prop('LabReceiver')
    camera = prop('TutorialCamera')
    target = prop('TutorialCameraTarget')
    yield from face(target)
    yield from tap('E')
    check('Camera requires key',not prop('RemoteActive') and not anchors['l'].is_visible())
    yield from face(receiver)
    yield from shot('kit')
    yield from tap('E')
    check('Pair picked up together',prop('LabLinked') and hidden(receiver),state())
    held('l','Reader follows the left hand on pickup')
    reader_thumb('Left thumb pad turns in towards reader on pickup')
    yield from face(target)
    held('l','Reader stays on left palm after looking up')
    reader_thumb('Looking up keeps left thumb curved down the panel')
    yield from play_time(1.5)
    check('Sight automatically raises signal key',anchors['l'].is_visible()
          and '[E]  Hack camera' in prop('PromptText') and not prop('RemoteActive'),state())
    yield from shot('camera')
    yield from play_time(.2)
    pc.set_control_rotation(u.Rotator())
    yield from play_time(.45)
    check('Look away lowers reader',not anchors['l'].is_visible() and 'Hack camera' not in prop('PromptText'),state())
    def raise_reader_with(name,mesh,anchor):
        # Measure the wrist in camera space so looking up is not mistaken for a dip.
        def wrist_height():
            return joint('hand_r').dot(lens.get_world_rotation().get_up_vector())
        start = wrist_height()
        stage.look(target)
        drops = []
        end = u.GameplayStatics.get_time_seconds(stage.w)+.5
        while u.GameplayStatics.get_time_seconds(stage.w)<end:
            yield 0
            drops.append(start-wrist_height())
            if not mesh.is_visible() or not anchor.is_visible():
                break
        check(name+' stays up throughout reader lift',anchors['l'].is_visible()
              and mesh.is_visible() and anchor.is_visible() and max(drops)<1.5,round(max(drops),3))
        held('r',name+' stays seated in right palm beside reader',anchor)
        yield from shot('reader-'+name.lower())
        yield from play_time(.2)

    yield from tap('Two',.34)
    yield from raise_reader_with('Blade',blade,anchors['r'])
    check_blade_pose('Reader leaves blade at low ready')
    yield from tap('LeftMouseButton')
    check('Left click slashes beside the reader without linking or throwing',not prop('RemoteActive')
          and not prop('CameraLearned') and prop('LabStance').endswith('CUT')
          and prop('LabDiscReady') and anchors['l'].is_visible(),state())
    # Move only the PIE copy of the gate, then restore the exact transform.
    shutter=prop('TutorialGate')
    saved=shutter.get_actor_transform()
    try:
        shutter.set_actor_location((lens.get_world_location()+target.get_actor_location())*.5,False,True)
        yield from play_time(.35)
        check('Occluder clears signal lock','Hack camera' not in prop('PromptText'),state())
        yield from tap('E')
        check('E cannot link through shutter',not prop('RemoteActive'),state())
    finally:
        shutter.set_actor_transform(saved,False,True)
    yield from play_time(.46)
    check('Clear sight restores lock','Hack camera' in prop('PromptText'),state())
    pc.set_control_rotation(u.Rotator())
    yield from play_time(.55)
    check('Looking away lowers only the reader',not anchors['l'].is_visible()
          and blade.is_visible() and prop('LabDiscReady'),state())
    yield from position(220,0)
    yield from face(target)
    yield from play_time(.35)
    check('Beyond 29 m reader and blade stay up without a link',anchors['l'].is_visible() and blade.is_visible()
          and 'Out of range' in prop('PromptText'),state())
    yield from shot('camera-far')
    yield from play_time(.2)
    down('E',True)
    try:
        yield from play_time(.27)
        check('Far E cannot link',not prop('RemoteActive') and anchors['l'].is_visible())
        stage.pos(350,0)
        yield from face(target)
        check('Crossing into range does not consume a held E',not prop('RemoteActive')
              and '[E]  Hack camera' in prop('PromptText') and anchors['l'].is_visible(),state())
        yield from shot('camera-near')
        yield from play_time(.15)
    finally:
        down('E',False)
    stage.pos(220,0)
    yield from face(target)
    check('Leaving range breaks the line but retains both props',anchors['l'].is_visible() and blade.is_visible()
          and 'Out of range' in prop('PromptText') and not prop('RemoteActive'),state())
    yield from position(2070,0)
    yield from tap('C',.4)
    yield from face(target)
    yield from play_time(.32)
    check('Crouched reader view',pawn.is_crouched and prop('LabStance')=='SNEAK'
          and 'Hack camera' in prop('PromptText'),state())
    reader_thumb('Crouching keeps left thumb curved down the panel')
    check_blade_pose('Crouched scan keeps the blade in position')
    yield from shot('camera-low')
    yield from play_time(.22)
    yield from link_camera()
    check('One E connects while crouched',pc.get_view_target()==camera
          and pc.is_move_input_ignored() and prop('CameraLearned'),state())
    check('No handheld props in camera',not any(a.is_visible() for a in anchors.values()))
    yield from shot('feed')
    down('Tab',True)
    yield from play_time(.34)
    down('Tab',False)
    yield from play_time(.15)
    check('Wheel does not take over remote view',prop('RemoteActive') and pc.get_view_target()==camera)
    yield from tap('E')
    check('Off-axis relay does not open gate',not prop('SecurityDisabled'),state())
    yield from mouse_aim(camera,prop('LabRelay').get_actor_location())
    check('Mouse acquires relay','Lift gate' in prop('PromptText'),state())
    yield from shot('relay')
    yield from tap('E')
    check('Relay toggled',prop('SecurityDisabled'),state())
    yield from tap('Q')
    yield .94
    check('Q returns and gate clears',pc.get_view_target()==pawn and not pc.is_move_input_ignored()
          and prop('TutorialGate').get_actor_location().z>580,state())
    check('Leaving camera returns to sneak',pawn.is_crouched and prop('LabStance')=='SNEAK',state())
    check('Q restores both props on return',anchors['l'].is_visible() and blade.is_visible(),state())
    yield from shot('camera-return-low')
    yield from tap('C',.4)
    check('Stand after camera',not pawn.is_crouched,state())
    yield from position(2690,820)
    yield from tap('Two')
    yield .28
    held('r','Training prop follows right palm')
    idle_x = check_blade_pose('Low ready keeps a neutral wrist')
    check_bayonet_fingers('Low ready seats the thumb and four fingers')
    yield from shot('blade')
    yield from play_time(.1)
    down('RightMouseButton',True)
    try:
        samples = []
        end = u.GameplayStatics.get_time_seconds(stage.w)+.35
        while u.GameplayStatics.get_time_seconds(stage.w)<end:
            samples.append(blade_pose())
            yield 0
        held('r','Right grip stays aligned during focus')
        check_draw('Draw pulls right hand offscreen and extends the left')
        check('Zoom eases outward without sweeping across the reticle',
              abs(lens.field_of_view-82)<.2
              and min(x for _,x,_ in samples)>idle_x-.01 and max(a for a,_,_ in samples)<1,samples)
        yield from action_frame('blade-focus')
        for pitch in (-55,55):
            pc.set_control_rotation(u.Rotator(pitch=pitch))
            yield from play_time(.24)
            check_draw(f'Prepared pose follows camera pitch {pitch}')
        pc.set_control_rotation(u.Rotator())
        yield from play_time(.24)
    finally:
        down('RightMouseButton',False)
    yield from play_time(.35)
    released_x = check_blade_pose('Released grip returns to low ready')
    check('Release restores blade framing and world FOV',
          abs(released_x-idle_x)<.01 and abs(lens.field_of_view-95)<.2,state())
    yield from tap('C',.32)
    held('r','Right grip stays aligned while crouching')
    check_blade_pose('Crouched grip remains low and right')
    yield from tap('C',.32)
    bot = prop('LabDrones')[1]
    yield from face(bot)
    disc = prop('LabDisc')
    down('RightMouseButton',True)
    try:
        yield from play_time(.35)
        check_draw('Prepared to throw')
        u.GameplayStatics.set_global_time_dilation(stage.w,.1)
        yield from play_time(.015)
        down('LeftMouseButton',True)
        yield from play_time(.068)
        down('LeftMouseButton',False)
        check('Drawn right hand sweeps into view before release',prop('LabDiscReady')
              and anchors['r'].is_visible() and 17<joint('hand_r').y<36
              and joint('hand_l').z<-15 and disc.get_editor_property('hidden'))
        yield from shot('blade-windup')
        yield from stage.until(lambda: not prop('LabDiscReady'),3)
        check('Release swaps hand prop for one world prop',not anchors['r'].is_visible()
              and not disc.get_editor_property('hidden') and not disc.get_attach_parent_actor())
        yield from play_time(.036)
        check('Open right hand follows through after release',
              joint('hand_r').y<13 and min(curls()[4:])>1,curls()[4:])
        yield from shot('blade-arc')
    finally:
        down('LeftMouseButton',False)
        down('RightMouseButton',False)
        u.GameplayStatics.set_global_time_dilation(stage.w,1)
    yield from play_time(.52)
    check('Throw hand settles and zoom clears',joint('hand_r').y>20 and joint('hand_r').z<-20
          and abs(lens.field_of_view-95)<.2,state())
    check('Single recoverable item',hidden(bot) and not prop('LabDiscReady') and not hidden(disc),
          [state(),str(disc.get_actor_location())])
    check('Released prop clears hand',not anchors['r'].is_visible())
    distance = (disc.get_actor_location()-bot.get_actor_location()).length()
    check('Blade remains on drone surface',disc.get_attach_parent_actor()==bot and 41<distance<45,distance)
    yield from shot('blade-drone')
    initial = disc.get_actor_location()
    yield from tap('LeftMouseButton',.38)
    check('No duplicate',not prop('LabDiscReady') and (disc.get_actor_location()-initial).length()<1)
    yield from tap('One')
    yield from wheel_select('wheel-recover',-22,-12,2)
    yield from tap('Two')
    check('Cannot equip absent blade',prop('LabTool')==2 and not prop('LabDiscReady') and not blade.is_visible())
    yield from position(2880,820)
    yield from face(disc)
    yield from tap('E',.4)
    check('Physical recovery',prop('LabDiscReady') and prop('LabTool')==2 and hidden(disc),state())
    held('r','Recovered prop returns to right grip')
    yield from position(3380,0)
    down('W',True)
    yield 1.19
    down('W',False)
    yield .3
    check('Walk through raised gate',pawn.get_actor_location().x>3700,state())
    yield from position(3915,0)
    yield from face(prop('LabUnlock'))
    yield from shot('pistol-case')
    yield from play_time(.15)
    yield from tap('E',.4)
    check('Late range starts empty',prop('HasGun') and prop('Ammo')==0 and prop('LabTool')==3,state())
    held('r','HUSH aligned to palm',pistol)
    yield from tap('LeftMouseButton')
    check('HUSH starts empty and replaces blade',hidden(prop('LabUnlock')) and not anchors['r'].is_visible()
          and prop('Ammo')==0 and min(curls()[:4])>1,curls())
    yield from position(4010,-332)
    cell=prop('LabCells')[0]
    yield from face(cell)
    yield from tap('E')
    yield from tap('E')
    yield from stage.until(lambda:prop('Ammo')==3,2)
    check('Floor pickup once',prop('Ammo')==3 and hidden(cell),state())
    # Switch out during a windup, then try both directions with the real blade on the floor.
    yield from position(255,820)
    yield from tap('One',.5)
    yield from quick_throw()
    yield from tap('Three',.54)
    check('HUSH cancels windup without a world blade',prop('LabTool')==3 and prop('LabDiscReady')
          and hidden(disc) and not blade.is_visible() and pistol.is_visible())
    yield from tap('Two',.5)
    yield from throw_for_fists()
    yield from tap('Three',.52)
    yield from wheel_select('wheel-fists',-28,0,2)
    check('Melee from HUSH with blade away selects fists',not prop('LabDiscReady')
          and not blade.is_visible() and not pistol.is_visible())
    yield from tap('LeftMouseButton',0)
    check('Melee slot jabs after switching back',prop('LabStance').endswith('JAB'),state())
    yield from tap('Three',.48)
    yield from face(disc)
    yield from tap('E',.45)
    check('Retrieving blade leaves HUSH equipped',prop('LabTool')==3 and prop('LabDiscReady')
          and hidden(disc) and not blade.is_visible() and pistol.is_visible())
    # Compare a complete cycle per loadout. Extremes avoid synchronising the stride clock.
    def sample_left(slot,stance):
        sprint = stance=='SPRINT'
        yield from position(255,820)
        yield from tap(slot,.35)
        if not sprint:
            yield from tap('C',.4)
        down('LeftShift',sprint)
        down('W',True)
        try:
            yield from play_time(.55)
            check(stance+' loadout '+slot,prop('LabStance')==stance and
                  pistol.is_visible()==(slot=='Three') and anchors['r'].is_visible()==(slot=='One'),state())
            samples,angles = [],[]
            end = u.GameplayStatics.get_time_seconds(stage.w)+(.67 if sprint else 1.55)
            while u.GameplayStatics.get_time_seconds(stage.w)<end:
                left = joint('hand_l')
                samples.append([left.x,left.y,left.z]+curls()[:4])
                if slot=='Three':
                    wrist,forward,_,_ = palm('r')
                    fore = wrist-joint('lowerarm_r')
                    angles.append(math.degrees(math.acos(max(-1,min(1,forward.dot(fore)/fore.length())))))
                yield 0
            if angles:
                held('r',stance+' HUSH stays in hand',pistol)
                check(stance+' HUSH wrist follows forearm',max(angles)<14,round(max(angles),2))
                yield from stage.until(lambda: joint('hand_l').x>30.5,2)
                yield from action_frame('pistol-'+stance.lower())
        finally:
            down('LeftShift',False)
            down('W',False)
        if not sprint:
            yield from tap('C',.4)
        return [round(f(column),2) for column in zip(*samples) for f in (min,max)]

    for stance in ('SNEAK','SPRINT'):
        free = yield from sample_left('One',stance)
        equipped = yield from sample_left('Three',stance)
        diff = [abs(a-b) for a,b in zip(free,equipped)]
        check(stance+' HUSH preserves left wrist excursion',equipped[1]-equipped[0]>3
              and max(diff[:6])<1,[free[:6],equipped[:6]])
        check(stance+' HUSH preserves left fingers',max(diff[6:])<.25 and
              (max(equipped[6:])<-1 if stance=='SPRINT' else min(equipped[6:])>1),
              [free[6:],equipped[6:]])
    yield from position(4430,-705)
    yield from shot('pistol')
    yield from play_time(.15)
    local_tip = hush_front(hush)-lens.get_world_location()
    focal = .5/math.tan(math.radians(lens.get_editor_property('first_person_field_of_view')*.5))
    x = .5+focal*local_tip.y/local_tip.x
    y = .5-focal*local_tip.z/local_tip.x*16/9
    check('HUSH keeps a raised lower-right silhouette',.58<x<.65 and .53<y<.62
          and hush.get_world_rotation().pitch>0,[round(x,3),round(y,3)])
    bot = prop('LabDrones')[2]
    yield from face(bot)
    down('RightMouseButton',True)
    yield .4
    check('HUSH aim zoom',abs(lens.field_of_view-67)<.15,state())
    yield from shot('range')
    yield from play_time(.15)
    held('r','HUSH stays attached in focus',pistol)
    axis = pc.get_control_rotation().get_right_vector()
    lateral = [(p-lens.get_world_location()).dot(axis) for p in (hush.get_world_location(),hush_front(hush))]
    wrist = joint('hand_r')
    check('HUSH centers hand and prop in aim',max(map(abs,lateral))<.2 and abs(wrist.dot(axis))<2,
          [*lateral,wrist.dot(axis)])
    check('HUSH thumb and index have separate poses',
          (joint('thumb_03_r')-joint('index_02_r')).length()>3.5)
    left,right = joint('hand_l'),joint('hand_r')
    try:
        centered = yield from hush_sample(hush)
        check('HUSH aim centers the effect',math.hypot(*centered)<.001,centered)
        yield from play_time(.018)
        changes = [(joint('hand_'+side)-start).length() for side,start in zip('lr',(left,right))]
        check('HUSH pulse moves right hand only',changes[0]<.35 and changes[1]>.4,changes)
        yield from play_time(.36)
        check('One HUSH pulse per press',prop('Ammo')==2 and hidden(bot),[prop('Ammo'),hidden(bot)])
    finally:
        down('LeftMouseButton',False)
        down('RightMouseButton',False)
    yield from play_time(.38)
    check('Release aim restores view',abs(lens.field_of_view-95)<.15,state())
    offsets = []
    for _ in range(2):
        try:
            offsets.append((yield from hush_sample(hush, capture=not offsets)))
        finally:
            down('LeftMouseButton',False)
        yield from play_time(.4)
    check('Unfocused effects vary inside the reticle',math.dist(*offsets)>.00001
          and max(math.hypot(*p) for p in offsets)<.034,offsets)
    yield from tap('LeftMouseButton',.3)
    yield 1.3
    check('No refill',prop('Ammo')==0 and hidden(bot),state())
    other = prop('LabCells')[1]
    yield from position(4010,332)
    yield from face(other)
    yield from tap('E')
    yield from stage.until(lambda:prop('Ammo')==3,2)
    check('Second pickup once',prop('Ammo')==3 and hidden(other),state())
    yield from position(4430,-705)

    def watch_change(label,old,new):
        # Dilation resolves the hidden handoff even with a modest editor frame rate.
        clock = lambda: u.GameplayStatics.get_time_seconds(stage.w)
        u.GameplayStatics.set_global_time_dilation(stage.w,.3)
        samples = []
        try:
            start = clock()
            while clock()-start < .52:
                yield 0
                samples.append((old.is_visible(),new.is_visible(),joint('hand_r').z,joint('hand_l').z))
        finally:
            u.GameplayStatics.set_global_time_dilation(stage.w,1)
        order = [int(a)+2*int(b) for a,b,_,_ in samples]
        changes = [value for i,value in enumerate(order) if i==0 or order[i-1]!=value]
        check(label+' stows before drawing',changes==[1,0,2],changes)
        height = [z for _,_,z,_ in samples]
        edges = [height[order.index(0)-1],height[order.index(2)]]
        check(label+' changes grip below frame',max(edges)<-26 and min(height)<-35,edges)
        check(label+' settles without moving the other hand',height[0]>-17 and height[-1]>-17
              and max(p[3] for p in samples)-min(p[3] for p in samples)<1)
        check(label+' preserves supply and controls',prop('Ammo')==3 and prop('LabDiscReady')
              and not pc.is_move_input_ignored() and not pc.is_look_input_ignored())

    down('Two',True)
    down('LeftMouseButton',True)
    try:
        yield from watch_change('Hotkey',hush,blade)
    finally:
        down('Two',False)
        down('LeftMouseButton',False)
    check('Blade replaces HUSH',not pistol.is_visible() and anchors['r'].is_visible())
    held('r','Blade returns seated after switch')
    yield from wheel_select('wheel-hush',22,-12,3,after_release=lambda:watch_change('Wheel',blade,hush))
    held('r','HUSH returns seated after switch',pistol)
    yield from tap('Two',0)
    yield from tap('Three',.45)
    check('Rapid reversal keeps latest slot',prop('LabTool')==3 and hush.is_visible()
          and not blade.is_visible() and prop('Ammo')==3)
    yield from tap('Three',0)
    check('Same slot does not restart draw',hush.is_visible() and joint('hand_r').z>-17)
    yield from wheel_select('wheel-equipped',22,-12,3,click=True)
    check('HUSH returns with remaining count',pistol.is_visible() and not anchors['r'].is_visible()
          and prop('Ammo')==3,state())
    # Capture the outgoing and incoming cells and check motion in game time.
    yield from position(4430,-705)
    yield from tap('LeftMouseButton',.3)
    check('Finite balance before test mode',prop('Ammo')==2)
    rest = joint('hand_l')
    swap_clock = lambda: u.GameplayStatics.get_time_seconds(stage.w)
    down('I',True)
    try:
        yield from stage.until(lambda:prop('Ammo')==0,.35)
        start=swap_clock()
        def at(seconds):
            yield from play_time(max(0,start+seconds-swap_clock()))
        yield from at(.375)
        check('Old cell visible',len(visible_cells())==1)
        outgoing=visible_cells()[0]
        origin=outgoing.get_world_location()
        facing=outgoing.get_world_rotation()
        yield from at(.445)
        travel=outgoing.get_world_location()-origin
        check('Old cell tumbles down at view scale',travel.z < -1 and
              abs(outgoing.get_world_rotation().roll-facing.roll)>3 and
              abs(outgoing.get_world_scale().x-1)<.001,[travel.z,outgoing.get_world_scale().x])
        yield from action_frame('reload-drop')
        yield from at(.79)
        check('New cell follows left hand',len(visible_cells())==1 and not outgoing.is_visible() and
              (joint('hand_l')-rest).length()>10 and prop('Ammo')==0)
        yield from action_frame('reload-in')
        yield from stage.until(lambda:prop('Ammo')==3,1)
        yield from play_time(.25)
        check('Held I completes once and hides both cells',prop('Ammo')==3 and not visible_cells()
              and (joint('hand_l')-rest).length()<2)
    finally:
        down('I',False)
    yield from play_time(.1)
    yield from tap('LeftMouseButton',.27)
    down('R',True)
    try:
        yield from play_time(.4)
        check('Manual reload waits for completion',prop('Ammo')==2 and len(visible_cells())==1)
        down('LeftMouseButton',True)
        down('RightMouseButton',True)
        yield from play_time(.38)
        check('No use or focus during reload',prop('Ammo')==2 and abs(lens.field_of_view-95)<.2)
        yield from play_time(.9)
        check('Manual refill commits once despite held input',prop('Ammo')==3 and not visible_cells())
    finally:
        for key in ('R','LeftMouseButton','RightMouseButton'):
            down(key,False)
    yield from play_time(.35)
    for remaining in [2,1,0]:
        yield from tap('LeftMouseButton',.27)
        check('Infinite reserve still spends from cell',prop('Ammo')==remaining,prop('Ammo'))
    yield from stage.until(lambda:prop('Ammo')==3,2)
    check('Automatic refill with no floor pickups left',all(hidden(x) for x in prop('LabCells')))
    yield from tap('LeftMouseButton',.25)
    yield from tap('LeftMouseButton',.25)
    yield from tap('R',.38)
    yield from tap('Two',1.32)
    check('Tool switch cancels refill',prop('Ammo')==1 and not visible_cells() and prop('LabTool')==2)
    yield from tap('Three',.31)
    yield from tap('I',.28)
    check('Test supply restores original finite balance',prop('Ammo')==2)
    yield from tap('R',1.42)
    check('No finite refill without supply',prop('Ammo')==2 and not visible_cells())
    yield from position(2560,0)
    before_link=prop('Ammo')
    yield from raise_reader_with('HUSH',hush,pistol)
    yield from tap('LeftMouseButton')
    check('Left click during scan fires HUSH with the reader up',hush.is_visible() and anchors['l'].is_visible()
          and not prop('RemoteActive') and prop('Ammo')==before_link-1,state())
    yield from link_camera()
    check('Reconnect consumes no additional round',prop('RemoteActive') and not pistol.is_visible()
          and prop('Ammo')==before_link-1,state())
    previous=prop('AttemptId')
    stage.call('RequestRegionDeath',previous)
    yield .45
    check('Camera death restores control',not prop('RemoteActive') and not pc.is_move_input_ignored()
          and pc.get_view_target()==pawn and prop('AttemptId')==previous+1,state())
    down('W',True)
    try:
        yield from play_time(.5)
        check('Walk after respawn without Shift',abs(pawn.get_velocity().x-420)<5 and
              movement.max_walk_speed==420 and abs(lens.field_of_view-95)<.2,state())
    finally:
        down('W',False)
    stage.call('RequestRegionDeath',previous)
    yield .15
    check('Old attempt ignored',prop('AttemptId')==previous+1,state())
    check('Death clears HUSH',not pistol.is_visible() and not hidden(prop('LabUnlock'))
          and prop('Ammo')==0 and not hidden(other) and prop('LabTool')==2 and blade.is_visible(),state())
    check('Death keeps receiver only',prop('LabLinked') and not prop('HasGun') and not hidden(cell)
          and not hidden(bot) and not prop('SecurityDisabled') and prop('LabDiscReady'),state())
    yield from tap('BackSpace',.5)
    check('Full restart',not prop('LabLinked') and not hidden(receiver) and pawn.get_actor_location().x<310,state())
    # Repeat with both finite supplies. I/R cannot pass through the remote view.
    yield from position(2070,0)
    yield from face(receiver)
    yield from tap('E')
    yield from face(target)
    yield from link_camera()
    yield from tap('I')
    yield from tap('R')
    yield from mouse_aim(camera,prop('LabRelay').get_actor_location())
    yield from tap('E')
    yield from tap('Q',1)
    yield from position(3915,0)
    yield from face(prop('LabUnlock'))
    yield from tap('E',1.9)
    check('Finite mode after reset and remote keys',prop('HasGun') and prop('Ammo')==0)
    for spot,item in [(-332,cell),(332,other)]:
        yield from position(4010,spot)
        yield from face(item)
        yield from tap('E')
        yield from stage.until(lambda:prop('Ammo')==3,2)
        check('Finite cell capacity',hidden(item) and prop('Ammo')==3)
    yield from position(4430,-705)
    yield from tap('LeftMouseButton',.29)
    yield from tap('R',1.46)
    check('Manual finite top-up',prop('Ammo')==3)
    for _ in range(3):
        yield from tap('LeftMouseButton',.29)
    yield from play_time(1.55)
    check('Last finite reload uses only remaining reserve',prop('Ammo')==2)
    yield from tap('I',.38)
    check('Reload before death',len(visible_cells())==1 and prop('Ammo')==0)
    stage.call('RequestRegionDeath',prop('AttemptId'))
    yield from play_time(1.5)
    check('Death cancels swap and resets supply',not visible_cells() and not prop('HasGun')
          and prop('Ammo')==0 and not hidden(cell) and not hidden(other))
    yield from tap('BackSpace',.5)
    yield from position(2100,0)
    yield from face(receiver)
    yield from tap('E')
    yield from face(target)
    yield from link_camera()
    check('Linked before invalidation',prop('RemoteActive'))
    camera.destroy_actor()
    yield .3
    check('Missing camera restores control',not prop('RemoteActive') and pc.get_view_target()==pawn
          and not pc.is_move_input_ignored(),state())
    yield from position(2065,-820)
    yield from tap('C',.35)
    bot = prop('LabDrones')[0]
    yield from face(bot)
    yield from tap('F',.12)
    check('Takedown active before target loss',prop('LabStance')=='TAKEDOWN',state())
    bot.destroy_actor()
    yield from play_time(.22)
    check('Missing drone releases both inputs',not pc.is_move_input_ignored()
          and not pc.is_look_input_ignored() and prop('LabStance')=='SNEAK',state())


if __name__=='__main__':
    stage.run=run
    stage.start()
