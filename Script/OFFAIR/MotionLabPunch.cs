using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private enum LabPunch { Plain, Blue, Red }
    private LabPunch labPunch;
    private UPointLightComponent? labPunchLight;
    private bool labSlipReady, labSlipping;
    private double labGuardStun, labReturnStep;
    private const double GuardStunTime = .35;
    private const float PunchDamage = 20, RedDamage = 30, RedChip = 8;
    private bool LabDazed => labGuardStun>0;
    internal bool LabDodgeCounter => LabPerfect && labPunch==LabPunch.Red;
    internal float LabStagger => (float)(labGuardStun/GuardStunTime);

    private LabPunch RollLabPunch()
    {
        var weights = LabAttackWeights;
        double plain = Math.Max(0,weights.X), blue = Math.Max(0,weights.Y), red = Math.Max(0,weights.Z);
        if (plain+blue+red<=0) (plain,blue,red) = (2,1,1);
        double roll = Random.Shared.NextDouble()*(plain+blue+red);
        return roll<plain ? LabPunch.Plain : roll<plain+blue ? LabPunch.Blue : LabPunch.Red;
    }

    private void BuildLabWarning(ASkeletalMeshActor guard)
    {
        labPunch = LabPunch.Plain;
        labSlipReady = labSlipping = false;
        labPunchGlow ??= new TStrongObjectPtr<UTexture2D>(MakePunchGlow());
        labPunchLight = guard.AddComponentByClass<UPointLightComponent>(true,FTransform.Identity,c =>
        {
            c.Mobility = EComponentMobility.Movable;
            c.CastShadows = false;
            c.IntensityUnits = ELightUnits.Candelas;
            c.AttenuationRadius = 86;
            c.Intensity = 0;
        });
    }

    private bool ShowingLabPunch => labPunchSide!=0 && labPunch!=LabPunch.Plain
        && labPunchTime<PunchContact && labStun<=0 && !labSentryDown && !ExecutingSentry
        && Alive(labSentry) && !labSentry!.ActorHiddenInGame;

    private double LabPunchBeat => RampLab(labPunchTime,PunchContact-ParryLead-.055,PunchContact-ParryLead);
    private double LabTellFlash => 1-RampLab(labPunchTime,.035,LabTellLead+.04);

    private void UpdateLabWarning()
    {
        if (labPunchLight is not { } light || !SystemLibrary.IsValid(light)) return;
        // Full colour from the first frame. A second accent signals the timing window.
        light.Intensity = ShowingLabPunch ? (float)(14+21*LabTellFlash+27*LabPunchBeat) : 0;
    }

    // The far fist can tuck behind the torso. Keep the colour readable at
    // its projected position, but never reveal the attack through cover.
    private TStrongObjectPtr<UTexture2D>? labPunchGlow;
    private static UTexture2D MakePunchGlow()
    {
        const int size=64;
        var pixels=new byte[18+size*size*4];
        pixels[2]=2; pixels[12]=pixels[14]=size; pixels[16]=32; pixels[17]=40;
        for (int y=0;y<size;y++)
        for (int x=0;x<size;x++)
        {
            double u=2*(x+.5)/size-1, v=2*(y+.5)/size-1;
            int p=18+4*(y*size+x);
            pixels[p]=pixels[p+1]=pixels[p+2]=255;
            pixels[p+3]=(byte)(255*Math.Exp(-5*(u*u+v*v)));
        }
        return RenderingLibrary.ImportBufferAsTexture2D(pixels);
    }

    internal UTexture2D? LabPunchGlow(out FVector hand,out bool red,out float beat)
    {
        hand=default;
        red=labPunch==LabPunch.Red;
        beat=(float)Math.Max(.84*LabTellFlash,LabPunchBeat);
        if (!ShowingLabPunch || !Alive(controller) || labManny is null) return null;
        hand=labManny.GetSocketLocation(CurrentBeat.Socket);
        // Start on the shoulder even if the chambered hand is outside the frame.
        {
            var shoulder=labManny.GetSocketLocation(CurrentBeat.Side>0 ? "upperarm_r" : "upperarm_l");
            if (CurrentBeat.Move==GuardMove.Press)
            {
                shoulder=(shoulder+labManny.GetSocketLocation("upperarm_l"))*.5;
                hand=(hand+labManny.GetSocketLocation("hand_l"))*.5;
            }
            hand=shoulder+(hand-shoulder)*RampLab(labPunchTime,PunchContact-.135,PunchContact-.045);
        }
        controller!.GetPlayerViewPoint(out var eye,out var view);
        if (FVector.Dot(hand-eye,MathLibrary.GetForwardVector(view))<=0 || (hand-eye).Length()>380
            || !ClearLabSight(eye,hand)) return null;
        return labPunchGlow?.Value;
    }

    private string LabPunchHint(string block)
    {
        string side = CurrentBeat.Move switch
        {
            GuardMove.PlantedHeel => "High kick",
            GuardMove.Fan => "Backfist punch",
            GuardMove.Hook => "Hook punch",
            GuardMove.Thrust => "Spear palm",
            GuardMove.Split => "Chopping palm",
            GuardMove.Wheel => "Sweeping kick",
            GuardMove.FrontKick => "Front kick",
            GuardMove.Elbow => "Elbow strike",
            GuardMove.Knee => "Knee strike",
            GuardMove.Reel => "Rising punch",
            GuardMove.Brush => "Brush palm",
            GuardMove.Whip => "Whip punch",
            GuardMove.Press => "Twin palms",
            GuardMove.Hammer => "Heavy punch",
            GuardMove.Jab => "Quick punch",
            _ => labPunchSide>0 ? "Right punch" : "Left punch"
        };
        bool now = labPunchTime>=PunchContact-ParryLead;
        return labPunch switch
        {
            LabPunch.Blue => $"{side}   /   BLUE   {block}  "+(now ? "Parry now" : "Time your block"),
            LabPunch.Red => $"{side}   /   RED   [SHIFT]  "+(now ? "Dodge now" : "Dodge"),
            _ => $"{side}   /   {block}  Guard"
        };
    }

    // Own one move lock only. Looking around and resetting remain available.
    private void SetLabGuardStun(double seconds)
    {
        if (LabDazed != (seconds>0) && Alive(controller)) controller!.IgnoreMoveInput = seconds>0;
        labGuardStun = seconds;
        if (seconds<=0) return;
        player!.CharacterMovement.StopMovementImmediately();
        player.StopJumping();
        labBlockButton.ConsumeHold();
        labWaitForAimUp = labAimButton.Held;
        CancelLabSignal();
    }

    private void ResolveLabPunch(bool exposed,bool facing,FVector toBody)
    {
        // The player may already have moved out of the cone at contact. Only an
        // actual dash launched while threatened in the late red window qualifies.
        bool evade = labPunch==LabPunch.Red && labSlipping && labDashing;
        labSlipping = labSlipReady = false;
        bool parry = labPunch==LabPunch.Blue && labParryArmed && facing;
        labParryArmed = false;
        if (evade)
        {
            labContact = GuardContact.Evaded;
            labBlocks = 0;
            if (labSlipCue?.Value is { } slip) UGameplayStatics.SpawnSound2D(slip,.90f,.95f);
            BeginLabCounter();
            return;
        }
        if (!exposed) return;
        bool block = facing && (labBlockButton.Held || parry);
        bool red = labPunch==LabPunch.Red;
        labContact = !block ? GuardContact.Hit : red ? GuardContact.Broken
            : parry ? GuardContact.Parried : GuardContact.Block;
        labBlocks = labContact==GuardContact.Block ? labBlocks+1 : 0;
        if (block)
        {
            CatchLabStrike(parry,red);
            labBlockBeat = .22;
            if (parry) BeginLabCounter();
            if (red) SetLabGuardStun(GuardStunTime);
        }
        else player!.LaunchCharacter(FVector.Normalize(toBody)*(CurrentBeat.Heavy ? 610 : 470),true,false);
        // Twin palms drive straight back. Keep the lead side for the counter.
        StartLabImpact(!block ? LabImpact.Hurt : parry ? LabImpact.Parry : LabImpact.Block,
            CurrentBeat.Move==GuardMove.Press ? 0 : labPunchSide);
        if (block && !red) bodyMotion?.Impulse(.42);
        else ApplyRegionDamage(block ? RedChip : red ? RedDamage : PunchDamage,AttemptId);
    }

    // A full dodge can put the target beyond jab range. Close only on a fresh
    // counter click, sweeping the actual capsule and rechecking sight every tick.
    private bool CanReturnToLabSentry(FVector chest,double distance,double height)
    {
        if (distance<1 || distance>380 || height<=35 || height>=145
            || player!.CharacterMovement.IsFalling()) return false;
        var eye = bodyEye!.GetSocketLocation(default);
        return FVector.Dot(MathLibrary.GetForwardVector(controller!.ControlRotation),chest-eye)>0
            && ClearLabSight(eye,chest);
    }

    private bool StepToLabSentry(FVector chest,FVector toBody,double dt)
    {
        labReturnStep += dt;
        if (labReturnStep>.32) { StopLabCounter(); return false; }
        var body = player!;
        body.CharacterMovement.StopMovementImmediately();
        double advance = Math.Min(Math.Max(0,toBody.Length()-106),dt*1350);
        if (advance>0)
        {
            var goal = body.ActorLocation-FVector.Normalize(toBody)*advance;
            body.SetActorLocation(goal,true,out _,false);
            if ((body.ActorLocation-goal).Length()>3) { StopLabCounter(); return false; }
        }
        var look = MathLibrary.FindLookAtRotation(bodyEye!.GetSocketLocation(default),chest);
        var view = controller!.ControlRotation;
        double amount = Math.Min(1,dt/Math.Max(dt,.11-labReturnStep));
        view.Yaw += Math.IEEERemainder(look.Yaw-view.Yaw,360)*amount;
        view.Pitch += Math.IEEERemainder(look.Pitch-view.Pitch,360)*amount;
        controller.ControlRotation = view;
        var guard = labSentry!;
        var turn = guard.ActorRotation;
        turn.Yaw += Math.IEEERemainder(MathLibrary.MakeRotFromX(toBody).Yaw-90-turn.Yaw,360)*amount;
        guard.SetActorRotation(turn,false);
        if (labReturnStep<.1 || toBody.Length()-advance>112) return false;
        // Start measuring mouse pull-away from the committed view. Camera motion
        // during the step is not a player turn and must not cancel the uppercut.
        labAssistedView = view;
        labAssisting = true;
        labAssistDelay = labReturnStep = 0;
        return true;
    }
}

