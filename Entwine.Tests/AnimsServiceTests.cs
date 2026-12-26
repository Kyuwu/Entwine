using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The rules round playing an animation of the mods that need no game: who takes which part, which opening it is made for, when it ends, where the companion goes meanwhile, and who has
/// which place on the bodies. The whole of it is played by the preview's "animplay". </summary>
internal static class AnimsServiceTests
{
    public static void Run(T t)
    {
        Parts(t);
        Openings(t);
        Ends(t);
        Stands(t);
        Layer(t);
    }

    // ---- who takes which part ----

    private static AnimPart Part(string option, PartSide side, float sure, int madeFor, params int[] races)
        => new("m", option, new EmoteId(AnimPlace.Ground, 1, "emote/j_pose01_loop"), races.ToDictionary(r => r, r => $"{r}.pap"), side, sure, "") { MadeFor = madeFor };

    private static AnimTile Tile(bool adult, params AnimPart[] parts) => Named("Name", "Mod", adult, false, "", parts);

    private static AnimTile Named(string title, string mod, bool adult, bool pack, string note, params AnimPart[] parts)
        => new(new FoundAnim { Id = title, Mod = mod, ModName = mod, Author = "", Name = title, Title = title, Sure = 1f, Why = "", Adult = adult, AdultWhy = "", Pack = pack, Variants = [new AnimVariant(note, parts)] }, [], false);

    private static readonly BodyHas Penis = new(true, false, true, false, false, false, false, true), Vagina = new(true, false, false, false, false, false, true, true);

