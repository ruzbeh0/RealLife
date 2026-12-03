# Lifespan, arrival and leisure regression checks

Run from the RealLife repository root with the installed .NET 11 SDK:

```powershell
dotnet run --project tests/LifespanRegression/LifespanRegression.csproj --configuration Release
```

The harness links the production `RealLifeLifespan`, `GaussianRandom`, `RealLifeArrival` and `RealLifeLeisure` helpers and uses the installed **actual Unity.Mathematics.Random** implementation. `Citizen`/`CitizenFlags`/`CitizenAge` and `Workplaces` are contract doubles. `ManagedPath` can be supplied for another game installation. Copying the mathematics assembly is confined to this standalone test output, not the mod or game installation.

Thirty-eight checks passed. Lifespan coverage includes deterministic draws, sex-specific mean settings, strict greater-than death eligibility, short/long settings, caller RNG preservation, both asymmetric distribution tails, integer truncation against the former formula over 20,000 seeds, and eligibility varying across later independent random draws for the same citizen.

Arrival coverage includes newborn single-draw/no-retry semantics, child and teen groups, default and older adults, elderly arrivals, both Gaussian adult boundary clamps, sex-specific retirement limits, retirement above lifespan mean, overlapping and zero age limits, workplace-weighted education, sampled-lifespan retries, and exactly 100 attempts before a bounded consistently classified fallback. Newborns retain age zero regardless of the death distribution. Exhausted candidates cannot use a negative age even if an impossible custom configuration samples a negative death threshold.

Leisure coverage checks all resident counters 8–13 at quality 8 and tourist counters 0–7 at quality 15, preserving unrelated citizen fields and consuming exactly one caller random draw. These first-draw coverage checks use `Random.CreateFromIndex` to distribute seeds throughout the RNG state space.

The lifespan remains **per-death-check stochastic**. It is not converted into a fixed lifetime selected from citizen pseudorandom state. Sharing this predicate lets arrival validation reject a candidate that fails the sampled custom lifespan check, but cannot guarantee survival under a future independent draw. Death-check frequency, the separate death opportunity, health-related death behavior, visitor event cleanup and ECS component enablement belong to the production systems and are not run by this helper harness.

The polar Gaussian loop now rejects `S <= 0` before logarithm/division. The seeded stream verifies finite production draws; it does not force the vanishingly rare exact-zero branch. Unity ECS/Burst execution and in-game initialization/death scheduling remain outside this harness.
