"""Single-guard combat cues, genuine UE key edges and optional camera follow."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage,check,prop,down,tap,play_time,action_frame,shot,throw_for_fists,mouse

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
        names={'plain':'Quick punch','red':'Heavy punch','blue':'Drive punch'}
        check('Move and colour match',text.startswith(names[label]),info())
        return label

    yield from tap('MiddleMouseButton',.02)
    yield from reset('red',164)
    yield from play_time(.18)
    check('No steering on entering combat',error(164)<.1,info())
    yield from tap('MiddleMouseButton',.18)
    check('Hard lock owns look only',error(180)<1 and pc.is_look_input_ignored()
          and not pc.is_move_input_ignored(),info())
    def move_mouse():
        try:
            mouse(105,56)
            for _ in range(3):
                yield 0
        finally:
            down('Mouse2D',False)
        yield 0
    pitch=pc.get_control_rotation().pitch
    yield from move_mouse()
    check('Locked mouse cannot rotate either axis',error(180)<1 and
          abs(pc.get_control_rotation().pitch-pitch)<2,info())
    stage.pos(base.x+112,base.y+26)
    yield from play_time(.18)
    check('Tracks lateral displacement',error(193)<1,info())
    yield from action_frame('manual-lock')
    yield from tap('MiddleMouseButton',.03)
    yield from move_mouse()
    check('Second press returns raw look',not pc.is_look_input_ignored() and error(193)>2,info())

    yield from reset('red')
    yield from tap('MiddleMouseButton',.02)
    down('LeftAlt',True)
    try:
        yield from stage.until(lambda:mode()=='STUNNED',1.8)
        check('Heavy breaks guard but not lock',hp()==70 and pc.is_look_input_ignored()
              and pc.is_move_input_ignored(),info())
        yield from move_mouse()
        yield from action_frame('guard-broken-locked')
        while mode()=='STUNNED':
            assert pc.is_look_input_ignored() and error(180)<6,info()
            yield 0
    finally:
        down('LeftAlt',False)
    yield from play_time(.14)
    check('Still locked on recovery',pc.is_look_input_ignored() and not pc.is_move_input_ignored()
          and error(180)<1,info())
    yield from tap('MiddleMouseButton',.02)
    check('Releasing after stagger balances both inputs',not pc.is_look_input_ignored()
          and not pc.is_move_input_ignored(),info())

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
        check('Cover cancels follow',not pc.is_look_input_ignored() and error(165)<.1,info())
    finally:
        wall.set_actor_transform(saved,False,True)
    yield from play_time(.24)
    check('No relock after cover',error(165)<.1,info())

    yield from reset('plain')
    yield from attack()
    down('F',True)
    try:
        yield from stage.until(lambda:hp()<100,.7)
        check('F no longer guards',hp()==80 and mode()!='BLOCK',info())
    finally:
        down('F',False)

    for fists in (False,True):
        yield from reset('plain',150,fists)
        check('Plain jab', (yield from attack())=='plain',info())
        yield from play_time(.535)
        view(180)
        yield from tap('RightMouseButton' if fists else 'RightAlt',.03)
        yield from stage.until(lambda:mode()=='PERFECT',.3)
        check('Quick turn allows a timed parry',hp()==100 and rate()==.25,info())

    for colour,angle in (('red',216),('blue',144)):
        yield from reset(colour,angle)
        check('Forced '+colour,(yield from attack())==colour,info())
        yield from play_time(.68 if colour=='red' else .54)
        yield from action_frame(colour+'-side')
        check('Cues alone do not steer',error(angle)<.1,info())
        view(180)
        if colour=='red':
            yield from stage.until(lambda:'Parry now' in hint(),.23)
            yield from tap('LeftAlt',.02)
            yield from stage.until(lambda:mode()=='PERFECT',.23)
            check('Red timing still slows the duel',hp()==100 and rate()==.25,info())
        else:
            down('LeftAlt',True)
            try:
                yield from stage.until(lambda:mode()=='BLOCK',.38)
                check('Blue can be blocked without parry',hp()==100 and rate()==1,info())
            finally:
                down('LeftAlt',False)

    yield from reset('plain')
    yield from tap('MiddleMouseButton',.1)
    down('LeftAlt',True)
    try:
        for expected,following in (('plain','blue'),('blue','plain')):
            check('Blocking '+expected,(yield from attack())==expected,info())
            weights(following)
            yield from stage.until(lambda:mode()=='BLOCK',1)
            check('Clean ordinary block',hp()==100 and rate()==1,info())
            yield from stage.until(lambda:tactic()!='Attack',1)
    finally:
        down('LeftAlt',False)
    check('Pressure forces red even on release',(yield from attack())=='red',info())
    yield from stage.until(lambda:'Parry now' in hint(),1)
    yield from tap('LeftAlt',.02)
    yield from stage.until(lambda:mode()=='PERFECT',.25)
    check('Pressure breaker is parryable',hp()==100 and rate()==.25,info())

    # A single timed plain guard earns the shorter window. Too early is
    # just a block. The jab-straight-hook string stays unlit on all beats.
    real=lambda:u.GameplayStatics.get_real_time_seconds(stage.w)
    yield from reset('plain')
    yield from attack()
    yield from play_time(.225)
    down('LeftAlt',True)
    try:
        yield from stage.until(lambda:mode()=='BLOCK',.5)
        check('Early plain guard has no counter',rate()==1 and hp()==100,info())
    finally:
        down('LeftAlt',False)
    # Fixed 60 Hz. Probe both sides of each window. Measure the actual
    # gap to the impact frame, including dispatch of the injected key.
    # Block earlier beats normally, including both hits before the finisher.
    def start_string(fists=False):
        yield from reset('plain',180,fists)
        yield from attack()
        stage.pos(here().x+236,here().y)
        yield from stage.until(lambda:tactic()=='Recover',1)
        stage.pos(here().x+112,here().y)
        yield from tap('MiddleMouseButton',.01)
        yield from attack()
    moves=('Quick punch','Right punch','Left punch')
    # Sample the guard itself during each wind-up at full speed. Holding
    # block across the entire string must still protect against all three.
    yield from start_string()
    mesh=sentry().get_component_by_class(u.SkeletalMeshComponent)
    clock=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    down('LeftAlt',True)
    try:
        for i,move in enumerate(moves):
            yield from stage.until(lambda:move in hint(),.45)
            start=clock()
            yield from play_time(.27)
            pose=mesh.get_position()-i
            check('Loaded before release '+move,.36<pose<.46 and hp()==100 and move in hint(),
                  [pose,info()])
            yield from shot('plain-load-'+str(i+1))
            yield from stage.until(lambda:move not in hint(),.56)
            elapsed=clock()-start
            check('Readable lead '+move,abs(elapsed-(.60,.50,.66)[i])<.045
                  and hp()==100 and mode()=='BLOCK' and rate()==1,[elapsed,info()])
    finally:
        down('LeftAlt',False)

    # Withdraw on the shoulder cue, with no guard at contact. For a follow-up,
    # stay close and block only until the next punch actually starts.
    for i,move in enumerate(moves):
        if i==0:
            yield from reset('plain')
            yield from attack()
        else:
            yield from start_string()
            down('LeftAlt',True)
            try:
                yield from stage.until(lambda:move in hint(),1.8)
            finally:
                down('LeftAlt',False)
        yield from play_time(.27)
        mesh=sentry().get_component_by_class(u.SkeletalMeshComponent)
        check('Backstep starts on load '+move,.36<mesh.get_position()-i<.46
              and hp()==100 and move in hint(),info())
        down('S',True)
        try:
            yield from shot('plain-retreat-'+str(i+1))
            yield from stage.until(lambda:move not in hint(),.55)
            d=here()-stage.p.get_actor_location()
            gap=(d.x*d.x+d.y*d.y)**.5
            check('Backstep avoids '+move,gap>132 and hp()==100 and rate()==1
                  and mode() not in ('BLOCK','DEFLECT','PERFECT'),[gap,info()])
        finally:
            down('S',False)
        yield from stage.until(lambda:tactic()=='Recover',.8)
        check('Whiff ends exchange '+move,hp()==100,info())

    timed_frames=(32,26,33)
    for beat,frames,perfect in ((0,27,False),(0,32,True),(1,22,False),
                                (1,26,True),(2,29,False),(2,33,True)):
        yield from start_string()
        for i,move in enumerate(moves):
            yield from stage.until(lambda:move in hint(),.74)
            check('Plain combination beat '+str(i+1),'RED' not in hint() and 'BLUE' not in hint()
                  and tactic()=='Attack' and pc.is_look_input_ignored(),info())
            if i==beat:
                for _ in range(frames):
                    yield 0
                pressed=u.GameplayStatics.get_time_seconds(stage.w)
                down('LeftAlt',True)
                try:
                    yield from stage.until(lambda:move not in hint() or hp()<100,.28)
                    elapsed=u.GameplayStatics.get_time_seconds(stage.w)-pressed
                    limit=.12 if beat==2 else .06
                    expected=('PERFECT' if beat==2 else 'DEFLECT') if perfect else 'BLOCK'
                    check('Guard timing '+str((beat+1,frames,perfect)),hp()==100 and
                          mode()==expected and rate()==(.25 if expected=='PERFECT' else 1)
                          and (0<elapsed<=limit+2/60 if perfect else elapsed>limit),
                          [round(elapsed,4),info()])
                finally:
                    down('LeftAlt',False)
                if perfect and beat<2:
                    yield from stage.until(lambda:moves[beat+1] in hint(),.32)
                    check('Deflected blow links without slow motion',rate()==1 and hp()==100,info())
                if beat==2 and not perfect:
                    yield from stage.until(lambda:tactic()!='Attack',1)
                    check('Pressure queues red after the whole string',(yield from attack())=='red',info())
                break
            down('LeftAlt',True)
            try:
                yield from stage.until(lambda:move not in hint(),.72)
                check('Earlier beat blocked '+str(i+1),mode()=='BLOCK' and hp()==100 and rate()==1,info())
            finally:
                down('LeftAlt',False)

    # Follow a live unlit chain without teleporting, injecting damage or
    # changing world speed. Read the authored reaction from the guard mesh.
    for fists in (False,True):
        yield from start_string(fists)
        mesh=sentry().get_component_by_class(u.SkeletalMeshComponent)
        key='RightMouseButton' if fists else 'LeftAlt'
        for i,move in enumerate(moves):
            yield from stage.until(lambda:move in hint(),.45)
            for _ in range(timed_frames[i]):
                yield 0
            down(key,True)
            try:
                yield from stage.until(lambda:move not in hint(),.23)
            finally:
                down(key,False)
            check('Clean string '+key+' '+move,hp()==100 and prop('LabSentryHealth')==100 and
                  mode()==('DEFLECT' if i<2 else 'PERFECT') and rate()==(1 if i<2 else .25),info())
            if i<2:
                slot=3+i/3
                yield 0
                initial=mesh.get_position()
                check('Local hold '+move,abs(initial-slot)<.015 and rate()==1,initial)
                yield from play_time(.049)
                later=mesh.get_position()
                check('Hand redirected '+move,slot+.02<later<slot+.27 and
                      rate()==1 and pc.is_look_input_ignored(),[initial,later,info()])
                if not fists:
                    yield from shot('deflect-'+str(i+1))
        yield from tap('LeftMouseButton',1.04)
        check('Only hook unlocks three hits '+key,prop('LabSentryHealth')==60 and
              hp()==100 and rate()==1,info())

    def open_window(colour,fists=False):
        yield from reset(colour,180,fists)
        yield from tap('MiddleMouseButton',.01)
        yield from attack()
        if colour=='blue':
            down('LeftMouseButton',True)
        else:
            # At 60 Hz these inputs are about .04 and .19 s before contact.
            yield from play_time(.535 if colour=='plain' else .69)
            down('LeftAlt',True)
        try:
            yield from stage.until(lambda:mode()=='PERFECT',.35)
        finally:
            down('LeftMouseButton' if colour=='blue' else 'LeftAlt',False)
        check(colour+' opens on one response',rate()==.25 and hp()==100 and
              prop('LabSentryHealth')==(72 if colour=='blue' else 100),info())

    for colour,length in (('plain',.8),('blue',1.2),('red',1.6)):
        yield from open_window(colour)
        start=real()
        yield from stage.until(lambda:rate()==1,.53)
        elapsed=real()-start
        check(colour+' window timeout',abs(elapsed-length)<.065 and
              pc.is_look_input_ignored() and hp()==100,elapsed)
        for fists in (False,True):
            yield from open_window(colour,fists)
            yield from play_time(.04)
            if colour=='blue':
                yield from shot(('fist' if fists else 'knife')+'-clash')
            before=prop('LabSentryHealth')
            down('LeftMouseButton',True)
            try:
                if colour=='red':
                    for step,loss,wait in (('THROW',0,.2),('PIN',0,1.1),('FINISH',40,1.5)):
                        yield from stage.until(lambda:mode()==step,wait)
                        check('red '+step,prop('LabSentryHealth')==before-loss and hp()==100
                              and rate()==1 and pc.is_look_input_ignored(),info())
                else:
                    for n,loss in enumerate((8,16,40)):
                        yield from stage.until(lambda:prop('LabSentryHealth')<=before-loss,.52)
                        expected='L JAB' if n<2 else 'R UPPER' if fists else 'COUNTER CUT'
                        if colour=='blue':
                            expected=('WRIST PULL','KNEE','ELBOW')[n]
                        check(colour+' '+expected+' '+str(n+1),prop('LabSentryHealth')==before-loss
                              and mode()==expected and hp()==100 and rate()==1,[prop('LabSentryHealth'),info()])
                        if colour=='blue':
                            yield from action_frame(('fist' if fists else 'knife')+'-beat-'+str(n+1))
                yield from play_time(.65)
                check('Held input cannot repeat',prop('LabSentryHealth')==before-40,info())
            finally:
                down('LeftMouseButton',False)

    # A real automatic exchange with no blocks or hits. Retreat after each
    # commitment without leaving the duel, then re-enter striking range.
    yield from reset('auto',168)
    yield from play_time(.12)
    check('No follow survives restart',not pc.is_look_input_ignored() and error(168)<.1,info())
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
