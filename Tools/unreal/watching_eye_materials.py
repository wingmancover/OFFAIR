"""Materials for the observation galleries. World units are centimeters."""
import unreal as u

ROOT = '/Game/OFFAIR/Environment/WatchingEye'
LIB = u.MaterialEditingLibrary
ASSETS = u.get_editor_subsystem(u.EditorAssetSubsystem)

# Value noise in physical units, so adjacent modular parts match at seams.
NOISE = """
struct Field {
    float hash21(float2 p) {
        float3 q=frac(float3(p.xyx)*float3(.1031,.1030,.0973));
        q+=dot(q,q.yzx+33.33);
        return frac((q.x+q.y)*q.z);
    }
    float noise(float2 p) {
        float2 i=floor(p), f=frac(p);
        f=f*f*(3.-2.*f);
        return lerp(lerp(hash21(i),hash21(i+float2(1,0)),f.x),
                    lerp(hash21(i+float2(0,1)),hash21(i+1),f.x),f.y);
    }
};
Field n;
"""
WALL = NOISE + """
float2 p=float2(P.x+P.y,P.z);
float2 cell=float2(288.,166.);
float2 uv=abs(frac((p+float2(16,0))/cell+.5)-.5)*cell;
float seam=smoothstep(.22,.95,min(uv.x,uv.y));
float tie=length(uv-float2(29,28));
float grain=.65+.29*n.noise(p/61.)+.15*n.noise(p/11.)+.22*n.noise(p/1.4);
grain+=.13*n.noise(p/float2(3.,108.))+.08*n.hash21(floor((p+float2(16,0))/cell));
grain*=lerp(.47,1.,seam)*(.52+.48*smoothstep(1.55,2.,tie));
grain*=.72+.28*smoothstep(0.,96.,P.z);
return float3(.31,.286,.26)*grain;
"""
FLOOR = NOISE + """
float2 p=P.xy;
float2 uv=abs(frac(p/380.+.5)-.5)*380.;
float seam=smoothstep(.06,.38,min(uv.x,uv.y));
float f=.71+.16*n.noise(p/250.)+.15*n.noise(p/35.)+.19*n.noise(p/2.);
float speck=smoothstep(.79,.92,n.noise(p/.96));
float3 stone=float3(.195,.188,.192)*(f+speck*.32)*lerp(.55,1.,seam);
float r=length(p-float2(1870,1800));
float s=length(p-float2(6810,4110));
float ring=min(abs(r-1170.),abs(s-1190.));
float inlay=1.-smoothstep(5.,5.7,ring);
return lerp(stone,float3(.49,.292,.127)*f,inlay);
"""
SHUTTER = NOISE + """
float2 p=float2(P.y,P.z);
float dist=abs(frac(p.x/11.+.5)-.5);
float v=.60+.4*smoothstep(.04,.25,dist)+.08*n.noise(p/float2(1.,30.));
float split=min(abs(p.x-1800.),abs(p.x-4400.));
return float3(.205,.19,.169)*v*lerp(.1,1.,smoothstep(1.1,1.9,split));
"""
# Simulated smoked glass with a second, fine set of joints behind the real ribs.
DUSK = NOISE + """
float3 v=normalize((P-float3(33941.,16971.,-800.))/float3(55154.,55154.,26000.));
float a=atan2(v.y,v.x);
float b=acos(clamp(v.z,-1.,1.));
float2 q=v.xy*6.;
float haze=.54*n.noise(q)+.26*n.noise(q*2.4)+.13*n.noise(q*5.)+.07*n.noise(q*15.);
float elev=saturate((P.z-1000.)/22100.);
float3 sky=lerp(float3(1.74,.71,.50),float3(.125,.205,.485),smoothstep(.02,.94,elev));
sky=lerp(sky,float3(.65,.43,.58),smoothstep(.45,.72,haze)*.68);
sky*=.72+.62*haze;
float2 panes=float2(a*15.27887454,b*23.);
float2 d=abs(frac(panes+.5)-.5);
float bevel=min(d.x,d.y);
float edge=smoothstep(.009,.028,bevel);
edge=lerp(1.,edge,smoothstep(.02,.24,b));
float tint=.88+.21*n.hash21(floor(panes));
return sky*tint*lerp(.24,1.,edge);
"""
GLASS = NOISE + """
float x=P.x+P.y;
float z=P.z;
float b=frac(x/145.);
float reflection=n.noise(float2(x/280.,z/180.));
float strut=smoothstep(.008,.018,min(b,1.-b));
float3 tint=float3(.024,.038,.061)*(.56+reflection);
float lit=step(.65,n.hash21(float2(floor(x/145.),2)));
float bar=smoothstep(4.,1.,abs(z-637.-8.*sin(x*.008)))*step(.22,b)*step(b,.82);
return strut*(tint+lit*bar*float3(2.2,.83,.23));
"""


