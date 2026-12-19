using System.Collections.Generic;
using UnityEngine;

namespace DressSort
{
    // One solid, vertex-coloured accessory, parented in the rig's bind pose.
    // Replacing the skinned hair or rotating the head keeps the clasp in place.
    sealed class RibbonClip
    {
        public static Sprite Icon => Resources.Load<Sprite>("Studio/CherryClip");
        readonly Transform mount;
        MeshFilter clip;
        Material material;

        public RibbonClip(Transform root, Transform head)
        {
            mount = new GameObject("HairpinAnchor").transform;
            mount.SetParent(root,false);
            mount.localPosition = new Vector3(-.196f,1.307f,.24f);
            mount.localRotation = Quaternion.LookRotation(new Vector3(-.49f,.34f,.88f)) * Quaternion.Euler(0,0,14);
            mount.SetParent(head,true);
        }

        public void Show(bool wear)
        {
            if (wear && !clip)
            {
                var go=new GameObject("CherryBow",typeof(MeshFilter),typeof(MeshRenderer));
                go.transform.SetParent(mount,false);
                go.transform.localPosition=Vector3.down*.2f;
                go.layer=mount.parent.gameObject.layer;
                clip=go.GetComponent<MeshFilter>();
                material=new Material(Resources.Load<Shader>("Studio/Shoe"));
                go.GetComponent<MeshRenderer>().sharedMaterial=material;
                clip.sharedMesh=Model();
            }
            if(clip)clip.gameObject.SetActive(wear);
        }

        public void Dispose()
        {
            if(clip)Object.Destroy(clip.sharedMesh);
            if(material)Object.Destroy(material);
        }

        static Mesh Model()
        {
            var vertices=new List<Vector3>();
            var colors=new List<Color32>();
            var triangles=new List<int>();
            var red=new Color32(233,15,64,255);
            var pink=new Color32(255,50,121,255);
            var gold=new Color32(255,191,40,255);
            var leaf=new Color32(106,212,46,255);
            var pearl=new Color32(255,239,210,255);
            void Gem(float x,float y,float z,float w,float h,float d,float angle,Color32 c,bool loop=false)
            {
                int first=vertices.Count;
                Quaternion turn=Quaternion.Euler(0,0,angle);
                int around=loop?20:12;
                for(int i=0;i<=10;i++)
                {
                    float a=Mathf.PI*(i/10f-.5f), u=Mathf.Sin(a);
                    float radius=loop?Mathf.Pow(Mathf.Max(0,Mathf.Cos(a)),.54f)*(1+u*.38f):Mathf.Cos(a);
                    for(int j=0;j<around;j++)
                    {
                        float b=2*Mathf.PI*j/around;
                        var point=new Vector3(u*w,radius*h*Mathf.Cos(b),radius*d*Mathf.Sin(b));
                        if(loop)point.z*=1-.41f*Mathf.Pow(Mathf.Sin(b),6)*(1-u)*.5f;
                        // The shared prop shader uses rig height for ambient light.
                        vertices.Add(new Vector3(x,y+.2f,z)+turn*point);
                        var dye=c;
                        if(loop && Mathf.Sin(b)>.2f)
                        {
                            float fold=Mathf.Pow(Mathf.Sin(b),10);
                            dye=Color.Lerp(c,new Color(.57f,0,.13f),fold*(1-u)*.43f);
                            if(j==2||j==8)dye=Color.Lerp(dye,new Color(1,.73f,.67f),.32f);
                        }
                        colors.Add(dye);
                        if(i==0)continue;
                        int p=first+(i-1)*around+j, q=first+(i-1)*around+(j+1)%around;
                        triangles.Add(p);triangles.Add(q);triangles.Add(p+around);
                        triangles.Add(p+around);triangles.Add(q);triangles.Add(q+around);
                    }
                }
            }
            foreach(int sign in new[]{-1,1})
            {
                float side=sign;
                Gem(side*.051f,.019f,0,.053f,.041f,.028f,sign==1?10:170,pink,true);
                Gem(side*.043f,-.026f,-.006f,.051f,.018f,.013f,-side*52,red);
                Gem(side*.018f,-.023f,.016f,.041f,.0045f,.0045f,-side*62,gold);
                Gem(side*.030f,-.029f,.015f,.023f,.010f,.008f,-side*23,leaf);
                Gem(side*.032f,-.067f,.018f,.031f,.032f,.028f,0,red);
                Gem(side*.032f+.009f,-.055f,.042f,.006f,.006f,.004f,0,pearl);
                Gem(side*.012f,.018f,.031f,.016f,.024f,.014f,-side*33,gold);
                for(int k=0;k<3;k++)
                    Gem(side*(.048f+.018f*k),.030f+.007f*k,.027f,.0035f,.0035f,.0035f,0,pearl);
            }
            var mesh=new Mesh { name="CherryBow" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
