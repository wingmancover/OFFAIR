"""PIE screenshot and visual-state checks on the authored Rehearsal set."""
import sys
from pathlib import Path
import unreal as u

sys.path.insert(0,str(Path(__file__).parent))
import validate_region_puzzle as q
import validate_security_override as retry
q.OUT=Path(__file__).resolve().parents[2]/'Saved/Rehearsal'


def check_signs(offline,phase):
    for state,key in [(False,'SecurityOnSigns'),(True,'SecurityOffSigns')]:
        items=q.prop(key)
        q.check(phase+' '+key,len(items)>=9 and all(a and a.get_editor_property('hidden')==(state!=offline)
                for a in items),len(items))


def shell(key,phase):
    actor=q.p.get_editor_property('Current Weapon')
    example=q.actors['OA_'+key+'_Weapon'].static_mesh_component
    skins=[m for m in actor.get_components_by_class(u.StaticMeshComponent) if m.static_mesh==example.static_mesh]
    rig=next(m for m in actor.get_components_by_class(u.SkeletalMeshComponent)
             if m.get_editor_property('first_person_primitive_type')==u.FirstPersonPrimitiveType.FIRST_PERSON)
    q.check(phase+' only cosmetic shell visible',not rig.is_visible() and len(skins)==1
            and skins[0].get_attach_parent()==rig and skins[0].is_visible()
            and rig.get_editor_property('visibility_based_anim_tick_option')==
            u.VisibilityBasedAnimTickOption.ALWAYS_TICK_POSE_AND_REFRESH_BONES)
    q.check(phase+' one matching display shell',len(skins)==1 and skins[0].get_material(0)==example.get_material(0)
            and skins[0].get_collision_enabled()==u.CollisionEnabled.NO_COLLISION
            and skins[0].get_editor_property('first_person_primitive_type')==u.FirstPersonPrimitiveType.FIRST_PERSON)
    accent='Cyan' if key=='G2' else 'Amber'
    names=[m.get_name() for m in skins[0].get_materials()]
    q.check(phase+' continuous enamel finish',names==['M_F_Enamel_'+accent],names)


def pose(name,xy,target):
    q.pos(*xy)
    yield .32
    q.look(u.Vector(*target))
    yield from q.shot(name)
    # A capture can stall the next Slate frame. Let the game viewport resume
    # before moving the pawn to the following interaction point.
    yield .6