    private static void Parts(T t)
    {
        int[] all = [101, 801];
        var sure = Tile(true, Part("a", PartSide.Gives, 0.9f, 0, all), Part("b", PartSide.Takes, 0.9f, 0, all));
        AnimSide Side(int race, PlayRole role, bool picked, BodyHas body) => new(race, role, picked, body);
        var (he, she) = (Side(101, PlayRole.Unset, false, Penis), Side(801, PlayRole.Unset, false, Vagina));
        t.Check("parts: by what the two bodies have, whichever of them the user is", AnimParts.Of(sure, he, she) == 0 && AnimParts.Of(sure, she, he) == 1);
        t.Check("parts: a role somebody picked wins over the body", AnimParts.Of(sure, he with { Role = PlayRole.Receive, Picked = true }, she) == 1 && AnimParts.Of(sure, he, she with { Role = PlayRole.Give, Picked = true }) == 1);
        t.Check("parts: one that was only guessed does not", AnimParts.Of(sure, he with { Role = PlayRole.Receive }, she) == 0);
        t.Check("parts: Both and Just touch say nothing, so the bodies do", AnimParts.Of(sure, he with { Role = PlayRole.Both, Picked = true }, she with { Role = PlayRole.Touch, Picked = true }) == 0);
        t.Check("parts: with two alike the user is the first", AnimParts.Of(sure, he, he) == 0 && AnimParts.Of(sure, she, she) == 0);
        t.Check("parts: of a companion that is not there yet nothing is known, and the user's own body says enough", AnimParts.Of(sure, he, default) == 0 && AnimParts.Of(sure, she, default) == 1);

        // Made for a man and a woman, with no word on who gives.
        var sexes = Tile(true, Part("a", PartSide.Unknown, 0f, 0, 801), Part("b", PartSide.Unknown, 0f, 0, 101));
        t.Check("parts: where no name says who gives, whom the files are for does", AnimParts.Of(sexes, he, she) == 1 && AnimParts.Of(sexes, she, he) == 0);
        var hug = Tile(false, Part("a", PartSide.Gives, 0.9f, 0, all), Part("b", PartSide.Takes, 0.9f, 0, all));
        t.Check("parts: in an everyday one roles and bodies have no say", AnimParts.Of(hug, he with { Role = PlayRole.Receive, Picked = true }, she) == 0 && AnimParts.Of(hug, she, he) == 0);
        var pair = Tile(false, Part("a", PartSide.Gives, 0.9f, 0, 101), Part("b", PartSide.Takes, 0.9f, 0, 801));
        t.Check("parts: but whom its files are for does", AnimParts.Of(pair, she, he) == 1 && AnimParts.Of(pair, he, she) == 0);

        // Where it is from: the mod, and the option only where that says more.
        (string, string) From(string name, string mod, params string[] options)
            => AnimSource.Of(Named(name, mod, false, false, "", [.. options.Select(o => Part("a", PartSide.Unknown, 0f, 0, all) with { Option = o })]));
        t.Check("from: the mod and its option", From("Slow waltz", "Evening pack", "Ballroom, tall") == ("Evening pack", "Ballroom, tall"));
        t.Check("from: two options where each has one, and one where they share it", From("Slow waltz", "Evening pack", "Leads", "Follows") == ("Evening pack", "Leads \u00b7 Follows") && From("Slow waltz", "Evening pack", "Both", "Both") == ("Evening pack", "Both"));
        t.Check("from: no option that only says it again, or only switches it on",
            From("Slow waltz", "Evening pack", "slow-waltz") == ("Evening pack", "") && From("Slow waltz", "Evening pack", "Evening Pack") == ("Evening pack", "") && From("Slow waltz", "Evening pack", "Enabled", "ON") == ("Evening pack", "") && From("Slow waltz", " Evening pack ", " ") == ("Evening pack", ""));

        // The colours: the giver's and the receiver's, as on Body.
        var (takes, both) = (she with { Role = PlayRole.Receive, Picked = true }, he with { Role = PlayRole.Both, Picked = true });
        t.Check("colours: who picked Receiver has the receiver's, with a companion that does both as well, and before one is out", !AnimParts.Gives(takes, both) && !AnimParts.Gives(takes, she) && !AnimParts.Gives(takes, default) && AnimParts.Gives(both, takes));
        t.Check("colours: where nobody picked anything the bodies say it, and of two alike the user has the giver's", AnimParts.Gives(he, she) && !AnimParts.Gives(she, he) && AnimParts.Gives(she, she) && AnimParts.Gives(default, default));
        t.Check("colours: in an everyday one they stay with the two, whoever plays which part", !AnimParts.Gives(hug, 0, takes, both) && !AnimParts.Gives(hug, 1, takes, both) && AnimParts.Gives(hug, 1, both, takes));
        t.Check("colours: in one for adults they are of who gives there, swapped as well", !AnimParts.Gives(sure, 1, takes, both) && AnimParts.Gives(sure, 0, takes, both));
        t.Check("colours: and where no name says who gives there, of the two again", !AnimParts.Gives(sexes, 0, takes, both) && !AnimParts.Gives(sexes, 1, takes, both));

        // For one person nobody gives or takes, so the colour is the user's own: what they are to whoever is picked.
        var alone = Tile(true, Part("a", PartSide.Unknown, 0f, 0, all));
        t.Check("colours: in one for one person the user has the same one as in the line on top", alone.Solo && !hug.Solo && !AnimParts.Gives(alone, 0, takes, both) && AnimParts.Gives(alone, 0, both, takes) && AnimParts.Gives(alone, 0, he, default));

        var makes = new FoundAnim { Id = "x", Mod = "m", ModName = "m", Author = "", Name = "x", Sure = 1f, Why = "", Adult = false, AdultWhy = "", Variants = [new AnimVariant("one", [Part("a", PartSide.Unknown, 0f, 0, 101), Part("b", PartSide.Unknown, 0f, 0, 101)]), new AnimVariant("two", [Part("a", PartSide.Unknown, 0f, 0, 101), Part("b", PartSide.Unknown, 0f, 0, 801)])] };
        t.Check("parts: the make for two bodies is still the one that fits best", makes.For(101, 801).Note == "two" && makes.For(101, 101).Note == "one" && makes.Fits(101, 801) > makes.Fits(801, 101) && makes.Fits(0, 0) == 0);
    }

