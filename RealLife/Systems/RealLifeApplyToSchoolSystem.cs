
using Colossal.UI;
using Game;
using Game.Agents;
using Game.Buildings;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Economy;
using Game.Prefabs;
using Game.Simulation;
using Unity.Entities.Internal;
using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

#nullable disable
namespace RealLife.Systems
{
    public partial class RealLifeApplyToSchoolSystem : GameSystemBase
    {
        public static readonly int kCoolDown = 20000;
        public const uint UPDATE_INTERVAL = 8192;
        public bool debugFastApplySchool;
        private EntityQuery m_CitizenGroup;
        private SimulationSystem m_SimulationSystem;
        private EndFrameBarrier m_EndFrameBarrier;
        private CitySystem m_CitySystem;
        private RealLifeApplyToSchoolSystem.TypeHandle __TypeHandle;
        private EntityQuery m_EconomyParameterQuery;
        private EntityQuery m_TimeDataQuery;
        private EntityQuery m_EducationParameterQuery;

        public override int GetUpdateInterval(SystemUpdatePhase phase) => 512;

        [UnityEngine.Scripting.Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            this.m_SimulationSystem = this.World.GetOrCreateSystemManaged<SimulationSystem>();
            this.m_EndFrameBarrier = this.World.GetOrCreateSystemManaged<EndFrameBarrier>();
            this.m_CitySystem = this.World.GetOrCreateSystemManaged<CitySystem>();
            this.m_TimeDataQuery = this.GetEntityQuery(ComponentType.ReadOnly<TimeData>());
            this.m_EconomyParameterQuery = this.GetEntityQuery(ComponentType.ReadOnly<EconomyParameterData>());
            this.m_EducationParameterQuery = this.GetEntityQuery(ComponentType.ReadOnly<EducationParameterData>());


            this.m_CitizenGroup = this.GetEntityQuery(new EntityQueryDesc()
            {
                All = new ComponentType[2]
              {
          ComponentType.ReadWrite<Citizen>(),
          ComponentType.ReadOnly<UpdateFrame>()
              },
                None = new ComponentType[5]
              {
          ComponentType.ReadOnly<HealthProblem>(),
          ComponentType.ReadOnly<HasJobSeeker>(),
          ComponentType.ReadOnly<HasSchoolSeeker>(),
          ComponentType.ReadOnly<Game.Citizens.Student>(),
          ComponentType.ReadOnly<Deleted>()
              }
            });
            this.RequireForUpdate(this.m_CitizenGroup);
            this.RequireForUpdate<EconomyParameterData>();
            this.RequireForUpdate<TimeData>();
        }

