Shader "DressSort/PremulUI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        // 屏幕空间 16 向抗锯齿漫画外描边 + 可选贴纸白边 + 双 RT 分层内描边（部位交界彩线 + 深度重叠结构线）
        _OutlineColor ("Comic Ink Color", Color) = (0.26, 0.13, 0.15, 1)
        _OutlinePx ("Comic Ink Radius (RT px)", Float) = 4.0
        _OutlineTintMix ("Outer Outline Edge Tint", Range(0, 1)) = 0.0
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
            float _OutlineTintMix;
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

            // 采周围 8 向实体边缘原色（用于手办级智能吸色柔彩外描边，彻底告别生硬厚黑贴纸边！）
            float3 SampleNearestEdgeColor(float2 uv, float radiusPx)
            {
                float2 stepUV = _MainTex_TexelSize.xy * max(radiusPx, 1.0);
                float3 sum = float3(0.0, 0.0, 0.0);
                float wSum = 0.0001;
                fixed4 s;
                s = tex2D(_MainTex, uv + float2( 1.000,  0.000) * stepUV); sum += s.rgb; wSum += s.a;
                s = tex2D(_MainTex, uv + float2(-1.000,  0.000) * stepUV); sum += s.rgb; wSum += s.a;
                s = tex2D(_MainTex, uv + float2( 0.000,  1.000) * stepUV); sum += s.rgb; wSum += s.a;
                s = tex2D(_MainTex, uv + float2( 0.000, -1.000) * stepUV); sum += s.rgb; wSum += s.a;
                s = tex2D(_MainTex, uv + float2( 0.707,  0.707) * stepUV); sum += s.rgb; wSum += s.a;
                s = tex2D(_MainTex, uv + float2(-0.707,  0.707) * stepUV); sum += s.rgb; wSum += s.a;
                s = tex2D(_MainTex, uv + float2(-0.707, -0.707) * stepUV); sum += s.rgb; wSum += s.a;
                s = tex2D(_MainTex, uv + float2( 0.707, -0.707) * stepUV); sum += s.rgb; wSum += s.a;
                return saturate(sum / wSum);
            }

            // 判断采样点 mp 与中心 m0 是否跨越真实部位/子部位分界（双向对称，彻底消灭单侧深度抖动造成的断线虚线！）
            float EvalPartHit(fixed4 m0, fixed4 mp)
            {
                if (mp.a < 0.5) return 0.0;
                float pDiff = abs(m0.r - mp.r);
                if (pDiff <= 0.075) return 0.0;
                // 头(0.22)与颈柱(0.42)在后颈共面贴合处不勾黑缝；真实前倾下巴/侧发遮挡(|dz|>=0.018)则连续丝滑勾线！
                bool skinCoplanarSeam = (m0.r < 0.50 && mp.r < 0.50 && abs(m0.g - mp.g) < 0.018);
                return skinCoplanarSeam ? 0.0 : 1.0;
            }

            // 仅对光滑程序裙摆 (0.55 <= pid <= 0.92，如蛋糕双层裙叠层) 启用轻柔深度结构线；
            // 对头/脸/发 (pid<0.55) 与翅膀 (pid>0.92) 完全禁用 L3 深度噪点，彻底消除脸颊/下巴/长发黑点！
            float EvalCreaseHit(fixed4 m0, fixed4 mc, float depthThresh)
            {
                if (m0.r < 0.55 || m0.r > 0.92) return 0.0;
                if (mc.a < 0.5 || abs(m0.r - mc.r) > 0.075) return 0.0;
                float dJump = m0.g - mc.g;
                return smoothstep(depthThresh, depthThresh + 0.026, dJump);
            }

            // 工业级双环 16 方向连续距离场内描边（内环 100% 实心连贯防断线 + 外环柔和 AA，WebGL 1.0 全展开兼容！）
            float EvalLayeredInnerOutline(float2 uv)
            {
                fixed4 m0 = tex2D(_MaskTex, uv);
                if (m0.a < 0.5) return 0.0;

                float2 dIn  = _MainTex_TexelSize.xy * max(_InnerPx * 0.52, 0.75);
                float2 dOut = _MainTex_TexelSize.xy * _InnerPx;
                float2 dCr  = _MainTex_TexelSize.xy * _CreasePx;
                float depthThresh = (m0.r < 0.50 ? 0.052 : 0.032) + (1.0 - m0.b) * 0.085;

                // 内环 8 方向（0°..315°）+ 外环 8 方向（错角 22.5°）：
                // 真实部件边界在 16 方向圆盘内必然连续命中 >= 2.5 次（100% 实心连贯不断线！），
                // 而任意孤立 1px 噪点最多命中 1 次（直接过滤为 0），彻底根治断线与杂点！
                float inHits = 0.0;
                inHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2( 1.000,  0.000) * dIn));
                inHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2( 0.707,  0.707) * dIn));
                inHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2( 0.000,  1.000) * dIn));
                inHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2(-0.707,  0.707) * dIn));
                inHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2(-1.000,  0.000) * dIn));
                inHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2(-0.707, -0.707) * dIn));
                inHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2( 0.000, -1.000) * dIn));
                inHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2( 0.707, -0.707) * dIn));

                // 若中心像素被四周 7~8 个同侧像素完全包围（1px 孤立穿帮点），直接剔除
                if (inHits >= 6.5) return 0.0;

                float outHits = 0.0;
                outHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2( 0.924,  0.383) * dOut));
                outHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2( 0.383,  0.924) * dOut));
                outHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2(-0.383,  0.924) * dOut));
                outHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2(-0.924,  0.383) * dOut));
                outHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2(-0.924, -0.383) * dOut));
                outHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2(-0.383, -0.924) * dOut));
                outHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2( 0.383, -0.924) * dOut));
                outHits += EvalPartHit(m0, tex2D(_MaskTex, uv + float2( 0.924, -0.383) * dOut));

                float l2 = smoothstep(1.35, 2.75, inHits + outHits * 0.68) * _InnerStrength;

                // 轻柔 L3 深度结构线（仅用于蛋糕裙叠层与大景深发梢，翅膀零黑渣）
                float crHits = 0.0;
                crHits += EvalCreaseHit(m0, tex2D(_MaskTex, uv + float2( 1.000,  0.000) * dCr), depthThresh);
                crHits += EvalCreaseHit(m0, tex2D(_MaskTex, uv + float2( 0.000,  1.000) * dCr), depthThresh);
                crHits += EvalCreaseHit(m0, tex2D(_MaskTex, uv + float2(-1.000,  0.000) * dCr), depthThresh);
                crHits += EvalCreaseHit(m0, tex2D(_MaskTex, uv + float2( 0.000, -1.000) * dCr), depthThresh);
                crHits += EvalCreaseHit(m0, tex2D(_MaskTex, uv + float2( 0.707,  0.707) * dCr), depthThresh);
                crHits += EvalCreaseHit(m0, tex2D(_MaskTex, uv + float2(-0.707,  0.707) * dCr), depthThresh);
                crHits += EvalCreaseHit(m0, tex2D(_MaskTex, uv + float2(-0.707, -0.707) * dCr), depthThresh);
                crHits += EvalCreaseHit(m0, tex2D(_MaskTex, uv + float2( 0.707, -0.707) * dCr), depthThresh);
                float l3 = saturate(crHits / 3.2) * _CreaseStrength;

                return saturate(max(l2, l3));
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 直接精确采样 Trilinear Mipmap 彩色 RT（去掉旧版 4-tap 边缘糊化，保持印刷级清晰锐度！）
                fixed4 fg = tex2D(_MainTex, i.texcoord);

                // 对主体内部叠加连续双环 L2 部位交界彩线 + 轻柔 L3 叠层线（内外统一暖焦糖彩线，亮黄/雪白裙也清晰分明！）
                if (_UsePartMask > 0.5 && fg.a > 0.35)
                {
                    float innerMask = EvalLayeredInnerOutline(i.texcoord);
                    if (innerMask > 0.005)
                    {
                        float3 straightFg = fg.rgb / max(fg.a, 0.001);
                        float3 localDark = saturate(straightFg * float3(0.50, 0.44, 0.48));
                        float3 tintedInk = lerp(_InnerColor.rgb, localDark, 0.36);
                        fg.rgb = lerp(fg.rgb, tintedInk * fg.a, innerMask);
                    }
                }

                float inkMask = fg.a;
                float3 outerInkCol = _OutlineColor.rgb;
                if (_OutlinePx > 0.05)
                {
                    float rMid = SampleRingMaxAlpha(i.texcoord, _OutlinePx * 0.52);
                    float rIn  = SampleRingMaxAlpha(i.texcoord, max(_OutlinePx - 0.50, 0.5));
                    float rOut = SampleRingMaxAlpha(i.texcoord, _OutlinePx + 0.45);
                    // 内圈 100% 实心无空洞，最外沿柔顺清晰抗锯齿
                    float core = smoothstep(0.16, 0.58, max(rMid, rIn));
                    float edge = smoothstep(0.18, 0.72, rOut) * 0.78;
                    inkMask = max(inkMask, max(core, edge));
                    if (_OutlineTintMix > 0.01 && inkMask > 0.01 && fg.a < 0.95)
                    {
                        float3 edgeCol = SampleNearestEdgeColor(i.texcoord, _OutlinePx * 0.95);
                        float3 tintedOuter = saturate(edgeCol * float3(0.48, 0.42, 0.45));
                        outerInkCol = lerp(_OutlineColor.rgb, tintedOuter, _OutlineTintMix);
                    }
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

                // 严格按预乘 Alpha 从底到顶合成：贴纸白边 → 暖彩手办外描边 → 3D 清晰主体（0 黑边！）
                float3 rgb = _StickerColor.rgb * stickerMask;
                float a = stickerMask;

                rgb = outerInkCol * inkMask + rgb * (1.0 - inkMask);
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
