using Content.Server.NPC.HTN;
using Content.Shared.CCVar;
using Content.Shared._NC.Mountable;
using Content.Shared._NC.Mountable.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC;
using Robust.Shared.Configuration;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;

namespace Content.Server._Misfits.NPC;

/// <summary>Tracks the simulation state to restore when an NPC or its anatomy resumes.</summary>
[RegisterComponent]
public sealed partial class DormantNpcBodyComponent : Component
{
    // CanCollide is saved by physics. Keep the original state across map saves too.
    [DataField]
    public bool RestoreCollision;
    [DataField]
    public bool RestoreAwake;
}

public sealed class NpcDormancySystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedBodySystem _body = default!;
    [Dependency] private readonly MetaDataSystem _metadata = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;

    private readonly HashSet<EntityUid> _restorePause = new();
    private readonly HashSet<EntityUid> _suspendPhysics = new();
    public bool AiEnabled { get; private set; } = true;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, CCVars.NPCEnabled, OnAiEnabledChanged, true);
        SubscribeLocalEvent<CollisionChangeEvent>(OnCollisionChanged);
        SubscribeLocalEvent<PhysicsUpdateBeforeSolveEvent>(BeforePhysicsSolve);
        SubscribeLocalEvent<HTNComponent, StrappedEvent>(OnStrapped, after: [typeof(SharedMountSystem)]);
        SubscribeLocalEvent<HTNComponent, UnstrappedEvent>(OnUnstrapped, after: [typeof(SharedMountSystem)]);
        SubscribeLocalEvent<DormantNpcBodyComponent, EntityUnpausedEvent>(OnDormantUnpaused);
        SubscribeLocalEvent<DormantNpcBodyComponent, ComponentStartup>(OnDormantStartup);
        SubscribeLocalEvent<ActiveNPCComponent, ComponentStartup>(OnAiStarted);
        SubscribeLocalEvent<ActiveNPCComponent, ComponentShutdown>(OnAiStopped);
        SubscribeLocalEvent<DormantNpcBodyComponent, BodyPartAddedEvent>(OnPartAdded);
        SubscribeLocalEvent<DormantNpcBodyComponent, BodyPartRemovedEvent>(OnPartRemoved);
        SubscribeLocalEvent<OrganComponent, OrganAddedToBodyEvent>(OnOrganAdded);
        SubscribeLocalEvent<OrganComponent, OrganRemovedFromBodyEvent>(OnOrganRemoved);
    }

    public bool IsControlled(EntityUid uid)
    {
        return HasComp<ActorComponent>(uid) ||
               TryComp<MountableComponent>(uid, out var mount) &&
               mount.Rider != null && mount.RiderControlsMovement;
    }

    private void OnAiEnabledChanged(bool enabled)
    {
        if (AiEnabled == enabled)
            return;
        AiEnabled = enabled;
        var query = AllEntityQuery<HTNComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out _, out var mob))
            RefreshLivingMob(uid, mob);
    }

    public void RefreshLivingMob(EntityUid uid, MobStateComponent? mob = null)
    {
        if (!Resolve(uid, ref mob, false) || mob.CurrentState != MobState.Alive || TerminatingOrDeleted(uid))
            return;
        SetBodyDormant(uid, !IsControlled(uid) && (!AiEnabled || !HasComp<ActiveNPCComponent>(uid)));
    }

    public void SetBodyDormant(EntityUid uid, bool dormant)
    {
        if (HasComp<DormantNpcBodyComponent>(uid) == dormant)
            return;

        SetMemberDormant(uid, dormant);
        if (TryComp<BodyComponent>(uid, out var body) && body.RootContainer?.ContainedEntity is {} root &&
            TryComp<BodyPartComponent>(root, out var part))
            SetLimbDormant((root, part), dormant);
    }

    private void SetMemberDormant(EntityUid uid, bool dormant)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (dormant)
        {
            var pause = EnsureComp<DormantNpcBodyComponent>(uid);
            _metadata.SetEntityPaused(uid, true);
            SuspendPhysics(uid, pause);
        }
        else if (TryComp<DormantNpcBodyComponent>(uid, out var pause))
        {
            RemComp<DormantNpcBodyComponent>(uid);
            _restorePause.Remove(uid);
            _suspendPhysics.Remove(uid);
            if (Transform(uid).MapUid is not {} map || !_maps.IsPaused(map))
                _metadata.SetEntityPaused(uid, false);
            if (pause.RestoreCollision && TryComp<PhysicsComponent>(uid, out var body) &&
                _physics.SetCanCollide(uid, true, body: body) && pause.RestoreAwake)
                _physics.SetAwake((uid, body), true);
        }
    }

    private void SuspendPhysics(EntityUid uid, DormantNpcBodyComponent pause)
    {
        if (!TryComp<PhysicsComponent>(uid, out var body) || !body.CanCollide)
            return;
        pause.RestoreCollision = true;
        pause.RestoreAwake |= body.Awake;
        _physics.SetCanCollide(uid, false, body: body);
    }

    private void OnCollisionChanged(ref CollisionChangeEvent ev)
    {
        // Fixtures and container moves can re-enable a body independently of its AI.
        // Let the broadphase finish processing this event before disabling the body again.
        if (ev.CanCollide && HasComp<DormantNpcBodyComponent>(ev.BodyUid))
            _suspendPhysics.Add(ev.BodyUid);
    }

    private void OnDormantUnpaused(Entity<DormantNpcBodyComponent> ent, ref EntityUnpausedEvent args)
    {
        // Map unpause and map transfers reset entity pauses. Let all timer handlers finish
        // offsetting their clocks before reapplying the proximity pause.
        _restorePause.Add(ent);
    }

    private void OnDormantStartup(Entity<DormantNpcBodyComponent> ent, ref ComponentStartup args)
    {
        _restorePause.Add(ent);
        _suspendPhysics.Add(ent);
    }

    private void BeforePhysicsSolve(ref PhysicsUpdateBeforeSolveEvent args)
    {
        if (_suspendPhysics.Count == 0)
            return;
        foreach (var uid in _suspendPhysics)
        {
            if (TryComp<DormantNpcBodyComponent>(uid, out var pause))
                SuspendPhysics(uid, pause);
        }
        _suspendPhysics.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        foreach (var uid in _restorePause)
        {
            if (HasComp<DormantNpcBodyComponent>(uid) && !TerminatingOrDeleted(uid))
                _metadata.SetEntityPaused(uid, true);
        }
        _restorePause.Clear();
    }

    private void OnAiStarted(Entity<ActiveNPCComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<HTNComponent>(ent, out var htn))
            htn.CanWakeByProximity = false;
        RefreshLivingMob(ent);
    }

    private void OnStrapped(Entity<HTNComponent> ent, ref StrappedEvent args) => RefreshLivingMob(ent);
    private void OnUnstrapped(Entity<HTNComponent> ent, ref UnstrappedEvent args) => RefreshLivingMob(ent);

    private void OnAiStopped(Entity<ActiveNPCComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && HasComp<HTNComponent>(ent) &&
            TryComp<MobStateComponent>(ent, out var mob) && mob.CurrentState == MobState.Alive &&
            !IsControlled(ent))
            SetBodyDormant(ent, true);
    }

    private void OnPartAdded(Entity<DormantNpcBodyComponent> ent, ref BodyPartAddedEvent args)
        => SetLimbDormant(args.Part, true);

    private void OnPartRemoved(Entity<DormantNpcBodyComponent> ent, ref BodyPartRemovedEvent args)
        => SetLimbDormant(args.Part, false);

    private void SetLimbDormant(Entity<BodyPartComponent> limb, bool dormant)
    {
        foreach (var (id, part) in _body.GetBodyPartChildren(limb, limb.Comp))
        {
            SetMemberDormant(id, dormant);
            foreach (var (organ, _) in _body.GetPartOrgans(id, part))
                SetMemberDormant(organ, dormant);
        }
    }

    private void OnOrganAdded(Entity<OrganComponent> ent, ref OrganAddedToBodyEvent args)
    {
        if (HasComp<DormantNpcBodyComponent>(args.Body))
            SetMemberDormant(ent, true);
    }

    private void OnOrganRemoved(Entity<OrganComponent> ent, ref OrganRemovedFromBodyEvent args)
        => SetMemberDormant(ent, false);
}
