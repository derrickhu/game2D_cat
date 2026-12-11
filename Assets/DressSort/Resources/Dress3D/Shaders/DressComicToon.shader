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
        _UseVertexAO ("Use Baked Vertex Alpha AO", Float) = 0.0
        _SoftWrap ("Figurine Matte-PVC Wrap", Range(0, 1)) = 0.0
        _SpecStrength ("Vinyl Satin Specular", Range(0, 1)) = 0.0
        _SpecPower ("Specular Tightness", Float) = 20.0
        _BounceStrength ("Stage Floor Bounce", Range(0, 1)) = 0.0
        _FaceExprTex ("Face Expression 2x2 Atlas", 2D) = "black" {}
        _FaceExprST ("Expression Cell Scale(xy) Offset(zw)", Vector) = (0.5, 0.5, 0.0, 0.5)
        _FaceExprWeight ("Face Expression Blend", Range(0, 1)) = 0.0
        _HairRecolorWeight ("Hair-Only Mask Recolor Weight", Range(0, 1)) = 0.0
        _HairBaseLuma ("Hair Original Median Luma", Float) = 0.82
        _HairDyeColor ("Hair Dye Main Color", Color) = (1,1,1,1)
        _HairShadowColor ("Hair Dye Shadow Color", Color) = (0.75,0.65,0.72,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        // 单 Pass 盲盒黏土人哑光 PVC 手办 PBR-Toon 着色（同时 100% 向后兼容 2.5D 棋盘迷你裙）：
        // - _SoftWrap > 0 时启用：柔和球体漫反射 + 暖桃次表面散射 (SSS) + 哑光 PVC 柔光高光 + 烘焙 3D AO + 舞台底面暖反光！
        // - 支持 3 区精准染色（全衣柜 66 款连衣裙保持纯白领口/蕾丝 + 专属主色布料 + 撞色蝴蝶结）。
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
            float _UseVertexAO;
            float _SoftWrap;
            float _SpecStrength;
            float _SpecPower;
            float _BounceStrength;
            sampler2D _FaceExprTex;
            float4 _FaceExprST;
            float _FaceExprWeight;
            float _HairRecolorWeight;
            float _HairBaseLuma;
            fixed4 _HairDyeColor;
            fixed4 _HairShadowColor;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldN : TEXCOORD1;
                float3 viewDir : TEXCOORD2;
                float2 uv2 : TEXCOORD3;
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
                o.uv2 = v.uv2;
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

                // 像素级纯头发 Alpha 遮罩保明暗染色（仅对 tex.a>0 的头发区域换色，瓷肌/双眸/眉毛/腮红/发卡/蝴蝶结 100% 原封不动；
                // 原版 hair_apricot / hair_milktea_long 默认 _HairRecolorWeight=0，与原版混元3D贴图 100.000% 像素一致！）
                float hairMask = 0.0;
                if (_HairRecolorWeight > 0.001)
                {
                    hairMask = saturate(tex.a * _HairRecolorWeight);
                    float hLum = dot(baseCol, float3(0.299, 0.587, 0.114));
                    float rel = clamp(hLum / max(_HairBaseLuma, 0.35), 0.42, 1.25);
                    float3 dyed = lerp(_HairShadowColor.rgb, _HairDyeColor.rgb, smoothstep(0.60, 1.04, rel));
                    float hi = smoothstep(1.03, 1.22, rel) * 0.12;
                    dyed = saturate(dyed * (0.90 + 0.12 * saturate(rel)) + hi);
                    baseCol = lerp(baseCol, dyed, hairMask);
                }

                // 面部动态表情 UV2 无缝叠加（零额外网格、零外描边伪影、默认态 Weight=0 与原模 100% 像素一致！）
                if (_FaceExprWeight > 0.001 && i.uv2.x > 0.002 && i.uv2.x < 0.998 && i.uv2.y > 0.002 && i.uv2.y < 0.998)
                {
                    float2 safeUV = clamp(i.uv2, 0.004, 0.996);
                    float2 exprUV = safeUV * _FaceExprST.xy + _FaceExprST.zw;
                    fixed4 expr = tex2D(_FaceExprTex, exprUV);
                    baseCol = lerp(baseCol, expr.rgb, saturate(expr.a * _FaceExprWeight));
                }

                float3 N = normalize(i.worldN);
                float3 L = normalize(_LightDir.xyz);
                float3 V = normalize(i.viewDir);
                float ndl = dot(N, L);
                float ndv = max(0.0, dot(N, V));
                float ao = lerp(1.0, saturate(i.vcol.a), step(0.5, _UseVertexAO));

                if (_SoftWrap > 0.01)
                {
                    // === 盲盒黏土人哑光 PVC 手办 PBR-Toon 渲染 ===
                    // 1. 柔和球体奶油漫反射（Half-Lambert 融合柔阶过渡，给圆脸/刘海/泡泡袖/百褶裙真实 3D 体积感！）
                    float hl = ndl * 0.5 + 0.5;
                    float litFactor = lerp(
                        smoothstep(0.16, 0.74, hl),
                        smoothstep(0.08, 0.66, hl),
                        _IsFace
                    );
                    // 烘焙 3D AO 压暗下巴底/领口下/蝴蝶结下/腰带下/裙褶谷
                    float occLit = litFactor * lerp(0.52, 1.0, ao);

                    // 温润色相偏移阴影（衣服偏柔和熏衣草紫红，皮肤/头发偏暖蜜桃粉，绝不发灰脏！）
                    float3 clothShadow = float3(0.75, 0.69, 0.84);
                    float3 faceShadow  = float3(0.92, 0.80, 0.82);
                    float3 shadowTint  = lerp(clothShadow, faceShadow, _IsFace);

                    float3 clothLit = float3(1.05, 1.04, 1.02);
                    float3 faceLit  = float3(1.10, 1.05, 1.02);
                    float3 litTint  = lerp(clothLit, faceLit, _IsFace);

                    float3 lit = baseCol * lerp(shadowTint, litTint, occLit);

                    // 2. 暖蜜桃次表面散射 (SSS) 终结带：赋予 PVC 黏土人肌肤与糖果裙可触摸的温润透光质感！
                    float sss = exp(-pow((ndl + 0.06) * 2.8, 2.0)) * ao;
                    lit += baseCol * float3(0.11, 0.045, 0.032) * (sss * (0.45 + 0.55 * _IsFace));

                    // 3. 哑光 PVC 柔光箱高光（头发柔美丝绒高光 + 褶裙/蝴蝶结丝缎光泽 + 玛丽珍皮鞋漆皮高光！）
                    float3 H = normalize(L + V);
                    float ndh = max(0.0, dot(N, H));
                    float luma = dot(baseCol, float3(0.299, 0.587, 0.114));
                    float sat = max(baseCol.r, max(baseCol.g, baseCol.b)) - min(baseCol.r, min(baseCol.g, baseCol.b));
                    float isGlossShoe = step(0.5, _IsFace) * step(luma, 0.42) * step(baseCol.b * 1.20, baseCol.r) * (1.0 - hairMask);
                    // 脸部瓷肌保持丝绒哑光（绝不在鼻梁/脸颊出油光白点！），同时完整保留头发丝缎光泽与玛丽珍漆皮高光！
                    float isMatteSkin = step(0.5, _IsFace) * smoothstep(0.70, 0.82, luma) * (1.0 - smoothstep(0.16, 0.28, sat)) * (1.0 - hairMask);
                    float specPow = lerp(_SpecPower, 44.0, isGlossShoe);
                    float specMul = lerp(_SpecStrength, max(_SpecStrength * 2.5, 0.42), isGlossShoe);
                    specMul *= lerp(1.0, 0.14, isMatteSkin);
                    // 脸部高光略轻以免油脸，头顶/发丝/衣裙/皮鞋保留鲜活盲盒高光
                    float specMask = smoothstep(-0.05, 0.40, ndl) * ao;
                    float spec = pow(ndh, specPow) * specMask * specMul;
                    lit += float3(1.0, 0.985, 0.965) * spec;

                    // 4. 暖粉秀台圆盘底面反光 + 柔和舞台暖金轮廓光（让手办自然融入暖调秀台环境！）
                    float floorBounce = saturate(-N.y * 0.75 + 0.15) * _BounceStrength * ao;
                    lit += baseCol * float3(0.14, 0.10, 0.08) * floorBounce;

                    float rim = pow(saturate(1.0 - ndv), 2.8) * saturate(N.y * 0.45 + 0.65) * ao;
                    lit += float3(1.0, 0.94, 0.89) * (rim * _RimStrength * lerp(1.0, 0.48, _IsFace));

                    return fixed4(saturate(lit), 1.0);
                }

                // 棋盘 2.5D 飞行迷你裙保留原清透赛璐璐二阶着色（不受手办模式影响）
                float shadowEdge = lerp(-0.14, -0.52, _IsFace);
                float bandW = lerp(0.055, 0.095, _IsFace);
                float shadowStep = smoothstep(shadowEdge - bandW, shadowEdge + bandW, ndl);
                float hiStep = smoothstep(0.64, 0.78, ndl) * (1.0 - _IsFace);

                float3 clothShadow = float3(0.84, 0.79, 0.90);
                float3 faceShadow  = float3(0.99, 0.91, 0.92);
                float3 shadowCol = baseCol * lerp(clothShadow, faceShadow, _IsFace);
                float3 clothLit  = float3(1.05, 1.04, 1.03);
                float3 faceLit   = float3(1.12, 1.07, 1.04);
                float3 midCol    = baseCol * lerp(clothLit, faceLit, _IsFace);
                float3 hiCol     = baseCol * float3(1.08, 1.06, 1.04) + float3(0.022, 0.020, 0.018);

                float3 lit = lerp(shadowCol, midCol, shadowStep);
                lit = lerp(lit, hiCol, hiStep);

                float tightRim = smoothstep(0.66, 0.84, 1.0 - ndv) * saturate(ndl + 0.35);
                lit += float3(1.0, 0.98, 0.96) * (tightRim * _RimStrength * 0.55 * (1.0 - _IsFace));

                return fixed4(saturate(lit), 1.0);
            }
            ENDCG
        }
    }
}
