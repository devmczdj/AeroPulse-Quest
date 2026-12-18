Shader "Aero/MonoPanorama"
{
    Properties { _Sky ("Panorama", Cube) = "" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" }
        Pass
        {
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURECUBE(_Sky);
            SAMPLER(sampler_Sky);
            float _TargetEye, _Degrees, _PreviewEye;
            float4x4 _Head;
            struct Input { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 positionCS : SV_POSITION; float4 clipPos : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.clipPos = o.positionCS;
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float eye = _PreviewEye;
                #if defined(USING_STEREO_MATRICES)
                    eye = unity_StereoEyeIndex;
                #endif
                clip(.5-abs(eye-_TargetEye));
                float2 ndc = i.clipPos.xy * float2(1,_ProjectionParams.x) / i.clipPos.w;
                float2 p = ndc * float2(1,_ScreenParams.y/_ScreenParams.x);
                float r = max(length(p),.0001);
                float halfAngle = radians(_Degrees*.5);
                float a = lerp(atan(r*tan(min(halfAngle,radians(62.5)))),r*halfAngle,smoothstep(90,125,_Degrees));
                float3 dir = mul((float3x3)_Head,float3(p*(sin(a)/r),cos(a)));

                return half4(SAMPLE_TEXTURECUBE(_Sky,sampler_Sky,dir).rgb,1);
            }
            ENDHLSL
        }
    }
}
