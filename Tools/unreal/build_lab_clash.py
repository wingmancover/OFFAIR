"""Bake only the adaptive blue straight and its contact-matched takedown reaction."""
from pathlib import Path
import sys
import math
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from build_lab_knee_buckle import aim, unit
from build_lab_flows import BONES, V, FPS, axis, pose, world, plant, ramp, power_tracks, write_clip


def build():
    clip=u.load_asset('/Game/Characters/Mannequins/Anims/Unarmed/Attack/MM_Attack_01')
    ready=pose(clip,0.)
    bones=[str(b) for b in ready.get_bone_names()
           if not str(b).startswith(('ik_', 'VB ', 'weapon_', 'interaction', 'center_of_mass'))]
    # 0..59: chamber, drive, recovery on block/miss. 60 duplicates contact.
    curves=power_tracks(ready,'BlueDrive',bones)
    for tracks in curves.values():
        for values in tracks:
            values[-1]=values[36]
    # Reaction time is in frames from the player's second press. Load the
    # right leg under the pull, fold at the waist, then catch two steps.
    model={b:world(ready,b) for b in bones}
    base={b:ready.get_bone_pose(b) for b in bones}
    for f in range(1,91):
        def span(a,b,c,d):
            return ramp(f,a,b)-ramp(f,c,d)
        pull=span(4,15,36,53)
        knee=span(30,34,36,48)
        fold=span(29,38,47,58)
        blow=span(55,62,64,84)
        twist=span(56,65,67,89)
        catch=ramp(f,0,12)
        recover=ramp(f,73,90)
        shift=V(-7*pull+9*twist,10*pull-8*knee-7*blow,
                -9*pull-6*fold-5*twist-3*span(63,70,76,85))
        for b,(ps,rs,ss) in curves.items():
            ps.append(base[b].translation)
            rs.append(base[b].rotation)
            ss.append(base[b].scale3d)
        curves['pelvis'][0][-1]=base['pelvis'].translation+shift
        yaw=-.42*pull-.26*fold+.92*twist
        hips=axis(0,0,1,yaw*.42)
        curves['pelvis'][1][-1]=hips*base['pelvis'].rotation
        torso=axis(0,1,0,-.18*pull+.29*twist)*axis(1,0,0,-.26*pull-.68*fold+.28*blow)*axis(0,0,1,yaw)
        previous=hips
        for i,b in enumerate(BONES[2:],1):
            q=hips.slerp_quat(torso,i/5)
            curves[b][1][-1]=model[BONES[i]].rotation.inversed()*previous.inversed()*q*model[b].rotation
            previous=q
        neck=model['spine_05'].rotation
        snap=axis(0,0,1,.54*blow)*axis(1,0,0,.23*blow-.21*knee)
        curves['neck_01'][1][-1]=neck.inversed()*snap*neck*base['neck_01'].rotation
        # Preserve the exact silhouette of the colliding fists before the grip closes.
        for b,(ps,rs,ss) in curves.items():
            ps[-1]=ps[36]+(ps[-1]-ps[36])*catch
            rs[-1]=rs[36].slerp_quat(rs[-1],catch)
        for side,d in (('r',-1),('l',1)):
            hand=BONES+[b+'_'+side for b in ('clavicle','upperarm','lowerarm','hand')]
            if side=='r':
                goal=V(-17-4*pull+14*twist,25+26*pull+9*fold-21*twist,
                       132-13*pull-12*fold-27*twist)
            else:
                goal=V(23-9*fold+24*twist,31+12*pull-15*twist,138-32*fold-22*twist)
            plant(curves,hand,goal,V(d*.8,.12,-1),catch*(1-recover))
            foot=model['foot_'+side]
            step=span(0,14,59,72) if side=='r' else span(11,23,71,86)
            advance=32*(1-ramp(f,59,72)) if side=='r' else 0
            # Account for the capsule's measured 16 cm pull and 38 cm recoil.
            advance+=16*(ramp(f,0,6) if side=='r' else ramp(f,8,19))-16*ramp(f,5,16)
            advance+=18*ramp(f,59,72)+20*ramp(f,72,86)-38*ramp(f,59 if side=='r' else 72,72 if side=='r' else 86)
            lift=math.sin(math.pi*step)*7
            leg=['root','pelvis','thigh_'+side,'calf_'+side,'foot_'+side]
            plant(curves,leg,foot.translation+V(0,advance,lift),V(d*.23,1,0),catch,foot.rotation)
    # The source hand is curled in guard. Align its knuckles to the forearm
    # at extension and through the pull, without disturbing the elbow solve.
    for frame in range(151):
        w=(ramp(frame,24,35)-ramp(frame,43,58) if frame<60 else 1-ramp(frame,97,115))
        if w<=0:
            continue
        local=curves['hand_r'][1][frame]
        fist=local.rotate_vector(curves['middle_01_r'][0][frame])
        forearm=curves['hand_r'][0][frame]
        curves['hand_r'][1][frame]=local.slerp_quat(aim(fist,forearm)*local,w)
    name='AS_LabBlueClash'
    anim=write_clip(name,clip,curves,150)
    def point(f,b):
        return world(pose(anim,f/FPS),b).translation
    for b in ('head','pelvis','hand_l','hand_r','foot_l','foot_r'):
        assert (point(36,b)-point(60,b)).length()<1,b
        assert (point(0,b)-point(150,b)).length()<1,b
    for f in (26,36,75,94,105,116,124,150):
        u.log(f'LAB_CLASH {f} wrist={point(f,"hand_r")} head={point(f,"head")}')
    wrist=point(36,'hand_r')
    align=unit(wrist-point(36,'lowerarm_r')).dot(unit(point(36,'middle_01_r')-wrist))
    u.log(f'LAB_CLASH wrist alignment {align:.4f}')
    assert align>.97
    assert point(36,'hand_r').y-point(26,'hand_r').y>48
    assert point(36,'hand_r').z-point(75,'hand_r').z>20
    assert point(105,'head').z+12<point(36,'head').z
    assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
    u.log('LAB_CLASH saved '+name)


if __name__=='__main__':
    build()
