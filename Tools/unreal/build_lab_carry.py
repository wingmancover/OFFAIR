"""UE Python. Bake a limp sentry across both shoulders, head to the carrier's left. Origin at pelvis."""
import math
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_lab_knee_buckle import V, FPS, FOLDER, axis, aim, ramp

NAME = 'AS_LabFiremanCarry'
FRAMES = round(.6*FPS)


def tracks(idle):
    pose = idle.get_anim_pose_at_time(0., u.AnimPoseEvaluationOptions())
    names = ['pelvis','spine_01','spine_03','neck_01']
    for part in ('thigh','calf','foot','upperarm','lowerarm','hand'):
        names.extend([part+'_l',part+'_r'])
    local = {b:pose.get_bone_pose(b) for b in names}
    model = {b:pose.get_bone_pose(b,u.AnimPoseSpaces.WORLD) for b in names}
    keys = {name:([],[],[]) for name in names}
    for frame in range(FRAMES+1):
        t = frame/FPS
        fold = ramp(t,.09,.45)
        sway = .075*math.sin(2*math.pi*frame/FRAMES)*fold
        turns = {}

        def rotate(bone, delta):
            rot = model[bone].rotation
            turns[bone] = local[bone].rotation*rot.inversed()*delta*rot

        hip = axis(1,0,0,-math.pi/2+(math.pi/2-1.17)*fold)
        # Arc the chest around the back of the neck, keeping the near shoulder
        # forward and the far arm free to hang behind the carrier.
        belly = axis(0,0,1,.31*fold)*axis(1,0,0,-.26*fold)
        chest = axis(0,0,1,.26*fold)*axis(1,0,0,-.53*fold+.24*sway)
        rotate('pelvis',hip)
        rotate('spine_01',belly)
        rotate('spine_03',chest)
        rotate('neck_01',axis(1,0,0,-.45*fold+sway)*axis(0,0,1,.62*fold))

        # Keep the rib cage supported and let the elbows and knees hang under gravity.
        for suffix,side in (('_l',1),('_r',-1)):
            for top,mid,end,parent,upper,lower in (
                ('upperarm','lowerarm','hand',hip*belly*chest,
                 V(side*.13,.13+sway,-1),V(-side*.17,.28+sway*1.7,-1)),
                ('thigh','calf','foot',hip,
                 V(side*.16,-1.03+sway,-1),V(side*.13,-.05-sway*1.3,-1))):
                a,b,c = top+suffix,mid+suffix,end+suffix
                # Start nearly horizontal on the mat. Feet and hands hang only
                # once the pelvis has cleared the floor.
                if top=='upperarm':
                    if suffix=='_r':
                        upper = V(-.63,.04+sway,-1)
                        lower = V(-.25,.04+sway,-1)
                    else:
                        upper = V(.22,.35+sway,-1)
                        lower = V(-.19,.16+sway,-1)
                    upper = V(side*.8,.48,-.04)*(1-fold)+upper*fold
                    lower = V(side*.08,1,-.04)*(1-fold)+lower*fold
                else:
                    if suffix=='_r':
                        # Near knee crosses the right shoulder, boot below the knee.
                        upper = V(-1.31,-.54+sway,-1)
                        lower = V(.18,-.58-sway,-1)
                    else:
                        upper = V(-.2,-.86+sway,-1)
                        lower = V(.08,-.1-sway,-1)
                    upper = V(side*.23,-1,-.08)*(1-fold)+upper*fold
                    lower = V(side*.12,-1,.05)*(1-fold)+lower*fold
                first = aim(model[b].translation-model[a].translation,upper)
                second = aim(model[c].translation-model[b].translation,lower)
                rotate(a,parent.inversed()*first)
                rotate(b,first.inversed()*second)
            shoe = axis(0,0,1,-side*1.25*(1-fold))*axis(1,0,0,-2.72*(1-fold))
            rotate('foot'+suffix,second.inversed()*shoe)
            rotate('hand'+suffix,axis(1,0,0,.28*fold+sway))
        for name,(pos,rot,scale) in keys.items():
            base = local[name]
            pos.append(base.translation-model[name].translation if name=='pelvis' else base.translation)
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
    for t in (0.,.1,.2,.3,.45,.6):
        sample = anim.get_anim_pose_at_time(t,u.AnimPoseEvaluationOptions())

        def point(bone):
            p = sample.get_bone_pose(bone,u.AnimPoseSpaces.WORLD).translation
            return [round(x,1) for x in (p.x,p.y,p.z)]
        u.log('Carry '+str((t,[point(b) for b in ('head','spine_04','pelvis','hand_l','upperarm_r','lowerarm_r','hand_r','thigh_r','calf_r','foot_r','foot_l')])))
        assert abs(point('pelvis')[2])<2 and point('head')[1]>34
        if t<=.1:
            assert point('hand_r')[2]>-16 and point('foot_l')[2]>-16
        if t>=.45:
            assert point('hand_r')[2]<-38 and point('foot_l')[2]<-48
            assert point('lowerarm_r')[2]-point('hand_r')[2]>21
            assert point('thigh_r')[0]-point('calf_r')[0]>22
    assert lib.save_loaded_asset(anim,False)
    u.log('Baked '+path)


if __name__=='__main__':
    build()
