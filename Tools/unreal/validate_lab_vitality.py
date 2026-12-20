"""Live melee HP and execution requirements, using engine inputs, fixed drill and positions."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage,check,prop,down,tap,play_time,shot,throw_for_fists


def wear_down():
    # Here the fixture has chosen unlit strikes. Every point comes from real inputs.
    blade=prop('LabDiscReady')
    loss=16 if blade else 12
    for i in range(1,6 if blade else 8):
        yield from tap('LeftMouseButton',.39 if blade else .27)
        check('Normal contact '+str(i),prop('LabSentryHealth')==100-i*loss
              and '[E]  Execute' not in prop('PromptText') and prop('Health')==100,
              [prop('LabStance'),prop('LabSentryHealth'),prop('PromptText')])


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    stage.d.set_editor_property('LabAttackDrill',1)
    pc=stage.pc
    hp=lambda:prop('LabSentryHealth')
    state=lambda:prop('LabStance')
    hint=lambda:prop('PromptText')
    can_finish=lambda:'[E]  Execute' in hint()
    free=lambda:not pc.is_look_input_ignored() and not pc.is_move_input_ignored()
    details=lambda:[hp(),prop('Health'),state(),hint(),free(),prop('LabAlert')]
    def reset(fists=False):
        stage.d.set_editor_property('LabAttackWeights',u.Vector(1,0,0))
        yield from tap('BackSpace',.27)
        check('Fresh sentry',free() and hp()==100 and prop('Health')==100 and not can_finish(),details())
        base=sentry().get_actor_location()
        if fists:
            yield from throw_for_fists()
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        stage.pos(base.x+112,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:' punch' in hint(),1.4)
    def block():
        stage.d.set_editor_property('LabAttackWeights',u.Vector(0,0,1))
        yield from stage.until(lambda:'Parry now' in hint(),2.6)
        yield from tap('F',.12)
        check('Parry alone never opens E',state()=='PERFECT' and not can_finish() and free(),details())
    def counter():
        yield from block()
        yield from tap('LeftMouseButton',.29)
    # A 36 HP guard takes a 40-point counter and stays active, even though this is below the mark.
    yield from reset()
    for i in range(4):
        yield from tap('LeftMouseButton',.38)
    check('Above threshold',hp()==36 and not can_finish(),details())
    yield from counter()
    check('Crossing threshold needs another counter',hp()==1 and free() and not can_finish(),details())
    yield from tap('E',.36)
    check('No instant execution',hp()==1 and free() and not can_finish(),details())
    yield from shot('weak')
    yield from block()
    down('E',True)
    try:
        yield from tap('LeftMouseButton',.71)
        check('Low counter exposes guard but held E cannot claim it',hp()==1 and can_finish() and free(),details())
        yield from shot('exposed')
    finally:
        down('E',False)
    yield from play_time(.12)
    yield from tap('E',.2)
    check('New E starts knife execution',not free() and state()=='RIPOSTE',details())
    old=sentry()
    yield from stage.until(lambda:prop('LabAlert')=='Offline',4.5)
    check('Only completed execution cuts power',hp()==0 and not can_finish(),details())
    yield from stage.until(lambda:sentry()!=old,6)
    check('Respawn restores integrity',hp()==100 and free() and not can_finish(),details())

    for fists in (False,True):
        yield from reset(fists)
        yield from wear_down()
        for _ in range(3):
            yield from tap('LeftMouseButton',.38 if not fists else .27)
        check('Normal melee never goes below one',hp()==1 and free() and not can_finish(),details())
        yield from tap('E',.06)
        check('Low HP by itself grants nothing',hp()==1 and free() and not can_finish(),details())
        yield from counter()
        yield from play_time(.64)
        check('Fresh low counter opens E',can_finish() and free() and hp()==1,details())
        if fists:
            yield from tap('E',.21)
            check('Ground extraction starts',state()=='TAKEDOWN' and not free(),details())
            yield from stage.until(lambda:hp()==0,4.5)
            check('Ground extraction cuts power',prop('LabAlert')=='Offline',details())
        else:
            yield from play_time(2.75)
            check('Expired opening cannot be claimed',not can_finish() and hp()==1 and free(),details())
            yield from tap('E',.06)
            check('Late E ignored',free() and not can_finish(),details())
    yield from reset()
    yield from wear_down()
    yield from counter()
    stage.call('RequestRegionDeath',prop('AttemptId'))
    yield from play_time(.51)
    check('Death clears HP, exposure and counter',hp()==100 and free() and not can_finish()
          and u.GameplayStatics.get_global_time_dilation(stage.w)==1,details())


if __name__=='__main__':
    stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabVitalityPIE'
    stage.report['input']='UE input events and fixed marks. No GM or health injection.'
    stage.run=run
    stage.start()
