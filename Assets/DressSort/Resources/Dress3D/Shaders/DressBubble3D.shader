Shader "DressSort/Bubble3D"
{
    Properties
    {
        _MainTex ("Optional Subtle Texture", 2D) = "white" {}
        _Color ("Base Tint", Color) = (0.94, 0.90, 1.0, 0.52)
        _RimColor ("Rim Glow Color", Color) = (1.0, 0.82, 0.94, 1.0)
        _Mode ("Mode (0=Bubble 1=Organza 2=Ghost 3=Sweep 4=Shadow)", Float) = 0.0
        _FresnelPow ("Fresnel Power", Range(0.5, 6.0)) = 2.4
        _Opacity ("Opacity Multiplier", Range(0, 1)) = 1.0
        _SweepProgress ("Golden Sweep Progress", Range(-0.2, 1.2)) = 0.5
        _Pulse ("Pulse Phase / Intensity", Float) = 0.0
        _LightDir ("Key Light Dir", Vector) = (-0.36, 0.68, -0.64, 0)
        _Cull ("Cull Mode (2=Back 0=Off)", Float) = 2.0
    }
    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "RenderType"="Transparent"
            "IgnoreProjector"="True"
        }

        Pass
        {
            Name "BUBBLE_3D"
            Cull [_Cull]
            ZWrite Off
            ZTest LEqual
            // Separate alpha blend: preserves opaque framebuffer alpha (dstA=1.0) to prevent WeChat WebGL canvas bleed-through & RGBA edge fringes!
            Blend SrcAlpha OneMinusSrcAlpha, Zero One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _FresnelPow;
            float4 _LightDir;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _RimColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _Mode)
                UNITY_DEFINE_INSTANCED_PROP(float, _Opacity)
                UNITY_DEFINE_INSTANCED_PROP(float, _SweepProgress)
                UNITY_DEFINE_INSTANCED_PROP(float, _Pulse)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldN : TEXCOORD1;
                float3 viewDir : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldN = UnityObjectToWorldNormal(v.normal);
                o.viewDir = normalize(_WorldSpaceCameraPos - wp);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                fixed4 baseTint = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                fixed4 rimCol = UNITY_ACCESS_INSTANCED_PROP(Props, _RimColor);
                float mode = UNITY_ACCESS_INSTANCED_PROP(Props, _Mode);
                float opacity = UNITY_ACCESS_INSTANCED_PROP(Props, _Opacity);
                float sweepProg = UNITY_ACCESS_INSTANCED_PROP(Props, _SweepProgress);
                float pulse = UNITY_ACCESS_INSTANCED_PROP(Props, _Pulse);

                float3 N = normalize(i.worldN);
                float3 V = normalize(i.viewDir);
                float3 L = normalize(_LightDir.xyz);
                float ndv = abs(dot(N, V));
                float fres = pow(max(1e-4, saturate(1.0 - ndv)), _FresnelPow);

                if (mode < 0.5)
                {
                    // Mode 0: 虹彩透明泡泡（专属列列顶）
                    float phase = (1.0 - ndv) * 4.2 + N.y * 1.4 + _Time.y * 0.9 + pulse;
                    float3 irid;
                    irid.r = 0.78 + 0.22 * sin(phase);
                    irid.g = 0.80 + 0.20 * sin(phase + 2.094);
                    irid.b = 0.86 + 0.14 * sin(phase + 4.188);
                    irid = lerp(rimCol.rgb, irid, 0.72);

                    // 双高光点（主柔光窗 + 右下微光点，底数钳制 >=1e-4 彻底杜绝 Metal/WebGL2 NaN）
                    float3 H1 = normalize(L + V);
                    float3 L2 = normalize(float3(0.52, -0.45, -0.72));
                    float3 H2 = normalize(L2 + V);
                    float spec1 = pow(max(1e-4, dot(N, H1)), 38.0);
                    float spec2 = pow(max(1e-4, dot(N, H2)), 26.0) * 0.45;

                    float3 rgb = lerp(baseTint.rgb, irid, saturate(fres * 1.15)) + float3(1.0, 0.99, 1.0) * (spec1 * 1.15 + spec2);
                    float a = saturate(0.11 + fres * 0.74 + spec1 * 0.78 + spec2 * 0.35) * opacity;
                    return fixed4(saturate(rgb), a);
                }
                else if (mode < 1.5)
                {
                    // Mode 1: 半透磨砂欧根纱防尘衣罩（柔雾乳紫奶油质感，隐约可见内部裙影）
                    float weave = 0.96 + 0.04 * sin(i.uv.x * 160.0) * sin(i.uv.y * 160.0);
                    float ndl = dot(N, L) * 0.5 + 0.5;
                    float foldSheen = pow(max(1e-4, saturate(1.0 - ndv)), 1.75);
                    float3 organza = baseTint.rgb * lerp(0.86, 1.08, ndl) * weave;
                    organza = lerp(organza, rimCol.rgb, foldSheen * 0.58);
                    // 顶部隐约金色拉链竖线微光
                    float zipLine = smoothstep(0.035, 0.0, abs(i.uv.x - 0.5)) * 0.22;
                    organza += float3(1.0, 0.92, 0.74) * zipLine;
                    float a = saturate(baseTint.a + foldSheen * 0.34 + zipLine * 0.20) * opacity;
                    return fixed4(saturate(organza), a);
                }
                else if (mode < 2.5)
                {
                    // Mode 2: 拖拽磁吸落位半透虚影
                    float beat = 0.85 + 0.15 * sin(_Time.y * 6.0 + pulse);
                    float3 ghost = lerp(baseTint.rgb, rimCol.rgb, fres * 0.75 + 0.25) * beat;
                    float a = saturate((0.28 + fres * 0.55) * baseTint.a) * opacity;
                    return fixed4(saturate(ghost), a);
                }
                else if (mode < 3.5)
                {
                    // Mode 3: 整列满款金色扫光带（避免 pow(负数, 2.0) NaN 噪点）
                    float d = (i.uv.y - sweepProg) * 5.2;
                    float band = exp(-(d * d));
                    float edge = smoothstep(0.0, 0.12, i.uv.x) * smoothstep(1.0, 0.88, i.uv.x);
                    float shimmer = 0.88 + 0.12 * sin(i.uv.x * 18.0 + _Time.y * 10.0);
                    float3 gold = lerp(baseTint.rgb, rimCol.rgb, band) * shimmer;
                    float a = saturate(band * edge * 0.88) * opacity;
                    return fixed4(saturate(gold), a);
                }
                else
                {
                    // Mode 4: 3D 软椭圆接触投影/悬停投影（零帧缓冲 Alpha 穿洞！）
                    fixed4 mask = tex2D(_MainTex, i.uv);
                    return fixed4(baseTint.rgb, saturate(mask.a * baseTint.a * opacity));
                }
            }
            ENDCG
        }
    }
}
