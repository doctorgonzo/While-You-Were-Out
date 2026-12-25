using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The animals that live around the street. They're only for you: they turn up out of sight, keep to themselves, and clear off when you
    /// come too close. Nobody can hurt one. Only a snake does anything about you: it warns you first, and then it puts you on your back. The ones
    /// in tanks are HousePets, and never do. (0.8.9)
    /// </summary>
    public sealed class Wildlife : MonoBehaviour
    {
        const float Ground = -0.03f, Gone = 46;

        sealed class Kind
        {
            public string Name;
            public string[] Coats;
            public float Walk, Run, Step, Stride; // meters a second, then meters each time around
            public float Shy = 6, Size = 1;
            public bool Flies;
            public float Day, Night; // how likely, against the others
            public Cover From = Cover.Lawn, To = Cover.Waist;
            public int Most = 1; // that come together
            public bool Sleeps; // all winter
        }

        static readonly Kind[] Kinds =
        {
            new Kind { Name = "rabbit", Coats = new[] { "rabbit_cottontail", "rabbit_cottontail", "rabbit_cottontail", "rabbit_black", "rabbit_white" }, Walk = 0.55f, Run = 3.8f, Step = 0.44f, Stride = 0.72f, Shy = 8, Day = 2, Night = 2, Most = 2 },
            new Kind { Name = "squirrel", Coats = new[] { "squirrel_grey", "squirrel_red", "squirrel_black" }, Walk = 0.25f, Run = 3, Step = 0.15f, Stride = 0.41f, Shy = 6, Size = 1.2f, Day = 3, Most = 2 },
            new Kind { Name = "chipmunk", Sleeps = true, Coats = new[] { "chipmunk_brown" }, Walk = 0.2f, Run = 2.4f, Step = 0.1f, Stride = 0.28f, Shy = 5, Size = 1.3f, Day = 1.5f },
            new Kind { Name = "raccoon", Coats = new[] { "raccoon_grey" }, Walk = 0.4f, Run = 2.8f, Step = 0.37f, Stride = 1.02f, Shy = 6, Night = 3 },
            new Kind { Name = "opossum", Coats = new[] { "opossum_grey" }, Walk = 0.3f, Run = 1.7f, Step = 0.26f, Stride = 0.73f, Shy = 4.5f, Night = 2 },
            new Kind { Name = "skunk", Coats = new[] { "skunk_striped" }, Walk = 0.28f, Run = 1.6f, Step = 0.25f, Stride = 0.71f, Shy = 5, Night = 2 },
            new Kind { Name = "groundhog", Sleeps = true, Coats = new[] { "groundhog_brown" }, Walk = 0.3f, Run = 2.6f, Step = 0.23f, Stride = 0.63f, Shy = 9, Day = 1.2f },
            new Kind { Name = "rat", Coats = new[] { "rat_brown", "rat_grey" }, Walk = 0.25f, Run = 2.4f, Step = 0.1f, Stride = 0.27f, Shy = 5, Size = 1.3f, Night = 2, From = Cover.Paved, To = Cover.Lawn, Most = 2 },
            new Kind { Name = "toad", Sleeps = true, Coats = new[] { "toad_brown", "toad_green" }, Walk = 0.23f, Run = 0.64f, Step = 0.16f, Stride = 0.3f, Shy = 2.5f, Size = 1.3f, Day = 0.3f, Night = 2, Most = 2 },
            new Kind { Name = "turtle", Sleeps = true, Coats = new[] { "turtle_box" }, Walk = 0.05f, Run = 0.1f, Step = 0.07f, Stride = 0.07f, Shy = 3.5f, Day = 0.7f },
            new Kind { Name = "songbird", Coats = new[] { "songbird_robin", "songbird_cardinal", "songbird_blue_jay", "songbird_sparrow", "songbird_goldfinch" }, Walk = 0.5f, Run = 0.5f, Step = 0.23f, Stride = 0.16f, Shy = 6, Size = 1.25f, Flies = true, Day = 4, To = Cover.Rough, Most = 3 },
            new Kind { Name = "crow", Coats = new[] { "crow_black" }, Walk = 0.25f, Run = 1, Step = 0.2f, Stride = 0.36f, Shy = 9, Flies = true, Day = 1.5f, From = Cover.Paved, To = Cover.Rough, Most = 2 },
            new Kind { Name = "pigeon", Coats = new[] { "pigeon_grey", "pigeon_grey", "pigeon_grey", "pigeon_white" }, Walk = 0.2f, Run = 0.8f, Step = 0.14f, Stride = 0.25f, Shy = 4, Flies = true, Day = 2, From = Cover.Paved, To = Cover.Lawn, Most = 4 },
            new Kind { Name = "chicken", Coats = new[] { "chicken_white", "chicken_red" }, Walk = 0.34f, Run = 2.2f, Step = 0.27f, Stride = 0.49f, Shy = 3, Day = 0.3f, To = Cover.Rough, Most = 3 }, // somebody's let them out again
            new Kind { Name = "snake", Sleeps = true, Coats = new[] { "snake_garter", "snake_black", "snake_copperhead", "snake_rattlesnake" }, Walk = 0.55f, Run = 1.8f, Step = 0.73f, Stride = 0.81f, Shy = 3.2f, Day = 0.8f, Night = 0.6f, From = Cover.Rough },
        };

        enum Doing { Minding, Going, Warning, Hiding, Running, Flying }

        sealed class Animal
        {
            public Kind Kind;
            public CritterBody Body;
            public Vector3 At, Goal, Way;
            public float Yaw, Until, Since, NextSound, Turned, Hurries; // the last: out of the way of a car, until then
            public Doing Doing;
            public string Clip = "idle";
            public bool Again, Perched, Flown, Bites, Bit; // the last two: it's in the middle of striking, and it got somebody
            public float StruckAt;
            public AudioSource Loop;
        }

        readonly List<Animal> _animals = new List<Animal>();
        Neighborhood _street;
        const float StrikesAt = 1, BitesIn = 0.37f, BitesTo = 1.15f, BetweenStrikes = 2; // it has to get there, so somebody quick can jump back

        StreetPlayer _walker; // whoever's playing, if they're out on the street
        float _nextUp;
        Vector3 _before;
        float _speed;

        /// <summary>Who's about, by the names of their coats.</summary>
        public IEnumerable<string> About => _animals.Select(a => a.Body.Coat);

        /// <summary>Every kind there is, with all of its coats.</summary>
        public static IEnumerable<string> AllCoats => Kinds.SelectMany(k => k.Coats).Distinct();

        public static Wildlife Open(Neighborhood street)
        {
            var wild = new GameObject("Wildlife").AddComponent<Wildlife>();
            wild.transform.SetParent(street.transform, false);
            wild._street = street;
            return wild;
        }

        static int Room => Settings.Quality == Settings.Detail.Low ? 5 : 10;

        public void Run(Camera eyes, StreetPlayer walker, float hour, float rain, float dt)
        {
            _walker = walker;
            var me = transform.InverseTransformPoint(eyes.transform.position);
            float look = eyes.transform.eulerAngles.y - _street.Turn;
            if (dt > 0) _speed = Mathf.Lerp(_speed, Mathf.Min(12, Vector3.Distance(me, _before) / dt), 1 - Mathf.Exp(-6 * dt));
            _before = me;
            bool outside = me.y > -5 && me.y < 40;
            for (int i = _animals.Count - 1; i >= 0; i--)
            {
                var one = _animals[i];
                float away = Flat(one.At - me).magnitude;
                bool left = away > Gone || !outside || one.Doing == Doing.Flying && one.At.y > 16 || one.Doing == Doing.Running && away > 15 && !InView(me, look, one.At) && Time.time - one.Since > 3;
                if (left)
                {
                    Destroy(one.Body.gameObject);
                    _animals.RemoveAt(i);
                    continue;
                }
                Act(one, me, away, dt);
            }
            if (!outside || Time.time < _nextUp || _animals.Count >= Room) return;
            _nextUp = Time.time + 0.8f;
            TurnUp(me, look, hour, rain);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
        static float YawOf(Vector3 way) => Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
        static bool InView(Vector3 me, float look, Vector3 at) => Mathf.Abs(Mathf.DeltaAngle(look, YawOf(at - me))) < 60;

        /// <summary>Somebody comes out, somewhere you aren't looking or too far off to notice.</summary>
        void TurnUp(Vector3 me, float look, float hour, float rain)
        {
            bool day = hour > 6.3f && hour < 19.5f;
            var could = Kinds.Where(k => (day ? k.Day : k.Night) > 0 && (rain < 0.4f || !k.Flies) && !(k.Sleeps && Winter.IsHere)).ToList();
            float total = could.Sum(k => day ? k.Day : k.Night), pick = Random.value * total;
            var kind = could[^1];
            foreach (var k in could) if ((pick -= day ? k.Day : k.Night) < 0) { kind = k; break; }

            var feeder = kind.Name == "songbird" ? _street.Feeders().Where(f => Flat(f - me).magnitude is > 9 and < 30).OrderBy(_ => Random.value).Select(f => (Vector3?)f).FirstOrDefault() : null;
            if (feeder is { } tray && !_animals.Exists(a => a.Perched && Flat(a.At - tray).magnitude < 1))
            {
                for (int i = 0; i < 2; i++)
                    if (Add(kind, new Vector3(tray.x + (i == 0 ? -0.13f : 0.13f), Ground + 1.3f, tray.z + 0.12f)) is { } bird) bird.Perched = true;
                return;
            }
            for (int tries = 0; tries < 8; tries++)
            {
                float turn = Random.value * Mathf.PI * 2, far = Random.Range(13f, 30f);
                var at = new Vector3(me.x + Mathf.Sin(turn) * far, Ground, me.z + Mathf.Cos(turn) * far);
                if (far < 24 && InView(me, look, at)) continue;
                var cover = _street.CoverAt(at);
                if (cover < kind.From || cover > kind.To || cover == Cover.Building) continue;
                int many = Random.Range(1, kind.Most + 1);
                for (int i = 0; i < many; i++)
                {
                    var spot = at + new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)) * (i == 0 ? 0 : 1.2f);
                    if (_street.CoverAt(spot) != Cover.Building) Add(kind, spot);
                }
                return;
            }
        }

        /// <summary>One of these, right here on the street.</summary>
        public void Bring(string coat, Vector3 at) => Add(Kinds.First(k => k.Coats.Contains(coat)), at, coat);

        /// <summary>Null if nobody's made one of those yet.</summary>
        Animal Add(Kind kind, Vector3 at, string coat = null)
        {
            var body = CritterBody.Make(coat ?? kind.Coats[Random.Range(0, kind.Coats.Length)], transform, kind.Size);
            if (!body) return null;
            var one = new Animal { Kind = kind, At = at, Yaw = Random.value * 360, NextSound = Time.time + Random.Range(2f, 12f), Body = body };
            _animals.Add(one);
            one.Body.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0, one.Yaw, 0));
            Mind(one);
            return one;
        }

        void Say(Animal one, string sound, float volume = 1, float pitch = 0.05f) => Sounds.PlayVaried(sound, transform.TransformPoint(one.At + Vector3.up * 0.15f), volume, pitch);

        void Do(Animal one, Doing doing, string clip, float seconds)
        {
            (one.Again, one.Clip) = (one.Clip != clip || doing != one.Doing, clip);
            if (one.Doing != doing) one.Since = Time.time;
            (one.Doing, one.Until) = (doing, Time.time + seconds);
        }

        /// <summary>It's finished what it was told to do. The body only knows about what it was last shown doing, which could be the thing before.</summary>
        static bool IsDone(Animal one) => one.Body.Done && !one.Again && (one.Body.Clip == one.Clip || !one.Body.Can(one.Clip));

        static readonly string[] Pastimes = { "idle", "eat", "eat", "sniff" };

        void Mind(Animal one)
        {
            string clip = Pastimes[Random.Range(0, Pastimes.Length)];
            if (!one.Body.Can(clip) || one.Kind.Name == "snake") clip = "idle";
            Do(one, Doing.Minding, clip, clip == "eat" && one.Kind.Name == "toad" ? 0.7f : Random.Range(2f, 5f));
        }

        /// <summary>How close it'll let you get. Creeping up on something works.</summary>
        float Bravery(Animal one) => one.Kind.Shy * (_speed < 0.4f ? 0.45f : _speed < 2.1f ? 0.6f : _speed > 4.5f ? 1.5f : 1);

        void Act(Animal one, Vector3 me, float away, float dt)
        {
            string name = one.Kind.Name;
            float moved = 0;
            if (!one.Perched && one.Doing != Doing.Hiding && _street.Traffic.WayOut(one.At) is { } way) Scatter(one, way);
            bool wild = one.Doing == Doing.Minding || one.Doing == Doing.Going;
            if (wild && away < Bravery(one) && me.y < 8) Startle(one, me, away);
            else if (wild)
            {
                if (Time.time > one.NextSound) Chat(one);
                if (Time.time > one.Until)
                {
                    if (one.Doing == Doing.Going || one.Perched || Random.value < 0.5f) Mind(one);
                    else
                    {
                        var goal = one.At + Quaternion.Euler(0, one.Yaw + Random.Range(-100f, 100f), 0) * Vector3.forward * Random.Range(1f, 4f);
                        if (_street.CoverAt(goal) is var there && there >= Cover.Paved && (there > Cover.Paved || one.Kind.From == Cover.Paved))
                        {
                            one.Goal = goal;
                            Do(one, Doing.Going, "walk", 9);
                        }
                        else Mind(one);
                    }
                }
                if (one.Doing == Doing.Going)
                {
                    var to = Flat(one.Goal - one.At);
                    if (to.magnitude < 0.1f) Mind(one);
                    else moved = Go(one, to.normalized, one.Kind.Walk, 200, dt);
                }
            }
            float time = Time.time - one.Since; // after they've been startled, or it's how long they'd been minding their own business
            switch (one.Doing)
            {
                case Doing.Warning: Warn(one, me, away, time, dt); break;
                case Doing.Hiding: Hide(one, away, time); break;
                case Doing.Running:
                    if (one.Clip == "startle" && !IsDone(one) && time < 0.5f) break; // still working out which way
                    if (one.Clip != "flap" || time > 0.6f) one.Clip = "run"; // a chicken makes a fuss first, on its way
                    var from = Flat(one.At - me).normalized;
                    if (Time.time > one.Turned) one.Way = Quaternion.Euler(0, Random.Range(-35f, 35f), 0) * from;
                    if (Time.time > one.Turned) one.Turned = Time.time + Random.Range(0.6f, 1.3f);
                    moved = Go(one, one.Way, Time.time < one.Hurries ? Mathf.Max(one.Kind.Run, 2) : one.Kind.Run, 540, dt);
                    if (away > Bravery(one) + 10 && time > 4) Mind(one);
                    break;
                case Doing.Flying:
                    if (time < 0.32f) break; // its feet are still on the ground
                    if (one.Clip == "takeoff" && IsDone(one) || time > 0.8f) one.Clip = "fly";
                    if (!one.Flown || Time.time > one.NextSound && time < 3)
                    {
                        one.Flown = true;
                        one.NextSound = Time.time + (name == "songbird" ? 0.6f : 0.3f);
                        Say(one, name == "songbird" ? "wings_small" : "wings_big");
                    }
                    one.At += (one.Way * Mathf.Min(7, 1 + time * 5) + Vector3.up * Mathf.Min(3.2f, time * 3)) * dt;
                    one.Yaw = Mathf.MoveTowardsAngle(one.Yaw, YawOf(one.Way), 400 * dt);
                    break;
            }
            float pace = one.Clip == "walk" ? moved / (one.Kind.Step * one.Kind.Size) : one.Clip == "run" ? moved / (one.Kind.Stride * one.Kind.Size) : -1;
            one.Body.transform.SetLocalPositionAndRotation(one.At, Quaternion.Euler(0, one.Yaw, 0));
            // Steps go by how far it's gone, and never so fast that they're a blur. Everything else goes by the clock.
            one.Body.Show(one.Clip, pace < 0 ? dt : Mathf.Min(pace * LengthOf(one), dt * 2.2f), one.Again);
            one.Again = false;
        }

        static float LengthOf(Animal one) => one.Clip == "walk" ? one.Kind.Name switch { "songbird" => 0.33f, "raccoon" or "opossum" or "skunk" => 1, "turtle" => 1.5f, "snake" => 1.33f, "toad" => 0.7f, _ => 0.8f }
            : one.Kind.Name switch { "raccoon" or "opossum" or "skunk" or "snake" => 0.53f, "turtle" => 0.73f, "toad" => 0.47f, "songbird" or "crow" or "pigeon" or "chicken" => 0.33f, _ => 0.4f };

        /// <summary>A step that way, or around whatever's there. Returns how far it got.</summary>
        float Go(Animal one, Vector3 way, float speed, float turning, float dt)
        {
            one.Yaw = Mathf.MoveTowardsAngle(one.Yaw, YawOf(way), turning * dt);
            var step = Quaternion.Euler(0, one.Yaw, 0) * Vector3.forward * speed * dt;
            if (_street.CoverAt(one.At + step + step.normalized * 0.3f) != Cover.Building)
            {
                one.At += step;
                return step.magnitude;
            }
            one.Way = Quaternion.Euler(0, Random.value < 0.5f ? 100 : -100, 0) * one.Way;
            one.Turned = Time.time + 0.8f;
            if (one.Doing == Doing.Going) Mind(one);
            return 0;
        }

        void Chat(Animal one)
        {
            one.NextSound = Time.time + Random.Range(9f, 26f);
            switch (one.Kind.Name)
            {
                case "songbird": Say(one, one.Body.Coat); Do(one, Doing.Minding, "sing", 1.5f); break;
                case "pigeon": Say(one, "pigeon_coo"); Do(one, Doing.Minding, "sing", 1.5f); break;
                case "crow": StartCoroutine(Thrice(one, "crow_caw", 0.07f, 0.43f, 0.79f)); Do(one, Doing.Minding, "caw", 1.2f); break;
                case "toad": StartCoroutine(Thrice(one, "toad_croak", 0.12f, 0.75f)); Do(one, Doing.Minding, "croak", 1.5f); break;
                case "chicken": Say(one, "chicken_cluck"); Do(one, Doing.Minding, "cluck", 1); break;
                case "squirrel": Say(one, "squirrel_chatter", 0.7f); break;
                case "chipmunk": Say(one, "small_nibble"); break;
                case "raccoon": Say(one, "raccoon_chitter", 0.7f); break;
                case "rat": Say(one, "rat_squeak"); break;
            }
            if (one.Kind.Name != "songbird" && _street.CoverAt(one.At) >= Cover.Long) Say(one, "grass_rustle", 0.7f);
        }

        System.Collections.IEnumerator Thrice(Animal one, string sound, params float[] at)
        {
            float gone = 0;
            foreach (float when in at)
            {
                yield return new WaitForSeconds(when - gone);
                gone = when;
                if (one.Body) Say(one, sound);
            }
        }

        System.Collections.IEnumerator Spray(Animal one, float when)
        {
            yield return new WaitForSeconds(when);
            if (!one.Body) yield break;
            var way = Quaternion.Euler(0, one.Yaw + 180, 0) * Vector3.forward; // out from under the tail
            Burst.Skunk(transform, transform.TransformPoint(one.At + way * 0.2f + Vector3.up * 0.22f), transform.TransformDirection(way));
        }

        void Startle(Animal one, Vector3 me, float away)
        {
            one.Way = Quaternion.Euler(0, Random.Range(-40f, 40f), 0) * Flat(one.At - me).normalized;
            one.Turned = Time.time + 1;
            bool grown = _street.CoverAt(one.At) >= Cover.Long;
            if (one.Kind.Flies)
            {
                one.Perched = false;
                Do(one, Doing.Flying, "takeoff", 9);
                Say(one, "bird_startle");
                return;
            }
            switch (one.Kind.Name)
            {
                case "raccoon":
                    Do(one, Doing.Warning, "alert", 1.2f);
                    Say(one, "raccoon_chitter");
                    return;
                case "skunk":
                    Do(one, Doing.Warning, "alert", 1.8f);
                    Say(one, "skunk_stomp");
                    return;
                case "opossum" when away < 3.2f:
                    Do(one, Doing.Hiding, "play_dead", 6);
                    StartCoroutine(Thrice(one, "opossum_faint", 0.8f));
                    return;
                case "opossum":
                    Do(one, Doing.Warning, "hiss", 1.5f);
                    Say(one, "opossum_hiss");
                    return;
                case "turtle":
                    Do(one, Doing.Hiding, "hide", 6);
                    Say(one, "turtle_hide");
                    return;
                case "snake":
                    (one.Bites, one.Bit, one.StruckAt) = (false, false, -99);
                    Do(one, Doing.Warning, "rise", 30);
                    Say(one, one.Body.Coat == "snake_rattlesnake" ? "snake_rattle_start" : "snake_hiss");
                    return;
                case "groundhog": Say(one, "groundhog_whistle"); break;
                case "rabbit": Say(one, "rabbit_thump"); break;
                case "squirrel": Say(one, "squirrel_chatter"); break;
                case "chipmunk": Say(one, "squirrel_chatter", 0.8f, 0.4f); break;
                case "rat": Say(one, "rat_squeak"); break;
                case "chicken":
                    Say(one, "chicken_panic");
                    Do(one, Doing.Running, "flap", 9);
                    return;
            }
            Bolt(one, grown);
        }

        /// <summary>There's a car coming. Nobody stands their ground against one of those, and there's no time to think about it. (Issue 105)</summary>
        void Scatter(Animal one, Vector3 way)
        {
            if (one.Loop) Destroy(one.Loop.gameObject);
            one.Loop = null;
            if (one.Doing == Doing.Flying)
            {
                if (one.At.y < 2.5f) one.Way = way;
                return;
            }
            (one.Way, one.Turned, one.Hurries) = (way, Time.time + 0.8f, Time.time + 0.8f);
            if (one.Kind.Flies)
            {
                Do(one, Doing.Flying, "takeoff", 9);
                Say(one, "bird_startle");
            }
            else if (one.Doing != Doing.Running)
            {
                Do(one, Doing.Running, "run", 9);
                Say(one, one.Kind.Name == "chicken" ? "chicken_panic" : "small_scurry");
            }
            else if (one.Clip == "startle") one.Clip = "run";
        }

        void Bolt(Animal one, bool grown)
        {
            Do(one, Doing.Running, one.Body.Can("startle") ? "startle" : "run", 9);
            if (one.Kind.Name != "toad") Say(one, grown ? "grass_rustle" : one.Kind.Name == "snake" ? "snake_slither" : "small_scurry");
        }

        /// <summary>It's standing its ground, for now.</summary>
        void Warn(Animal one, Vector3 me, float away, float time, float dt)
        {
            float toMe = YawOf(me - one.At);
            string name = one.Kind.Name;
            if (one.Clip == "spray")
            {
                if (IsDone(one)) Bolt(one, false);
                return;
            }
            one.Yaw = Mathf.MoveTowardsAngle(one.Yaw, toMe, 260 * dt);
            if (name == "snake")
            {
                bool rattles = one.Body.Coat == "snake_rattlesnake";
                if (one.Clip is "rise" or "strike" && IsDone(one)) one.Clip = "alert";
                if (rattles && !one.Loop) one.Loop = Sounds.Loop("snake_rattle", one.Body.transform, Vector3.up * 0.1f);
                if (one.Loop && one.Loop.clip && one.Loop.isPlaying != (one.Clip != "rise")) one.Loop.Play();
                if (one.Clip == "strike")
                {
                    if (!one.Bites || Time.time < one.StruckAt + BitesIn) return;
                    one.Bites = false;
                    if (away > BitesTo || !_walker || !_walker.CanBeBitten) return;
                    one.Bit = true;
                    _walker.KnockDown();
                    return;
                }
                if (!one.Bit && away < StrikesAt && time > 0.6f && Time.time > one.StruckAt + BetweenStrikes && _walker && _walker.CanBeBitten)
                {
                    (one.Bites, one.Again, one.StruckAt, one.Clip) = (true, true, Time.time, "strike");
                    Say(one, "snake_strike");
                    return;
                }
                if (!one.Bit && away < one.Kind.Shy + 1 && time < 9) return;
                if (one.Loop) Destroy(one.Loop.gameObject);
                one.Loop = null;
                Bolt(one, true);
                return;
            }
            if (name == "skunk" && away < 2.4f && time > 0.7f)
            {
                one.Yaw = toMe + 180; // the end that matters
                (one.Clip, one.Again) = ("spray", true);
                StartCoroutine(Thrice(one, "skunk_spray", 0.55f));
                StartCoroutine(Spray(one, 0.55f));
                return;
            }
            if (Time.time > one.Until) Bolt(one, _street.CoverAt(one.At) >= Cover.Long);
        }

        /// <summary>It isn't here. You can't see it. You can go now.</summary>
        void Hide(Animal one, float away, float time)
        {
            bool turtle = one.Kind.Name == "turtle";
            if ((one.Clip == "hide" || one.Clip == "play_dead") && IsDone(one)) one.Clip = turtle ? "hidden" : "dead";
            if (away < (turtle ? 4.5f : 7)) one.Until = Time.time + 3;
            if (Time.time < one.Until || time < 2) return;
            if (!turtle) Bolt(one, false);
            else if (one.Clip != "come_out") (one.Clip, one.Again) = ("come_out", true);
            else if (IsDone(one)) Mind(one);
        }
    }
}
