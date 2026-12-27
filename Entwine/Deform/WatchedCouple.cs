namespace Entwine.Deform;

/// <summary> Two pairs near who are in a round with each other, as each of them says it of themself: for putting their two looping animations in step on this screen.
/// One is the earlier of the two in the game's table. </summary>
/// <param name="OneInStep"> The first one's own word: Sync keeps their animation in step on their screen. </param>
/// <param name="TwoInStep"> The same from the second one. </param>
/// <param name="Calm"> Neither round is at its climax. </param>
internal readonly record struct WatchedCouple(SceneMember One, SceneMember Two, bool OneInStep, bool TwoInStep, bool Calm);
