using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private double CutContact => labCounterStrike ? .235 : .175;
    private double CutLength => labCounterStrike ? .56 : .425;
    private int labNextCut = 1;
    private static readonly FVector BladeRestWrist = new(35,21.5,-14.5);
    private static readonly FQuat BladeRestPalm = new FRotator(6,-13,-20).ToQuaternion;

    // Both directions use the same right-hand grip. The wrist drives the blade
    // socket, and the existing palm-guided arm solve carries the twist to the elbow.
    private LabHand PoseLabCut(LabHand pose)
    {
        double guard = SmoothLab(labHighGuard);
        double load = LabGuardLoad;
        var ready = BladeRestWrist+new FVector(0,0,2.25+.25*Math.Sin(labTime*3));
        var cover = new FVector(24,13,-7)+new FVector(-2,-2,-3)*load;
        var wrist = ready+(cover-ready)*guard;
        var palm = FQuat.Slerp(BladeRestPalm,new FRotator(18,-28,16).ToQuaternion,guard);
        // Leave the first cut low across the body briefly. A quick backhand
        // then starts here rather than crossing the frame twice between hits.
        double carry = labStrikeSide==0 ? (labNextCut<0 ? RampLab(labReadyTime,0,.19) : 0)
            : labStrikeSide>0 ? RampLab(labStrikeAge,.25,CutLength)
            : labJabFlow*(1-RampLab(labStrikeAge,0,.10));
        if (LabCounterJab) carry=0;
        carry *= labRebounded && labStrikeSide>0 ? 0 : 1-guard;
        wrist += (new FVector(33,-6,-26)-wrist)*carry;
        palm = FQuat.Slerp(palm,new FRotator(0,-19,-14).ToQuaternion,carry);
        if (labStrikeSide!=0 && !LabCounterJab)
        {
            double hit = LabStrikeContact;
            double t = labStrikeAge;
            // A short catch at contact is visual only. It cannot re-trigger the hit.
            if (labImpact==LabImpact.Cut && t>hit)
                t -= Math.Min(.032,t-hit)*(1-RampLab(t-hit,.032,.122));
            bool right = labStrikeSide>0;
            // The basic cuts both travel down. Lift the forearm on the starting
            // side, drive through the centre and finish below the opposite corner.
            double wind = labCounterStrike ? .142 : right ? .085 : .10;
            double end = hit+(right ? .095 : .088);
            double weight = RampLab(t,0,wind)-RampLab(t,end,LabStrikeLength);
            double sweep = RampLab(t,wind,end);
            // The guard arrests the diagonal. Recoil towards the striking
            // shoulder instead of letting the knife pass through both forearms.
            bool caught=labRebounded && t>=hit;
            if (caught) sweep=RampLab(hit,wind,end)*(1-.66*RampLab(t,hit+.028,hit+.116));
            double drive = 4*sweep*(1-sweep);
            var from = right ? new FVector(25,34,2) : new FVector(42,-10,7);
            var to = right ? new FVector(32,-15,-32) : new FVector(31,34,-23);
            if (labBlueStrike)
            {
                if (labJoint==WeakJoint.Chest)
                {
                    from=new FVector(19,18,-9);
                    to=new FVector(43,4,-6);
                }
                else if (labJoint is WeakJoint.KneeL or WeakJoint.KneeR)
                {
                    from=new FVector(22,19,4);
                    to=new FVector(38,3,-27);
                }
                else
                {
                    from.Z-=7;
                    to.Z+=15;
                }
            }
            if (labCounterStrike)
            {
                from=new FVector(21,32,9);
                to=new FVector(34,-20,-21);
            }
            var arc = from+(to-from)*sweep+new FVector(11,right ? -4 : 3,right ? 2 : 4)*drive;
            if (labCounterStrike) arc.X+=6*drive;
            if (caught) arc.X-=8*RampLab(t,hit,hit+.09);
            wrist += (arc-wrist)*weight;
            var startPalm = right ? new FRotator(17,7,11) : new FRotator(39,-34,-75);
            var endPalm = right ? new FRotator(-8,-30,4) : new FRotator(-8,-8,-42);
            var turn = FQuat.Slerp(startPalm.ToQuaternion,endPalm.ToQuaternion,sweep);
            palm = FQuat.Slerp(palm,turn,weight);
        }
        wrist+=LabDeflectWrist(1)+LabBrokenWrist(1);
        double amount = SmoothLab(labGuard);
        return pose with {
            Wrist = pose.Wrist+(wrist-pose.Wrist)*amount,
            Token = 1, Fist = 0, Gesture = 0, Open = 0,
            PistolPalm = FQuat.Slerp(BladeRestPalm,palm,amount)
        };
    }
}
