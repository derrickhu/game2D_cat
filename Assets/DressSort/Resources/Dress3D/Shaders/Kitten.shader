Shader "DressSort/Kitten"
{
    Properties
    {
        _WriteDepth ("Solid coat", Float) = 1
        _Fringe ("Guard hairs", Float) = 0
        _Grain ("Combed coat", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Off
            ZWrite [_WriteDepth]
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4x4 _Head;
            float4 _Pose;     // inhale, ear flick L/R, foreleg rotation
            float4 _Look;     // iris xy, blink, tail phase
            float _Fringe;
            sampler2D _Grain;

            struct Vertex
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 joint : TEXCOORD1;
            };

            struct Fragment
            {
                float4 pos : SV_POSITION;
                half4 color : COLOR;
                float3 uvPart : TEXCOORD0;
            };

            float2 rotate2(float2 p, float angle)
            {
                float s, c;
                sincos(angle, s, c);
                return float2(p.x*c-p.y*s,p.x*s+p.y*c);
            }

            Fragment vert(Vertex input)
            {
                Fragment o;
                float3 p = input.pos.xyz;
                float3 n = input.normal;
                float part = input.joint.x;
                float w = input.joint.y;
                float2 uv = input.uv;
                float side = sign(p.x);
                float rise = _Pose.x;
                if ((part > .5 && part < 4.5) || part > 8.5)
                {
                    if (part == 2) // ears flex from the base
                    {
                        float ear = (p.x < 0 ? _Pose.y : -_Pose.z) * w;
                        float2 base = float2(side*6.3,24);
                        p.xy = base + rotate2(p.xy-base,ear);
                        p.z += 2.5 * abs(ear);
                        n.xy = rotate2(n.xy,ear);
                    }
                    if (part == 3)
                    {
                        float a = uv.x*6.2831853;
                        uv = uv.y * float2(sin(a),cos(a));
                    }
                    const float3 pivot = float3(0,16.6,-1);
                    p = mul((float3x3)_Head,p-pivot) + pivot;
                    n = mul((float3x3)_Head,n);
                    p.y += rise;
                }
                else if (part == 5) // travel down the tail with a delay toward the tip
                {
                    float wave = _Look.w - 2.5*w;
                    float angle = w*(.34*sin(wave)+.1*sin(wave*1.89));
                    p.xy = float2(12,3) + rotate2(p.xy-float2(12,3),angle);
                    p.z += w*w*4.3*cos(wave);
                    p.y += w*w*1.94*sin(wave+.9);
                    n.xy = rotate2(n.xy,angle);
                }
                else if (part == 6)
                {
                    float bend = _Pose.w*(1-smoothstep(4.0,11.7,p.y));
                    p.yz = float2(10,-3) + rotate2(p.yz-float2(10,-3),bend);
                    p.x += 1.18*bend;
                    n.yz = rotate2(n.yz,bend);
                }
                else
                {
                    float chest = saturate((p.y-2)*.1);
                    p.y += rise*chest;
                    p.xz *= 1+rise*.043*chest;
                    if (part == 7) n = n.z > 0 ? -n : n;
                }
                o.pos = UnityObjectToClipPos(float4(p,1));
                o.uvPart = float3(uv,part);

                // A soft sky fill and warm window rim keep pale tips luminous
                // without a hard specular spot on the coat.
                float key = saturate(.46 + dot(n,float3(-.51,.74,-.44))*.54);
                float rim = 1-saturate(-n.z);
                float3 diffuse = lerp(float3(.619,.555,.633),float3(1.041,1.026,1.005),key);
                float silk = rim*rim*saturate(.73 + .52*n.y - .25*n.x);
                diffuse += float3(.23,.216,.196)*silk;
                float3 c = input.color.rgb * diffuse;
                if (_Fringe > .5)
                {
                    // Fade from the same light as the roots into translucent tips.
                    float scattering = uv.y*(.19 + .34*rim);
                    c = lerp(c,float3(1,.979,.951),scattering);
                }
                if (part == 3) c = float3(1,.951,.938) * lerp(diffuse,1,.25);
                if (part == 1 && input.color.g > .9)
                {
                    float muzzle = smoothstep(7.9,9.9,-input.pos.z)*(1-smoothstep(18,20,input.pos.y));
                    c = lerp(c,float3(1,.965,.935),.47*muzzle);
                }
                if (part == 8 || part == 4)
                {
                    float shine = saturate(dot(n,float3(-.31,.44,-.843)));
                    c += pow(shine,26)*.82;
                }
                if (part == 9) c = input.color.rgb;
                if (part < .5 || part == 6)
                {
                    float inner = 1-smoothstep(.4,3.8,abs(p.x));
                    float hem = lerp(.76,1,smoothstep(.1,2.4,p.y));
                    float contact = 1 - .16*inner*(1-smoothstep(4,8,p.y));
                    float chin = 1 - .23*smoothstep(9,14,p.y);
                    // Soften the joint at the chest while retaining the separation of the paws.
                    float transition = smoothstep(3.7,6.8,p.y)*(1-smoothstep(7.5,9,p.y));
                    c = lerp(c, float3(.877,.806,.817),transition*.5);
                    c *= hem*contact*chin;
                }
                o.color = half4(c,input.color.a);
                return o;
            }

            half3 eye(float2 uv, half3 baseCoat)
            {
                float d = length(uv);
                float2 q = uv - _Look.xy;
                float r = length(q*float2(1.105,.974));
                float aa = clamp(fwidth(d)*.68,.034,.18);
                half3 iris = lerp(half3(.62,.873,.89),half3(.127,.214,.32),smoothstep(-.9,.33,uv.y));
                iris = lerp(iris,half3(.12,.064,.082),smoothstep(.77,.91,d));
                half3 pupil = lerp(half3(.105,.061,.081),half3(.24,.227,.286),smoothstep(.09,.6,uv.y));
                half3 c = lerp(pupil,iris,smoothstep(.698-aa,.698+aa,r));
                float glint = 1-smoothstep(.21-aa,.21+aa,length(q-float2(-.298,.348)));
                glint += 1-smoothstep(.093-aa,.093+aa,length(q-float2(.338,-.273)));
                c = lerp(c,half3(1,.995,.97),saturate(glint));
                float lid = -.012-.29*uv.x*uv.x;
                float gap = (1-_Look.z)*1.31;
                float lidDistance = abs(uv.y-lid);
                // Reveal the real face underneath the cornea as the lids close.
                clip(gap+.12-lidDistance);
                half3 fur = baseCoat * (.95+.045*d);
                half3 closed = lerp(half3(.23,.123,.134),fur,smoothstep(.085-aa,.085+aa,lidDistance-gap+.12*pow(abs(uv.x),4)));
                return lerp(closed,c,smoothstep(-aa,aa,gap-lidDistance)*(1-smoothstep(.88,1,_Look.z)));
            }

            half4 frag(Fragment input) : SV_Target
            {
                half4 c = input.color;
                float2 uv = input.uvPart.xy;
                float part = input.uvPart.z;
                half mask = c.a;
                c.a = 1;
                if (_Fringe > .5)
                {
                    if (part > 8.5) c.a = .68*(1-uv.y)*(1-smoothstep(.06,.96,abs(uv.x)));
                    else
                    {
                        // The low frequencies form soft clumps. Mip levels average
                        // the fine strands at small sizes and during head turns.
                        float2 st = float2(uv.x*.092,uv.y*.23) + mask*float2(1,7);
                        half4 grain = tex2D(_Grain,st) - .5;
                        half edge = 1-smoothstep(.07,.99,abs(uv.x));
                        half reach = saturate(.84 + .78*grain.a + .54*grain.g);
                        half root = smoothstep(.025,.32,uv.y);
                        half tip = 1-smoothstep(reach-.37,reach+.044,uv.y);
                        half strands = saturate(.64+grain.r*.71+grain.g*1.32+grain.b*1.39);
                        c.a = edge*root*tip*strands;
                        c.rgb *= 1 + .134*grain.r + .173*grain.g + .09*grain.b;
                    }
                }
                else if (part > 2.5 && part < 3.5)
                {
                    c.rgb = eye(uv,c.rgb);
                    // Keep the fur/eyelid seam smooth during the slow blink.
                    float d = length(uv);
                    c.a = smoothstep(0, clamp(fwidth(d)*1.04,.015,.24),1-d);
                }
                else if (mask > .5)
                {
                    half3 fiber = tex2D(_Grain,uv).rgb-.5;
                    c.rgb *= 1 + dot(fiber,half3(.142,.197,.139));
                }
                return c;
            }
            ENDCG
        }
    }
}
