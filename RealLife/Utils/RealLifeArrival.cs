using Game.Citizens;
using Game.Companies;
using Unity.Mathematics;

namespace RealLife.Utils
{
    internal static class RealLifeArrival
    {
        internal const int MaxAttempts = 100;

        internal static int Roll(ref Random random, ref Citizen citizen, short birthGroup,
            int childLimit, int teenLimit, int maleRetirement, int femaleRetirement,
            int maleLifespan, int femaleLifespan, int elementaryGraduationChance,
            float teenSpawnPercentage, Workplaces workplaces, out int2 education)
        {
            // Independently configurable limits can overlap. Keep candidate
            // ranges ordered without changing the player's saved settings.
            childLimit = math.max(1, childLimit);
            teenLimit = math.max(childLimit + 1, teenLimit);
            bool male = (citizen.m_State & CitizenFlags.Male) != 0;
            int retirement = math.max(teenLimit + 1, male ? maleRetirement : femaleRetirement);
            int meanLifespan = male ? maleLifespan : femaleLifespan;
            int age = 0;
            int sampledDeathAge = 0;
            education = int2.zero;

            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                citizen.m_PseudoRandom = (ushort)(random.NextUInt() % 65536U);
                age = RollCandidate(ref random, ref citizen, birthGroup, childLimit, teenLimit,
                    retirement, meanLifespan, elementaryGraduationChance,
                    teenSpawnPercentage, workplaces, out education);
                // Births keep their age and trigger semantics. Arrival filtering
                // samples the same distribution as RealLife's death checks;
                // later checks still draw independently as before.
                if (birthGroup == 0) return age;
                sampledDeathAge = RealLifeLifespan.SampleDeathAge(citizen, random, maleLifespan, femaleLifespan);
                if (age <= sampledDeathAge) return age;
            }

            // Bound pathological configurations instead of returning an old-age
            // candidate that failed every attempt. Classify the resulting age.
            age = math.clamp(age, 0, math.max(0, sampledDeathAge));
            if (age < childLimit)
            {
                citizen.SetAge(CitizenAge.Child);
                education = int2.zero;
            }
            else if (age < teenLimit)
            {
                citizen.SetAge(CitizenAge.Teen);
                education = new int2(0, 1);
            }
            else if (age < retirement) citizen.SetAge(CitizenAge.Adult);
            else citizen.SetAge(CitizenAge.Elderly);
            return age;
        }

        private static int RollCandidate(ref Random random, ref Citizen citizen, short birthGroup,
            int childLimit, int teenLimit, int retirement, int lifespan,
            int elementaryGraduationChance, float teenSpawnPercentage,
            Workplaces workplaces, out int2 education)
        {
            education = int2.zero;
            if (birthGroup == 0)
            {
                citizen.SetAge(CitizenAge.Child);
                return 0;
            }
            if (birthGroup == 2)
            {
                if (random.NextFloat(1f) > teenSpawnPercentage)
                {
                    citizen.SetAge(CitizenAge.Child);
                    return random.NextInt(childLimit);
                }
                citizen.SetAge(CitizenAge.Teen);
                int level = random.NextInt(100) < elementaryGraduationChance ? 1 : 0;
                education = new int2(level, level);
                return random.NextInt(childLimit, teenLimit);
            }
            if (birthGroup == 3 && lifespan > retirement && random.NextInt(100) < 40)
            {
                citizen.SetAge(CitizenAge.Elderly);
                education = new int2(0, 4);
                return random.NextInt(retirement, lifespan);
            }

            double variation = GaussianRandom.NextGaussianDouble(random) / 2.5;
            int median = (retirement - teenLimit) / (birthGroup == 3 ? 2 : 4);
            int offset = (int)((variation > 0 ? retirement - median - teenLimit : median) * variation);
            int age = math.clamp(teenLimit + median + offset, teenLimit, retirement - 1);
            citizen.SetAge(CitizenAge.Adult);

            int total = workplaces[0] + workplaces[1] + workplaces[2] + workplaces[3] + workplaces[4];
            int educationLevel = 0;
            if (total <= 0) educationLevel = (random.NextInt(5) + 1) / 2;
            else
            {
                int roll = random.NextInt(total);
                for (int level = 4; level >= 0; level--)
                {
                    total -= workplaces[level];
                    if (roll >= total)
                    {
                        educationLevel = level;
                        break;
                    }
                }
            }
            education = new int2(educationLevel, educationLevel);
            return age;
        }
    }
}
