Shader "DressSort/StudioPuzzle" {
 Properties {
  [PerRendererData] _MainTex("Sprite",2D)="white"{}
  _Tier("Tier",Float)=0
 }
 SubShader {
  Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="True"}
  Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
  Blend SrcAlpha OneMinusSrcAlpha
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct V {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed4 col:COLOR;};
   V vert(appdata_full a) {V o;o.pos=UnityObjectToClipPos(a.vertex);o.uv=a.texcoord.xy;o.col=a.color;return o;}
   sampler2D _MainTex;
   half _Tier;
   fixed4 frag(V input):SV_Target {
     fixed4 c=tex2D(_MainTex,input.uv);
     if(_Tier>1.5) c.rgb=half3(c.b*1.08,c.g*1.04,c.r*c.r*.65);
     else if(_Tier>.5) c.rgb=c.grb*half3(1.05,1.09,1.02);
     return c*input.col;
   }
   ENDCG
  }
 }
}