    private static void Openings(T t)
    {
        string Of(string title, string mod, bool pack, string note, string first, string second, bool adult = true)
        {
            var tile = Named(title, mod, adult, pack, note, Part(first, PartSide.Gives, 1f, 0, 101), Part(second, PartSide.Takes, 1f, 0, 801));
            return AnimParts.OpeningOf(tile.Anim, tile.Anim.Variants[0]);
        }

        t.Check("opening: by the name, the make, the option or the mod", Of("Slow Anal", "Some mod", false, "", "", "") == PartTemplates.Anus && Of("Slow", "Some mod", false, "Vaginal", "", "") == PartTemplates.Vagina
            && Of("Slow", "Some mod", false, "", "Blowjob giver", "") == PartTemplates.Mouth && Of("Slow", "Vaginal by somebody", false, "", "", "") == PartTemplates.Vagina);
        t.Check("opening: a pack's name says nothing of one in it", Of("Slow", "Anal pack", true, "", "", "") == "");
        t.Check("opening: none where no word says so, or two say otherwise", Of("Slow", "Some mod", false, "", "", "") == "" && Of("Anal or vaginal", "Some mod", false, "", "", "") == "" && Of("Slow", "Some mod", false, "Oral", "Anal", "") == "");
        t.Check("opening: not where it is about something without a penis in it", Of("Oral, licking", "Some mod", false, "", "", "") == "" && Of("Handjob", "Vaginal", false, "", "", "") == "");
        t.Check("opening: an everyday one has none, and a word inside another is no word", Of("Anal", "Some mod", false, "", "", "", adult: false) == "" && Of("Canal walk", "Some mod", false, "", "", "") == "");
    }

    // ---- when it ends ----

    private static void Ends(T t)
    {
        const float dt = 1f / 60f;
        var here = new AnimSees { Place = new Vector3(1f, 0f, 1f), Loop = "Dance", Once = 7 };
        AnimEnds Begun()
        {
            var ends = new AnimEnds();
            ends.Choose();
            ends.Begin(here);
            return ends;
        }

        string After(AnimSees sees, float seconds = dt, bool plays = true, bool adult = false)
        {
            var ends = Begun();
            var why = string.Empty;
            for (var s = 0f; s < seconds && why.Length == 0; s += dt)
                why = ends.Why(sees, dt, plays, adult);
            return why;
        }

        t.Check("ends: not while nothing happens, however long", After(here, 60f).Length == 0);
        t.Check("ends: at once when Entwine or what lays it is off, a body takes no part, another plugin has one, or the user does something else",
            new[] { here with { On = false }, here with { Broke = "broke" }, here with { NoPart = true }, here with { Held = true }, here with { Busy = "jump" }, here with { OtherOut = false } }.All(s => After(s).Length > 0 && After(s, plays: false).Length > 0));
        t.Check("ends: a cutscene, but not the moment of one in which group pose begins or ends", After(here with { Cutscene = true }, 1f) == "a cutscene" && After(here with { Cutscene = true }, 0.4f).Length == 0 && After(here with { Cutscene = true, Posing = true }, 5f).Length == 0);
        t.Check("ends: adult content off ends one for adults and no other", After(here with { Adult = false }, adult: true).Length > 0 && After(here with { Adult = false }, 5f).Length == 0);
        t.Check("ends: walking, and being moved without a key, once it plays", After(here with { Walks = true }) == "you moved" && After(here with { Place = here.Place + new Vector3(0f, 0f, 0.35f) }) == "you moved"
            && After(here with { Place = here.Place + new Vector3(0f, 0f, 0.25f) }, 5f).Length == 0 && After(here with { Walks = true }, plays: false).Length == 0);
        // With the switch for it on: any way there is, and from where it is switched off again it counts from there.
        var strolls = Begun();
        var strolled = string.Empty;
        var at = here with { Walks = true, MayWalk = true, OtherPlace = new Vector3(3f, 0f, 0f) };
        for (var i = 0; i < 600; i++)
            strolled += strolls.Why(at = at with { Place = at.Place + new Vector3(0.05f, 0f, 0f), OtherPlace = at.OtherPlace + new Vector3(0f, 0f, 0.05f) }, dt, true, false);
        var stands = strolls.Why(at with { Walks = false, MayWalk = false }, dt, true, false);
        t.Check("ends: not by walking, of either of the two, while it is to go on then; and with that switched off by the next step", strolled.Length == 0 && stands.Length == 0
            && strolls.Why(at with { MayWalk = false }, dt, true, false) == "you moved" && After(here with { MayWalk = true, Busy = "jump" }).Length > 0);
        t.Check("ends: a place that is not known is no way walked", After(here with { Place = new Vector3(float.NaN) }, 3f).Length == 0);
        t.Check("ends: an emote that begins, not one from before nor its end, nor a pose without a name", After(here with { Loop = "Hug" }) == "you began an emote (Hug)" && After(here with { Loop = "" }, 3f).Length == 0
            && After(here with { Loop = "emote #92" }, 3f).Length == 0 && After(here with { Once = 9 }).Length > 0 && After(here with { Once = 0 }, 3f).Length == 0);
        var again = Begun();
        var one = again.Why(here with { Once = 0 }, dt, true, false);
        t.Check("ends: the same emote begun once more counts", one.Length == 0 && again.Why(here, dt, true, false).Length > 0);
        t.Check("ends: a redraw takes a moment, being made anew longer", After(here with { OtherHere = false }, 3.5f).Length == 0 && After(here with { OtherHere = false }, 5f).Length > 0 && After(here with { MeHere = false }, 5f).Length > 0
            && After(here with { OtherHere = false, OtherComes = true }, 20f).Length == 0 && After(here with { OtherHere = false, OtherComes = true }, 30f).Length > 0);
        var blinks = Begun();
        var blinked = Enumerable.Range(0, 1200).All(k => blinks.Why(here with { OtherHere = k % 200 > 190 }, dt, true, false).Length == 0);
        t.Check("ends: drawn anew again and again, each for less than that, is no end", blinked);
        t.Check("ends: whoever is waited for has a while to come", After(here with { OtherHere = false, OtherComes = true }, 40f, plays: false).Length == 0 && After(here with { OtherHere = false, OtherComes = true }, 50f, plays: false) == AnimEnds.NotCome);
        t.Check("ends: one that was never there did not come, and only one that was is sent away; for a user who walks on nobody else is to blame",
            After(here with { OtherOut = false, OtherHere = false }, plays: false) == AnimEnds.NotCome && After(here with { OtherOut = false }) == "the other one was sent away" && After(here with { Walks = true }, 50f, plays: false) is { Length: > 0 } slow && slow != AnimEnds.NotCome);
        t.Check("ends: a body that takes no part is said before what came of it", After(here with { NoPart = true, Broke = "let go", Adult = false }, adult: true) == "a body that takes no part in animations");

        var posing = Begun();
        var free = Enumerable.Range(0, 300).All(k => posing.Why(here with { Posing = true, Place = here.Place * 5f, Walks = k % 2 == 0, Loop = k < 100 ? "" : "Wave", Once = (ushort)(k / 50) }, dt, true, false).Length == 0)
            && Enumerable.Range(0, 100).All(k => posing.Why(here with { Loop = k < 50 ? "" : "Dance" }, dt, true, false).Length == 0);
        for (var k = 0; k < 60; k++)
            free &= posing.Why(here, dt, true, false).Length == 0;
        t.Check("ends: in group pose neither place nor emote says anything, nor in the moment after it; then they do again", free && posing.Why(here with { Loop = "Hug" }, dt, true, false).Length > 0);
    }

