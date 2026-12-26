using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Carrying what you stole in from your own van, one thing at a time. As far as the server knows it's still in the van until it's put
    /// down in the house, so it can't get lost on the way.
    /// </summary>
    public sealed partial class StreetPlayer
    {
        /// <summary>What's in your arms, or null.</summary>
        public string InArms { get; private set; }

        /// <summary>It takes both arms, and there's no running with it.</summary>
        bool IsLoaded => InArms != null && Catalog.Find(InArms).Size == LootSize.Big;

        GameObject _armful;
        Transform _armHands;
        int _whichLoad;
        float _choosingUntil; // the wheel's for picking something out, and not for the can

        bool AtTheBack(Vector3 here) => Parking.AtTheBack(new System.Numerics.Vector2(_van.position.x, _van.position.z), _vanYaw, new System.Numerics.Vector2(here.x, here.z), _yaw);

        bool BackIsOpen => VanDoors.AreOpen(_van.localPosition.x, _van.localPosition.z);

        /// <summary>
        /// At the back doors of your own van, with something in it you can get at: outside your own house, or at the storage lot. They have
        /// to be opened first.
        /// </summary>
        bool ByTheBack(Vector3 here, RobberInput input, bool pressed)
        {
            if (Home == null || !AtTheBack(here)) return false;
            bool leads = !_street.Passersby || _street.Passersby.Leader == null; // or it isn't your van that's in use
            bool storage = leads && _street.Storage.Contains(_van.position);
            int loaded = storage ? Home.Purse.InVan + Home.CrewHaul : 0;
            List<string> loads = storage || !IsHome ? new List<string>() : Loads().Distinct().ToList();
            bool any = loaded > 0 || loads.Count > 0;
            if (!BackIsOpen)
            {
                if (any) OpenBack(input);
                return any;
            }
            if (!any) Prompt = "Shut the doors";
            else if (OtherPrompt == null) OtherPrompt = "Shut the doors";
            if (any ? pressed && OtherPrompt == "Shut the doors" : input.Use)
            {
                VanDoors.Shut();
                Sounds.PlayFlat("van_back_door");
            }
            else if (loaded > 0)
            {
                Prompt = $"Unload the van ({loaded} {(loaded == 1 ? "thing" : "things")})";
                if (input.Use && !_unloading) Unload();
            }
            else if (any) PickOne(loads, input);
            return true;
        }

        void OpenBack(RobberInput input)
        {
            Prompt = "Open the back";
            if (!input.Use) return;
            VanDoors.Open(_van);
            Sounds.PlayFlat("van_back_door");
        }

        /// <summary>The van's outside your own house, and not your shop.</summary>
        bool IsHome => !Home.AtShop && !_motor.Flies && _street.Mine != null && Parking.IsOutside(_street.NumberOf(_street.Mine), new System.Numerics.Vector2(_van.position.x, _van.position.z));

        /// <summary>Everything you stole that's still in the van, and not in your arms.</summary>
        IEnumerable<string> Loads()
        {
            foreach (var (id, count) in Home.Purse.Van.OrderBy(v => v.Key, System.StringComparer.Ordinal).Select(v => (v.Key, v.Value)))
                if (Catalog.Find(id) is { IsLoot: true })
                    for (int i = id == InArms ? 1 : 0; i < count; i++) yield return id;
        }

        void PickOne(List<string> loads, RobberInput input)
        {
            _choosingUntil = Time.time + 0.2f;
            _whichLoad = (_whichLoad + input.Next + loads.Count) % loads.Count;
            string load = loads[_whichLoad];
            Prompt = "Take out the " + Catalog.Find(load).Name;
            if (loads.Count > 1) ToolPrompt = KeyCaps.Of(Act.NextTool) + $"Next thing ({Home.Purse.InVan} in there)";
            if (input.Use) TakeUp(load);
        }

        /// <summary>Into your arms, out of the van or back out of the house.</summary>
        public void TakeUp(string id)
        {
            EmptyArms();
            if (Catalog.Find(id) is not { IsLoot: true } kind) return;
            (InArms, _canOut) = (id, false);
            _armful = HouseView.Ghost(kind.Model);
            _armHands = RobberPlayer.Hand(IsLoaded ? "hands_carry" : "hand_left", transform);
            foreach (var part in _armHands.GetComponentsInChildren<Renderer>()) part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Sounds.PlayFlat("take");
            HoldArmful();
        }

        void EmptyArms()
        {
            if (_armful) Destroy(_armful);
            if (_armHands) Destroy(_armHands.gameObject);
            (InArms, _armful, _armHands) = (null, null, null);
        }

        /// <summary>It's gone from the van, or they have.</summary>
        void MindArmful()
        {
            if (InArms != null && (LockedUp || InVan || InUnit || Home == null || !Home.Purse.Van.ContainsKey(InArms))) EmptyArms();
            if (_motor) _motor.IsBurdened = IsLoaded;
            if (Home != null) VanDoors.Hold(Loads().ToList());
        }

        void HoldArmful()
        {
            if (InArms == null || !_motor) return;
            var turn = Quaternion.Euler(0, _yaw, 0);
            float tall = Catalog.Find(InArms).Box.Y;
            var held = InHands(IsLoaded);
            // Down by your side is under the bottom of the screen, so for your own eyes a small thing's held up in front of you.
            if (!IsLoaded) held = new Vector3(-0.2f, (_motor.Crouched ? 0.95f : BreakIn.EyeHeight) - 0.26f - tall, 0.65f);
            var at = _motor.transform.position + turn * held;
            if (_armful) _armful.transform.SetPositionAndRotation(at, turn);
            _armHands.SetPositionAndRotation(at + Vector3.up * (IsLoaded ? tall / 2 : tall), turn);
        }

        /// <summary>Where something's held, from their feet: the same as on a job.</summary>
        public static Vector3 InHands(bool big) => big ? new Vector3(0, 0.9f, 0.55f) : new Vector3(-0.35f, 0.85f, 0.3f);

        /// <summary>There's not much else to be done with your arms full: your own door, or back in the van.</summary>
        void WithArmsFull(Vector3 here, RobberInput input, bool walkedIn)
        {
            if (Nearby != null && Nearby.IsMine && !_motor.Flies)
            {
                if (!Nearby.House.TryGetFrontDoor(out _, out _))
                {
                    Looking = "There's no house to put it in yet";
                    return;
                }
                if (walkedIn && MayWalkIn)
                {
                    (_nextWalkIn, _walkedUpTo, Wants) = (Time.time + 20, Nearby, Wish.Home);
                    return;
                }
                if (AimedOutside() is { } touching && OfferDoor(touching, input, false)) return;
            }
            if (!AtTheBack(here)) return;
            if (!BackIsOpen)
            {
                OpenBack(input);
                return;
            }
            Prompt = "Put it back in the van";
            if (!input.Use) return;
            EmptyArms();
            Sounds.PlayFlat("thud");
        }
    }

    public sealed partial class RobberBody
    {
        string _arms;
        GameObject _inArms;

        /// <summary>Something of their own that they're carrying about, or null.</summary>
        public string Arms
        {
            get => _arms;
            set
            {
                if (string.IsNullOrEmpty(value)) value = null;
                if (value == _arms) return;
                if (_inArms) Destroy(_inArms);
                (_arms, _inArms) = (value, Catalog.Find(value) is { } kind ? HouseView.Ghost(kind.Model) : null);
                if (_inArms) _inArms.transform.SetParent(transform, false);
            }
        }

        void HoldArms()
        {
            if (!_inArms) return;
            _inArms.transform.SetPositionAndRotation(transform.position + transform.rotation * StreetPlayer.InHands(Catalog.Find(_arms).Size == LootSize.Big), transform.rotation);
        }
    }
}
