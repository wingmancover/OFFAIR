using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Remember the original bearing, not the moving attacker. Turning the
    // camera after a hit moves the pointer without tracking through cover.
    private double injuryYaw;
    private float injuryHealth;
    private bool injuryDirected;
    internal bool LabInjuryHeavy { get; private set; }
    internal float LabInjuryAge { get; private set; }
    internal float LabInjuryAngle => (float)(injuryYaw-controller!.ControlRotation.Yaw);
    internal bool LabInjuryDirected => injuryDirected && Alive(controller);
    internal float LabCriticalPulse => Health is >0 and <=30
        ? (float)((.21+.20*(1-Health/30))*(1+.29*Math.Cos(labTime*5.8))) : 0;

    private TStrongObjectPtr<UTexture2D>? injuryEdge,injuryDrops,threatArc,threatDial;
    internal UTexture2D? LabThreatDial => threatDial?.Value;
    internal UTexture2D? LabInjuryEdge => injuryEdge?.Value;
    internal UTexture2D? LabInjuryDrops => injuryDrops?.Value;
    internal UTexture2D? LabThreatArc => threatArc?.Value;

    private void ClearLabInjury()
    {
        injuryHealth=Health;
        LabInjuryAge=2;
        injuryDirected=LabInjuryHeavy=false;
        injuryYaw=0;
    }

    private void RecordLabInjury(FVector source,bool heavy)
    {
        injuryHealth=Health;
        LabInjuryAge=0;
        LabInjuryHeavy=heavy;
        injuryDirected=source.Length()>1;
        injuryYaw=Math.Atan2(source.Y,source.X)*180/Math.PI;
    }

    private void TickLabInjury(double dt)
    {
        if (RemoteActive || ExecutingSentry || Health<=0) { ClearLabInjury(); return; }
        if (Health<injuryHealth) RecordLabInjury(default,false);
        injuryHealth=Health;
        LabInjuryAge=Math.Min(2,LabInjuryAge+(float)dt);
    }

    // These transient textures are created once for the lab, never on hit.
    private void BuildLabInjury()
    {
        static byte[] Sheet(int w,int h)
        {
            var data=new byte[18+w*h*4];
            data[2]=2;
            data[12]=(byte)(w&255); data[13]=(byte)(w>>8);
            data[14]=(byte)(h&255); data[15]=(byte)(h>>8);
            data[16]=32; data[17]=40;
            return data;
        }
        static void Ink(byte[] data,int i,int red,int green,int blue,double alpha)
        {
            int p=18+i*4;
            int a=(int)Math.Clamp(alpha*255,0,255);
            if (a<=data[p+3]) return;
            data[p]=(byte)blue; data[p+1]=(byte)green; data[p+2]=(byte)red; data[p+3]=(byte)a;
        }

        const int w=640,h=160;
        var edge=Sheet(w,h);
        for (int x=0;x<w;x++)
        {
            double contour=.64+.09*Math.Sin(.063*x)+.045*Math.Cos(.14*x)+.023*Math.Sin(x*.23);
            for (int y=0;y<h;y++)
            {
                double depth=y/(double)h;
                double haze=Math.Exp(-depth*4.7/contour);
                double glow=1-RampLab(depth,.015,.5*contour);
                int u=x%4-2,v=y%4-2;
                double dots=u*u+v*v<=1 ? .21*glow : 0;
                Ink(edge,y*w+x,255,38,27,.85*haze+.24*glow-dots);
            }
        }
        injuryEdge=new(RenderingLibrary.ImportBufferAsTexture2D(edge));

        // One antialiased, tapered arc. Tint and rotate it in the HUD. The
        // dark keyline stays legible against the ring floor and white armour.
        const int aw=128,ah=320;
        var blade=Sheet(aw,ah);
        for (int y=0;y<ah;y++)
        for (int x=0;x<aw;x++)
        {
            double v=Math.Abs(y+.5-ah*.5)/146;
            double u=x+.5-(84-51*v*v);
            double taper=Math.Max(0,1-v*v);
            double edgeDistance=Math.Max(Math.Abs(u)-14*taper,146*(v-1));
            double core=1-RampLab(edgeDistance,-1.5,1.5);
            double rim=1-RampLab(edgeDistance,3,6);
            double halo=Math.Exp(-Math.Abs(u)*.048)*taper;
            int ink=(int)(255*(core+(1-core)*(1-rim)));
            Ink(blade,y*aw+x,ink,ink,ink,Math.Max(core,.86*rim+.52*halo*(1-rim)));
        }
        threatArc=new(RenderingLibrary.ImportBufferAsTexture2D(blade));

        // One small atlas, one HUD draw per threat. Frame zero is the bearing
        // alone. The two strips close on the pointer, then a second point fires.
        const int tw=256, th=128, stride=8*tw;
        var dial=Sheet(stride,4*th);
        for (int y=0;y<th;y++)
        for (int x=0;x<tw;x++)
        {
            double u=Math.Abs(x+.5-tw*.5), v=y+.5;
            double r=Math.Sqrt(u*u+(198-v)*(198-v));
            double angle=Math.Atan2(u,198-v);
            double radial=Math.Abs(r-124);
            double tip=v-.68*u;
            for (int frame=0;frame<32;frame++)
            {
                bool live=frame>=24;
                double progress=live ? 1 : frame/23.0;
                double left=live ? (32-frame)/8.0 : 1;
                double arrow=Math.Max(u-33,Math.Abs(tip-37)-(live ? 9 : 6));
                // The central arrow always points away from the reticle.
                double accent=live ? Math.Max(u-22,Math.Abs(tip-14)-3.5) : 256;
                double span=(angle-.79)*124;
                double thickness=6-2.5*RampLab(angle,.49,.8);
                double track=Math.Max(radial-thickness,span);
                double fill=Math.Max(radial-thickness+(live ? 0 : 1.2),
                    Math.Max((angle-.79*left)*124,((1-progress)*.74-angle)*124));
                double outline=Math.Min(arrow,Math.Min(accent,frame==0 ? 256 : track));
                if (outline>5) continue;
                double bright=Math.Min(arrow,Math.Min(accent,frame==0 ? 256 : fill));
                double alpha=1-RampLab(outline,1.5,4.8);
                double ink=1-RampLab(bright,-1.25,1.25);
                if (frame>0 && track<0) ink=Math.Max(ink,.21);
                int c=(int)(255*ink);
                Ink(dial,(frame/8*th+y)*stride+frame%8*tw+x,c,c,c,alpha*(.80+.20*ink));
            }
        }
        threatDial=new(RenderingLibrary.ImportBufferAsTexture2D(dial));

        // Clusters of elongated droplets with uneven edges and a dark rim.
        const int width=960,height=256;
        var drops=Sheet(width,height);
        var random=new Random(3729);
        for (int group=0;group<19;group++)
        {
            double cx=width*random.NextDouble(),cy=14+122*random.NextDouble();
            for (int n=0;n<13;n++)
            {
                double x0=cx+random.NextDouble()*116-58;
                double y0=cy+random.NextDouble()*113-43;
                double radius=n==0 ? 8+random.NextDouble()*8 : 1+6*Math.Pow(random.NextDouble(),3);
                double tilt=random.NextDouble()-.5,phase=group+n*.7;
                int reach=(int)(radius*2.6+3);
                for (int y=Math.Max(0,(int)y0-reach);y<Math.Min(height,(int)y0+reach);y++)
                for (int x=Math.Max(0,(int)x0-reach);x<Math.Min(width,(int)x0+reach);x++)
                {
                    double v=(y-y0)/(radius*1.46),u=(x-x0)/radius+.75*tilt*v;
                    double angle=Math.Atan2(v,u);
                    double r=Math.Sqrt(u*u+v*v)+.11*Math.Sin(3*angle+phase)+.064*Math.Sin(5*angle-phase);
                    double alpha=(1-RampLab((r-1)*radius,-1.65,2.35))*(1-RampLab(y,193,252));
                    int red=(int)(62+43*(1-RampLab(r,.23,.88))+18*Math.Max(0,-u-v));
                    Ink(drops,y*width+x,red,4,12,alpha);
                }
            }
        }
        injuryDrops=new(RenderingLibrary.ImportBufferAsTexture2D(drops));
    }
}

