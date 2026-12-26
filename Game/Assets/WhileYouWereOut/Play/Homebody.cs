using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// You, just being at home: what there is to do with your windows, your TV and your alarm panel, and where
    /// somebody looking in would see you. The walking around is the same as a burglar's.
    /// </summary>
    public sealed class Homebody : MonoBehaviour
    {
        /// <summary>What can be done with something. E is the first one and R is the other.</summary>
        public struct Offered
        {
            public string Prompt, OtherPrompt;
            public Action Use, Other;
            public float Hold; // seconds E has to be held, or 0 for a press
        }

        HashSet<Tile> _enclosed;
        Neighborhood _street;
        OnlineHouse _home;
        BreakIn _job;
        RobberPlayer _player;
        StreetPlayer.Pose _van;

        /// <summary>The server's put your van somewhere else.</summary>
        public void PutVan(StreetPlayer.Pose to)
        {
            _van = to;
            var van = transform.Find(StreetPlayer.Yours);
            if (van) van.SetLocalPositionAndRotation(to.At, Quaternion.Euler(0, to.Yaw, 0));
        }
        bool _asking;

        /// <summary>There's something on tape.</summary>
        public bool HasTapes { get; set; }

        /// <summary>There's one you haven't watched. It doesn't say what's on it.</summary>
        public bool HasNewTape { get; set; }

        /// <summary>It's already in the TV, so it doesn't have to come off a shelf.</summary>
        public bool IsTapeIn { get; set; }

        /// <summary>The window or front door you want to look out of, if any.</summary>
        public Edge? WantsLook { get; set; }
        public bool WantsTapes { get; private set; }
        public bool WantsBoard { get; set; }
        public bool WantsShelf { get; set; }

        /// <summary>The tape in your hand, or null.</summary>
        public OnlineHouse.Taped Carried { get; private set; }
        GameObject _inHand;

        public void Carry(OnlineHouse.Taped tape)
        {
            if (_inHand) Destroy(_inHand);
            Carried = tape;
            if (tape == null) return;
            _inHand = new GameObject("Tape");
            _inHand.transform.SetParent(_player.Eyes.transform, false);
            _inHand.transform.SetLocalPositionAndRotation(new Vector3(0.2f, -0.17f, 0.42f), Quaternion.Euler(-62, -14, 4));
            if (!HouseView.AddProp("vhs_tape", _inHand.transform, Layers.Robber))
            {
                Look.Box("Case", _inHand.transform, Vector3.zero, new Vector3(0.19f, 0.025f, 0.105f), new Color(0.09f, 0.09f, 0.1f), Layers.Robber, collides: false);
                Look.Box("Label", _inHand.transform, new Vector3(0, 0.0135f, 0), new Vector3(0.13f, 0.002f, 0.05f), new Color(0.93f, 0.91f, 0.82f), Layers.Robber, collides: false);
            }
            foreach (var c in _inHand.GetComponentsInChildren<Collider>()) Destroy(c);
        }

        bool Has(string id) => _job.House.Loot.Any(l => l.Id == id && l.Inside == null) || _job.House.Furniture.Any(f => f.Id == id);

        Offered OfferVcr()
        {
            if (_job.Visiting || Carried == null) return default;
            if (!_job.Powered) return new Offered { Prompt = "There's no power. Is the breaker box off?" };
            if (!_job.House.Loot.Any(l => Appliance.Of(l.Id) is { IsTv: true })) return new Offered { Prompt = "You need a TV to watch it on" };
            return new Offered { Prompt = "Put the tape in", Use = PutIn };
        }

        /// <summary>You've picked up one of the phones, to call somebody or because it was ringing.</summary>
        public bool WantsPhone { get; set; }

        /// <summary>You're reading what the alarm wrote down. Without a TV, that's all there is.</summary>
        public bool WantsLog { get; set; }

        /// <summary>Carrying your things about.</summary>
        public Arranging Arranging { get; private set; }

        /// <summary>For when something can't be done.</summary>
        public Action<string> Tell = _ => { };

        /// <summary>You need a front door, with a room behind it.</summary>
        public static bool CanLive(HouseLayout house) => house.TryGetFrontDoor(out _, out _);

        /// <summary>Your camera roll on the TV.</summary>
        public PhotoChannel Photos { get; private set; }

        /// <param name="built">How everything was before anybody broke anything, burglars who are still here included.</param>
        public static Homebody Open(Neighborhood street, OnlineHouse home, RobberPlayer player, StreetPlayer.Pose van, EntityState[] built)
        {
            var homebody = new GameObject("Home").AddComponent<Homebody>();
            homebody.transform.SetParent(street.transform, false);
            (homebody._street, homebody._home, homebody._player, homebody._van) = (street, home, player, van);
            homebody._job = street.Mine.Job;
            homebody._built = built;
            homebody.Arranging = new Arranging(homebody._job, street.Mine.View, homebody.transform);
            homebody._enclosed = homebody._job.House.Enclosed();
            LiveCameras.Open(homebody._job.House, street.Mine.View, homebody.transform);
            TapeLight.Open(street.Mine.View, homebody, () => homebody._job.Powered);
            homebody.Photos = PhotoChannel.Open(street.Mine.View, homebody.transform, player, home?.Id ?? "offline", street.NameOfLot);
            return homebody;
        }

        bool IsOnOutside(Edge e) => _enclosed.Contains(e.Front) != _enclosed.Contains(e.Back);

        /// <summary>From a window into the house.</summary>
        public Vector3 Inward(Edge window) => (_enclosed.Contains(window.Front) ? window.Normal : -window.Normal).ToUnity();

        /// <summary>Whether you're on the house's side of a door or window, not out in the yard.</summary>
        bool IsInsideOf(Edge opening) => Vector3.Dot(_job.States[_job.Me.Id].Position.ToUnity() - opening.Center.ToUnity(), Inward(opening)) > 0;

        FurnitureDef Covering(Edge window) => Front.CoveringOn(_job.House, Front.NameOf(window));

        /// <summary>"blinds" or "curtains", or null for a bare window.</summary>
        public string CoveringName(Edge window) => Covering(window) is { } hung ? Catalog.Find(hung.Id).Name.ToLowerInvariant() : null;

        public bool IsCovered(Edge window) => Covering(window) is { } hung && Catalog.Find(hung.Id).IsShut;

        // Fixing what a burglar broke

        internal const float HammerFor = 2.5f;
        bool _fixing;
        EntityState[] _built; // how everything was before anybody broke anything
        Dictionary<int, string> _broken = new Dictionary<int, string>(); // entity to its leftover key
        IReadOnlyDictionary<string, EntityState> _shown;

        /// <summary>Something to say while hammering, or after, like "Not enough cash for the glass". Null for nothing.</summary>
        public string Said { get; private set; }
        float _saidUntil;
        bool _failed;

        /// <summary>What's said is why it didn't work, so nothing should be in its way.</summary>
        public bool Failed => _failed && Said != null;

        Offered OfferRepair(int entity, string key)
        {
            if (_fixing) return new Offered { Prompt = "Hammering..." };
            var kind = Leftovers.KindOf(key);
            int cost = Leftovers.RepairCost(kind);
            if (_home.Purse.Cash < cost) return new Offered { Prompt = $"{Leftovers.RepairPrompt(kind)}: you need ${cost} for materials" };
            return new Offered { Prompt = Leftovers.HoldPrompt(kind), Use = () => Finish(key), Hold = HammerFor };
        }

        void Update()
        {
            if (Time.time > _saidUntil) Said = null;
            if (_home != null && !ReferenceEquals(_shown, _home.Damage))
            {
                _shown = _home.Damage;
                _broken = Leftovers.Show(_job, _built, _shown);
                MarkGaps();
            }
            if (_home != null && _piles != _home.Piles) _job.HearPiles(_piles = _home.Piles, moved: true);
        }

        readonly List<GameObject> _gaps = new List<GameObject>();

        /// <summary>
        /// A door that's gone leaves nothing to look at, so there was no way to fix one. These can be looked at and walked through, and
        /// they're only there for the owner, so a burglar's never offered an empty doorway.
        /// </summary>
        void MarkGaps()
        {
            foreach (var old in _gaps) if (old) Destroy(old);
            _gaps.Clear();
            if (_job.Visiting) return;
            foreach (int id in _broken.Keys)
            {
                if (!(Leftovers.GapOf(_job, id) is var (center, size, yaw))) continue;
                var gap = new GameObject("Gap") { layer = Layers.Touchable };
                gap.transform.SetParent(_street.Mine.View.transform, false);
                gap.transform.SetLocalPositionAndRotation(center.ToUnity(), Quaternion.Euler(0, yaw, 0));
                var box = gap.AddComponent<BoxCollider>();
                (box.isTrigger, box.size) = (true, size.ToUnity());
                gap.AddComponent<Usable>().Entity = id;
                _gaps.Add(gap);
            }
        }

        string _piles = "";

        Offered OfferTools(int id)
        {
            if (_job.Visiting || !(_job.PileOf(id) is ToolPile pile)) return default;
            if (pile.Only != 0) return new Offered { Prompt = "A new player's tools. Only they can take them" };
            return new Offered { Prompt = "Take " + Toolbelt.Describe(pile.Tools), Use = () => Finish(() => _home.TakeTools(id), "On your bench", "take") };
        }

        void Finish(string key)
        {
            Finish(() => _home.Repair(key), "Good as new", "repair_done");
        }

        async void Finish(Func<System.Threading.Tasks.Task> what, string said, string sound)
        {
            if (_fixing) return;
            _fixing = true;
            try
            {
                await what();
                if (!this) return;
                (Said, _saidUntil, _failed) = (said, Time.time + 2, false);
                Sounds.PlayFlat(sound);
            }
            catch (Exception e)
            {
                if (!this) return;
                (Said, _failed, _saidUntil) = (e is Online.Refused ? e.Message : "Couldn't reach the server. Try again", true, Time.time + 3);
            }
            finally
            {
                _fixing = false;
            }
        }

        /// <summary>What you could do with what you're looking at.</summary>
        public Offered Offer(Usable target)
        {
            if (target.Entity == Usable.Panel) return OfferPanel();
            if (target.Entity == Usable.Frame) return OfferFrame(target.GetComponent<PictureFrame>());
            if (target.Entity == Usable.Board) return _job.Visiting ? default : new Offered { Prompt = "Look at the board", Use = () => WantsBoard = true };
            if (target.Entity == Usable.Shelf)
                return _job.Visiting ? default : Carried != null ? new Offered { Prompt = "Put the tape back", Use = () => { Carry(null); Sounds.PlayFlat("tape_put_back"); } }
                    : new Offered { Prompt = "Go through your tapes", Use = () => WantsShelf = true };
            if (target.Entity == Usable.Tools) return OfferTools(target.Pile);
            if (target.Entity <= 0) return default;
            if (!_job.Visiting && Leftovers.LookedAt(_job, _broken, target.Entity) is string key) return OfferRepair(target.Entity, key);
            if (_job.ApplianceAt(target.Entity) is int appliance and >= 0) return OfferAppliance(appliance);
            var info = _job.Entities[target.Entity];
            // With a burglar in the house too. That's what 911's for.
            if (info.Kind == EntityKind.Loot && Catalog.IsPhone(_job.House.Loot[info.Index].Id) && _job.StateOf(EntityKind.Loot, info.Index) == LootState.Loose)
                return new Offered { Prompt = _street.Passersby && _street.Passersby.Rings(_street.NumberOf(_street.Mine)) ? "Answer the phone" : "Use the phone", Use = () => WantsPhone = true };
            if (_job.Visiting || _job.HandsOff && info.Kind == EntityKind.Loot && _job.House.Loot[info.Index].IsSafe) return default;
            switch (info.Kind)
            {
                case EntityKind.Window when IsOnOutside(_job.Windows[info.Index]) && IsInsideOf(_job.Windows[info.Index]):
                    var window = _job.Windows[info.Index];
                    var offer = new Offered { Prompt = IsCovered(window) ? "Peek through the " + CoveringName(window) : "Look out", Use = () => WantsLook = window };
                    if (CoveringName(window) is string hung) (offer.OtherPrompt, offer.Other) = ((IsCovered(window) ? "Open the " : "Shut the ") + hung, () => TurnBlinds(window));
                    return offer;
                case EntityKind.Door when _job.Doors[info.Index].Kind == EdgeKind.FrontDoor && _job.StateOf(EntityKind.Door, info.Index) == DoorState.Shut && IsInsideOf(_job.Doors[info.Index]):
                    var door = _job.Doors[info.Index];
                    return new Offered { OtherPrompt = "Look through the peephole", Other = () => WantsLook = door };
                case EntityKind.Loot when _job.House.Loot[info.Index].Id == "vcr": return OfferVcr();
                case EntityKind.Loot when _job.House.Loot[info.Index].IsSafe:
                    var (prompt, turn) = Arranging.OfferSafe(info.Index, target.transform);
                    return new Offered { Prompt = prompt, Use = turn };
                default: return default;
            }
        }

        bool _hanging;

        /// <summary>A frame on your wall takes whichever photo is up on your TV.</summary>
        Offered OfferFrame(PictureFrame frame)
        {
            if (!frame || _job.Visiting || _home == null || _hanging) return default;
            string file = Photos ? Photos.ShownFile : null;
            if (file == null) return new Offered { Prompt = "Put a photo up on the TV to hang it here" };
            if (!System.IO.File.Exists(PhotoAlbum.ShotOf(file))) return new Offered { Prompt = "That photo can't be hung" }; // from before 2026-12-25, or the server wasn't there
            return new Offered { Prompt = "Hang the photo that's on the TV", Use = () => Hang(frame, file) };
        }

        async void Hang(PictureFrame frame, string file)
        {
            _hanging = true;
            try
            {
                string shot = System.IO.File.ReadAllText(PhotoAlbum.ShotOf(file));
                int photo = await _home.HangPhoto(frame.Name, shot);
                if (!this || !frame) return;
                frame.Placed.Left = photo;
                frame.Show(photo); // drawn again, so you see just what everybody else will
                Sounds.Play("photo_flip", frame.transform.position);
            }
            catch (Exception e) when (e is System.IO.IOException || Online.Unreachable(e) || e is Online.Refused)
            {
                Debug.LogWarning("Couldn't hang the photo: " + e.Message);
            }
            finally
            {
                _hanging = false;
            }
        }

        Offered OfferAppliance(int index)
        {
            var kind = _job.KindOf(index);
            if (!_job.CanUse(index)) return default;
            int state = _job.StateOf(EntityKind.Appliance, index);
            bool on = (state & Appliance.On) != 0, powered = !kind.Electric || _job.Powered;
            void Turn()
            {
                if (_job.TryUse(index)) Remember(index);
            }
            var offer = new Offered();
            if (kind.Runs && powered && (!on || kind.TurnOff != null)) (offer.Prompt, offer.Use) = (on ? kind.TurnOff : kind.TurnOn, Turn);
            if (kind.IsTv && powered && !_job.Visiting)
            {
                // Past the last channel, it's off.
                int next = Appliance.ChannelOf(state) % TvScreen.ChannelCount + 1;
                if (on && next < TvScreen.ChannelCount) (offer.Prompt, offer.Use) = ("Change the channel", () =>
                {
                    if (!_job.TryChangeChannel(index, next)) return;
                    Sounds.Play("switch_flip", _player.Frame.InWorld(_job.Appliances[index].Position));
                    Remember(index);
                });
                else if (!on) offer.Use = () =>
                {
                    if (_job.TryChangeChannel(index, 0)) Remember(index);
                };
                if (Carried != null && !Has("vcr")) (offer.OtherPrompt, offer.Other) = ("Put the tape in", PutIn); // it has a slot of its own
                else if (HasTapes) (offer.OtherPrompt, offer.Other) = (HasNewTape ? "Play the new tape" : "Play your tapes", PlayTapes);
                else if (on && next < TvScreen.ChannelCount) (offer.OtherPrompt, offer.Other) = (kind.TurnOff, Turn);
            }
            if (kind.IsRadio && powered && on && !_job.Visiting)
            {
                // Round the dial and back to the first. Turning it off is the other button.
                int next = (Appliance.ChannelOf(state) + 1) % Stations.Count;
                (offer.OtherPrompt, offer.Other) = ("Change to " + Stations.Name(next), () =>
                {
                    if (_job.TryChangeChannel(index, next)) Remember(index);
                });
            }
            if (kind.Hides == null) return offer;
            string door = ((state & Appliance.Open) != 0 ? "Shut the " : "Open the ") + kind.Hides;
            void Open() => _job.TryOpen(index);
            if (kind.Runs) (offer.OtherPrompt, offer.Other) = (door, Open);
            else (offer.Prompt, offer.Use) = (door, Open);
            return offer;
        }

        readonly Dictionary<string, int> _unsaid = new Dictionary<string, int>(); // what's been turned on or off since the server last heard
        bool _saying;

        /// <summary>It stays how you left it, for when you're out and for anyone looking in.</summary>
        async void Remember(int index)
        {
            var thing = _job.Appliances[index];
            if (_job.Visiting || _job.HandsOff || !_job.KindOf(index).Stays) return;
            thing.Left = _job.StateOf(EntityKind.Appliance, index) & ~Appliance.Open;
            if (_home == null)
            {
                Arranging.Done();
                return;
            }
            _unsaid[Appliance.NameOf(thing)] = thing.Left.Value;
            if (_saying) return;
            _saying = true;
            try
            {
                while (_unsaid.Count > 0)
                {
                    var (name, state) = _unsaid.First();
                    _unsaid.Remove(name);
                    await _home.LeaveOn(name, state);
                }
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                // It's saved along with the house next time.
            }
            finally
            {
                _saying = false;
            }
        }

        Offered OfferPanel()
        {
            if (!_job.Powered) return default;
            return new Offered
            {
                Prompt = _job.Disarmed ? "Set the alarm to away" : "Set the alarm to home", Use = TurnPanel,
                OtherPrompt = HasTapes && !_job.Visiting ? "Read the alarm log" : null, Other = () => WantsLog = true,
            };
        }

        void PutIn()
        {
            Sounds.PlayFlat("vcr_insert");
            PlayTapes();
        }

        void PlayTapes() => WantsTapes = HasTapes || Carried != null;

        /// <summary>Does something the server has to hear about first.</summary>
        async void Ask(Func<System.Threading.Tasks.Task> ask, Action then)
        {
            if (_asking) return;
            _asking = true;
            try
            {
                if (_home != null) await ask();
                if (this) then();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Tell(Online.Explain(e));
            }
            finally
            {
                _asking = false;
            }
        }

        /// <summary>Home or away. It stays that way when you leave.</summary>
        public void TurnPanel()
        {
            bool home = !_job.Disarmed;
            if (_job.Visiting)
            {
                if (_job.TrySetPanel(home)) Sounds.Play("panel_beep", _player.Frame.InWorld(_job.House.AlarmPanel));
                return;
            }
            Ask(() => _home.SetPanel(home), () =>
            {
                _job.Disarmed = home;
                Sounds.Play("panel_beep", _player.Frame.InWorld(_job.House.AlarmPanel));
            });
        }

        public void TurnBlinds(Edge window)
        {
            string name = Front.NameOf(window);
            if (Covering(window) == null) return;
            bool shut = !IsCovered(window);
            Ask(() => _home.ChangeFront("blinds", shut, name), () =>
            {
                if (!Front.Pull(_job.House, name, shut)) return;
                _street.Mine.View.Pulled(Covering(window));
                Sounds.Play(shut ? "blinds_shut" : "blinds_open", _player.Frame.InWorld(window.Center) + Vector3.up * 1.5f);
                if (_home == null) Arranging.Done();
            });
        }

        /// <summary>Fills in where you are, for anyone looking in from the street.</summary>
        public void Describe(Passersby.Spot spot)
        {
            var at = _street.transform.InverseTransformPoint(_player.transform.position);
            spot.how = Passersby.AtHome;
            (spot.x, spot.y, spot.z, spot.yaw, spot.pitch) = (at.x, at.y, at.z, _player.Yaw - _street.Turn, _player.Pitch);
            (spot.vanX, spot.vanZ, spot.vanYaw) = (_van.At.x, _van.At.z, _van.Yaw);
            var flags = RobberFlags.None;
            if (_player.Motor.Crouched) flags |= RobberFlags.Crouched;
            if (_job.HasBothHandsFull) flags |= RobberFlags.Carrying;
            if (_player.LightOn) flags |= RobberFlags.Light;
            spot.flags = (int)flags;
            spot.arms = _job.Held >= 0 && !_job.Visiting ? _job.House.Loot[_job.Held].Id : null;
        }
    }
}
