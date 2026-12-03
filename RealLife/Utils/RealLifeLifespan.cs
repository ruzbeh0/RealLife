using Game.Citizens;
using Random = Unity.Mathematics.Random;

namespace RealLife.Utils
{
    // Preserve RealLife's per-check stochastic lifespan model. This helper is
    // shared by death checks and arrival validation, not a fixed lifetime cache.
    internal static class RealLifeLifespan
    {
        internal static int SampleDeathAge(Citizen citizen, Random random, int maleMean, int femaleMean)
        {
            int mean = (citizen.m_State & CitizenFlags.Male) != 0 ? maleMean : femaleMean;
            double variation = GaussianRandom.NextGaussianDouble(random);
            variation *= variation < 0 ? 10 : 20;
            return mean + (int)variation;
        }

        internal static bool HasReachedDeathAge(Citizen citizen, int ageInDays, Random random,
            int maleMean, int femaleMean)
        {
            return ageInDays > SampleDeathAge(citizen, random, maleMean, femaleMean);
        }
    }
}
