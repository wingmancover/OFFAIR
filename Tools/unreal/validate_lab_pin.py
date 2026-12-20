"""Stunned front/rear kneeling extraction. Rendered PIE with controlled start positions."""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_lab_sentry import sentry
from validate_lab_vitality import wear_down
from validate_motion_lab import stage,check,prop,play_time,tap,shot,first_person_arms,throw_for_fists

stage.OUT=Path(__file__).resolve().parents[2]/'Saved/LabPinPIE'


def run():
    assert stage.L.load_level('/Game/OFFAIR/Levels/Lvl_3C_Test')
    stage.L.editor_request_begin_play()
    yield 3
    stage.setup()
    stage.d.set_editor_property('LabAttackDrill',1)
    stage.d.set_editor_property('LabAttackWeights',u.Vector(0,0,1))
    # Sample the post before the first patrol leg, independent of PIE startup time.
    yield from tap('BackSpace',.18)
    pawn,pc=stage.p,stage.pc
    arms=first_person_arms(pawn)
    lens=pawn.get_component_by_class(u.CameraComponent)
    base=sentry().get_actor_location()
    clock=lambda:u.GameplayStatics.get_time_seconds(stage.w)
    free=lambda:not pc.is_look_input_ignored() and not pc.is_move_input_ignored()
    blade,=[c for c in pawn.get_components_by_class(u.StaticMeshComponent)
            if c.static_mesh and c.static_mesh.get_name()=='SM_LabBayonet' and c.get_editor_property('only_owner_see')]

    def joint(name):
        # Evaluate contact at the rendered depth, including the first-person lens.
        eye=lens.get_world_location()
        fwd=pc.get_control_rotation().get_forward_vector()
        ray=arms.get_bone_location_by_name(name,u.BoneSpaces.WORLD_SPACE)-eye
        scale=lens.get_editor_property('first_person_scale') if lens.get_editor_property('enable_first_person_scale') else 1
        ratio=math.tan(math.radians(lens.field_of_view/2))/math.tan(math.radians(lens.get_editor_property('first_person_field_of_view')/2))
        return eye+(ray*ratio+fwd*(ray.dot(fwd)*(1-ratio)))*scale

    for mode in ('front','rear','restart','death','loss'):
        if mode!='front':
            yield from tap('BackSpace',.4)
        guard=sentry()
        guard_path=guard.get_path_name()
        mesh=guard.skeletal_mesh_component
        box,=guard.get_components_by_class(u.BoxComponent)
        panel=box.get_attach_parent()
        mount=panel.get_attach_parent()
        def travel():
            return (panel.get_world_location()-mount.get_world_location()).length()
        def grips():
            return [round((joint('middle_01_'+hand)-panel.get_world_location()).length(),2) for hand in 'lr']
        def falling():
            return mesh.is_simulating_physics('pelvis')
        def at(t):
            yield from stage.until(lambda:clock()-start>=t,t+1)
        def snap(name):
            yield from shot(mode+'-'+name)
        stage.d.set_editor_property('LabAttackWeights',u.Vector(1,0,0))
        stage.pos(base.x+112,base.y)
        pc.set_control_rotation(u.Rotator(yaw=180,pitch=-10))
        yield from stage.until(lambda:' punch' in prop('PromptText'),1)
        yield from wear_down()
        stage.d.set_editor_property('LabAttackWeights',u.Vector(0,0,1))
        yield from stage.until(lambda:'Parry now' in prop('PromptText'),1.7)
        yield from tap('LeftAlt',.14)
        yield from tap('LeftMouseButton',1.20)
        check(mode+' weak counter opens standing finish','[E]  Execute' in prop('PromptText')
              and prop('LabSentryHealth')==1 and free(),prop('PromptText'))
        if mode=='front':
            # A free second hand selects the standing, two-handed extraction.
            yield from throw_for_fists()
            yield from play_time(.10)
        if mode=='rear':
            stage.pos(base.x-112,base.y)
            pc.set_control_rotation(u.Rotator(yaw=0,pitch=-10))
            yield from play_time(.22)
        check(mode+' fresh stun','[E]  Execute' in prop('PromptText') and free(),prop('PromptText'))
        attempt=prop('AttemptId')
        start=clock()
        yield from tap('E',.13)
        if mode in ('restart','death','loss'):
            yield from at(2.68 if mode=='restart' else 4.29)
            if mode=='restart':
                yield from tap('BackSpace',.5)
            elif mode=='death':
                stage.call('RequestRegionDeath',attempt)
                yield from play_time(.5)
            else:
                guard.destroy_actor()
                yield from play_time(.38)
            # Python cannot pass a collected actor wrapper back into IsValid.
            present=any(a.get_path_name()==guard_path for a in
                        u.GameplayStatics.get_all_actors_of_class(stage.w,u.SkeletalMeshActor))
            state=[free(),blade.is_visible(),lens.field_of_view,prop('AttemptId')-attempt,
                   present,prop('LabStance')]
            check(mode+' clears pin and both hands',free() and blade.is_visible() and abs(lens.field_of_view-95)<.3
                  and not present and (mode=='loss' or prop('AttemptId')==attempt+1),state)
            continue
        yield from at(.61)
        cap=(joint('middle_01_l')-mesh.get_socket_location('upperarm_l')).length()
        check(mode+' grabs left shoulder',not free() and not blade.is_visible() and cap<18,cap)
        if mode=='rear':
            elbow=joint('lowerarm_l')
            drop=(joint('hand_l')-elbow).dot(pc.get_control_rotation().get_up_vector())
            check('Rear left elbow stays below its grip',drop>2,drop)
            right=(joint('middle_01_r')-mesh.get_socket_location('upperarm_r')).length()
            check('Rear restrains both shoulders without turning',right<16 and guard.get_actor_right_vector().x>.96,right)
        yield from snap('grab')
        yield from at(1.19)
        direction=guard.get_actor_right_vector().x*(-1 if mode=='front' else 1)
        check(mode+' shows the back',direction>.97,direction)
        yield from at(1.53)
        yield from snap('knee')
        yield from at(2.42)
        height=mesh.get_socket_location('pelvis').z-base.z
        eye=lens.get_world_location().z-base.z
        check(mode+' player standing, target kneeling',eye>162 and 35<height<75 and not falling()
              and travel()<1 and all(7<d<16 for d in grips()),[height,eye,travel(),grips()])
        yield from snap('seat')
        for i,(peak,reset) in enumerate(((2.69,2.94),(3.34,3.65)),1):
            yield from at(peak)
            check(mode+' resisted pull '+str(i),not falling() and not free() and not blade.is_visible()
                  and (9 if i==1 else 13)<travel()<(12 if i==1 else 16) and all(7<d<16 for d in grips()),[travel(),grips()])
            yield from snap('pull-'+str(i))
            yield from at(reset)
            check(mode+' spring back '+str(i),not falling() and travel()<.5,travel())
        yield from tap('E',.05)
        yield from at(4.09)
        check(mode+' still powered before third break',not falling() and not free() and travel()<18,travel())
        yield from at(4.32)
        check(mode+' separates on third pull',not falling() and travel()>25 and all(7<d<16 for d in grips()),[travel(),grips()])
        yield from snap('tear')
        yield from at(4.95)
        check(mode+' drops and holds same module',falling() and panel.is_visible() and not free()
              and all(7<d<16 for d in grips()),[travel(),grips()])
        yield from snap('inspect')
        held=panel.get_world_location()
        yield from at(5.86)
        check(mode+' throws clear',(held-panel.get_world_location()).length()>84 and not free())
        yield from stage.until(free,1)
        check(mode+' restores control and equipment',falling() and not panel.is_visible() and
              abs(lens.field_of_view-95)<.3 and blade.is_visible()==(mode=='rear') and prop('AttemptId')==attempt)


if __name__=='__main__':
    stage.run=run
    stage.start()
