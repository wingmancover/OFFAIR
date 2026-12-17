"""Motion Lab PIE. Compare camera-relative shoulder, elbow and hand frames across view angles."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import (stage,prop,check,position,play_time,face,tap,down,shot,
                                 link_camera,mouse_aim,throw_for_fists)

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabArmsPIE'
stage.report['input']='PIE input, controlled positions and camera sweeps. No physical input.'
BONES=[part+'_'+side for side in 'lr' for part in ('upperarm','lowerarm','hand')]


def difference(a,b):
    # The trace of the relative rotation gives the angle without Euler wrap at +/-180.
    cosine=(sum(x*y for x,y in zip(a,b))-1)/2
    return math.degrees(math.acos(max(-1,min(1,cosine))))


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pc,pawn=stage.pc,stage.p
    arms=pawn.get_component_by_class(u.PoseableMeshComponent)
    lens=pawn.get_component_by_class(u.CameraComponent)
    clock=lambda:u.GameplayStatics.get_time_seconds(stage.w)

    def look(pitch,yaw=0):
        pc.set_control_rotation(u.Rotator(pitch=pitch,yaw=yaw))

    def sample():
        r=pc.get_control_rotation()
        basis=r.get_forward_vector(),r.get_right_vector(),r.get_up_vector()
        origin=lens.get_world_location()
        points,axes={},{}
        for name in BONES:
            d=arms.get_bone_location_by_name(name,u.BoneSpaces.WORLD_SPACE)-origin
            rot=arms.get_bone_rotation_by_name(name,u.BoneSpaces.WORLD_SPACE)
            points[name]=[d.dot(v) for v in basis]
            axes[name]=[axis.dot(v) for axis in (rot.get_forward_vector(),rot.get_right_vector(),
                                                  rot.get_up_vector()) for v in basis]
        return points,axes

    def sweep(label,guard=False):
        look(0)
        yield from play_time(.48)
        base,neutral=sample()
        angles,offsets,elbows=[],[],[]
        for step in range(41):
            # Cross the yaw wrap and both pitch limits, then reverse pitch during the turn.
            look(5-75*math.cos(step*math.pi/20),120+9*step)
            yield 0
            pos,rot=sample()
            for name in BONES:
                angles.append(difference(neutral[name],rot[name]))
                offsets.append(math.dist(pos[name],base[name]))
            elbows.extend([-pos['lowerarm_l'][1],pos['lowerarm_r'][1]])
        check(label+' stable on both arms',max(offsets)<1.8 and max(angles)<12,
              [round(max(offsets),3),round(max(angles),2)])
        if guard:
            check(label+' elbows stay on their own side',min(elbows)>6 and prop('LabStance')=='GUARD',
                  round(min(elbows),2))

    yield from throw_for_fists()
    yield from sweep('Idle')
    down('RightMouseButton',True)
    try:
        yield from sweep('High guard',True)
        look(-70)
        yield from play_time(.3)
        yield from shot('guard-down')
        yield from tap('LeftControl',.42)
        check('Crouch engaged',pawn.is_crouched)
        yield from sweep('Crouched guard',True)
    finally:
        down('RightMouseButton',False)
    yield from tap('LeftControl',.42)
    yield from face(prop('LabDisc'))
    yield from tap('E',.55)
    check('Recovered blade before sweep',prop('LabDiscReady') and prop('LabTool')==2)
    yield from sweep('Blade')
    yield from position(2070,0)
    yield from face(prop('LabReceiver'))
    yield from tap('E')
    yield from face(prop('TutorialCameraTarget'))
    yield from link_camera()
    yield from mouse_aim(prop('TutorialCamera'),prop('LabRelay').get_actor_location())
    yield from tap('E')
    yield from tap('Q',.95)
    yield from position(3915,0)
    yield from face(prop('LabUnlock'))
    yield from tap('E',.64)
    check('HUSH equipped',prop('LabTool')==3)
    yield from position(4030,-340)
    yield from sweep('HUSH')
    down('RightMouseButton',True)
    try:
        yield from sweep('Sights')
    finally:
        down('RightMouseButton',False)

    motion=pawn.get_component_by_class(u.CharacterMovementComponent)

    def wrist_angle(side):
        delta=arms.get_delta_transform_from_ref_pose('hand_'+side,'lowerarm_'+side).rotation
        return math.degrees(2*math.acos(min(1,abs(delta.w))))

    def reload_case(name,pitch,*,initial=False,turn=False,jump_at=None,reload_at=0,
                    forward=False,sprint=False):
        look(pitch)
        yield from play_time(.4)
        if not initial:
            yield from tap('LeftMouseButton',.38)
            check(name+' round spent',prop('Ammo')==2)
        key='I' if initial else 'R'
        events=[(key,reload_at,.10)]
        if jump_at is not None:
            events.append(('SpaceBar',jump_at,.10))
        if sprint:
            # Keep the stride active through the return to low ready.
            events.extend([('W',0,reload_at+1.48),('LeftShift',0,reload_at+1.48)])
        elif forward:
            events.append(('W',0,.82))
        origin=pawn.get_actor_location()
        held=set()
        airborne=False
        air_speed=0
        max_wrist=max_support=0
        peaks={bone:0 for bone in BONES}
        t0=previous=clock()
        last=sample()[1]
        # Include the landing blend even when the jump starts near the end of the swap.
        duration=max(reload_at+1.6,(jump_at or 0)+1.5)
        try:
            while clock()-t0<duration:
                t=clock()-t0
                if turn:
                    look(5-75*math.cos(2*math.pi*t/1.36),150+240*t)
                for button,start,length in events:
                    pressed=start<=t<start+length
                    if pressed!=(button in held):
                        down(button,pressed)
                        if pressed: held.add(button)
                        else: held.remove(button)
                yield 0
                now=clock()
                if now<=previous: continue
                if now-t0>reload_at and motion.is_falling() and prop('Ammo')<3:
                    airborne=True
                    air_speed=max(air_speed,pawn.get_velocity().x)
                # A wrist can twist slowly into a bad pose without a single large frame step.
                max_wrist=max(max_wrist,wrist_angle('r'))
                if .65<now-t0-reload_at<.96:
                    max_support=max(max_support,wrist_angle('l'))
                current=sample()[1]
                for bone in BONES:
                    # Compare against the same 25 ms interval at different frame rates.
                    step=difference(current[bone],last[bone])*.025/(now-previous)
                    peaks[bone]=max(peaks[bone],step)
                last,previous=current,now
        finally:
            for button in held:
                down(button,False)
        if jump_at is not None:
            check(name+' airborne during reload and landed',airborne and not motion.is_falling())
        if sprint:
            check(name+' at sprint speed during airborne reload',air_speed>650,round(air_speed,2))
        if forward:
            check(name+' moves forward',pawn.get_actor_location().x>origin.x+100)
        check(name+' reload no arm flip',max(peaks.values())<17,{k:round(v,2) for k,v in peaks.items()})
        check(name+' wrist stays aligned to forearm',0<max_wrist<15,round(max_wrist,2))
        check(name+' support wrist during magazine feed',0<max_support<22,round(max_support,2))
        check(name+' reload finished',prop('Ammo')==3)

    yield from reload_case('Up',80,initial=True)
    yield from reload_case('Down',-70)
    yield from reload_case('Turning',0,turn=True)
    yield from reload_case('Simultaneous jump',0,jump_at=0)
    yield from reload_case('Jump while feeding',0,jump_at=.43)
    yield from reload_case('Jump during recovery',80,jump_at=.96)
    yield from reload_case('Reload after takeoff',-70,jump_at=0,reload_at=.19)
    yield from reload_case('Turning jump',0,turn=True,jump_at=.43)
    yield from reload_case('Forward jump',0,jump_at=.43,forward=True)
    yield from position(3860,-520)
    yield from reload_case('Sprint jump',0,jump_at=.32,reload_at=.50,sprint=True)
    yield from position(3860,-520)
    yield from reload_case('Jump during sprint recovery',0,jump_at=1.39,reload_at=.50,sprint=True)
    yield from position(4030,-340)

    # A slow inherited twist can stay below the per-frame limit. Compare against the
    # standing pose throughout an unassisted jump with the pistol held steady.
    look(0)
    yield from play_time(.4)
    rest=sample()[1]
    drift=0
    start=clock()
    yield from tap('SpaceBar',0)
    jumped=False
    while clock()-start<1.5:
        jumped |= motion.is_falling()
        current=sample()[1]
        drift=max(drift,max(difference(current[b],rest[b]) for b in BONES))
        yield 0
    check('HUSH jump and landing keep both arms steady',
          jumped and not motion.is_falling() and drift<4,round(drift,2))

    yield from tap('LeftMouseButton',.38)
    yield from tap('R',.34)
    yield from tap('SpaceBar',.33)
    cells={mesh.get_attach_parent() for mesh in pawn.get_components_by_class(u.StaticMeshComponent)
           if mesh.get_attach_parent() and mesh.get_attach_parent().get_attach_parent()==lens}
    check('Airborne for magazine insert',motion.is_falling() and prop('Ammo')==2
          and len(cells)==2 and sum(c.is_visible() for c in cells)==1)
    yield from shot('reload-jump')
    yield from play_time(1.12)
    check('Magazine seated and landed',not motion.is_falling() and prop('Ammo')==3
          and not any(c.is_visible() for c in cells))

    look(-70)
    yield from play_time(.3)
    yield from tap('LeftMouseButton',.36)
    yield from tap('R',.77)
    yield from shot('reload-down')
    yield from play_time(.78)
    check('Last reload finishes',prop('Ammo')==3)


if __name__=='__main__':
    stage.run=run
    stage.start()
