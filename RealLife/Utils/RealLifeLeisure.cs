using Game.Citizens;
using Unity.Mathematics;

namespace RealLife.Utils
{
    internal static class RealLifeLeisure
    {
        internal static void Initialize(ref Citizen citizen, ref Random random, bool tourist)
        {
            // Match the game's separate 0..15 leisure counter/quality contract.
            citizen.SetLeisureCounter(tourist ? random.NextInt(8) : random.NextInt(6) + 8);
            citizen.SetLeisureQuality(tourist ? 15 : 8);
        }
    }
}
