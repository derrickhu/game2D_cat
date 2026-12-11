Shader "DressSort/PartMask3D"
{
    Properties
    {
        _PartId ("Part Mask ID", Float) = 0.5
        _SubPartMode ("Enable Dress Sub-Part ID", Float) = 0.0
        _ViewZNear ("View Depth Near (m)", Float) = 3.30
        _ViewZRange ("View Depth Range (m)", Float) = 1.70
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        // 轻量离屏辅助通道着色器（配合 Camera.SetReplacementShader 使用，WebGL1/2 100% 兼容）：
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
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float _PartId;
            float _SubPartMode;
            float _ViewZNear;
            float _ViewZRange;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color  : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos    : SV_POSITION;
                float  viewZ  : TEXCOORD0;
                float  faceZ  : TEXCOORD1;
                fixed4 vcol   : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 vp = UnityObjectToViewPos(v.vertex);
                // 支持同步透视推镜时动态调整深度窗口（默认 3.30 / 1.70 与 Option B 像素一致）
                float zNear = max(_ViewZNear, 0.25);
                float zRange = max(_ViewZRange, 0.50);
                o.viewZ = saturate((-vp.z - zNear) / zRange);
                float3 vn = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));
                o.faceZ = saturate(vn.z);
                o.vcol = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float pid = _PartId;
                if (_SubPartMode > 2.5)
                {
                    pid = (i.vcol.b > i.vcol.r && i.vcol.b > i.vcol.g) ? 0.86 : 0.52;
                }
                else if (_SubPartMode > 1.5)
                {
                    if (i.vcol.b > i.vcol.r && i.vcol.b > i.vcol.g)
                        pid = 0.86;
                    else if (i.vcol.g > i.vcol.r && i.vcol.g > i.vcol.b)
                        pid = 0.74;
                    else
                        pid = 0.52;
                }
                else if (_SubPartMode > 0.5)
                {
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
