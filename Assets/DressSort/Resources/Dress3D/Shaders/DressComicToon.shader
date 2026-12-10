Shader "DressSort/ComicToon3D"
{
    Properties
    {
        _MainTex ("Albedo Texture", 2D) = "white" {}
        _Color ("Tint Color", Color) = (1,1,1,1)
        _OutlineColor ("Outline Color", Color) = (0.29, 0.15, 0.17, 1)
        _OutlineWidth ("Outline Width", Float) = 0.011
        _ShadowTint ("Shadow Tint", Color) = (0.85, 0.78, 0.88, 1)
        _RimStrength ("Rim Catchlight", Range(0, 1)) = 0.22
        _LightDir ("Key Light Dir", Vector) = (-0.38, 0.72, -0.58, 0)
        _IsFace ("Face Soft Mode", Range(0, 1)) = 0.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        // Pass 1: Watertight Inverted-Hull Cocoa Ink Outline
        // Uses smooth averaged normal baked into TANGENT.xyz (skinned automatically by Unity SkinnedMeshRenderer)
        Pass
        {
            Name "OUTLINE"
            Cull Front
            ZWrite On
            ZTest LEqual
            Offset 4, 4
            ColorMask RGBA

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _OutlineColor;
            float _OutlineWidth;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 smoothN = length(v.tangent.xyz) > 0.01 ? normalize(v.tangent.xyz) : normalize(v.normal);
                float weight = lerp(0.45, 1.15, v.color.a);
                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 worldN = normalize(mul((float3x3)unity_ObjectToWorld, smoothN));
                float3 viewDir = normalize(_WorldSpaceCameraPos - worldPos);
                // 沿平滑法线外扩并沿视线后推 1.45 倍描边宽，外轮廓完整锐利且鼻翼/面颊/裙褶 0 穿黑纹！
                worldPos += worldN * (_OutlineWidth * weight) - viewDir * (_OutlineWidth * 1.45);
                o.pos = mul(UNITY_MATRIX_VP, float4(worldPos, 1.0));
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return fixed4(_OutlineColor.rgb, 1.0);
            }
            ENDCG
        }

        // Pass 2: Sweet Japanese Macaron 3-Band Cel Shading + Soft Rim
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
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldN = UnityObjectToWorldNormal(v.normal);
                o.viewDir = normalize(_WorldSpaceCameraPos - worldPos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                float3 baseCol = tex.rgb * _Color.rgb;

                float3 N = normalize(i.worldN);
                float3 L = normalize(_LightDir.xyz);
                float3 V = normalize(i.viewDir);
                float ndl = dot(N, L);

                // Face stays extra bright & warm creamy-peach so Nendoroid eyes/blush glow cleanly on pastel stage
                float shadowEdge = lerp(-0.22, -0.52, _IsFace);
                float shadowStep = smoothstep(shadowEdge - 0.12, shadowEdge + 0.12, ndl);
                float hiStep = smoothstep(0.56, 0.74, ndl) * (1.0 - _IsFace * 0.80);

                float3 shadowCol = baseCol * lerp(_ShadowTint.rgb, float3(0.97, 0.93, 0.94), _IsFace * 0.75);
                float3 midCol = baseCol * lerp(1.04, 1.11, _IsFace) + float3(0.022, 0.012, 0.008) * _IsFace;
                float3 hiCol = baseCol * float3(1.09, 1.08, 1.05) + float3(0.032, 0.028, 0.026);

                float3 lit = lerp(shadowCol, midCol, shadowStep);
                lit = lerp(lit, hiCol, hiStep);

                // Gentle pastel rim catchlight along silhouette edges
                float fresnel = pow(saturate(1.0 - max(0.0, dot(N, V))), 3.0);
                lit += float3(1.0, 0.96, 0.94) * (fresnel * _RimStrength * (1.0 - _IsFace * 0.6));

                return fixed4(saturate(lit), 1.0);
            }
            ENDCG
        }
    }
}
