Shader "Route/Night"
{
 Properties {
 _BaseMap("Surface",2D)="white"{}
 _Relief("Relief",2D)="gray"{}
 _Orm("Occlusion",2D)="white"{}
 _BaseColor("Tint",Color)=(1,1,1,1)
 _Mode("Mode",Float)=0
 _Glow("Glow",Float)=0
 _Scale("Scale",Float)=1
 }
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
 Pass {
 Tags { "LightMode"="UniversalForwardOnly" }
 Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 4.5
 #pragma multi_compile_instancing
 #pragma multi_compile_fog
 #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
 #pragma multi_compile_fragment _ _SHADOWS_SOFT
 #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
 #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 sampler2D _BaseMap, _Relief, _Orm;
 CBUFFER_START(UnityPerMaterial)
 float4 _BaseColor;
 float _Mode, _Glow, _Scale;
 CBUFFER_END
 struct A {float4 p:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; float4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct V {float4 p:SV_POSITION; float3 w:TEXCOORD0; float3 n:TEXCOORD1; float2 uv:TEXCOORD2; float4 c:COLOR; float fog:TEXCOORD3;};
 V vert(A a){
 UNITY_SETUP_INSTANCE_ID(a);
 V o;
 o.w=TransformObjectToWorld(a.p.xyz);
 if(_Mode==3 || _Mode==4) o.w.x+=.035*sin(o.w.x*.49+_Time.y*1.3)*max(0,a.uv.x)*a.p.y;
 o.p=TransformWorldToHClip(o.w);
 o.n=TransformObjectToWorldNormal(a.n);
 o.uv=a.uv; o.c=a.c; o.fog=ComputeFogFactor(o.p.z);
 return o;
 }
 float4 _VanCenter;
 float4 _VanHeading;
 float3 shade(Light l,float3 n,float3 v,float3 base,float wet){
 float3 h=SafeNormalize(l.direction+v);
 float ndl=saturate(dot(n,l.direction));
 float ndh=saturate(dot(n,h));
 float spec=pow(ndh,lerp(24,125,wet))*(.045+.84*wet);
 return l.color*min(l.distanceAttenuation,6)*l.shadowAttenuation*(base*ndl+spec*saturate(ndl*6));
 }
 half4 frag(V i):SV_Target{
 float3 n=normalize(i.n);
 float3 base=_BaseColor.rgb;
 float wet=.08, glow=_Glow;
 float2 q=float2(abs(n.x)>.65?-i.w.z:i.w.x,abs(n.y)>.64?i.w.z:i.w.y);
 if(_Mode==1 || _Mode==2 || _Mode==5){
 float2 uv=q/_Scale;
 float3 tex=tex2D(_BaseMap,uv).rgb;
 float3 orm=tex2D(_Orm,uv).rgb;
 float2 slope=tex2D(_Relief,uv).rg*2-1;
 base*=clamp(.28+dot(tex,float3(1.45,1.45,1.45)),.24,1.55);
 if(_Mode==2) base=pow(abs(i.c.rgb),2.2)*(.32+tex.r*3.5)*(.5+.86*orm.r);
 wet=1-orm.g;
 if(_Mode==5){
 float patch=tex2D(_Orm,q*.08+sin(q.y*.7)*.024).g;
 wet=.26+.74*smoothstep(.28,.70,patch);
 float grit=tex2D(_BaseMap,q*3.3).r;
 base*=.77+2.5*grit;
 float cracks=abs(frac((q.x+sin(q.y*13)*.013)*.33)-.5);
 base*=.55+.45*smoothstep(.0,.003,cracks);
 slope+=.25*(tex2D(_Relief,q*3.1).xy*2-1);
 base*=1.3-.62*wet;
 slope*=.24;
 }
 n=normalize(n+.35*(abs(n.y)>.64?float3(slope.x,0,slope.y):float3(slope.x,slope.y,0)));
 }
 if(_Mode==3 || _Mode==4){
 base=pow(abs(i.c.rgb),2.2);
 if(_Mode==3 && i.uv.x>=0){
 float coverage=tex2D(_BaseMap,float2(i.uv.x,1-i.uv.y)).r;
 clip(coverage-lerp(.42,.21,smoothstep(12,55,distance(i.w,_WorldSpaceCameraPos))));
 base*=.74+.51*coverage;
 n=normalize(n*.34+float3(0,.73,0));
 }}
 if(_Mode==6){
 base=i.c.rgb;
 float dirt=tex2D(_Orm,q*.73).g;
 base=lerp(base,float3(.058,.047,.037),.23*dirt*(1-smoothstep(.19,1.15,i.w.y)));
 wet=1-saturate(i.uv.x); glow=step(1.5,i.uv.y)*2.8;
 }
 if(_Mode==8 || _Mode==9){
 base=i.c.rgb;
 wet=1-saturate(i.uv.x);
 if(_Mode==8){
 float cloth=1-step(.35,abs(i.uv.y-1));
 base*=1+cloth*.06*sin(i.w.x*112+i.w.y*41)*sin(i.w.y*95);
 glow=.23*(1-step(.35,abs(i.uv.y-2)))+step(3.5,i.uv.y)*4;
 }else{
 base*=.7+tex2D(_BaseMap,q*2).r*1.8;wet=.28;
 }}
 if(_Mode==10){
 float weave=sin(q.x*425)*sin(q.y*378);
 float fold=sin(q.y*23+sin(q.x*14))*sin(q.x*42);
 base*=.89+.08*weave+.077*fold;
 wet=0;
 }
 if(_Mode==11){
 float streak=tex2D(_Orm,q*float2(.84,.12)).g;
 float grime=saturate((1.19-i.w.y)*.9)*smoothstep(.23,.85,streak);
 base=lerp(base,float3(.07,.046,.023),.74*grime);
 base*=.82+.28*streak;
 wet=.6-.45*grime;
 }
 if(_Mode==13){
 base=i.c.rgb;
 wet=.54*(1-saturate(i.uv.x));
 glow=step(1.5,i.uv.y)*1.9;
 }
 if(_Mode==7){
 float wave=sin(q.y*9+_Time.y*2+sin(q.x*3+_Time.y))*.22;
 n=normalize(n+float3(wave,0,wave*.3)); wet=1; base*=1+wave;
 }
 float3 v=GetWorldSpaceNormalizeViewDir(i.w);
 float fresnel=pow(1-saturate(dot(n,v)),4);
 float3 refl=reflect(-v,n);
 float sky=smoothstep(-.08,.65,refl.y);
 float3 ambient=lerp(float3(.06,.067,.08),float3(.26,.36,.46),saturate(n.y*.42+.58));
 float3 col=base*(ambient+glow)+wet*(.03+fresnel)*lerp(float3(.015,.023,.03),float3(.11,.22,.3),sky)+shade(GetMainLight(TransformWorldToShadowCoord(i.w)),n,v,base,wet);
 InputData inputData=(InputData)0;
 inputData.positionWS=i.w;
 inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.p);
 uint count=GetAdditionalLightsCount();
 LIGHT_LOOP_BEGIN(count)
 Light l=GetAdditionalLight(lightIndex,i.w,half4(1,1,1,1));
 col+=shade(l,n,v,base,wet);
 LIGHT_LOOP_END
 if(_Mode==13)col+=base*(.28+.18*saturate(dot(n,v)))*float3(1.0,.91,.8);
 float3 delta=i.w-_VanCenter.xyz;
 float2 local=float2(dot(delta.xz,_VanHeading.zx*float2(1,-1)),dot(delta.xz,_VanHeading.xz));
 float shadeVan=1-smoothstep(.03,.9,length(max(abs(local)-float2(.87,2.32),0)));
 col*=1-.76*shadeVan*(1-smoothstep(.03,.33,delta.y));
 if(_Mode==12){
 float stripe=smoothstep(.44,.49,abs(frac(i.w.y*16)-.5));
 col=float3(.01,.024,.032)+lerp(float3(.006,.012,.017),float3(.13,.2,.26),smoothstep(-.16,.5,refl.y))*(.52+.28*sin(refl.x*27+refl.y*6))+.03*stripe;
 }
 float3 fogged=MixFog(col,i.fog);
 float haze=1-exp(-length(i.w-_WorldSpaceCameraPos)*.006*exp(-.27*max(0,i.w.y)));
 return half4(lerp(fogged,unity_FogColor.rgb,haze),1);
 }
 ENDHLSL
 }
 Pass {
 Name "ShadowCaster"
 Tags { "LightMode"="ShadowCaster" }
 ColorMask 0
 Cull Off
 HLSLPROGRAM
 #pragma vertex shadowVert
 #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
 #pragma fragment shadowFrag
 #pragma multi_compile_instancing
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 CBUFFER_START(UnityPerMaterial)
 float4 _BaseColor;
 float _Mode, _Glow, _Scale;
 CBUFFER_END
 float3 _LightDirection;
 struct A {float4 p:POSITION;float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID};
 float3 _LightPosition;
 float4 shadowVert(A a):SV_POSITION{
 UNITY_SETUP_INSTANCE_ID(a);
 float3 pos=TransformObjectToWorld(a.p.xyz);
 float3 dir=_LightDirection;
 #ifdef _CASTING_PUNCTUAL_LIGHT_SHADOW
 dir=normalize(_LightPosition-pos);
 #endif
 return TransformWorldToHClip(ApplyShadowBias(pos,TransformObjectToWorldNormal(a.n),dir));
 }
 half4 shadowFrag():SV_Target{return 0;}
 ENDHLSL
 }
 }
}



