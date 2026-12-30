namespace SWLOR.Game.Server.Native;

/// <summary>What an animation in a creature's action queue was queued with, in the engine's own numbers.</summary>
public readonly record struct QueuedAnimation(int Animation, int Speed, int Duration);
