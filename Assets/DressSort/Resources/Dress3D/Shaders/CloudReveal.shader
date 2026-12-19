Shader "DressSort/CloudReveal"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sky", 2D) = "white" {}
        _Reveal ("Centre out", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            half _Reveal;
            struct Fragment
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 offset : TEXCOORD1;
                float2 grid : TEXCOORD2;
                half coverage : TEXCOORD3;
            };

            Fragment vert(appdata_full input)
            {
                Fragment o;
                o.pos = UnityObjectToClipPos(input.vertex);
                o.uv = input.texcoord.xy;
                // Use screen position so the reveal is independent of atlas UVs.
                o.offset = (o.pos.xy / o.pos.w) * .5;
                // Odd counts keep one whole tile centred, with near-square cells on tall phones.
                o.grid = float2(11, 2 * floor(5.5 * _ScreenParams.y / _ScreenParams.x) + 1);
                o.coverage = input.color.a;
                return o;
            }

            half remainingCloud(float2 offset, float2 grid)
            {
                float2 p = offset * grid;
                float2 cell = floor(p + .5);
                // Stagger neighbouring cells along an expanding ellipse. No moving UVs,
                // outlines, or per-frame noise. Each cell only becomes less opaque.
                float radius = length(cell / grid * float2(1.24, 1.56));
                float alternate = frac(.5 * (cell.x + cell.y)) * 2;
                float start = radius * .64 + alternate * .085;
                float fade = smoothstep(.035, .285, _Reveal - start);
                // Keep the cloud seamless until this cell starts to dissolve.
                float2 d = max(abs(p - cell) - .32, 0);
                float edge = smoothstep(.265, .305, length(d) + fade * .26);
                return (1 - fade) * (1 - edge);
            }

            half4 frag(Fragment i) : SV_Target
            {
                half4 sky = tex2D(_MainTex, i.uv);
                half alpha = _Reveal > 0
                    ? remainingCloud(i.offset, i.grid)
                    : smoothstep(0.0h, .48h, i.coverage * 1.5h - length(i.offset * float2(1.10, 1.64)));
                return half4(sky.rgb * alpha, alpha);
            }
            ENDCG
        }
    }
}
