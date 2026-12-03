using Colossal.Serialization.Entities;
using Game;
using Game.Citizens;
using Game.Common;
using Game.Simulation;
using RealLife.Systems;
using Unity.Entities;

int checks = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
var world = new World(); var em = world.EntityManager;
var events = world.GetOrCreateSystemManaged<AreaVisitorEventSystem>();
var barrier = world.GetOrCreateSystemManaged<EndFrameBarrier>();
var vanish = world.GetOrCreateSystemManaged<RealLifeCorpseVanishSystem>();
Entity provider = em.CreateEntity();
(Entity citizen, Entity visitor) Visitor()
{
    Entity visitor = em.CreateEntity(new VisitorRecord());
    Entity citizen = em.CreateEntity(new Citizen(), new Leisure { m_TargetAgent = provider, m_LastPossibleFrame = 12345 },
        new AreaVisitorState { Enabled = true, VisitorEntity = visitor });
    return (citizen, visitor);
}
void Die(Entity citizen, bool disappear, bool hasLeisure = true)
{
    var leisure = hasLeisure ? em.GetComponentData<Leisure>(citizen) : default;
    RealLifeDeathVisitCleanup.CompleteDeath(citizen, 0, disappear, hasLeisure, leisure,
        barrier.CreateCommandBuffer().AsParallelWriter(), events.GetEventWriter(out _));
}

// Model actual ordering: native event pass, vanish pass, late death, EndFrame.
var first = Visitor();
events.Process(world); vanish.Tick(); Die(first.citizen, true);
Check(events.Queue.Items.Count == 1, "A leisure death emits one leave notification");
var leave = events.Queue.Items.Peek();
Check(leave.m_Citizen == first.citizen && leave.m_Provider == provider && leave.m_LastPossibleFrameAtLeave == 12345,
    "Leave event preserves citizen, provider and leisure deadline");
Check(leave.m_Action == AreaVisitorActionType.Leave && leave.m_Reason == AreaVisitorEventReason.Death && leave.m_Source == AreaVisitorEventSource.Leisure,
    "Leave event uses native action, reason and source");
Check(!em.HasComponent<RealLifePendingCorpseVanish>(first.citizen) && em.HasComponent<Leisure>(first.citizen), "Death structural writes wait for barrier playback");
barrier.Playback(em);
Check(em.HasComponent<RealLifePendingCorpseVanish>(first.citizen) && !em.HasComponent<Deleted>(first.citizen), "Leisure corpse remains available for next native leave pass");
Check(!em.HasComponent<Leisure>(first.citizen), "Dead citizen stops its leisure search at barrier");
events.Process(world); vanish.Tick();
Check(!em.HasComponent<Deleted>(first.citizen), "Vanish deletion waits until native event cleanup has been staged");
barrier.Playback(em);
Check(!em.GetComponentData<AreaVisitorState>(first.citizen).Enabled, "Native event consumer disables citizen's area visitor");
Check(em.HasComponent<Deleted>(first.visitor), "Native event consumer deletes standalone visitor entity before corpse disappears");
Check(em.HasComponent<Deleted>(first.citizen) && !em.HasComponent<RealLifePendingCorpseVanish>(first.citizen), "Corpse vanishes after visitor cleanup and marker is removed");

var ordinary = Visitor(); Die(ordinary.citizen, false); barrier.Playback(em);
Check(events.Queue.Items.Count == 1 && !em.HasComponent<RealLifePendingCorpseVanish>(ordinary.citizen), "Ordinary leisure death notifies once without vanish marker");
events.Process(world); vanish.Tick(); barrier.Playback(em);
Check(!em.HasComponent<Deleted>(ordinary.citizen) && em.HasComponent<Deleted>(ordinary.visitor), "Ordinary corpse remains while visitor entity is cleaned");

