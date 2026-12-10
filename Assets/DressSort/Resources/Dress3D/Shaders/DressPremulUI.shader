Shader "DressSort/PremulUI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        // 屏幕空间 16 向抗锯齿漫画外描边 + 可选贴纸白边 + 双 RT 分层内描边（部位交界彩线 + 深度重叠结构线）
        _OutlineColor ("Comic Ink Color", Color) = (0.26, 0.13, 0.15, 1)
        _OutlinePx ("Comic Ink Radius (RT px)", Float) = 4.0
        _StickerColor ("Sticker Halo Color", Color) = (1.0, 0.995, 0.985, 1)
        _StickerPx ("Sticker Halo Width (RT px)", Float) = 0.0

        _MaskTex ("Part+Depth Mask RT", 2D) = "black" {}
        _UsePartMask ("Use Layered Inner Outline", Float) = 0.0
        _InnerColor ("Inner Boundary Ink Color", Color) = (0.32, 0.16, 0.18, 1)
        _InnerPx ("Part Boundary Radius (RT px)", Float) = 2.6
        _InnerStrength ("Part Boundary Strength", Range(0, 1)) = 0.84
        _CreasePx ("Depth Overlap Radius (RT px)", Float) = 1.8
        _CreaseStrength ("Depth Overlap Strength", Range(0, 1)) = 0.50

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            sampler2D _MaskTex;
            float _UsePartMask;
            fixed4 _Color;
            fixed4 _OutlineColor;
            float _OutlinePx;
            fixed4 _StickerColor;
            float _StickerPx;
            fixed4 _InnerColor;
            float _InnerPx;
            float _InnerStrength;
            float _CreasePx;
            float _CreaseStrength;
            float4 _ClipRect;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            // 16 方向圆形膨胀采样（常量循环边界，WebGL 1.0 / GLES 2.0 100% 兼容）
            float SampleRingMaxAlpha(float2 uv, float radiusPx)
            {
                if (radiusPx <= 0.05) return 0.0;
                float2 stepUV = _MainTex_TexelSize.xy * radiusPx;
                float m = 0.0;
                // 16 方向：0°, 22.5°, 45°, ... 337.5°
                m = max(m, tex2D(_MainTex, uv + float2( 1.0000,  0.0000) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2( 0.9239,  0.3827) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2( 0.7071,  0.7071) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2( 0.3827,  0.9239) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2( 0.0000,  1.0000) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2(-0.3827,  0.9239) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2(-0.7071,  0.7071) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2(-0.9239,  0.3827) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2(-1.0000,  0.0000) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2(-0.9239, -0.3827) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2(-0.7071, -0.7071) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2(-0.3827, -0.9239) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2( 0.0000, -1.0000) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2( 0.3827, -0.9239) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2( 0.7071, -0.7071) * stepUV).a);
                m = max(m, tex2D(_MainTex, uv + float2( 0.9239, -0.3827) * stepUV).a);
                return m;
            }

            // 轻度 4-tap 抗锯齿主体采样，在 WebGL1 无 MSAA 时也能保持顺滑锐利边缘！
            fixed4 SampleSmoothFG(float2 uv)
            {
                fixed4 c0 = tex2D(_MainTex, uv);
                float2 d = _MainTex_TexelSize.xy * 0.45;
                fixed4 c1 = tex2D(_MainTex, uv + float2( d.x,  d.y));
                fixed4 c2 = tex2D(_MainTex, uv + float2(-d.x,  d.y));
                fixed4 c3 = tex2D(_MainTex, uv + float2( d.x, -d.y));
                fixed4 c4 = tex2D(_MainTex, uv + float2(-d.x, -d.y));
                fixed4 avg = c0 * 0.52 + (c1 + c2 + c3 + c4) * 0.12;
                // 仅在透明度边缘做轻微抗锯齿混合，主体内部 100% 保留原始锐度不糊图！
                float edge = saturate(1.0 - abs(c0.a * 2.0 - 1.0)) + step(0.01, abs(c0.a - avg.a));
                return lerp(c0, avg, saturate(edge) * 0.65);
            }

            void AccumMaskTap(float2 uv, float2 dir, float2 dPart, float2 dCrease, fixed4 m0, float depthThresh,
                              inout float partHits, inout float creaseHits)
            {
                fixed4 mp = tex2D(_MaskTex, uv + dir * dPart);
                if (mp.a > 0.5)
                {
                    float pDiff = abs(m0.r - mp.r);
                    // 头部(0.22)与素体颈柱(0.42)在共面切口处不勾锯齿缝，仅在真实前后遮挡(>0.018)处勾柔美下巴/长发影线；
                    // 衣服/领口/蝴蝶结/袖口/翅膀等光滑部位交界则全量勾出清晰暖棕手办墨线！
                    bool skinCoplanarSeam = (m0.r < 0.50 && mp.r < 0.50 && (m0.g - mp.g) < 0.018);
                    if (!skinCoplanarSeam && pDiff > 0.075 && mp.g <= m0.g + 0.015)
                        partHits += 1.0;
                }

                fixed4 mc = tex2D(_MaskTex, uv + dir * dCrease);
                if (mc.a > 0.5 && abs(m0.r - mc.r) <= 0.075)
                {
                    float dJump = m0.g - mc.g;
                    creaseHits += smoothstep(depthThresh, depthThresh + 0.024, dJump);
                }
            }

            // 业内级分层内描边采样（完全展开 8 方向，零数组下标，WebGL 1.0 / GLES 2.0 100% 兼容）：
            // L2 部位/子部位交界线（头/领/袖/裙/结/腿/翼）+ L3 深度重叠结构线（刘海/蛋糕裙叠层）
            float EvalLayeredInnerOutline(float2 uv)
            {
                fixed4 m0 = tex2D(_MaskTex, uv);
                if (m0.a < 0.5) return 0.0;

                float2 dPart = _MainTex_TexelSize.xy * _InnerPx;
                float2 dCrease = _MainTex_TexelSize.xy * _CreasePx;
                float depthThresh = 0.024 + (1.0 - m0.b) * 0.080;

                float partHits = 0.0;
                float creaseHits = 0.0;
                AccumMaskTap(uv, float2( 1.000,  0.000), dPart, dCrease, m0, depthThresh, partHits, creaseHits);
                AccumMaskTap(uv, float2( 0.707,  0.707), dPart, dCrease, m0, depthThresh, partHits, creaseHits);
                AccumMaskTap(uv, float2( 0.000,  1.000), dPart, dCrease, m0, depthThresh, partHits, creaseHits);
                AccumMaskTap(uv, float2(-0.707,  0.707), dPart, dCrease, m0, depthThresh, partHits, creaseHits);
                AccumMaskTap(uv, float2(-1.000,  0.000), dPart, dCrease, m0, depthThresh, partHits, creaseHits);
                AccumMaskTap(uv, float2(-0.707, -0.707), dPart, dCrease, m0, depthThresh, partHits, creaseHits);
                AccumMaskTap(uv, float2( 0.000, -1.000), dPart, dCrease, m0, depthThresh, partHits, creaseHits);
                AccumMaskTap(uv, float2( 0.707, -0.707), dPart, dCrease, m0, depthThresh, partHits, creaseHits);

                float l2 = saturate(partHits / 2.2) * _InnerStrength;
                float l3 = saturate(creaseHits / 2.5) * _CreaseStrength;
                return saturate(max(l2, l3));
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 fg = SampleSmoothFG(i.texcoord);

                // 对主体内部叠加 L2 部位交界彩线 + L3 深度重叠结构线（彩线自动吸取底色，柔和如手绘赛璐璐！）
                if (_UsePartMask > 0.5 && fg.a > 0.35)
                {
                    float innerMask = EvalLayeredInnerOutline(i.texcoord);
                    if (innerMask > 0.005)
                    {
                        float3 straightFg = fg.rgb / max(fg.a, 0.001);
                        float3 tintedInk = _InnerColor.rgb * lerp(float3(1.0, 1.0, 1.0), saturate(straightFg * 1.45), 0.38);
                        fg.rgb = lerp(fg.rgb, tintedInk * fg.a, innerMask);
                    }
                }

                float inkMask = fg.a;
                if (_OutlinePx > 0.05)
                {
                    float rMid = SampleRingMaxAlpha(i.texcoord, _OutlinePx * 0.52);
                    float rIn  = SampleRingMaxAlpha(i.texcoord, max(_OutlinePx - 0.55, 0.5));
                    float rOut = SampleRingMaxAlpha(i.texcoord, _OutlinePx + 0.45);
                    // 内圈 100% 实心无分层，最外沿 1px 柔和双环抗锯齿（WebGL1 1x RT 下同样丝滑锐利）
                    float edgeAA = saturate(rIn * 0.55 + rOut * 0.55);
                    inkMask = max(inkMask, max(rMid, edgeAA));
                }

                float stickerMask = 0.0;
                if (_StickerPx > 0.05)
                {
                    float totalR = _OutlinePx + _StickerPx;
                    float sMid = SampleRingMaxAlpha(i.texcoord, _OutlinePx + _StickerPx * 0.52);
                    float sIn  = SampleRingMaxAlpha(i.texcoord, max(totalR - 0.55, 0.5));
                    float sOut = SampleRingMaxAlpha(i.texcoord, totalR + 0.45);
                    float sEdgeAA = saturate(sIn * 0.55 + sOut * 0.55);
                    stickerMask = max(inkMask, max(sMid, sEdgeAA));
                }

                // 严格按预乘 Alpha 从底到顶合成：贴纸白边 → 可可棕漫画外描边 → 3D 清晰主体（0 黑边！）
                float3 rgb = _StickerColor.rgb * stickerMask;
                float a = stickerMask;

                rgb = _OutlineColor.rgb * inkMask + rgb * (1.0 - inkMask);
                a = inkMask + a * (1.0 - inkMask);

                // 主体 fg 为预乘颜色（RGB 已随 alpha 预乘，来自 clear(0,0,0,0) 的离屏 RT）
                rgb = fg.rgb + rgb * (1.0 - fg.a);
                a = fg.a + a * (1.0 - fg.a);

                fixed4 outCol = fixed4(rgb, a);
                outCol.rgb *= i.color.rgb * i.color.a;
                outCol.a *= i.color.a;

                #ifdef UNITY_UI_CLIP_RECT
                float clipA = UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                outCol *= clipA;
                #endif

                return outCol;
            }
            ENDCG
        }
    }
}