        [UnityEngine.Scripting.Preserve]
        protected override void OnUpdate()
        {
            uint frameWithInterval = SimulationUtils.GetUpdateFrameWithInterval(this.m_SimulationSystem.frameIndex, (uint)this.GetUpdateInterval(SystemUpdatePhase.GameSimulation), 16);

            RealLifeApplyToSchoolSystem.ApplyToSchoolJob jobData = new RealLifeApplyToSchoolSystem.ApplyToSchoolJob()
            {
                m_UpdateFrameType = InternalCompilerInterface.GetSharedComponentTypeHandle<UpdateFrame>(ref this.__TypeHandle.__Game_Simulation_UpdateFrame_SharedComponentTypeHandle, ref this.CheckedStateRef),
                m_CitizenType = InternalCompilerInterface.GetComponentTypeHandle<Citizen>(ref this.__TypeHandle.__Game_Citizens_Citizen_RW_ComponentTypeHandle, ref this.CheckedStateRef),
                m_EntityType = InternalCompilerInterface.GetEntityTypeHandle(ref this.__TypeHandle.__Unity_Entities_Entity_TypeHandle, ref this.CheckedStateRef),
                m_WorkerType = InternalCompilerInterface.GetComponentTypeHandle<Worker>(ref this.__TypeHandle.__Game_Citizens_Worker_RO_ComponentTypeHandle, ref this.CheckedStateRef),
                m_HouseholdMembers = InternalCompilerInterface.GetComponentLookup<HouseholdMember>(ref this.__TypeHandle.__Game_Citizens_HouseholdMember_RO_ComponentLookup, ref this.CheckedStateRef),
                m_PropertyRenters = InternalCompilerInterface.GetComponentLookup<PropertyRenter>(ref this.__TypeHandle.__Game_Buildings_PropertyRenter_RO_ComponentLookup, ref this.CheckedStateRef),
                m_CityModifiers = InternalCompilerInterface.GetBufferLookup<CityModifier>(ref this.__TypeHandle.__Game_City_CityModifier_RO_BufferLookup, ref this.CheckedStateRef),
                m_Prefabs = InternalCompilerInterface.GetComponentLookup<PrefabRef>(ref this.__TypeHandle.__Game_Prefabs_PrefabRef_RO_ComponentLookup, ref this.CheckedStateRef),
                m_SchoolDatas = InternalCompilerInterface.GetComponentLookup<SchoolData>(ref this.__TypeHandle.__Game_Prefabs_SchoolData_RO_ComponentLookup, ref this.CheckedStateRef),
                m_HouseholdDatas = InternalCompilerInterface.GetComponentLookup<Household>(ref this.__TypeHandle.__Game_Citizens_Household_RO_ComponentLookup, ref this.CheckedStateRef),
                m_Resources = InternalCompilerInterface.GetBufferLookup<Resources>(ref this.__TypeHandle.__Game_Economy_Resources_RO_BufferLookup, ref this.CheckedStateRef),
                m_Fees = InternalCompilerInterface.GetBufferLookup<ServiceFee>(ref this.__TypeHandle.__Game_City_ServiceFee_RO_BufferLookup, ref this.CheckedStateRef),
                m_TouristHouseholds = InternalCompilerInterface.GetComponentLookup<TouristHousehold>(ref this.__TypeHandle.__Game_Citizens_TouristHousehold_RO_ComponentLookup, ref this.CheckedStateRef),
                m_MovingAways = InternalCompilerInterface.GetComponentLookup<MovingAway>(ref this.__TypeHandle.__Game_Agents_MovingAway_RO_ComponentLookup, ref this.CheckedStateRef),
                m_SchoolSeekerCooldowns = InternalCompilerInterface.GetComponentLookup<SchoolSeekerCooldown>(ref this.__TypeHandle.__Game_Citizens_SchoolSeekerCooldown_RO_ComponentLookup, ref this.CheckedStateRef),
                m_RandomSeed = RandomSeed.Next(),
                m_SimulationFrame = this.m_SimulationSystem.frameIndex,
                m_EconomyParameters = this.m_EconomyParameterQuery.GetSingleton<EconomyParameterData>(),
                m_EducationParameters = this.m_EducationParameterQuery.GetSingleton<EducationParameterData>(),
                m_City = this.m_CitySystem.City,
                m_UpdateFrameIndex = frameWithInterval,
                m_DebugFastApplySchool = this.debugFastApplySchool,
                m_CommandBuffer = this.m_EndFrameBarrier.CreateCommandBuffer().AsParallelWriter(),
                child_school_start_age = Mod.m_Setting.child_school_start_age,
                day = TimeSystem.GetDay(this.m_SimulationSystem.frameIndex, this.m_TimeDataQuery.GetSingleton<TimeData>())
            };
            this.Dependency = jobData.ScheduleParallel<RealLifeApplyToSchoolSystem.ApplyToSchoolJob>(this.m_CitizenGroup, this.Dependency);
            this.m_EndFrameBarrier.AddJobHandleForProducer(this.Dependency);
        }

