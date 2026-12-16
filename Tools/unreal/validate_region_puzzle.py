"""Step 4 PIE regression, real projectiles + runtime input handlers; no OS input.
Rendered offscreen for visual evidence. No GM prerequisites on the normal route.
"""
import json,time,traceback
from pathlib import Path
import unreal as u
OUT=Path(__file__).resolve().parents[2]/'Saved/RegionPuzzle'
L=u.get_editor_subsystem(u.LevelEditorSubsystem); UE=u.get_editor_subsystem(u.UnrealEditorSubsystem)
BASE='/Game/OFFAIR/Region/'
report={'status':'running','checks':[],'captures':[],'input':'Runtime handlers; real projectile collision; no physical keyboard/mouse'}
busy=False;handle=None;wait=0.;started=time.monotonic();d=p=pc=w=None;actors={}
def check(n,v,detail=None):
    report['checks'].append(dict(name=n,passed=bool(v),detail=detail))
    (OUT/'puzzle-progress.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    if not v:raise AssertionError(n+': '+str(detail))
def prop(n):return d.get_editor_property(n)
def call(n,*a):return d.call_method(n,a)
def key(n):call('HandleRegionInput',n)
def pos(x,y,z=100):p.set_actor_location(u.Vector(x,y,z),False,True);p.character_movement.stop_movement_immediately()
def look(a):
    target=a.get_actor_bounds(False)[0] if isinstance(a,u.Actor) else a
    eye=p.get_component_by_class(u.CameraComponent).get_world_location()
    pc.set_control_rotation(u.MathLibrary.find_look_at_rotation(eye,target))
def guards():return [a for a in u.GameplayStatics.get_all_actors_of_class(w,u.load_class(None,BASE+'BP_RegionGuard.BP_RegionGuard_C')) if a.get_editor_property('Current HP')>0]
def freeze(a):
    c=a.get_controller()
    if c:
        c.get_component_by_class(u.BrainComponent).stop_logic('Deterministic aim fixture');c.stop_movement()
    a.call_method('Stop Shooting',());a.character_movement.stop_movement_immediately()
def fire(a):
    look(a);yield .2;call('SetRegionFiring',True);yield .12;call('SetRegionFiring',False);yield .45
def interact(a,xyz):
    pos(*xyz);yield .35;look(a);yield .35;key('E');yield .2

def press_submit():
    pos(6190,3410);yield .25;look(actors['OA_PuzzleSubmitButton']);yield .2
    yield from until(lambda:prop('PromptText')=='[E] Submit pattern',2)
    input_down('E',True);yield .1;input_down('E',False);yield .1
def wait_for_control():
    while prop('Transition') or prop('FirstReturnActive') or prop('GuideShot'):
        yield .05

def confirm_ground_note():
    yield from interact(actors['OA_RedNote'],(600,1800))
    assert prop('RecordsOpen'), 'Ground note should open the reader'
    key('E')

def shot(name):
    yield .8
    yield from capture_frame(name)
def capture_frame(name):
    path=OUT/(name+'.png');path.unlink(missing_ok=True)
    u.SystemLibrary.execute_console_command(w,'HighResShot 1600x900 filename="'+str(path).replace('\\','/')+'"')
    yield from until(path.exists,5);check('Capture '+name,path.exists());report['captures'].append(str(path))
def setup():
    global d,p,pc,w,actors
    w=UE.get_game_world();d=u.GameplayStatics.get_all_actors_of_class(w,u.load_class(None,BASE+'BP_RegionLoopDirector.BP_RegionLoopDirector_C'))[0]
    p=u.GameplayStatics.get_player_character(w,0);pc=u.GameplayStatics.get_player_controller(w,0)
    actors={a.get_actor_label():a for a in u.GameplayStatics.get_all_actors_of_class(w,u.Actor)}
def aim_feed_at(camera,target):
    point = target.get_actor_bounds(False)[0] if isinstance(target, u.Actor) else target
    desired=u.MathLibrary.find_look_at_rotation(camera.get_actor_location(),point)
    r=camera.get_actor_rotation()
    degrees_per_unit = .175 * .90  # The actual mouse path is checked in validate_remote_look.
    call('PanTutorialCamera',(desired.yaw-r.yaw)/degrees_per_unit,(desired.pitch-r.pitch)/degrees_per_unit)
    return desired


def input_down(name,down):
    u.SystemLibrary.execute_console_command(w,'Input.'+('+key ' if down else '-key ')+name,pc)


def until(predicate,seconds=8):
    end=u.GameplayStatics.get_time_seconds(w)+seconds
    while not predicate():
        assert u.GameplayStatics.get_time_seconds(w)<end, 'Timed out waiting for lesson state'
        yield 0


def unlock_lab(verify_timing=False):
    gate=actors['OA_TutorialGate']
    aim_feed_at(actors['OA_C1_Camera'],gate)
    yield from until(lambda:prop('DoorInSight'))
    started_at=u.GameplayStatics.get_time_seconds(w)
    input_down('E',True)
    try:
        if verify_timing:
            for level in (.25,.5,.75):
                yield from until(lambda:prop('DoorCharge')>=level)
                yield from capture_frame('charge-'+str(int(level*100)))
        yield from until(lambda:prop('DoorOpening'))
    finally:
        input_down('E',False)
    if verify_timing:
        duration=u.GameplayStatics.get_time_seconds(w)-started_at
        check('Door takes three seconds of uninterrupted input',2.95<=duration<=3.35,round(duration,3))
    yield from until(lambda:prop('CameraLearned') and not gate.get_actor_enable_collision())


def reach_training_camera(verify_lesson=False):
    retained = prop('CardCollected')
    yield from interact(actors['OA_G2_Weapon'],(1270,1200))
    gs=guards();check('Cyan encounter has two guards',len(gs)==2,
                      {k:prop(k) for k in ('HasGun','LivingGuards','PromptText','FailureText')})
    for a in gs:freeze(a)
    pos(2600,1800)
    if verify_lesson:
        pc.set_control_rotation(u.Rotator(yaw=0,pitch=72));yield .25
        call('SetRegionFiring',True)
        bullet_class=u.load_class(None,BASE+'BP_RegionBullet.BP_RegionBullet_C')
        def fired_round():
            return next((b for b in u.GameplayStatics.get_all_actors_of_class(w,bullet_class) if b.get_instigator()==p),None)
        yield from until(fired_round,3)
        shot_actor=fired_round()
        movement=shot_actor.get_component_by_class(u.ProjectileMovementComponent)
        check('Player shot is fast and gravity-free',
              movement.velocity.length()>30000 and movement.projectile_gravity_scale==0,
              round(movement.velocity.length()))
        call('SetRegionFiring',False);yield .5
        def feedback(material=None):
            return [a for a in u.GameplayStatics.get_all_actors_of_class(w,u.StaticMeshActor)
                    if a.get_owner()==d and (not material or a.static_mesh_component.get_material(0)==material)]
        guard=gs[0];guard.set_actor_location(u.Vector(3250,1800,100),False,True)
        guard.set_actor_rotation(u.Rotator(yaw=180),False)
        look(guard);yield .25
        guard.call_method('Start Shooting',(p,))
        yield from until(lambda:any(not a.get_editor_property('hidden') and a.get_actor_scale3d().x>.5
                             for a in feedback(prop('GuardTracerMaterial'))),5)
        check('Guard fires a separate warm tracer',bool(feedback(prop('GuardTracerMaterial'))))
        guard.call_method('Stop Shooting',())
        yield from capture_frame('incoming-tracer')
        # Move beyond the guards and fire at a known solid shutter. Slow this screenshot
        # only, so the short impact spark survives render readback on slow machines.
        pos(4300,1800);yield .25;look(actors['OA_TutorialGate']);yield .25
        u.GameplayStatics.set_global_time_dilation(w,.35)
        try:
            call('SetRegionFiring',True)
            yield from until(lambda:any(abs(a.get_actor_scale3d().x-.075)<.001
                                 for a in feedback(prop('PlayerTracerMaterial'))),3)
            call('SetRegionFiring',False)
            check('Wall impact makes a spark without a guard hit marker',prop('HitMarkerTime')==0)
            yield from capture_frame('wall-impact')
        finally:
            call('SetRegionFiring',False)
            u.GameplayStatics.set_global_time_dilation(w,1.)
        pos(2600,1800);yield .45
        look(guard);yield .18;call('SetRegionFiring',True)
        yield from until(lambda:prop('HitMarkerTime')>0,3)
        call('SetRegionFiring',False)
        check('Guard marker follows actual health loss',guard.get_editor_property('Current HP')<100)
        yield from capture_frame('confirmed-hit')
        yield .4
    for idx,a in enumerate(gs):
        a.set_actor_location(u.Vector(3100,1800+idx*220,100),False,True)
        for _ in range(6):
            if a.get_editor_property('Current HP')<=0:break
            yield from fire(a)
        check('Actual shots defeat guard '+str(idx),a.get_editor_property('Current HP')<=0)
    yield .3
    card=actors['OA_CameraAccessCard'];cp=card.get_actor_location()
    if retained:
        check('Returning fighter keeps one card',prop('HasAccessCard') and not prop('CardDropped')
              and card.get_editor_property('hidden') and prop('LivingGuards')==0)
    else:
        check('Real clear drops access card',prop('CardDropped') and prop('LivingGuards')==0)
        if verify_lesson:
            pos(cp.x-165,cp.y);yield .4;look(card)
            yield from shot('01-access-badge')
        yield from interact(card,(cp.x-200,cp.y))
        check('Card collected by E',prop('HasAccessCard') and prop('CardCollected'))
    if prop('CameraLessonNarrated'):
        check('Next card leaves the completed tutorial outline off',not prop('CameraOutlineVisible'))
    if verify_lesson:
        check('First card outlines only C1 meshes',prop('CameraOutlineVisible') and
              all(a.static_mesh_component.get_editor_property('render_custom_depth') for a in prop('TrainingCameraParts')) and
              not actors['OA_C2_Housing'].static_mesh_component.get_editor_property('render_custom_depth'))
        pos(4000,2350);yield .35;look(actors['OA_C1_Housing'])
        yield from shot('camera-mount')
    yield from interact(actors['OA_C1_Housing'],(4000,2350))

def teaching(verify_lesson=False):
    yield from reach_training_camera(verify_lesson)
    if verify_lesson:
        yield from lesson_retry_checks()
    yield from unlock_lab(verify_timing=verify_lesson)
    check('Door opens before leaving live feed',prop('RemoteActive') and pc.get_view_target()==actors['OA_C1_Camera'])
    if verify_lesson:
        yield from shot('04-door-open')
    key('Q');yield .2
    check('C1 normal lesson opens D1',prop('CameraLearned') and not actors['OA_TutorialGate'].get_actor_enable_collision())
    if verify_lesson:
        check('Confirmed door ends C1 highlight',not prop('CameraOutlineVisible'))


def lesson_retry_checks():
    gate=actors['OA_TutorialGate'];cam=actors['OA_C1_Camera']
    check('Entering C1 cannot open the door',prop('RemoteActive') and not prop('CameraLearned') and gate.get_actor_enable_collision())
    key('Q');yield .2
    check('Early Q leaves the door closed',not prop('CameraLearned') and not prop('RemoteActive'))
    check('Leaving early restores C1 silhouette',prop('CameraOutlineVisible'))
    yield from interact(actors['OA_C1_Housing'],(4000,2350))
    yield from shot('02-search-feed')
    aim_feed_at(cam,gate);yield from until(lambda:prop('DoorInSight'))
    input_down('E',True)
    yield from until(lambda:prop('DoorCharge')>.14)
    yield from shot('03-hold-ring')
    input_down('E',False)
    yield from until(lambda:prop('DoorCharge')==0)
    check('Releasing E cancels partial charge',not prop('CameraLearned'))
    input_down('E',True);yield from until(lambda:prop('DoorCharge')>.12)
    call('PanTutorialCamera',400.,0.)
    yield from until(lambda:not prop('DoorInSight') and prop('DoorCharge')==0)
    input_down('E',False);yield .25
    check('Looking away cancels partial charge',gate.get_actor_enable_collision() and not prop('CameraLearned'))
def tiles(mask):
    pos(6100,3800)
    for i in range(9):
        if mask&(1<<i):yield from fire(actors['OA_PuzzleTile_%d_%d'%divmod(i,3)])
def run():
    assert L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    for name in ['BP_RegionLoopDirector','BP_RegionHUD','BP_RegionBullet']:
        check(name+' compiles',u.BlueprintEditorLibrary.compile_blueprint(u.load_asset(BASE+name)))
    L.editor_request_begin_play();yield 4;setup()
    check('Puzzle configuration initializes',prop('Initialized') and not prop('FailureText'),prop('FailureText'))
    yield from interact(actors['OA_C2_Housing'],(7100,4100))
    check('No card cannot hack C2',not prop('RemoteActive'))
    yield from interact(actors['OA_PuzzleSubmitButton'],(6150,3370))
    check('No prerequisites cannot submit',prop('PuzzleSubmitCount')==0 and prop('DeathCount')==0)
    yield from confirm_ground_note();yield from wait_for_control()
    check('First memory loop occurred',prop('MemoryExperienced') and prop('DeathCount')==1)
    yield from teaching()
    pos(6000,2900);yield .3
    check('Room host recommends broadcast reference','broadcast' in prop('HostText').lower())
    pos(6100,4000);look(actors['OA_FalsePatternFrame']);yield from shot('puzzle-broadcast')
    yield from tiles(1)
    check('Real bullet toggles top-left on',prop('PuzzleMask')==1,prop('PuzzleMask'))
    check('Hit changes only the shot tile to the filled face',
          [t.static_mesh_component.get_material(0) for t in prop('PuzzleTiles')]==
          [prop('PuzzleOnMaterial')]+[prop('PuzzleOffMaterial')]*8)
    yield from tiles(1)
    check('Second bullet toggles same tile off',prop('PuzzleMask')==0,prop('PuzzleMask'))
    yield from tiles(16)
    pos(6200,3400);yield .3
    clear,submit=(actors['OA_Puzzle'+s+'Button'] for s in ('Clear','Submit'))
    for button,hint in [(submit,'[E] Submit pattern'),(clear,'[E] Clear board')]:
        look(button);yield .2
        check('Independent prompt '+hint,prop('PromptText')==hint,prop('PromptText'))
    yield from shot('puzzle-console')
    yield from fire(submit)
    check('Shooting submit never operates the console',prop('PuzzleMask')==16 and prop('PuzzleSubmitCount')==0)
    look((clear.get_actor_location()+submit.get_actor_location())*.5);yield .2
    input_down('E',True);yield .1;input_down('E',False);yield .15
    check('Pressing E in the gap is inert',not prop('PromptText') and prop('PuzzleMask')==16 and prop('PuzzleSubmitCount')==0)
    look(clear);yield .2;input_down('E',True);yield .1;input_down('E',False);yield .2
    check('Clear is safe and empties board',prop('PuzzleMask')==0 and prop('DeathCount')==1)
    # Deliberate repeated callback fixture; actual shot-to-tile behavior is checked above.
    duplicate=u.OffairScriptTestLibrary.spawn_test_actor(w,u.TargetPoint)
    check('Register fixture with current player',call('RegisterTutorialProjectile',duplicate,p))
    hit=u.HitResult();target_tile=actors['OA_PuzzleTile_1_1']
    call('OnPuzzleProjectileHit',duplicate,target_tile,u.Vector(),hit)
    call('OnPuzzleProjectileHit',duplicate,target_tile,u.Vector(),hit)
    check('Duplicate hit toggles only once',prop('PuzzleMask')==16)
    yield from interact(actors['OA_PuzzleClearButton'],(6150,3430))
    yield from tiles(151);check('Actual shots reproduce false T',prop('PuzzleMask')==151,prop('PuzzleMask'))
    pos(6100,3800);look(actors['OA_PuzzlePanelFrame']);yield from shot('puzzle-false-input')
    count=prop('PuzzleSubmitCount');attempt=prop('AttemptId')
    yield from press_submit()
    check('Wrong submit locks with explicit feedback',prop('PuzzleSubmitting') and pc.is_move_input_ignored(),
          [prop('PromptText'),prop('PuzzleSubmitCount'),prop('PuzzleStatus'),prop('AttemptId'),str(p.get_actor_location())])
    key('E');key('Q');key('R');call('SetRegionFiring',True)
    check('Repeated input cannot cancel lethal result',prop('PuzzleSubmitting') and prop('PuzzleSubmitCount')==count+1 and pc.is_move_input_ignored())
    yield 3
    check('Wrong answer causes exactly one loop to A',prop('AttemptId')==attempt+1 and prop('DeathCount')==2 and p.get_actor_location().x<600)
    check('Puzzle death restores room and retains card',prop('PuzzleMask')==0 and not prop('HasGun') and prop('HasAccessCard') and not prop('CameraLearned') and not prop('PuzzleSolved') and actors['OA_RegionExitGate'].get_actor_enable_collision())
    check('Failure remembered separately from current observation',prop('MemoryExperienced') and prop('PuzzleFailedBefore') and not prop('PatternObserved'))
    check('All tile materials reset to off',all(a.static_mesh_component.get_material(0)==prop('PuzzleOffMaterial') for a in prop('PuzzleTiles')))
    check('C2 initial orientation restored',abs(actors['OA_C2_Camera'].get_actor_rotation().yaw-20)<.1)
    yield 3.5
    check('No delayed second death',prop('AttemptId')==attempt+1)
    yield from wait_for_control()
    yield from teaching()
    # Stay on the Lab floor. X=5000 was outside the west wall and could
    # trigger a fall reset during a slow frame, invalidating the next check.
    yield from interact(actors['OA_C2_Housing'],(5350,4250))
    check('C2 out of range rejected',not prop('RemoteActive') and prop('CameraLearned')
          and prop('Transition')==0 and prop('AttemptId')==attempt+1
          and (p.get_actor_location()-actors['OA_C2_Housing'].get_actor_location()).length()>2000)
    blocker=u.OffairScriptTestLibrary.spawn_test_actor(w,u.StaticMeshActor)
    blocker.static_mesh_component.set_mobility(u.ComponentMobility.MOVABLE)
    blocker.static_mesh_component.set_static_mesh(u.load_asset('/Engine/BasicShapes/Cube'))
    blocker.set_actor_scale3d(u.Vector(.5,5,6));blocker.set_actor_location(u.Vector(7250,4200,250),False,True)
    yield from interact(actors['OA_C2_Housing'],(7100,4100))
    check('C2 occlusion rejected',not prop('RemoteActive'));blocker.destroy_actor()
    # Wait for the obstruction to leave the physics scene before pressing E.
    yield .2
    pos(7100,4100);yield .35
    look(actors['OA_C2_Housing'])
    yield .35
    check('C2 is selectable after obstruction removal','Hack Signal Lab' in prop('PromptText'),
          dict(location=str(p.get_actor_location()),prompt=prop('PromptText'),camera=prop('RemoteActive'),
               learned=prop('CameraLearned'),card=prop('HasAccessCard')))
    input_down('E',True);yield .12;input_down('E',False);yield .2
    check('Aim/E enters C2',prop('RemoteActive') and prop('PuzzleRemote'),prop('PromptText'))
    check('Camera starts away from answer',not prop('PatternObserved') and not prop('PatternAligned'))
    yield from shot('puzzle-camera-initial')
    camera=actors['OA_C2_Camera'];target=actors['OA_POI_T'].get_actor_location()
    desired=aim_feed_at(camera,target);yield 1
    check('Panning centers and identifies pattern',prop('PatternAligned') and prop('PatternObserved'))
    check('Camera observation alone does not solve',not prop('PuzzleSolved') and prop('PuzzleMask')==0)
    yield from shot('puzzle-camera-aligned')
    key('Q');yield .2;check('C2 exit restores view and controls',not prop('RemoteActive') and pc.get_view_target()==p and not pc.is_move_input_ignored())
    pos(7600,5650);look(target);yield from shot('puzzle-body-hidden-answer')
    check('Answer meshes restricted to C2 ownership',all(actors['OA_TrueFragment'+str(i)].get_owner()==camera and actors['OA_TrueFragment'+str(i)].static_mesh_component.get_editor_property('only_owner_see') for i in range(5)))
    ink=actors['OA_TrueFragment0'].static_mesh_component.get_material(0)
    check('Both references use identical light ink',all(a.static_mesh_component.get_material(0)==ink for a in
          [actors['OA_TrueFragment'+str(i)] for i in range(5)]+[actors['OA_FalsePatternCell'+str(i)] for i in (0,1,2,4,7)]))
    yield from tiles(457);check('Actual shots reproduce correct L',prop('PuzzleMask')==457,prop('PuzzleMask'))
    yield from press_submit()
    check('Correct submit opens D2 while alive',prop('PuzzleSolved') and not actors['OA_RegionExitGate'].get_actor_enable_collision() and prop('DeathCount')==2)
    check('Host reacts to independent camera answer','Ignoring my instructions' in prop('HostText'))
    yield from shot('puzzle-success')
    key('E');check('Solved submit cannot repeat reward',prop('PuzzleSubmitCount')==2)
    yield from tiles(1);check('Solved board cannot change',prop('PuzzleMask')==457)
    yield 2
    check('Success banner clears instead of blocking view',prop('PuzzleStatus')=='')
    check('No GM prerequisites used',not prop('DebugPrepared') and not prop('GMOpen'))
    pos(8500,4400)
    for _ in range(300):
        delta=u.Vector(9040,4400,100)-p.get_actor_location();delta.z=0
        if delta.length()<65:break
        p.add_movement_input(delta.normal(),1,False);yield 0
    check('Character walks through opened D2',p.get_actor_location().x>8950)
    check('Crossing D2 does not silently save',not prop('CheckpointSaved'))
    yield from interact(actors['OA_MemoryB_Case'],(9200,4400))
    check('Normal route saves B with E',prop('CheckpointSaved') and not prop('DebugPrepared'))
    yield from shot('puzzle-checkpoint-b')
    old=prop('AttemptId');call('ApplyRegionDamage',10000.,old);yield 1.5
    check('B death preserves puzzle and equipment',prop('CheckpointSaved') and prop('PuzzleMask')==457 and prop('PuzzleSolved') and prop('HasGun') and len(p.get_editor_property('Owned Weapons'))==1 and p.get_actor_location().x>9000)
    check('Completed camera direction retained',abs(camera.get_actor_rotation().yaw-desired.yaw)<.1)
    L.editor_request_end_play();yield 1;L.editor_request_begin_play();yield 3;setup()
    check('Fresh PIE clears card, memories and save',not prop('CheckpointSaved') and not prop('PuzzleFailedBefore') and not prop('HasAccessCard') and not prop('OverrideLearned') and prop('PuzzleMask')==0)
    # Repeat the normal route with no C2 observation: knowledge must not become an artificial ability gate.
    yield from confirm_ground_note();yield from wait_for_control();yield from teaching()
    yield from tiles(457);yield from interact(actors['OA_PuzzleSubmitButton'],(6150,3370))
    check('Known correct answer accepted without C2 visit',prop('PuzzleSolved') and not prop('PatternObserved') and not prop('DebugPrepared'))
    check('Direct solution has alternate host line','without my reference' in prop('HostText'))
    old=prop('AttemptId');call('RequestRegionDeath',old);yield 1.5
    check('Solved but unsaved puzzle resets',not prop('PuzzleSolved') and prop('PuzzleMask')==0 and actors['OA_RegionExitGate'].get_actor_enable_collision())
    key('F1');key('Seven');yield .2
    check('GM C2 entry retains only earned card',prop('RemoteActive') and prop('HasAccessCard') and not prop('CameraLearned'))
    call('ApplyRegionDamage',10000.,prop('AttemptId'));yield 1.5
    check('C2 death restores body',not prop('RemoteActive') and pc.get_view_target()==p and not pc.is_move_input_ignored())
    if not prop('GMOpen'):key('F1')
    key('Seven');actors['OA_C2_Camera'].destroy_actor();yield .3
    check('Destroyed C2 exits without completion',not prop('RemoteActive') and pc.get_view_target()==p and not prop('PuzzleSolved'))
    call('RequestRegionDeath',prop('AttemptId'));yield 1.5
    check('Missing baseline fails closed',prop('Transition')==2 and 'baseline' in prop('FailureText').lower())
    L.editor_request_end_play();yield 1;L.editor_request_begin_play();yield 3;setup()
    yield from confirm_ground_note();yield from wait_for_control();yield from teaching()
    yield from interact(actors['OA_PuzzleSubmitButton'],(6150,3370))
    check('Empty submission is an explicit wrong answer',prop('PuzzleSubmitting') and not prop('PuzzleSolved'))
    old=prop('AttemptId');key('F1');key('One');yield 3
    check('GM death cancels pending result timer',prop('AttemptId')==old+1 and prop('Transition')==0 and not prop('PuzzleSubmitting'))

def finish(error=None):
    report.update(status='failed' if error else 'passed',error=error,seconds=round(time.monotonic()-started,2))
    (OUT/'puzzle-result.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    u.unregister_slate_post_tick_callback(handle);L.editor_request_end_play()
    # -ExecutePythonScript owns shutdown. Do not race its exit request in this tick.
    u.EditorPythonScripting.set_keep_python_script_alive(False)
job=None
def tick(dt):
    global busy,wait
    if busy:return
    busy=True
    try:
        if time.monotonic()-started>360:raise TimeoutError('Puzzle verification')
        wait-=dt
        if wait<=0:wait=next(job)
    except StopIteration:finish()
    except Exception:finish(traceback.format_exc())
    finally:busy=False
def start():
    global job,handle,started
    started=time.monotonic();job=run()
    OUT.mkdir(parents=True,exist_ok=True)
    u.EditorPythonScripting.set_keep_python_script_alive(True)
    handle=u.register_slate_post_tick_callback(tick)
if __name__=='__main__':start()