public partial class ARegionHUD
{
    // A short, expanding metal flash on the contact point. The counter prompt
    // remains still and readable as the hot streaks arc away from the block.
    private void DrawLabClash(ARegionLoopDirector stage)
    {
        float fade=stage.LabClash(out var point,out float power);
        if (fade<=0 || stage.LabDashStreak is not { } streak || stage.LabClashGlow is not { } glow) return;
        var p=Project(point,true);
        float x=(float)p.X, y=(float)p.Y, age=1-fade;
        float r=unit*(44+125*power)*fade;
        DrawTexture(glow,x-r,y-r,2*r,2*r,0,0,1,1,new FLinearColor(1,.42f,.058f,power*fade));
        DrawTexture(glow,x-1.6f*r,y-r*.1f,3.2f*r,.2f*r,0,0,1,1,new FLinearColor(1,.87f,.48f,fade*fade));
        for (int i=0;i<28*power;i++)
        {
            float angle=i*2.39996f;
            int lane=(i*11)%17;
            float radius=unit*(9+age*(78+lane*17)*power);
            float span=unit*(37+lane*5)*fade*power;
            float height=unit*(5+lane%6);
            float dx=MathF.Cos(angle),dy=MathF.Sin(angle);
            var ink=new FLinearColor(1,.34f+lane*.029f,.04f+lane*.017f,fade);
            DrawTexture(streak,x+radius*dx-span*.5f,y+radius*dy+unit*42*age*age-height*.5f,
                span,height,0,0,1,1,ink,EBlendMode.BLEND_Translucent,1,false,
                angle*180/MathF.PI,new FVector2D(.5,.5));
        }
    }

    private void DrawLabPunch(ARegionLoopDirector stage)
    {
        if (stage.LabPunchGlow(out var hand,out bool red,out float beat) is not { } glow) return;
        var p=Project(hand,true);
        float x=(float)p.X, y=(float)p.Y, r=unit*(95+38*beat);
        var ink=red ? new FLinearColor(1,.008f,.002f,.86f) : new FLinearColor(.006f,.22f,1,.90f);
        DrawTexture(glow,x-r,y-r,r*2,r*2,0,0,1,1,ink);
        DrawTexture(glow,x-r*.63f,y-r*.10f,r*1.26f,r*.20f,0,0,1,1,
            new FLinearColor(1,1,1,.5f+.42f*beat));
    }
}
