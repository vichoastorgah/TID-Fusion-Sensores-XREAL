using System;
using UnityEngine;

namespace RadiationLab
{
    /// <summary>
    /// Physical dimensions of the specimen jar, in metres at 1:1 scale.
    /// The same numbers drive the procedural meshes (editor) and the radiation
    /// stopping computations (runtime), so geometry and physics always agree.
    /// Local frame: origin at the centre of the jar's outer bottom face, +Y up.
    /// </summary>
    [Serializable]
    public class JarSpec
    {
        [Header("Glass body")]
        [Tooltip("Outer radius of the cylindrical glass wall (m).")]
        public float outerRadius = 0.075f;
        [Tooltip("Glass wall thickness (m). Typical wide-mouth specimen jars use 2-4 mm soda-lime glass.")]
        public float wallThickness = 0.003f;
        [Tooltip("Thickness of the solid glass base (m).")]
        public float baseThickness = 0.010f;
        [Tooltip("Radius of the rounded outer bottom edge (m).")]
        public float baseBevel = 0.006f;
        [Tooltip("Radius of the inner bottom fillet (m).")]
        public float innerFillet = 0.004f;
        [Tooltip("Height at which the shoulder starts (m).")]
        public float bodyHeight = 0.160f;
        [Tooltip("Outer radius of the neck (m).")]
        public float neckRadius = 0.064f;
        [Tooltip("Height of the threaded neck above the shoulder (m).")]
        public float neckHeight = 0.016f;

        [Header("Screw lid")]
        public float lidRadius = 0.069f;
        public float lidTopThickness = 0.005f;

        [Header("Sample stand (PTFE)")]
        public float standRadius = 0.026f;
        public float standHeight = 0.034f;

        [Header("Specimen")]
        [Tooltip("Approximate bounding size of the mineral specimen (m).")]
        public Vector3 specimenSize = new Vector3(0.068f, 0.050f, 0.056f);

        public float ShoulderRadius => outerRadius - neckRadius;
        public float ShoulderTop => bodyHeight + ShoulderRadius;
        public float NeckTop => ShoulderTop + neckHeight;
        public float InnerRadius => outerRadius - wallThickness;
        /// <summary>Underside of the lid liner: top of the air cavity.</summary>
        public float InteriorTop => NeckTop - 0.003f;
        public float StandBottom => baseThickness;
        public float StandTop => baseThickness + standHeight;
        public float LidBottom => ShoulderTop + 0.002f;
        public float LidTop => NeckTop + lidTopThickness;
        public float TotalHeight => LidTop;

        /// <summary>Radius of the inner (cavity) surface at height y, or 0 outside the cavity.</summary>
        public float InnerRadiusAt(float y)
        {
            float t = wallThickness;
            float rs = ShoulderRadius;
            if (y < baseThickness || y > InteriorTop) return 0f;

            // Inner bottom fillet.
            float filletTop = baseThickness + innerFillet;
            if (y < filletTop)
            {
                float dy = filletTop - y;
                return InnerRadius - innerFillet + Mathf.Sqrt(Mathf.Max(0f, innerFillet * innerFillet - dy * dy));
            }
            if (y <= bodyHeight) return InnerRadius;

            // Inner shoulder: offset of the outer shoulder arc (centre (neckRadius, bodyHeight), radius rs - t).
            float innerShoulderTop = bodyHeight + (rs - t);
            if (y <= innerShoulderTop)
            {
                float dy = y - bodyHeight;
                float r = rs - t;
                return neckRadius + Mathf.Sqrt(Mathf.Max(0f, r * r - dy * dy));
            }
            // Concave transition into the neck (arc radius t centred at the outer neck corner).
            if (y <= ShoulderTop)
            {
                float dy = ShoulderTop - y;
                return neckRadius - Mathf.Sqrt(Mathf.Max(0f, t * t - dy * dy));
            }
            return neckRadius - t;
        }

        /// <summary>Radius of the outer glass surface at height y (lid excluded), or 0 outside the jar.</summary>
        public float OuterRadiusAt(float y)
        {
            if (y < 0f || y > NeckTop) return 0f;
            if (y < baseBevel)
            {
                float dy = baseBevel - y;
                return outerRadius - baseBevel + Mathf.Sqrt(Mathf.Max(0f, baseBevel * baseBevel - dy * dy));
            }
            if (y <= bodyHeight) return outerRadius;
            if (y <= ShoulderTop)
            {
                float dy = y - bodyHeight;
                float rs = ShoulderRadius;
                return neckRadius + Mathf.Sqrt(Mathf.Max(0f, rs * rs - dy * dy));
            }
            return neckRadius;
        }

        /// <summary>True when p (jar-local) lies in the air cavity: inside the glass, outside the stand.</summary>
        public bool IsInsideCavity(Vector3 p)
        {
            float r = Mathf.Sqrt(p.x * p.x + p.z * p.z);
            if (r >= InnerRadiusAt(p.y)) return false;
            if (r < standRadius && p.y < StandTop) return false;
            return true;
        }

        /// <summary>True when p (jar-local) lies within the glass envelope (cavity or glass wall).</summary>
        public bool IsInsideOuterEnvelope(Vector3 p)
        {
            float r = Mathf.Sqrt(p.x * p.x + p.z * p.z);
            return r < OuterRadiusAt(p.y);
        }
    }
}
