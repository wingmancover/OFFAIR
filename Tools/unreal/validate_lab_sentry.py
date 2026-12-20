"""Motion Lab sentry. Engine inputs with controlled start points in the isolated test map."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import (first_person_arms,stage, check, prop, down, play_time, tap, position, face,
                                 shot, action_frame, link_camera, mouse_aim, delta, quick_throw)

stage.OUT = Path(__file__).resolve().parents[2]/'Saved/LabSentryPIE'


def sentry():
    guard, = [a for a in u.GameplayStatics.get_all_actors_of_class(stage.w,u.SkeletalMeshActor)
              if a.get_owner()==stage.d]
    return guard


def behind_patrol(post):
    # Approach the actual back of the patrolling target during its end pause.
    # Wait back at spawn beyond visual range, including with the relay gate open.
    stage.pos(218,0)
    yield from stage.until(lambda:prop('LabAlert')=='Patrol' and sentry().get_actor_location().x>post.x+617,42)
    target=sentry().get_actor_location()-sentry().get_actor_right_vector()*270
    stage.pos(target.x,target.y)
    yield from play_time(.08)


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    # Sample the post before the first patrol leg, independent of PIE startup time.
    yield from tap('BackSpace',.18)
    pawn,pc = stage.p,stage.pc
    lens = pawn.get_component_by_class(u.CameraComponent)
    mesh = lambda: sentry().skeletal_mesh_component
    falling = lambda: mesh().is_simulating_physics('pelvis')
    boxes = lambda: sentry().get_components_by_class(u.BoxComponent)
    core = lambda: next(b for b in boxes() if b.get_unscaled_box_extent().z==12)
    sensor = lambda: next(b for b in boxes() if b.get_unscaled_box_extent().z==6)
    post = sentry().get_actor_location()
    center = post+u.Vector(0,0,120)

    def lights():
        panel=core().get_attach_parent()
        return sum(c.is_visible() for c in sentry().get_components_by_class(u.StaticMeshComponent)
                   if c.get_attach_parent()==panel and abs(c.get_relative_transform().scale3d.x-.07)<.001)

    def free():
        return pc.get_view_target()==pawn and not pc.is_look_input_ignored() and not pc.is_move_input_ignored()

    arms=first_person_arms(pawn)
    def shoe_length():
        ankle=arms.get_bone_location_by_name('foot_r',u.BoneSpaces.WORLD_SPACE)
        return (arms.get_bone_location_by_name('ball_r',u.BoneSpaces.WORLD_SPACE)-ankle).length()
    normal_boot=shoe_length()

    def brace(label):
        # Undo the owner mesh's separate FOV and depth scaling. Compare heel and
        # forefoot with new collision samples at the rendered bone positions.
        eye=lens.get_world_location()
        view=pc.get_control_rotation().get_forward_vector()
        scale=lens.get_editor_property('first_person_scale') if lens.get_editor_property('enable_first_person_scale') else 1
        ratio=math.tan(math.radians(lens.field_of_view/2))/math.tan(math.radians(lens.get_editor_property('first_person_field_of_view')/2))
        axis=sentry().get_actor_right_vector()
        forward=u.Vector(axis.x,axis.y,0)
        gaps=[]
        for bone,sole in [('foot_r',6.8),('ball_r',3.2)]:
            ray=arms.get_bone_location_by_name(bone,u.BoneSpaces.WORLD_SPACE)-eye
            world=eye+(ray*ratio+view*(ray.dot(view)*(1-ratio)))*scale
            hit=u.SystemLibrary.line_trace_single(stage.w,world-forward*20,world+forward*22,
                u.TraceTypeQuery.ECC_VISIBILITY,False,[pawn],u.DrawDebugTrace.NONE,True)
            assert hit and hit.to_tuple()[9]==sentry(),(label,bone,world)
            gaps.append(round((hit.to_tuple()[5]-world).dot(forward)-sole,2))
        check(label+' sole on shell',max(map(abs,gaps))<2,gaps)

    def behind():
        stage.pos(post.x-120,post.y)
        pc.set_control_rotation(u.Rotator())
        yield from play_time(.12)
        if not pawn.is_crouched:
            yield from tap('LeftControl',.35)
        stage.look(center)
        yield from play_time(.12)
        check('Rear prompt','Execute sentry' in prop('PromptText'),
              [prop('PromptText'),prop('LabAlert'),str(sentry().get_actor_location()),str(pawn.get_actor_location())])

    def reset():
        yield from tap('BackSpace',.42)
        check('One fresh guard and free input',free() and not falling() and
              (sentry().get_actor_location()-post).length()<1 and mesh().get_socket_location('head').z>145)

    check('Manny is solid',mesh().skeletal_mesh_asset.get_name()=='SKM_Manny_Simple'
          and sentry().get_actor_bounds(True)[1].z>80)
    yield from position(post.x-120,post.y)
    yield from face(center)
    yield from tap('F')
    check('Standing cannot execute',free() and 'Sneak' in prop('PromptText'))
    for name,x,y in [('Distant',-185,0),('Side',0,112),('Front',140,0)]:
        yield from reset()
        stage.pos(post.x+x,post.y+y)
        yield from tap('LeftControl',.35)
        stage.look(center)
        yield from play_time(.1)
        yield from tap('F')
        check(name+' cannot execute',pawn.is_crouched and free() and not falling() and 'Execute' not in prop('PromptText'))
    yield from reset()
    yield from position(post.x+111,post.y)
    yield from stage.until(lambda:prop('LabAlert')=='Chase',.65)
    yield from play_time(.78)
    check('Front counter pushes player away',pawn.get_actor_location().x>post.x+123,pawn.get_actor_location().x)
    yield from reset()
    yield from behind()
    shutter=prop('TutorialGate')
    saved=shutter.get_actor_transform()
    try:
        shutter.set_actor_location(post+u.Vector(-60,0,195),False,True)
        yield from tap('F')
        check('Shutter blocks execution',free() and 'Execute' not in prop('PromptText'))
    finally:
        shutter.set_actor_transform(saved,False,True)
    yield from play_time(.1)
    yield from tap('F',1.02)
    brace('Before reset')
    check('Execution starts before reset',not free() and not falling())
    yield from reset()
    check('Reset clears right leg scale',abs(shoe_length()-normal_boot)<.2)
    yield from behind()
    original_core=core()
    socket=original_core.get_attach_parent().get_attach_parent()
    yield from tap('F',1.47)
    attempt=prop('AttemptId')
    check('Extraction before death',not free() and not falling() and
          (original_core.get_world_location()-socket.get_world_location()).length()>4)
    stage.call('RequestRegionDeath',attempt)
    yield from play_time(1.74)
    check('Death cancels pending fall',free() and not falling() and prop('AttemptId')==attempt+1)
    check('Death replaces detached core',core()!=original_core and core().get_attach_parent().is_visible() and
          (core().get_world_location()-sentry().get_actor_location()-u.Vector(-15,0,134)).length()<4)
    yield from reset()
    yield from behind()
    yield from tap('F',.24)
    sentry().destroy_actor()
    yield from play_time(.25)
    check('Target loss releases input',free() and abs(lens.field_of_view-95)<.5)
    yield from reset()

    # Rear direction follows the live actor. Only this PIE copy is rotated.
    sentry().set_actor_rotation(u.Rotator(yaw=0),False)
    stage.pos(post.x,post.y-122)
    yield from play_time(.1)
    yield from tap('LeftControl',.36)
    stage.look(center)
    yield from play_time(.1)
    check('Rotated rear accepted','Execute sentry' in prop('PromptText'))
    yield from tap('F',1.1)
    brace('Rotated')
    yield from play_time(.50)
    check('Rotated kick follows sentry facing',not free() and
          mesh().get_socket_location('pelvis').y>post.y+15 and
          core().get_world_location().y<post.y-25)
    yield from reset()
    yield from behind()
    view=pc.get_control_rotation()
    yield from shot('before')
    yield from play_time(.12)
    start=u.GameplayStatics.get_time_seconds(stage.w)
    def landmark(seconds):
        yield from stage.until(lambda:u.GameplayStatics.get_time_seconds(stage.w)>=start+seconds,seconds+1)
    yield from tap('F',.35)
    check('Execution locks only during action',pc.is_move_input_ignored() and pc.is_look_input_ignored()
          and prop('LabStance')=='TAKEDOWN' and lens.get_world_location().z>132 and not falling())
    yield from action_frame('reach')
    mount = core().get_attach_parent().get_attach_parent()
    check('Charge module starts on spine',(core().get_world_location()-mount.get_world_location()).length()<3)
    yield from tap('F',0)
    down('LeftMouseButton',True)
    try:
        yield from landmark(1.06)
        brace('Plant')
        yield from landmark(1.19)
        check('Boot braces before detachment',not falling() and not free() and
              (core().get_world_location()-mount.get_world_location()).length()<3)
        yield from action_frame('brace')
        yield from landmark(1.34)
        brace('Under load')
        yield from landmark(1.79)
        right=mesh().get_socket_location('foot_r')-post
        left=mesh().get_socket_location('foot_l')-post
        check('First catch on right foot',not falling() and right.x>48 and left.x<36 and right.z<16,str((right,left)))
        yield from landmark(2.13)
        left=mesh().get_socket_location('foot_l')-post
        check('Second catch on left foot',not falling() and left.x>96 and left.z<16,str(left))
        yield from stage.until(falling,.65)
        check('Body enters physics before return',not free() and prop('LabDiscReady'))
        yield from action_frame('extracted')
        gap = (core().get_world_location()-mount.get_world_location()).length()
        check('Same module torn off, socket stays with body',gap>24 and core().get_attach_parent().is_visible(),gap)
        yield from landmark(3.24)
        held=core().get_world_location()-lens.get_world_location()
        check('Look down at extracted module',not free() and 34<held.length()<80 and held.z<-18
              and held.dot(pc.get_control_rotation().get_forward_vector())>.94*held.length(),str(held))
        yield from action_frame('inspect')
        yield from landmark(4.19)
        thrown=core().get_world_location()-pawn.get_actor_location()
        check('Core travels behind the player',thrown.x<-35 and not free(),str(thrown))
        yield from stage.until(free,.85)
        yield from play_time(1.15)
        check('Guard settles on floor',-5<mesh().get_socket_location('pelvis').z<42,
              mesh().get_socket_location('pelvis').z)
        check('Return retains crouch and weapon',pawn.is_crouched and prop('LabTool')==2 and prop('LabDiscReady')
              and max(map(abs,delta(view,pc.get_control_rotation())))<.1 and abs(lens.field_of_view-95)<.2)
    finally:
        down('LeftMouseButton',False)
    check('Return clears right leg scale',abs(shoe_length()-normal_boot)<.2)
    check('Spent module cleared after throw',not core().get_attach_parent().is_visible())
    yield from face(mesh().get_socket_location('pelvis'))
    yield from tap('F')
    check('No execution on downed guard',free() and falling() and 'Execute' not in prop('PromptText'))
    yield from shot('down')
    # Occupying the post defers respawn. Leaving it restarts only the NPC.
    old=sentry()
    attempt=prop('AttemptId')
    yield from position(post.x,post.y)
    yield from play_time(3.5)
    check('Blocked post waits safely',falling() and old==sentry())
    yield from position(post.x-180,post.y)
    check('One new guard after clearing post',not falling() and sentry()!=old and
          (sentry().get_actor_location()-post).length()<1 and prop('AttemptId')==attempt
          and prop('LabTool')==2 and pawn.is_crouched)
    yield from face(center)
    yield from shot('respawn')
    yield from reset()
    disc = prop('LabDisc')
    # Follow the real blade. A frontal throw through the core's screen position
    # must hit armour, and a head hit must leave the shell and all three lamps intact.
    for part in ('torso','head','shutter','rear waist'):
        front=part!='rear waist'
        yield from position(post.x+(320 if front else -320),post.y)
        target=core().get_world_location() if front else post+u.Vector(0,0,100)
        if part=='head':
            target=mesh().get_socket_location('head')+u.Vector(0,5,7)
        stage.look(target)
        yield from play_time(.1)
        yield from quick_throw(.19)
        start=disc.get_actor_bounds(False)[0]
        axis=disc.get_actor_forward_vector()
        yield from play_time(.14)
        moved=disc.get_actor_bounds(False)[0]-start
        check(part+' deflects with spin',not falling() and not prop('LabDiscReady') and
              not disc.get_attach_parent_actor() and lights()==3 and len(boxes())==1 and
              (start-target).length()<85 and abs(moved.y)>13 and
              axis.dot(disc.get_actor_forward_vector())<.45,[str(start),str(moved)])
        if part=='shutter':
            # Insert a wall in the return path after the initial armour contact.
            try:
                shutter.set_actor_location(post+u.Vector(120,0,199),False,True)
                yield from play_time(1.15)
                blade=disc.get_actor_location()
                check('Deflected blade drops down the near side of cover',
                      42<blade.x-post.x<88 and abs(blade.z-post.z)<6 and
                      not disc.get_attach_parent_actor() and not prop('LabDiscReady'),str(blade))
            finally:
                shutter.set_actor_transform(saved,False,True)
            yield from reset()
            continue
        if part=='rear waist':
            yield from reset()
            yield from play_time(.72)
            check('Retry cancels tumbling blade',prop('LabDiscReady') and disc.get_editor_property('hidden')
                  and not disc.get_attach_parent_actor() and lights()==3)
            break
        if part=='torso':
            yield from action_frame('deflected')
        yield from play_time(.86)
        blade=disc.get_actor_location()
        yield from play_time(.15)
        check(part+' lands flat without damaging guard',not falling() and lights()==3 and prop('LabSentryHealth')==100 and
              not disc.get_attach_parent_actor() and not prop('LabDiscReady') and
              (disc.get_actor_location()-blade).length()<.1 and abs(disc.get_actor_forward_vector().z)<.05
              and abs(blade.z-post.z)<6 and 80<(blade-post).length()<245,str(blade))
        # Approach from the blade's free side. The guard can now circle
        # across the old fixed pickup ray between positioning and pressing E.
        gap=blade-sentry().get_actor_location()
        direction=1 if gap.x>0 else -1
        stage.pos(blade.x+direction*94,blade.y)
        yield from play_time(.07)
        stage.look(disc)
        yield from play_time(.09)
        yield from tap('E',.34)
        check(part+' blade recovered',prop('LabDiscReady') and disc.get_editor_property('hidden'),
              [prop('PromptText'),str(pawn.get_actor_location()),str(sentry().get_actor_location())])
        yield from reset()

    for recover in (True,False):
        yield from position(post.x-330,post.y)
        stage.look(core().get_world_location())
        yield from play_time(.1)
        yield from quick_throw(.23)
        panel=core().get_attach_parent()
        check('Rear blade pierces actual core',falling() and not prop('LabDiscReady') and
              disc.static_mesh_component.get_attach_parent()==panel and lights()==0 and
              (disc.get_actor_location()-core().get_world_location()).length()<12)
        local=disc.static_mesh_component.get_relative_transform().translation
        yield from play_time(1.47)
        check('Blade stays embedded as guard falls',falling() and disc.get_attach_parent_actor()==sentry()
              and (disc.static_mesh_component.get_relative_transform().translation-local).length()<.1)
        if recover:
            blade=disc.get_actor_location()
            yield from position(blade.x-115,blade.y)
            yield from face(disc)
            yield from tap('E',.34)
            check('Recover blade from fallen guard',prop('LabDiscReady') and not disc.get_attach_parent_actor())
        else:
            old=sentry()
            yield from play_time(2.5)
            check('No early respawn',falling() and sentry()==old)
            yield from play_time(1.45)
            blade=disc.get_actor_location()
            check('Blade remains on mat at respawn',sentry()!=old and not falling() and
                  not disc.get_attach_parent_actor() and not prop('LabDiscReady') and
                  abs(blade.z-post.z)<10 and (blade-post).length()>100,[blade.x,blade.y,blade.z])
            yield from position(blade.x,blade.y+120 if blade.y>=post.y else blade.y-120)
            yield from face(disc)
            yield from shot('returned-blade')
            yield from tap('E',.34)
            check('Blade can be retrieved after respawn',prop('LabDiscReady'))
        yield from reset()
    check('Blade reset detaches it',prop('LabDiscReady') and not disc.get_attach_parent_actor())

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
    # Take the shot on arrival at the far post. If we entered mid-pause,
    # wait for the next approach instead of aiming through a turn.
    stage.pos(218,0)
    yield from stage.until(lambda:sentry().get_actor_location().x<post.x+615,42)
    yield from behind_patrol(post)
    stage.look(core().get_world_location())
    yield from play_time(.12)
    down('RightMouseButton',True)
    try:
        yield from play_time(.29)
        # Reacquire the moving socket once the sight has come up.
        stage.look(core().get_world_location())
        before=[str(sentry().get_actor_rotation()),str(core().get_world_location()),
                str(pawn.get_actor_location()),prop('LabAlert')]
        yield from tap('LeftMouseButton',.35)
        check('One round through the exposed rear module',falling() and prop('Ammo')==2,
              before+[prop('LabStance'),prop('Ammo'),prop('LabSentryHealth')])
    finally:
        down('RightMouseButton',False)
    old=sentry()
    attempt=prop('AttemptId')
    # Wait outside the spawn cone so the new guard is not already facing the shooter.
    stage.pos(post.x,post.y-245)
    yield from play_time(5.2)
    check('HUSH kill resets only guard',not falling() and sentry()!=old and prop('Ammo')==2
          and prop('LabTool')==3 and prop('AttemptId')==attempt and prop('SecurityDisabled'))
    sentry().set_actor_rotation(u.Rotator(yaw=0),False)
    yield from play_time(.1)
    stage.look(core().get_world_location())
    yield from play_time(.1)
    down('RightMouseButton',True)
    try:
        yield from play_time(.35)
        yield from tap('LeftMouseButton',.37)
        check('Rotated core follows respawned guard',falling() and prop('Ammo')==1,
              [prop('LabAlert'),prop('Ammo'),str(sentry().get_actor_rotation()),str(sentry().get_actor_location())])
    finally:
        down('RightMouseButton',False)
    yield from tap('I',1.7)

    def respawn():
        old=sentry()
        yield from stage.until(lambda:sentry()!=old,6)
        yield from play_time(.38)
        check('Reset core and head, no old sensor',len(boxes())==1 and
              core().get_attach_parent().is_visible() and lights()==3 and not falling() and prop('Ammo')==3)

    def fire_at(target,delay=.38):
        # Track the moving socket until the trigger frame, including during the first stride.
        end=u.GameplayStatics.get_time_seconds(stage.w)+.09
        while u.GameplayStatics.get_time_seconds(stage.w)<end:
            stage.look(target())
            yield 0
        stage.look(target())
        yield from tap('LeftMouseButton',delay)

    def damage(n):
        return (falling()==(n==3) and prop('Ammo')==3-n and lights()==3-n
                and prop('LabSentryHealth')==max(0,100-34*n))

    def head():
        return mesh().get_socket_location('head')+u.Vector(0,0,5)

    yield from respawn()
    # Leave room for three frontal shots before the pursuing guard reaches punch range.
    yield from position(post.x+600,post.y)
    down('RightMouseButton',True)
    try:
        yield from play_time(.34)
        for n in range(1,4):
            # The chest shields the actual rear module even when aimed straight through it.
            # Keep the follow-up shots inside the stagger. During a sprint the
            # head can lean into the same ray as the rear panel.
            yield from fire_at(core().get_world_location,.06)
            check(f'Frontal torso round {n}',damage(n) and len(boxes())==1,
                  [prop('Ammo'),lights(),len(boxes()),prop('LabAlert'),str(sentry().get_actor_location())])
        stage.pos(post.x+300,post.y)
        yield from respawn()
        yield from play_time(.22)
        yield from fire_at(head,.05)
        check('Head ejected, core alive',damage(1) and len(boxes())==2)
        yield from action_frame('head-hit')
        # The sentry can probe from mid-range before closing for a strike.
        yield from stage.until(lambda:sentry().get_actor_location().x>post.x+35,2.6)
        check('Headless pursuit',sentry().get_actor_location().x>post.x+35 and not falling()
              and prop('LabSentryHealth')==66,[prop('LabAlert'),str(sentry().get_actor_location())])
        yield from shot('pursuit')
        above=sensor().get_world_location()+u.Vector(0,0,13)
        axis=u.Vector(44,0,0)
        gap=u.SystemLibrary.line_trace_single(stage.w,above-axis,above+axis,u.TraceTypeQuery.ECC_VISIBILITY,
                                              False,[pawn],u.DrawDebugTrace.NONE,True)
        check('No invisible skull above sensor',not gap or not gap.to_tuple()[0])
        yield from stage.until(lambda:pawn.get_actor_location().x>post.x+310,3)
        check('Headless sentry can still land a punch',not falling() and prop('Ammo')==2)
        # Retreat from the live guard after the punch, then double-tap before
        # it can start the next attack over the torso.
        stage.pos(sentry().get_actor_location().x+510,post.y)
        yield from play_time(.15)
        for n in (2,3):
            yield from fire_at(lambda:mesh().get_socket_location('spine_04'),.06)
            check(f'Mixed round {n}',damage(n),[prop('Ammo'),lights()])
        yield from respawn()
        yield from position(post.x+335,post.y)
        yield from fire_at(head,.06)
        check('Second head ejected',len(boxes())==2 and damage(1))
        for n in (2,3):
            yield from fire_at(sensor().get_world_location,.06)
            check(f'Head socket round {n}',damage(n),[prop('Ammo'),lights()])
    finally:
        down('RightMouseButton',False)
    yield from reset()
    current=sentry()
    yield from play_time(5.25)
    check('Retry cancels old timer',sentry()==current and not falling())
    prop('LabDrones')[0].destroy_actor()
    yield from reset()


if __name__=='__main__':
    stage.run=run
    stage.start()
