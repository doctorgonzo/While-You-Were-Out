using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Whoever lives in a cage, on a cat tree, or in a tank. They're there for company, and don't change how a break-in goes. (0.8.9)</summary>
    public sealed class HousePet : MonoBehaviour
    {
        const float Near = 14, Turn = 6; // seconds until it does something else

        static Vector3 _eyes;
        static bool _stranger, _night;
        static int _lookedAt = -99;
        static double _clock;

        HouseView _house;
        string _home, _coat;
        int _spot;
        CritterBody _body;
        string _doing = "idle";
        float _until, _nextWord, _nextLook;
        bool _again;
        AudioSource _loop;
        string _looping;

        /// <summary>Where whoever's playing is looking from, and whether they've any business being there.</summary>
        public static void LookFrom(Vector3 eyes, bool stranger, bool night, System.DateTime town) =>
            (_eyes, _stranger, _night, _lookedAt, _clock) = (eyes, stranger, night, Time.frameCount, town.Ticks / (double)System.TimeSpan.TicksPerSecond);

        public static void MoveIn(HouseView house, Transform root, Placed home)
        {
            string coat = Pets.CoatOf(home);
            if (coat == null) return;
            var (at, yaw) = home.Id switch
            {
                Pets.Cage => (new Vector3(0, 0.95f, 0), 0f), Pets.Stand => (new Vector3(0, 1, 0), 0), Pets.CatBed => (new Vector3(0, 0.05f, 0), 90),
                Pets.CatTree => (new Vector3(0.14f, 1.36f, -0.1f), 0), _ => (new Vector3(0, 0.06f, 0), 0),
            };
            var pet = new GameObject("Pet").AddComponent<HousePet>();
            pet.transform.SetParent(root, false);
            pet.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            (pet._house, pet._place, pet._home, pet._coat, pet._spot) = (house, home, home.Id, coat, Pets.SpotOf(home));
        }

        static readonly System.Collections.Generic.List<HousePet> All = new System.Collections.Generic.List<HousePet>();
        Placed _place;
        float _pettedTill;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>What a cat's called, once somebody's named it.</summary>
        public string Called => _place?.Called ?? "the cat";

        /// <summary>The top of its head, about.</summary>
        public Vector3 Head => transform.position + transform.forward * 0.1f + Vector3.up * 0.2f;

        /// <summary>The cat somebody's looking at, if there's one near enough to pet, or null. (Issue 79)</summary>
        public static HousePet CatBefore(Transform eyes, float reach)
        {
            HousePet found = null;
            float best = 0.85f;
            foreach (var pet in All)
            {
                if (!Pets.HasCat(pet._place) || !pet._body) continue;
                var way = pet.Head - eyes.position;
                float facing = Vector3.Dot(eyes.forward, way.normalized);
                if (way.magnitude > reach || facing < best) continue;
                // What it's lying on doesn't count as being in the way.
                if (Physics.Raycast(eyes.position, way, out var hit, way.magnitude - 0.1f, 1 << Layers.Solid, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(pet.transform.parent)) continue;
                (found, best) = (pet, facing);
            }
            return found;
        }

        /// <summary>It likes that, whoever you are.</summary>
        public void Pet(float seconds)
        {
            Do("happy", seconds);
            _pettedTill = Time.time + seconds;
            _nextWord = Time.time + seconds + 12;
        }

        bool IsMuted => _house && _house.DogIsMuted || _lookedAt < Time.frameCount - 2;

        void Say(string sound, float volume = 1)
        {
            if (!IsMuted) Sounds.PlayVaried(sound, transform.position + Vector3.up * 0.15f, volume, 0.03f);
        }

        void Hum(string sound, bool on)
        {
            on &= !IsMuted;
            if (on && _looping != sound)
            {
                if (_loop) Destroy(_loop.gameObject);
                _loop = Sounds.Loop(sound, transform, Vector3.up * 0.1f);
                _looping = sound;
            }
            if (!_loop || !_loop.clip || _loop.isPlaying == on) return;
            if (on) _loop.Play();
            else _loop.Stop();
        }

        void Do(string clip, float seconds)
        {
            (_doing, _until, _again) = (clip, Time.time + seconds, true);
        }

        void Update()
        {
            bool watched = _lookedAt >= Time.frameCount - 2;
            float away = watched ? Vector3.Distance(_eyes, transform.position) : 5;
            if (!_body)
            {
                if (away > Near || Time.time < _nextLook) return;
                _nextLook = Time.time + 1;
                _body = CritterBody.Make(_coat, transform);
                if (!_body) return;
                Do(Resting, 0);
            }
            if (away > Near * 2 || !_body.Seen && (away > 6 || !watched)) return; // on a tape or the menu nobody says how far off it is
            if (Time.time > _until) Think(away);
            React(away);
            _body.Show(_doing, Time.deltaTime, _again);
            _again = false;
        }

        bool IsBird => _home == Pets.Cage || _home == Pets.Stand;
        string Resting => IsBird && _night || _home == Pets.CatBed ? "sleep" : "idle";

        /// <summary>What it does by itself goes by the town's clock, so it's the same for everybody who's looking.</summary>
        void Think(float away)
        {
            var (roll, along) = Pets.Mood(_spot, _clock, Turn);
            float left = Turn - along;
            bool begins = along < 0.5f; // the short ones are only done from the start
            if (IsBird)
            {
                if (_night && away > 4) Do("sleep", left);
                else if (roll < 0.45f || !begins) Do("idle", left);
                else if (roll < 0.65f) Do("preen", 2.5f);
                else if (roll < 0.8f) Do("dance", 2.4f);
                else
                {
                    Do("talk", 2);
                    if (_body.Kind == "parakeet") Say("parakeet_chirp");
                    else Say(roll < 0.88f ? "parrot_mumble" : roll < 0.92f ? "parrot_wolf_whistle" : roll < 0.96f ? "parrot_talk_pretty_bird" : "parrot_talk_not_home");
                }
            }
            else if (_home == Pets.Tank) Do("idle", left);
            else if (_home == Pets.CatBed) Do(roll < 0.85f ? "sleep" : "groom", left);
            else Do(roll < 0.4f ? "sleep" : roll < 0.7f ? "sit" : "groom", left);
        }

        void React(float away)
        {
            if (IsMuted)
            {
                Hum(_looping, false); // or it'd purr on, with nobody there to stop it
                return;
            }
            if (_home == Pets.Tank)
            {
                // It can't get at anybody, but it likes to be asked.
                bool up = _doing == "alert" || _doing == "rise";
                bool rattles = _coat == "snake_rattlesnake";
                if (away < 2.2f && !up)
                {
                    Do("rise", 0.4f);
                    Say(rattles ? "snake_rattle_start" : "snake_hiss");
                }
                else if (up && away < 2.8f) (_doing, _until) = (_body.Done || _doing == "alert" ? "alert" : "rise", Time.time + 0.5f);
                Hum("snake_rattle", rattles && _doing == "alert");
                return;
            }
            if (!IsBird) Hum("cat_purr", (!_stranger || Time.time < _pettedTill) && away < 2.5f && _doing != "hiss");
            if (Time.time < _nextWord) return;
            if (IsBird && away < 5)
            {
                _nextWord = Time.time + Random.Range(9f, 14f);
                if (_body.Kind == "parakeet")
                {
                    Do("alert", 1.5f);
                    Say("parakeet_chirp");
                    if (_stranger && _home == Pets.Cage) Say("cage_rattle");
                    return;
                }
                // There's no room in a cage to spread its wings.
                bool out_ = _home == Pets.Stand && _stranger && Random.value < 0.5f;
                Do(out_ ? "squawk" : "talk", out_ ? 1 : 2);
                Say(out_ ? "parrot_squawk" : _stranger ? Random.value < 0.6f ? "parrot_talk_burglar" : "parrot_talk_whos_there" : "parrot_talk_hello");
            }
            else if (!IsBird && away < 2.5f)
            {
                _nextWord = Time.time + Random.Range(14f, 26f);
                if (_stranger) Do("hiss", 1.2f);
                else Do("meow", 0.9f);
                Say(_stranger ? "cat_hiss" : "cat_meow");
            }
        }
    }
}
