using System;

namespace Entwine.Cum;

/// <summary> What an opening does with what it holds. </summary>
internal enum HeldIs : byte
{
    Empty = 0,

    /// <summary> Somebody or a plug keeps it in. </summary>
    Held = 1,

    /// <summary> Nothing keeps it in any more: it runs out slowly. </summary>
    Drips = 2,

    /// <summary> Push out was pressed: it is empty in a few seconds. </summary>
    Pushed = 3,

    /// <summary> A body that takes no part in anything for adults is near: all stands still. </summary>
    Waits = 4,
}

/// <summary> What one opening holds. "Loads" is an amount: 1 is what one climax gives at the usual Amount. "Left" is how long until it is empty, in seconds; 0 while it stays. </summary>
internal readonly record struct HeldNow(HeldIs Is, float Loads, bool Plug, float Left);

/// <summary> One opening as its owner says it to pairs. "Began" is what there was when a push began, and "For" how long ago that is, in seconds. </summary>
internal readonly record struct HeldPart(HeldIs Is, float Loads, bool Plug, float Began, float For);

/// <summary> What a body holds, as its owner says it to pairs. "Speed" is a place in <see cref="CumHeld.DripFor"/>. </summary>
internal readonly record struct HeldSaid(HeldPart Vagina, HeldPart Anus, int Speed)
{
    public bool Nothing => Vagina is { Loads: <= 0f, Plug: false } && Anus is { Loads: <= 0f, Plug: false };
}

/// <summary> Counts what the vagina and anus of a body hold: it stays while somebody or a plug is in, runs out slowly after, and leaves within seconds on Push out.
/// Only numbers; the belly, the openings and the fill in them go by these (LinkEngine.SayHolds, CumSim.Brim). </summary>
internal sealed class CumHeld
{
    /// <summary> The openings counted: 0 vagina, 1 anus. A mouth swallows, so it holds nothing. </summary>
    public const int Openings = 2;

    /// <summary> The most one opening holds, in loads. </summary>
    public const float Room = 5f;

    /// <summary> With nothing in for this long they count as out, so a stroke that goes all the way out costs nothing. Whoever is in for this long takes a plug out. </summary>
    public const float OutAfter = 1f;

    /// <summary> This much leaves at once when it begins to run out, once after each climax. </summary>
    public const float AtOnce = 0.4f;

    /// <summary> How long one load takes to run out, in seconds, by the setting Drips out. </summary>
    public static readonly float[] DripFor = [45f, 90f, 180f];
    public static readonly string[] DripLabels = ["Quickly", "Usual", "Slowly"];
    public const int UsualSpeed = 1;

    /// <summary> How long Push out takes, in seconds: this, and so much more for each load, up to the most. </summary>
    public const float PushLeast = 3f, PushEach = 1.5f, PushMost = 10f;

    /// <summary> What a pair said is forgotten when nothing new is heard for this long, in seconds. </summary>
    public const float ForgetAfter = 120f;

    /// <summary> Less than this is empty. </summary>
    private const float Least = 0.01f;

    /// <summary> The strengths of a climax's pulses added up: so much is one load. </summary>
    private static readonly float Whole = SumOf(Deform.Climax.PulseStrengths);

    /// <summary> Whose it is, for the last few who gave: each a share of the whole, so it stays right as it runs out. </summary>
    [System.Runtime.CompilerServices.InlineArray(MostGivers)]
    private struct Givers
    {
        private (ulong Giver, float Share) first;
    }

    private const int MostGivers = 4;

    private struct Kept
    {
        public bool On;
        public ulong Body, Giver;
        public int Opening, Speed, LastPulse, Version;
        public HeldIs Is;

        /// <summary> What is in there; and how much of it is a floating friend's, which pairs do not see and hear nothing of. </summary>
        public float Loads, Friends;
        public Givers From;

        /// <summary> What still leaves at once as it begins to run out. </summary>
        public float Due;

        /// <summary> The plug is in; and it has been in with nobody else there, so whoever goes in now takes it out. </summary>
        public bool Plug, Alone;

        /// <summary> How long somebody has been in, and how long nobody has, in seconds. </summary>
        public float InFor, OutFor;
        public bool Pushing, Waiting;

