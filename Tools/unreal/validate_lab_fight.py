"""Motion Lab bare hands. Rendered PIE, UE input events, controlled positions."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_motion_lab import stage, check, prop, down, play_time, tap, position, shot, mouse, delta

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabFightPIE'
stage.report['input']='UE key edges, Mouse2D and controlled positions in Lvl_3C_Test'
RMB,LMB='RightMouseButton','LeftMouseButton'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    pawn,pc=stage.p,stage.pc
    lens=pawn.get_component_by_class(u.CameraComponent)
    arms=pawn.get_component_by_class(u.PoseableMeshComponent)
    base=sentry().get_actor_location()
    rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
    set_rate=lambda value:u.GameplayStatics.set_global_time_dilation(stage.w,value)
    real=lambda:u.GameplayStatics.get_real_time_seconds(stage.w)
    stance=lambda:prop('LabStance')
    prompt=lambda:prop('PromptText')
    falling=lambda:sentry().skeletal_mesh_component.is_simulating_physics('pelvis')
    gap=lambda:pawn.get_actor_location().x-base.x
    free=lambda:pc.get_view_target()==pawn and not pc.is_look_input_ignored() and not pc.is_move_input_ignored()

    def report():
        return [stance(),prompt(),round(rate(),3),round(gap(),1),round(lens.field_of_view,2)]

    def wrist(side):
        point=arms.get_bone_location_by_name('hand_'+side,u.BoneSpaces.WORLD_SPACE)-lens.get_world_location()
        view=pc.get_control_rotation()
        return [round(point.dot(v),2) for v in (view.get_forward_vector(),view.get_right_vector(),view.get_up_vector())]

    def reset():
        down(LMB,False)
        down(RMB,False)
        yield from tap('BackSpace',.34)
        check('Clean retry',free() and not falling() and abs(rate()-1)<.001 and stance()=='STAND'
              and abs(lens.field_of_view-95)<.2,report())

    def approach(distance=112):
        stage.pos(base.x+distance,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:'Right punch' in prompt(),1)

    def timed(side='Right'):
        yield from approach()
        if side=='Left':
            down(RMB,True)
            yield from play_time(.65)
            check('Early guard blocks first punch',stance()=='BLOCK' and rate()==1 and abs(gap()-112)<2,report())
            down(RMB,False)
            yield from stage.until(lambda:'Left punch' in prompt(),1)
        yield from play_time(.445)
        down(RMB,True)
        yield from play_time(.05)
        down(RMB,False)
        yield from stage.until(lambda:stance()=='PERFECT' or gap()>122,.30)
        check(side+' tap opens counter',stance()=='PERFECT' and .19<rate()<.21 and abs(gap()-112)<2
              and side+' hook' in prompt() and free(),report())

    # No sentry in reach. Right mouse still raises both hands and changes no world time.
    down(RMB,True)
    yield from play_time(.3)
    check('Unarmed guard raises both fists',stance()=='GUARD' and rate()==1
          and min(wrist(s)[2] for s in 'lr')>-14,
          [wrist('l'),wrist('r')])
    yield from shot('guard')
    down(RMB,False)
    yield from play_time(.3)
    check('Release lowers both hands',stance()=='STAND' and max(wrist(s)[2] for s in 'lr')<-19,report())

    for side in ('Right','Left'):
        yield from timed(side)
        name=side.lower()
        hand,other=('r','l') if side=='Right' else ('l','r')
        def reach(s):
            return sentry().skeletal_mesh_component.get_socket_location('hand_'+s).x-base.x
        check(side+' fist actually leads',reach(hand)>reach(other)+30,[reach(hand),reach(other)])
        yield from shot('parry-'+name)
        down(LMB,True)
        yield from play_time(.05)
        down(LMB,False)
        check(side+' input restores speed and starts hook',stance()==side[0]+' HOOK' and rate()==1
              and not falling() and free(),report())
        set_rate(.12)
        try:
            yield from play_time(.095)
            check(side+' hook moves around guard',wrist(hand)[0]>wrist(other)[0]+3,
                  [wrist(hand),wrist(other)])
            yield from shot('hook-'+name)
            yield from stage.until(falling,.14)
            check(side+' contact reaches centre',abs(wrist(hand)[1])<14 and wrist(hand)[2]>-6,[wrist(hand),wrist(other)])
            yield from shot('impact-'+name)
        finally:
            set_rate(1)
        yield from play_time(.72)
        check(side+' counter drops guard and recovers',falling() and free() and stance()=='STAND'
              and abs(lens.field_of_view-95)<.2,report())
        yield from reset()

    down(RMB,True)
    yield from approach()
    yield from play_time(1.56)
    check('Hold blocks both without free parry',stance()=='BLOCK' and abs(gap()-112)<2
          and rate()==1 and not falling(),report())
    yield from reset()
    yield from approach()
    yield from tap(RMB,.56)
    check('An early tap released before contact misses',gap()>124 and rate()==1,report())
    yield from reset()
    down(LMB,True)
    yield from timed()
    start=real()
    yield from stage.until(lambda:rate()>.99,1)
    check('Held attack cannot consume counter, window expires',.49<real()-start<.91
          and not falling() and free(),[real()-start,report()])
    yield from reset()

    # Acquire gently in front of the sentry. Keep the body at the edge of the attack radius.
    stage.pos(base.x+136,base.y)
    pc.set_control_rotation(u.Rotator(yaw=165,pitch=-8))
    first=pc.get_control_rotation()
    yield from play_time(.27)
    drift=delta(first,pc.get_control_rotation())[0]
    check('Facing assist is limited and never moves the body',1<drift<8 and abs(gap()-136)<1 and free(),drift)
    mouse(115,0)
    try:
        for _ in range(4):
            yield 0
    finally:
        down('Mouse2D',False)
    yield from play_time(.1)
    released=pc.get_control_rotation()
    yield from play_time(.45)
    check('Broad mouse turn breaks assist without pullback',abs(delta(first,released)[0])>55
          and max(map(abs,delta(released,pc.get_control_rotation())))<.2 and free(),
          [delta(first,released),delta(released,pc.get_control_rotation())])
    yield from reset()

    yield from timed()
    pc.set_control_rotation(u.Rotator(yaw=85))
    yield from tap(LMB,.2)
    check('Turning away breaks slow motion and counter',abs(rate()-1)<.001 and free() and not falling(),report())
    yield from reset()
    yield from timed()
    yield from tap('Two',.32)
    check('Gear change restores speed',prop('LabTool')==2 and rate()==1 and not falling(),report())
    yield from reset()
    yield from timed()
    sentry().destroy_actor()
    yield from play_time(.25)
    check('Target loss releases time and input',rate()==1 and free() and stance()=='STAND',report())
    yield from reset()
    yield from timed()
    attempt=prop('AttemptId')
    stage.call('RequestRegionDeath',attempt)
    yield from play_time(.4)
    check('Death during slow motion',prop('AttemptId')==attempt+1 and free() and not falling() and rate()==1,report())
    yield from timed()
    down(LMB,True)
    yield from play_time(.055)
    down(LMB,False)
    yield from reset()
    yield from play_time(.54)
    check('No late counter on new guard',not falling() and free() and rate()==1,report())
    yield from timed()
    yield from reset()

    # Walking into a guarded attack must stop at the torso, not ride the swinging arm.
    yield from approach()
    down(RMB,True)
    down('W',True)
    try:
        yield from play_time(.38)
        near=gap()
        yield from play_time(.32)
        check('Standing guard has solid body and stable reach',62<near<92 and abs(gap()-near)<2
              and stance()=='BLOCK',[near,report()])
    finally:
        down('W',False)
        down(RMB,False)
    yield from reset()
    # Close contact and leaving reach after a perfect block.
    yield from approach(83)
    yield from play_time(.445)
    down(RMB,True)
    yield from stage.until(lambda:stance()=='PERFECT' or gap()>123,.38)
    down(RMB,False)
    check('Close parry works',stance()=='PERFECT',report())
    yield from shot('close')
    stage.pos(base.x+182,base.y)
    yield from tap(LMB,.24)
    check('Out of reach cancels counter',free() and rate()==1 and not falling(),report())
    yield from reset()
    yield from timed()
    down(LMB,True)
    yield from play_time(.06)
    down(LMB,False)
    shutter=prop('TutorialGate')
    saved=shutter.get_actor_transform()
    try:
        shutter.set_actor_location(base+u.Vector(60,0,195),False,True)
        yield from play_time(.35)
        check('Cover cancels hook before contact',free() and not falling() and rate()==1,report())
    finally:
        shutter.set_actor_transform(saved,False,True)
    yield from reset()

    # Looking away or holding a blade cannot turn RMB into an unarmed block.
    for armed in (False,True):
        if armed:
            yield from tap('Two',.45)
        stage.pos(base.x+112,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180 if armed else 0,pitch=-10))
        down(RMB,True)
        try:
            yield from play_time(.75)
            check('Blade remains aim' if armed else 'Cannot block behind the player',
                  gap()>125 and rate()==1 and not falling() and (not armed or lens.field_of_view<84),report())
        finally:
            down(RMB,False)
        yield from reset()

    # An input outside the final window must not become a parry even when held through contact.
    yield from approach()
    yield from play_time(.275)
    down(RMB,True)
    try:
        yield from play_time(.36)
        check('Press before window gives ordinary block',stance()=='BLOCK' and rate()==1
              and abs(gap()-112)<2,report())
    finally:
        down(RMB,False)
    yield from reset()
    yield from timed()
    start=real()
    down('Tab',True)
    try:
        yield from stage.until(pc.is_look_input_ignored,.35)
        check('Wheel cancels counter before timeout',rate()==1 and not falling() and real()-start<.42,
              [real()-start,report()])
    finally:
        down('Tab',False)
    yield from reset()
    set_rate(.6)
    try:
        yield from approach()
        yield from play_time(.445)
        down(RMB,True)
        yield from stage.until(lambda:stance()=='PERFECT',.32)
        down(RMB,False)
        check('Slow motion scales existing time',abs(rate()-.12)<.001,report())
        yield from tap('BackSpace',.28)
        check('Restore pre-existing rate',abs(rate()-.6)<.001 and free(),report())
    finally:
        down(RMB,False)
        set_rate(1)
    yield from timed()
    stage.d.destroy_actor()
    yield from play_time(.13)
    check('Removing director restores world time',rate()==1,rate())


if __name__=='__main__':
    stage.run=run
    stage.start()
