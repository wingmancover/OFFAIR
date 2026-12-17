"""Rendered PIE checks for two-handed contact on the Motion Lab course."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import (stage, check, prop, position, play_time, tap, down, shot,
                                 first_person_arms, ledge_contacts, planted)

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
    for label,block,sign,gap,y,yaw,pitch in [
        ('high',climb,1,94,0,0,-18),('low',vault,1,100,0,0,-21),
        ('reverse',climb,-1,91,-125,180,-24),('near',climb,1,58,205,-16,-28),
        ('far',vault,1,128,-202,11,-10),('reset',climb,1,93,0,0,-12)]:
        center,half = block.get_actor_bounds(True)
        yield from position(center.x-sign*(half.x+gap),y)
        pc.set_control_rotation(u.Rotator(yaw=yaw,pitch=pitch))
        yield from play_time(.3)
        action,length = ('CLIMB',.86) if block==climb else ('VAULT',.72)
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
                  abs(pawn.get_actor_location().x-center.x-(0 if block==climb else sign*(half.x+85)))<5)
        check(label+' releases arms and movement',abs(reach()-baseline)<.3 and not pc.is_move_input_ignored()
              and prop('LabStance') not in ('CLIMB','VAULT'),[baseline,reach()])


if __name__=='__main__':
    stage.run=run
    stage.start()
