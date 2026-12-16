#include <fbxsdk.h>
#include <fstream>
#include <iostream>
#include <map>
#include <string>
#include <tuple>

int main(int count, char** args)
{
    if (count != 2) return 1;
    const std::string name(args[1]);
    std::ifstream input(name + ".skin");
    auto manager = FbxManager::Create();
    manager->SetIOSettings(FbxIOSettings::Create(manager, IOSROOT));
    auto scene = FbxScene::Create(manager, "Player");
    auto reader = FbxImporter::Create(manager, "");
    if (!reader->Initialize("Reference.fbx") || !reader->Import(scene)) return 2;
    auto reference = FbxCast<FbxMesh>(scene->GetGeometry(0));
    if (!reference || !input) return 3;
    auto node = reference->GetNode();
    auto skin = FbxCast<FbxSkin>(reference->GetDeformer(0, FbxDeformer::eSkin));
    if (!skin) return 4;
    std::map<std::string, FbxCluster*> clusters;
    for (int index = 0; index < skin->GetClusterCount(); ++index)
    {
        auto cluster = skin->GetCluster(index);
        cluster->SetControlPointIWCount(0);
        clusters[cluster->GetLink()->GetName()] = cluster;
    }
    auto mesh = FbxMesh::Create(scene, name.c_str());
    auto normals = mesh->CreateElementNormal();
    auto uv = mesh->CreateElementUV("DiffuseUV");
    for (FbxLayerElement* layer : {static_cast<FbxLayerElement*>(normals), static_cast<FbxLayerElement*>(uv)})
    {
        layer->SetMappingMode(FbxLayerElement::eByControlPoint);
        layer->SetReferenceMode(FbxLayerElement::eDirect);
    }
    auto material = mesh->CreateElementMaterial();
    material->SetMappingMode(FbxLayerElement::eAllSame);
    material->SetReferenceMode(FbxLayerElement::eIndexToDirect);
    material->GetIndexArray().Add(0);
    auto smoothing = mesh->CreateElementSmoothing();
    smoothing->SetMappingMode(FbxLayerElement::eByPolygon);
    smoothing->SetReferenceMode(FbxLayerElement::eDirect);
    int corner = 0, sourceIndex;
    std::map<std::tuple<int, double, double>, int> vertices;
    FbxVector4 point, normal;
    FbxVector2 texcoord;
    int influences;
    while (input >> sourceIndex >> point[0] >> point[1] >> point[2] >> normal[0] >> normal[1] >> normal[2]
                 >> texcoord[0] >> texcoord[1] >> influences)
    {
        auto [entry, inserted] = vertices.emplace(std::make_tuple(sourceIndex, texcoord[0], texcoord[1]),
                                                 static_cast<int>(vertices.size()));
        int vertex = entry->second;
        if (inserted)
        {
            mesh->SetControlPointAt(point, vertex);
            normals->GetDirectArray().Add(normal);
            uv->GetDirectArray().Add(texcoord);
        }
        for (int index = 0; index < influences; ++index)
        {
            std::string bone;
            double weight;
            if (!(input >> bone >> weight) || !clusters.count(bone)) return 5;
            if (inserted) clusters.at(bone)->AddControlPointIndex(vertex, weight);
        }
        if (corner % 3 == 0) mesh->BeginPolygon(-1, -1, -1, false);
        mesh->AddPolygon(vertex);
        if (++corner % 3 == 0)
        {
            mesh->EndPolygon();
            smoothing->GetDirectArray().Add(1);
        }
    }
    if (!input.eof() || !corner || corner % 3) return 6;
    reference->RemoveDeformer(0);
    mesh->AddDeformer(skin);
    node->SetNodeAttribute(mesh);
    node->SetName(name.c_str());
    node->RemoveAllMaterials();
    node->AddMaterial(FbxSurfaceLambert::Create(scene, "Costume"));
    reference->Destroy();
    auto writer = FbxExporter::Create(manager, "");
    manager->GetIOSettings()->SetBoolProp(EXP_FBX_ANIMATION, false);
    if (!writer->Initialize((name + ".fbx").c_str()) || !writer->Export(scene)) return 7;
    std::cout << name << " triangles " << corner / 3 << std::endl;
    manager->Destroy();
    return 0;
}
