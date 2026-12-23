"""Motion Lab reactions. Use -LabHandPairOnly for elbow/palms or -LabShortPunchOnly for the inch punch."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from build_lab_flows import BONES, FPS, V, axis, pose, world, plant, ramp, write_clip

# Frames are shared with MotionLabFinishes on the local action clock.
CONTACTS={'ShortPunch':(13,41),'FrontKick':(15,43),
          'Elbow':(13,41),'DoublePalm':(15,43),'Chop':(12,40),'Knee':(14,39)}
REAR={'Chop','Knee'}


def action(kind,f):
    def wave(a,b,c,d):
        return ramp(f,a,b)-ramp(f,c,d)
    # Hip translation, spine pitch / lean / yaw, neck pitch / twist, then
    # wrist goals in guard space. A positive spine pitch opens the chest.
    if kind=='ShortPunch':
        # Open the centre line, then let the captured wrist pull the
        # shoulders ahead of the feet. Show compression before the recoil.
        slap=wave(12,19,24,36)
        pull=wave(17,33,41,51)
        compress=wave(37,41,41,45)
        rib=ramp(f,41,48)
        hip=ramp(f,44,51)
        head=ramp(f,43,50)
        return (V(-4*slap+4*pull-3*hip,9*pull-14*hip,-6*pull-4*hip),
                -.12*slap-.24*pull+.12*compress+.51*rib,-.19*slap+.11*pull-.13*rib,
                .57*slap-.32*pull+.18*compress+.26*hip,
                -.14*pull-.21*compress+.45*head,-.32*slap+.18*head,
                V(-9-30*slap-17*pull-34*hip,53-13*slap+5*pull-37*hip,149-20*slap-32*pull-41*hip),
                V(21+9*slap+32*rib,30+7*pull-25*rib,142-15*slap-8*pull-33*head))
    if kind=='FrontKick':
        # The forearms part before the kick. Start to step in against the
        # intercept, then break the stance backwards from the waist.
        catch=wave(14,24,28,42)
        open_guard=ramp(f,14,29)
        step=wave(20,37,43,52)
        kick=ramp(f,43,50)
        return (V(6*catch,8*step-17*kick,-6*step-6*kick),
                -.24*step+.52*kick,.11*catch,-.49*catch+.28*kick,
                -.17*step+.48*kick,.28*catch,
                V(-23-20*open_guard,44-31*kick,140+14*catch-32*kick),
                V(11+37*open_guard,52-14*open_guard-28*kick,142+9*catch-27*kick))
    if kind=='Elbow':
        # Right wrist is led down/out. The shoulder follows the wrist, then
        # the ribs turn away from the rising elbow before the head catches up.
        catch=wave(10,14,15,23)
        pull=wave(13,29,38,50)
        turn=wave(21,36,39,48)
        hit=ramp(f,41,48)
        snap=ramp(f,42,51)
        return (V(-6*pull-6*hit,8*turn-7*hit,-8*pull+4*hit),
                -.22*pull+.39*hit,-.15*turn-.27*hit,
                -.53*pull+.85*hit,-.11*turn+.23*snap,.18*pull-.65*snap,
                V(-14+8*catch-26*pull-22*hit,52+7*pull-29*hit,145-44*pull-16*hit),
                V(22-12*turn+14*hit,31+13*turn-16*hit,142-10*turn-26*snap))
    if kind=='DoublePalm':
        # An alternating outside brush opens a diagonal corridor. The upper
        # palm tips the shoulders, the waist and head lag on the recoil.
        left=wave(11,20,25,35)
        right=wave(16,25,30,40)
        wind=wave(13,25,28,42)
        brace=wave(20,38,42,50)
        chest=ramp(f,43,50)
        hips=ramp(f,45,53)
        return (V(-5*wind+3*brace,6*brace-11*hips,-6*brace-5*hips),
                -.15*brace+.60*chest,.14*wind-.13*chest,
                -.44*wind+.24*brace-.24*hips,-.17*brace+.33*hips,-.26*wind+.36*chest,
                V(-12-29*right-17*brace-20*hips,45-11*right-15*chest,141-33*right-23*brace-24*hips),
                V(12+32*left+15*brace+24*hips,51-13*left-23*chest,140+13*left-16*brace-25*hips))
    if kind=='Chop':
        # Left shoulder is pulled back towards the crouching player. The
        # exposed right side of the neck takes the knife-hand strike.
        pull=ramp(f,12,30)
        turn=ramp(f,16,32)
        snap=ramp(f,40,47)
        return (V(6*pull+10*snap,-8*pull,-11*pull-19*snap),
                .27*pull-.46*snap,.22*turn+.41*snap,-.54*turn+.23*snap,
                -.18*turn-.34*snap,-.32*turn+.62*snap,
                V(-26-14*turn,10+32*pull,86+28*pull-17*snap),
                V(27+17*turn,-6-23*pull,83+19*turn-12*snap))
    # Both shoulders are caught before the backward tug. The instant the
    # torso opens, the knee drives the trunk forward out of the grip.
    tug=ramp(f,14,31)
    brace=wave(14,24,29,39)
    knee=ramp(f,39,46)
    return (V(4*brace,-11*tug+19*knee,-12*tug-10*knee),
            .38*tug-.84*knee,.10*brace,-.25*brace,
            .19*tug-.37*knee,.18*brace,
            V(-24-22*tug,6+23*tug,85+28*tug+13*brace),
            V(25+24*tug,8+17*tug,87+32*tug))


def bake(kind,clip,base,bones):
    curves={b:([],[],[]) for b in bones}
    rest={b:base.get_bone_pose(b) for b in bones}
    model={b:world(base,b) for b in bones}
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
        w=ramp(f,0,13 if kind in REAR else 10)
        for side,d,wrist in [('l',1,left),('r',-1,right)]:
            foot=model['foot_'+side]
            boot=foot.translation
            plant(curves,['root','pelvis','thigh_'+side,'calf_'+side,'foot_'+side],
                  boot,V(.30*d,1,0),w,foot.rotation)
            arm=BONES+[part+'_'+side for part in ('clavicle','upperarm','lowerarm','hand')]
            plant(curves,arm,wrist,V(.9*d,.1,-1),w)
    name='AS_LabFinish'+('InchStrike' if kind=='ShortPunch' else kind)
    anim=write_clip(name,clip,curves,frames)
    first=pose(anim,0.)
    for b in ('head','hand_r','hand_l','foot_l','foot_r'):
        assert (world(first,b).translation-model[b].translation).length()<1,(kind,b)
    heads=[]
    for f in CONTACTS[kind]:
        hit=pose(anim,f/FPS)
        assert world(hit,'root').translation.length()<1
        for foot in ('foot_l','foot_r'):
            assert (world(hit,foot).translation-model[foot].translation).length()<4,(kind,foot,f)
        heads.append(round(world(hit,'head').translation.z))
    assert (world(pose(anim,frames/FPS),'head').translation-world(first,'head').translation).length()>12,kind
    if kind=='ShortPunch':
        def depth(f,b):
            return world(pose(anim,f/FPS),b).translation.y
        assert depth(41,'spine_04')>depth(50,'spine_04')+25
        assert depth(41,'head')>depth(50,'head')+36
    assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
    u.log('LAB_FINISH saved '+name+' contact heights '+str(heads))


def build():
    folder='/Game/Characters/Mannequins/Anims/Unarmed/'
    clip=u.load_asset(folder+'Attack/MM_Attack_01')
    guard=pose(clip,0.)
    idle=pose(u.load_asset(folder+'MM_Idle'),0.)
    bones=[str(b) for b in guard.get_bone_names() if not str(b).startswith(
        ('ik_','VB ','weapon_','interaction','center_of_mass'))]
    flags=u.SystemLibrary.get_command_line().lower().split()
    selected=(('Elbow','DoublePalm') if '-labhandpaironly' in flags else
              ('ShortPunch',) if '-labshortpunchonly' in flags else CONTACTS)
    for kind in selected:
        bake(kind,clip,idle if kind in REAR else guard,bones)
    u.log('LAB_FINISH all saved')


if __name__=='__main__':
    build()
