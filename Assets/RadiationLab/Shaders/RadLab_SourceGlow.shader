// Soft volumetric-looking halo around the radioactive source. Rendered on the back faces of
// a sphere with depth testing, so the specimen (opaque, depth-writing) stays fully visible
// and the glow appears around and behind it from every viewing angle.
Shader "RadLab/SourceGlow"
{
    Properties
    {
        _Color ("Color", Color) = (0.55, 1.0, 0.70, 1)
        _Intensity ("Intensity", Range(0, 2)) = 0.35
        _Power ("Falloff", Range(0.5, 8)) = 2.5
        _Pulse ("Pulse", Range(0, 1)) = 0.12
        _Dim ("Dim", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Front ZWrite Off ZTest LEqual Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _RadTime;
            half4 _Color; half _Intensity, _Power, _Pulse, _Dim;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float3 wnormal : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wnormal = UnityObjectToWorldNormal(v.normal);
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                float3 n = -normalize(i.wnormal);
                float3 v = normalize(UnityWorldSpaceViewDir(i.wpos));
                float g = pow(saturate(dot(n, v)), _Power);
                float pulse = 1.0 + _Pulse * sin(_RadTime * 2.2);
                return half4(_Color.rgb * g * _Intensity * pulse * _Dim, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