        /// <summary> The opening is switched off: what it holds stands still and counts for nothing until it is on again. </summary>
        public bool Off;
        public float Began, PushedFor;

        /// <summary> It is a pair's and goes by their word alone; how long ago the last one was, or the body was last here, in seconds. </summary>
        public bool Told;
        public float Since;
    }

    private readonly Kept[] kept = new Kept[CumSim.MostBodies * Openings];

    private static float SumOf(float[] strengths)
    {
        var sum = 0f;
        foreach (var strength in strengths)
            sum += strength;
        return sum;
    }

    // ---- what happens to it -------------------------------------------------------------------------------------------------------------------------------

    /// <summary> One pulse of a climax inside. "Much" is the giver's amount against the usual one; "friend": it is a floating friend's. </summary>
    public void Add(ulong body, int opening, float strength, float much, int pulse, ulong giver, bool friend = false)
    {
        if (Find(body, opening, true) is not (>= 0 and var at) || kept[at].Told)
            return;

        ref var k = ref kept[at];
        var more = float.IsFinite(strength) && float.IsFinite(much) ? Math.Clamp(strength, 0f, 1f) * Math.Clamp(much, 0f, 3f) / Whole : 0f;
        more = MathF.Min(more, Room - k.Loads);

        // The pulses of a climax are counted up: one that is not higher than the last is of a new climax.
        if (pulse <= k.LastPulse || giver != k.Giver)
            k.Due = AtOnce;
        (k.LastPulse, k.Giver) = (pulse, giver);
        Gave(ref k, giver, more);
        k.Loads += more;
        k.Friends += friend ? more : 0f;
        k.OutFor = 0f;

        // The first pulse is news as it begins to hold, and the last one for how much it became.
        if (pulse == Deform.Climax.Pulses)
            k.Version++;
    }

    /// <summary> Counts who this much is from, before it is added. With more givers than there is room for, whoever gave the least is no longer told apart. </summary>
    private static void Gave(ref Kept k, ulong giver, float more)
    {
        var whole = k.Loads + more;
        if (!(more > 0f) || !(whole > 0f))
            return;

        var at = 0;
        for (var g = 0; g < MostGivers; g++)
        {
            k.From[g].Share *= k.Loads / whole;
            if (k.From[at].Giver != giver && (k.From[g].Giver == giver || k.From[g].Share < k.From[at].Share))
                at = g;
        }

        k.From[at] = (giver, (k.From[at].Giver == giver ? k.From[at].Share : 0f) + more / whole);
    }

    /// <summary> What came from this one is gone, and the rest stays: the user does not let theirs be inside any more. True when there was any. A pair's own amount stays as they say it. </summary>
    public bool TakeBack(ulong body, ulong giver)
    {
        var any = false;
        for (var o = 0; o < Openings; o++)
        {
            if (Find(body, o, false) is not (>= 0 and var at) || kept[at].Told)
                continue;

            ref var k = ref kept[at];
            for (var g = 0; g < MostGivers; g++)
            {
                if (k.From[g].Giver != giver || !(k.From[g].Share > 0f))
                    continue;

                var left = Math.Clamp(1f - k.From[g].Share, 0f, 1f);
                k.From[g] = default;
                (k.Began, k.Giver, any) = (k.Began * left, k.Giver == giver ? 0 : k.Giver, true);
                k.Loads = MathF.Max(k.Loads * left, k.Friends);
                for (var other = 0; other < MostGivers && left > 0f; other++)
                    k.From[other].Share = MathF.Min(k.From[other].Share / left, 1f);
                k.Version++;
                if (k.Loads < Least)
                    Pour(ref k);
                break;
            }
        }

        return any;
    }

    /// <summary> Puts the plug in or takes it out. While somebody is in it waits, and keeps it in once they are out. </summary>
    public void Plug(ulong body, int opening, bool on)
    {
        if (Find(body, opening, on) is not (>= 0 and var at) || kept[at].Told || kept[at].Plug == on)
            return;

        ref var k = ref kept[at];
        (k.Plug, k.Alone) = (on, false);
        k.Version++;
    }

