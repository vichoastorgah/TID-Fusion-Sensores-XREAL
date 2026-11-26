// Additive line for the Compton demonstration (LineRenderer, texture mode Tile so uv.x = distance in metres).
// _WaveK > 0 draws a moving wave-packet pattern (photons); its spatial frequency encodes energy
// (lower-energy scattered photon = longer wavelength). Vertex colour alpha fades the tail.
Shader "RadLab/ComptonLine"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Range(0, 3)) = 1
        _WaveK ("Wave number (rad/m, 0 = solid)", Float) = 0
        _WaveSpeed ("Wave speed (rad/s)", Float) = 14
    }
    SubShader
    {
        Tags { "Queue"="Transparent+30" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _Color; float _Intensity, _WaveK, _WaveSpeed;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                half across = 1.0 - abs(i.uv.y * 2.0 - 1.0);          // soft edges across the line
                half core = smoothstep(0.0, 0.8, across);
                half wave = 1.0;
                if (_WaveK > 0) wave = 0.3 + 0.7 * (0.5 + 0.5 * sin(i.uv.x * _WaveK - _Time.y * _WaveSpeed));
                half3 c = _Color.rgb * i.color.rgb * i.color.a * core * wave * _Intensity;
                return half4(c, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
