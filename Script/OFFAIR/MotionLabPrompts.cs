using UnrealSharp;
using UnrealSharp.CoreUObject;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    internal bool LabShowKeys => !labHideAttackText;
    internal bool LabCounterLive => counterLeft>0 && !labDodgeReturning;
    internal bool LabCounterFinish => LabCounterLive && slipExecution;
    internal float LabWindow => (float)Math.Clamp(counterLeft/(perfectSlip ? CounterDuration : CounterWindow),0,1);
    internal float LabCounterAngle => (float)GuardBearing(opponent);
    internal bool LabDodgeReady => LabMeleeEquipped && !LabDazed && !labCounterStrike &&
        !labDodgeMoving && dodgeCooldown<=0 && slipAge>=SlipLength && !labCasting &&
        !LabSwitching && !LabSliding && !labClimbing && !player!.CharacterMovement.IsFalling();
}

public partial class ARegionHUD
{
    private static readonly FLinearColor keyFace=new(.009f,.014f,.020f,.95f);
    private static readonly FLinearColor counterGold=new(1,.60f,.12f,1);

    // A keyboard cap or the actual pressed part of a mouse. All coordinates
    // use the HUD's virtual pixels so prompts and projected targets scale together.
    private float InputGlyph(string key,float x,float y,float h,FLinearColor ink)
    {
        bool mouse=key is "LMB" or "RMB" or "MMB" or "WHEEL" or "MOUSE";
        float font=h*.67f;
        float w=mouse ? h*.77f : Math.Max(h,WidthOf(key,font)+h*.44f);
        float top=y-h*.5f;
        if (mouse)
        {
            float mid=x+w/2;
            // Rounded silhouette with negative space around the active button.
            float r=w*.48f;
            for (int row=0;row<32;row++)
            {
                float v=h*(row+.5f)/32;
                float d=Math.Max(0,Math.Max(r-v,v-h+r));
                float span=MathF.Sqrt(Math.Max(0,r*r-d*d));
                float band=h/32+.5f;
                Box(mid-span,top+v,2*span,band,ink);
                float inner=span-h*.069f;
                if (inner<=0 || row<2 || row>=30) continue;
                Box(mid-inner,top+v,2*inner,band,keyFace);
                bool right=key=="RMB";
                if (row<14 && row>2 && (right || key=="LMB") && inner>h*.10f)
                    Box(mid+(right ? h*.06f : -inner+h*.026f),top+v,inner-h*.086f,band,ink);
            }
            Box(mid-1,top+1,2,h*.46f,ink);
            Box(x+1,top+h*.46f,w-2,2,ink);
            if (key is "MMB" or "WHEEL")
            {
                Box(mid-4,top+4,8,h*.42f,keyFace);
                Box(mid-2,top+5,4,h*.30f,ink);
                if (key=="WHEEL")
                    for (int side=-1;side<=1;side+=2)
                    {
                        float tip=y+side*(h*.5f+7);
                        Stroke(mid-5,tip-side*4,mid,tip,ink);
                        Stroke(mid+5,tip-side*4,mid,tip,ink);
                    }
            }
        }
        else
        {
            float cut=h*.13f;
            Box(x+1,top+1,w-2,h-2,keyFace);
            Outline(x,top,w,h,ink,cut);
            Label(key,x+w/2,y-1,font,ink,true);
            Box(x+cut,top+h-4,w-2*cut,3,ink);
        }
        return x+w;
    }

    // Short labels belong to static guides only. No controller legend at the feet.
    private float Guide(string key,string action,float x,float y,float size=28)
    {
        float end=InputGlyph(key,x,y,size,mint)+11;
        Label(action,end,y,size*.74f,white);
        return end+WidthOf(action,size*.74f)+25;
    }

    private void CueArc(float x,float y,float r,float start,float span,float width,FLinearColor ink)
    {
        int count=(int)Math.Ceiling(Math.Abs(span)*r/7);
        for (int i=0;i<count;i++)
        {
            float a=start+span*i/count,b=start+span*(i+1)/count;
            Stroke(x+r*MathF.Cos(a),y+r*MathF.Sin(a),x+r*MathF.Cos(b),y+r*MathF.Sin(b),ink,width);
        }
    }

    private void ActionBadge(string key,float x,float y,FLinearColor ink,float fraction=-1,float size=39)
    {
        float w=key is "LMB" or "RMB" or "MMB" ? size*.77f : Math.Max(size,WidthOf(key,size*.67f)+size*.44f);
        if (fraction>=0)
        {
            float radius=size*.81f;
            Dot(x,y,radius-1,keyFace);
            CueArc(x,y,radius,0,MathF.Tau,6,shadow);
            CueArc(x,y,radius,-MathF.PI*.5f,MathF.Tau*fraction,3.5f,ink);
        }
        InputGlyph(key,x-w/2,y,size,ink);
    }

