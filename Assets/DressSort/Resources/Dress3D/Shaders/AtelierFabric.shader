// The skinned garment carries its own dye, AO and fabric weights. One opaque
// pass for cloth, braid, embroidery and metal. UV0 is in bind space.
Shader "DressSort/AtelierFabric"
{
    Properties
    {
        _LightDir ("Window", Vector) = (-.54,.71,-.58,0)
        _RoomFill ("Skylight", Vector) = (.83,.92,1,0)
        _FloorFill ("Floor bounce", Vector) = (1,.84,.80,0)
        _Swing ("Ribbon sway and lift", Vector) = (0,0,0,0)
        _PartId ("Mask", Float) = .62
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _LightDir, _Swing;
            half4 _RoomFill, _FloorFill;
            struct Vertex {
                float4 pos:POSITION;
                float3 normal:NORMAL;
                float4 dye:COLOR;
                float2 uv:TEXCOORD0;
                float2 fabric:TEXCOORD1;
            };
            struct Pixel {
                float4 pos:SV_POSITION;
                half3 normal:TEXCOORD0;
                half3 view:TEXCOORD1;
                half4 dye:COLOR;
                float4 cloth:TEXCOORD2;
            };

            Pixel vert(Vertex i)
            {
                Pixel o;
                float w = saturate(i.fabric.y);
                i.pos.x += w * lerp(_Swing.x,_Swing.y,w);
                i.pos.y += w * _Swing.z;
                i.pos.z -= w * _Swing.w;
                o.pos = UnityObjectToClipPos(i.pos);
                o.normal = UnityObjectToWorldNormal(i.normal);
                o.view = UnityWorldSpaceViewDir(mul(unity_ObjectToWorld,i.pos).xyz);
                o.dye = i.dye;
                // Sleeve panels have a negative weight. Positive weights
                // still belong exclusively to moving ribbons and ornaments.
                o.cloth = float4(i.uv,i.fabric.x,saturate(-i.fabric.y));
                return o;
            }

            // Soft coverage at a checked fabric edge, including the miniature on the board.
            float2 yarn(float2 p, float2 footprint)
            {
                float2 width = max(footprint,.012);
                float2 dist = abs(frac(p)-.5);
                return lerp(1-smoothstep(.25-width*.5,.25+width*.5,dist),
                            .5,saturate(width-.45));
            }
            half3 weave(half3 dye, float type, float2 uv, float2 footprint)
            {
                float2 grid = uv * float2(14,7);
                if (type==6 || type==10)
                {
                    float2 threads = yarn(grid,footprint*float2(14,7));
                    if (type==10) {
                        dye *= .76+.24*min(threads.x,threads.y);
                        float2 piping = abs(frac(grid+.25)-.5);
                        dye = lerp(dye, half3(.78,.24,.27),.82*(1-smoothstep(.04,.09,min(piping.x,piping.y))));
                        return lerp(dye, half3(1,.84,.52),.78*smoothstep(.44,.5,max(piping.x,piping.y)));
                    }
                    return lerp(dye,half3(1,.94,.80),.44*(threads.x+threads.y));
                }
                if (type==7) {
                    if (uv.y>.535) return dye;
                    float2 coord = float2(uv.x*14,(uv.y-.217)*6.7);
                    coord.x += frac(floor(coord.y)*.5);
                    float r = length(frac(coord)-.5);
                    float aa=clamp(max(footprint.x*14,footprint.y*6.7)*.52,.019,.155);
                    return lerp(dye,half3(1,.945,.84),1-smoothstep(.172-aa,.172+aa,r));
                }
                if (type==8 || (type==11 && uv.y>.552))
                    return lerp(dye,half3(1,.955,.84),yarn(uv*float2(1,6),footprint*float2(1,6)).y);
                if (type>=14 && type<=16)
                {
                    // V measures unstretched height. Painted trim follows the actual cut line.
                    float h=uv.y;
                    float band=type==15 ? abs(h-.273) : min(abs(h-.266),abs(h-.301));
                    half3 thread=type==16 ? half3(.62,.76,.19) : half3(1,.947,.82);
                    float aa=clamp(footprint.y*.62,.0016,.008);
                    return lerp(thread,dye,smoothstep(.008-aa,.008+aa,band));
                }
                if (type==17)
                {
                    // Pairs of eyelets inside each scallop, with a sewn lip.
                    float2 stitch=float2(abs(frac(uv.x*24+.5)-.5)-.135,(uv.y-.60)*.64);
                    float coverage=1-smoothstep(.14,.55,footprint.x*24);
                    float r=length(stitch);
                    return dye*(1-coverage*.30*(1-smoothstep(.035,.087,r)))
                         + .070*coverage*(1-smoothstep(.008,.038,abs(r-.096)));
                }
                return dye;
            }

            float grain(float2 cell)
            {
                float3 p=frac(cell.xyx*float3(.1031,.1030,.0973));
                p+=dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }
            fixed4 frag(Pixel i):SV_Target
            {
                float type = floor(i.cloth.z+.5);
                float2 uv = i.cloth.xy;
                float2 duv = fwidth(uv);
                half3 dye = weave(i.dye.rgb,type,uv,duv);
                half3 N = normalize(i.normal), L = normalize(_LightDir.xyz), V = normalize(i.view);
                half3 H = normalize(L+V);
                half key = saturate(dot(N,H));
                half view = saturate(dot(N,V));
                half side = 1-view;
                half diffuse = saturate(.52h + .5h*dot(N,L));
                half light = diffuse*diffuse*(3-2*diffuse);
                half occlusion = saturate(i.dye.a);
                half sleeve = i.cloth.w;
                // Broad, diffuse cloth on small convex shoulders. Preserve
                // the original satin response on the skirt, bow and pearls.
                light = lerp(light, .09h+.81h*light, sleeve);
                half sheen = 1-.93h*sleeve;

                half fur = type==1 || type==5 || type==17;
                half plush = type==0 ? 1.0h : (type==13 ? .62h : .0h);
                half silk = type==12 ? 1.0h : (type==2 ? .82h : .0h);
                half metal = type==3;
                half3 sky = _RoomFill.rgb, floorColor = _FloorFill.rgb;
                // Pale fibres scatter light into their own folds. Measure the dye
                // after weaving so white checks keep a soft edge on dark fabric.
                half pale = smoothstep(.26h,.83h,min(dye.r,min(dye.g,dye.b)));
                half scatter = max(pale, max(fur, type==18));
                half3 shade = lerp(half3(.52,.455,.595),half3(.785,.705,.715),scatter);
                shade = lerp(shade,half3(.70,.37,.15),metal);
                half3 lit = dye*lerp(shade,half3(1.045,1.0,.985),light);
                // Sky grazes the far shoulder. The floor returns a soft, warm light to the hem.
                half rim = side*side;
                half3 bounce = lerp(floorColor,sky,saturate(.56+.60*N.y));
                lit += bounce*(.044*rim+.037*saturate(-N.y))*(.5+.5*light);
                half3 fibre = lerp(sky,dye,.57);
                // Short pile rolls into a broad soft light on the silhouette.
                half nap = saturate(.50+.50*dot(N,L-V));
                lit *= 1-plush*.042*view;
                lit += fibre*plush*(.24*rim*nap + .112*side*light + .088*key*key*key*key*sheen);
                lit += fur*floorColor*(.091*side+.065*light);

                // A silk lobe spreads along the weft, paired with a shorter core.
                // Use the vertical axis as the warp, projected onto the cloth.
                half along = H.y-N.y*key;
                half silkLight = saturate(key-.92*along*along);
                half l2 = silkLight*silkLight;
                half l8 = l2*l2*l2*l2;
                half3 gloss = lerp(dye,half3(1,.952,.897),.46);
                lit += silk*gloss*(.18*l8+.065*l8*l8+.112*rim)*sheen;
                lit += silk*dye*.032*light;
                half k4=key*key*key*key;
                half k8=k4*k4;
                lit += lerp(.058*fibre*k8*sheen,half3(1,.965,.78)*(.18*k8+.47*k8*k8*k8*k8*k4),metal);
                half3 contact = lerp(half3(.21,.14,.235),half3(.53,.39,.38),scatter);
                lit *= lerp(contact,1,occlusion);
                // Roll off near-white cloth highlights while keeping the rich base dyes.
                half3 excess=max(lit-.885h,0);
                lit -= pale*excess*excess/(.148h+excess);

                // The grain stays attached to the fabric, fading before subpixel threads alias.
                float2 fibreUV = uv*float2(460,245);
                float2 stepUV = duv*float2(460,245);
                half detail = 1-smoothstep(.53,1.32,max(stepUV.x,stepUV.y));
                half speck = grain(floor(fibreUV))-.5h;
                half twill = 1-smoothstep(.18,.57,stepUV.x*.34+stepUV.y*.385);
                float diagonal = dot(fibreUV,float2(.34,.385));
                half rib = .5-abs(frac(diagonal)-.5)*2;
                half weaveWeight = type==9 ? .099h : (.033h-.023h*silk);
                half textureLight = detail*speck*(.052+.053*plush+.049*fur-.037*silk)
                                    +twill*rib*weaveWeight;
                lit += textureLight*(.38+.62*light)*occlusion*(1-metal);
                return fixed4(saturate(lit),1);
            }
            ENDCG
        }
    }
}
