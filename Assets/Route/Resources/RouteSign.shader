Shader "Route/Sign"
{
 Properties { _MainTex("Font", 2D)="white"{} }
 SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent"}
 Pass {
 ZWrite Off ZTest LEqual Cull Off
 Blend SrcAlpha OneMinusSrcAlpha
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_fog
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 sampler2D _MainTex;
 struct V {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float4 color:COLOR;float fog:TEXCOORD1;};
 V vert(float3 p:POSITION,float2 uv:TEXCOORD0,float4 col:COLOR){
 V o;o.pos=TransformObjectToHClip(p);o.uv=uv;o.color=col;o.fog=ComputeFogFactor(o.pos.z);return o;
 }
 half4 frag(V i):SV_Target{
 float alpha=tex2D(_MainTex,i.uv).a*i.color.a;
 return half4(MixFog(i.color.rgb*i.color.rgb*1.22,i.fog),alpha);
 }
 ENDHLSL
 }
 }
}