    private void DrawCounterCue(ARegionLoopDirector stage)
    {
        float cx=viewW*.5f, cy=viewH*.5f;
        float a=stage.LabCounterAngle*MathF.PI/180;
        bool offscreen=Math.Abs(a)>.73f;
        float dx=offscreen ? MathF.Sin(a) : 1, dy=offscreen ? -MathF.Cos(a) : 0;
        float x=cx+dx*(offscreen ? 126 : 88), y=cy+dy*126;
        bool perfect=stage.LabPerfectCounter>0;
        var ink=stage.LabCounterFinish ? amber : perfect ? counterGold : white;
        if (offscreen)
        {
            float tip=58;
            for (int i=-1;i<=1;i+=2)
            {
                float tx=x+dx*tip,ty=y+dy*tip;
                Stroke(tx,ty,tx-12*dx+i*11*dy,ty-12*dy-i*11*dx,shadow,8);
                Stroke(tx,ty,tx-12*dx+i*11*dy,ty-12*dy-i*11*dx,ink,4);
            }
        }
        if (perfect)
        {
            // A white snap on contact splits into two gold arcs. The inner
            // clock stays at the actual input for the remainder of the window.
            float t=1-stage.LabPerfectCounter;
            float snap=Math.Min(1,t*2.8f);
            float r=46+30*(1-snap)*(1-snap);
            for (int i=0;i<2;i++)
            {
                float start=i*MathF.PI-.89f+(1-snap)*.52f;
                float sweep=1.78f*Math.Min(1,stage.LabWindow*3);
                CueArc(x,y,r,start,sweep,7,shadow);
                CueArc(x,y,r,start,sweep,4,snap<.43f ? white : counterGold);
            }
        }
        if (stage.LabShowKeys)
            ActionBadge(stage.LabCounterFinish ? "E" : "LMB",x,y,ink,stage.LabWindow,perfect ? 46 : 40);
    }

    private void DrawContextCue(ARegionLoopDirector stage)
    {
        if (stage.LabCounterLive) { DrawCounterCue(stage); return; }
        if (stage.LabSignalLocked) return;
        string text=stage.PromptText;
        if (string.IsNullOrEmpty(text)) return;
        float x=viewW*.5f+83,y=viewH*.5f;
        if (text.StartsWith("[E]") && text.EndsWith("finish",StringComparison.OrdinalIgnoreCase))
        {
            var mark=Project(stage.LabLockPoint,true);
            float mx=(float)mark.X/unit,my=(float)mark.Y/unit;
            if (mx>52 && mx<viewW-130 && my>64 && my<viewH-64)
            {
                x=mx+79;
                y=my;
            }
            ActionBadge("E",x,y,amber);
            return;
        }
        // Only show the relevant key. The ordinary strike legend lives in the
        // help sheet. The directional tell owns Ctrl during the wind-up.
        if (text.StartsWith("[CTRL]") || text.StartsWith("[LMB]  Strike")) return;
        if (text.StartsWith("[HOLD E]"))
            ActionBadge("E",x,y,amber,stage.LabCarryFraction);
        else if (text.StartsWith("[E]  Break"))
        {
            ActionBadge("E",x,y,amber);
            ActionBadge("LMB",x+68,y,white,0,33);
        }
        else if (text.StartsWith("[Release LMB]")) ActionBadge("LMB",x,y,amber,1);
        else if (text.StartsWith("[LMB]")) ActionBadge("LMB",x,y,white);
        else if (text.StartsWith("[SPACE]")) ActionBadge("SPACE",x+25,y,white,-1,31);
        else if (text.StartsWith("[E]")) ActionBadge("E",x,y,mint);
        else if (text.StartsWith("[Q]")) ActionBadge("Q",x,y,mint);
        else if (text.StartsWith("[C]")) ActionBadge("C",x,y,white);
        else if (text.StartsWith("[F]")) ActionBadge("F",x,y,amber);
        else Label(text,48,197,21,white);
    }

    private void DrawControlCard()
    {
        float x=viewW*.5f-470,y=viewH*.5f-280;
        Box(x,y,940,560,keyFace);
        Box(x,y,940,3,mint);
        Label("OFFAIR     /     CONTROLS",x+36,y+42,25,mint);
        Guide("TAB","Close",x+773,y+42);
        void Row(int row,string a,string desc,string b,string action,string c,string title)
        {
            float line=y+110+row*59;
            Guide(a,desc,x+38,line);
            Guide(b,action,x+329,line);
            Guide(c,title,x+625,line);
        }
        Row(0,"WASD","Move","LMB","Strike / counter","TAB","Hold for gear");
        Row(1,"SHIFT","Sprint","LMB","Hold for heavy","RMB","Switch wheel");
        Row(2,"C","Sneak / slide","CTRL","Dodge","1","Fists");
        Row(3,"SPACE","Jump / vault","E","Break / finish","3","HUSH");
        Row(4,"Q","Throw / disconnect","F","Rear takedown","R","Reload");
        Row(5,"E","Use / hack","MMB","Lock on","I","Infinite reserve");
        Row(6,"E","Hold to carry / recover","WHEEL","Cycle target","O","Settings");
        Row(7,"RMB","Aim","H","Combat cues","BACKSPACE","Reset");
    }
}
