// GPU-animated 3D radiation tracks (see RadiationEmitter.cs).
// Every vertex stores its particle's origin (POSITION), direction (NORMAL), a perpendicular
// axis + ring factor (TANGENT), cross-section data (UV0), timing (UV1) and wiggle data (UV2).
// The vertex shader evaluates the particle at time _RadTime, so tracks are real geometry in
// world space, visible and correct from every viewpoint (no camera-facing billboards).
// _Mode: 0 = alpha (track grows from the source like a cloud-chamber track, fades after stopping)
//        1 = beta  (moving streak with multiple-scattering wiggle)
//        2 = gamma (long thin wave packet, fades with distance)
Shader "RadLab/RadiationTracks"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.5, 0.2, 1)
        _Width ("Width (m)", Float) = 0.0016
        _TrailLength ("Trail Length (m)", Float) = 0.03
        _Mode ("Mode (0 alpha, 1 beta, 2 gamma)", Float) = 0
        _FadeIn ("Fade In (s)", Float) = 0.05
        _AfterFade ("Fade After Stop (s)", Float) = 0.35
        _DistFade ("Distance Fade", Range(0, 1)) = 0
        _FlashGain ("Stop Flash Gain", Float) = 2
        _WaveFreq ("Wave Packet Frequency (rad/m)", Float) = 0
        _TypeIntensity ("Type Intensity", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _RadTime; // global, set by RadiationEmitter
            half4 _Color;
            float _Width, _TrailLength, _Mode, _FadeIn, _AfterFade, _DistFade, _FlashGain, _WaveFreq, _TypeIntensity;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float4 uv0 : TEXCOORD0;
                float4 uv1 : TEXCOORD1;
                float4 uv2 : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                half3 col : COLOR0;
                float dist : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 origin = v.vertex.xyz;
                float3 dir = normalize(v.normal);
                float3 a1 = normalize(v.tangent.xyz);
                float3 a2 = cross(dir, a1);
                float ring = v.tangent.w;
                float along = v.uv0.x;

                float speed = max(v.uv1.x, 1e-4);
                float maxDist = v.uv1.y;
                float period = max(v.uv1.z, 1e-3);
                float age = fmod(_RadTime + v.uv1.w, period);
                float travelT = maxDist / speed;
                float sHead = min(age * speed, maxDist);
                float after = max(age - travelT, 0.0);

                float isTrack = step(_Mode, 0.5);
                float sTail = (1.0 - isTrack) * max(sHead - _TrailLength, 0.0);
                // Streaks: once absorbed, the tail keeps moving into the stopping point.
                sTail = lerp(min(sTail + after * speed, sHead), sTail, isTrack);
                float s = lerp(sTail, sHead, along);

                float vis = saturate(age / max(_FadeIn, 1e-3)) * (1.0 - saturate(after / max(_AfterFade, 1e-3)));
                vis *= 1.0 - _DistFade * smoothstep(0.6 * maxDist, maxDist, sHead);

                // Beta multiple scattering: smooth lateral wiggle, pinned to the wall where it is absorbed.
                float amp = v.uv2.x, freq = v.uv2.y, wallD = v.uv2.z, seed = v.uv2.w;
                float taper = smoothstep(0.0, 0.006, s);
                taper *= (wallD > 0.0) ? saturate(abs(s - wallD) / 0.006) : 1.0;
                float3 wig = (a1 * sin(s * freq + seed) + a2 * sin(s * freq * 0.71 + seed * 2.3)) * amp * taper;

                float bragg = lerp(1.0, lerp(0.45, 1.0, saturate(sHead / max(maxDist, 1e-4))), isTrack);
                float w = _Width * v.uv0.w * ring * bragg;
                float3 p = origin + dir * s + wig + (a1 * v.uv0.y + a2 * v.uv0.z) * w;
                p = lerp(origin, p, step(0.002, vis));

                o.pos = UnityObjectToClipPos(float4(p, 1.0));
                float flash = step(travelT, age) * exp(-after * 16.0) * smoothstep(0.6, 1.0, along);
                float profile = lerp(0.25, 1.0, along);
                o.col = _Color.rgb * v.color.rgb * v.color.a * vis * profile * (1.0 + flash * _FlashGain) * _TypeIntensity;
                o.dist = along * max(sHead - sTail, 1e-4);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half3 c = i.col;
                if (_WaveFreq > 0)
                {
                    half d = 0.5 + 0.5 * sin(i.dist * _WaveFreq);
                    c *= 0.35 + 0.65 * d;
                }
                return half4(c, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
