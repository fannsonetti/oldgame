using Primal.Caves;

namespace Primal.Planet
{
    /// <summary>
    /// A planet's land for <see cref="CaveSites"/>, on the canonical plane. It is the land as the seed made it, so what
    /// players dig never moves a cave. Safe on any thread.
    /// </summary>
    public sealed class PlanetCaveGround : ICaveGround
    {
        readonly PlanetGround ground;

        public PlanetCaveGround(PlanetGround ground) { this.ground = ground; }

        public double Width => ground.Plan.Surface.Period;
        public double Depth => ground.Plan.Surface.Half;
        public double Height(CaveVec2 at, out double water) => ground.Generated(at.X, at.Y, out water, out _);
    }
}
