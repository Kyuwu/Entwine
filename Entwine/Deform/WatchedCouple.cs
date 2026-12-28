namespace Entwine.Deform;

/// <summary> Two pairs near who are in a round with each other, by both their words, for keeping their two animations in step here. "One" comes first in the game's table.
/// "OneInStep" and "TwoInStep": Sync is on at theirs. "Calm": neither is at a climax. </summary>
internal readonly record struct WatchedCouple(SceneMember One, SceneMember Two, bool OneInStep, bool TwoInStep, bool Calm);
