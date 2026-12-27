using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>Opening width class. Two sockets can only link when their widths are equal.</summary>
    public enum CaveWidth { Narrow, Medium, Wide }

    public enum CaveModuleKind { Passage, Chamber, Junction, DeadEnd }

    public static class CaveSpec
    {
        /// <summary>Minimum gap between walls of two modules that are not directly linked.</summary>
        public const double Clearance = 0.6;

        /// <summary>Walkway left between a pillar and any wall or other pillar.</summary>
        public const double PillarGap = 1.1;

        /// <summary>Largest gap between two joined sockets. Loops obey the same limit as every other link.</summary>
        public const double PositionTolerance = 0.02;

        /// <summary>Largest heading error between two joined sockets, in degrees.</summary>
        public const double HeadingTolerance = 0.5;

        /// <summary>Largest step in the floor between two joined sockets.</summary>
        public const double FloorTolerance = 0.005;

        public static double WidthMetres(CaveWidth w)
        {
            switch (w)
            {
                case CaveWidth.Narrow: return 1.2;
                case CaveWidth.Medium: return 2.0;
                default: return 3.0;
            }
        }
    }

    /// <summary>
    /// An opening of a module, in the module's local space (cave plane: X east, Y north).
    /// Heading is the direction the opening faces when leaving the module: 0 north, 90 east, 180 south.
    /// The opening's mouth is two consecutive points of <see cref="CaveModuleDef.Outline"/>, centred on Position
    /// and spanning <see cref="CaveSpec.WidthMetres"/> perpendicular to Heading.
    /// </summary>
    public struct CaveSocket
    {
        public CaveVec2 Position;
        public double Heading;
        public CaveWidth Width;
    }

    /// <summary>A place on a module's wall where an ore deposit can stand, in the module's local space.</summary>
    public struct CaveOreSpot
    {
        /// <summary>Where the wall is.</summary>
        public CaveVec2 Wall;
        /// <summary>The heading away from the wall, into the room.</summary>
        public double Facing;
        /// <summary>The largest deposit there is room for.</summary>
        public CaveOreSize Largest;
    }

    /// <summary>
    /// Predefined module template. Its walls are a closed loop (either winding), and it is authored in its own
    /// local space. Blockout geometry is extruded from the outline up to <see cref="Height"/>.
    /// </summary>
    public sealed class CaveModuleDef
    {
        public string Id;
        public CaveModuleKind Kind;
        public double Height = 3.0;
        public double Weight = 1.0;
        public CaveVec2[] Outline = Array.Empty<CaveVec2>();
        public CaveSocket[] Sockets = Array.Empty<CaveSocket>();
        public CaveVec2[] PillarCentres = Array.Empty<CaveVec2>();
        public double[] PillarRadii = Array.Empty<double>();
        /// <summary>The only places ore can be in this module. See <see cref="CaveOres"/>.</summary>
        public CaveOreSpot[] OreSpots = Array.Empty<CaveOreSpot>();
        /// <summary>The centreline a passage was built from. Null for rooms, and for passages that cannot flex.</summary>
        public CaveCorridor Corridor;
        /// <summary>How far this copy was flexed to close a loop: length factor and extra bend in degrees.</summary>
        public double Stretch = 1.0;
        public double Bend;
    }

    /// <summary>One socket of a placed module, in cave-plane world space.</summary>
    public sealed class CaveSocketInstance
    {
        public int Module;
        public int Index;
        public CaveVec2 Position;
        /// <summary>Outward heading in world space.</summary>
        public double Heading;
        public CaveWidth Width;
        /// <summary>Height of the floor at the opening.</summary>
        public double Floor;
        /// <summary>Strip of ground kept free in front of the opening until something is joined to it.</summary>
        internal CavePlacedModule Apron;
        public int LinkModule = -1;
        public int LinkSocket = -1;

        public bool Linked => LinkModule >= 0;
    }

    /// <summary>A module instance in the layout. World point = Origin + Turn(local, Rotation).</summary>
    public sealed class CavePlacedModule
    {
        public int Index;
        public CaveModuleDef Def;
        /// <summary>Plan node this module realises, or -1 for passages.</summary>
        public int PlanNode = -1;
        /// <summary>True for the passages that reconnect two branches.</summary>
        public bool InLoop;
        public CaveVec2 Origin;
        public double Rotation;
        /// <summary>World-space wall loop.</summary>
        public CaveVec2[] Outline = Array.Empty<CaveVec2>();
        /// <summary>Floor height at each point of <see cref="Outline"/>. The same everywhere in a room. See <see cref="CaveHeights"/>.</summary>
        public double[] Floor = Array.Empty<double>();
        public CaveVec2[] PillarCentres = Array.Empty<CaveVec2>();
        public double[] PillarRadii = Array.Empty<double>();
        public CaveSocketInstance[] Sockets = Array.Empty<CaveSocketInstance>();
        public CaveVec2 Centre;
        public double Radius;
        /// <summary>Bounding box in plan.</summary>
        public CaveVec2 Min, Max;
        /// <summary>Cells of <see cref="CaveGround"/> this module takes up. Filled in on first use.</summary>
        internal int[] NearCells, WideCells;

        public CaveVec2 ToWorld(CaveVec2 local) => Origin + CaveVec2.Turn(local, Rotation);
    }

    /// <summary>A joined pair of sockets.</summary>
    public sealed class CaveLink
    {
        public int ModuleA;
        public int SocketA;
        public int ModuleB;
        public int SocketB;
        /// <summary>True for the link that closes a loop between two branches.</summary>
        public bool IsLoop;
    }

    /// <summary>A realised cave: placed modules and the links between their sockets.</summary>
    public sealed class CaveLayout
    {
        public readonly List<CavePlacedModule> Modules = new List<CavePlacedModule>();
        public readonly List<CaveLink> Links = new List<CaveLink>();
        /// <summary>The one opening left unlinked on purpose: the way in from the surface.</summary>
        public int EntranceModule;
        public int EntranceSocket = -1;

        public bool IsEntrance(int module, int socket) => module == EntranceModule && socket == EntranceSocket;
    }
}