var nonLeisure = em.CreateEntity(new Citizen()); Die(nonLeisure, true, false); barrier.Playback(em);
Check(em.HasComponent<Deleted>(nonLeisure) && events.Queue.Items.Count == 0, "Non-leisure corpse vanish stays immediate and emits no fabricated leave");
var nonVanishing = em.CreateEntity(new Citizen()); Die(nonVanishing, false, false); barrier.Playback(em);
Check(!em.HasComponent<Deleted>(nonVanishing) && !em.HasComponent<RealLifePendingCorpseVanish>(nonVanishing), "Ordinary non-leisure death creates no vanish state");

var held = Visitor(); Die(held.citizen, true); barrier.Playback(em);
events.Enabled = false; events.Process(world); vanish.Tick(); barrier.Playback(em);
Check(em.HasComponent<RealLifePendingCorpseVanish>(held.citizen) && !em.HasComponent<Deleted>(held.citizen), "Disabled event consumer cannot delete pending visitor corpse prematurely");
events.Enabled = true; events.Process(world); vanish.Tick(); barrier.Playback(em);
Check(em.HasComponent<Deleted>(held.citizen) && em.HasComponent<Deleted>(held.visitor), "Re-enabled event consumer finishes cleanup before disappearance");

// Save between death and the next event pass, then rebuild the world with no queue.
var saved = Visitor(); Die(saved.citizen, true); barrier.Playback(em);
var archive = new Archive(); em.GetComponentData<RealLifePendingCorpseVanish>(saved.citizen).Serialize(archive);
var restored = new RealLifePendingCorpseVanish(); restored.Deserialize(archive);
Check(restored.Provider == provider && restored.LastPossibleFrame == 12345, "Pending marker serializes provider and deadline");
var loadedWorld = new World(); var loadedManager = loadedWorld.EntityManager;
var loadedEvents = loadedWorld.GetOrCreateSystemManaged<AreaVisitorEventSystem>();
var loadedBarrier = loadedWorld.GetOrCreateSystemManaged<EndFrameBarrier>();
var loadedVanish = loadedWorld.GetOrCreateSystemManaged<RealLifeCorpseVanishSystem>();
Entity loadedVisitor = loadedManager.CreateEntity(new VisitorRecord());
Entity loadedCitizen = loadedManager.CreateEntity(new Citizen(), restored, new AreaVisitorState { Enabled = true, VisitorEntity = loadedVisitor });
Check(loadedEvents.Queue.Items.Count == 0, "Load begins with no serialized native event queue");
loadedVanish.Loaded();
Check(loadedEvents.Queue.Items.Count == 1 && loadedEvents.Queue.Items.Peek().m_Citizen == loadedCitizen, "Load hook replays pending death leave for remapped citizen");
Check(loadedEvents.Queue.Items.Peek().m_Provider == provider && loadedEvents.Queue.Items.Peek().m_LastPossibleFrameAtLeave == 12345, "Load replay keeps serialized provider and deadline");
loadedEvents.Process(loadedWorld); loadedVanish.Tick(); loadedBarrier.Playback(loadedManager);
Check(loadedManager.HasComponent<Deleted>(loadedCitizen) && loadedManager.HasComponent<Deleted>(loadedVisitor) && !loadedManager.GetComponentData<AreaVisitorState>(loadedCitizen).Enabled,
    "Loaded pending corpse clears visitor state before deletion");