    // ---- the companion ----

    private static void Stands(T t)
    {
        const float dt = 1f / 60f;
        var (steer, with) = (new Steering(), new WithYou());
        var (home, user) = (new Vector3(2f, 0.1f, 0f), new Vector3(0f, 0f, 0f));
        steer.Place(home, 1f);
        t.Check("with you: nothing moves it while nothing is asked", !with.Step(false, steer, user, 0.5f, dt) && !with.Away && steer.Position == home);

        var (most, last, frames) = (0f, home, 0);
        void Step(bool wanted)
        {
            with.Step(wanted, steer, user, 0.5f, dt);
            (most, last) = (MathF.Max(most, Vector3.Distance(last, steer.Position)), steer.Position);
            frames++;
        }

        for (var k = 0; k < 30; k++)
            Step(true);
        t.Check($"with you: it goes to the user's spot and facing, softly ({most * 1000f:F0} mm in a frame at the most), and its home is known meanwhile", with.On && steer.Position == user && MathF.Abs(steer.Facing - 0.5f) < 1e-5f && most < 0.13f && with.Home == home && with.HomeFacing == 1f);
        user += new Vector3(0f, 0f, 0.1f);
        Step(true);
        t.Check("with you: there it stays with the user at once", steer.Position == user);
        most = 0f;
        for (var k = 0; k < 30; k++)
            Step(false);
        t.Check($"with you: afterwards it goes back where it stood ({most * 1000f:F0} mm in a frame at the most)", !with.Away && steer.Position == home && MathF.Abs(steer.Facing - 1f) < 1e-5f && most < 0.17f);

        // Asked again on its way back: it goes on from there, and its home is still the first one.
        for (var k = 0; k < 30; k++)
            Step(true);
        for (var k = 0; k < 6; k++)
            Step(false);
        most = 0f;
        Step(true);
        t.Check("with you: asked again on the way back it turns round from there, and home stays home", most < 0.02f && with.Home == home && with.On);
        with.Forget();
        t.Check("with you: let go of, it stays where it is", !with.Away && !with.Step(false, steer, user, 0f, dt));

        (steer, with) = (new Steering(), new WithYou());
        steer.Place(new Vector3(20f, 0f, 0f), 0f);
        with.Step(true, steer, user, 0f, dt);
        t.Check("with you: from far off it is there at once", steer.Position == user);
        with.Step(true, steer, new Vector3(float.NaN), 0f, dt);
        for (var k = 0; k < 30; k++)
            with.Step(true, steer, new Vector3(float.NaN), 0f, dt);
        t.Check("with you: a user whose place is not known is nobody to stand with", float.IsFinite(steer.Position.X) && !with.On);

        (steer, with) = (new Steering(), new WithYou());
        steer.Place(home, 1f);
        with.Put(steer, user, 0.5f);
        with.Put(steer, user + Vector3.UnitX, 0.5f);
        t.Check("with you: put there at once, as in group pose, it still knows its home", steer.Position == user + Vector3.UnitX && with.Home == home && with.On);

        // The user is drawn 8 cm above their place, she 3 above hers: her place is 5 up, and the two are drawn at one height.
        (steer, with) = (new Steering(), new WithYou());
        steer.Place(home, 1f);
        var (feet, up, leap, before) = (false, 0.08f, 0f, float.NaN);
        void Raised(int frames)
        {
            for (var k = 0; k < frames; k++)
            {
                with.Step(true, steer, user with { Y = with.Height(user.Y, user.Y + up, 0.03f, feet, dt) }, 0.5f, dt);
                leap = MathF.Max(leap, float.IsFinite(before) ? MathF.Abs(steer.Position.Y - before) : 0f);
                before = steer.Position.Y;
            }
        }

        Raised(30);
        var meets = steer.Position.Y;
        (leap, feet) = (0f, true);
        Raised(40);
        t.Check($"with you: it is put as high as the user is drawn ({meets * 100f:F1} cm up), but on the ground when it stands on its own feet ({steer.Position.Y * 100f:F1}), softly from one to the other ({leap * 1000f:F1} mm in a frame)",
            MathF.Abs(meets - 0.05f) < 1e-5f && MathF.Abs(steer.Position.Y) < 1e-5f && leap < 0.004f && with.Home == home);
        (feet, up) = (false, 0f);
        Raised(40);
        t.Check($"with you: raised itself beside a user who is not, it goes down as far ({steer.Position.Y * 100f:F1} cm)", MathF.Abs(steer.Position.Y + 0.03f) < 1e-5f);
        for (var k = 0; k < 30; k++)
            with.Step(false, steer, user, 0.5f, dt);
        (feet, up) = (true, 0.08f);
        t.Check("with you: on the ground from the first moment on where it stands there, and back where it stood before", steer.Position == home && with.Height(user.Y, user.Y + up, 0.03f, feet, dt) == user.Y);

        // How far it is drawn off its place, as the game says and as it is.
        var shift = new DrawnShift();
        var (seat, at) = (new Vector3(-0.42f, -0.48f, 0f), new Vector3(3f, 1f, 2f));
        var first = shift.Step(at, at + seat, default);
        for (var k = 0; k < 6; k++)
            shift.Step(at, at + seat, default);
        var settled = shift.Step(at, at + seat, default);
        var walks = Vector3.Zero;
        for (var k = 1; k < 20; k++)
            walks = shift.Step(at + new Vector3(0.05f * k, 0f, 0f), at + new Vector3(0.05f * (k - 1), 0f, 0f) + seat, default);
        var gone = shift.Step(at, new Vector3(float.NaN), default);
        for (var k = 0; k < 8; k++)
            shift.Step(at, at + new Vector3(0f, 0.08f, 0f), new Vector3(0f, 0.08f, 0f));
        t.Check($"with you: how far one is drawn off its place is seen once it stands still, kept while it walks or is not drawn, and is no more than shoes for one in shoes ({first}, {settled}, {walks}, {gone}, {shift.Beyond})",
            first == Vector3.Zero && Vector3.Distance(settled, seat) < 1e-4f && Vector3.Distance(walks, seat) < 1e-4f && Vector3.Distance(gone, seat) < 1e-4f && shift.Beyond == Vector3.Zero);
        t.Check("with you: on its own feet beside somebody on a chair it is on the floor, also when it is drawn below its place", MathF.Abs(new WithYou().Height(1f, 1f, -0.48f, true, dt) - 1.48f) < 1e-4f && new WithYou().Height(1f, 1f, 0.03f, true, dt) == 1f);

        // In group pose a tool has put the user's copy a metre up, in the same shoes. First the two stand, then she is held, then they stand again.
        (steer, with) = (new Steering(), new WithYou());
        steer.Place(home, 1f);
        var drawn = user + new Vector3(2f, 1.08f, 0f);
        bool Posed(bool stands, bool moved = false) => with.Pose(steer, drawn, 0.5f, 0.08f, 0.03f, stands, moved, dt);
        var once = Posed(true) && !Posed(true);
        var under = steer.Position;
        // The tool moves the user on: she stays, for it may move her as well.
        drawn += Vector3.UnitX;
        (leap, before) = (0f, steer.Position.Y);
        for (var k = 0; k < 40; k++)
        {
            Posed(false);
            (leap, before) = (MathF.Max(leap, MathF.Abs(steer.Position.Y - before)), steer.Position.Y);
        }

        var held = steer.Position;
        for (var k = 0; k < 40; k++)
            Posed(true);
        t.Check($"with you: in group pose it stands on the ground under the user, wherever a tool has put them ({under.Y:F2} m up), and in the next animation is as high as they are ({held.Y:F2}), softly ({leap * 1000f:F1} mm in a frame)",
            once && Vector3.Distance(under, user + new Vector3(2f, 1f, 0f)) < 1e-5f && Vector3.Distance(held, under + new Vector3(0f, 0.05f, 0f)) < 1e-5f && leap is > 0f and < 0.004f && Vector3.Distance(steer.Position, under) < 1e-5f && !Posed(true));
        t.Check("with you: and there it stays where a tool has put it", !Posed(false, moved: true) && Vector3.Distance(steer.Position, under) < 1e-5f && with.Home == home);
    }

