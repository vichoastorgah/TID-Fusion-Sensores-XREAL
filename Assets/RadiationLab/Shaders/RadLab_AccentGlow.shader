// Unlit additive accent used for the placement reticle and the surface contact ring.
// Mesh uv.x runs across the ring band (0 inner edge, 1 outer edge) for soft edges.
Shader "RadLab/AccentGlow"
{
    Properties
    {
        _Color ("Color", Color) = (0.25, 0.92, 0.85, 1)
        _Intensity ("Intensity", Range(0, 2)) = 0.8
        _Softness ("Edge Softness", Range(0.01, 0.5)) = 0.3
        _Dim ("Dim", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _Color; half _Intensity, _Softness, _Dim;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                half band = smoothstep(0.0, _Softness, i.uv.x) * smoothstep(0.0, _Softness, 1.0 - i.uv.x);
                band = max(band, step(0.49, i.uv.x) * step(i.uv.x, 0.51)); // solid centre (tick)
                return half4(_Color.rgb * band * _Intensity * _Dim, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