def motion(name,axis):
    q.pos(580,1800)
    q.pc.set_control_rotation(u.Rotator(yaw=0,pitch=18))
    yield .3
    actor=q.p.get_editor_property('Current Weapon')
    fp=next(m for m in actor.get_components_by_class(u.SkeletalMeshComponent)
            if m.get_editor_property('first_person_primitive_type')==u.FirstPersonPrimitiveType.FIRST_PERSON)
    def effects():
        return [a for a in u.GameplayStatics.get_all_actors_of_class(q.w,u.StaticMeshActor)
                if a.get_owner()==q.d and not a.get_editor_property('hidden')
                and a.static_mesh_component.get_material(0)==q.prop('PlayerTracerMaterial')]
    u.GameplayStatics.set_global_time_dilation(q.w,.15)
    try:
        start=q.p.get_actor_location()
        for i in range(52):
            q.p.add_movement_input(u.Vector(*axis),1,False)
            yield 0
        q.call('SetRegionFiring',True)
        seen=False
        samples=[]
        end=u.GameplayStatics.get_time_seconds(q.w)+.21
        while u.GameplayStatics.get_time_seconds(q.w)<end:
            q.p.add_movement_input(u.Vector(*axis),1,False)
            yield 0
            for a in effects():
                length=a.get_actor_scale3d().x*100
                c=a.static_mesh_component
                if c.get_attach_parent()==fp:
                    error=(a.get_actor_location()-a.get_actor_forward_vector()*12-fp.get_socket_location('Muzzle')).length()
                    assert error<.25,error
                    if not seen:
                        seen=True
                        yield from q.capture_frame(name)
                elif length>10:
                    samples.append(length)
            if seen:
                q.call('SetRegionFiring',False)
        q.check(name+' anchored flash on moving character',seen and (q.p.get_actor_location()-start).length()>35)
        q.check(name+' no full-length streaks',samples and max(samples)<441,round(max(samples,default=0),2))
    finally:
        q.call('SetRegionFiring',False)
        u.GameplayStatics.set_global_time_dilation(q.w,1.)
    yield .65


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play()
    yield 3
    q.setup()
    yield from q.until(lambda:q.prop('Initialized') or q.prop('FailureText'))
    q.check('Ready',q.prop('Initialized'),q.prop('FailureText'))
    check_signs(False,'Start')
    yield from pose('stage',(410,1800),(4800,1800,331))
    yield from pose('stand',(1020,1170),(1500,1200,100))
    yield from pose('relay',(2800,1080),(2870,45,342))
    yield from q.confirm_ground_note()
    yield from q.wait_for_control()
    yield from q.teaching()
    shell('G2','Normal')
    yield from pose('camera',(3900,2430),(4300,2700,240))
    yield from pose('lab',(5920,3240),(6690,4100,219))
    yield from pose('reference',(5960,4450),(6600,4600,171))
    yield from pose('console',(6150,3400),(6400,3400,82))
    yield from pose('standby',(6700,4090),(7400,4300,243))
    yield from q.interact(q.actors['OA_C2_Housing'],(7100,4100))
    yield .65
    q.aim_feed_at(q.actors['OA_C2_Camera'],q.actors['OA_POI_T'].get_actor_location())
    yield from q.until(lambda:q.prop('PatternObserved'))
    yield from q.shot('pattern')
    q.key('Q')
    yield .3
    yield from retry.die()
    check_signs(False,'Reset')
    yield from retry.connect_from_a()
    yield from q.shot('locked')
    q.input_down('E',True)
    yield from q.until(lambda:q.prop('SecurityDisabled'),4)
    q.input_down('E',False)
    check_signs(True,'Disabled')
    yield from q.shot('offline')
    yield .6
    yield from retry.tap('Q')
    yield from q.wait_for_control()
    q.check('Q returns to body after override',not q.prop('RemoteActive'))
    yield from pose('unlocked',(1020,1170),(1500,1200,100))
    yield from q.interact(q.actors['OA_G1_Weapon'],(1270,2400))
    shell('G1','Override')
    yield from pose('prop',(680,1800),(4700,1800,280))
    for name,axis in [('right',(0,1,0)),('left',(0,-1,0)),('forward',(1,0,0)),('back',(-1,0,0))]:
        yield from motion(name,axis)
    yield from q.interact(q.actors['OA_C1_Housing'],(4000,2350))
    yield from q.unlock_lab()
    yield from retry.tap('Q')
    yield from q.tiles(457)
    yield from q.press_submit()
    yield from pose('memory',(9210,4270),(9200,4650,125))
    center,extent=q.actors['OA_MemoryB_Stem'].get_actor_bounds(False)
    # TextRender bounds can include the editor icon. Use the physical screen
    # and the centered label's world-space type size for the clearance check.
    screen,half=q.actors['OA_MemoryB_Case'].get_actor_bounds(False)
    label=q.actors['OA_MemoryB_Caption']
    baseline=label.get_actor_location().z-label.text_render.get_editor_property('world_size')
    q.check('B stem ends below screen and caption',center.z+extent.z < min(screen.z-half.z,baseline),
            [center.z+extent.z,screen.z-half.z,baseline])
    yield from q.interact(q.actors['OA_MemoryB_Case'],(9200,4400))
    q.check('B saved',q.prop('CheckpointSaved'))
    yield from retry.die()
    shell('G1','B restored')
    check_signs(True,'B')

q.run=run
if __name__=='__main__':
    q.start()
