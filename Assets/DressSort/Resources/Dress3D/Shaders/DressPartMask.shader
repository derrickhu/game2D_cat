Shader "DressSort/PartMask3D"
{
    Properties
    {
        _PartId ("Part Mask ID", Float) = 0.5
        _SubPartMode ("Enable Dress Sub-Part ID", Float) = 0.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        // 轻量离屏辅助通道着色器（配合 Camera.SetReplacementShader 使用，WebGL1 100% 兼容）：
        // R = 精确部位/子部位 ID（头/发=0.22, 四肢=0.42, 裙主布料=0.62, 领口花边=0.74, 蝴蝶结腰带=0.86, 翅膀=1.00）
        // G = 线性视角深度（精准捕捉刘海压额头、双层蛋糕裙叠层、蝴蝶结压胸口等深度重叠！）
        // B = 视角法线朝向因子 saturate(viewN.z)（用于掠射角防误触，脸颊光滑弧面 0 杂线！）
        // A = 1.0 实体占位标记（背景清除为 0, 1, 0.5, 0）
        Pass
        {
            Name "PART_MASK"
            Cull Back
            ZWrite On
            ZTest LEqual
            ColorMask RGBA

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _PartId;
            float _SubPartMode;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color  : COLOR;
            };

            struct v2f
            {
                float4 pos    : SV_POSITION;
                float  viewZ  : TEXCOORD0;
                float  faceZ  : TEXCOORD1;
                fixed4 vcol   : COLOR;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 vp = UnityObjectToViewPos(v.vertex);
                // 相机距原点 4.15m，角色前后跨度约 0.9m → 精确映射到 [0.15..0.85] 高精度区间
                o.viewZ = saturate((-vp.z - 3.30) / 1.70);
                float3 vn = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));
                o.faceZ = saturate(vn.z);
                o.vcol = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float pid = _PartId;
                if (_SubPartMode > 2.5)
                {
                    // 假发（含挑染发束，挑染不额外勾黑框）：主/挑染头发(0.52) / 发卡蝴蝶结花饰(0.86)
                    pid = (i.vcol.b > i.vcol.r && i.vcol.b > i.vcol.g) ? 0.86 : 0.52;
                }
                else if (_SubPartMode > 1.5)
                {
                    // 假发（含贝雷帽/遮阳帽/珠链，帽体与发饰均清晰勾内轮廓线！）：头发(0.52) / 帽体珠链(0.74) / 蝴蝶结花徽(0.86)
                    if (i.vcol.b > i.vcol.r && i.vcol.b > i.vcol.g)
                        pid = 0.86;
                    else if (i.vcol.g > i.vcol.r && i.vcol.g > i.vcol.b)
                        pid = 0.74;
                    else
                        pid = 0.52;
                }
                else if (_SubPartMode > 0.5)
                {
                    // 连衣裙 3 区硬切换：主布料(0.62) / 白领&袖口&蕾丝衬裙(0.74) / 3D 蝴蝶结&腰带(0.86)
                    if (i.vcol.b > i.vcol.r && i.vcol.b > i.vcol.g)
                        pid = 0.86;
                    else if (i.vcol.g > i.vcol.r && i.vcol.g > i.vcol.b)
                        pid = 0.74;
                    else
                        pid = 0.62;
                }
                return fixed4(pid, i.viewZ, i.faceZ, 1.0);
            }
            ENDCG
        }
    }
}
