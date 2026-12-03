using Colossal.Serialization.Entities;
using Game;
using Game.Citizens;
using Game.Common;
using Game.Simulation;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;

namespace RealLife.Systems
{
    // Saves can occur between the death pass and the next visitor-event pass.
    // Retain enough data to replay the unsaved queue notification after loading.
    public struct RealLifePendingCorpseVanish : IComponentData, ISerializable
    {
        public Entity Provider;
        public uint LastPossibleFrame;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(Provider);
            writer.Write(LastPossibleFrame);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out Provider);
            reader.Read(out LastPossibleFrame);
        }

        internal AreaVisitorEvent CreateLeaveEvent(Entity citizen) => new AreaVisitorEvent
        {
            m_Citizen = citizen,
            m_Provider = Provider,
            m_Action = AreaVisitorActionType.Leave,
            m_Reason = AreaVisitorEventReason.Death,
            m_Source = AreaVisitorEventSource.Leisure,
            m_LastPossibleFrameAtLeave = LastPossibleFrame
        };
    }

    internal static class RealLifeDeathVisitCleanup
    {
        // CurrentVisit is independent of Leisure: social visits deliberately
        // relinquish Leisure while retaining real venue occupancy. The native
        // consumer removes by citizen identity even after a corpse is deleted.
        internal static bool NotifyLocationDeparture(Entity citizen, Entity building, bool visiting,
            NativeQueue<VisitorLeftEvent>.ParallelWriter events)
        {
            if (!visiting || citizen == Entity.Null || building == Entity.Null) return false;
            events.Enqueue(new VisitorLeftEvent { m_Citizen = citizen, m_Building = building });
            return true;
        }

        internal static void CompleteDeath(Entity citizen, int sortKey, bool vanish,
            bool hasLeisure, Leisure leisure, EntityCommandBuffer.ParallelWriter commands,
            NativeQueue<AreaVisitorEvent>.ParallelWriter events)
        {
            if (hasLeisure)
            {
                var pending = new RealLifePendingCorpseVanish
                {
                    Provider = leisure.m_TargetAgent,
                    LastPossibleFrame = leisure.m_LastPossibleFrame
                };
                commands.RemoveComponent<Leisure>(sortKey, citizen);
                events.Enqueue(pending.CreateLeaveEvent(citizen));
                if (vanish)
                    commands.AddComponent(sortKey, citizen, pending);
            }
            else if (vanish)
            {
                commands.AddComponent(sortKey, citizen, default(Deleted));
            }
        }
    }

    // Registered after AreaVisitorEventSystem. The pending marker becomes
    // visible at the death frame's EndFrameBarrier. On the next simulation
    // pass vanilla stages visitor cleanup before this system stages deletion.
    public partial class RealLifeCorpseVanishSystem : GameSystemBase
    {
        private EntityQuery m_Pending;
        private AreaVisitorEventSystem m_VisitorEvents;
        private EndFrameBarrier m_EndFrameBarrier;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Pending = GetEntityQuery(ComponentType.ReadOnly<RealLifePendingCorpseVanish>(),
                ComponentType.ReadOnly<Citizen>(), ComponentType.Exclude<Deleted>(),
                ComponentType.Exclude<Temp>());
            m_VisitorEvents = World.GetOrCreateSystemManaged<AreaVisitorEventSystem>();
            m_EndFrameBarrier = World.GetOrCreateSystemManaged<EndFrameBarrier>();
            RequireForUpdate(m_Pending);
        }

        protected override void OnGameLoadingComplete(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            using (var citizens = m_Pending.ToEntityArray(Allocator.Temp))
            {
                if (citizens.Length == 0) return;
                var events = m_VisitorEvents.GetEventWriter(out var dependency);
                dependency.Complete();
                foreach (Entity citizen in citizens)
                    events.Enqueue(EntityManager.GetComponentData<RealLifePendingCorpseVanish>(citizen).CreateLeaveEvent(citizen));
            }
        }

        protected override void OnUpdate()
        {
            // A disabled consumer cannot finish the required visitor cleanup.
            if (!m_VisitorEvents.Enabled) return;
            using (var citizens = m_Pending.ToEntityArray(Allocator.Temp))
            {
                if (citizens.Length == 0) return;
                var commands = m_EndFrameBarrier.CreateCommandBuffer();
                foreach (Entity citizen in citizens)
                {
                    commands.AddComponent(citizen, default(Deleted));
                    commands.RemoveComponent<RealLifePendingCorpseVanish>(citizen);
                }
            }
        }
    }
}