var temp = loadedManager.CreateEntity(new Citizen(), restored, new Game.Tools.Temp());
var alreadyDeleted = loadedManager.CreateEntity(new Citizen(), restored, new Deleted());
var noCitizen = loadedManager.CreateEntity(restored);
loadedVanish.Loaded(); loadedEvents.Process(loadedWorld); loadedVanish.Tick(); loadedBarrier.Playback(loadedManager);
Check(!loadedManager.HasComponent<Deleted>(temp), "Preview citizen marker excluded");
Check(loadedManager.HasComponent<RealLifePendingCorpseVanish>(alreadyDeleted), "Already deleted marker excluded");
Check(!loadedManager.HasComponent<Deleted>(noCitizen), "Non-citizen marker excluded");
// A social visit has CurrentVisit but no Leisure. Immediate corpse deletion
// must not strand that citizen in its venue's real visitor buffer.
var locations = world.GetOrCreateSystemManaged<LocationVisitorSystem>();
Entity socialVenue = em.CreateEntity();
Entity unrelatedVisitor = em.CreateEntity(new Citizen());
Entity socialVisitor = em.CreateEntity(new Citizen(), new CurrentVisitState { Enabled = true });
locations.Visitors[socialVenue] = new List<Entity> { socialVisitor, unrelatedVisitor };
Check(RealLifeDeathVisitCleanup.NotifyLocationDeparture(socialVisitor, socialVenue, true, locations.GetEventWriter(out _)),
    "A CurrentVisit death notifies location departure independently of Leisure");
Check(locations.Queue.Items.Peek().m_Citizen == socialVisitor && locations.Queue.Items.Peek().m_Building == socialVenue,
    "Death location departure uses actual citizen and current building");
Die(socialVisitor, true, false); barrier.Playback(em);
Check(em.HasComponent<Deleted>(socialVisitor) && !em.HasComponent<RealLifePendingCorpseVanish>(socialVisitor),
    "A social-only corpse keeps the existing immediate-vanish path");
locations.Process(world);
Check(locations.Visitors[socialVenue].Count == 1 && locations.Visitors[socialVenue][0] == unrelatedVisitor,
    "Native location-consumer contract clears vanished social visitor without removing other guests");
Check(!em.GetComponentData<CurrentVisitState>(socialVisitor).Enabled,
    "Surviving CurrentVisit state is disabled by location cleanup");
int locationDepartures = locations.Departures;
RealLifeDeathVisitCleanup.NotifyLocationDeparture(socialVisitor, socialVenue, true, locations.GetEventWriter(out _));
locations.Process(world);
Check(locations.Departures == locationDepartures && locations.Visitors[socialVenue].Count == 1,
    "Repeated native health/death notifications cannot double-count a location departure");
Entity ordinarySocial = em.CreateEntity(new Citizen(), new CurrentVisitState { Enabled = true });
locations.Visitors[socialVenue].Add(ordinarySocial);
RealLifeDeathVisitCleanup.NotifyLocationDeparture(ordinarySocial, socialVenue, true, locations.GetEventWriter(out _));
Die(ordinarySocial, false, false); barrier.Playback(em); locations.Process(world);
Check(!em.HasComponent<Deleted>(ordinarySocial) && !locations.Visitors[socialVenue].Contains(ordinarySocial),
    "Nonvanishing social death also releases venue occupancy");
Check(!RealLifeDeathVisitCleanup.NotifyLocationDeparture(unrelatedVisitor, socialVenue, false, locations.GetEventWriter(out _)) &&
    locations.Queue.Items.Count == 0, "Disabled or absent CurrentVisit cannot fabricate a departure");
Check(!RealLifeDeathVisitCleanup.NotifyLocationDeparture(unrelatedVisitor, Entity.Null, true, locations.GetEventWriter(out _)) &&
    !RealLifeDeathVisitCleanup.NotifyLocationDeparture(Entity.Null, socialVenue, true, locations.GetEventWriter(out _)),
    "Missing citizen/building data cannot fabricate a location departure");
Console.WriteLine($"PASS: {checks} death/visitor regression checks (production cleanup and vanish system with engine contract doubles).");

sealed class Archive : IWriter, IReader
{
    private readonly Queue<object> values = new();
    public void Write(Entity value) => values.Enqueue(value);
    public void Write(uint value) => values.Enqueue(value);
    public void Read(out Entity value) => value = (Entity)values.Dequeue();
    public void Read(out uint value) => value = (uint)values.Dequeue();
}
