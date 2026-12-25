"""Blind-side counters in the live five-guard arena. No attack method calls."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import stage, prop, check, tap, down, play_time, shot
from validate_lab_squad import guards

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabRearPIE'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_Melee_Arena')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    stage.d.set_editor_property('LabFinishDrill',4)
    pc=stage.pc
    rate=lambda:round(u.GameplayStatics.get_global_time_dilation(stage.w),2)
    hp=lambda:prop('LabSentryHealth')
    mode=lambda:prop('LabStance')
    state=lambda:[mode(),hp(),rate(),round(pc.get_control_rotation().yaw),prop('PromptText'),prop('LabFormation')]
    marks=[a.get_actor_location() for a in prop('GuardSpawnPoints')]
    records=stage.report['trials']=[]
    for drill,delay,key,lock in [(2,.32,'',False),(2,.32,'W',False),(2,.32,'A',True),
                                  (2,.401,'',True),(2,.275,'D',False),(6,.42,'',False),(6,.42,'A',True),(0,.68,'',False)]:
        stage.d.set_editor_property('LabAttackDrill',drill)
        yield from tap('BackSpace',.21)
        team=[min(guards(),key=lambda a:(a.get_actor_location()-m).length()) for m in marks]
        # Keep the wing outside the 490 cm substitution distance until
        # the lead has finished any optional opening guard and committed.
        x0=300 if drill==0 else 550
        stage.pos(x0,0)
        pc.set_control_rotation(u.Rotator(yaw=0,pitch=-8))
        for i,(a,(x,y)) in enumerate(zip(team,[(-118,0),(207,0),(610,-390),(610,390),(530,-500)])):
            if drill==0 and i: x=830
            post=u.Vector(x0+x,y,marks[i].z)
            yaw=u.MathLibrary.find_look_at_rotation(post,stage.p.get_actor_location()).yaw-90
            a.set_actor_location_and_rotation(post,u.Rotator(yaw=yaw),False,True)
        if lock:
            yield from play_time(.08)
            yield from tap('MiddleMouseButton',delay-.16)
        else:
            yield from play_time(delay)
        if drill==0:
            # Live moves do not all share a fixed delay. Wait for the lead
            # guard's actual release rather than guessing from arena entry.
            cursor=team[0].skeletal_mesh_component.get_position
            yield from stage.until(lambda:'Lead=0' in state()[-1] and .25<cursor()<.46,1.90)
            yield from shot("blind-commit")
            yield from stage.until(lambda:.46<=cursor()<.60,.38)
        before=state()
        if key:
            down(key,True)
        down('LeftControl',True)
        early=key=='D'
        if early:
            yield from play_time(.046)
            check('Early click precedes contact',mode()=='DODGE',state())
            yield from tap('LeftMouseButton',.1)
        else:
            yield from stage.until(lambda:mode() in ('STEP IN','PERFECT'),.26)
        down('LeftControl',False)
        if key:
            down(key,False)
        after=state()
        if early:
            check('Buffered counter begins before another click',after[0]=='STEP IN' and after[2]==1,after)
            yield from stage.until(lambda:hp()==60,.69)
        elif after[0]=='STEP IN':
            yield from stage.until(lambda:mode()=='CLASH',.35)
        else:
            if not records:
                yield from shot("rear-counter")
            yield from tap('LeftMouseButton',.53)
        records.append([[drill,delay,key,lock],before,after,state()])
        case=str((drill,delay,key,lock))
        if drill==0:
            check('Live blind lead commits','Lead=0' in before[-1],records[-1])
        if drill==6 or drill==0 and mode()=='CLASH':
            check('Automatic rear clash '+case,mode()=='CLASH' and hp()==100 and rate()==1 and
                  abs(abs(state()[3])-180)<8,records[-1])
            yield from play_time(2.25)
            fallen=[g for g in team if g.skeletal_mesh_component.is_simulating_physics('pelvis')]
            check('Only rear guard drops '+case,fallen==team[:1] and not pc.is_move_input_ignored(),state())
        else:
            if not early:
                check('Blind perfect '+case,after[0]=='PERFECT' and after[2]==.2 and
                      'Slap' in after[4],records[-1])
            check('Only rear guard punched '+case,hp()==60 and abs(abs(state()[3])-180)<8 and
                  rate()==1 and pc.is_look_input_ignored()==lock,records[-1])


if __name__=='__main__':
    stage.run=run
    stage.start()
