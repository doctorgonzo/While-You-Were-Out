using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The laundry truck at the jail. Every two minutes it pulls out through the gate, goes once around the block, stops for a moment on the far
    /// side, and backs in again. Then the driver brings back the cart he took last time, and wheels another one out. It all comes from the
    /// time, and from which cart the server says he takes, so everybody sees the same thing. (docs/plan-jailbreak.md, step 1)
    /// </summary>
    public static class LaundryRun
    {
        public const float Every = 120;
        public const string Skin = "male_laundry_clerk_1";

        /// <summary>Half as wide and half as long as the truck is.</summary>
        public const float HalfWide = 1.13f, HalfLong = 3.1f;

        /// <summary>Where the carts are kept, and which way each one's turned. Two in the laundry, and one by the loading dock.</summary>
        public static readonly (Vector2 at, float yaw)[] Carts = JailPlan.Furniture.Where(f => f.model == "jail_laundry_cart").Select(f => (On(f.x, f.z), f.yaw)).ToArray();

        /// <summary>Near enough to a cart to climb in.</summary>
        public const float Reach = 1.6f;

        static Vector2 On(float x, float z) => Jail.Building.Middle + new Vector2(x, z);

        /// <summary>A line somebody goes along, by how far they've come.</summary>
        sealed class Line
        {
            readonly List<Vector2> _at = new List<Vector2>();
            readonly List<float> _far = new List<float>();
            public float Long => _far[_far.Count - 1];

            public Line(params Vector2[] by)
            {
                foreach (var at in by) To(at);
            }

            public Line To(Vector2 at)
            {
                float step = _at.Count == 0 ? 0 : Vector2.Distance(_at[_at.Count - 1], at);
                if (_at.Count > 0 && step < 0.001f) return this;
                _far.Add(_at.Count == 0 ? 0 : Long + step);
                _at.Add(at);
                return this;
            }

            /// <summary>A bend from where it's got to, heading that way, to somewhere else, heading another.</summary>
            public Line Bend(float yaw, Vector2 to, float toYaw)
            {
                var from = _at[_at.Count - 1];
                float pull = Vector2.Distance(from, to) * 0.4f;
                Vector2 a = from + Way(yaw) * pull, b = to - Way(toYaw) * pull;
                for (int i = 1; i <= 24; i++)
                {
                    float t = i / 24f, u = 1 - t;
                    To(from * u * u * u + a * 3 * u * u * t + b * 3 * u * t * t + to * t * t * t);
                }
                return this;
            }

            public Line Road_(float from, float to)
            {
                for (float along = from; along < to; along += 1) To(Road.At(along, -Lane));
                return To(Road.At(to, -Lane));
            }

            public Vector2 At(float far)
            {
                int i = _far.BinarySearch(far);
                if (i < 0) i = ~i;
                if (i <= 0) return _at[0];
                if (i >= _at.Count) return _at[_at.Count - 1];
                return Vector2.Lerp(_at[i - 1], _at[i], (far - _far[i - 1]) / (_far[i] - _far[i - 1]));
            }

            public float YawAt(float far, float over)
            {
                var way = At(Math.Min(Long, far + over)) - At(Math.Max(0, far - over));
                return (MathF.Atan2(way.X, way.Y) * 180 / MathF.PI + 360) % 360;
            }
        }

        static Vector2 Way(float yaw) => new Vector2(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180));

        // The truck. It drives on the right, and it's all one loop: out of the gate, up around the back, down the west side, and along the front.

        const float Lane = 1.9f, JoinsRoad = -1284, Corner = 14;
        static readonly Vector2 Parked = On(33, 22);
        static readonly (float a, float b) Crossing = Road.AroundJail;
        static readonly Line Out = new Line(Parked, On(46, 22)).Bend(90, Road.At(JoinsRoad, -Lane), Road.YawAt(JoinsRoad));
        static readonly Line Around = new Line().Road_(JoinsRoad, Crossing.a - Corner).Bend(Road.YawAt(Crossing.a), Road.At(Crossing.b + Corner, -Lane), Road.YawAt(Crossing.b)).Road_(Crossing.b + Corner, JoinsRoad);

        const float PullsOut = 7, Stops = 5, BacksIn = 10, Turns = 36; // seconds. The last is the driving
        static readonly float StopAt = Around.Long - (JoinsRoad - (Crossing.b + Corner)) - 40; // down the west side, not quite at the corner
        static readonly float ToStop = Turns * StopAt / Around.Long;

        /// <summary>When it stops on the far side, when it's moving again, and when it's back where it's loaded.</summary>
        public static readonly float StopsAt = PullsOut + ToStop, GoesOn = StopsAt + Stops, Back = PullsOut + Turns + Stops + BacksIn;

        /// <summary>Slowly away, and slowly to a stop.</summary>
        static float Eased(float t, float takes, float ramp)
        {
            t = Math.Clamp(t, 0, takes);
            float top = 1 / (takes - ramp);
            if (t < ramp) return top * t * t / (2 * ramp);
            if (t > takes - ramp) return 1 - top * (takes - t) * (takes - t) / (2 * ramp);
            return top * (t - ramp / 2);
        }

        static (Vector2 at, float yaw) TruckAt(float s)
        {
            const float axles = 1.6f;
            if (s >= Back) return (Parked, 90);
            if (s < PullsOut) return On_(Out, Out.Long * Eased(s, PullsOut, 1.5f));
            if ((s -= PullsOut) < ToStop) return On_(Around, StopAt * Eased(s, ToStop, 2));
            if ((s -= ToStop) < Stops) return On_(Around, StopAt);
            if ((s -= Stops) < Turns - ToStop) return On_(Around, StopAt + (Around.Long - StopAt) * Eased(s, Turns - ToStop, 2));
            return On_(Out, Out.Long * (1 - Eased(s - (Turns - ToStop), BacksIn, 2)));
            static (Vector2, float) On_(Line line, float far) => (line.At(far), line.YawAt(far, axles));
        }

        // The driver, and whichever cart he's got. In by the loading dock, along the back hall, and into the laundry.

        const float WalksAt = 2, PushesAt = 1.75f, Handles = 1, Between = 1.2f; // the last is from him to the middle of the cart
        const float GetsOut = 1.5f, Loads = 1.5f, Thinks = 1; // seconds
        static readonly Vector2 Tail = On(28.4f, 22), CabDoor = On(35.2f, 23.7f), DockOut = On(31, 17.6f), DockIn = On(31, 14);

        static readonly Line ToTail = new Line(CabDoor, On(28.4f, 23.7f), Tail), ToCab = new Line(Tail, On(28.4f, 23.7f), CabDoor);

        /// <summary>From the back of the truck to where each cart's kept.</summary>
        static readonly Line[] ToSpot = Enumerable.Range(0, 3).Select(c => c == 2
            ? new Line(Tail, On(28.6f, 19), DockOut, DockIn, Carts[c].at)
            : new Line(Tail, On(28.6f, 19), DockOut, DockIn, On(8, 14), On(8, 11), Carts[c].at)).ToArray();

        static readonly float Starts = Back + GetsOut + ToTail.Long / WalksAt + Loads;

        /// <summary>When he's put the last one back, and picks another. Until then nobody knows which.</summary>
        public static float Picks(int last) => Starts + ToSpot[last].Long / PushesAt;

        /// <summary>From one cart to the next, by way of the back hall if they aren't in the same room.</summary>
        static Line Over(int from, int to)
        {
            Vector2 a = Behind(ToSpot[from], ToSpot[from].Long, false), b = Behind(ToSpot[to], 0, true);
            return from < 2 && to < 2 ? new Line(a, On(8, 10.2f), b) : from < 2 ? new Line(a, On(8, 11), On(8, 14), b) : to < 2 ? new Line(a, On(8, 14), On(8, 11), b) : new Line(a, b);
        }

        static readonly Line[,] ToNext = MakeNext();
        static Line[,] MakeNext()
        {
            var all = new Line[3, 3];
            for (int a = 0; a < 3; a++) for (int b = 0; b < 3; b++) all[a, b] = Over(a, b);
            return all;
        }

        /// <summary>When he sets off with it, and when it's in the back of the truck.</summary>
        public static float Takes(int last, int cart) => Picks(last) + Thinks + ToNext[last, cart].Long / WalksAt;
        public static float Loaded(int last, int cart) => Takes(last, cart) + ToSpot[cart].Long / PushesAt + Loads;

        /// <summary>The one he takes if nobody's in any of them. Never the one he's just brought back.</summary>
        public static int Usual(int last) => (last + 1) % 3;

        public struct Scene
        {
            public Vector2 Truck, Driver;
            public float TruckYaw, DriverYaw, DriverSpeed;
            public bool Moving, Reversing, DriverOut, DoorsOpen, DockOpen, GateOpen;

            /// <summary>Which cart he's got hold of, or -1, and which one's in the truck.</summary>
            public int Pushing, InTruck;
            public Vector2 CartAt;
            public float CartYaw;
        }

        public static long Ms(DateTime town) => JailRound.Ms(town);

        /// <summary>Which trip this is, and how many seconds into it.</summary>
        public static (long trip, float into) Now(DateTime town)
        {
            long ms = Ms(town), every = (long)(Every * 1000);
            return (ms / every, ms % every / 1000f);
        }

        /// <param name="s">Seconds into the trip.</param>
        /// <param name="last">The cart that went out with it.</param>
        /// <param name="next">The one he's taking for the next, or -1 if the server hasn't said yet.</param>
        public static Scene At(float s, int last, int next)
        {
            var now = new Scene { Pushing = -1, InTruck = last };
            (now.Truck, now.TruckYaw) = TruckAt(s);
            now.Moving = s < StopsAt || s > GoesOn && s < Back;
            now.Reversing = s > Back - BacksIn && s < Back;
            now.GateOpen = s < 5.5f || s > Back - BacksIn - 1 && s < Back + 1;
            now.DoorsOpen = s > StopsAt + 0.5f && s < GoesOn - 0.5f;
            (now.Driver, now.DriverYaw) = (now.Truck, now.TruckYaw);
            if (s < Back + GetsOut) return now;

            now.DriverOut = true;
            void Walks(Line line, float far, float speed) => (now.Driver, now.DriverYaw, now.DriverSpeed) = (line.At(far), line.YawAt(far, 0.4f), far > 0 && far < line.Long ? speed : 0);
            // The cart's ahead of him, and he's behind it.
            void Pushes(int cart, Line line, float far, bool back)
            {
                now.Pushing = cart;
                float to = back ? line.Long - far : far;
                now.CartAt = line.At(to);
                float yaw = line.YawAt(to, 0.5f) + (back ? 180 : 0);
                (now.CartYaw, now.DriverYaw, now.DriverSpeed) = ((yaw + 90) % 360, yaw % 360, far > 0 && far < line.Long ? PushesAt : 0);
                now.Driver = Behind(line, far, back);
            }
            float t = s - Back - GetsOut, out_ = ToTail.Long / WalksAt;
            now.DoorsOpen = true;
            if (t < out_)
            {
                Walks(ToTail, t * WalksAt, WalksAt);
                now.DoorsOpen = t > out_ - 0.5f;
                return now;
            }
            if (s < Starts)
            {
                // It comes down off the back, and he goes around behind it.
                now.DriverYaw = 90;
                now.Driver = Vector2.Lerp(Tail, Behind(ToSpot[last], 0, false), Math.Clamp((s - Starts + Loads) / Loads, 0, 1));
                return now;
            }
            now.InTruck = -1;
            float picks = Picks(last);
            if (s < picks)
            {
                Pushes(last, ToSpot[last], (s - Starts) * PushesAt, false);
                now.DockOpen = IsAtDock(now.CartAt);
                return now;
            }
            (now.Driver, now.DriverYaw) = (Behind(ToSpot[last], ToSpot[last].Long, false), ToSpot[last].YawAt(ToSpot[last].Long, 0.5f));
            if (next < 0 || s < picks + Thinks) return now;
            float takes = Takes(last, next), loaded = Loaded(last, next);
            if (s < takes)
            {
                Walks(ToNext[last, next], (s - picks - Thinks) * WalksAt, WalksAt);
                return now;
            }
            var way = ToSpot[next];
            if (s < loaded - Loads)
            {
                Pushes(next, way, (s - takes) * PushesAt, true);
                now.DockOpen = IsAtDock(now.CartAt);
                return now;
            }
            now.InTruck = next;
            (now.Driver, now.DriverYaw) = (Vector2.Lerp(Behind(way, way.Long, true), Tail, Math.Clamp((s - loaded + Loads) / Loads, 0, 1)), 90);
            if (s < loaded) return now;
            float goes = Every - GetsOut - ToCab.Long / WalksAt;
            now.DoorsOpen = s < Math.Max(loaded, goes) - 0.3f;
            if (s < goes) return now;
            Walks(ToCab, (s - goes) * WalksAt, WalksAt);
            now.DriverOut = s < Every - GetsOut;
            return now;
        }

        /// <summary>Where he is with a cart that's come this far along its way, or back along it. Behind the first bit of the way there's only the same way again.</summary>
        static Vector2 Behind(Line line, float far, bool back)
        {
            float at = back ? line.Long - far : far, from = back ? at + Between : at - Between;
            if (from >= 0 && from <= line.Long) return line.At(from);
            float yaw = line.YawAt(back ? line.Long : 0, 0.5f) + (back ? 180 : 0);
            return line.At(at) - Way(yaw) * Between;
        }

        static bool IsAtDock(Vector2 cart) => MathF.Abs(cart.X - DockIn.X) < 3 && MathF.Abs(cart.Y - On(0, 16).Y) < 2.6f;

        /// <summary>A bit for each cart that's where it's kept, so somebody could climb into it.</summary>
        public static int Home(float s, int last, int next)
        {
            int home = 7;
            if (s < Picks(last)) home &= ~(1 << last);
            if (next >= 0 && s >= Takes(last, next)) home &= ~(1 << next);
            return home;
        }

        /// <summary>Where somebody hiding in a cart is by now, and whether they're in the back of the truck.</summary>
        public static (Vector2 at, float yaw, bool truck) Hidden(int cart, float s, int last, int next)
        {
            var now = At(s, last, next);
            if (now.InTruck == cart) return (now.Truck, now.TruckYaw, true);
            if (now.Pushing == cart) return (now.CartAt, now.CartYaw, false);
            return (Carts[cart].at, Carts[cart].yaw, false);
        }

        /// <summary>Behind the truck on the far side, where they climb down, and which way they're facing.</summary>
        public static readonly (Vector2 at, float yaw) LetOut = MakeLetOut();
        static (Vector2, float) MakeLetOut()
        {
            var (at, yaw) = TruckAt(StopsAt + 1);
            return (at - Way(yaw) * (HalfLong + 1), (yaw + 180) % 360);
        }

        /// <summary>He's no cop, but he knows who isn't supposed to be out. Only while he's on his feet, and only what's in front of him.</summary>
        public static bool Notices(Scene now, Vector2 at)
        {
            if (!now.DriverOut) return false;
            var way = at - now.Driver;
            float far = way.Length();
            return far < 9 && far > 0.01f && Vector2.Dot(way / far, Way(now.DriverYaw)) > 0.5f && !StreetChases.Hidden(now.Driver, at, Jail.Building.BlocksSight);
        }
    }
}
