Shader "Homestead/DuskSky"
{
    Properties
    {
        _SunDir ("Direction to the sun", Vector) = (-0.8, 0.15, 0.5, 0)
        _Exposure ("Exposure", Float) = 1
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox"}
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _SunDir;
            float _Exposure;

            struct V {float4 pos : SV_POSITION; float3 ray : TEXCOORD0;};

            V vert(float3 p : POSITION)
            {
                V o;
                o.pos = TransformObjectToHClip(p);
                o.ray = p;
                return o;
            }

            float hash(float2 p)
            {
                float3 a = frac(p.xyx * float3(.1031, .1030, .0973));
                a += dot(a, a.yzx + 33.33);
                return frac((a.x + a.y) * a.z);
            }

            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }

            float fbm(float2 p)
            {
                float s = 0, a = .5;
                for (int k = 0; k < 5; k++) {s += noise(p) * a; p = p * 2.03 + 17.1; a *= .5;}
                return s;
            }

            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.ray);
                float3 sun = normalize(_SunDir.xyz);
                float h = d.y, up = saturate(h);
                float2 flatD = normalize(d.xz + 1e-5), flatSun = normalize(sun.xz + 1e-5);
                float toward = saturate(dot(flatD, flatSun) * .5 + .5);

                float3 zenith = float3(.045, .05, .15);
                float3 high = lerp(float3(.19, .11, .27), float3(.34, .16, .21), toward);
                float3 horizon = lerp(float3(.5, .26, .3), float3(1.7, .62, .2), pow(toward, 3));
                float3 sky = lerp(horizon, high, smoothstep(0, .22, up));
                sky = lerp(sky, zenith, smoothstep(.2, .8, up));

                float c = saturate(dot(d, sun));
                sky += float3(1.6, .66, .26) * pow(c, 10) + float3(4, 2.2, 1) * smoothstep(.9993, .9997, c);

                float2 uv = d.xz / (h + .12) * float2(.8, 2.4) + _Time.y * float2(.003, 0);
                float cloud = smoothstep(.47, .78, fbm(uv * 1.2));
                float3 lit = lerp(float3(.16, .09, .15), float3(1.5, .55, .22), saturate(pow(toward, 2) * (1 - smoothstep(0, .4, up)) + .1));
                sky = lerp(sky, lit, cloud * smoothstep(0, .07, h) * (1 - smoothstep(.45, .9, h)) * .85);

                return half4(lerp(unity_FogColor.rgb, sky, smoothstep(-.03, .05, h)) * _Exposure, 1);
            }
            ENDHLSL
        }
    }
}
