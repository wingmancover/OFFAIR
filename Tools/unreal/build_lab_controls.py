"""Update just the Signal Lab stations in the authored two-room level."""
import math
import sys
from pathlib import Path

import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
import build_region_loop as region
import build_two_room_layout as layout


def target_material(filled):
    name = 'M_TargetFilled' if filled else 'M_TargetHollow'
    folder = '/Game/OFFAIR/Region/Props'
    path = folder + '/' + name
    if layout.ASSETS.does_asset_exist(path):
        return u.load_asset(path)
    mat = u.AssetToolsHelpers.get_asset_tools().create_asset(name, folder, u.Material, u.MaterialFactoryNew())
    mat.set_editor_property('shading_model', u.MaterialShadingModel.MSM_UNLIT)
    lib = u.MaterialEditingLibrary
    uv = lib.create_material_expression(mat, u.MaterialExpressionTextureCoordinate, -380, 0)
    shape = lib.create_material_expression(mat, u.MaterialExpressionCustom, -150, 0)
    xy = u.CustomInput()
    xy.set_editor_property('input_name', 'UV')
    shape.set_editor_property('inputs', [xy])
    shape.set_editor_property('output_type', u.CustomMaterialOutputType.CMOT_FLOAT3)
    # Keep the same square outline in both states. Only its interior changes.
    interior = '1.0' if filled else 'smoothstep(.30-aa,.30+aa,d)'
    shape.set_editor_property('code', '''
float2 q=abs(UV-.5);
float d=max(q.x,q.y);
float aa=max(fwidth(d),.001);
float mask=(1-smoothstep(.39-aa,.39+aa,d))*''' + interior + ''';
return lerp(float3(.035,.043,.05),float3(.84,.85,.83),mask);
''')
    assert lib.connect_material_expressions(uv, '', shape, 'UV')
    exposure = lib.create_material_expression(mat,u.MaterialExpressionEyeAdaptationInverse,80,0)
    assert lib.connect_material_expressions(shape,'',exposure,'')
    assert lib.connect_material_property(exposure,'',u.MaterialProperty.MP_EMISSIVE_COLOR)
    assert not lib.recompile_material(mat)
    assert layout.ASSETS.save_loaded_asset(mat, False)
    return mat


def clear_arrow_mesh():
    path = '/Game/OFFAIR/Region/Props/SM_ClearArrow'
    if layout.ASSETS.does_asset_exist(path):
        return u.load_asset(path)
    angles = [math.radians(a) for a in range(-145,146,5)]
    def arc(radius):
        return [(radius*math.cos(a), radius*math.sin(a)) for a in angles]
    # Extend the arc along its terminal tangent. The head and shaft share
    # vertices in one outline, with no overlapping caps or reflective seams.
    end = angles[-1]
    nx,ny = math.cos(end),math.sin(end)
    tip = (10*nx-6*ny, 10*ny+6*nx)
    outline = arc(11.4) + [(14.5*nx,14.5*ny),tip,(5.5*nx,5.5*ny)] + arc(8.6)[::-1]
    verts = [u.Vector2D(up,right) for right,up in reversed(outline)]
    dyn = u.DynamicMesh()
    u.GeometryScript_Primitives.append_simple_extrude_polygon(dyn,u.GeometryScriptPrimitiveOptions(),
                                                              u.Transform(),verts,.8)
    mesh, outcome = u.GeometryScript_NewAssetUtils.create_new_static_mesh_asset_from_mesh(
        dyn,path,u.GeometryScriptCreateNewStaticMeshAssetOptions())
    assert mesh and layout.ASSETS.save_loaded_asset(mesh,False),outcome
    return mesh


