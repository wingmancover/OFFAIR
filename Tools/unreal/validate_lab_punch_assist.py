"""Ground punch approach, contact audio and cancellation. PIE only."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import stage, prop, check, down, tap, play_time
from validate_lab_dummy import bags
from validate_lab_squad import guards

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabAssistPIE'
stage.report['input']='PIE input events, fixed marks and guard drill. No GM or physical mouse.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_Melee_Arena')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    yield from play_time(.3)
    pc=stage.pc
    here=stage.p.get_actor_location
    yaw=lambda:pc.get_control_rotation().yaw
    free=lambda:not pc.is_look_input_ignored() and not pc.is_move_input_ignored()
    for group in ('Jab', 'Hook', 'Heavy', 'Body', 'Block', 'Sleeve', 'Skid'):
        lengths=[]
        for variant in 'ABC':
            sound=u.load_asset('/Game/OFFAIR/MotionLab/S_LabBox'+group+variant)
            lengths.append(round(sound.duration,3) if isinstance(sound,u.SoundWave) else 0)
        check('Loaded three '+group,all(.07<d<.30 for d in lengths),lengths)
    bag,=bags()
    start=bag.get_actor_location()
    flash=bag.get_component_by_class(u.PointLightComponent)
    def mark(gap,angle=90):
        yield from play_time(.75)
        stage.pos(start.x,start.y-gap)
        pc.set_control_rotation(u.Rotator(yaw=angle,pitch=-9))
        yield from play_time(.16)
    def sample():
        return [round(here().y,2),round(yaw(),2),prop('LabStance'),round(flash.intensity,2)]
    yield from mark(231,69)
    before=here()
    down('LeftMouseButton',True)
    try:
        yield from play_time(.06)
        check('No auto step while held',(here()-before).length()<1 and abs(yaw()-69)<1,sample())
    finally:
        down('LeftMouseButton',False)
    frames=[]
    for i in range(12):
        yield 0
        frames.append(sample())
    moved=here().y-before.y
    check('Short swept step connects beyond old reach',65<moved<69 and max(s[3] for s in frames)>0
          and len(set(s[0] for s in frames))>2,frames)
    check('Limited yaw with free aim',76<yaw()<79 and free(),sample())
    end=here()
    pc.set_control_rotation(u.Rotator(yaw=-40))
    yield from play_time(.23)
    check('No tether after contact',(here()-end).length()<1 and abs(yaw()+40)<1,sample())
    for gap,angle,label in ((256,90,'Too far'),(218,48,'Outside cone'),(110,90,'Close range')):
        yield from mark(gap,angle)
        before=here()
        yield from tap('LeftMouseButton',.075)
        check(label+' stays put',(here()-before).length()<1 and abs(yaw()-angle)<1 and
              (flash.intensity>0)==(gap==110),sample())
    yield from mark(226)
    before=here()
    down('LeftMouseButton',True)
    try:
        yield from play_time(.52)
        check('Charged in place',(here()-before).length()<1 and prop('LabStance')=='CHARGED',sample())
    finally:
        down('LeftMouseButton',False)
    yield from play_time(.19)
    check('Heavy closes once',65<here().y-before.y<69 and flash.intensity>0,sample())
    yield from mark(226)
    before=here()
    down('S',True)
    try:
        yield from tap('LeftMouseButton',.13)
        check('Backing away overrides step',here().y<before.y and flash.intensity==0,sample())
    finally:
        down('S',False)
    yield from mark(230,80)
    yield from tap('LeftMouseButton',0)
    pc.set_control_rotation(u.Rotator(yaw=-70))
    yield from play_time(.2)
    check('Turn away cancels step',abs(yaw()+70)<1 and flash.intensity==0 and here().y<start.y-194,sample())
    yield from mark(226)
    yield from tap('LeftMouseButton',0)
    yield from tap('BackSpace',.22)
    check('Reset clears step',free() and abs(here().y)<1 and abs(yaw())<1,sample())

    # No new collision fixtures. Put the only aligned guard outside the existing ropes.
    stage.d.set_editor_property('LabAttackDrill',1)
    stage.pos(400,525)
    yield from play_time(.2)
    team=guards()
    def place(y):
        for i,actor in enumerate(team):
            pos=u.Vector(400,y,0) if i==0 else u.Vector(850,-420+180*i,0)
            actor.set_actor_location_and_rotation(pos,u.Rotator(yaw=180),False,True)
        pc.set_control_rotation(u.Rotator(yaw=90,pitch=-8))
    place(747)
    before=here()
    yield from tap('LeftMouseButton',.17)
    check('Ring wall blocks step and hit',(here()-before).length()<1 and prop('LabSentryHealth')==100,
          [str(before),str(here()),prop('LabSentryHealth')])
    yield from play_time(.54)
    stage.pos(400,0)
    place(225)
    yield from play_time(.035)
    before=here()
    yield from tap('LeftMouseButton',.16)
    check('Live target takes one jab in a five-guard ring',here().y>before.y+24 and
          prop('LabSentryHealth')==86 and free(),[str(here()),prop('LabSentryHealth'),prop('LabStance')])

    yield from tap('BackSpace',.22)
    stage.pos(400,0)
    team=guards()
    place(225)
    yield from play_time(.1)
    yield from tap('MiddleMouseButton',.02)
    check('Locked on the front guard',pc.is_look_input_ignored() and abs(yaw()-90)<2,yaw())
    # The lead can close most of the 225 cm gap while the lock settles.
    # Hold the starting mark through wind-up so this probe measures our step.
    before=here()
    down('LeftMouseButton',True)
    try:
        for _ in range(5):
            team[0].set_actor_location(u.Vector(400,225,0),False,True)
            yield 0
    finally:
        down('LeftMouseButton',False)
    gap=(team[0].get_actor_location()-here()).y
    check('Locked release starts beyond reach',210<gap<230,gap)
    down('MouseScrollDown',True)
    yield 0
    down('MouseScrollDown',False)
    yield 0
    check('No retarget during lunge',abs(yaw()-90)<2,yaw())
    yield from play_time(.08)
    step=here()-before
    check('Step follows original target through contact',step.y>24 and abs(step.x)<3
          and pc.is_look_input_ignored(),[str(step),yaw()])
    yield from play_time(.43)
    check('Wheel takes effect after contact',pc.is_look_input_ignored() and abs(yaw()-90)>15,yaw())


if __name__=='__main__':
    stage.run=run
    stage.start()
