Shader "DressSort/PremulUI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        // 屏幕空间 16 向抗锯齿漫画外描边 + 可选贴纸白边（WebGL1 100% 兼容，与 Blender 2.5D 烘焙描边完全同款！）
        _OutlineColor ("Comic Ink Color", Color) = (0.28, 0.14, 0.16, 1)
        _OutlinePx ("Comic Ink Radius (RT px)", Float) = 4.0
        _StickerColor ("Sticker Halo Color", Color) = (1.0, 0.995, 0.985, 1)
        _StickerPx ("Sticker Halo Width (RT px)", Float) = 0.0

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
            fixed4 _Color;
            fixed4 _OutlineColor;
            float _OutlinePx;
            fixed4 _StickerColor;
            float _StickerPx;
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

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 fg = SampleSmoothFG(i.texcoord);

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
