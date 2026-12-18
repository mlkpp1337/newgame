Shader "Route/ClearPane"
{
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
 Pass {
 ZWrite Off Cull Back Blend SrcAlpha OneMinusSrcAlpha
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_fog
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float fog:TEXCOORD2;};
 V vert(float3 p:POSITION,float3 n:NORMAL){
 V o;o.w=TransformObjectToWorld(p);o.n=TransformObjectToWorldNormal(n);o.p=TransformWorldToHClip(o.w);
 o.fog=ComputeFogFactor(o.p.z);return o;
 }
 half4 frag(V i):SV_Target{
 float3 n=normalize(i.n),view=normalize(_WorldSpaceCameraPos-i.w);
 float f=pow(1-saturate(dot(n,view)),3);
 float3 r=reflect(-view,n);
 float sky=saturate(r.y*2+.55+.09*sin(r.x*28+r.z*13));
 float3 color=lerp(float3(.05,.12,.145),float3(.27,.44,.56),sky);
 return half4(MixFog(color,i.fog),.084+.29*f+.026*sky);
 }
 ENDHLSL
 }
 }
}
