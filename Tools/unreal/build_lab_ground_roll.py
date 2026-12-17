"""Bake only the 3C sentry's uppercut knockdown and assisted roll. UE Python."""
import math
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_lab_knee_buckle import V, FPS, FOLDER, axis, aim, ramp, unit

NAME = 'AS_LabUppercutRoll'
FRAMES = 5*FPS


def tracks(idle):
    pose = idle.get_anim_pose_at_time(0., u.AnimPoseEvaluationOptions())
    names = ['pelvis','spine_01','spine_03','neck_01']
    for part in ('thigh','calf','foot','upperarm','lowerarm'):
        names.extend([part+'_l',part+'_r'])
    local = {b:pose.get_bone_pose(b) for b in names}
    model = {b:pose.get_bone_pose(b,u.AnimPoseSpaces.WORLD) for b in names}
    keys = {name:([],[],[]) for name in names}
    half = math.pi/2
    for frame in range(FRAMES+1):
        t = frame/FPS
        def pulse(a,b,c):
            return ramp(t,a,b)-ramp(t,b,c)

        # The root stays at the post. The chest leads the hips on both impacts.
        # After the hold, either play the roll or jump to the supine recovery at 4.1s.
        recovery = t>=4.1
        lift = pulse(0,.15,.47)
        f = min(t/.60,1)
        rise = ramp(t,4.28,4.99)
        fall = f*(.20+.80*f)*(1-rise)
        recoil = pulse(.60,.67,.80)
        flat = ramp(t,.12,.58)-ramp(t,4.10,4.61)
        roll = 0 if recovery else ramp(t,1.36,2.04)
        lead = 0 if recovery else ramp(t,1.26,1.97)-roll
        side = math.sin(math.pi*roll)
        bump = pulse(2.04,2.10,2.23)
        # Match the three pulls on the E timeline (clip time minus the .80s hold).
        load = .62*pulse(2.69,2.93,3.06)+.83*pulse(3.14,3.39,3.54)+pulse(3.62,3.95,4.08)
        # The actor carries another 28 cm horizontally. The pelvis traces a shallow
        # parabola and rebounds once when the rear module hits the floor.
        height = (192*f-266*f*f)*(1-rise)
        shift = V(-18*roll,-32*fall,height+3.2*recoil+13*side+2*bump-3*roll)
        turns = {}

        def twist(name, delta):
            rot = model[name].rotation
            turns[name] = local[name].rotation*rot.inversed()*delta*rot

        twist('pelvis',axis(1,0,0,half*flat)*axis(0,0,1,math.pi*roll))
        bend = .26*pulse(.01,.24,.52)-.10*recoil+.12*load-.58*pulse(4.13,4.48,4.88)
        twist('spine_01',axis(0,0,1,math.pi*lead*.57)*axis(1,0,0,bend*.61))
        twist('spine_03',axis(0,0,1,math.pi*lead*.43)*axis(1,0,0,bend*.39))
        twist('neck_01',axis(0,0,1,.32*fall+.73*roll)*axis(1,0,0,.36*lift-.19*recoil+.17*roll))

        for suffix,sign in (('_l',1),('_r',-1)):
            # Drag the trailing leg and let the arms open before the shoulder lands.
            deploy = ramp(t,.025,.40)-ramp(t,4.53,5.)
            flare = pulse(.04,.36,.76)
            lag = pulse(1.45,1.75,2.12)
            fold = pulse(4.12,4.53,4.97)
            for top,mid,end,upper,lower in (
                ('upperarm','lowerarm','hand',
                 V(sign*(.58+.54*flare-.41*side),-.10+.55*flare+.24*roll,-1),
                 V(sign*(.33+.57*flare),-.22+.83*flare+.16*roll,-1)),
                ('thigh','calf','foot',
                 V(sign*(.19+.13*flare-.14*lag),.05+.57*flare+3.10*fold,-1),
                 V(sign*.09,-.15-.11*flare+.18*roll-1.6*fold,-1))):
                a,b,c = top+suffix,mid+suffix,end+suffix
                if c not in model:
                    model[c] = pose.get_bone_pose(c,u.AnimPoseSpaces.WORLD)
                def align(parent,child,target):
                    rest = unit(model[child].translation-model[parent].translation)
                    return aim(rest,rest*(1-deploy)+unit(target)*deploy)
                first = align(a,b,upper)
                second = align(b,c,lower)
                twist(a,first)
                turns[b] = (model[a].rotation.inversed()*first.inversed()*second*model[b].rotation)
            foot = 'foot'+suffix
            shoe = axis(1,0,0,-.91*flat-.5*roll)*axis(0,0,1,-.45*sign*fall)
            turns[foot] = model['calf'+suffix].rotation.inversed()*second.inversed()*shoe*model[foot].rotation
        for name,(pos,rot,scale) in keys.items():
            base = local[name]
            pos.append(base.translation+shift if name=='pelvis' else base.translation)
            rot.append(turns.get(name,base.rotation).normalized())
            scale.append(base.scale3d)
    return keys


def build():
    idle = u.load_asset('/Game/Characters/Mannequins/Anims/Unarmed/MM_Idle')
    keys = tracks(idle)
    lib = u.EditorAssetLibrary
    path = FOLDER+'/'+NAME
    if lib.does_asset_exist(path):
        anim = u.load_asset(path)
        assert isinstance(anim,u.AnimSequence) and anim.get_skeleton()==idle.get_skeleton()
    else:
        factory = u.AnimSequenceFactory()
        factory.set_editor_property('target_skeleton',idle.get_skeleton())
        anim = u.AssetToolsHelpers.get_asset_tools().create_asset(NAME,FOLDER,u.AnimSequence,factory)
    c = anim.controller
    c.open_bracket('Bake '+NAME,False)
    try:
        c.remove_all_bone_tracks(False)
        c.set_frame_rate(u.FrameRate(FPS,1),False)
        c.set_number_of_frames(u.FrameNumber(FRAMES),False)
        for name,(pos,rot,scale) in keys.items():
            assert c.add_bone_curve(name,False), name
            assert c.set_bone_track_keys(name,pos,rot,scale,False), name
    finally:
        c.close_bracket(False)
    for t in (0.,.15,.30,.45,.60,.80,1.67,2.25,2.93,3.39,3.95,4.10,4.55,5.):
        sample = anim.get_anim_pose_at_time(t,u.AnimPoseEvaluationOptions())
        def point(bone):
            p = sample.get_bone_pose(bone,u.AnimPoseSpaces.WORLD).translation
            return [round(x,1) for x in (p.x,p.y,p.z)]
        u.log('GroundRoll '+str((t,[point(b) for b in ('head','spine_04','pelvis','upperarm_l','hand_r','foot_l')])))
        if t==.15:
            assert point('pelvis')[2]>114
        if t in (.8,2.25,4.1):
            assert 7<point('head')[2]<31 and 7<point('pelvis')[2]<26
    assert lib.save_loaded_asset(anim,False)
    u.log('Baked '+path)


if __name__=='__main__':
    build()
