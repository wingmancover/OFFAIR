"""Bake four in-place Motion Lab finish reactions only. Manny faces local +Y."""
import math
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from build_lab_flows import BONES, FPS, V, axis, pose, world, plant, ramp, write_clip

# Frame numbers match MotionLabFinishes. Hold the last pose for the physics handoff.
CONTACTS={'Lift':(13,29,54),'Crush':(24,57),'Sweep':(37,),'Drive':(18,45)}


def action(kind,f):
    def wave(a,b,c,d):
        return ramp(f,a,b)-ramp(f,c,d)
    # The neck leads each reaction. Weight on the supporting leg follows later.
    if kind=='Lift':
        jab=wave(12,17,18,27)
        fold=wave(28,36,40,54)
        rise=ramp(f,53,60)
        hip=wave(31,40,45,62)
        return (V(4*jab-5*hip,-7*hip-9*rise,-12*hip-3*rise),
                .13*jab-.60*fold+.32*rise,.13*jab-.17*fold,.32*jab-.38*fold+.22*rise,
                .18*jab-.18*fold+.44*rise,-.42*jab+.27*rise,
                V(-27-12*rise,25+8*fold,131-33*fold-18*rise),
                V(24+21*rise,30,137-39*fold-22*rise))
    if kind=='Crush':
        pull=wave(6,17,36,56)
        hook=wave(23,29,34,47)
        slam=ramp(f,56,64)
        return (V(-6*pull-5*hook,8*pull-5*hook,-7*pull-19*slam),
                -.28*pull+.24*hook-.57*slam,-.17*pull-.19*hook-.25*slam,
                -.50*pull+.68*hook+.4*slam,-.1*pull+.2*hook-.41*slam,.66*hook+.28*slam,
                V(-38,38,105-18*slam),V(23+12*hook,26,131-17*hook-28*slam))
    if kind=='Sweep':
        catch=wave(5,17,29,40)
        turn=ramp(f,20,39)
        fall=ramp(f,32,45)
        return (V(14*turn,-10*catch-5*turn,-6*turn-23*fall),
                .27*catch+.19*turn,.12*catch+.49*turn,-.92*turn,
                .23*catch+.21*turn,-.41*turn,
                V(46,7,113-26*fall),V(-28,28,121-32*turn))
    # Reuse the exact extended fist from frame 60 of the clash, then redirect
    # that arm outward, buckle under the rib shot and open on the double push.
    strip=wave(0,13,21,36)
    gut=wave(17,25,30,44)
    push=ramp(f,44,52)
    return (V(-5*strip,-9*gut-14*push,-11*gut-5*push),
            -.21*strip-.55*gut+.36*push,.22*gut,-.46*strip+.24*gut,
            -.21*gut+.32*push,.14*strip,
            V(-29-23*strip-22*push,30-12*push,129-27*gut-17*push),
            V(24+26*push,28-14*push,136-32*gut-25*push))


def bake(kind,clip,source,base,bones):
    curves={b:([],[],[]) for b in bones}
    rest={b:base.get_bone_pose(b) for b in bones}
    model={b:world(base,b) for b in bones}
    start={b:source.get_bone_pose(b) for b in bones}
    # The template compresses at 30 Hz. Keep an even number of 60 Hz intervals.
    frames=(CONTACTS[kind][-1]+11)//2*2
    for f in range(frames+1):
        shift,pitch,lean,yaw,nod,twist,right,left=action(kind,f)
        for b,(p,q,s) in curves.items():
            p.append(rest[b].translation)
            q.append(rest[b].rotation)
            s.append(rest[b].scale3d)
        curves['pelvis'][0][-1]=rest['pelvis'].translation+shift
        hip=axis(0,0,1,.36*yaw)
        curves['pelvis'][1][-1]=hip*rest['pelvis'].rotation
        chest=axis(0,1,0,lean)*axis(1,0,0,pitch)*axis(0,0,1,yaw)
        prev=hip
        for i,b in enumerate(BONES[2:],1):
            rot=hip.slerp_quat(chest,i/5)
            curves[b][1][-1]=(model[BONES[i]].rotation.inversed()*prev.inversed()*rot*model[b].rotation).normalized()
            prev=rot
        neck=model['spine_05'].rotation
        curves['neck_01'][1][-1]=(neck.inversed()*axis(0,0,1,twist)*axis(1,0,0,nod)*
                                  neck*rest['neck_01'].rotation).normalized()
        w=ramp(f,0,11 if kind!='Sweep' else 21)
        if kind=='Drive' and w<1:
            for b,(p,q,s) in curves.items():
                p[-1]=start[b].translation+(p[-1]-start[b].translation)*w
                q[-1]=start[b].rotation.slerp_quat(q[-1],w)
        for side,d,wrist in [('l',1,left),('r',-1,right)]:
            foot=world(source,'foot_'+side)
            step=ramp(f,5,22) if kind=='Drive' and d<0 else 0
            boot=foot.translation+(model['foot_'+side].translation-foot.translation)*step
            boot+=V(0,0,7*math.sin(math.pi*step))
            plant(curves,['root','pelvis','thigh_'+side,'calf_'+side,'foot_'+side],
                  boot,V(.30*d,1,0),w,foot.rotation)
            arm=BONES+[part+'_'+side for part in ('clavicle','upperarm','lowerarm','hand')]
            plant(curves,arm,wrist,V(.9*d,.1,-1),w)
    name='AS_LabFinish'+kind
    anim=write_clip(name,clip,curves,frames)
    first=pose(anim,0.)
    for b in ('head','hand_r','hand_l','foot_l','foot_r'):
        assert (world(first,b).translation-world(source,b).translation).length()<1,(kind,b)
    heads=[]
    for f in CONTACTS[kind]:
        hit=pose(anim,f/FPS)
        assert world(hit,'root').translation.length()<1
        assert abs(world(hit,'foot_l').translation.z-world(source,'foot_l').translation.z)<3,kind
        heads.append(round(world(hit,'head').translation.z))
    assert (world(pose(anim,frames/FPS),'head').translation-world(first,'head').translation).length()>12,kind
    assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
    u.log('LAB_FINISH saved '+name+' contact heights '+str(heads))


def build():
    folder='/Game/Characters/Mannequins/Anims/Unarmed/'
    clip=u.load_asset(folder+'Attack/MM_Attack_01')
    guard=pose(clip,0.)
    idle=pose(u.load_asset(folder+'MM_Idle'),0.)
    clash=pose(u.load_asset('/Game/OFFAIR/MotionLab/AS_LabBlueClash'),1.)
    bones=[str(b) for b in guard.get_bone_names() if not str(b).startswith(
        ('ik_','VB ','weapon_','interaction','center_of_mass'))]
    for kind in CONTACTS:
        base=idle if kind=='Sweep' else guard
        bake(kind,clip,clash if kind=='Drive' else base,base,bones)
    u.log('LAB_FINISH all saved')


if __name__=='__main__':
    build()
