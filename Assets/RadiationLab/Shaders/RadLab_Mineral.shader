// Uraninite specimen: vertex-coloured mineral (pitchy UO2, orange gummite, yellow-green
// secondary uranium minerals). Vertex alpha masks a faint emission so the crust reads well
// on an additive display; the slow pulse is a conceptual "active source" cue, not physics.
Shader "RadLab/Mineral"
{
    Properties
    {
        _Glossiness ("Pitch Smoothness", Range(0, 1)) = 0.72
        _Metallic ("Pitch Metallic", Range(0, 1)) = 0.35
        _BaseEmission ("Base Emission", Range(0, 1)) = 0.10
        _CrustEmission ("Crust Emission", Range(0, 2)) = 0.30
        _PulseSpeed ("Pulse Speed", Float) = 1.3
        _Dim ("Dim", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard noshadow nolightmap nodynlightmap nodirlightmap nometa
        #pragma target 3.0
        float _RadTime;
        half _Glossiness, _Metallic, _BaseEmission, _CrustEmission, _PulseSpeed, _Dim;
        struct Input { float4 color : COLOR; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            half crust = IN.color.a;
            o.Albedo = IN.color.rgb * _Dim;
            o.Metallic = lerp(_Metallic, 0.0, crust);
            o.Smoothness = lerp(_Glossiness, 0.3, crust);
            half pulse = 0.85 + 0.15 * sin(_RadTime * _PulseSpeed);
            o.Emission = IN.color.rgb * (_BaseEmission + crust * _CrustEmission * pulse) * _Dim;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