    // ---- who has which place ----

    private static void Layer(T t)
    {
        const float dt = 1f / 60f;
        var layer = new AnimLayer();
        t.Check("layer: nothing plays, and nothing is asked of it", layer is { Plays: false, Shows: false, Speed: 1f, Failure: null, Opening: "" } && layer.TakeSeen() == null && layer.Playing("Aria") == null);
        layer.Rest = 0.8f;
        for (var k = 0; k < 120; k++)
            layer.Pace(false, 0.4f, dt);
        var rests = layer.Speed;
        var (most, last) = (0f, layer.Speed);
        void Pace(bool paced, float pace)
        {
            for (var k = 0; k < 120; k++)
            {
                layer.Pace(paced, pace, dt);
                (most, last) = (MathF.Max(most, MathF.Abs(layer.Speed - last)), layer.Speed);
            }
        }

        Pace(true, 0.4f);
        var paced = layer.Speed;
        Pace(true, float.NaN);
        var odd = layer.Speed;
        Pace(false, 0.4f);
        t.Check($"layer: its clock goes as the user set it ({rests:F2}), at the pace while there is one ({paced:F2}), and back, without a jump ({most:F3} a frame)",
            MathF.Abs(rests - 0.8f) < 0.001f && MathF.Abs(paced - 0.4f) < 0.01f && odd == 1f && MathF.Abs(layer.Speed - 0.8f) < 0.01f);
        (layer.Along, layer.Shared) = (true, 0.5f);
        layer.Leave("Aria");
        layer.Stop();
        t.Check("layer: nobody is put with anybody while nobody plays, and that somebody only danced along is over with it", layer is { Along: false, Together: false, Shared: null, Shows: false });
        layer.Meant("socket.anus", "a", "b");
        layer.Fail("made to");
        layer.Begin([], [], []);
        t.Check("layer: after an error it lets go and takes nothing more", layer is { Failure: "made to", Plays: false, Shows: false, Opening: "" });
    }
}
