using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double CutContact = .175, CutLength = .425, RiposteContact = .235, RiposteLength = .59;
    private int labNextCut = 1;
    private static readonly FVector BladeRestWrist = new(35,21.5,-14.5);
    private static readonly FQuat BladeRestPalm = new FRotator(6,-13,-20).ToQuaternion;

    // Both directions use the same right-hand grip. The wrist drives the blade
    // socket, and the existing palm-guided arm solve carries the twist to the elbow.
    private LabHand PoseLabCut(LabHand pose)
    {
        double guard = SmoothLab(labHighGuard);
        double load = LabGuardLoad;
        var ready = BladeRestWrist+new FVector(0,0,.25*Math.Sin(labTime*3));
        var cover = new FVector(24,13,-7)+new FVector(-2,-2,-3)*load;
        var wrist = ready+(cover-ready)*guard;
        var palm = FQuat.Slerp(BladeRestPalm,new FRotator(18,-28,16).ToQuaternion,guard);
        // Leave the first cut low across the body briefly. A quick backhand
        // then starts here rather than crossing the frame twice between hits.
        double carry = labStrikeSide==0 ? (labNextCut<0 ? RampLab(labReadyTime,0,.19) : 0)
            : labCounterStrike ? 0 : labStrikeSide>0 ? RampLab(labStrikeAge,.25,CutLength)
            : labJabFlow*(1-RampLab(labStrikeAge,0,.10));
        carry *= 1-guard;
        wrist += (new FVector(33,-6,-26)-wrist)*carry;
        palm = FQuat.Slerp(palm,new FRotator(0,-19,-14).ToQuaternion,carry);
        if (labStrikeSide!=0)
        {
            double hit = LabStrikeContact;
            double t = labStrikeAge;
            // A short catch at contact is visual only. It cannot re-trigger the hit.
            if (labImpact is LabImpact.Cut or LabImpact.Riposte && t>hit)
                t -= Math.Min(.032,t-hit)*(1-RampLab(t-hit,.032,.122));
            bool rise = labCounterStrike;
            bool right = labStrikeSide>0;
            // The basic cuts both travel down. Lift the forearm on the starting
            // side, drive through the centre and finish below the opposite corner.
            double wind = rise ? .115 : right ? .085 : .10;
            double end = hit+(rise ? .135 : right ? .095 : .088);
            double weight = RampLab(t,0,wind)-RampLab(t,end,LabStrikeLength);
            double sweep = RampLab(t,wind,end);
            double drive = 4*sweep*(1-sweep);
            var from = rise ? new FVector(26,right ? 18 : -6,-24)
                : right ? new FVector(25,34,2) : new FVector(42,-10,7);
            var to = rise ? new FVector(29,right ? -7 : 19,1)
                : right ? new FVector(32,-15,-32) : new FVector(31,34,-23);
            var arc = from+(to-from)*sweep+new FVector(11,rise ? 0 : right ? -4 : 3,rise || right ? 2 : 4)*drive;
            wrist += (arc-wrist)*weight;
            var startPalm = rise ? new FRotator(-17,right ? -9 : -42,-22*labStrikeSide)
                : right ? new FRotator(17,7,11) : new FRotator(39,-34,-75);
            var endPalm = rise ? new FRotator(15,right ? -43 : 4,-22*labStrikeSide)
                : right ? new FRotator(-8,-30,4) : new FRotator(-8,-8,-42);
            var turn = FQuat.Slerp(startPalm.ToQuaternion,endPalm.ToQuaternion,sweep);
            if (rise) turn = new FRotator(-7*drive,0,0).ToQuaternion*turn;
            palm = FQuat.Slerp(palm,turn,weight);
        }
        double amount = SmoothLab(labGuard);
        return pose with {
            Wrist = pose.Wrist+(wrist-pose.Wrist)*amount,
            Token = 1, Fist = 0, Gesture = 0, Open = 0,
            PistolPalm = FQuat.Slerp(BladeRestPalm,palm,amount)
        };
    }
}
