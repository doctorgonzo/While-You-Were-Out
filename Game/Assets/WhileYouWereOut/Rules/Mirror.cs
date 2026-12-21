using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>A mirror on the wall, as far as the rules go: a flat piece of glass that cameras can look round corners with.</summary>
    public static class Mirror
    {
        /// <summary>How far the glass sits out from where the mirror hangs.</summary>
        public const float Face = 0.03f;

        /// <summary>
        /// Whether somebody at the eye could see the point in this mirror. Glass is where the look hits the mirror, and Seen is where the
        /// point looks like it is, behind the glass: aim at that to check a camera's frame. Walls in the way aren't checked here.
        /// </summary>
        public static bool Shows(FurnitureDef mirror, Vector3 eye, Vector3 point, out Vector3 glass, out Vector3 seen)
        {
            (glass, seen) = (default, default);
            var normal = HouseLayout.Facing(mirror.Yaw);
            var middle = mirror.Position + normal * Face;
            float eyeOut = Vector3.Dot(eye - middle, normal), pointOut = Vector3.Dot(point - middle, normal);
            if (eyeOut <= 0.02f || pointOut <= 0.02f) return false; // both have to be in front of it
            seen = point - 2 * pointOut * normal;
            float t = eyeOut / (eyeOut + pointOut);
            glass = eye + (seen - eye) * t;
            var across = glass - middle;
            var side = Vector3.Cross(Vector3.UnitY, normal);
            return Math.Abs(Vector3.Dot(across, side)) <= mirror.Box.X / 2 && Math.Abs(across.Y) <= mirror.Box.Y / 2;
        }
    }
}