def apply(actors):
    mats = {k: u.load_asset(layout.MAT_DIR+'/M_Lay_'+k) for k in ('metal','seam','white','amber','ivory')}
    mats['legend'] = layout.material('LabLegend',(.025,.03,.035),unlit=True)
    cube = u.load_asset('/Engine/BasicShapes/Cube')
    cylinder = u.load_asset('/Engine/BasicShapes/Cylinder')
    def part(name, pos, size, mat, pitch=0, mesh=cube, solid=False):
        a = actors.get('OA_'+name) or layout.spawn(u.StaticMeshActor,name,pos,folder='POI_Props')
        c = a.static_mesh_component
        c.set_static_mesh(mesh)
        c.set_material(0,mats[mat])
        a.set_actor_location(u.Vector(*pos),False,True)
        a.set_actor_rotation(u.Rotator(pitch=pitch),False)
        a.set_actor_scale3d(u.Vector(*(v/100 for v in size)))
        c.set_collision_profile_name('BlockAllDynamic' if solid else 'NoCollision')
        a.set_actor_enable_collision(solid)
        return a

    def sign(name, value, pos, size, pitch=0, color=(238,239,235)):
        a = actors.get('OA_'+name) or layout.text(name,value,pos,size=size,color=color)
        a.set_actor_location(u.Vector(*pos),False,True)
        a.set_actor_rotation(u.Rotator(yaw=180,pitch=pitch),False)
        a.text_render.set_text(value)
        a.text_render.set_world_size(size)
        a.text_render.set_text_render_color(u.Color(*color,255))
        return a

    director = actors['OA_RegionLoopDirector']
    off, on = target_material(False), target_material(True)
    for tile in director.get_editor_property('PuzzleTiles'):
        tile.static_mesh_component.set_material(0,off)
    director.set_editor_property('PuzzleOffMaterial',off)
    director.set_editor_property('PuzzleOnMaterial',on)
    region.OUT.mkdir(parents=True,exist_ok=True)
    director.set_editor_property('PuzzleTileSound',region.sound('S_TileSwitch',[(1080,.028),(720,.05)]))
    part('TargetHeaderPlate',(6600,3800,336),(23,294,48),'metal')
    sign('PanelHeader','SHOOT TILES',(6586,3816,339),25)
    sign('PuzzleInstructions','SHOOT AGAIN TO UNDO',(6586,3816,318),10)
    for i,(dy,dz,sy,sz) in enumerate([(-12,0,10,3),(12,0,10,3),(0,-12,3,10),(0,12,3,10),(0,0,3,3)]):
        part('TargetSight'+str(i),(6585,3694+dy,337+dz),(2,sy,sz),'white')

    # As seen from the corridor, increasing Y runs left to right. Keys lie on the
    # desk's sloped surface. Ink, legends and guard rails never intercept a trace.
    pitch=28
    cs,sn=math.cos(math.radians(pitch)),math.sin(math.radians(pitch))
    def face(x,y,h):
        return (6400+x*cs-h*sn,3400+y,94+x*sn+h*cs)
    part('PuzzleControls_Base',(6400,3400,9),(82,170,18),'metal',solid=True)
    part('PuzzleControls_Stem',(6400,3400,45),(45,133,73),'seam',solid=True)
    part('PuzzleControls_Case',face(0,0,0),(75,208,12),'metal',pitch,solid=True)
    for name in ('PuzzleControls_Display','PuzzleControls_Caption'):
        actors['OA_'+name].set_actor_hidden_in_game(True)
        actors['OA_'+name].set_actor_enable_collision(False)
    part('PuzzleClearButton',face(0,-52,10),(55,55,7),'ivory',pitch,cylinder,True)
    part('PuzzleSubmitButton',face(0,52,10),(50,76,7),'ivory',pitch,solid=True)
    for side in (-1,1):
        part('SubmitGuard'+str(side),face(0,52+side*42,12),(56,4,14),'seam',pitch)
    part('SubmitGuardBack',face(28,52,12),(4,87,14),'seam',pitch)

    def stroke(name,points,y_center):
        for i,(a,b) in enumerate(zip(points,points[1:])):
            start=u.Vector(*face(a[1]+6,y_center+a[0],14.4))
            end=u.Vector(*face(b[1]+6,y_center+b[0],14.4))
            mid=(start+end)*.5
            bar=part(name+str(i),(mid.x,mid.y,mid.z),((end-start).length()+1,2.8,2.8),'legend')
            bar.set_actor_rotation(u.MathLibrary.find_look_at_rotation(start,end),False)
    part('ClearReturnGlyph',face(6,-52,13.8),(100,100,100),'legend',pitch,clear_arrow_mesh())
    for stem,count in [('ClearArrowArc',19),('ClearArrowHead',2)]:
        for i in range(count):
            old=actors.get('OA_'+stem+str(i))
            if old:
                layout.ACTORS.destroy_actor(old)
    stroke('SubmitArrow',[(-12,0),(12,0),(4,8)],52)
    stroke('SubmitArrowTip',[(12,0),(4,-8)],52)
    for key,y in [('Clear',-52),('Submit',52)]:
        part('Puzzle'+key+'Legend',face(-14,y,14.3),(11,34 if key=='Clear' else 46,1),'legend',pitch)
        sign('Puzzle'+key+'Label',key.upper(),face(-14,y,15.2),8.5,90-pitch)
    part('PuzzleWarningPlate',(6433,3450,132),(5,110,28),'metal')
    sign('PuzzleWarning','WRONG PATTERN RESETS LOOP',(6429,3450,132),6.5)

    # Hue marks the broadcast equipment. Both patterns use the exact same ink.
    for i in (0,1,2,4,7):
        actors['OA_FalsePatternCell'+str(i)].static_mesh_component.set_material(0,mats['white'])
    for i in range(5):
        actors['OA_TrueFragment'+str(i)].static_mesh_component.set_material(0,mats['white'])
    part('BroadcastHeaderPlate',(6600,4600,320),(18,240,35),'metal')
    part('BroadcastStripe',(6589,4600,304),(3,240,4),'amber')
    sign('FalsePatternLabel','BROADCAST REFERENCE',(6589,4614,322),14,color=(255,198,92))
    for i,h in enumerate((8,15,23)):
        part('BroadcastBars'+str(i),(6588,4500+i*6,314+h/2),(3,3.5,h),'amber')


if __name__=='__main__':
    assert layout.LEVELS.load_level(layout.MAP)
    apply({a.get_actor_label():a for a in layout.ACTORS.get_all_level_actors()})
    assert layout.LEVELS.save_current_level()
    u.log('OFFAIR_LAB_CONTROLS_SAVED')
