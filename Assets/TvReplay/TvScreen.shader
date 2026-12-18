// Old CRT showing a VHS tape: 4:3 picture pillarboxed on the 16:9 screen, scanlines, grain, row jitter, a rolling
// tracking band and chroma bleed. _Mode: 0 switched off, 1 static ("snow"), 2 tape playback of _ReplayTex.
Shader "TvReplay/Screen"
{
    Properties
    {
        _ReplayTex("Replay", 2D) = "black"{}
        _Mode("Mode", Float) = 0
        _Lines("Scanlines", Float) = 192
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            Tags {"LightMode"="UniversalForwardOnly"}
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_ReplayTex);
            SAMPLER(sampler_ReplayTex);
            CBUFFER_START(UnityPerMaterial)
            float _Mode, _Lines;
            CBUFFER_END

            struct A {float4 p:POSITION; float2 uv:TEXCOORD0;};
            struct V {float4 p:SV_POSITION; float2 uv:TEXCOORD0;};

            V vert(A a)
            {
                V o;
                o.p = TransformObjectToHClip(a.p.xyz);
                o.uv = a.uv;
                return o;
            }

            float hash(float2 p) {return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);}

            float3 tape(float2 uv, float t)
            {
                float row = floor(uv.y * _Lines);
                float frame = floor(t * 25);
                // Per-row wobble plus a band of torn lines that rolls up the picture.
                float band = frac(t * .07);
                float inBand = smoothstep(.06, 0, abs(uv.y - band));
                float jitter = (hash(float2(row, frame)) - .5) * .004 + inBand * (hash(float2(row, frame + 7)) - .3) * .05;
                uv.x += jitter + sin(uv.y * 9 + t * 1.7) * .0015;
                float bleed = .004;
                float3 c;
                c.r = SAMPLE_TEXTURE2D(_ReplayTex, sampler_ReplayTex, uv + float2(bleed, 0)).r;
                c.g = SAMPLE_TEXTURE2D(_ReplayTex, sampler_ReplayTex, uv).g;
                c.b = SAMPLE_TEXTURE2D(_ReplayTex, sampler_ReplayTex, uv - float2(bleed, 0)).b;
                float luma = dot(c, float3(.299, .587, .114));
                c = lerp(c, luma.xxx, .35) * float3(1.05, 1, .9);
                c = c * 1.25 + .035;
                float grain = hash(float2(floor(uv.x * 256), row) + frame) - .5;
                c += grain * .09 + inBand * hash(float2(floor(uv.x * 128), frame)) * .35;
                if (uv.x < 0 || uv.x > 1) c = 0;
                return c;
            }

            half4 frag(V i) : SV_Target
            {
                float t = _Time.y;
                float2 uv = i.uv;
                float3 c;
                if (_Mode < .5)
                {
                    c = .012 + .02 * smoothstep(1.1, .2, length(uv - float2(.35, .7)));
                }
                else if (_Mode < 1.5)
                {
                    float frame = floor(t * 30);
                    float n = hash(float2(floor(uv.x * 220), floor(uv.y * 160)) + frame * 1.37);
                    c = (n * .75 + .1).xxx + sin(uv.y * 40 + t * 30) * .03;
                }
                else
                {
                    // 4:3 picture in the middle of the 16:9 screen.
                    float2 p = float2((uv.x - .125) / .75, uv.y);
                    c = tape(p, t);
                }
                if (_Mode > .5)
                {
                    c *= .82 + .18 * sin(uv.y * _Lines * 3.14159);
                    float2 d = uv - .5;
                    c *= saturate(1.15 - dot(d, d) * 1.6);
                }
                return half4(saturate(c), 1);
            }
            ENDHLSL
        }
    }
}
