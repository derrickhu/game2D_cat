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
        _WingFinish ("Wing Finish Group", Float) = 0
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
            half _WingFinish;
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
                float3 bind : TEXCOORD2;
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
                float3 bind : TEXCOORD4;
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
                o.bind = v.bind;
                o.vcol = v.color;
                return o;
            }

            // Stable rest coordinates keep the broad, curved locks attached during
            // head turns and ponytail motion. Only the light moves across the hair.
            half3 HairLight(float3 p, half3 dye, half3 n, half3 h, half nv, half nl, half ao)
            {
                float angle = atan2(p.x, -p.y + .00001);
                float curve = angle + .083 * sin(10.0 * p.z + 2.0 * angle)
                            + .16 * sin(3.0 * angle + 3.2 * p.z)
                            + .085 * sin(5.0 * angle - 4.0 * p.z);
                half spread = smoothstep(.005, .044, dot(p.xy, p.xy));
                half ridge = cos(13.0 * curve);
                half split = sin(21.0 * curve + .6 * ridge);
                half strand = sin(43.0 * curve + 1.9 * split + 5.0 * p.z);
                half relief = spread * (.46 * ridge + .34 * split + .20 * strand);
                half key = smoothstep(-.42, .93, nl);
                half edge = 1.0 - nv;
                half depth = smoothstep(.56, 1.42, p.z);
                half lum = dot(dye, half3(.299, .587, .114));
                half dark = 1.0 - smoothstep(.14, .52, lum);
                half3 base = saturate(lum + (dye - lum) * 1.05);
                base *= half3(1.024, .974, .953);
                half3 shade = base * half3(.678, .544, .586) + half3(.032, .017, .038);
                half3 lit = lerp(shade, base * half3(1.01, .979, .963), .16 + .82 * key);
                lit *= (.83 + .17 * ao) * (.967 + .033 * depth + .124 * relief);
                // Broad satin and a broken, narrower catchlight. Keep dark dyes
                // readable at the tips and avoid a white plastic cap on pale hair.
                half band = n.y - h.y + .13 * n.x + .076 * relief;
                half soft = saturate(1.0 - band * band * 7.0);
                half fine = saturate(1.0 - band * band * 46.0);
                half spec = (.092 * soft * soft + .126 * fine * fine * (.60 + .64 * relief));
                half3 pearl = lerp(half3(1, .88, .77), .38 + .62 * base, .52);
                lit += pearl * (spec * nv * ao * (.45 + .63 * key) * (1.0 + .12 * dark));
                lit += _RoomFill.rgb * edge * edge * (.035 + .087 * key) * ao;
                lit += _FloorFill.rgb * (.023 * dark + .022 * saturate(-n.y)) * ao;
                return lit;
            }

            // Palette alpha encodes a continuous finish from brushed cloth
            // through nacre and cut glass to polished hardware. Contact shadow
            // is baked per vertex, so the two halves can move independently.
            half3 WingLight(float3 p, half4 swatch, half3 n, half3 h, half nv, half nl, half ao)
            {
                half polish = swatch.a;
                half gold = smoothstep(.87, .96, polish);
                half glass = smoothstep(.65, .77, polish) * (1 - gold);
                half key = smoothstep(-.68, .91, nl);
                half rim = (1 - nv) * (1 - nv);
                half shine = saturate(dot(n, h));
                half gloss = pow(shine, 9 + 39 * polish);
                half3 shade = lerp(half3(.73, .655, .735), half3(.86, .53, .29), gold);
                half3 lit = swatch.rgb * lerp(shade, half3(1.008,.997,.988), key);
                half3 reflection = lerp(half3(.65,.98,1), half3(1,.76,.97), saturate(.48 + n.y));
                half glint = gloss * (.014 + polish * .41) + rim * (.055 + polish * .09);
                lit += lerp(half3(1,.94,.92), half3(1,.87,.54), gold) * glint;
                lit += reflection * (glass * (.12 * rim + .07 * key));
                lit += gold * half3(.31,.19,.04) * smoothstep(.72,.93,abs(n.y));
                lit += half3(.027,.024,.026) * saturate(abs(p.x)*1.6 + (p.z-.61)*.95);
                // Fine flocking on the soft pieces. Filter in rest space at a
                // distance so the grain cannot sparkle across moving silhouettes.
                float2 q = p.xz * 196 + p.y * float2(33, 57);
                half grain = frac(52.982 * frac(dot(floor(q), float2(.06711, .005837)))) - .5;
                half soft = 1 - smoothstep(.20, .56, polish);
                lit *= 1 + .075 * soft * grain * saturate(1.55 - length(fwidth(q)));
                half band = .5 + .5 * sin(6 * n.y + 2 * n.x + p.z * 10.0);
                lit += glass * (.083 * band - .045) * half3(.55,1,1);
                return lit * lerp(.075,1,ao);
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

                // 待机直接用模型原始贴图，眨眼和互动时叠加表情。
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

                // Legacy bundles have no UV3. Keep their old lighting until replaced.
                if (i.bind.z > .05 && _SoftWrap > .01 && highlightGlow <= .001)
                {
                    if (_WingFinish > .5)
                    {
                        half3 wing = WingLight(i.bind, tex, N, normalize(L + V), ndv, ndl, ao);
                        return fixed4(saturate(wing), 1);
                    }
                    // The two sewn ornaments reserve a negative expression UV.
                    // Keep their colours independent of the seven hair dyes.
                    if (_SurfaceWeights.x > .5 && i.uv2.x < -.5)
                    {
                        half light = saturate(.5h + .5h*ndl);
                        half lobe = saturate(dot(N,normalize(L+V)));
                        half3 relief = i.vcol.rgb * lerp(half3(.54,.43,.55), half3(1.09,1.04,1.01),light);
                        return fixed4(saturate(relief + .19h*pow(lobe,12)),1);
                    }
                    if (_SurfaceWeights.x > .5 && tex.a > .98)
                    {
                        half3 hair = HairLight(i.bind, baseCol, N, normalize(L + V), ndv, ndl, ao);
                        return fixed4(saturate(hair), 1);
                    }
                }

                if (_SoftWrap > 0.01)
                {
                    // === Scheme A 商业级盲盒手办 (PopMart / Pixar) 立体哑光 PVC + 织物 PBR-Toon 着色 ===
                    // 核心色彩科学（彻底去发白 + 去黄裙暗部发灰绿 + 去颈臂皮肤发冷灰）：
                    // 1. 按 _SurfaceWeights + tex.a 精准分离「头发 / 瓷肌(含颈臂) / 亮漆皮鞋 / 织物裙身 / 洁白领口」五大材质；
                    // 2. 头发与布料采用自色相深影 pow(baseCol, 1.42)（黄裙暗部→暖蜜金、青裙→宝石青、红裙→红丝绒，0 发灰发绿）；
                    // 3. 面部与颈臂皮肤独立走暖桃瓷肌次表面阴影 (0.90, 0.77, 0.75)，彻底根治冷灰暗部；
                    // 4. 浅色高明度裙子（如柠檬黄）自动触发 paleBoost 防漂白提纯，洁白领口/蕾丝严格豁免。
                    float isHairPx = _SurfaceWeights.x * saturate(tex.a);
                    float isFacePx = saturate(_SurfaceWeights.x * (1.0 - saturate(tex.a)) + _SurfaceWeights.w);
                    float isBodyPx = _SurfaceWeights.y * (1.0 - _SurfaceWeights.w);
                    float isClothPx = _SurfaceWeights.z;

                    // 1) 防发白质感提纯（仅作用于头发与有色布料，洁白领口/瓷肌保持清透不发脏）
                    float preLuma = dot(baseCol, float3(0.299, 0.587, 0.114));
                    float preSat = max(baseCol.r, max(baseCol.g, baseCol.b)) - min(baseCol.r, min(baseCol.g, baseCol.b));
                    float isPureWhiteTrim = smoothstep(0.84, 0.94, preLuma) * (1.0 - smoothstep(0.04, 0.11, preSat));
                    float isGlossShoe = isBodyPx * step(preLuma, 0.48) * step(baseCol.b * 1.12, baseCol.r);
                    float isSkinPx = saturate(isFacePx + isBodyPx * (1.0 - isGlossShoe));

                    // 头发：去粉白雾气，加深温润焦糖栗棕层次与丝绸感（色相平衡不偏荧光橘）
                    if (isHairPx > 0.01)
                    {
                        float3 richHair = pow(max(baseCol, float3(0.001, 0.001, 0.001)), float3(1.05, 1.16, 1.20));
                        float hL = dot(richHair, float3(0.299, 0.587, 0.114));
                        richHair = saturate(hL + (richHair - hL) * 1.18);
                        baseCol = lerp(baseCol, richHair, isHairPx);
                    }

                    // 服装：去浅色漂白感（浅黄/浅粉触发 paleBoost 变浓郁奶糖色；深色裙保持丝绒稳重；白领/蕾丝豁免）
                    if (isClothPx > 0.01)
                    {
                        float dyeWeight = isClothPx * (1.0 - isPureWhiteTrim);
                        float paleBoost = smoothstep(0.64, 0.90, preLuma) * smoothstep(0.08, 0.25, preSat);
                        float gPow = 1.08 + 0.13 * paleBoost;
                        float3 richCloth = pow(max(baseCol, float3(0.001, 0.001, 0.001)),
                            float3(gPow, gPow + 0.01 * paleBoost, gPow + 0.04 * paleBoost));
                        float cL = dot(richCloth, float3(0.299, 0.587, 0.114));
                        richCloth = saturate(cL + (richCloth - cL) * (1.20 + 0.16 * paleBoost));
                        baseCol = lerp(baseCol, richCloth, dyeWeight);
                    }

                    // 2) 立体雕塑感球体明暗分布 + 分材质自色相高级阴影
                    float effFace = lerp(_IsFace, 0.08, isHairPx);
                    float hl = ndl * 0.5 + 0.5;
                    float litFactor = lerp(
                        smoothstep(0.18, 0.78, hl),
                        smoothstep(0.10, 0.70, hl),
                        effFace
                    );
                    float occLit = litFactor * lerp(0.46, 1.0, ao);

                    // 服装自色相浓影：每色暗部向高饱和深同色相沉淀（黄→蜜金、青→宝石青、红→红丝绒），白领保持清透珍珠暖影
                    float3 clothShaded = pow(max(baseCol, float3(0.015, 0.015, 0.015)), float3(1.42, 1.42, 1.42)) * float3(0.76, 0.72, 0.76);
                    clothShaded = lerp(clothShaded, baseCol * float3(0.79, 0.77, 0.83), isPureWhiteTrim);

                    // 头发自色相暖栗丝绸影（适配所有深浅/彩色发色）
                    float3 hairShaded = pow(max(baseCol, float3(0.015, 0.015, 0.015)), float3(1.38, 1.42, 1.44)) * float3(0.78, 0.62, 0.61);

                    // 瓷肌 & 肢体暖桃次表面阴影（彻底告别冷灰脖子与手臂）+ 漆皮鞋深焦糖影
                    float3 skinShaded = baseCol * lerp(float3(0.89, 0.76, 0.74), float3(0.91, 0.78, 0.76), isFacePx);
                    skinShaded = lerp(skinShaded, baseCol * float3(0.50, 0.38, 0.40), isGlossShoe);

                    float3 shadedCol = clothShaded;
                    shadedCol = lerp(shadedCol, skinShaded, saturate(isSkinPx + isGlossShoe));
                    shadedCol = lerp(shadedCol, hairShaded, isHairPx);

                    float3 litTint = lerp(float3(1.01, 1.00, 0.98), float3(1.03, 0.995, 0.975), isSkinPx);
                    float3 lit = lerp(shadedCol, baseCol * litTint, occLit);

                    // 强化接缝/刘海下/领口下/裙摆内侧的烘焙 AO 实体重量感（瓷肌柔和防下巴发脏，头发与布料扎实沉稳）
                    float aoFloor = lerp(0.74, 0.87, isSkinPx);
                    lit *= lerp(aoFloor, 1.0, ao);

                    // 暖蜜桃次表面散射 (SSS) 终结带（给皮肤和柔软布料带来温润透光呼吸感）
                    float sd = (ndl + 0.04) * 3.0;
                    float sss = exp(-(sd * sd)) * ao;
                    lit += baseCol * float3(0.11, 0.044, 0.028) * (sss * (0.40 + 0.52 * isSkinPx));

                    // 3) 材质区分高光（皮鞋亮漆高光 / 头发弧面缎光带 / 织物柔光 / 瓷肌哑光）
                    float3 H = normalize(L + V);
                    float ndh = max(1e-4, dot(N, H));
                    float luma = dot(baseCol, float3(0.299, 0.587, 0.114));
                    float sat = max(baseCol.r, max(baseCol.g, baseCol.b)) - min(baseCol.r, min(baseCol.g, baseCol.b));
                    float isMatteSkin = isSkinPx * smoothstep(0.68, 0.80, luma) * (1.0 - smoothstep(0.16, 0.28, sat));
                    float specPow = lerp(_SpecPower, 48.0, isGlossShoe);
                    float specMul = lerp(_SpecStrength, max(_SpecStrength * 2.8, 0.50), isGlossShoe);
                    specMul *= lerp(1.0, 0.08, isMatteSkin);
                    float specMask = smoothstep(0.00, 0.46, ndl) * ao;
                    float clothK = smoothstep(0.16, 0.38, sat * (1.0 - luma)) * (1.0 - effFace) * (1.0 - isHairPx);
                    specMul *= lerp(1.0, 0.55, clothK);
                    float3 specCol = lerp(float3(1.0, 0.975, 0.94), saturate(baseCol * 0.55 + 0.45), clothK);
                    float spec = pow(ndh, specPow) * specMask * specMul;
                    spec *= 1.0h - dot(_SurfaceWeights.xyz, half3(.35h, .0h, .28h)) - .82h * _SurfaceWeights.w;
                    lit += specCol * spec;

                    // 4) 克制环境反射 + 方向性左窗晨光轮廓（只照向光侧，绝不给暗部蒙白雾！）
                    float floorBounce = saturate(-N.y * 0.72 + 0.10) * _BounceStrength * ao;
                    lit += baseCol * lerp(float3(0.08, 0.055, 0.040), _FloorFill.rgb * 0.074, saturate(_RoomFill.a)) * floorBounce;

                    float sunFacing = smoothstep(-0.15, 0.65, ndl);
                    float rim = pow(max(1e-4, saturate(1.0 - ndv)), 3.0) * saturate(N.y * 0.45 + 0.55) * sunFacing * ao;
                    float3 rimCol = lerp(lerp(float3(1.0, 0.94, 0.85), _RoomFill.rgb, saturate(_RoomFill.a)), saturate(baseCol * 0.55 + 0.45), clothK);
                    lit += rimCol * (rim * _RimStrength * lerp(0.85, 0.28, isSkinPx));

                    // 5) 实体手办重量感微调（暗部边缘微压深 + 头发缎光天使环 + 褶皱立体强化）
                    if (_RoomFill.a > 0.0)
                    {
                        half facing = saturate(ndv);
                        half edge = 1.0h - facing;
                        half softKey = smoothstep(-0.22h, 0.90h, ndl);
                        half shade = 1.0h - softKey;

                        // 背光边缘天鹅绒实体收边（头发/布料厚实立出，瓷肌柔和不发灰）
                        half edgeWeight = lerp(0.22h, 0.10h, isSkinPx);
                        half shadowEdgeDark = edge * edge * (0.45h + 0.55h * shade);
                        lit *= 1.0h - shadowEdgeDark * edgeWeight;

                        // 仅来自左侧拱形窗的温柔晨光侧缘补光（强度严格克制，绝不发白！）
                        half leftWindow = saturate(-N.x * 0.85h + 0.25h) * smoothstep(-0.4h, 0.5h, N.y);
                        lit += _RoomFill.rgb * (edge * edge * leftWindow * 0.10h * ao) * (0.45h + 0.55h * baseCol);

                        // 头发饱满弧面天使环光泽（仅作用于 isHairPx，面部绝不油亮！）
                        half band = N.y - 0.44h + 0.16h * N.x;
                        half shine = saturate(1.0h - band * band * 13.0h);
                        lit += isHairPx * shine * shine * facing * ao * (0.055h + 0.12h * softKey) * half3(1.0h, 0.90h, 0.78h);

                        // 肌肤暖桃立体过渡（保留瓷肌温柔红晕，暗侧微微暖桃红不发灰）
                        half skinW = isSkinPx * smoothstep(0.45h, 0.76h, luma);
                        lit += skinW * half3(0.026h, 0.002h, -0.004h) * (0.35h + 0.65h * shade);

                        // 裙子立体褶皱等色相压深（等比例压暗绝不把黄裙压偏灰绿，同时叠加向光丝绸柔光）
                        half fold = saturate(0.54h - 0.80h * ndl + 0.44h * (1.0h - ao));
                        lit *= 1.0h - isClothPx * (0.025h + fold * 0.19h);
                        lit += isClothPx * (0.35h + 0.65h * baseCol) * (0.055h * softKey * softKey * ao);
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
