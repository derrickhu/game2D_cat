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

                // 清透日系动漫赛璐璐二阶平涂光影（彻底告别灰蒙蒙宽过渡与发雾泛白 Fresnel 边！）：
                // - 衣服采用利落清晰的色相偏紫罗兰赛璐璐阴影，填色通透饱满；
                // - 头部/脸部 0 泛白雾化，保留 100% 锐利深邃眉眼与粉嫩蜜桃肌，仅在极暗侧给柔和暖粉影！
                float shadowEdge = lerp(-0.14, -0.52, _IsFace);
                float bandW = lerp(0.055, 0.095, _IsFace);
                float shadowStep = smoothstep(shadowEdge - bandW, shadowEdge + bandW, ndl);
                float hiStep = smoothstep(0.64, 0.78, ndl) * (1.0 - _IsFace);

                float3 clothShadow = float3(0.84, 0.79, 0.90);
                float3 faceShadow  = float3(0.99, 0.91, 0.92);
                float3 shadowCol = baseCol * lerp(clothShadow, faceShadow, _IsFace);
                // 乘法暖粉提亮（绝不加白雾！深棕瞳孔与睫毛保持 100% 浓郁锐利，同时肤色粉嫩通透如瓷肌！）
                float3 clothLit  = float3(1.05, 1.04, 1.03);
                float3 faceLit   = float3(1.12, 1.07, 1.04);
                float3 midCol    = baseCol * lerp(clothLit, faceLit, _IsFace);
                float3 hiCol     = baseCol * float3(1.08, 1.06, 1.04) + float3(0.022, 0.020, 0.018);

                float3 lit = lerp(shadowCol, midCol, shadowStep);
                lit = lerp(lit, hiCol, hiStep);

                // 仅在衣服受光侧给一缕极窄清透赛璐璐边缘反光（头脸 0 雾边，彻底消除“糊糊的”边缘泛白感！）
                float ndv = max(0.0, dot(N, V));
                float tightRim = smoothstep(0.66, 0.84, 1.0 - ndv) * saturate(ndl + 0.35);
                lit += float3(1.0, 0.98, 0.96) * (tightRim * _RimStrength * 0.55 * (1.0 - _IsFace));

                return fixed4(saturate(lit), 1.0);
            }
            ENDCG
        }
    }
}
