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
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            fixed4 _Color;
            float _RayLength;
            float _Fade;
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = v.uv; return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                float len = max(0.02, _RayLength);
                float fade = clamp(_Fade, 0.02, max(0.02, len * 0.45));
                float d = i.uv.x * len;
                float a = smoothstep(0.02, fade, d) * (1.0 - smoothstep(max(0.02, len - fade), max(0.02, len - 0.02), d));
                fixed4 c = _Color * i.color;
                c.a *= a;
                return c;
            }
            ENDCG
        }
    }
}
