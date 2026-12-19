Shader "DressSort/StudioShoes" {
 SubShader {
  Tags { "RenderType"="Opaque" }
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct v2f { float4 pos:SV_POSITION; half3 normal:TEXCOORD0; half3 eye:TEXCOORD1; half4 col:COLOR; };
   v2f vert(appdata_full v) {
    v2f o;
    o.pos=UnityObjectToClipPos(v.vertex);
    o.normal=UnityObjectToWorldNormal(v.normal);
    o.eye=WorldSpaceViewDir(v.vertex);
    o.col=half4(v.color.rgb,saturate(v.vertex.y*10));
    return o;
   }
   fixed4 frag(v2f i):SV_Target {
    half3 n=normalize(i.normal),eye=normalize(i.eye);
    half3 light=normalize(half3(-.46,.78,-.52));
    half lum=saturate(.52+.52*dot(light,n));
    half3 base=i.col.rgb*lerp(half3(.51,.45,.62),half3(1.08,1.055,1.03),lum);
    base*=.79+.21*i.col.a;
    half sheen=pow(saturate(dot(n,normalize(light+eye))),12)*.078;
    half edge=pow(1-saturate(dot(eye,n)),3)*.11*lum;
    base+=sheen+half3(1,.84,.75)*edge;
    #ifndef UNITY_COLORSPACE_GAMMA
    base=GammaToLinearSpace(base);
    #endif
    return half4(base,1);
   }
   ENDCG
  }
 }
}
