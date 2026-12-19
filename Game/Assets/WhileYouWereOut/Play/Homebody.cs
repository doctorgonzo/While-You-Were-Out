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
        }

        HashSet<Tile> _enclosed;
        Neighborhood _street;
        OnlineHouse _home;
        BreakIn _job;
        RobberPlayer _player;
        StreetPlayer.Pose _van;
        bool _asking;

        /// <summary>There's something on tape. It doesn't say what, or whether it's new.</summary>
        public bool HasTapes { get; set; }

        /// <summary>The window or front door you want to look out of, if any.</summary>
        public Edge? WantsLook { get; set; }
        public bool WantsTapes { get; private set; }

        /// <summary>You're reading what the alarm wrote down. Without a TV, that's all there is.</summary>
        public bool WantsLog { get; set; }

        /// <summary>Carrying your things about.</summary>
        public Arranging Arranging { get; private set; }

        /// <summary>For when something can't be done.</summary>
        public Action<string> Tell = _ => { };

        /// <summary>You need a front door, with a room behind it.</summary>
        public static bool CanLive(HouseLayout house) => house.TryGetFrontDoor(out _, out _);

        public static Homebody Open(Neighborhood street, OnlineHouse home, RobberPlayer player, StreetPlayer.Pose van)
        {
            var homebody = new GameObject("Home").AddComponent<Homebody>();
            homebody.transform.SetParent(street.transform, false);
            (homebody._street, homebody._home, homebody._player, homebody._van) = (street, home, player, van);
            homebody._job = street.Mine.Job;
            homebody.Arranging = new Arranging(homebody._job, street.Mine.View, homebody.transform);
            homebody._enclosed = homebody._job.House.Enclosed();
            return homebody;
        }

        bool IsOnOutside(Edge e) => _enclosed.Contains(e.Front) != _enclosed.Contains(e.Back);

        /// <summary>From a window into the house.</summary>
        public Vector3 Inward(Edge window) => (_enclosed.Contains(window.Front) ? window.Normal : -window.Normal).ToUnity();

        FurnitureDef Covering(Edge window) => Front.CoveringOn(_job.House, Front.NameOf(window));

        /// <summary>"blinds" or "curtains", or null for a bare window.</summary>
        public string CoveringName(Edge window) => Covering(window) is { } hung ? Catalog.Find(hung.Id).Name.ToLowerInvariant() : null;

        public bool IsCovered(Edge window) => Covering(window) is { } hung && Catalog.Find(hung.Id).IsShut;

        /// <summary>What you could do with what you're looking at.</summary>
        public Offered Offer(Usable target)
        {
            if (target.Entity == Usable.Panel) return OfferPanel();
            if (target.Entity <= 0) return default;
            var info = _job.Entities[target.Entity];
            if (_job.Visiting || _job.HandsOff && info.Kind == EntityKind.Loot && _job.House.Loot[info.Index].IsSafe) return default;
            switch (info.Kind)
            {
                case EntityKind.Window when IsOnOutside(_job.Windows[info.Index]):
                    var window = _job.Windows[info.Index];
                    var offer = new Offered { Prompt = IsCovered(window) ? "Peek through the " + CoveringName(window) : "Look out", Use = () => WantsLook = window };
                    if (CoveringName(window) is string hung) (offer.OtherPrompt, offer.Other) = ((IsCovered(window) ? "Open the " : "Shut the ") + hung, () => TurnBlinds(window));
                    return offer;
                case EntityKind.Door when _job.Doors[info.Index].Kind == EdgeKind.FrontDoor && _job.StateOf(EntityKind.Door, info.Index) == DoorState.Shut:
                    var door = _job.Doors[info.Index];
                    return new Offered { OtherPrompt = "Look through the peephole", Other = () => WantsLook = door };
                case EntityKind.Loot when _job.House.Loot[info.Index].IsSafe:
                    var (prompt, turn) = Arranging.OfferSafe(info.Index, target.transform);
                    return new Offered { Prompt = prompt, Use = turn };
                case EntityKind.Loot when _job.Powered && target.GetComponentInChildren<TvScreen>() is TvScreen tv && tv:
                    return new Offered
                    {
                        Prompt = "Change the channel",
                        Use = () =>
                        {
                            tv.Flip();
                            Sounds.Play("switch_flip", target.transform.position);
                        },
                        OtherPrompt = HasTapes ? "Play your tapes" : null, Other = PlayTapes,
                    };
                default: return default;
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

        void PlayTapes() => WantsTapes = HasTapes;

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
                if (this) Tell(e is Online.Refused ? e.Message : "Can't reach the server.");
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
                if (_job.TrySetPanel(home)) Sounds.Play("panel_beep", _job.House.AlarmPanel.ToUnity());
                return;
            }
            Ask(() => _home.SetPanel(home), () =>
            {
                _job.Disarmed = home;
                Sounds.Play("panel_beep", _job.House.AlarmPanel.ToUnity());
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
                Sounds.Play(shut ? "blinds_shut" : "blinds_open", window.Center.ToUnity() + Vector3.up * 1.5f);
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
        }
    }
}
