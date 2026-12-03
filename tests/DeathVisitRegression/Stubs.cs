using System.Collections;
using Game.Citizens;
using Unity.Collections;
using Unity.Entities;

namespace Colossal.Serialization.Entities
{
    public enum Purpose { LoadGame, NewGame }
    public interface ISerializable
    {
        void Serialize<T>(T writer) where T : IWriter;
        void Deserialize<T>(T reader) where T : IReader;
    }
    public interface IWriter { void Write(Entity value); void Write(uint value); }
    public interface IReader { void Read(out Entity value); void Read(out uint value); }
}
namespace Unity.Collections
{
    public enum Allocator { Temp }
    public struct NativeArray<T> : IEnumerable<T>, IDisposable
    {
        private T[] values;
        public NativeArray(T[] items) { values = items; }
        public int Length => values.Length;
        public T this[int index] => values[index];
        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)values).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void Dispose() { }
    }
    public class NativeQueue<T>
    {
        public readonly Queue<T> Items = new();
        public ParallelWriter AsParallelWriter() => new(this);
        public readonly struct ParallelWriter
        {
            private readonly NativeQueue<T> queue;
            public ParallelWriter(NativeQueue<T> queue) { this.queue = queue; }
            public void Enqueue(T value) => queue.Items.Enqueue(value);
        }
    }
}
namespace Unity.Entities
{
    public interface IComponentData { }
    public record struct Entity(int Index) { public static Entity Null => default; }
    public record struct ComponentType(Type Type, bool Excluded)
    {
        public static ComponentType ReadOnly<T>() => new(typeof(T), false);
        public static ComponentType Exclude<T>() => new(typeof(T), true);
    }
    public class EntityManager
    {
        private int next;
        private readonly Dictionary<Entity, Dictionary<Type, object>> values = new();
        public Entity CreateEntity(params object[] components)
        {
            Entity entity = new(++next); values[entity] = new();
            foreach (var component in components) values[entity][component.GetType()] = component;
            return entity;
        }
        public void SetComponentData<T>(Entity entity, T value) => values[entity][typeof(T)] = value;
        public T GetComponentData<T>(Entity entity) => (T)values[entity][typeof(T)];
        public bool HasComponent<T>(Entity entity) => values.TryGetValue(entity, out var parts) && parts.ContainsKey(typeof(T));
        public void RemoveComponent<T>(Entity entity) => values[entity].Remove(typeof(T));
        public Entity[] Query(ComponentType[] types) => values.Where(pair => types.All(t => pair.Value.ContainsKey(t.Type) != t.Excluded)).Select(pair => pair.Key).ToArray();
    }
    public class EntityQuery
    {
        private readonly EntityManager manager; private readonly ComponentType[] types;
        public EntityQuery(EntityManager manager, ComponentType[] types) { this.manager = manager; this.types = types; }
        public NativeArray<Entity> ToEntityArray(Allocator allocator) => new(manager.Query(types));
    }
    public class EntityCommandBuffer
    {
        private readonly List<Action<EntityManager>> actions = new();
        public ParallelWriter AsParallelWriter() => new(this);
        public void AddComponent<T>(Entity entity, T value) => actions.Add(manager => manager.SetComponentData(entity, value));
        public void RemoveComponent<T>(Entity entity) => actions.Add(manager => manager.RemoveComponent<T>(entity));
        public void Playback(EntityManager manager) { foreach (var action in actions) action(manager); }
        public readonly struct ParallelWriter
        {
            private readonly EntityCommandBuffer buffer;
            public ParallelWriter(EntityCommandBuffer buffer) { this.buffer = buffer; }
            public void AddComponent<T>(int sortKey, Entity entity, T value) => buffer.AddComponent(entity, value);
            public void RemoveComponent<T>(int sortKey, Entity entity) => buffer.RemoveComponent<T>(entity);
        }
    }
}
namespace Game.Common { public struct Deleted : IComponentData { } }
namespace Game.Tools { public struct Temp : IComponentData { } }
namespace Game.Citizens
{
    public struct Citizen : IComponentData { }
    public struct Leisure : IComponentData { public Entity m_TargetAgent; public uint m_LastPossibleFrame; }
    public struct AreaVisitorState : IComponentData { public bool Enabled; public Entity VisitorEntity; }
    public struct VisitorRecord : IComponentData { }
    public struct CurrentVisitState : IComponentData { public bool Enabled; }
    public enum AreaVisitorActionType { Leave }
    public enum AreaVisitorEventReason { Death }
    public enum AreaVisitorEventSource { Leisure }
    public struct AreaVisitorEvent
    {
        public Entity m_Citizen, m_Provider;
        public AreaVisitorActionType m_Action;
        public AreaVisitorEventReason m_Reason;
        public AreaVisitorEventSource m_Source;
        public uint m_LastPossibleFrameAtLeave;
    }
}
namespace Game.Simulation
{
    public struct VisitorLeftEvent { public Entity m_Citizen, m_Building; }
    public sealed class LocationVisitorSystem
    {
        public readonly NativeQueue<VisitorLeftEvent> Queue = new();
        public readonly Dictionary<Entity, List<Entity>> Visitors = new();
        public int Departures;
        public NativeQueue<VisitorLeftEvent>.ParallelWriter GetEventWriter(out Dependency dependencies)
        { dependencies = default; return Queue.AsParallelWriter(); }
        // Native LocationVisitorSystem removes by entity identity without
        // requiring the citizen or CurrentVisit to survive corpse deletion.
        public void Process(Game.World world)
        {
            while (Queue.Items.TryDequeue(out var item))
            {
                if (Visitors.TryGetValue(item.m_Building, out var present) && present.RemoveAll(c => c == item.m_Citizen) > 0)
                    Departures++;
                if (world.EntityManager.HasComponent<CurrentVisitState>(item.m_Citizen))
                    world.EntityManager.SetComponentData(item.m_Citizen, new CurrentVisitState { Enabled = false });
            }
        }
    }
}
namespace Game
{
    public enum GameMode { Game }
    public class World
    {
        public readonly EntityManager EntityManager = new();
        private readonly Dictionary<Type, object> systems = new();
        public T GetOrCreateSystemManaged<T>() where T : class, new()
        {
            if (!systems.TryGetValue(typeof(T), out var system))
            {
                system = new T(); systems[typeof(T)] = system;
                if (system is GameSystemBase gameSystem) gameSystem.Initialize(this);
            }
            return (T)system;
        }
    }
    public class GameSystemBase
    {
        public World World; public EntityManager EntityManager => World.EntityManager;
        private EntityQuery required;
        public void Initialize(World world) { World = world; OnCreate(); }
        public void Tick() { if (required == null || required.ToEntityArray(Allocator.Temp).Length > 0) OnUpdate(); }
        public void Loaded() => OnGameLoadingComplete(Colossal.Serialization.Entities.Purpose.LoadGame, GameMode.Game);
        protected EntityQuery GetEntityQuery(params ComponentType[] types) => new(EntityManager, types);
        protected void RequireForUpdate(EntityQuery query) => required = query;
        protected virtual void OnCreate() { }
        protected virtual void OnUpdate() { }
        protected virtual void OnGameLoadingComplete(Colossal.Serialization.Entities.Purpose purpose, GameMode mode) { }
    }
    public class EndFrameBarrier
    {
        private readonly List<EntityCommandBuffer> commands = new();
        public EntityCommandBuffer CreateCommandBuffer() { var value = new EntityCommandBuffer(); commands.Add(value); return value; }
        public void Playback(EntityManager manager) { foreach (var command in commands) command.Playback(manager); commands.Clear(); }
    }
}
namespace Game.Simulation
{
    public struct Dependency { public void Complete() { } }
    public class AreaVisitorEventSystem
    {
        public bool Enabled = true;
        public NativeQueue<AreaVisitorEvent> Queue = new();
        public readonly List<AreaVisitorEvent> Processed = new();
        public NativeQueue<AreaVisitorEvent>.ParallelWriter GetEventWriter(out Dependency dependency)
        { dependency = default; return Queue.AsParallelWriter(); }

        // Contract from installed AreaVisitorEventSystem.Execute: leave only
        // disables/deletes visitor state when the citizen is not Deleted.
        public void Process(Game.World world)
        {
            if (!Enabled) return;
            var commands = world.GetOrCreateSystemManaged<Game.EndFrameBarrier>().CreateCommandBuffer();
            var seen = new HashSet<Entity>();
            while (Queue.Items.TryDequeue(out var item))
            {
                if (!seen.Add(item.m_Citizen)) continue;
                Processed.Add(item);
                if (!world.EntityManager.HasComponent<Game.Common.Deleted>(item.m_Citizen) && world.EntityManager.HasComponent<AreaVisitorState>(item.m_Citizen))
                {
                    var state = world.EntityManager.GetComponentData<AreaVisitorState>(item.m_Citizen);
                    if (state.Enabled)
                    {
                        if (state.VisitorEntity != Entity.Null) commands.AddComponent(state.VisitorEntity, new Game.Common.Deleted());
                        commands.AddComponent(item.m_Citizen, new AreaVisitorState { Enabled = false, VisitorEntity = Entity.Null });
                    }
                }
            }
        }
    }
}
