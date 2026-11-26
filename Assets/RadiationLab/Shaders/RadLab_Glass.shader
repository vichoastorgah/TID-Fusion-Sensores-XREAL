// Laboratory glass for optical see-through (additive) displays.
// Two passes (back faces, then front faces) so all four glass interfaces of a thick-walled
// jar are visible. Colour = Fresnel-weighted analytic "studio" reflections + key-light
// specular + subtle edge tint where the view grazes the glass (long optical path).
// Supports single-pass instanced / multiview stereo (XREAL).
Shader "RadLab/Glass"
{
    Properties
    {
        _Tint ("Reflection Tint", Color) = (0.86, 0.97, 0.95, 1)
        _EdgeTint ("Edge Tint", Color) = (0.35, 0.80, 0.70, 1)
        _BaseAlpha ("Base Opacity", Range(0, 0.3)) = 0.03
        _F0 ("Fresnel F0", Range(0, 0.2)) = 0.04
        _FresnelPower ("Fresnel Power", Range(1, 8)) = 4.5
        _ReflectionIntensity ("Reflection Intensity", Range(0, 3)) = 1.15
        _SpecIntensity ("Specular Intensity", Range(0, 4)) = 1.6
        _SpecPower ("Specular Power", Range(8, 1024)) = 220
        _EdgeIntensity ("Edge Intensity", Range(0, 1)) = 0.22
        _BackFaceFactor ("Back Face Factor", Range(0, 1)) = 0.55
        _Dim ("Dim", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        CGINCLUDE
        #include "UnityCG.cginc"
        #include "Lighting.cginc"
        half4 _Tint, _EdgeTint;
        half _BaseAlpha, _F0, _FresnelPower, _ReflectionIntensity, _SpecIntensity, _SpecPower, _EdgeIntensity, _BackFaceFactor, _Dim;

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

        // Analytic studio environment: soft gradient, vertical softbox strips and a ceiling panel.
        half3 StudioEnv (float3 r)
        {
            float up = r.y;
            half3 col = lerp(half3(0.05, 0.055, 0.06), half3(0.30, 0.33, 0.36), saturate(up * 0.6 + 0.45));
            float2 h = normalize(r.xz + float2(1e-4, 0));
            float band = smoothstep(-0.30, 0.05, up) * (1.0 - smoothstep(0.55, 0.85, up));
            float s1 = smoothstep(0.975, 0.995, dot(h, float2(0.80, 0.60)));
            float s2 = smoothstep(0.985, 0.998, dot(h, float2(-0.62, 0.78)));
            float s3 = smoothstep(0.990, 0.999, dot(h, float2(-0.20, -0.98)));
            col += (s1 * 1.6 + s2 * 1.0 + s3 * 0.6) * band;
            col += smoothstep(0.82, 0.96, up) * 0.9;
            col += (1.0 - smoothstep(-0.9, -0.55, up)) * 0.06;
            return col;
        }

        half4 Shade (v2f i, half side)
        {
            float3 n = normalize(i.wnormal) * side;
            float3 v = normalize(UnityWorldSpaceViewDir(i.wpos));
            float ndv = saturate(dot(n, v));
            float fres = _F0 + (1.0 - _F0) * pow(1.0 - ndv, _FresnelPower);
            float3 r = reflect(-v, n);
            half3 env = StudioEnv(r) * _ReflectionIntensity;
            float3 l = normalize(_WorldSpaceLightPos0.xyz);
            float3 hv = normalize(l + v);
            half spec = pow(saturate(dot(n, hv)), _SpecPower) * _SpecIntensity;
            half3 col = env * fres * _Tint.rgb + spec * _LightColor0.rgb;
            col += _EdgeTint.rgb * pow(1.0 - ndv, 2.5) * _EdgeIntensity;
            half a = saturate(_BaseAlpha + fres * 0.5);
            return half4(col, a) * _Dim;
        }
        ENDCG

        Pass
        {
            Name "BACK"
            Tags { "LightMode"="ForwardBase" }
            Cull Front ZWrite Off Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBack
            half4 fragBack (v2f i) : SV_Target { return Shade(i, -1) * _BackFaceFactor; }
            ENDCG
        }
        Pass
        {
            Name "FRONT"
            Tags { "LightMode"="ForwardBase" }
            Cull Back ZWrite Off Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragFront
            half4 fragFront (v2f i) : SV_Target { return Shade(i, 1); }
            ENDCG
        }
    }
    FallBack Off
}
