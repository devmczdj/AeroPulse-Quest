Shader "Aero/MonoPanorama"
{
    Properties
    {
        _SkyL ("Panorama Left", Cube) = "" {}
        _SkyR ("Panorama Right", Cube) = "" {}
        _LiveTexL ("Live Telephoto Left", 2D) = "black" {}
        _LiveTexR ("Live Telephoto Right", 2D) = "black" {}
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
            TEXTURECUBE(_SkyL);
            SAMPLER(sampler_SkyL);
            TEXTURECUBE(_SkyR);
            SAMPLER(sampler_SkyR);
            TEXTURE2D(_LiveTexL);
            SAMPLER(sampler_LiveTexL);
            TEXTURE2D(_LiveTexR);
            SAMPLER(sampler_LiveTexR);
            float _TargetEye, _Degrees, _PreviewEye, _Eyepiece, _UseLive;
            float _Magnification, _TeleHalfTan, _BaseHalfTan, _EyepieceTanR, _HalfIpd;
            float4 _HeadPos;
            float4x4 _Head, _HeadInv;
            struct Input { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output
            {
                float4 positionCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 headPos : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPos = TransformObjectToWorld(v.positionOS.xyz);
                o.headPos = mul((float3x3)_HeadInv, o.worldPos - _HeadPos.xyz);
                o.positionCS = TransformWorldToHClip(o.worldPos);
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float eyeIdx = _PreviewEye;
                #if defined(USING_STEREO_MATRICES)
                    eyeIdx = unity_StereoEyeIndex;
                #endif
                if (_TargetEye < 1.5)
                    clip(.5 - abs(eyeIdx - _TargetEye));

                // Anchor the eyepiece bezel in head-space at the quad's 3D depth so both eyes fuse one ring.
                float2 ringCoord = i.headPos.xy / max(i.headPos.z, .001);
                float rRing = length(ringCoord);
                float rimBlend = 0;
                float innerR = max(_EyepieceTanR, .05);
                float outerR = innerR + innerR * .036;
                if (_Eyepiece > .5)
                {
                    clip(outerR - rRing);
                    float aa = max(fwidth(rRing), .0012);
                    rimBlend = smoothstep(innerR - aa, innerR + aa, rRing);
                }

                // True per-eye world ray into head space removes asymmetric OpenXR frustum divergence.
                float3 eyeWorldPos = GetCameraPositionWS();
                #if !defined(USING_STEREO_MATRICES)
                    float previewSign = eyeIdx > .5 ? 1.0 : -1.0;
                    eyeWorldPos = _HeadPos.xyz + mul((float3x3)_Head, float3(previewSign * _HalfIpd, 0, 0));
                #endif
                float3 rayWS = normalize(i.worldPos - eyeWorldPos);
                float3 rayHead = mul((float3x3)_HeadInv, rayWS);
                float2 tanAngle = rayHead.xy / max(rayHead.z, .001);

                half3 col;
                if (_UseLive > .5)
                {
                    float2 sampleTan = tanAngle / max(_Magnification, .05);
                    float2 teleUv = sampleTan / max(_TeleHalfTan, .01) * .5 + .5;
                    col = eyeIdx < .5
                        ? SAMPLE_TEXTURE2D(_LiveTexL, sampler_LiveTexL, saturate(teleUv)).rgb
                        : SAMPLE_TEXTURE2D(_LiveTexR, sampler_LiveTexR, saturate(teleUv)).rgb;
                }
                else
                {
                    float rAngle = max(length(tanAngle), .0001);
                    float normR = rAngle / max(_BaseHalfTan, .1);
                    float halfAngle = radians(_Degrees * .5);
                    float a = lerp(atan(normR * tan(min(halfAngle, radians(62.5)))), normR * halfAngle,
                        smoothstep(90.0, 125.0, _Degrees));
                    float3 dir = mul((float3x3)_Head, float3((tanAngle / rAngle) * sin(a), cos(a)));
                    col = eyeIdx < .5
                        ? SAMPLE_TEXTURECUBE(_SkyL, sampler_SkyL, dir).rgb
                        : SAMPLE_TEXTURECUBE(_SkyR, sampler_SkyR, dir).rgb;
                }

                if (rimBlend > .001)
                {
                    half ringGlow = smoothstep(innerR - .003, innerR + .002, rRing) *
                        (1 - smoothstep(innerR + .004, innerR + .011, rRing));
                    half3 rim = lerp(half3(.05, .09, .10), half3(.48, .91, .77), ringGlow * .75);
                    col = lerp(col, rim, rimBlend);
                }
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