def material(key, rgb, rough=.42, metal=0., glow=None, code=None, unlit=False):
    name='M_F_'+key
    path=ROOT+'/'+name
    mat=u.load_asset(path) if ASSETS.does_asset_exist(path) else u.AssetToolsHelpers.get_asset_tools().create_asset(
        name,ROOT,u.Material,u.MaterialFactoryNew())
    LIB.delete_all_material_expressions(mat)
    mat.set_editor_property('two_sided',True)
    if unlit:
        mat.set_editor_property('shading_model',u.MaterialShadingModel.MSM_UNLIT)

    def node(kind,y):
        return LIB.create_material_expression(mat,kind,-360,y)

    def vector(value,y):
        n=node(u.MaterialExpressionConstant3Vector,y)
        n.set_editor_property('constant',u.LinearColor(*value,1))
        return n

    prop=u.MaterialProperty
    if code:
        pos=LIB.create_material_expression(mat,u.MaterialExpressionWorldPosition,-720,0)
        main=node(u.MaterialExpressionCustom,0)
        pin=u.CustomInput()
        pin.set_editor_property('input_name','P')
        main.set_editor_property('inputs',[pin])
        main.set_editor_property('code',code)
        main.set_editor_property('output_type',u.CustomMaterialOutputType.CMOT_FLOAT3)
        assert LIB.connect_material_expressions(pos,'',main,'P')
    else:
        main=vector(rgb,0)
    assert LIB.connect_material_property(main,'',prop.MP_EMISSIVE_COLOR if unlit else prop.MP_BASE_COLOR)
    if not unlit:
        for i,(k,v) in enumerate([(prop.MP_ROUGHNESS,rough),(prop.MP_METALLIC,metal)]):
            n=node(u.MaterialExpressionConstant,200+i*140)
            n.set_editor_property('r',v)
            assert LIB.connect_material_property(n,'',k)
        if glow:
            g=vector(glow,540) if not isinstance(glow,str) else node(u.MaterialExpressionCustom,540)
            if isinstance(glow,str):
                g.set_editor_property('code',glow)
                g.set_editor_property('output_type',u.CustomMaterialOutputType.CMOT_FLOAT3)
                pin=u.CustomInput()
                pin.set_editor_property('input_name','P')
                g.set_editor_property('inputs',[pin])
                assert LIB.connect_material_expressions(node(u.MaterialExpressionWorldPosition,800),'',g,'P')
            assert LIB.connect_material_property(g,'',prop.MP_EMISSIVE_COLOR)
    LIB.recompile_material(mat)
    assert ASSETS.save_loaded_asset(mat,False)
    return mat


def palette():
    return {
        'Stone':material('Stone',None,.72,code=WALL),
        'Floor':material('Floor',None,.29,.17,code=FLOOR),
        'Gate':material('Gate',None,.35,.43,code=SHUTTER),
        'Sky':material('Sky',None,code=DUSK,unlit=True),
        'Glass':material('Glass',(.015,.021,.03),.215,.56,GLASS),
        'Porcelain':material('Porcelain',(.76,.69,.575),.28,.18,(.086,.067,.055)),
        'Plaza':material('Plaza',(.14,.15,.21),.66,.15,(.137,.164,.245)),
        'Graphite':material('Graphite',(.052,.049,.053),.47,.37,(.012,.013,.018)),
        'Nickel':material('Nickel',(.37,.30,.22),.29,.67,(.055,.038,.023)),
        'Iris':material('Iris',(.085,.097,.125),.32,.52,(.04,.05,.07)),
        'Void':material('Void',(.004,.004,.007),.16,.18),
        'Tungsten':material('Tungsten',(24.,12.,4.3),unlit=True),
        'Tally':material('Tally',(48.,.45,.09),unlit=True),
        'Opal':material('Opal',(4.2,3.35,2.58),unlit=True),
    }
