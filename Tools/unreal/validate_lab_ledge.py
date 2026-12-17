"""Rendered PIE checks for hands-free low vaults and two-handed high climbs."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import (stage, check, prop, position, play_time, tap, down, shot,
                                 first_person_arms, ledge_contacts, planted, throw_for_fists,
                                 face, link_camera, mouse_aim)

stage.OUT = Path(__file__).resolve().parents[2]/'Saved/LabLedgePIE'
stage.report['input'] = 'Controlled positions and look sweeps, Space and Backspace via engine input'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc = stage.p,stage.pc
    arms = first_person_arms(pawn)
    lens = pawn.get_component_by_class(u.CameraComponent)
    vault,climb = sorted(prop('LabObstacles'),key=lambda o:o.get_actor_bounds(True)[1].x)
    now = lambda: u.GameplayStatics.get_time_seconds(stage.w)
    def reach():
        return (arms.get_socket_location('hand_l')-arms.get_socket_location('lowerarm_l')).length()
    baseline = reach()
    body, = [part for part in pawn.get_components_by_class(u.PoseableMeshComponent) if part!=arms]
    gear = [part for part in pawn.get_components_by_class(u.StaticMeshComponent)
            if part.static_mesh and part.static_mesh.get_name() in ('SM_LabBayonet','SM_LabHush')]
    def held():
        return sorted(part.static_mesh.get_name() for part in gear if part.is_visible())

    def hurdle(label,sign,gap,y,yaw,pitch,weapon):
        center,half = vault.get_actor_bounds(True)
        yield from position(center.x-sign*(half.x+gap),y)
        pc.set_control_rotation(u.Rotator(yaw=yaw,pitch=pitch))
        yield from play_time(.32)
        expected = [weapon,weapon] if weapon else []
        check(label+' starts with expected equipment',held()==expected,held())
        base_z = lens.get_world_location().z
        down('SpaceBar',True)
        try:
            yield from stage.until(lambda:prop('LabStance')=='VAULT',.35)
        finally:
            down('SpaceBar',False)
        start = now()
        hands,shoes,eye,changes = [],{'l':[],'r':[]},[],[]
        captured = False
        while prop('LabStance')=='VAULT':
            elapsed = now()-start
            assert elapsed<1.1,label
            eye.append(lens.get_world_location().z-base_z)
            hands.extend(p[2] for hand in ledge_contacts(arms,lens,vault,sign) for p in hand)
            if held()!=expected:
                changes.append([round(elapsed,3),held()])
            for side in shoes:
                for bone in ('foot_','ball_'):
                    p = body.get_bone_location_by_name(bone+side,u.BoneSpaces.WORLD_SPACE)
                    if abs(p.x-center.x)<half.x:
                        sole = 6.8 if bone=='foot_' else 3.2
                        shoes[side].append(round(p.z-center.z-half.z-1-sole,2))
            if elapsed>.24 and not captured:
                captured = True
                yield from shot(label)
            yield 0
        check(label+' both hands stay clear with no equipment change',
              min(hands)>12 and not changes,[min(hands),changes])
        check(label+' continuous arc without dipping',min(eye)>-4 and max(eye)>35,[min(eye),max(eye)])
        clear = [min(values,default=-100) for values in shoes.values()]
        check(label+' both feet cross above the top',min(clear)>0,clear)
        yield from play_time(.32)
        check(label+' lands beyond rail with movement and grip restored',
              abs(pawn.get_actor_location().x-center.x-sign*(half.x+85))<5
              and not pc.is_move_input_ignored() and held()==expected and abs(reach()-baseline)<.3)

    yield from hurdle('low',1,100,0,0,-21,'SM_LabBayonet')
    yield from hurdle('far',1,128,-202,11,-10,'SM_LabBayonet')
    yield from hurdle('back',-1,94,100,180,-37,'SM_LabBayonet')
    yield from position(255,820)
    yield from throw_for_fists()
    yield from hurdle('empty',1,58,120,-12,-26,None)
    yield from tap('BackSpace',.45)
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
    yield from hurdle('pistol',1,89,0,0,-23,'SM_LabHush')
    yield from tap('BackSpace',.45)

    block = climb
    for label,sign,gap,y,yaw,pitch in [
        ('high',1,94,0,0,-18),('reverse',-1,91,-125,180,-24),
        ('near',1,58,205,-16,-28),('reset',1,93,0,0,-12)]:
        center,half = block.get_actor_bounds(True)
        yield from position(center.x-sign*(half.x+gap),y)
        pc.set_control_rotation(u.Rotator(yaw=yaw,pitch=pitch))
        yield from play_time(.3)
        action,length = 'CLIMB',.86
        down('SpaceBar',True)
        try:
            yield from stage.until(lambda:prop('LabStance')==action,.35)
        finally:
            down('SpaceBar',False)
        start = now()
        yield from play_time(.28*length)
        series = []
        while now()-start<.47*length:
            series.append(ledge_contacts(arms,lens,block,sign))
            # The hand positions stay fixed as the head turns and looks down.
            sweep = (now()-start)/length-.28
            pc.set_control_rotation(u.Rotator(yaw=yaw+48*sweep,pitch=pitch-51*sweep))
            if len(series)==2:
                yield from shot(label)
            else:
                yield 0
        check(label+' palms and pads contact the top on both rigs',
              len(series)>=3 and all(map(planted,series)),
              next((row for row in series if not planted(row)),len(series)))
        drift = max(math.dist(row[i][0],series[0][i][0]) for row in series for i in range(4))
        check(label+' wrists stay planted through the pull',drift<.5,round(drift,3))
        if label=='reset':
            yield from tap('BackSpace',.45)
            check('Reset returns to the start',pawn.get_actor_location().x<310)
        else:
            yield from play_time(1)
            check(label+' reaches original destination',
                  abs(pawn.get_actor_location().x-center.x)<5)
        check(label+' releases arms and movement',abs(reach()-baseline)<.3 and not pc.is_move_input_ignored()
              and prop('LabStance') not in ('CLIMB','VAULT'),[baseline,reach()])


if __name__=='__main__':
    stage.run=run
    stage.start()