public partial class ARegionHUD
{
    private void DrawLabInjury(ARegionLoopDirector stage)
    {
        float age=stage.LabInjuryAge,low=stage.LabCriticalPulse;
        bool heavy=stage.LabInjuryHeavy;
        if (age>=1.06f && low<=0) return;
        float angle=stage.LabInjuryAngle;
        float radians=angle*(MathF.PI/180);
        float dx=MathF.Sin(radians),dy=-MathF.Cos(radians);
        float flash=Math.Clamp(1-age/(heavy ? .55f : .38f),0,1);
        float pointer=Math.Clamp((.36f-age)/.25f,0,1);
        float spots=Math.Clamp((1.03f-age)/.84f,0,1);
        float w=CanvasWidth,h=CanvasHeight;
        bool directed=stage.LabInjuryDirected;
        for (int i=0;i<4;i++)
        {
            float weight=directed ? Math.Max(0,i switch { 0=>-dy,1=>dx,2=>dy,_=>-dx }) : .54f;
            float length=i%2==0 ? w : h;
            float depth=h*(.30f+.09f*flash);
            float cx=i==1 ? w : i==3 ? 0 : w*.5f;
            float cy=i==0 ? 0 : i==2 ? h : h*.5f;
            void Strip(UTexture2D sheet,float size,float opacity,FLinearColor color)
            {
                if (opacity<.01f) return;
                float x=cx+(i==1 ? -size/2 : i==3 ? size/2 : 0);
                float y=cy+(i==0 ? size/2 : i==2 ? -size/2 : 0);
                color.A=Math.Min(1,opacity);
                // Inset the UVs to avoid sampling the bright edge through the transparent tail.
                DrawTexture(sheet,x-length/2,y-size/2,length,size,.002f,.007f,.996f,.986f,color,
                    EBlendMode.BLEND_Translucent,1,false,90*i,new FVector2D(.5,.5));
            }
            if (stage.LabInjuryEdge is { } edge)
                Strip(edge,depth,low+flash*(.15f+weight*1.15f),new FLinearColor(.8f+.2f*flash,.28f,.32f,1));
            if (stage.LabInjuryDrops is { } blood)
                Strip(blood,h*(heavy ? .34f : .24f),spots*weight*(heavy ? .93f : .66f)+low*.22f,white);
        }
        if (directed && pointer>0 && stage.LabThreatArc is { } marker)
            ThreatArc(marker,angle-90,145+32*(1-pointer),heavy ? 134 : 106,
                new FLinearColor(1,.042f,.022f,pointer));
    }
}
