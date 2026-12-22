Shader "AeroPulse/HandRay"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _RayLength ("Ray Length", Float) = 1
        _Fade ("Fade Distance", Float) = 0.24
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct appdata
            {
                float4 vertex : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            half4 _Color;
            float _RayLength;
            float _Fade;
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = TransformObjectToHClip(v.vertex.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }
            half4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float len = max(0.02, _RayLength);
                float edge = min(0.02, len * 0.2);
                float fade = clamp(_Fade, edge + 0.005, max(edge + 0.005, len * 0.45));
                float d = i.uv.x * len;
                float a = smoothstep(edge, fade, d) * (1.0 - smoothstep(len - fade, len - edge, d));
                half4 c = _Color * i.color;
                c.a *= a;
                return c;
            }
            ENDHLSL
        }
    }
}
