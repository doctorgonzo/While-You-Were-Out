using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public enum FenceStyle { Wood, Chain, Picket, Hedge, Gate }

    /// <summary>What the outside walls are covered in.</summary>
    public enum WallStyle { Siding, Brick, Plain }

    /// <summary>One tile's length of fence, on a grid line in the yard.</summary>
    public readonly struct Fence
    {
        public readonly Edge Line;
        public readonly FenceStyle Style;

        public Fence(Edge line, FenceStyle style = FenceStyle.Wood)
        {
            Line = line;
            Style = style;
        }

        /// <summary>A gate swings out of anyone's way. Everything else has to be gone around, or hopped over if it's low enough.</summary>
        public bool IsGate => Style == FenceStyle.Gate;

        /// <summary>How high it stops people. A picket is a bit taller than this, so a good jump just clears it.</summary>
        public float Height => Style switch { FenceStyle.Chain => 1.4f, FenceStyle.Picket => 0.7f, FenceStyle.Hedge => 1.5f, _ => 1.25f };
        public float Thickness => Style == FenceStyle.Hedge ? 0.6f : 0.1f;

        public bool BlocksView => Style == FenceStyle.Wood || Style == FenceStyle.Hedge;
    }
}
