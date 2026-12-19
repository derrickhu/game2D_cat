using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace DressSort
{
    // The original rig combines legs, hands and shoes. Preserve its bind pose, skin weights and default look.
    sealed class StudioFootwear
    {
        readonly SkinnedMeshRenderer limbs;
        readonly Mesh original;
        readonly Matrix4x4 toRest;
        readonly MeshFilter[] feet=new MeshFilter[2];
        Mesh trimmed, pair;
        Material material;
        int current=-1;

        public StudioFootwear(Transform root,Dictionary<string,Transform> bones)
        {
            foreach(var part in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if(part.name.Contains("CoreLimbs")){limbs=part;break;}
            if(!limbs)return;
            original=limbs.sharedMesh;
            toRest=root.worldToLocalMatrix*limbs.localToWorldMatrix;
            for(int i=0;i<2;i++)
            {
                var sock=new GameObject("FittingShoe",typeof(MeshFilter),typeof(MeshRenderer));
                sock.SetActive(false);
                sock.layer=limbs.gameObject.layer;
                sock.transform.SetParent(root,false);
                sock.transform.localPosition=Vector3.right*(i==0?-.093f:.093f);
                // Buckles and side patches face outwards on both feet.
                if(i==0)sock.transform.localScale=new Vector3(-1,1,1);
                sock.transform.SetParent(bones[i==0?"Foot.L":"Foot.R"],true);
                feet[i]=sock.GetComponent<MeshFilter>();
            }
        }
        Mesh WithoutShoes()
        {
            var mesh=Object.Instantiate(original);
            var points=mesh.vertices;
            var cut=new bool[points.Length];
            for(int i=0;i<points.Length;i++)cut[i]=toRest.MultiplyPoint3x4(points[i]).y<.13f;
            var tris=mesh.triangles;
            var keep=new List<int>(tris.Length);
            for(int i=0;i<tris.Length;i+=3)
            {
                if(cut[tris[i]]||cut[tris[i+1]]||cut[tris[i+2]])continue;
                keep.Add(tris[i]);keep.Add(tris[i+1]);keep.Add(tris[i+2]);
            }
            mesh.SetTriangles(keep,0,false);
            return mesh;
        }
        static Mesh LoadMesh(int id)
        {
            var bytes=Resources.Load<TextAsset>("Studio/shoes");
            using(var reader=new BinaryReader(new MemoryStream(bytes.bytes)))
            {
                reader.BaseStream.Position=id*4;
                reader.BaseStream.Position=reader.ReadUInt32();
                int n=reader.ReadUInt16(),nt=reader.ReadUInt16();
                var points=new Vector3[n];
                var colors=new Color32[n];
                var triangles=new int[nt*3];
                for(int i=0;i<n;i++)
                {
                    points[i]=new Vector3(reader.ReadInt16(),reader.ReadInt16(),reader.ReadInt16())*.0001f;
                    colors[i]=new Color32(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),255);
                }
                for(int i=0;i<triangles.Length;i++)triangles[i]=reader.ReadUInt16();
                var m=new Mesh {name=StudioCatalog.Id(id),vertices=points,colors32=colors,triangles=triangles};
                m.RecalculateNormals();
                m.UploadMeshData(true);
                return m;
            }
        }
        public void Wear(ItemDef shoes)
        {
            int id=shoes&&shoes.slot==ItemSlot.Shoes?StudioCatalog.Index(shoes.id):-1;
            if(!limbs||current==id)return;
            if(id>=0)
            {
                if(!trimmed)trimmed=WithoutShoes();
                if(!material)material=new Material(Resources.Load<Shader>("Studio/Shoe"));
            }
            if(pair) Object.Destroy(pair);
            pair=id<0?null:LoadMesh(id);
            limbs.sharedMesh=id<0?original:trimmed;
            foreach(var f in feet)
            {
                f.sharedMesh=pair;
                f.GetComponent<MeshRenderer>().sharedMaterial=material;
                f.gameObject.SetActive(id>=0);
            }
            current=id;
        }
        public void Dispose()
        {
            if(trimmed) Object.Destroy(trimmed);
            if(pair) Object.Destroy(pair);
            if(material) Object.Destroy(material);
        }
    }
}
