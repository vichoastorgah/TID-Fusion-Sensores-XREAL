using UnityEngine;

namespace RadiationLab
{
    /// <summary>
    /// Textbook nuclear data and range relations used to make the visualization
    /// scientifically informed. Nothing here is a measurement of a real sample:
    /// the values only decide where each illustrative track ends.
    ///
    /// Specimen assumption: natural uraninite (UO2) in secular equilibrium with the
    /// U-238 decay series. In equilibrium every member decays at the same rate, so
    /// each alpha or beta emitter in the chain is sampled with equal weight.
    /// Energies are rounded values of the principal branches.
    /// </summary>
    public static class RadiationPhysics
    {
        public const float ElectronMassMeV = 0.511f;
        public const float AirDensity = 1.205e-3f;   // g/cm^3, dry air at 20 C
        public const float GlassDensity = 2.5f;      // g/cm^3, soda-lime glass

        public struct AlphaLine
        {
            public string Nuclide; public float EnergyMeV;
            public AlphaLine(string n, float e) { Nuclide = n; EnergyMeV = e; }
        }

        public struct BetaBranch
        {
            public string Nuclide; public float EndpointMeV; public float Weight;
            public BetaBranch(string n, float e, float w) { Nuclide = n; EndpointMeV = e; Weight = w; }
        }

        /// <summary>Principal alpha energies of the eight alpha emitters of the U-238 series.</summary>
        public static readonly AlphaLine[] AlphaLines =
        {
            new AlphaLine("U-238", 4.198f),
            new AlphaLine("U-234", 4.775f),
            new AlphaLine("Th-230", 4.687f),
            new AlphaLine("Ra-226", 4.784f),
            new AlphaLine("Rn-222", 5.490f),
            new AlphaLine("Po-218", 6.002f),
            new AlphaLine("Po-214", 7.687f),
            new AlphaLine("Po-210", 5.304f),
        };

        /// <summary>
        /// Beta emitters of the U-238 series (six decays per chain, equal rates).
        /// Weights are per-nuclide branch fractions (rounded); each nuclide sums to 1.
        /// </summary>
        public static readonly BetaBranch[] BetaBranches =
        {
            new BetaBranch("Th-234", 0.199f, 1.00f),
            new BetaBranch("Pa-234m", 2.269f, 1.00f),
            new BetaBranch("Pb-214", 0.700f, 0.90f),
            new BetaBranch("Pb-214", 1.019f, 0.10f),
            new BetaBranch("Bi-214", 3.270f, 0.20f),
            new BetaBranch("Bi-214", 1.510f, 0.80f),
            new BetaBranch("Pb-210", 0.017f, 0.84f),
            new BetaBranch("Pb-210", 0.063f, 0.16f),
            new BetaBranch("Bi-210", 1.162f, 1.00f),
        };

        public const int BetaNuclideCount = 6; // Th-234, Pa-234m, Pb-214, Bi-214, Pb-210, Bi-210

        /// <summary>Alpha range in air (m) from Geiger's rule, R[cm] = 0.318 E^1.5 (E in MeV, ~4-8 MeV).</summary>
        public static float AlphaRangeInAir(float energyMeV)
        {
            return 0.318f * Mathf.Pow(energyMeV, 1.5f) * 0.01f;
        }

        /// <summary>
        /// Electron CSDA range in g/cm^2 (Katz &amp; Penfold 1952 empirical relation).
        /// R = 0.412 E^(1.265 - 0.0954 ln E) for 0.01-2.5 MeV, R = 0.530 E - 0.106 above.
        /// </summary>
        public static float ElectronRangeArealDensity(float energyMeV)
        {
            float e = Mathf.Max(energyMeV, 0.005f);
            if (e <= 2.5f)
                return 0.412f * Mathf.Pow(e, 1.265f - 0.0954f * Mathf.Log(e));
            return 0.530f * e - 0.106f;
        }

        /// <summary>Converts an areal density (g/cm^2) to a path length (m) in a material of density rho (g/cm^3).</summary>
        public static float ArealToMetres(float arealDensity, float rho) => arealDensity / rho * 0.01f;

        /// <summary>Converts a path length (m) to areal density (g/cm^2).</summary>
        public static float MetresToAreal(float metres, float rho) => metres * 100f * rho;

        /// <summary>
        /// Samples a beta kinetic energy (MeV) for the given endpoint using the allowed
        /// spectrum shape N(T) ~ p E (Q - T)^2 (Fermi function neglected: illustrative).
        /// </summary>
        public static float SampleBetaEnergy(float endpointMeV, System.Random rng)
        {
            float q = endpointMeV;
            // Upper bound of the density on a coarse grid (cheap; done once per particle at build time).
            float max = 0f;
            for (int i = 1; i < 64; i++) max = Mathf.Max(max, BetaShape(q * i / 64f, q));
            max *= 1.05f;
            for (int tries = 0; tries < 200; tries++)
            {
                float t = (float)rng.NextDouble() * q;
                float y = (float)rng.NextDouble() * max;
                if (y <= BetaShape(t, q)) return t;
            }
            return q / 3f;
        }

        static float BetaShape(float t, float q)
        {
            float e = t + ElectronMassMeV;
            float p = Mathf.Sqrt(Mathf.Max(0f, e * e - ElectronMassMeV * ElectronMassMeV));
            float d = q - t;
            return p * e * d * d;
        }

        /// <summary>Picks a beta branch: uniform over the six nuclides, then by branch weight.</summary>
        public static BetaBranch SampleBetaBranch(System.Random rng)
        {
            int nuclide = rng.Next(BetaNuclideCount);
            // Map nuclide index to its branches.
            string[] names = { "Th-234", "Pa-234m", "Pb-214", "Bi-214", "Pb-210", "Bi-210" };
            string target = names[nuclide];
            float u = (float)rng.NextDouble();
            float acc = 0f;
            BetaBranch last = BetaBranches[0];
            foreach (var b in BetaBranches)
            {
                if (b.Nuclide != target) continue;
                last = b;
                acc += b.Weight;
                if (u <= acc) return b;
            }
            return last;
        }
    }
}
