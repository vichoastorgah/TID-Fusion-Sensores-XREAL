// Visualization of XREAL-detected planes during placement: a faint world-space grid that is
// brightest around the placement reticle. Invisible unless _RadGridAlpha > 0 (set while placing).
Shader "RadLab/PlaneGrid"
{
    Properties
    {
        _Color ("Color", Color) = (0.25, 0.85, 0.80, 1)
        _Cell ("Cell Size (m)", Float) = 0.1
        _SpotRadius ("Spot Radius (m)", Float) = 1.2
        _Base ("Base Intensity", Range(0, 1)) = 0.10
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _RadGridAlpha;
            float4 _RadReticlePos;
            half4 _Color; float _Cell, _SpotRadius, _Base;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                float2 g = i.wpos.xz / _Cell;
                float2 w = fwidth(g);
                float2 d = abs(frac(g - 0.5) - 0.5) / max(w, 1e-4);
                float lineMask = 1.0 - saturate(min(d.x, d.y));
                float dist = distance(i.wpos.xz, _RadReticlePos.xz);
                float spot = 1.0 - smoothstep(_SpotRadius * 0.3, _SpotRadius, dist);
                float v = lineMask * (_Base + (1.0 - _Base) * spot) * 0.6 + spot * 0.05;
                return half4(_Color.rgb * v * _RadGridAlpha, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
