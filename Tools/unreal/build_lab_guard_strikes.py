"""Bake only the 3C guard's in-place strikes. Run in UE Python. No level saves."""
import math
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_lab_knee_buckle import FOLDER, FPS, V, Q, ramp, aim, unit

# The game retimes the phases. Frame 27 releases the strike, frame 36 makes
# contact and frame 60 returns to the same fighting stance on every clip.
# Each key is (output frame, template time, weight, lateral and forward offsets).
MOVES = {
    'Cross': ('01', 'hand_r', [
        (0,0,0,0,0), (14,.14,.90,0,0), (27,.26,1,0,0),
        (32,.34,1,0,0), (36,.409,1,0,0), (40,.44,.94,0,0),
        (48,.51,.58,0,0), (60,.78,0,0,0)]),
    'Lift': ('02', 'hand_l', [
        (0,.18,0,0,0), (16,.24,.21,-6,0), (27,.31,.40,-10,0),
        (31,.38,.84,-12,0), (34,.46,1,-8,0), (36,.505,1,0,5),
        (40,.55,.96,-3,2), (48,.68,.52,-7,0), (60,1,0,0,0)]),
    'Jab': ('02', 'hand_l', [
        (0,.51,0,0,0), (19,.51,.12,0,-6), (27,.51,.06,0,-6),
        (32,.51,.55,-4,4), (36,.51,1,-4,7), (39,.51,.94,-3,4),
        (48,.51,.21,0,0), (60,.51,0,0,0)]),
    'Hammer': ('ChargedAttack', 'hand_r', [
        (0,0,0,0,0), (10,.22,.87,0,0), (16,.35,1,0,0),
        (21,.71,.86,0,0), (27,1,1,0,0), (31,1.055,1,0,0),
        (36,1.12,1,0,0), (40,1.149,.98,0,0), (47,1.235,.60,0,0),
        (60,1.7,0,0,0)]),
    'PlantedHeel': ('03', 'foot_r', [
        (0,.12,0,0,0), (12,.18,.64,-14,-11), (24,.255,.96,-16,-22),
        (27,.27,1,-16,-24), (32,.325,1,-11,-28), (36,.405,1,-8,-30),
        (40,.48,1,-7,-30), (46,.58,.85,-7,-21),
        (52,.66,.48,-8,-14), (60,.73,0,0,0)]),
}


def sample(keys, frame):
    for a,b in zip(keys,keys[1:]):
        if frame<=b[0]:
            f=(frame-a[0])/(b[0]-a[0])
            return tuple(x+(y-x)*f for x,y in zip(a[1:],b[1:]))


def pose(clip,t):
    return clip.get_anim_pose_at_time(t,u.AnimPoseEvaluationOptions())


def world(p,b):
    return p.get_bone_pose(b,u.AnimPoseSpaces.WORLD)


def plant(keys,chain,target,pole,weight=1.,shoe=None):
    """Solve two rigid segments after blending, so a moving hip cannot drag a planted boot."""
    pos,rot=V(0,0,0),Q(0,0,0,1)
    links=[]
    for name in chain:
        ps,rs,_=keys[name]
        pos=pos+rot.rotate_vector(ps[-1])
        rot=rot*rs[-1]
        links.append((pos,rot))
    (_,parent),(hip,upper),(knee,lower),(tip,_)=links[-4:]
    a,b=knee-hip,tip-knee
    ray=target-hip
    length=min(ray.length(),a.length()+b.length()-.01)
    normal=unit(ray)
    along=(a.dot(a)-b.dot(b)+length*length)/(2*length)
    bend=unit(pole-normal*normal.dot(pole))
    reach=normal*along+bend*math.sqrt(max(0,a.dot(a)-along*along))
    uq=aim(a,reach)*upper
    lq=aim(b,normal*length-reach)*lower
    for bone,q in [(chain[-3],parent.inversed()*uq),(chain[-2],uq.inversed()*lq)]:
        r=keys[bone][1]
        r[-1]=r[-1].slerp_quat(q,weight)
    if shoe is not None:
        r=keys[chain[-1]][1]
        r[-1]=r[-1].slerp_quat(lq.inversed()*shoe,weight)


