Shader "DressSort/ComicToon3D"
{
    Properties
    {
        _MainTex ("Albedo Texture", 2D) = "white" {}
        _Color ("Tint Color", Color) = (1,1,1,1)
        _TrimColor ("Collar & Lace Trim Color", Color) = (1,0.99,0.98,1)
        _AccentColor ("Bow & Sash Accent Color", Color) = (1,0.72,0.78,1)
        _UseMaskTint ("Use 3-Zone Vertex Color Tint", Float) = 0.0
        _PartId ("Part Mask ID", Float) = 0.5
        _SubPartMode ("Enable Dress Sub-Part ID", Float) = 0.0
        _OutlineColor ("Outline Color (Legacy)", Color) = (0.29, 0.15, 0.17, 1)
        _OutlineWidth ("Outline Width (Unused - Handled in Screen Space)", Float) = 0.0
        _ShadowTint ("Shadow Tint", Color) = (0.91, 0.85, 0.92, 1)
        _RimStrength ("Rim Catchlight", Range(0, 1)) = 0.18
        _LightDir ("Key Light Dir", Vector) = (-0.32, 0.68, -0.66, 0)
        _IsFace ("Face Soft Mode", Range(0, 1)) = 0.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        // 单 Pass 纯净盲盒手办赛璐璐着色：
        // 支持 3 区精准染色（全衣柜 66 款连衣裙保持纯白领口/蕾丝 + 专属主色布料 + 撞色蝴蝶结），
        // 外轮廓与全部位交界描边交由双 RT DressPartMask + DressPremulUI 在屏幕空间丝滑绘制！
        Pass
        {
            Name "CEL_LIT"
            Cull Back
            ZWrite On
            ZTest LEqual
            ColorMask RGBA

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            fixed4 _TrimColor;
            fixed4 _AccentColor;
            float _UseMaskTint;
            fixed4 _ShadowTint;
            float _RimStrength;
            float4 _LightDir;
            float _IsFace;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldN : TEXCOORD1;
                float3 viewDir : TEXCOORD2;
                fixed4 vcol : COLOR;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldN = UnityObjectToWorldNormal(v.normal);
                o.viewDir = normalize(_WorldSpaceCameraPos - worldPos);
                o.vcol = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                float3 tint = _Color.rgb;
                if (_UseMaskTint > 0.5)
                {
                    // R=主布料(_Color) / G=白领&蕾丝(_TrimColor) / B=蝴蝶结&腰带(_AccentColor)
                    if (i.vcol.b > i.vcol.r && i.vcol.b > i.vcol.g)
                        tint = _AccentColor.rgb;
                    else if (i.vcol.g > i.vcol.r && i.vcol.g > i.vcol.b)
                        tint = _TrimColor.rgb;
                    else
                        tint = _Color.rgb;
                }
                float3 baseCol = tex.rgb * tint;

                float3 N = normalize(i.worldN);
                float3 L = normalize(_LightDir.xyz);
                float3 V = normalize(i.viewDir);
                float ndl = dot(N, L);

                // 柔和糖果盲盒三阶光影：人物头/脸保持清透暖粉蜜桃肌，衣服保留清晰立体褶皱层次
                float shadowEdge = lerp(-0.22, -0.58, _IsFace);
                float shadowStep = smoothstep(shadowEdge - 0.16, shadowEdge + 0.16, ndl);
                float hiStep = smoothstep(0.55, 0.78, ndl) * (1.0 - _IsFace * 0.75);

                float3 shadowCol = baseCol * lerp(_ShadowTint.rgb, float3(0.96, 0.92, 0.94), _IsFace * 0.75);
                float3 midCol = baseCol * lerp(1.04, 1.09, _IsFace) + float3(0.018, 0.012, 0.010) * _IsFace;
                float3 hiCol = baseCol * float3(1.08, 1.07, 1.05) + float3(0.025, 0.022, 0.020);

                float3 lit = lerp(shadowCol, midCol, shadowStep);
                lit = lerp(lit, hiCol, hiStep);

                // 边缘柔粉空气高光增强手办 PVC 立体体积感
                float fresnel = pow(saturate(1.0 - max(0.0, dot(N, V))), 2.8);
                lit += float3(1.0, 0.96, 0.95) * (fresnel * _RimStrength * (1.0 - _IsFace * 0.45));

                return fixed4(saturate(lit), 1.0);
            }
            ENDCG
        }
    }
}
