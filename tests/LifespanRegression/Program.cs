using System;
using System.Collections.Generic;
using System.Linq;
using Game.Citizens;
using Game.Companies;
using RealLife.Utils;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

int checks = 0;
void Check(bool condition, string label)
{
    if (!condition) throw new Exception(label);
    checks++;
}
var female = new Citizen();
var male = new Citizen { m_State = CitizenFlags.Male };
var tourist = new Citizen { m_State = CitizenFlags.Tourist };
var random = new Random(12345);
uint originalState = random.state;
int age = RealLifeLifespan.SampleDeathAge(female, random, 78, 83);
Check(random.state == originalState, "Sampling preserves caller random state");
Check(RealLifeLifespan.SampleDeathAge(female, random, 78, 83) == age, "Same draw reproduces same threshold");
Check(RealLifeLifespan.SampleDeathAge(male, random, 78, 83) == age - 5, "Sex-specific mean shifts identical sampled variation");
Check(RealLifeLifespan.SampleDeathAge(tourist, random, 78, 83) == age, "Tourism status does not alter configured lifespan");
Check(!RealLifeLifespan.HasReachedDeathAge(female, age, random, 78, 83), "Equal age is not past strict death threshold");
Check(RealLifeLifespan.HasReachedDeathAge(female, age + 1, random, 78, 83), "One day beyond threshold is eligible");
Check(!RealLifeLifespan.HasReachedDeathAge(female, age - 1, random, 78, 83), "One day before threshold is not eligible");
Check(RealLifeLifespan.SampleDeathAge(female, random, 78, 60) == age - 23, "Short lifespan settings retain original draw shape");
Check(RealLifeLifespan.SampleDeathAge(female, random, 78, 90) == age + 7, "Long lifespan settings retain original draw shape");

var samples = new List<int>();
int negatives = 0, positives = 0;
double negativeSum = 0, positiveSum = 0;
bool drawsMatchLegacy = true, predicatesMatch = true, callerStateUnchanged = true;
for (uint seed = 1; seed <= 20000; seed++)
{
    var draw = new Random(seed);
    uint drawState = draw.state;
    double gaussian = GaussianRandom.NextGaussianDouble(draw);
    int sampled = RealLifeLifespan.SampleDeathAge(female, draw, 78, 83);
    // Compare across the complete old formula to guard accidental changes to
    // its sign, skew scales or integer truncation while sharing implementation.
    double oldExtra = gaussian;
    if (oldExtra < 0) oldExtra *= 10;
    else oldExtra *= 20;
    drawsMatchLegacy &= sampled == 83 + (int)oldExtra;
    callerStateUnchanged &= draw.state == drawState;
    predicatesMatch &= RealLifeLifespan.HasReachedDeathAge(female, sampled + 1, draw, 78, 83) &&
        !RealLifeLifespan.HasReachedDeathAge(female, sampled, draw, 78, 83);
    if (gaussian < 0) { negatives++; negativeSum += Math.Abs(gaussian); }
    else { positives++; positiveSum += gaussian; }
    samples.Add(sampled);
}
Check(drawsMatchLegacy, "Shared helper retains original skew and truncation over seeded stream");
Check(callerStateUnchanged, "All sampled thresholds preserve by-value RNG contract");
Check(predicatesMatch, "Arrival and death eligibility agree for identical draws throughout stream");
Check(samples.Distinct().Count() > 50, "Threshold varies between independent death-check draws");
Check(negatives > 7000 && positives > 7000, "Both distribution tails remain represented");
Check(negativeSum / negatives > 0.5 && positiveSum / positives > 0.5, "Gaussian draws retain nondegenerate tails");
Check(samples.Average() > 85 && samples.Average() < 89, "Asymmetric positive tail remains broader than negative tail");
Check(samples.All(sample => sample > -1000 && sample < 1000), "Seeded production Gaussian stream stays finite");

// The citizen has no persistent lifetime cache. New random draws can change
// eligibility even when the citizen and age are unchanged.
bool everEligible = false, everIneligible = false;
for (uint seed = 1; seed <= 2000; seed++)
{
    bool eligible = RealLifeLifespan.HasReachedDeathAge(female, 83, new Random(seed), 78, 83);
    everEligible |= eligible;
    everIneligible |= !eligible;
}
Check(everEligible && everIneligible, "Future independent death checks remain stochastic for the same citizen");


(int Age, Citizen Citizen, int2 Education, uint State) RollSeed(uint seed, short birthGroup = 1,
    CitizenFlags flags = CitizenFlags.None, int child = 14, int teen = 18,
    int maleRetirement = 65, int femaleRetirement = 65,
    int maleMean = 1000, int femaleMean = 1000, int graduation = 100,
    float teenPercentage = 1, Workplaces workplaces = default)
{
    var draw = new Random(seed);
    var citizen = new Citizen { m_State = flags };
    int result = RealLifeArrival.Roll(ref draw, ref citizen, birthGroup, child, teen,
        maleRetirement, femaleRetirement, maleMean, femaleMean,
        graduation, teenPercentage, workplaces, out int2 education);
    return (result, citizen, education, draw.state);
}

