"""Motion Lab PIE. Compare camera-relative shoulder, elbow and hand frames across view angles."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import (stage,prop,check,position,play_time,face,tap,down,shot,
                                 link_camera,mouse_aim)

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
    yield from tap('Two',.55)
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

    for i,(name,pitch) in enumerate((('Up',80),('Down',-70),('Turning',0))):
        look(pitch)
        yield from play_time(.4)
        if i:
            yield from tap('LeftMouseButton',.38)
            check(name+' round spent',prop('Ammo')==2)
        key='R' if i else 'I'
        peaks={bone:0 for bone in BONES}
        t0=previous=clock()
        last=sample()[1]
        down(key,True)
        try:
            while clock()-t0<1.6:
                t=clock()-t0
                if i==2:
                    look(5-75*math.cos(2*math.pi*t/1.36),150+240*t)
                if t>.08: down(key,False)
                yield 0
                now=clock()
                if now<=previous: continue
                current=sample()[1]
                for bone in BONES:
                    # Express each measured rotation as degrees per 25 ms at the test's 40 Hz.
                    step=difference(current[bone],last[bone])*.025/(now-previous)
                    peaks[bone]=max(peaks[bone],step)
                last,previous=current,now
        finally:
            down(key,False)
        check(name+' reload no arm flip',max(peaks.values())<17,{k:round(v,2) for k,v in peaks.items()})
        check(name+' reload finished',prop('Ammo')==3)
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