    /// <summary> Lets out what both openings hold, but for one with somebody in it. A plug comes out with it. False when there was nothing to let out. </summary>
    public bool Push(ulong body)
    {
        var any = false;
        for (var o = 0; o < Openings; o++)
        {
            if (Find(body, o, false) is not (>= 0 and var at) || !MayPush(kept[at]))
                continue;

            ref var k = ref kept[at];
            (k.Plug, k.Alone, k.Pushing, k.Began, k.PushedFor, k.Due) = (false, false, true, k.Loads, 0f, 0f);
            k.Version++;
            any = true;
        }

        return any;
    }

    public bool MayPush(ulong body)
    {
        for (var o = 0; o < Openings; o++)
        {
            if (Find(body, o, false) is >= 0 and var at && MayPush(kept[at]))
                return true;
        }

        return false;
    }

    private static bool MayPush(in Kept k) => k is { Told: false, Off: false, Waiting: false, Pushing: false, Loads: >= Least } && !Somebody(k);

    /// <summary> Somebody is in, or was until a moment ago. </summary>
    private static bool Somebody(in Kept k) => k.OutFor < OutAfter;

    /// <summary> This opening is switched off now: it stands still as it is, and a push ends. <see cref="See"/> has it on again. </summary>
    public void SwitchedOff(ulong body, int opening)
    {
        if (Find(body, opening, false) is not (>= 0 and var at) || kept[at] is { Told: true } or { Off: true })
            return;

        ref var k = ref kept[at];
        (k.Off, k.Pushing) = (true, false);
        k.Version++;
    }

    /// <summary> Cleaned: nothing is in there any more. A plug stays where it is. </summary>
    public void Clean(ulong body)
    {
        for (var o = 0; o < Openings; o++)
        {
            if (Find(body, o, false) is >= 0 and var at)
                Pour(ref kept[at]);
        }
    }

    /// <summary> Cleans every body that is counted here. A pair's own amount stays as they say it. </summary>
    public void CleanHere()
    {
        for (var at = 0; at < kept.Length; at++)
        {
            if (kept[at] is { On: true, Told: false })
                Pour(ref kept[at]);
        }
    }

    /// <summary> A body that takes no part any more: nothing of it is known, its plug neither. </summary>
    public void Forget(ulong body)
    {
        for (var at = 0; at < kept.Length; at++)
        {
            if (kept[at].On && kept[at].Body == body)
                kept[at] = default;
        }
    }

    /// <summary> Forgets what pairs said, after a zone change: whoever came along says it again. </summary>
    public void ForgetTold()
    {
        for (var at = 0; at < kept.Length; at++)
        {
            if (kept[at].Told)
                kept[at] = default;
        }
    }

    public void ForgetAll() => Array.Clear(kept);

    private static void Pour(ref Kept k)
    {
        (k.Loads, k.Friends, k.Due, k.LastPulse, k.Giver, k.Pushing, k.From) = (0f, 0f, 0f, 0, 0, false, default);
        Now(ref k, HeldIs.Empty);
    }

    // ---- each frame ---------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> Once a frame, before <see cref="See"/>: what pairs said goes on by itself until their next word. </summary>
    public void Tick(float dt)
    {
        dt = Sane(dt);
        for (var at = 0; at < kept.Length; at++)
        {
            ref var k = ref kept[at];
            if (!k.On)
                continue;

            k.Since += dt;
            if (!k.Told)
                continue;
            if (k.Since > ForgetAfter)
                k = default;
            else
                Run(ref k, dt);
        }
    }

    /// <summary> One opening of a body that is here and counted here. One that is not drawn is not seen, and its clock stands still.
    /// "Pulled": they pulled out on purpose, which counts at once. "Waits": a body that takes no part is near. </summary>
    public void See(ulong body, int opening, bool isIn, bool pulled, bool waits, int speed, float dt)
    {
        if (Find(body, opening, true) is not (>= 0 and var at))
            return;

        ref var k = ref kept[at];
        dt = Sane(dt);
        speed = Math.Clamp(speed, 0, DripFor.Length - 1);
        if (k.Told)
            k = New(body, opening);
        if (k.Speed != speed)
        {
            k.Speed = speed;
            k.Version++;
        }

        if (k.Off)
        {
            k.Off = false;
            k.Version++;
        }

        k.Since = 0f;
        if (isIn)
            (k.InFor, k.OutFor) = (k.InFor + dt, 0f);
        else
            k.OutFor = pulled ? MathF.Max(k.OutFor + dt, OutAfter) : MathF.Min(k.OutFor + dt, 1000f);

        var somebody = Somebody(k);
        if (!somebody)
            (k.InFor, k.Alone) = (0f, k.Plug);
        else if (k is { Plug: true, Alone: true } && k.InFor >= OutAfter)
        {
            (k.Plug, k.Alone) = (false, false);
            k.Version++;
        }

        k.Waiting = waits;
        k.Pushing &= !waits && !somebody && !k.Plug;
        Now(ref k, k.Loads < Least ? HeldIs.Empty : waits ? HeldIs.Waits : somebody || k.Plug ? HeldIs.Held : k.Pushing ? HeldIs.Pushed : HeldIs.Drips);
        Run(ref k, dt);
    }

