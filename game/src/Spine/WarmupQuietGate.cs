using System;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// Brackets the pipeline warm-up's hidden view (<see cref="PipelineWarmup"/>) in the frame's processing order: the first child of its
/// viewport opens <see cref="AudioService.Quiet"/> and the last child closes it, so everything the hidden view and its children do in
/// <c>_Process</c> / <c>_PhysicsProcess</c> (sounds, music, broadcast-host calls) is silenced, while the lobby around it is not.
/// Nodes are processed by priority, then in tree order; the hidden view's nodes run at the default priority between the two gates.
/// </summary>
public partial class WarmupQuietGate : Node
{
    /// <summary>True for the gate that opens the quiet scope, false for the one that closes it.</summary>
    public bool Open { get; init; }

    private static IDisposable? _scope, _physicsScope;

    public override void _Process(double delta)
    {
        if (Open) { _scope?.Dispose(); _scope = AudioService.Quiet(); }
        else { _scope?.Dispose(); _scope = null; }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Open) { _physicsScope?.Dispose(); _physicsScope = AudioService.Quiet(); }
        else { _physicsScope?.Dispose(); _physicsScope = null; }
    }

    /// <summary>Closes a scope left open (a gate freed between the two calls).</summary>
    public static void Reset()
    {
        _scope?.Dispose(); _scope = null;
        _physicsScope?.Dispose(); _physicsScope = null;
    }
}