var newborn = RollSeed(713, birthGroup: 0, maleMean: -1000000, femaleMean: -1000000);
var newbornExpected = new Random(713); ushort expectedPseudo = (ushort)(newbornExpected.NextUInt() % 65536U);
Check(newborn.Age == 0 && newborn.Citizen.GetAge() == CitizenAge.Child && newborn.Education.Equals(int2.zero),
    "Newborn keeps age zero, child classification and no education despite impossible death draw");
Check(newborn.State == newbornExpected.state && newborn.Citizen.m_PseudoRandom == expectedPseudo,
    "Newborn bypasses arrival retries and draws pseudorandom state once");

bool childrenSafe = true, teensSafe = true, graduated = true, ungraduated = true;
bool adultBounds = true, olderAdultBounds = true, eldersSafe = true;
int oldAdults = 0, elders = 0;
double adultsSum = 0, oldAdultsSum = 0;
int adultMinimum = int.MaxValue, adultMaximum = 0;
for (uint seed = 1; seed <= 5000; seed++)
{
    var child = RollSeed(seed, birthGroup: 2, teenPercentage: 0);
    childrenSafe &= child.Age >= 0 && child.Age < 14 && child.Citizen.GetAge() == CitizenAge.Child;
    var teen = RollSeed(seed, birthGroup: 2, graduation: 100);
    teensSafe &= teen.Age >= 14 && teen.Age < 18 && teen.Citizen.GetAge() == CitizenAge.Teen;
    graduated &= teen.Education.x == 1 && teen.Education.y == 1;
    var noGraduate = RollSeed(seed, birthGroup: 2, graduation: 0);
    ungraduated &= noGraduate.Education.x == 0 && noGraduate.Education.y == 0;
    var adult = RollSeed(seed);
    adultBounds &= adult.Age >= 18 && adult.Age < 65 && adult.Citizen.GetAge() == CitizenAge.Adult;
    adultsSum += adult.Age;
    adultMinimum = Math.Min(adultMinimum, adult.Age); adultMaximum = Math.Max(adultMaximum, adult.Age);
    var older = RollSeed(seed, birthGroup: 3, maleMean: 90, femaleMean: 90);
    if (older.Citizen.GetAge() == CitizenAge.Elderly)
    {
        elders++;
        eldersSafe &= older.Age >= 65 && older.Age < 90;
    }
    else
    {
        oldAdults++;
        oldAdultsSum += older.Age;
        olderAdultBounds &= older.Age >= 18 && older.Age < 65 && older.Citizen.GetAge() == CitizenAge.Adult;
    }
}
Check(childrenSafe, "Child candidates stay within configured half-open age range");
Check(teensSafe, "Teen candidates stay between child and adult limits");
Check(graduated && ungraduated, "Configured elementary graduation chance governs arriving teen education");
Check(adultBounds && adultMinimum == 18 && adultMaximum == 64, "Gaussian adults clamp to both legal boundaries including exclusive retirement");
Check(oldAdults > 1000 && elders > 1000 && olderAdultBounds && eldersSafe,
    "Older household arrivals include valid older adults and elderly candidates");
Check(oldAdultsSum / oldAdults > adultsSum / 5000,
    "Older-adult branch retains an older age distribution than default adults");

bool maleBounds = true, femaleBounds = true, elderFallback = true, overlapsSafe = true, zeroBoundsSafe = true;
bool educatedJobs = true, defaultJobs = true, mixedJobs = true;
var highJobs = new Workplaces { m_HighlyEducated = 20 };
var mixJobs = new Workplaces { m_PoorlyEducated = 3, m_HighlyEducated = 7 };
for (uint seed = 1; seed <= 1000; seed++)
{
    var man = RollSeed(seed, flags: CitizenFlags.Male, maleRetirement: 50, femaleRetirement: 80);
    var woman = RollSeed(seed, maleRetirement: 50, femaleRetirement: 80);
    maleBounds &= man.Age >= 18 && man.Age < 50;
    femaleBounds &= woman.Age >= 18 && woman.Age < 80;
    var noElderRange = RollSeed(seed, birthGroup: 3, maleRetirement: 90, femaleRetirement: 90, maleMean: 60, femaleMean: 60);
    elderFallback &= noElderRange.Age >= 18 && noElderRange.Age < 90 && noElderRange.Citizen.GetAge() == CitizenAge.Adult;
    var overlap = RollSeed(seed, birthGroup: 2, child: 25, teen: 18);
    overlapsSafe &= overlap.Age == 25 && overlap.Citizen.GetAge() == CitizenAge.Teen;
    var zero = RollSeed(seed, birthGroup: 2, child: 0, teen: 0);
    zeroBoundsSafe &= zero.Age == 1 && zero.Citizen.GetAge() == CitizenAge.Teen;
    var educated = RollSeed(seed, workplaces: highJobs);
    educatedJobs &= educated.Education.x == 4 && educated.Education.y == 4;
    var unspecified = RollSeed(seed);
    defaultJobs &= unspecified.Education.x >= 0 && unspecified.Education.x <= 2 && unspecified.Education.x == unspecified.Education.y;
    var mixedEducation = RollSeed(seed, workplaces: mixJobs);
    mixedJobs &= (mixedEducation.Education.x == 1 || mixedEducation.Education.x == 4) && mixedEducation.Education.x == mixedEducation.Education.y;
}
Check(maleBounds && femaleBounds, "Male and female retirement limits independently bound arrival ages");
Check(elderFallback, "Retirement above life expectancy safely falls back to surviving adult candidates");
Check(overlapsSafe && zeroBoundsSafe, "Overlapping or zero child/teen limits normalize to nonempty safe ranges");
Check(educatedJobs, "Highly educated workplace demand assigns correct arriving adult education");
Check(defaultJobs && mixedJobs, "No-workplace fallback and mixed education weights stay within supported levels");