        public static float GetEnteringProbability(
          CitizenAge age,
          bool worker,
          int level,
          int wellbeing,
          float willingness,
          DynamicBuffer<CityModifier> cityModifiers,
          ref EducationParameterData educationParameterData)
        {
            if (level == 1)
                return age == CitizenAge.Child || age == CitizenAge.Teen ? 1f : 0f;
            if (age == CitizenAge.Child || age == CitizenAge.Elderly)
                return 0.0f;
            if (level == 2)
                return !(age == CitizenAge.Adult) ? educationParameterData.m_EnterHighSchoolProbability : educationParameterData.m_AdultEnterHighSchoolProbability;
            float num = (float)((double)wellbeing / 60.0 * (0.5 + (double)willingness));
            if (level == 3)
                return (float)(0.6 * (worker ? (double)educationParameterData.m_WorkerContinueEducationProbability : 1.0)) * math.log((float)(1.6000000238418579 * (double)num + 1.0));
            if (level != 4)
                return 0.0f;
            float enteringProbability = (float)(0.40000001192092896 * (worker ? (double)educationParameterData.m_WorkerContinueEducationProbability : 1.0)) * num;
            CityUtils.ApplyModifier(ref enteringProbability, cityModifiers, CityModifierType.UniversityInterest);
            return enteringProbability;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsElementarySchoolAge(CitizenAge age, int ageInDays, int childSchoolStartAge)
        {
            return age == CitizenAge.Child && ageInDays >= childSchoolStartAge;
        }

        protected override void OnCreateForCompiler()
        {
            base.OnCreateForCompiler();
            this.__TypeHandle.__AssignHandles(ref this.CheckedStateRef);
        }

        [UnityEngine.Scripting.Preserve]
        public RealLifeApplyToSchoolSystem()
        {
        }

        [BurstCompile]
        public struct ApplyToSchoolJob : IJobChunk
        {
            [ReadOnly]
            public EntityTypeHandle m_EntityType;
            [ReadOnly]
            public SharedComponentTypeHandle<UpdateFrame> m_UpdateFrameType;
            public ComponentTypeHandle<Citizen> m_CitizenType;
            [ReadOnly]
            public ComponentTypeHandle<Worker> m_WorkerType;
            [ReadOnly]
            public ComponentLookup<PrefabRef> m_Prefabs;
            [ReadOnly]
            public ComponentLookup<SchoolData> m_SchoolDatas;
            [ReadOnly]
            public ComponentLookup<HouseholdMember> m_HouseholdMembers;
            [ReadOnly]
            public ComponentLookup<Household> m_HouseholdDatas;
            [ReadOnly]
            public BufferLookup<Resources> m_Resources;
            [ReadOnly]
            public ComponentLookup<PropertyRenter> m_PropertyRenters;
            [ReadOnly]
            public BufferLookup<CityModifier> m_CityModifiers;
            [ReadOnly]
            public BufferLookup<ServiceFee> m_Fees;
            [ReadOnly]
            public ComponentLookup<TouristHousehold> m_TouristHouseholds;
            [ReadOnly]
            public ComponentLookup<MovingAway> m_MovingAways;
            [ReadOnly]
            public ComponentLookup<SchoolSeekerCooldown> m_SchoolSeekerCooldowns;
            [ReadOnly]
            public RandomSeed m_RandomSeed;
            public uint m_UpdateFrameIndex;
            public Entity m_City;
            public uint m_SimulationFrame;
            public EconomyParameterData m_EconomyParameters;
            public EducationParameterData m_EducationParameters;
            public bool m_DebugFastApplySchool;
            public EntityCommandBuffer.ParallelWriter m_CommandBuffer;
            public int child_school_start_age;
            public int day;

            public void Execute(
              in ArchetypeChunk chunk,
              int unfilteredChunkIndex,
              bool useEnabledMask,
              in v128 chunkEnabledMask)
            {
                if (!this.m_DebugFastApplySchool && (int)chunk.GetSharedComponent<UpdateFrame>(this.m_UpdateFrameType).m_Index != (int)this.m_UpdateFrameIndex)
                    return;
                NativeArray<Entity> nativeArray1 = chunk.GetNativeArray(this.m_EntityType);
                NativeArray<Citizen> nativeArray2 = chunk.GetNativeArray<Citizen>(ref this.m_CitizenType);
                NativeArray<Worker> nativeArray3 = chunk.GetNativeArray<Worker>(ref this.m_WorkerType);
                DynamicBuffer<CityModifier> cityModifier = this.m_CityModifiers[this.m_City];
                Random random = this.m_RandomSeed.GetRandom(unfilteredChunkIndex);

                for (int index = 0; index < chunk.Count; ++index)
                {
                    Citizen citizen = nativeArray2[index];
                    CitizenAge age = citizen.GetAge();

                    int age_in_days = day - (int)citizen.m_BirthDay;

                    if (age != CitizenAge.Elderly && (this.m_DebugFastApplySchool || !this.m_SchoolSeekerCooldowns.HasComponent(nativeArray1[index]) || (long)this.m_SimulationFrame >= (long)this.m_SchoolSeekerCooldowns[nativeArray1[index]].m_SimulationFrame + (long)RealLifeApplyToSchoolSystem.kCoolDown))
                    {
                        SchoolLevel level = age != CitizenAge.Child || this.m_DebugFastApplySchool ? (SchoolLevel)(citizen.GetEducationLevel() + 1) : SchoolLevel.Elementary;
                        int failedEducationCount = citizen.GetFailedEducationCount();
                        if (failedEducationCount == 0 && age > CitizenAge.Teen && level == SchoolLevel.HighSchool)
                            level = SchoolLevel.College;

                        bool flag = RealLifeApplyToSchoolSystem.IsElementarySchoolAge(age, age_in_days, child_school_start_age) || age == CitizenAge.Teen && level < SchoolLevel.College || age == CitizenAge.Adult && level > SchoolLevel.HighSchool;
                        
                        Entity household = this.m_HouseholdMembers[nativeArray1[index]].m_Household;

                        if (this.m_DebugFastApplySchool || flag && CitizenUtils.HasMovedIn(household, this.m_HouseholdDatas))
                        {
                            float willingness = citizen.GetPseudoRandom(CitizenPseudoRandom.StudyWillingness).NextFloat();      
                            float enteringProbability = RealLifeApplyToSchoolSystem.GetEnteringProbability(age, nativeArray3.IsCreated, (int)level, (int)citizen.m_WellBeing, willingness, cityModifier, ref this.m_EducationParameters);

                            //Mod.log.Info($"Citizen {nativeArray1[index]} applying to school: Age={age}, Level={level}, Willingness={willingness}, Entering Probability={enteringProbability}");
                            if (this.m_DebugFastApplySchool || (double)random.NextFloat(1f) < (double)enteringProbability)
                            { 
                                if (this.m_PropertyRenters.HasComponent(household) && !this.m_TouristHouseholds.HasComponent(household) && !this.m_MovingAways.HasComponent(household))
                                {
                                    Entity property = this.m_PropertyRenters[household].m_Property;
                                    Entity entity = this.m_CommandBuffer.CreateEntity(unfilteredChunkIndex);
                                    this.m_CommandBuffer.AddComponent<Owner>(unfilteredChunkIndex, entity, new Owner()
                                    {
                                        m_Owner = nativeArray1[index]
                                    });

                                    this.m_CommandBuffer.AddComponent<SchoolSeeker>(unfilteredChunkIndex, entity, new SchoolSeeker()
                                    {
                                        m_Level = (int)level
                                    });

                                    this.m_CommandBuffer.AddComponent<CurrentBuilding>(unfilteredChunkIndex, entity, new CurrentBuilding()
                                    {
                                        m_CurrentBuilding = property
                                    });

                                    this.m_CommandBuffer.AddComponent<HasSchoolSeeker>(unfilteredChunkIndex, nativeArray1[index], new HasSchoolSeeker()
                                    {
                                        m_Seeker = entity
                                    });
                                }
                            }
                            else if (level > SchoolLevel.HighSchool)
                            {
                                citizen.SetFailedEducationCount(math.min(3, failedEducationCount + 1));
                                nativeArray2[index] = citizen;
                                this.m_CommandBuffer.AddComponent<SchoolSeekerCooldown>(unfilteredChunkIndex, nativeArray1[index], new SchoolSeekerCooldown()
                                {
                                    m_SimulationFrame = this.m_SimulationFrame
                                });
                            }
                        }
                    }
                }
            }

            void IJobChunk.Execute(
              in ArchetypeChunk chunk,
              int unfilteredChunkIndex,
              bool useEnabledMask,
              in v128 chunkEnabledMask)
            {
                this.Execute(in chunk, unfilteredChunkIndex, useEnabledMask, in chunkEnabledMask);
            }
        }

        private struct TypeHandle
        {
            public SharedComponentTypeHandle<UpdateFrame> __Game_Simulation_UpdateFrame_SharedComponentTypeHandle;
            public ComponentTypeHandle<Citizen> __Game_Citizens_Citizen_RW_ComponentTypeHandle;
            [ReadOnly]
            public EntityTypeHandle __Unity_Entities_Entity_TypeHandle;
            [ReadOnly]
            public ComponentTypeHandle<Worker> __Game_Citizens_Worker_RO_ComponentTypeHandle;
            [ReadOnly]
            public ComponentLookup<HouseholdMember> __Game_Citizens_HouseholdMember_RO_ComponentLookup;
            [ReadOnly]
            public ComponentLookup<PropertyRenter> __Game_Buildings_PropertyRenter_RO_ComponentLookup;
            [ReadOnly]
            public BufferLookup<CityModifier> __Game_City_CityModifier_RO_BufferLookup;
            [ReadOnly]
            public ComponentLookup<PrefabRef> __Game_Prefabs_PrefabRef_RO_ComponentLookup;
            [ReadOnly]
            public ComponentLookup<SchoolData> __Game_Prefabs_SchoolData_RO_ComponentLookup;
            [ReadOnly]
            public ComponentLookup<Household> __Game_Citizens_Household_RO_ComponentLookup;
            [ReadOnly]
            public BufferLookup<Resources> __Game_Economy_Resources_RO_BufferLookup;
            [ReadOnly]
            public BufferLookup<ServiceFee> __Game_City_ServiceFee_RO_BufferLookup;
            [ReadOnly]
            public ComponentLookup<TouristHousehold> __Game_Citizens_TouristHousehold_RO_ComponentLookup;
            [ReadOnly]
            public ComponentLookup<MovingAway> __Game_Agents_MovingAway_RO_ComponentLookup;
            [ReadOnly]
            public ComponentLookup<SchoolSeekerCooldown> __Game_Citizens_SchoolSeekerCooldown_RO_ComponentLookup;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void __AssignHandles(ref SystemState state)
            {
                this.__Game_Simulation_UpdateFrame_SharedComponentTypeHandle = state.GetSharedComponentTypeHandle<UpdateFrame>();
                this.__Game_Citizens_Citizen_RW_ComponentTypeHandle = state.GetComponentTypeHandle<Citizen>();
                this.__Unity_Entities_Entity_TypeHandle = state.GetEntityTypeHandle();
                this.__Game_Citizens_Worker_RO_ComponentTypeHandle = state.GetComponentTypeHandle<Worker>(true);
                this.__Game_Citizens_HouseholdMember_RO_ComponentLookup = state.GetComponentLookup<HouseholdMember>(true);
                this.__Game_Buildings_PropertyRenter_RO_ComponentLookup = state.GetComponentLookup<PropertyRenter>(true);
                this.__Game_City_CityModifier_RO_BufferLookup = state.GetBufferLookup<CityModifier>(true);
                this.__Game_Prefabs_PrefabRef_RO_ComponentLookup = state.GetComponentLookup<PrefabRef>(true);
                this.__Game_Prefabs_SchoolData_RO_ComponentLookup = state.GetComponentLookup<SchoolData>(true);
                this.__Game_Citizens_Household_RO_ComponentLookup = state.GetComponentLookup<Household>(true);
                this.__Game_Economy_Resources_RO_BufferLookup = state.GetBufferLookup<Resources>(true);
                this.__Game_City_ServiceFee_RO_BufferLookup = state.GetBufferLookup<ServiceFee>(true);
                this.__Game_Citizens_TouristHousehold_RO_ComponentLookup = state.GetComponentLookup<TouristHousehold>(true);
                this.__Game_Agents_MovingAway_RO_ComponentLookup = state.GetComponentLookup<MovingAway>(true);
                this.__Game_Citizens_SchoolSeekerCooldown_RO_ComponentLookup = state.GetComponentLookup<SchoolSeekerCooldown>(true);
            }
        }
    }
}
