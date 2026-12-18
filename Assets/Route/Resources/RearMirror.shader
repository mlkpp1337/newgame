Shader "Route/RearMirror"
{
 Properties { _MainTex("View",2D)="black"{} _Side("Side", Float)=0 }
 SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass {
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 sampler2D _MainTex; float _Side;
 struct V {float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
 V vert(float3 p:POSITION){
 V o;o.p=TransformObjectToHClip(p);
 o.uv=.5+p.xy/float2(.39,.088)*float2(-1,1);
 if(abs(_Side)>.5)o.uv=float2(.5-.30*_Side-p.x*.93,.48+p.y*3.3);
 return o;
 }
 half4 frag(V i):SV_Target{
 float3 col=tex2D(_MainTex,saturate(i.uv)).rgb;
 return half4(col*float3(.78,.85,.89)+float3(.012,.017,.02),1);
 }
 ENDHLSL
 }
 }
}

