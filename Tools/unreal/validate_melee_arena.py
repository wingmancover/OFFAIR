"""Isolated 5-on-1 ring. Rendered PIE, input edges, controlled facing and finish marks."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_motion_lab import stage,prop,check,tap,down,play_time,shot
from validate_lab_squad import guards

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/MeleeArenaPIE'
stage.report['input']='UE input events. Natural entrance, then controlled punch, rear approach and reset.'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_Melee_Arena')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    p=stage.p
    now=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    roles=lambda:tuple(int(v.split('=')[1]) for v in prop('LabFormation').split())
    attempt=lambda:prop('AttemptId')
    here=lambda:p.get_actor_location()
    status=lambda:[prop(n) for n in ('LabAlert','LabTactic','LabDetection','LabFormation','Health','LabStance')]
    check('Initialized isolated ring',prop('Initialized') and prop('MotionLab') and
          'OFFAIR_MELEE_ARENA' in stage.d.tags,[prop('FailureText'),status()])
    check('Only five guards, no course or weapons',len(guards())==len(prop('GuardSpawnPoints'))==5 and
          prop('LabDamageEnabled') and prop('Health')==100 and not prop('LabDrones') and not prop('HasGun') and prop('LabTool')==1,status())
    marks=[a.get_actor_location() for a in prop('GuardSpawnPoints')]
    def at_posts():
        return [min(guards(),key=lambda g:(g.get_actor_location()-mark).length()) for mark in marks]
    team=at_posts()
    yield from play_time(.45)
    check('Stay on marks until player crosses',here().x<0 and roles()==(-1,-1,-1) and
          all((g.get_actor_location()-m).length()<1 for g,m in zip(team,marks)),status())
    yield from shot('entry')
    before=attempt()
    down('W',True)
    try:
        yield from stage.until(lambda:here().x>=0,1.6)
        t=now()
        yield from stage.until(lambda:roles()[0]>=0,.12)
        check('Immediate battle without detection buildup',prop('LabAlert')=='Chase' and
              prop('LabDetection')==0 and now()-t<.08,[round(now()-t,3),status()])
    finally:
        down('W',False)
    yield from play_time(.28)
    moved=[round((g.get_actor_location()-m).length()) for g,m in zip(team,marks)]
    # A proactive brace is a legitimate opening. Nobody else may rush in.
    check('Only the lead closes or braces immediately',
          all(d<=2 for i,d in enumerate(moved) if i!=roles()[0]) and
          (moved[roles()[0]]>2 or prop('LabTactic')=='Brace'),[moved,status()])
    yield from shot('first-exchange')
    # Keep a single squad alive for the long rotation and respawn measurements.
    stage.d.set_editor_property('LabDamageEnabled',False)
    leads=[]
    hits=[]
    min_gap=999
    pressure=[]
    pairs=[]
    last_hit=False
    while now()-t<23:
        r=roles()
        assert len(set(r))==3 and min(r)>=0,r
        assert prop('LabAlert')=='Chase' and prop('LabDetection')==0,status()
        if not leads or leads[-1][0]!=r[0]:
            leads.append([r[0],round(now()-t,2)])
        loc=[g.get_actor_location() for g in team]
        ranges=sorted(round(u.Vector(pt.x-here().x,pt.y-here().y,0).length()) for pt in loc)
        pressure.append(ranges)
        if ranges[1]<=225 and ranges[0]<210 and ranges[2]>250:
            pairs.append([round(now()-t,2),ranges[:3]])
        min_gap=min(min_gap,*[(a-b).length() for i,a in enumerate(loc) for b in loc[i+1:]])
        hit=p.get_velocity().length()>155
        if hit and not last_hit: hits.append(round(now()-t,2))
        last_hit=hit
        if len(set(i for i,_ in leads))==5 and len(hits)>=5 and len(pairs)>=6: break
        yield 0
    stage.report.update(leads=leads,contacts=hits)
    yield from shot('formation')
    check('Rotation drill survives repeated hits with test override',len(hits)>=3 and prop('Health')==100 and before==attempt(),[hits,status()])
    check('All five can lead',{i for i,_ in leads}==set(range(5)),leads)
    check('Guard spacing',min_gap>=75,round(min_gap))
    crowded=sum(row[1]<190 for row in pressure)/len(pressure)
    check('No sustained swarm inside punching range',crowded<.06 and min(r[2] for r in pressure)>200,
          [round(crowded,3),[min(r[i] for r in pressure) for i in range(5)]])
    check('Wing occasionally steps up with the lead',6<=len(pairs)<len(pressure)*.48,
          [len(pairs),len(pressure),pairs[:1],pairs[-1:]])
    stage.pos(-155,120)
    yield from play_time(.42)
    check('Retreat across stripe keeps bout live',prop('LabAlert')=='Chase' and roles()[0]>=0,status())
    yield from tap('BackSpace',.24)
    check('Retry removes the old squad',attempt()==before+1 and roles()==(-1,-1,-1)
          and len(guards())==5 and all(not u.SystemLibrary.is_valid(a) for a in team),status())
    # Isolate fist damage from the adaptive opening guard tested above.
    stage.d.set_editor_property('LabAttackDrill',2)
    stage.pos(130,0)
    stage.pc.set_control_rotation(u.Rotator(yaw=0,pitch=-9))
    yield from play_time(.045)
    yield from tap('LeftMouseButton',.12)
    check('Fists hit without equipment',prop('LabSentryHealth')==86 and prop('LabTool')==1 and
          prop('LabDetection')==0,status())
    stage.d.set_editor_property('LabAttackDrill',0)
    yield from tap('BackSpace',.24)
    team=at_posts()
    yield from tap('C',.3)
    crouch_z=here().z
    victim=team[0]
    mark=victim.get_actor_location()
    stage.pos(mark.x+99,mark.y,here().z)
    stage.look(mark+u.Vector(0,0,128))
    yield from play_time(.05)
    check('No delay for crouched player behind guard',prop('LabAlert')=='Chase' and
          'Silent takedown' in prop('PromptText'),[status(),prop('PromptText')])
    yield from tap('F',1.6)
    check('One down and lead replaced',victim.skeletal_mesh_component.is_simulating_physics('pelvis')
          and 0 not in roles() and min(roles())>=1,[status(),roles()])
    yield from play_time(5.7)
    check('No mid-round respawn',victim in guards() and len(guards())==5 and 0 not in roles(),status())
    # Clear the other four at separate marks so fallen bodies stay out of
    # subsequent reach checks. Keep actual input, target selection and finish timers.
    for i,guard in enumerate(team[1:]):
        # Random heavy hits during the respawn wait briefly lock input.
        yield from stage.until(lambda:prop('LabStance')!='STAGGER',1)
        point=u.Vector(820,(i-1.5)*235,1)
        guard.set_actor_location_and_rotation(point,u.Rotator(yaw=90),False,True)
        # A knockback can leave the previous mark mid-air. Place each new
        # mark on the deck at the measured crouched height, then verify the
        # actual grounded pose and prompt before sending F.
        previous_z=here().z
        stage.pos(point.x+99,point.y,crouch_z)
        stage.look(point+u.Vector(0,0,128))
        yield from play_time(.05)
        movement=p.character_movement
        in_air=movement.is_falling()
        if in_air:
            yield from stage.until(lambda:not movement.is_falling(),.28)
        check('Grounded rear prompt '+str(i),p.is_crouched and not movement.is_falling()
              and 'Silent takedown' in prop('PromptText'),
              [previous_z,crouch_z,here().z,in_air,p.is_crouched,movement.is_falling(),status(),prop('PromptText')])
        yield from tap('F',1.6)
        assert guard.skeletal_mesh_component.is_simulating_physics('pelvis'),i
    yield from play_time(.55)
    check('Full clear releases every role',roles()==(-1,-1,-1) and
          all(g.skeletal_mesh_component.is_simulating_physics('pelvis') for g in team),status())
    yield from shot('ring-clear')
    yield from tap('BackSpace',.28)
    check('Fresh five after takedown',len(guards())==5 and roles()==(-1,-1,-1) and here().x<0 and
          all((g.get_actor_location()-m).length()<1 for g,m in zip(at_posts(),marks)),status())

    stage.d.set_editor_property('LabDamageEnabled',True)
    # Force a single move type in this PIE session only. The other four
    # remain live while the player dodges and counters the middle attacker.
    for drill,wait,locked in ((2,.31,False),(6,.42,False),(2,.31,True),(6,.42,True)):
        stage.d.set_editor_property('LabFinishDrill',4 if drill==6 else 1)
        stage.d.set_editor_property('LabAttackDrill',drill)
        yield from tap('BackSpace',.24)
        team=at_posts()
        lead=team[0]
        stage.pos(82,0)
        stage.pc.set_control_rotation(u.Rotator(yaw=0,pitch=-10))
        if locked:
            yield from play_time(.10)
            yield from tap('MiddleMouseButton',wait-.18)
            check('Locked before dodge '+str(drill),stage.pc.is_look_input_ignored(),status())
        else:
            yield from play_time(wait)
            yield from shot('white-tell' if drill==2 else 'red-tell')
        rate=lambda:u.GameplayStatics.get_global_time_dilation(stage.w)
        down('LeftControl',True)
        try:
            yield from stage.until(lambda:prop('LabStance')==('STEP IN' if drill==6 else 'PERFECT'),.25)
        finally:
            down('LeftControl',False)
        if drill==6:
            check('Red needs no follow-up button '+str(locked),rate()==1 and
                  not prop('PromptText') and prop('LabSentryHealth')==100,status())
            yield from stage.until(lambda:prop('LabStance')=='CLASH',.24)
            yield from shot('auto-red')
            yield from stage.until(lambda:not stage.pc.is_move_input_ignored() and
                                   lead.skeletal_mesh_component.is_simulating_physics('pelvis'),2.7)
            fallen=[g for g in team if g.skeletal_mesh_component.is_simulating_physics('pelvis')]
            check('Red auto finish and lock transfer '+str(locked),fallen==[lead] and
                  not stage.pc.is_move_input_ignored() and stage.pc.is_look_input_ignored()==locked,status())
            if locked:
                yield from tap('MiddleMouseButton',.04)
            continue
        check('Ring perfect dodge '+str(drill),prop('LabStance')=='PERFECT' and .19<rate()<.21,status())
        check('Slap offered '+str(drill),'Slap' in prop('PromptText'),prop('PromptText'))
        # Full health E is inert. The slap must stay bound to the attacker.
        stage.look(team[2].get_actor_location()+u.Vector(0,0,136))
        yield from tap('E',.01)
        check('No E at full health '+str(drill),
              prop('LabStance')=='PERFECT' and .19<rate()<.21 and prop('LabSentryHealth')==100,status())
        expected='COUNTER'
        down('LeftMouseButton',True)
        frames=[]
        try:
            for _ in range(16):
                yield 0
                to=here()-lead.get_actor_location()
                to.z=0
                frames.append([prop('LabStance'),round(to.length()),rate(),round(stage.pc.get_control_rotation().yaw,2)])
                if frames[-1][0]==expected:
                    break
        finally:
            down('LeftMouseButton',False)
        gap=here()-lead.get_actor_location()
        gap.z=0
        mark=102
        approach=[row for row in frames if row[0]=='STEP IN']
        check('Short swept entry '+str(drill),4<=len(approach)<=10 and
              all(row[2]==1 for row in approach) and len({row[1] for row in approach})>=4 and
              max(abs(b[1]-a[1]) for a,b in zip(frames,frames[1:]))<38 and
              max(abs((b[3]-a[3]+180)%360-180) for a,b in zip(frames,frames[1:]))<29,frames)
        check('Slap reaches original attacker '+str(drill),prop('LabStance')==expected
              and abs(gap.length()-mark)<2 and gap.dot(lead.get_actor_right_vector())>mark-2,
              [str(gap),status(),frames])
        yield from play_time(.45)
        check('One slap to the original attacker '+str(drill),
              prop('LabSentryHealth')==60 and stage.pc.is_look_input_ignored()==locked
              and not stage.pc.is_move_input_ignored() and rate()==1 and 'Finish' not in prop('PromptText'),status())
        # Leave the other four live. Keep the finishing target in front while
        # testing transfer of the lock, independent of the next approach.
        stage.d.set_editor_property('LabAttackDrill',2)
        yield from play_time(.47)
        for g in team[1:]:
            g.set_actor_location(marks[team.index(g)],False,True)
        point=lead.get_actor_location()
        stage.pos(point.x-112,point.y)
        stage.look(point+u.Vector(0,0,143))
        for hp in (46,28,50):
            yield from tap('LeftMouseButton',.31)
            check('Finish setup '+str((drill,hp)),prop('LabSentryHealth')==hp,status())
        check('E offered at critical HP','Finish' in prop('PromptText'),status())
        if not locked:
            # A closer active guard overlaps the edge of the reticle. E must
            # step to the stunned target, not attempt to grab the other one.
            yield from play_time(.34)
            point=lead.get_actor_location()
            stage.pos(point.x-355,point.y)
            team[1].set_actor_location(point+u.Vector(-225,85,0),False,True)
            stage.look(point+u.Vector(0,24,125))
            yield from play_time(.08)
            check('Distant exposed guard wins over nearby fighter',
                  prop('LabSentryHealth')==50 and 'Step in' in prop('PromptText'),
                  [status(),prop('LabSentryHealth'),prop('PromptText'),str(point),str(here())])
            yield from shot('step-target-in-crowd')
        stage.d.set_editor_property('LabFinishDrill',1)
        finish_path=[]
        down('E',True)
        try:
            for frame in range(36):
                if frame==5: down('E',False)
                yield 0
                if not finish_path or prop('LabStance')!=finish_path[-1][1] or frame in (8,16,35):
                    finish_path.append([frame,prop('LabStance'),round(here().x),prop('LabSentryHealth'),
                                        prop('PromptText'),round((here()-team[1].get_actor_location()).length())])
        finally:
            down('E',False)
        check('E finishes the original target',prop('LabStance')=='TAKEDOWN'
              and stage.pc.is_look_input_ignored() and stage.pc.is_move_input_ignored(),[status(),finish_path])
        yield from shot('white-chain')
        transfer=[]
        end=now()+2.15
        while now()<end:
            if locked and not stage.pc.is_move_input_ignored():
                transfer.append(round(stage.pc.get_control_rotation().yaw,2))
            yield 0
        fallen=[g for g in team if g.skeletal_mesh_component.is_simulating_physics('pelvis')]
        check('Ring counter singles out attacker '+str((drill,locked)),fallen==[lead] and rate()==1 and
              stage.pc.is_look_input_ignored()==locked and not stage.pc.is_move_input_ignored(),
              [status(),[team.index(g) for g in fallen],rate(),stage.pc.is_look_input_ignored(),
               stage.pc.is_move_input_ignored(),transfer[:24]])
        if locked:
            yaw=stage.pc.get_control_rotation().yaw
            errors=[round(abs((u.MathLibrary.find_look_at_rotation(here(),g.get_actor_location()).yaw-yaw+180)%360-180),2)
                    for g in team if g not in fallen]
            steps=[abs((b-a+180)%360-180) for a,b in zip(transfer,transfer[1:])]
            check('Automatic transfer pans smoothly '+str(drill),len(steps)>=8 and
                  sum(d>.3 for d in steps)>=6 and max(steps)<16,transfer[:20])
            check('Finish transfers aim to live opponent '+str(drill),min(errors)<4 and
                  prop('LabSentryHealth')>0,[errors,status()])
            yield from tap('MiddleMouseButton',.04)
            check('Unlock after finish '+str(drill),not stage.pc.is_look_input_ignored(),status())
    stage.d.set_editor_property('LabAttackDrill',6)
    # Reproduce moving behind the lead during a committed red attack. The
    # incoming prompt used to paint over the valid F interaction in this case.
    yield from tap('BackSpace',.24)
    lead=at_posts()[0]
    yield from tap('C',.30)
    stage.pos(112,0,here().z)
    stage.pc.set_control_rotation(u.Rotator(yaw=0,pitch=-9))
    yield from play_time(.36)
    check('Red incoming from the front','Dodge' in prop('PromptText'),[status(),prop('PromptText')])
    mark=lead.get_actor_location()
    stage.pos(mark.x+99,mark.y,here().z)
    stage.look(mark+u.Vector(0,0,128))
    yield from play_time(.06)
    check('Moving behind the punch restores rear prompt','Silent takedown' in prop('PromptText'),
          [status(),prop('PromptText')])
    yield from shot('behind-red')
    # Hold five separate marks so angular order differs from distance order.
    # These are ordinary input pulses: no call into the lock or switch handlers.
    yield from tap('BackSpace',.22)
    team=at_posts()
    stage.pos(300,0)
    stage.pc.set_control_rotation(u.Rotator(yaw=0,pitch=-5))
    # This fixture measures wheel order on a whiff. Keep the centre guard
    # outside punch assist but in lock range. Test real lunges separately.
    points=[(575,0),(692,-131),(602,101),(618,-235),(719,310)]
    def place():
        for actor,(x,y) in zip(team,points):
            actor.set_actor_location(u.Vector(x,y,marks[0].z),False,True)
    def advance(count):
        for _ in range(count):
            place()
            yield 0
    def pulse(key):
        down(key,True)
        try:
            yield from advance(1)
        finally:
            down(key,False)
        yield from advance(1)
    def locked(name,index):
        yaw=stage.pc.get_control_rotation().yaw
        aim=u.MathLibrary.find_look_at_rotation(here(),team[index].get_actor_location()).yaw
        check(name,stage.pc.is_look_input_ignored() and abs((yaw-aim+180)%360-180)<3,[yaw,aim,status()])
    yield from advance(4)
    yield from pulse('MiddleMouseButton')
    yield from advance(3)
    locked('Five positions start at center',0)
    def wheel(key,index,name,frames=14):
        yield from pulse(key)
        yield from advance(frames)
        locked(name,index)
    up,downward='MouseScrollUp','MouseScrollDown'
    yield from wheel(up,1,'Wheel up takes adjacent left, not closest by distance')
    yield from wheel(up,3,'Wheel up again takes far left')
    yield from wheel(up,4,'Wheel up wraps from far left to far right',20)
    yield from wheel(up,2,'Wheel up continues left after wrapping')
    yield from wheel(up,0,'Five upward notches return to center')
    yield from wheel(downward,2,'Wheel down takes adjacent right from center')
    yield from wheel(downward,4,'Wheel down takes far right')
    yield from wheel(downward,3,'Wheel down wraps from far right to far left',20)
    yield from pulse(downward)
    yield from wheel(downward,0,'Five downward notches return to center, last two in quick succession',16)
    yield from pulse('LeftMouseButton')
    yield from pulse('MouseScrollDown')
    locked('Wheel during punch wind-up keeps the original target until contact',0)
    yield from advance(21)
    locked('Wheel down takes adjacent right',2)
    yield from pulse('MouseScrollDown')
    yield from advance(2)
    check('Camera in flight before reversal',19<stage.pc.get_control_rotation().yaw<37,
          stage.pc.get_control_rotation().yaw)
    yield from pulse('MouseScrollUp')
    yield from advance(16)
    locked('Immediate opposite notch cancels an in-flight turn',2)
    points[4]=(226,312)
    yield from advance(3)
    yield from wheel(downward,4,'Clear offscreen guard participates in the wheel cycle',23)
    yield from wheel(up,2,'Opposite scroll returns from offscreen guard',23)
    points[0],points[3],points[4]=(1020,0),(1000,-430),(1000,430)
    yield from advance(3)
    yield from wheel(downward,1,'Skip distant guards and wrap with two eligible opponents',17)
    yield from wheel(downward,2,'Two eligible opponents alternate on repeated down scroll',17)
    points[1]=(1050,-180)
    yield from advance(3)
    yield from wheel(up,2,'Only eligible guard stays locked on wheel up')
    yield from wheel(downward,2,'Only eligible guard stays locked on wheel down')
    points[1]=(692,-131)
    yield from advance(3)
    yield from pulse(up)
    yield from tap('BackSpace',.22)
    check('Reset during turn clears hard lock',not stage.pc.is_look_input_ignored(),status())
    stage.d.set_editor_property('LabAttackDrill',0)
    check('Retry retains normal player damage',prop('LabDamageEnabled') and prop('Health')==100,status())
    # Take actual strikes with the map defaults, with no damage calls or GM tools.
    team=at_posts()
    spawn=here()
    life,deaths=attempt(),prop('DeathCount')
    stage.pos(100,0)
    yield from stage.until(lambda:roles()[0]>=0,.4)
    yield from tap('MiddleMouseButton',.06)
    check('Hard lock before taking damage',stage.pc.is_look_input_ignored(),status())
    hp=[prop('Health')]
    end=now()+24
    while attempt()==life and now()<end:
        value=prop('Health')
        if value!=hp[-1]:
            assert hp[-1]-value in (18,28),hp+[value]
            hp.append(value)
            if len(hp)==2: yield from shot('health-hit')
            if value<=30<hp[-2]: yield from shot('health-low')
        yield 0
    yield from play_time(.18)
    check('Enemy strikes drain full health through critical',hp[0]==100 and 0<hp[-1]<=28,hp)
    check('Lethal strike resets the ring once',attempt()==life+1 and prop('DeathCount')==deaths+1
          and prop('Health')==100 and prop('LabDamageEnabled') and here().x<0 and roles()==(-1,-1,-1)
          and not stage.pc.is_move_input_ignored() and not stage.pc.is_look_input_ignored()
          and len(guards())==5 and all(not u.SystemLibrary.is_valid(a) for a in team),[hp,status()])
    check('Last hit carries no knockback across respawn',
          u.Vector(here().x-spawn.x,here().y-spawn.y,0).length()<1 and p.get_velocity().length()<1,
          [str(spawn),str(here()),str(p.get_velocity())])
    yield from shot('health-reset')


if __name__=='__main__':
    stage.run=run
    stage.start()