bool arrivalDrawsAccepted = true, observedRetry = false;
for (uint seed = 1; seed <= 1000; seed++)
{
    var result = RollSeed(seed, maleRetirement: 90, femaleRetirement: 90, maleMean: 60, femaleMean: 60);
    var finalDraw = new Random { state = result.State };
    arrivalDrawsAccepted &= result.Age <= RealLifeLifespan.SampleDeathAge(result.Citizen, finalDraw, 60, 60);
    var firstDraw = new Random(seed); firstDraw.NextUInt(); firstDraw.NextInt(5);
    observedRetry |= result.State != firstDraw.state;
}
Check(observedRetry && arrivalDrawsAccepted, "Arrival rejection retries candidate draws until sampled lifespan permits the age");
var exhausted = RollSeed(9876, birthGroup: 2, maleMean: -1000000, femaleMean: -1000000, teenPercentage: 0);
var expectedExhausted = new Random(9876);
for (int attempt = 0; attempt < 100; attempt++)
{
    expectedExhausted.NextUInt(); expectedExhausted.NextFloat(1f); expectedExhausted.NextInt(14);
}
Check(RealLifeArrival.MaxAttempts == 100 && exhausted.State == expectedExhausted.state,
    "Impossible arrival configuration stops at exactly 100 attempts");
Check(exhausted.Age == 0 && exhausted.Citizen.GetAge() == CitizenAge.Child && exhausted.Education.Equals(int2.zero),
    "Exhausted attempts produce bounded nonnegative age with consistent child classification");

bool residentLeisure = true, touristLeisure = true, fieldsPreserved = true, randomAdvancedOnce = true;
var residentCounters = new HashSet<int>(); var touristCounters = new HashSet<int>();
for (uint seed = 1; seed <= 5000; seed++)
{
    var resident = new Citizen { m_State = CitizenFlags.Male, m_PseudoRandom = 54321, m_Health = 73, m_LeisureData = 255 };
    var touristCitizen = resident; touristCitizen.m_State |= CitizenFlags.Tourist;
    var residentDraw = Random.CreateFromIndex(seed); var touristDraw = Random.CreateFromIndex(seed); var expectedDraw = Random.CreateFromIndex(seed);
    expectedDraw.NextInt(6);
    RealLifeLeisure.Initialize(ref resident, ref residentDraw, false);
    RealLifeLeisure.Initialize(ref touristCitizen, ref touristDraw, true);
    residentLeisure &= resident.GetLeisureCounter() >= 8 && resident.GetLeisureCounter() <= 13 && resident.GetLeisureQuality() == 8;
    touristLeisure &= touristCitizen.GetLeisureCounter() >= 0 && touristCitizen.GetLeisureCounter() <= 7 && touristCitizen.GetLeisureQuality() == 15;
    fieldsPreserved &= resident.m_State == CitizenFlags.Male && resident.m_PseudoRandom == 54321 && resident.m_Health == 73 &&
        touristCitizen.m_State == (CitizenFlags.Male | CitizenFlags.Tourist) && touristCitizen.m_PseudoRandom == 54321 && touristCitizen.m_Health == 73;
    randomAdvancedOnce &= residentDraw.state == expectedDraw.state && touristDraw.state == expectedDraw.state;
    residentCounters.Add(resident.GetLeisureCounter()); touristCounters.Add(touristCitizen.GetLeisureCounter());
}
Check(residentLeisure && residentCounters.Count == 6, "Residents initialize every counter8..13 with quality8");
Check(touristLeisure && touristCounters.Count == 8, "Tourists initialize every counter0..7 with quality15");
Check(fieldsPreserved, "Leisure initialization preserves citizen state, pseudorandom value and health");
Check(randomAdvancedOnce, "Leisure initialization consumes exactly one caller RNG draw");

Console.WriteLine($"PASS: {checks} lifespan/arrival/leisure regression checks (production helpers and installed Unity.Mathematics.Random; Citizen/Workplaces contracts doubled).");