    /// <summary> Lets out what leaves in this time. </summary>
    private static void Run(ref Kept k, float dt)
    {
        if (k.Is == HeldIs.Pushed)
        {
            k.PushedFor += dt;
            Set(ref k, MathF.Min(k.Loads, k.Began * (1f - Deform.DeformMath.SmoothStep(0f, PushFor(k.Began), k.PushedFor))));
        }
        else if (k.Is == HeldIs.Drips)
        {
            Set(ref k, k.Loads - k.Due - dt / DripFor[k.Speed]);
            k.Due = 0f;
        }
    }

    /// <summary> How long a push of this much takes, in seconds. </summary>
    public static float PushFor(float loads) => MathF.Min(PushLeast + PushEach * MathF.Max(loads, 0f), PushMost);

    private static void Set(ref Kept k, float loads)
    {
        if (!(loads >= Least))
        {
            Pour(ref k);
            return;
        }

        k.Friends = k.Loads > 0f ? k.Friends * loads / k.Loads : 0f;
        k.Loads = loads;
    }

    private static void Now(ref Kept k, HeldIs now)
    {
        if (k.Is == now)
            return;

        k.Is = now;
        k.Version++;
    }

    private static float Sane(float dt) => float.IsFinite(dt) ? Math.Clamp(dt, 0f, 1f) : 0f;

    // ---- what it says -------------------------------------------------------------------------------------------------------------------------------------

    public HeldNow Of(ulong body, int opening)
        => Find(body, opening, false) is >= 0 and var at && !kept[at].Off ? NowOf(kept[at]) : default;

    private static HeldNow NowOf(in Kept k)
        => new(k.Is, k.Loads, k.Plug, k.Is switch
        {
            HeldIs.Drips => k.Loads * DripFor[k.Speed],
            HeldIs.Pushed => MathF.Max(PushFor(k.Began) - k.PushedFor, 0f),
            _ => 0f,
        });

    /// <summary> Who gave last what this opening holds; 0 for nobody known, as with what a pair says of their own. </summary>
    public ulong GiverOf(ulong body, int opening) => Find(body, opening, false) is >= 0 and var at ? kept[at].Giver : 0;

    /// <summary> Somebody is in this opening, or was until less than <see cref="OutAfter"/> ago. </summary>
    public bool SomebodyIn(ulong body, int opening) => Find(body, opening, false) is >= 0 and var at && Somebody(kept[at]);

    /// <summary> Goes up when a body begins to hold, to run out, to push or is empty, and with its plug and speed: pairs hear of that at once. </summary>
    public int VersionOf(ulong body)
    {
        var version = 0;
        for (var o = 0; o < Openings; o++)
            version += Find(body, o, false) is >= 0 and var at ? kept[at].Version : 0;
        return version;
    }

    /// <summary> What pairs are told of a body: all of it but what a floating friend gave, as they do not see the friend.
    /// "Still": the count does not run now, so what would run on by itself over there is said to wait. </summary>
    public HeldSaid Say(ulong body, bool still = false)
    {
        var speed = UsualSpeed;
        Span<HeldPart> parts = stackalloc HeldPart[Openings];
        for (var o = 0; o < Openings; o++)
        {
            if (Find(body, o, false) is not (>= 0 and var at) || kept[at].Off)
                continue;

            ref readonly var k = ref kept[at];
            speed = k.Speed;
            var theirs = k.Loads - k.Friends;
            var does = still && k.Is is (HeldIs.Drips or HeldIs.Pushed) ? HeldIs.Waits : k.Is;
            parts[o] = theirs < Least ? new HeldPart(HeldIs.Empty, 0f, k.Plug, 0f, 0f)
                : new HeldPart(does, theirs, k.Plug, does == HeldIs.Pushed ? k.Began * theirs / k.Loads : 0f, does == HeldIs.Pushed ? k.PushedFor : 0f);
        }

        return new HeldSaid(parts[0], parts[1], speed);
    }

