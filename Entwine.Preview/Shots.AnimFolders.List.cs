using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Anims;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary>
    /// As many animations as somebody with many mods has for two, 289 of them, with as many in each folder and as many of each kind in it as there were on a real computer. Every figure and every
    /// name is an everyday one that nobody has; only the fourteen cuddles say that they are, or all would be cuddles. The plugin's own code sorts them, so what a choice leaves is what is seen.
    /// </summary>
    private sealed class ManyAnims
    {
        private const AnimWays Sides = AnimWays.Facing | AnimWays.Behind, Paces = AnimWays.Calm | AnimWays.Lively;

        /// <summary> A dozen of all kinds, for what was played last. </summary>
        private static readonly string[] Played = ["Princess carry", "Tea for two", "Slow dance", "Feet up", "Back to back", "Bedtime story", "Rainy day", "Cat nap", "Forehead kiss", "Snow angel", "Quiet bench", "Little spoon"];
        private static readonly string[] Hearts = ["Sunday hug", "Waltz", "Piggyback", "Two readers", "Lap pillow", "Good night", "Sleeping in", "Hair braiding", "Cosy corner"];

        /// <summary> For a figure that is needed more often than it has names. </summary>
        private readonly Queue<string> spare = new(("Blue hour, Golden hour, Old song, Soft rain, Paper boat, Autumn leaves, Cherry blossom, Lantern light, Quiet lake, Morning dew, Sea breeze, Last light, Long summer, Slow river, High tide, Low tide, "
            + "Lavender, Honey, Cinnamon, Marigold, Clover, Driftwood, Embers, Wild flowers, Sugar, Maple, Feather, Velvet, Harvest, Willow, Juniper, Pebbles, Daydream, Lullaby, Homesick, Postcard, Souvenir, Encore, Interlude, Afterglow, "
            + "Horizon, Moonrise, Sundial, Tea leaves, Snowdrop, Hazel, Orchard, Meadow, Garden gate, Stepping stones, Old lighthouse, Lost and found, Second chance, Promise, Keepsake, Serenade, Nocturne, Ripple, Pinwheel, Acorn").Split(", "));

        private readonly List<(AnimTile Tile, IReadOnlyList<PreviewClip> Clips)> all = new();
        private readonly Dictionary<string, (AnimTile Tile, IReadOnlyList<PreviewClip> Clips)> shapes = MadeUpAnims.Many().ToDictionary(a => a.Tile.Name, StringComparer.Ordinal);

        public ManyAnims()
        {
            Fill(AnimFolder.Cuddles, "0*5 1*4 2*2 4*3",
                "Long hug: Sunday hug, Homecoming, Bear hug, No letting go",
                "Couch cuddle: Cosy corner, Sofa nest, Rainy day",
                "Back hug: Warm arms, Cuddle weather",
                "Shared blanket: Blanket fort, Winter evening",
                "Afternoon nap: Lazy cuddle, Snuggle up, Nest");
            Fill(AnimFolder.Standing, "0*11 1*10 2*17 4*6 5*3 8*5 9*3 10*16",
                "Slow dance: Slow dance, Last dance, First dance, Barefoot dance, Close to you | Swing dance, Dance in the rain, Dance all night",
                "Princess carry: Princess carry, Over the threshold, Carry me home, Tired feet",
                "Piggyback: Night ride, Uphill, Best view, Long way home | Piggyback, Hop on, Giddy up, Race you there, Faster",
                "Waltz: Ballroom waltz, Waltz lesson, Winter waltz | Waltz, Court waltz",
                "Forehead kiss: Forehead kiss, Good night kiss, Kiss in the snow, One last kiss",
                "Jump for joy: Good news, We did it | Jump for joy",
                "Proposal: Will you, On one knee, The big question",
                "Helping hand: Helping hand, Up you get, On your feet",
                "Shoulder ride: Shoulder ride, Parade, Touch the sky, Up high",
                "Conga line: Follow me, Stay behind me, Little train | Conga line, Festival, All aboard, Party time",
                "Catch me: Wait for me, Right behind you, Slow down | Catch me, Tag, Run, Got you",
                "Dance dip: Dance dip, Grand finale, Tango, Show time",
                "Back hug: Arms around you, Do not go, Look over there, Under one coat, Sway with me, Warm coat",
                "Tug of war: Pull me up, Let go | Tug of war",
                "Guess who: Guess who, Close your eyes, Surprise, No peeking, Who am I",
                "Learn to fly: Bow of the ship, In the wind, Arms out, Over the sea | Learn to fly, Windy hill, Take off, Balance",
                "High five: Well done, Good game | High five",
                "Spin around: Merry go round, Round we go | Spin around",
                "Hand in hand: Night walk, Walk me home, Market stroll, Beach walk | Walk with me",
                "Head pats: Head pats, Good job, There there",
                "Side by side: Photo time, Old friends, Best friends",
                "Long hug: Hold me tight, Goodbye, Hello again, Welcome home, Reunion");
            Fill(AnimFolder.Sitting, "0*6 1*6 2*8 4*8 5*4 6*3 8*3 9*4 10*4",
                "Back to back: Back to back, Night watch, Leaning in, Quiet hour, Rooftop",
                "Hair braiding: Hair braiding, Bandage, Hold still, New look, Ribbon",
                "Campfire: Camp night, Fireside, By the lake, Snowed in, On the pier, Sunset spot, Old stories",
                "Clapping game: Clapping game, Paper scissors, Pat a cake, Thumb war, Your turn, Secret, Whisper",
                "Tea on the rug: Tea on the rug, Board game, Card trick, Picnic, Staring contest, Make a wish, Warm hands",
                "Shared blanket: Shared blanket, Lean on me, Tent for two, First snow, Movie marathon, Long day, Hammock, Lazy river");
            Fill(AnimFolder.OneLies, "0*13 1*14 2*11 4*6 5*6 8*7 9*10 10*9",
                "Lap pillow: Lap pillow, Beach nap, Read to me, Rest here, Hush now, Afternoon off, Long journey, Day dream",
                "First star: Night sky, First star, Meteor shower, Point it out, Northern lights, Moon watch, Fireflies, Summer sky",
                "Story time: Story time, Chapter two, Once upon a time, One more page, Tall tale, Secret plan, Good listener, Old legend",
                "Wake up: Wake up, Rise and shine, Five more minutes, Breakfast is ready, Up already, Sleepy head, Time to go, Hey you, Cat nap, Meadow nap, Too full, Lazy bones",
                "Snow angel: Snow angel, Angel lesson, Star shape, Fresh snow, Snow day, Winter games, Like this, Wave more");
            Fill(AnimFolder.BothLie, "1*8 2*3 4*3 5*4 6*2 9*1",
                "Good morning: Good night, Pillow talk, Summer grass, Side to side",
                "Stargazing: Stargazing, Count the stars, Balcony, Open sky",
                "Afternoon nap: Afternoon nap, Head to head, Two cats, Siesta",
                "Big spoon: Big spoon, Little spoon, Nap spoon, Two spoons, Warm back",
                "Cloud watching: Cloud watching, That one is a dog, Lazy Sunday, Hilltop");
            Fill(AnimFolder.Seat, "0*8 1*4 2*7 4*12 5*4 6*2 8*2 9*4 10*2",
                "Swinging legs: Swinging legs, Harbour wall, Feet in the water, Summer bench | Splash, Kick",
                "Couch cuddle: Film night, Sofa evening, Shared book, Commercial break, Quiet bench, Park bench, Garden bench",
                "Lap seat: Best chair, Sit with me, Taken seat, Room for one, Cosy lap, Lunch break",
                "Two readers: Two readers, Book club, Study hall, Long read, Rest stop, Waiting room, Bus stop",
                "Tea for two: Tea for two, First date, Coffee break, Table for two, Window seat, Front row",
                "Legs up: Feet up, After work, New shoes, Train ride, Last train, Late flight",
                "Shoulder rub: Shoulder rub, Desk break, Long shift, Better now, Cold morning");
            Fill(AnimFolder.Bed, "0*4 1*4 2*1 4*3 5*1 8*2 10*1",
                "Sleeping in: Sleeping in, Good dreams, Bed hog, Early bird",
                "Lazy morning: Sunday morning, Late start, Snooze, Half asleep",
                "Bedtime story: Bedtime story, Cold feet, Night cap, Breakfast in bed",
                "Big spoon: Warm blanket, Counting sheep, Do not get up, Extra pillow");
        }

        /// <summary>
        /// <paramref name="cells"/> is how many there are of each kind: "5*3" is three that are face to face and calm. A line is a figure and the names it goes by, behind the bar those it has when
        /// it is quick; the figures take turns, so the same one does not come again before all the others were there. Where a figure moves too little or too much for what is wanted it is made slower
        /// or quicker.
        /// </summary>
        private void Fill(AnimFolder folder, string cells, params string[] lines)
        {
            var figures = lines.Select(line => line.Split(": ")).Select((l, rank) =>
            {
                var ((shape, clips), names) = (shapes[l[0]], l[1].Split(" | "));
                var place = folder switch { AnimFolder.Seat => AnimPlace.Chair, AnimFolder.Bed => AnimPlace.Bed, AnimFolder.Cuddles => shape.Anim.Place, _ => AnimPlace.Free };
                return (Rank: rank, Place: place, Clips: clips, AnimKind.Of(place, false, clips).Ways, Calm: new Queue<string>(names[0].Split(", ")), Quick: new Queue<string>(names.Length > 1 ? names[1].Split(", ") : []));
            }).ToArray();
            var uses = new int[figures.Length];
            var made = new List<(int Turn, int Rank, AnimTile Tile, IReadOnlyList<PreviewClip> Clips)>();

            // The quick ones choose first and then the calm ones: the first name of a figure is one that fits it.
            foreach (var (ways, count) in cells.Split(' ').Select(c => c.Split('*')).Select(c => (Ways: (AnimWays)int.Parse(c[0]), Count: int.Parse(c[1]))).OrderByDescending(c => c.Ways & Paces))
                for (var i = 0; i < count; i++)
                {
                    var alike = figures.Where(f => (f.Ways & Sides) == (ways & Sides)).ToArray();
                    var one = (alike.Length > 0 ? alike : figures).MinBy(f => uses[f.Rank] + ((f.Ways & Paces) == (ways & Paces) ? 0f : (ways & Paces) != 0 ? 5f : 1.5f));
                    var turn = uses[one.Rank]++;
                    var names = (ways & AnimWays.Lively) != 0 && one.Quick.Count > 0 ? one.Quick : one.Calm.Count > 0 ? one.Calm : one.Quick;
                    var name = names.Count > 0 ? names.Dequeue() : spare.Dequeue();
                    var clips = (one.Ways & Paces) == (ways & Paces) ? one.Clips : Paced(one.Clips, ways & Paces);
                    made.Add((turn, one.Rank, MadeUpAnims.Tile(name, one.Place, adult: folder != AnimFolder.Cuddles) with { Kind = AnimKind.Of(one.Place, false, clips) with { Ways = ways } }, clips));
                }

            all.AddRange(made.OrderBy(m => m.Turn).ThenBy(m => m.Rank).Select(m => (m.Tile, m.Clips)));
        }

        private static IReadOnlyList<PreviewClip> Paced(IReadOnlyList<PreviewClip> clips, AnimWays pace)
        {
            var moves = MathF.Max(clips.Max(c => AnimKind.One(c).Moves), 0.0001f);
            var wanted = pace switch { AnimWays.Calm => AnimKind.Quiet * 0.8f, AnimWays.Lively => AnimKind.Busy * 1.2f, _ => 0.1f };
            return MadeUpAnims.Paced(clips, Math.Clamp(moves / wanted, 0.2f, 5f));
        }

        public IReadOnlyList<AnimTile> Tiles => [.. all.Select(a => a.Tile)];

        /// <summary> All of them, or only every everyday one with all the others said to be such: what somebody has whose mods are all for everybody. More than once (<paramref name="times"/>) for
        /// somebody with even more. <paramref name="alone"/>: and the dances and poses for one person (<see cref="ForOne"/>). </summary>
        public PretendStage Stage(bool everyday = false, int times = 1, bool alone = false)
        {
            var given = all.Concat(Enumerable.Range(2, times - 1).SelectMany(k => all.Select(a => (a.Tile with { Anim = a.Tile.Anim with { Id = $"{a.Tile.Id}/{k}", Name = $"{a.Tile.Name} {k}" } }, a.Clips))));
            given = everyday ? given.Select(a => (a.Item1 with { Anim = a.Item1.Anim with { Adult = false } }, a.Item2)) : given;
            var stage = new PretendStage(alone ? given.Concat(ForOne()) : given, Hearts);
            stage.Played(Played);
            return stage;
        }
    }
}
