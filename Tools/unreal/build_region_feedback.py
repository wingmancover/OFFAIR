"""Author the tutorial-only C1 outline and the shared shot/HUD feedback assets."""
import sys
from pathlib import Path
import unreal as u

sys.path.insert(0,str(Path(__file__).parent))
import build_two_room_layout as layout
import build_region_loop as region

ROOT='/Game/OFFAIR/Region'
LIB=u.MaterialEditingLibrary


def outline_material():
    path=ROOT+'/Props/M_C1Silhouette'
    mat=u.load_asset(path) if layout.ASSETS.does_asset_exist(path) else u.AssetToolsHelpers.get_asset_tools().create_asset(
        'M_C1Silhouette',ROOT+'/Props',u.Material,u.MaterialFactoryNew())
    LIB.delete_all_material_expressions(mat)
    mat.set_editor_property('material_domain',u.MaterialDomain.MD_POST_PROCESS)
    scene=LIB.create_material_expression(mat,u.MaterialExpressionSceneTexture,-500,0)
    scene.set_editor_property('scene_texture_id',u.SceneTextureId.PPI_POST_PROCESS_INPUT0)
    depth=LIB.create_material_expression(mat,u.MaterialExpressionSceneTexture,-500,180)
    depth.set_editor_property('scene_texture_id',u.SceneTextureId.PPI_CUSTOM_DEPTH)
    node=LIB.create_material_expression(mat,u.MaterialExpressionCustom,-150,0)
    inputs=[]
    for name in ('Scene','Depth'):
        entry=u.CustomInput()
        entry.set_editor_property('input_name',name)
        inputs.append(entry)
    node.set_editor_property('inputs',inputs)
    node.set_editor_property('output_type',u.CustomMaterialOutputType.CMOT_FLOAT3)
    # Sample the union of visible C1 parts. Compare against scene depth at the same
    # offset so cover still occludes the outline. The broad dark rim survives bloom.
    node.set_editor_property('code', """
float2 uv=GetDefaultSceneTextureUV(Parameters,13);
float2 pixel=View.BufferSizeAndInvSize.zw;
float inner=0, outer=0;
for(int k=0;k<8;k++){
    float a=k*0.78539816;
    float2 dir=float2(cos(a),sin(a))*pixel;
    for(int r=1;r<=5;r++){
        float2 p=uv+dir*r;
        float d=SceneTextureLookup(p,13,false).r;
        float visible=(d>0 && d<20000 && d<=SceneTextureLookup(p,1,false).r+5) ? 1:0;
        outer=max(outer,visible);
        if(r<=3) inner=max(inner,visible);
    }
}
float center=(Depth.r>0 && Depth.r<20000 && Depth.r<=SceneTextureLookup(uv,1,false).r+5) ? 1:0;
float3 color=lerp(Scene.rgb,float3(0.006,0.012,0.02),outer*(1-center));
return lerp(color,float3(1.7,1.85,1.95),inner*(1-center));
""")
    assert LIB.connect_material_expressions(scene,'Color',node,'Scene')
    assert LIB.connect_material_expressions(depth,'Color',node,'Depth')
    assert LIB.connect_material_property(node,'',u.MaterialProperty.MP_EMISSIVE_COLOR)
    errors=LIB.recompile_material(mat)
    assert not errors,errors
    assert layout.ASSETS.save_loaded_asset(mat,False)
    return mat


def reticles():
    name='T_FeedbackReticles'
    source=layout.ROOT/'Saved/CameraLesson'/f'{name}.png'
    path=ROOT+'/UI/'+name
    if not source.exists() and layout.ASSETS.does_asset_exist(path):
        return u.load_asset(path)
    assert source.exists(),'Generate the atlas using Tools/art/build_feedback_atlas.py'
    task=u.AssetImportTask()
    for key,value in dict(filename=str(source),destination_path=ROOT+'/UI',destination_name=name,
            automated=True,save=False,replace_existing=True).items():
        task.set_editor_property(key,value)
    u.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
    tex=u.load_asset(path)
    for key,value in dict(compression_settings=u.TextureCompressionSettings.TC_EDITOR_ICON,
            lod_group=u.TextureGroup.TEXTUREGROUP_UI,mip_gen_settings=u.TextureMipGenSettings.TMGS_NO_MIPMAPS,
            never_stream=True,filter=u.TextureFilter.TF_BILINEAR).items():
        tex.set_editor_property(key,value)
    assert layout.ASSETS.save_loaded_asset(tex,False)
    return tex


def trail_material(name,color):
    path=layout.MAT_DIR+'/M_Lay_'+name
    mat=u.load_asset(path) if layout.ASSETS.does_asset_exist(path) else u.AssetToolsHelpers.get_asset_tools().create_asset(
        'M_Lay_'+name,layout.MAT_DIR,u.Material,u.MaterialFactoryNew())
    LIB.delete_all_material_expressions(mat)
    mat.set_editor_property('shading_model',u.MaterialShadingModel.MSM_UNLIT)
    mat.set_editor_property('blend_mode',u.BlendMode.BLEND_ADDITIVE)
    rgb=LIB.create_material_expression(mat,u.MaterialExpressionConstant3Vector,-420,0)
    rgb.set_editor_property('constant',u.LinearColor(*color,1))
    exposure=LIB.create_material_expression(mat,u.MaterialExpressionEyeAdaptationInverse,-180,0)
    assert LIB.connect_material_expressions(rgb,'',exposure,'')
    assert LIB.connect_material_property(exposure,'',u.MaterialProperty.MP_EMISSIVE_COLOR)
    assert not LIB.recompile_material(mat)
    assert layout.ASSETS.save_loaded_asset(mat,False)
    return mat


def build():
    assert layout.LEVELS.load_level(layout.MAP)
    actors={a.get_actor_label():a for a in layout.ACTORS.get_all_level_actors()}
    parts=[a for label,a in actors.items() if label.startswith('OA_C1_') and
           isinstance(a,u.StaticMeshActor) and label!='OA_C1_AccessIndicator']
    assert len(parts)>=12
    volume=actors.get('OA_C1OutlineVolume') or layout.spawn(u.PostProcessVolume,'C1OutlineVolume',(0,0,0))
    volume.set_editor_property('unbound',True)
    volume.set_editor_property('blend_weight',0.)
    volume.add_or_update_blendable(outline_material(),1.)
    region.OUT.mkdir(parents=True,exist_ok=True)
    director=actors['OA_RegionLoopDirector']
    player_trail=trail_material('PlayerTrail',(2.6,3.7,4.2))
    guard_trail=trail_material('GuardTrail',(4.5,.65,.09))
    for key,value in dict(TrainingCameraParts=parts,TrainingOutlineVolume=volume,FeedbackAtlas=reticles(),
            FeedbackShape=u.load_asset('/Engine/BasicShapes/Sphere'),
            GuardHitSound=region.sound('S_GuardHitConfirm',[(1560,.035),(920,.055)]),
            PlayerTracerMaterial=player_trail,GuardTracerMaterial=guard_trail).items():
        director.set_editor_property(key,value)
    assert layout.LEVELS.save_current_level()
    u.log(f'OFFAIR_FEEDBACK_SAVED: {len(parts)} C1 parts')


if __name__=='__main__':
    build()
