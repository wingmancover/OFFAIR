"""Single-guard combat cues, genuine UE key edges and optional camera follow."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage,check,prop,down,tap,play_time,action_frame,throw_for_fists

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabFocusPIE'
stage.report['input']='One adaptive sentry. Controlled locations, key edges and attack weights.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pc=stage.pc
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    tactic=lambda:prop('LabTactic')
    mode=lambda:prop('LabStance')
    hint=lambda:prop('PromptText')
    hp=lambda:prop('Health')
    here=lambda:sentry().get_actor_location()
    yaw=lambda:pc.get_control_rotation().yaw
    error=lambda target:abs((yaw()-target+180)%360-180)
    view=lambda angle:pc.set_control_rotation(u.Rotator(yaw=angle,pitch=-10))
    def info():
        return [round(yaw(),2),tactic(),hint(),mode(),hp()]
    def weights(colour):
        stage.d.set_editor_property('LabAttackWeights',u.Vector(
            int(colour=='plain'),int(colour=='blue'),int(colour=='red')))
    check('Automatic selection',prop('LabAttackDrill')==0 and prop('LabAttackWeights').length()==0)
    yield from tap('BackSpace',.25)
    base=here()

    def reset(colour,angle=180,fists=False):
        weights(colour)
        yield from tap('BackSpace',.25)
        if fists:
            yield from throw_for_fists()
        sentry().set_actor_location_and_rotation(base,u.Rotator(yaw=-90),False,True)
        stage.pos(base.x+112,base.y)
        view(angle)
        yield from stage.until(lambda:tactic()=='Watch',1.8)

    def attack():
        yield from stage.until(lambda:tactic()=='Attack' and ' punch' in hint(),3)
        text=hint()
        label='red' if 'RED' in text else 'blue' if 'BLUE' in text else 'plain'
        names={'plain':'Quick punch','red':'Heavy punch','blue':'Backfist punch'}
        check('Move and colour match',text.startswith(names[label]),info())
        return label

    yield from tap('MiddleMouseButton',.02)
    yield from reset('red',164)
    yield from play_time(.18)
    check('No steering on entering combat',error(164)<.1,info())
    yield from tap('MiddleMouseButton',.18)
    check('Middle click follows the chest',error(180)<1 and not pc.is_look_input_ignored(),info())
    stage.pos(base.x+112,base.y+26)
    yield from play_time(.18)
    check('Tracks lateral displacement',error(193)<1,info())
    yield from action_frame('manual-lock')
    yield from tap('MiddleMouseButton',.03)
    view(170)
    yield from play_time(.16)
    check('Second press leaves full manual yaw',error(170)<.1,info())

    yield from reset('blue',157)
    yield from tap('MiddleMouseButton',.19)
    check('Lock reacquired explicitly',error(180)<1,info())
    wall=prop('TutorialGate')
    saved=wall.get_actor_transform()
    try:
        wall.set_actor_location(base+u.Vector(56,0,196),False,True)
        yield from play_time(.12)
        view(165)
        yield from play_time(.1)
        check('Cover cancels follow',error(165)<.1,info())
    finally:
        wall.set_actor_transform(saved,False,True)
    yield from play_time(.24)
    check('No relock after cover',error(165)<.1,info())

    for fists in (False,True):
        yield from reset('plain',150,fists)
        check('Plain jab', (yield from attack())=='plain',info())
        yield from play_time(.24)
        view(180)
        yield from tap('RightMouseButton' if fists else 'F',.03)
        yield from stage.until(lambda:mode()=='DEFLECT',.3)
        check('Quick turn allows deflection without time dilation',hp()==100 and rate()==1,info())

    for colour,angle in (('red',216),('blue',144)):
        yield from reset(colour,angle)
        check('Forced '+colour,(yield from attack())==colour,info())
        yield from play_time(.68 if colour=='red' else .54)
        yield from action_frame(colour+'-side')
        check('Cues alone do not steer',error(angle)<.1,info())
        view(180)
        if colour=='red':
            yield from stage.until(lambda:'Parry now' in hint(),.23)
            yield from tap('F',.02)
            yield from stage.until(lambda:mode()=='PERFECT',.23)
            check('Red timing still slows the duel',hp()==100 and rate()==.25,info())
        else:
            down('F',True)
            try:
                yield from stage.until(lambda:mode()=='BLOCK',.38)
                check('Blue can be blocked without parry',hp()==100 and rate()==1,info())
            finally:
                down('F',False)

    yield from reset('plain')
    yield from tap('MiddleMouseButton',.1)
    down('F',True)
    try:
        for expected,following in (('plain','blue'),('blue','plain')):
            check('Blocking '+expected,(yield from attack())==expected,info())
            weights(following)
            yield from stage.until(lambda:mode()=='BLOCK',1)
            check('Clean ordinary block',hp()==100 and rate()==1,info())
            yield from stage.until(lambda:tactic()!='Attack',1)
    finally:
        down('F',False)
    check('Pressure forces red even on release',(yield from attack())=='red',info())
    yield from stage.until(lambda:'Parry now' in hint(),1)
    yield from tap('F',.02)
    yield from stage.until(lambda:mode()=='PERFECT',.25)
    check('Pressure breaker is parryable',hp()==100 and rate()==.25,info())

    # A real automatic exchange with no blocks or hits. Retreat after each
    # commitment without leaving the duel, then re-enter striking range.
    yield from reset('auto',168)
    yield from play_time(.12)
    check('No follow survives restart',error(168)<.1,info())
    view(180)
    observed=[]
    for n in range(6):
        label=yield from attack()
        observed.append(label)
        stage.pos(here().x+238,here().y)
        yield from stage.until(lambda:tactic()=='Recover',2)
        check('No contact, pressure or slow motion',hp()==100 and rate()==1,info())
        stage.pos(here().x+112,here().y)
        view(180)
    check('Red appears even at zero pressure','red' in observed,observed)
    check('No back-to-back identical specials',all(a!=b or a=='plain'
          for a,b in zip(observed,observed[1:])),observed)


if __name__=='__main__':
    stage.run=run
    stage.start()
