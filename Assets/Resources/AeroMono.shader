Shader "Aero/MonoPanorama"
{
    Properties
    {
        _Sky ("Panorama", Cube) = "" {}
        _LiveTex ("Live Telephoto", 2D) = "black" {}
    }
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
            TEXTURE2D(_LiveTex);
            SAMPLER(sampler_LiveTex);
            float _TargetEye, _Degrees, _PreviewEye, _Eyepiece, _UseLive, _TeleSpan;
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
                if (_TargetEye < 1.5)
                    clip(.5-abs(eye-_TargetEye));
                float2 ndc = i.clipPos.xy * float2(1,_ProjectionParams.x) / i.clipPos.w;
                float aspect = _ScreenParams.y / _ScreenParams.x;
                float2 p = ndc * float2(1,aspect);
                float r = max(length(p),.0001);

                float rimBlend = 0;
                float minHalf = min(1.0,aspect);
                float innerR = minHalf * .62;
                float outerR = innerR + minHalf * .022;
                if (_Eyepiece > .5)
                {
                    clip(outerR-r);
                    float aa = max(fwidth(r),.0015);
                    rimBlend = smoothstep(innerR-aa,innerR+aa,r);
                }

                half3 col;
                if (_UseLive > .5)
                {
                    float2 teleUv = p / max(_TeleSpan,.1) * .5 + .5;
                    col = SAMPLE_TEXTURE2D(_LiveTex,sampler_LiveTex,saturate(teleUv)).rgb;
                }
                else
                {
                    float halfAngle = radians(_Degrees*.5);
                    float a = lerp(atan(r*tan(min(halfAngle,radians(62.5)))),r*halfAngle,smoothstep(90,125,_Degrees));
                    float3 dir = mul((float3x3)_Head,float3(p*(sin(a)/r),cos(a)));
                    col = SAMPLE_TEXTURECUBE(_Sky,sampler_Sky,dir).rgb;
                }

                if (rimBlend > .001)
                {
                    half ringGlow = smoothstep(innerR-.003,innerR+.002,r) * (1 - smoothstep(innerR+.004,innerR+.011,r));
                    half3 rim = lerp(half3(.05,.09,.10), half3(.48,.91,.77), ringGlow * .75);
                    col = lerp(col, rim, rimBlend);
                }
                return half4(col,1);
            }
            ENDHLSL
        }
    }
}
