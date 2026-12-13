Shader "DressSort/ComicToon3D"
{
    Properties
    {
        _MainTex ("Albedo Texture", 2D) = "white" {}
        _Color ("Tint Color", Color) = (1,1,1,1)
        _TrimColor ("Collar & Lace Trim Color", Color) = (1,0.99,0.98,1)
        _AccentColor ("Bow & Sash Accent Color", Color) = (1,0.72,0.78,1)
        _UseMaskTint ("Use 3-Zone Vertex Color Tint", Float) = 0.0
        _HighlightGlow ("Hover / Selection Glow", Range(0, 1)) = 0.0
        _PartId ("Part Mask ID", Float) = 0.5
        _SubPartMode ("Enable Dress Sub-Part ID", Float) = 0.0
        _OutlineColor ("Outline Color (Mode B / World 3D)", Color) = (0.35, 0.19, 0.21, 1)
        _OutlineWidth ("Outline Width (0 = Off, >0 = Smooth Inverted Hull)", Float) = 0.0
        _ShadowTint ("Shadow Tint", Color) = (0.91, 0.85, 0.92, 1)
        _RimStrength ("Rim Catchlight", Range(0, 1)) = 0.18
        _SurfaceWeights ("Hero hair / skin / fabric", Vector) = (0,0,0,0)
        _RoomFill ("Room edge light / strength", Vector) = (1,1,1,0)
        _FloorFill ("Reflected floor light", Vector) = (1,1,1,0)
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

        // Pass 1: 盲盒黏土人哑光 PVC 手办 PBR-Toon 着色（支持 WebGL2 GPU Instancing + 3 区染色 + 100% 兼容 Option B）：
        // - 64 件 LOD1 棋盘挂裙通过 MaterialPropertyBlock 传 _Color/_TrimColor/_AccentColor/_UseMaskTint/_HighlightGlow，合批至 5~8 DrawCalls！
        // - _SoftWrap > 0 启用柔和球体奶油漫反射 + 暖桃次表面散射 (SSS) + 哑光 PVC 柔光高光 + 烘焙 3D AO + 舞台底面暖反光。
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
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _ShadowTint;
            float _RimStrength;
            float4 _LightDir;
            half4 _RoomFill, _SurfaceWeights;
            half4 _FloorFill;
            float _IsFace;
            float _UseVertexAO;
            float _SoftWrap;
            float _SpecStrength;
            float _SpecPower;
            float _BounceStrength;
            sampler2D _FaceExprTex;
            float4 _FaceExprST;
            float _FaceExprWeight;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _TrimColor)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _AccentColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _UseMaskTint)
                UNITY_DEFINE_INSTANCED_PROP(float, _HighlightGlow)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _OutlineColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _OutlineWidth)
                UNITY_DEFINE_INSTANCED_PROP(float, _HairRecolorWeight)
                UNITY_DEFINE_INSTANCED_PROP(float, _HairBaseLuma)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _HairDyeColor)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _HairShadowColor)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldN : TEXCOORD1;
                float3 viewDir : TEXCOORD2;
                float2 uv2 : TEXCOORD3;
                fixed4 vcol : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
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
                UNITY_SETUP_INSTANCE_ID(i);

                fixed4 colMain = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                fixed4 colTrim = UNITY_ACCESS_INSTANCED_PROP(Props, _TrimColor);
                fixed4 colAccent = UNITY_ACCESS_INSTANCED_PROP(Props, _AccentColor);
                float useMaskTint = UNITY_ACCESS_INSTANCED_PROP(Props, _UseMaskTint);
                float highlightGlow = UNITY_ACCESS_INSTANCED_PROP(Props, _HighlightGlow);

                fixed4 tex = tex2D(_MainTex, i.uv);
                float3 tint = colMain.rgb;
                if (useMaskTint > 0.5)
                {
                    // R=主布料(_Color) / G=白领&蕾丝(_TrimColor) / B=蝴蝶结&腰带(_AccentColor)
                    if (i.vcol.b > i.vcol.r && i.vcol.b > i.vcol.g)
                        tint = colAccent.rgb;
                    else if (i.vcol.g > i.vcol.r && i.vcol.g > i.vcol.b)
                        tint = colTrim.rgb;
                    else
                        tint = colMain.rgb;
                }
                float3 baseCol = tex.rgb * tint;

                // 像素级纯头发/纯裙身主布料 Alpha 遮罩保明暗染色（GPU Instanced！仅对 tex.a>0 区域换色，白领/瓷肌/蝴蝶结 100% 保持原样！）
                float hairRecolorW = UNITY_ACCESS_INSTANCED_PROP(Props, _HairRecolorWeight);
                float hairMask = 0.0;
                if (hairRecolorW > 0.001)
                {
                    float hairBaseLuma = UNITY_ACCESS_INSTANCED_PROP(Props, _HairBaseLuma);
                    fixed4 hairDyeCol = UNITY_ACCESS_INSTANCED_PROP(Props, _HairDyeColor);
                    fixed4 hairShdCol = UNITY_ACCESS_INSTANCED_PROP(Props, _HairShadowColor);
                    hairMask = saturate(tex.a * hairRecolorW);
                    float hLum = dot(baseCol, float3(0.299, 0.587, 0.114));
                    float rel = clamp(hLum / max(hairBaseLuma, 0.20), 0.42, 1.25);
                    float3 dyed = lerp(hairShdCol.rgb, hairDyeCol.rgb, smoothstep(0.60, 1.04, rel));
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
                    float hl = ndl * 0.5 + 0.5;
                    float litFactor = lerp(
                        smoothstep(0.16, 0.74, hl),
                        smoothstep(0.08, 0.66, hl),
                        _IsFace
                    );
                    float occLit = litFactor * lerp(0.52, 1.0, ao);

                    float3 clothShadow = float3(0.75, 0.69, 0.84);
                    float3 faceShadow  = float3(0.92, 0.80, 0.82);
                    float3 shadowTint  = lerp(clothShadow, faceShadow, _IsFace);

                    float3 clothLit = float3(1.05, 1.04, 1.02);
                    float3 faceLit  = float3(1.10, 1.05, 1.02);
                    float3 litTint  = lerp(clothLit, faceLit, _IsFace);

                    float3 lit = baseCol * lerp(shadowTint, litTint, occLit);

                    // 暖蜜桃次表面散射 (SSS) 终结带（严禁 pow(负数, 2.0)，避免 Metal/WebGL2 产生 NaN 亮斑！）
                    float sd = (ndl + 0.06) * 2.8;
                    float sss = exp(-(sd * sd)) * ao;
                    lit += baseCol * float3(0.11, 0.045, 0.032) * (sss * (0.45 + 0.55 * _IsFace));

                    // 哑光 PVC 柔光箱高光
                    float3 H = normalize(L + V);
                    float ndh = max(1e-4, dot(N, H));
                    float luma = dot(baseCol, float3(0.299, 0.587, 0.114));
                    float sat = max(baseCol.r, max(baseCol.g, baseCol.b)) - min(baseCol.r, min(baseCol.g, baseCol.b));
                    float isGlossShoe = step(0.5, _IsFace) * step(luma, 0.42) * step(baseCol.b * 1.20, baseCol.r) * (1.0 - hairMask);
                    float isMatteSkin = step(0.5, _IsFace) * smoothstep(0.70, 0.82, luma) * (1.0 - smoothstep(0.16, 0.28, sat)) * (1.0 - hairMask);
                    float specPow = lerp(_SpecPower, 44.0, isGlossShoe);
                    float specMul = lerp(_SpecStrength, max(_SpecStrength * 2.5, 0.42), isGlossShoe);
                    specMul *= lerp(1.0, 0.14, isMatteSkin);
                    float specMask = smoothstep(-0.05, 0.40, ndl) * ao;
                    // 饱和低亮度布料（深红/藏青/墨绿）：纯白高光与轮廓光会变成发灰油光条纹 → 按布料色相染色并降强度，保丝绒哑光 PVC 质感（清透水手蓝等中高亮度色 k≈0 不受影响）
                    float clothK = smoothstep(0.18, 0.40, sat * (1.0 - luma)) * (1.0 - step(0.5, _IsFace)) * (1.0 - hairMask);
                    specMul *= lerp(1.0, 0.55, clothK);
                    float3 specCol = lerp(float3(1.0, 0.985, 0.965), saturate(baseCol * 0.55 + 0.45), clothK);
                    float spec = pow(ndh, specPow) * specMask * specMul;
                    spec *= 1.0h - dot(_SurfaceWeights.xyz, half3(.50h, .0h, .38h)) - .85h * _SurfaceWeights.w;
                    lit += specCol * spec;

                    // 暖粉秀台底面反光 + 柔和舞台暖金轮廓光
                    float floorBounce = saturate(-N.y * 0.75 + 0.15) * _BounceStrength * ao;
                    lit += baseCol * float3(0.14, 0.10, 0.08) * floorBounce;

                    float rim = pow(max(1e-4, saturate(1.0 - ndv)), 2.8) * saturate(N.y * 0.45 + 0.65) * ao;
                    float3 rimCol = lerp(float3(1.0, 0.94, 0.89), saturate(baseCol * 0.50 + 0.50), clothK);
                    lit += rimCol * (rim * _RimStrength * lerp(1.0, 0.48, _IsFace) * lerp(1.0, 0.70, clothK));

                    // Hero only. Soft grazing light from the open side of the set.
                    // Compensate for the broad baked key, preserving dark dyed cloth.
                    if (_RoomFill.a > 0.0)
                    {
                        half facing = saturate(ndv);
                        half edge = 1.0h - facing;
                        half side = saturate(0.52h + 0.46h * N.x + 0.24h * N.y);
                        half occlusion = lerp(0.68h, 1.0h, ao);
                        half fill = (1.0h - smoothstep(-0.42h, 0.80h, ndl)) * occlusion;
                        half fabric = _FloorFill.a;
                        half3 reflectance = lerp(0.38h + 0.62h * baseCol, 0.14h + 0.86h * baseCol, clothK);
                        half edgeLight = edge * (0.55h + side) * smoothstep(-0.8h, 0.38h, N.y);
                        half3 ambient = _RoomFill.rgb * (edgeLight * (0.26h + 0.12h * fabric) + 0.08h * fill);
                        ambient += _FloorFill.rgb * (0.115h * floorBounce);
                        half form = (1.0h - 0.17h * fill - 0.10h * (1.0h - ao)) * (1.0h - 0.035h * fabric);
                        lit = lerp(lit, lit * form + ambient * reflectance * occlusion, _RoomFill.a);

                        // Follow the curved hair mass with a wide satin lobe and soft shoulder.
                        half band = N.y - .48h + .17h * N.x;
                        half shine = saturate(1.0h - band * band * 11.0h);
                        half softKey = smoothstep(-.25h, .95h, ndl);
                        half shade = 1.0h - softKey;
                        lit *= 1.0h - _SurfaceWeights.x * (.012h + .095h * shade);
                        lit += _SurfaceWeights.x * shine * shine * facing * ao *
                               (.025h + .065h * softKey) * half3(1, .86h, .72h);

                        // Warm the skin terminator without lifting eyes or leather shoes.
                        half skin = _SurfaceWeights.y * smoothstep(.48h, .78h, luma);
                        half3 peach = baseCol * half3(1.075h,1.02h,1.00h);
                        lit = lerp(lit, peach, skin * .58h);
                        lit += skin * half3(.027h,.003h,.005h) * (.5h + shade);

                        // Emphasize the actual pleat normals and occlusion in the cloth.
                        half fold = saturate(.54h - .78h * ndl + .38h * (1.0h - ao));
                        lit *= 1.0h - _SurfaceWeights.z * (.032h + fold * half3(.30h,.245h,.16h));
                        lit += _SurfaceWeights.z * reflectance * (.056h * softKey * softKey * ao);
                    }

                    // 3D 拖拽磁吸高亮 / 归类流光加成（默认 0 零开销）
                    if (highlightGlow > 0.001)
                    {
                        float hRim = pow(max(1e-4, saturate(1.0 - ndv)), 2.0);
                        lit += float3(1.0, 0.91, 0.62) * (highlightGlow * (0.14 + 0.36 * hRim));
                    }

                    return fixed4(saturate(lit), 1.0);
                }

                // 清透赛璐璐二阶着色（适用于 2.5D 回退与轻量场景件）
                float shadowEdge = lerp(-0.14, -0.52, _IsFace);
                float bandW = lerp(0.055, 0.095, _IsFace);
                float shadowStep = smoothstep(shadowEdge - bandW, shadowEdge + bandW, ndl);
                float hiStep = smoothstep(0.64, 0.78, ndl) * (1.0 - _IsFace);

                float3 clothShadow2 = float3(0.84, 0.79, 0.90);
                float3 faceShadow2  = float3(0.99, 0.91, 0.92);
                float3 shadowCol = baseCol * lerp(clothShadow2, faceShadow2, _IsFace);
                float3 clothLit2  = float3(1.05, 1.04, 1.03);
                float3 faceLit2   = float3(1.12, 1.07, 1.04);
                float3 midCol    = baseCol * lerp(clothLit2, faceLit2, _IsFace);
                float3 hiCol     = baseCol * float3(1.08, 1.06, 1.04) + float3(0.022, 0.020, 0.018);

                float3 lit2 = lerp(shadowCol, midCol, shadowStep);
                lit2 = lerp(lit2, hiCol, hiStep);

                float tightRim = smoothstep(0.66, 0.84, 1.0 - ndv) * saturate(ndl + 0.35);
                lit2 += float3(1.0, 0.98, 0.96) * (tightRim * _RimStrength * 0.55 * (1.0 - _IsFace));

                if (highlightGlow > 0.001)
                {
                    float hRim2 = pow(max(1e-4, saturate(1.0 - ndv)), 2.0);
                    lit2 += float3(1.0, 0.91, 0.62) * (highlightGlow * (0.14 + 0.34 * hRim2));
                }

                return fixed4(saturate(lit2), 1.0);
            }
            ENDCG
        }

        // Pass 2: 可选平滑切线空间 Inverted-Hull 漫画外描边（用于 Phase 0 Mode B 同框对比 & 3D 世界立体描边）
        // - 当 _OutlineWidth <= 0.0001 时直接退化到裁剪体之外，0 像素着色开销，100% 不影响 Mode A Option B！
        // - 当 _OutlineWidth > 0.0001 时，使用 Dress3DAssetImporter 预烘焙的焊接平滑法线 (v.tangent.xyz, w=1) 外扩，绝不裂缝！
        Pass
        {
            Name "OUTLINE"
            Cull Front
            ZWrite On
            ZTest LEqual
            ColorMask RGBA

            CGPROGRAM
            #pragma vertex vertOutline
            #pragma fragment fragOutline
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _IsFace;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _TrimColor)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _AccentColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _UseMaskTint)
                UNITY_DEFINE_INSTANCED_PROP(float, _HighlightGlow)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _OutlineColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _OutlineWidth)
                UNITY_DEFINE_INSTANCED_PROP(float, _HairRecolorWeight)
                UNITY_DEFINE_INSTANCED_PROP(float, _HairBaseLuma)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _HairDyeColor)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _HairShadowColor)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata_o
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f_o
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 vcol : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f_o vertOutline(appdata_o v)
            {
                v2f_o o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.vcol = v.color;

                float ow = UNITY_ACCESS_INSTANCED_PROP(Props, _OutlineWidth);
                if (ow <= 0.0001)
                {
                    o.pos = float4(2.0, 2.0, 2.0, 1.0);
                    return o;
                }

                float3 smoothN = (v.tangent.w > 0.5 && dot(v.tangent.xyz, v.tangent.xyz) > 0.01)
                    ? normalize(v.tangent.xyz)
                    : normalize(v.normal);

                float3 viewPos = UnityObjectToViewPos(v.vertex.xyz);
                float dist = max(0.5, -viewPos.z);
                float worldExtrude = ow * clamp(dist * 0.24, 0.55, 2.2) * lerp(1.0, 0.72, _IsFace);
                float3 extruded = v.vertex.xyz + smoothN * worldExtrude;
                o.pos = UnityObjectToClipPos(float4(extruded, 1.0));

                #if defined(UNITY_REVERSED_Z)
                    o.pos.z -= 0.00012 * o.pos.w;
                #else
                    o.pos.z += 0.00012 * o.pos.w;
                #endif
                return o;
            }

            fixed4 fragOutline(v2f_o i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                fixed4 outCol = UNITY_ACCESS_INSTANCED_PROP(Props, _OutlineColor);
                fixed4 colMain = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                fixed4 colTrim = UNITY_ACCESS_INSTANCED_PROP(Props, _TrimColor);
                fixed4 colAccent = UNITY_ACCESS_INSTANCED_PROP(Props, _AccentColor);
                float useMaskTint = UNITY_ACCESS_INSTANCED_PROP(Props, _UseMaskTint);

                float3 tint = colMain.rgb;
                if (useMaskTint > 0.5)
                {
                    if (i.vcol.b > i.vcol.r && i.vcol.b > i.vcol.g)
                        tint = colAccent.rgb;
                    else if (i.vcol.g > i.vcol.r && i.vcol.g > i.vcol.b)
                        tint = colTrim.rgb;
                }
                fixed4 texSample = tex2D(_MainTex, i.uv);
                fixed3 edgeAlbedo = texSample.rgb * tint;
                float hairRecolorW = UNITY_ACCESS_INSTANCED_PROP(Props, _HairRecolorWeight);
                if (hairRecolorW > 0.001)
                {
                    fixed4 hairDyeCol = UNITY_ACCESS_INSTANCED_PROP(Props, _HairDyeColor);
                    edgeAlbedo = lerp(edgeAlbedo, hairDyeCol.rgb, saturate(texSample.a * hairRecolorW));
                }
                fixed3 tinted = saturate(edgeAlbedo * fixed3(0.42, 0.36, 0.39));
                fixed3 finalCol = lerp(outCol.rgb, tinted, 0.34);
                // 描边亮度上限：白裙/亮红/粉彩也始终保持清脆暖可可勾线，绝不发灰发浅
                float outLuma = dot(finalCol, fixed3(0.299, 0.587, 0.114));
                finalCol *= min(1.0, 0.25 / max(outLuma, 1e-3));
                return fixed4(finalCol, 1.0);
            }
            ENDCG
        }
    }
}