    /// <summary> What a pair said of their own body, "ago" seconds ago: from now on it alone counts for them here. </summary>
    public void Hear(ulong body, in HeldSaid said, float ago)
    {
        for (var o = 0; o < Openings; o++)
        {
            var part = o == 0 ? said.Vagina : said.Anus;
            var nothing = part is { Loads: < Least, Plug: false };
            if (Find(body, o, !nothing) is not (>= 0 and var at))
                continue;

            kept[at] = default;
            if (nothing)
                continue;

            ref var k = ref kept[at];
            k = New(body, o);
            (k.Told, k.Is, k.Loads, k.Plug) = (true, part.Loads < Least ? HeldIs.Empty : part.Is, Math.Clamp(part.Loads, 0f, Room), part.Plug);
            (k.Began, k.PushedFor, k.Speed) = (Math.Clamp(part.Began, 0f, Room), MathF.Max(part.For, 0f), Math.Clamp(said.Speed, 0, DripFor.Length - 1));
            k.Since = float.IsFinite(ago) ? MathF.Max(ago, 0f) : 0f;
            if (k.Since > ForgetAfter)
                k = default;
            else
                Run(ref k, k.Since);
        }
    }

    // ---- where it is kept ---------------------------------------------------------------------------------------------------------------------------------

    private static Kept New(ulong body, int opening) => new() { On = true, Body = body, Opening = opening, Speed = UsualSpeed, OutFor = 1000f };

    /// <summary> The place of a body's opening; a new one with "make", in the stead of whoever was gone the longest when all are taken. Below 0 for none. </summary>
    private int Find(ulong body, int opening, bool make)
    {
        if (body == 0 || opening is < 0 or >= Openings)
            return -1;

        var (free, longest) = (-1, -1);
        for (var at = 0; at < kept.Length; at++)
        {
            if (kept[at].On && kept[at].Body == body && kept[at].Opening == opening)
                return at;
            if (free < 0 && !kept[at].On)
                free = at;
            if (kept[at].Since > 0f && (longest < 0 || kept[at].Since > kept[longest].Since))
                longest = at;
        }

        if (!make || (free < 0 && longest < 0))
            return -1;

        var place = free >= 0 ? free : longest;
        kept[place] = New(body, opening);
        return place;
    }
}

/// <summary> What is held, in words. All of them are made once. </summary>
internal static class HeldWords
{
    private static readonly string[] Loads = Make(11, static n => n == 0 ? "a little" : n == 1 ? "1 load" : $"{n} loads");
    private static readonly string[] Minutes = Make(16, static n => n == 0 ? "under a minute left" : $"about {n} min left");
    private static readonly string[] Yours = Make(11, static n => n == 0 ? "You hold a little." : n == 1 ? "You hold 1 load." : $"You hold {n} loads.");

    private static string[] Make(int count, Func<int, string> word)
    {
        var words = new string[count];
        for (var n = 0; n < count; n++)
            words[n] = word(n);
        return words;
    }

    /// <summary> In whole loads; below a half it is a little. </summary>
    public static int Rounded(float loads) => (int)MathF.Floor(Math.Clamp(loads, 0f, 10f) + 0.5f);

    /// <summary> "2 loads", "a little" or "empty". </summary>
    public static string Of(float loads) => loads > 0f ? Loads[Rounded(loads)] : "empty";

    /// <summary> "You hold 2 loads." </summary>
    public static string You(float loads) => Yours[Rounded(loads)];

    /// <summary> What it does, beside how much there is; nothing for an empty one, and for one that waits, which is not shown. </summary>
    public static string Does(in HeldNow now) => now.Is switch
    {
        HeldIs.Held => "held",
        HeldIs.Pushed => "pushing out",
        HeldIs.Drips => Minutes[now.Left < 45f ? 0 : Math.Clamp((int)MathF.Round(now.Left / 60f), 1, Minutes.Length - 1)],
        _ => string.Empty,
    };
}
