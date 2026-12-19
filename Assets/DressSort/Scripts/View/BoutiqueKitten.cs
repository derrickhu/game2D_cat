using UnityEngine;
using static UnityEngine.Mathf;

namespace DressSort
{
    /// <summary>Shared boutique pet. The mesh is baked by KittenImporter, only pose data changes at runtime.</summary>
    sealed class BoutiqueKitten : MonoBehaviour
    {
        static readonly int Head = Shader.PropertyToID("_Head");
        static readonly int Pose = Shader.PropertyToID("_Pose");
        static readonly int Look = Shader.PropertyToID("_Look");
        MaterialPropertyBlock properties;
        MeshRenderer model;
        Material coat, fringe;
        float clock, petTime = 2f;

        public static BoutiqueKitten Create(Transform parent)
        {
            var mesh = Resources.Load<Mesh>("Dress3D/Props/Snowdrop");
            var maps = Resources.LoadAll<Texture2D>("Dress3D/Props/Snowdrop");
            var shader = Resources.Load<Shader>("Dress3D/Shaders/Kitten");
            if (!mesh || maps.Length == 0 || !shader || !shader.isSupported) return null;
            var go = new GameObject("Snowdrop",typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(parent,false);
            go.transform.localScale = Vector3.one*.01f;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var cat = go.AddComponent<BoutiqueKitten>();
            cat.properties = new MaterialPropertyBlock();
            cat.coat = new Material(shader) { name = "Kitten coat" };
            cat.fringe = new Material(shader) { name = "Kitten guard hairs", renderQueue = 2996 };
            cat.coat.SetTexture("_Grain",maps[0]);
            cat.fringe.SetTexture("_Grain",maps[0]);
            cat.fringe.SetFloat("_WriteDepth",0);
            cat.fringe.SetFloat("_Fringe",1);
            cat.model = go.GetComponent<MeshRenderer>();
            cat.model.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            cat.model.receiveShadows = false;
            cat.model.sharedMaterials = new[] {cat.coat,cat.fringe};
            cat.Animate(0);
            return cat;
        }

        public void Pet()
        {
            if (petTime > .84f) petTime = 0;
        }

        static float Pulse(float t, float start, float rise, float hold, float fall)
        {
            float elapsed = t-start;
            return SmoothStep(0,1,elapsed/rise) * SmoothStep(1,0,(elapsed-rise-hold)/fall);
        }

        public void Animate(float dt)
        {
            clock += dt;
            petTime = Min(2,petTime+dt);
            float t = Repeat(clock,10.9f);
            float breath = Sin(clock*2.98f) + .19f*Sin(clock*5.96f);
            // Eyes lead the head toward the dress, then the ears prick up on the return.
            float watch = Pulse(t,1.75f,.52f,1.12f,.69f);
            float glance = Pulse(t,1.62f,.14f,1.53f,.44f);
            float curious = Pulse(t,5.83f,.56f,.78f,.78f);
            float happy = Pulse(petTime,0,.16f,.34f,.55f);
            float tilt = 9*watch - 10*curious + 2*Sin(clock*1.94f);
            float pitch = 9 + 10*watch - 5*curious + 1.8f*breath + 7*happy;
            float yaw = -6 + 20*watch - 13*curious + 3*Sin(clock*1.7f);
            float blink = Max(Pulse(t,.72f,.085f,.039f,.17f),Pulse(t,4.26f,.14f,.15f,.27f));
            blink = Max(blink,Max(Pulse(t,8.56f,.08f,.046f,.16f),Pulse(petTime,.09f,.11f,.22f,.26f)));
            float left = Pulse(t,1.4f,.11f,.025f,.23f)+Pulse(t,1.82f,.09f,0,.2f)*.55f;
            float right = Pulse(t,5.46f,.12f,.04f,.21f)+Pulse(t,9.7f,.12f,0,.27f);
            float wave = Pulse(t,7.23f,.39f,.4f,.52f);
            float paw = Max(happy,wave)*(.99f+.11f*Sin(clock*13));
            properties.SetMatrix(Head,Matrix4x4.Rotate(Quaternion.Euler(pitch,yaw,tilt+happy*9)));
            properties.SetVector(Pose,new Vector4(.245f*breath,.39f*left+.21f*happy,.43f*right+.21f*happy,paw));
            properties.SetVector(Look,new Vector4(-.13f*glance+.095f*curious,.088f*glance,blink,clock*2.54f+happy));
            model.SetPropertyBlock(properties);
        }

        public void CancelPet() => petTime = 2f;

        void OnDestroy()
        {
            if (Application.isPlaying) { Destroy(coat); Destroy(fringe); }
            else { DestroyImmediate(coat); DestroyImmediate(fringe); }
        }
    }
}
