using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Static course blocks. Cache their near edge once, independent of subsequent mouse movement.
    private FVector labRim, labRimForward;
    private bool labStepOver;

    private void BeginLabRim(FVector center,FVector half,double direction)
    {
        labRimForward = new FVector(direction,0,0);
        // Course_Top is a 1 cm finish above the colliding box.
        labRim = new FVector(center.X-direction*half.X,
            Math.Clamp(labFrom.Y,center.Y-half.Y+32,center.Y+half.Y-32),center.Z+half.Z+1);
    }

    private void ApplyLabRimView(ref FVector offset)
    {
        // The collision capsule clears the obstacle early. Approach the lip,
        // load the hands and lift the eye only after the second hand lands.
        var lens = bodyEye!;
        var baseEye = MathLibrary.TransformLocation(lens.AttachParent.GetSocketTransform(lens.AttachSocketName),originalEye);
        double t = LabCrossPhase;
        var start = baseEye+(labFrom-player!.ActorLocation);
        var end = start+(labTo-labFrom);
        if (labStepOver)
        {
            // One forward arc. The capsule's early rise and late drop are for clearance only.
            double arc = Math.Sin(Math.PI*t);
            var stride = start+(end-start)*SmoothLab(t);
            stride.Z += 56*arc*arc;
            offset += stride-baseEye;
            return;
        }
        double approach = RampLab(t,0,.26);
        double push = RampLab(t,.27,.64);
        double over = RampLab(t,.44,.86);
        double gap = Math.Clamp(FVector.Dot(labRim-start,labRimForward),32,47);
        var support = labRim-labRimForward*(gap-29*push)
            +new FVector(0,0,(labVault ? 23 : 16)+47*push);
        var path = start+(support-start)*approach;
        path.X += (end.X-path.X)*over;
        path.Z += (end.Z-path.Z)*RampLab(t,.47,.9);
        if (labVault) path.Z += 46*(RampLab(t,.43,.68)-RampLab(t,.68,1));
        offset += path-baseEye;
    }

    private double LabPalmWeight(int side)
    {
        double t = LabCrossPhase;
        double delay = side<0 ? 0 : .05;
        return RampLab(t,.015+delay,.22+delay)-RampLab(t,.48+delay,.72+delay);
    }

    private void PlantLabPalms()
    {
        if (!labClimbing || bodyEye is null || movingArms is null) return;
        bodyEye.GetCameraView(0,out var camera);
        const EBoneSpaces space = EBoneSpaces.WorldSpace;
        var up = new FVector(0,0,1);
        var forward = labRimForward;
        var right = FVector.Cross(up,forward);
        void Plant(int side,FName upper,FName lower,FName hand,FName middle,FName index,FName pinky)
        {
            double w = LabPalmWeight(side);
            if (w<=0) return;
            var outside = right*side;
            var heel = labRim+outside*(side<0 ? 22 : 21)+forward*(side<0 ? .4 : 1.3)+up*3.05;
            var flat = FVector.Normalize(forward-outside*.14-up*.095);
            void Solve(UPoseableMeshComponent mesh,bool near)
            {
                FVector Joint(FName bone) => mesh.GetBoneLocationByName(bone,space);
                FQuat Rotation(FName bone) => new(mesh.GetBoneRotationByName(bone,space));
                void Turn(FName bone,FVector from,FVector to)
                {
                    from = FVector.Normalize(from);
                    to = FVector.Normalize(to);
                    var q = new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
                    if (q.Length()>.0001)
                        mesh.SetBoneRotationByName(bone,new FRotator(FQuat.Normalize(q)*Rotation(bone)),space);
                }
                // Invert the owner lens at actual depth. Merely projecting to
                // matching pixels lets a fingertip float through the front face.
                FVector Point(FVector p) => near ? UGameplayStatics.TransformFirstPersonToWorld(camera,p,false) : p;
                var goal = Point(heel);
                var axis = Point(heel+flat)-goal;
                var palm = Joint(middle)-Joint(hand);
                var rest = MathLibrary.MakeRotFromXY(palm,Joint(index)-Joint(pinky)).ToQuaternion;
                var press = MathLibrary.MakeRotFromXY(axis,Point(heel-outside)-goal).ToQuaternion;
                var turn = press*FQuat.Inverse(rest);
                var wrist = Joint(hand)+(goal-Joint(hand))*w;
                wrist += up*(7*Math.Sin(Math.PI*w));
                var attitude = FQuat.Slerp(Rotation(hand),turn*Rotation(hand),w);
                var armStart = Joint(upper);
                if (near)
                {
                    var eye = bodyEye.GetSocketLocation(default);
                    var shoulder = Point(eye-forward*5+outside*19-up*23);
                    armStart += (shoulder-armStart)*w;
                    mesh.SetBoneLocationByName(upper,armStart,space);
                    // Compensate width and depth independently. Stretching the
                    // entire mesh along all axes makes the palm too wide.
                    double width = (Point(heel+right)-goal).Length();
                    double scale = 1+(width-1)*w;
                    mesh.SetBoneScaleByName(upper,mesh.GetBoneScaleByName(upper,space)*scale,space);
                }
                double a = (Joint(lower)-armStart).Length(), b = (Joint(hand)-Joint(lower)).Length();
                var ray = wrist-armStart;
                if (a<1 || b<1 || ray.Length()<.01) return;
                var direction = FVector.Normalize(ray);
                double reach = Math.Clamp(ray.Length(),Math.Abs(a-b)+.1,a+b-.06);
                // Advance the shoulder rather than stretching past full extension.
                armStart = wrist-direction*reach;
                mesh.SetBoneLocationByName(upper,armStart,space);
                double along = (a*a-b*b+reach*reach)/(2*reach);
                var pole = outside*.85-up-forward*.38;
                var bend = FVector.Normalize(pole-direction*FVector.Dot(pole,direction));
                var elbow = armStart+direction*along+bend*Math.Sqrt(Math.Max(0,a*a-along*along));
                Turn(upper,Joint(lower)-armStart,elbow-armStart);
                Turn(lower,Joint(hand)-Joint(lower),wrist-elbow);
                mesh.SetBoneRotationByName(hand,new FRotator(attitude),space);
                // Match every pad to the same plane, including the opposing thumb.
                FVector Rendered(FVector p) => near ? UGameplayStatics.TransformWorldToFirstPerson(camera,p,false) : p;
                void Lay(FName bone,FName next,FVector alongTop,double height)
                {
                    var p = Joint(bone);
                    var link = Joint(next)-p;
                    var start = Rendered(p);
                    double length = (Rendered(p+link)-start).Length();
                    var aim = start+FVector.Normalize(alongTop)*length;
                    aim.Z = labRim.Z+height;
                    var direction = FVector.Normalize(Point(aim)-p);
                    Turn(bone,link,FVector.Normalize(link)*(1-w)+direction*w);
                }
                var digits = side<0 ? leftDigits : rightDigits;
                for (int i=0;i<digits.Count;i++)
                {
                    var (first,second,third) = digits[i];
                    var alongTop = forward+outside*((i-1.5)*.095-.125);
                    Lay(first,second,alongTop,1.43);
                    Lay(second,third,alongTop,1.09);
                }
                var thumb = side<0 ? (A:new FName("thumb_01_l"),B:new FName("thumb_02_l"),C:new FName("thumb_03_l"))
                    : (A:new FName("thumb_01_r"),B:new FName("thumb_02_r"),C:new FName("thumb_03_r"));
                Lay(thumb.A,thumb.B,forward*.36-outside,1.93);
                Lay(thumb.B,thumb.C,forward*.84-outside,1.33);
            }
            Solve(movingArms,true);
            if (labWorldBody is not null) Solve(labWorldBody,false);
        }
        Plant(-1,"upperarm_l","lowerarm_l","hand_l","middle_01_l","index_01_l","pinky_01_l");
        Plant(1,"upperarm_r","lowerarm_r","hand_r","middle_01_r","index_01_r","pinky_01_r");
    }
}