def tracks(ready,move,source,keys):
    # Keep twists, fists and fingers. Exclude unskinned helper targets.
    bones=[str(n) for n in ready.get_bone_names()
           if not str(n).startswith(('ik_', 'VB ', 'weapon_', 'interaction', 'center_of_mass'))]
    base={b:ready.get_bone_pose(b) for b in bones}
    curves={b:([],[],[]) for b in bones}
    for frame in range(FPS+1):
        t,weight,dx,dy=sample(keys,frame)
        p=pose(source,t)
        hips=p.get_bone_pose('pelvis').translation+V(dx,dy,0)
        for name,(ps,rs,ss) in curves.items():
            src=base[name]
            dst=p.get_bone_pose(name) if name!='root' else src
            goal=hips if name=='pelvis' else dst.translation
            ps.append(src.translation+(goal-src.translation)*weight)
            rs.append(src.rotation.slerp_quat(dst.rotation,weight))
            ss.append(src.scale3d)
        # Keep one boot grounded even through the hip turn of the high kick.
        settle=(ramp(frame,0,1)-ramp(frame,59,60) if move=='PlantedHeel'
                else ramp(frame,0,9)-ramp(frame,50,60))
        contact=ramp(frame,31,36)-ramp(frame,37,45)
        for side in ('r','l'):
            chain=['root','pelvis','thigh_'+side,'calf_'+side,'foot_'+side]
            if side=='r' and move=='PlantedHeel':
                if contact>0:
                    plant(curves,chain,V(-6,81,151),V(-.8,.3,1),contact)
                continue
            boot=world(ready,'foot_'+side)
            goal=boot.translation
            if side=='r' and move in ('Cross','Hammer'):
                step=ramp(frame,22,38)-ramp(frame,42,59)
                goal=goal+V(0,40*step,8*math.sin(math.pi*step))
            plant(curves,chain,goal,V(.18 if side=='l' else -.18,1,0),settle,boot.rotation)
        if move!='PlantedHeel' and contact>0:
            # Catch the raised forearm, not the camera. Leave wrist orientation
            # local to the forearm so the fist follows the bend without twisting.
            side='l' if move in ('Lift','Jab') else 'r'
            sign=1 if side=='l' else -1
            height={'Hammer':140,'Lift':150,'Jab':148,'Cross':144}[move]
            chain=['root','pelvis']+['spine_0'+str(n) for n in range(1,6)]
            chain.extend(part+'_'+side for part in ('clavicle','upperarm','lowerarm','hand'))
            plant(curves,chain,V(sign*7,78,height),V(sign*.95,0,-1),contact)
    return curves


def write_clip(name,clip,curves,frames):
    lib=u.EditorAssetLibrary
    path=FOLDER+'/'+name
    if lib.does_asset_exist(path):
        anim=u.load_asset(path)
        assert anim.get_skeleton()==clip.get_skeleton()
    else:
        factory=u.AnimSequenceFactory()
        factory.set_editor_property('target_skeleton',clip.get_skeleton())
        anim=u.AssetToolsHelpers.get_asset_tools().create_asset(name,FOLDER,u.AnimSequence,factory)
    ctl=anim.controller
    ctl.open_bracket('Bake '+name,False)
    try:
        ctl.remove_all_bone_tracks(False)
        ctl.set_frame_rate(u.FrameRate(FPS,1),False)
        ctl.set_number_of_frames(u.FrameNumber(frames),False)
        for bone,(ps,rs,ss) in curves.items():
            assert ctl.add_bone_curve(bone,False),bone
            assert ctl.set_bone_track_keys(bone,ps,rs,ss,False),bone
    finally:
        ctl.close_bracket(False)
    return anim


def save_clip(ready,move,clip,tip,curves):
    lib=u.EditorAssetLibrary
    name='AS_LabGuard'+move
    anim=write_clip(name,clip,curves,FPS)
    hit=pose(anim,.6)
    point=world(hit,tip).translation
    boot=world(hit,'foot_l').translation
    u.log('LAB_BAKE '+name+' '+str(point)+' planted '+str(boot))
    assert 73<point.y<85 and abs(point.x)<13 and 136<point.z<156
    assert abs(boot.z-8)<3 and world(hit,'root').translation.length()<1
    for time in (0.,1.):
        assert (world(pose(anim,time),tip).translation-world(ready,tip).translation).length()<.75
    assert lib.save_loaded_asset(anim,False)
    return anim


def build():
    folder='/Game/Characters/Mannequins/Anims/Unarmed/Attack/'
    ready=pose(u.load_asset(folder+'MM_Attack_01'),0.)
    for move,(motion,tip,keys) in MOVES.items():
        clip=u.load_asset(folder+('MM_'+motion if motion.startswith('Charged') else 'MM_Attack_'+motion))
        save_clip(ready,move,clip,tip,tracks(ready,move,clip,keys))


if __name__=='__main__':
    build()
