using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// The ball on each court: who has it, or how it was last thrown. Where it is now follows from that, so it's only sent once
/// for each throw, and every game works out the same bounces. Nothing's won by it, so all that's checked is that they were there. (Issue 80)
/// </summary>
public sealed partial class Walkers
{
    public sealed record BallIn(int Court, float X = 0, float Y = 0, float Z = 0, float WayX = 0, float WayY = 0, float WayZ = 0);

    sealed class Ball
    {
        public int N; // goes up every time anything happens to it
        public long? Holder;
        public int By; // the key of whoever threw it last
        public Vector2 Last; // where they had it last, from the middle
        public Vector3 From = Court.Waits, Way;
        public DateTime At = DateTime.UtcNow;
        public BallFlight Flight = new(Court.Waits, Vector3.Zero);
    }

    const float BallReach = 3.5f, BallSeen = 90; // meters. The first is with room for lag
    readonly Dictionary<int, Ball> _balls = []; // and its own lock, with nothing else asked for while it's held but where somebody's standing

    void MapBalls(WebApplication app)
    {
        app.MapPost("/street/ball/take", TakeBall);
        app.MapPost("/street/ball/throw", ThrowBall);
    }

    /// <summary>The one on this court, put down first if whoever had it has gone off without it.</summary>
    Ball BallOn(int court)
    {
        if (!_balls.TryGetValue(court, out var ball)) _balls[court] = ball = new Ball { N = _moves };
        if (ball.Holder is { } holder)
        {
            var off = FeetOnStreet(holder) - Court.Middle(court);
            if (off is { } there && Court.Reaches(there)) ball.Last = there;
            else Throw(ball, new Vector3(ball.Last.X, 1, ball.Last.Y), Vector3.Zero);
        }
        ball.Flight.RunTo((float)(DateTime.UtcNow - ball.At).TotalSeconds);
        return ball;
    }

    void Throw(Ball ball, Vector3 from, Vector3 way)
    {
        (ball.N, ball.Holder, ball.From, ball.Way, ball.At) = (ball.N + 1, null, from, way, DateTime.UtcNow);
        ball.Flight = new BallFlight(from, way);
    }

    IResult TakeBall(HttpRequest request, BallIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!Court.Has(given.Court)) return Results.BadRequest("There's no court there.");
        if (FeetOnStreet(who.Id) is not { } feet) return Results.BadRequest("You're not out there.");
        var off = feet - Court.Middle(given.Court);
        lock (_balls)
        {
            var ball = BallOn(given.Court);
            if (ball.Holder == who.Id) return Results.Ok(new { n = ball.N });
            if (ball.Holder != null) return Results.BadRequest("Somebody else has it.");
            if (!Court.Reaches(off) || Vector2.Distance(off, new Vector2(ball.Flight.At.X, ball.Flight.At.Z)) > BallReach) return Results.BadRequest("It's too far away.");
            (ball.N, ball.Holder, ball.Last, ball.By) = (ball.N + 1, who.Id, off, KeyOf(who.Id));
            return Results.Ok(new { n = ball.N });
        }
    }

    IResult ThrowBall(HttpRequest request, BallIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!Court.Has(given.Court)) return Results.BadRequest("There's no court there.");
        Vector3 from = Court.Rounded(new(given.X, given.Y, given.Z)), way = Court.Rounded(new(given.WayX, given.WayY, given.WayZ));
        // Written so that a number that isn't one fails too.
        if (!(from.LengthSquared() < 1e4f && way.Length() <= Court.Fastest + 0.1f && from.Y > Court.Grass && from.Y < 4)) return Results.BadRequest("Nobody throws like that.");
        lock (_balls)
        {
            var ball = BallOn(given.Court);
            if (ball.Holder != who.Id) return Results.BadRequest("You haven't got it.");
            if (Vector2.Distance(new Vector2(from.X, from.Z), ball.Last) > BallReach) return Results.BadRequest("You're not over there.");
            Throw(ball, from, way);
            return Results.Ok(new { n = ball.N });
        }
    }

    /// <summary>The balls near enough to see, or null if there aren't any, which is nearly always.</summary>
    object[]? BallsNear(Vector2 here)
    {
        List<object>? near = null;
        for (int court = 0; court < Road.SquaresFor(Road.MostSquares * Road.PerSquare); court++)
        {
            if (!Court.Has(court) || Vector2.Distance(Court.Middle(court), here) > BallSeen) continue;
            lock (_balls)
            {
                var b = BallOn(court);
                (near ??= []).Add(new
                {
                    court, n = b.N, holder = b.Holder is { } has ? KeyOf(has) : 0, by = b.By, age = (float)(DateTime.UtcNow - b.At).TotalSeconds,
                    x = b.From.X, y = b.From.Y, z = b.From.Z, wayX = b.Way.X, wayY = b.Way.Y, wayZ = b.Way.Z,
                });
            }
        }
        return near?.ToArray();
    }
}
