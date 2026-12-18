Shader "Route/CloudDeck"
{
 SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox"}
 Cull Off ZWrite Off
 Pass{
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct V {float4 pos:SV_POSITION;float3 ray:TEXCOORD0;};
 V vert(float3 p:POSITION){V o;o.pos=TransformObjectToHClip(p);o.ray=p;return o;}
 float hash(float2 p){
 float3 a=frac(p.xyx*float3(.1031,.1030,.0973));
 a+=dot(a,a.yzx+33.33);return frac((a.x+a.y)*a.z);
 }
 float noise(float2 p){
 float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
 return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
 }
 half4 frag(V i):SV_Target{
 float3 d=normalize(i.ray);
 float2 uv=d.xz/max(.08,d.y+.11)*1.4+float2(.003,.008)*_Time.y;
 float clouds=0,a=.52;
 for(int k=0;k<6;k++){
 clouds+=noise(uv)*a;uv=mul(float2x2(1.64,-1.23,1.23,1.64),uv)+7.6;a*=.51;
 }
 float moon=length(d-normalize(float3(.34,.29,1)));
 float3 sky=lerp(float3(.003,.009,.024),float3(.065,.099,.143),clouds*clouds);
 sky+=float3(.54,.76,1.0)*(exp(-5*moon)*.37+exp(-23*moon)+4*(1-smoothstep(.022,.024,moon)))*(1-smoothstep(.39,.69,clouds));
 return half4(lerp(unity_FogColor.rgb,sky,smoothstep(-.02,.24,d.y)),1);
 }
 ENDHLSL
 }
 }
}
