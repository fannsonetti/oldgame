using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>
    /// Hand-authored room templates. Each room lies north of its first socket, a mouth at the origin facing south
    /// (dead ends use their own width there). Outlines run counter-clockwise, in metres. Ore names each room's ore spots:
    /// large ones in the deep ends and corners, smaller ones along the walls between.
    /// </summary>
    public static class CaveRoomShapes
    {
        const CaveOreSize S = CaveOreSize.Small, M = CaveOreSize.Medium, L = CaveOreSize.Large;

        public static IEnumerable<CaveModuleDef> All()
        {
            yield return ChamberAlcove();
            yield return ChamberHall();
            yield return ChamberPillaredHall();
            yield return ChamberBend();
            yield return ChamberWideExit();
            yield return ChamberTriple();
            yield return ChamberTripleLow();
            yield return ChamberCavern();
            yield return ChamberGallery();
            yield return ChamberKidney();
            yield return ChamberHourglass();
            yield return ChamberHook();
            yield return ChamberLobes();

            yield return JunctionT();
            yield return JunctionY();
            yield return JunctionSkew();
            yield return JunctionNarrowSide();
            yield return JunctionPillar();
            yield return JunctionCross();
            yield return JunctionCrossWide();
            yield return JunctionLong();

            yield return DeadEndNarrow();
            yield return DeadEndMedium();
            yield return DeadEndMediumHook();
            yield return DeadEndWide();
        }

        static CaveModuleDef ChamberAlcove()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.3, 0.4).P(3.4, 1.9).P(3.0, 3.7).P(1.2, 4.9).P(-0.9, 5.0).P(-2.6, 3.9).P(-3.0, 2.0).P(-2.1, 0.5)
                .Ore(-0.5, 5.0, L).Ore(3.3, 2.2, M).Ore(-2.7, 1.6, S)
                .Build("chamber_alcove", CaveModuleKind.Chamber, 2.9, 1.0);
        }

        static CaveModuleDef ChamberHall()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(3.2, 0.9).P(5.0, 3.2).P(5.6, 6.0)
                .Mouth(4.6, 8.9, 35, CaveWidth.Medium)
                .P(2.0, 10.6).P(-1.4, 10.1).P(-3.9, 7.6).P(-4.6, 4.0).P(-3.5, 1.4).P(-1.1, 0.3)
                .Ore(-4.0, 7.3, L).Ore(4.7, 2.9, L).Ore(0.5, 10.4, L).Ore(-3.8, 2.1, M).Ore(5.6, 6.3, S).Ore(2.2, 0.5, S)
                .Build("chamber_hall", CaveModuleKind.Chamber, 4.2, 1.0);
        }

        static CaveModuleDef ChamberPillaredHall()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.8, 0.2).P(4.6, 2.6)
                .Mouth(5.8, 7.4, 72, CaveWidth.Medium)
                .P(4.8, 10.8).P(2.1, 12.6).P(-1.4, 12.9).P(-4.4, 11.4).P(-5.2, 8.2).P(-4.2, 4.6).P(-2.8, 1.6)
                .Pillar(-1.8, 6.2, 1.0)
                .Pillar(2.6, 7.4, 0.8)
                .Ore(-1.7, 12.8, L).Ore(4.4, 2.4, L).Ore(3.9, 11.4, L).Ore(-5.0, 7.3, M).Ore(-3.2, 2.5, M).Ore(-4.6, 10.7, S)
                .Build("chamber_pillared_hall", CaveModuleKind.Chamber, 4.6, 1.0);
        }

        static CaveModuleDef ChamberBend()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.9, 0.3)
                .Mouth(4.2, 3.4, 107, CaveWidth.Medium)
                .P(4.6, 6.0).P(2.6, 8.3).P(-0.8, 9.0).P(-3.6, 7.8).P(-4.6, 4.9).P(-3.1, 1.7)
                .Ore(-3.1, 8.0, L).Ore(2.8, 8.0, L).Ore(-3.5, 2.6, M).Ore(3.0, 0.6, M)
                .Build("chamber_bend", CaveModuleKind.Chamber, 3.4, 1.0);
        }

        static CaveModuleDef ChamberWideExit()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(3.0, 0.9).P(5.6, 3.1).P(6.2, 4.4)
                .Mouth(5.2, 7.0, 42, CaveWidth.Wide)
                .P(3.0, 9.9).P(0.6, 10.8).P(-2.8, 10.2).P(-4.6, 7.4).P(-4.2, 3.8).P(-2.4, 1.3)
                .Ore(-3.6, 8.9, L).Ore(4.5, 2.1, L).Ore(-3.7, 3.1, L).Ore(2.0, 10.3, M)
                .Build("chamber_wide_exit", CaveModuleKind.Chamber, 4.0, 1.0);
        }

        static CaveModuleDef ChamberTriple()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(3.6, 0.6).P(5.9, 3.1)
                .Mouth(5.2, 6.6, 35, CaveWidth.Medium)
                .P(3.6, 9.4).P(1.4, 10.9).P(-1.8, 11.0).P(-4.0, 10.0)
                .Mouth(-5.4, 7.0, 290, CaveWidth.Medium)
                .P(-5.9, 4.8).P(-4.3, 2.2).P(-2.4, 0.9)
                .Pillar(-0.6, 5.0, 1.2)
                .Ore(0.1, 10.9, L).Ore(4.6, 1.7, L).Ore(-4.1, 2.0, L).Ore(-3.7, 10.1, M).Ore(3.8, 9.0, M).Ore(-5.9, 5.2, S)
                .Build("chamber_triple", CaveModuleKind.Chamber, 4.4, 1.0);
        }

        static CaveModuleDef ChamberTripleLow()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(3.8, 0.4).P(5.3, 2.0)
                .Mouth(5.4, 4.1, 118, CaveWidth.Medium)
                .P(5.6, 6.5).P(3.1, 7.8).P(0.3, 7.4).P(-2.3, 7.9).P(-5.0, 6.2)
                .Mouth(-4.5, 3.6, 250, CaveWidth.Medium)
                .P(-2.9, 1.1)
                .Ore(0.0, 7.5, L).Ore(4.0, 0.6, L).Ore(4.3, 7.2, M).Ore(-4.1, 6.8, M).Ore(-2.6, 0.9, S)
                .Build("chamber_triple_low", CaveModuleKind.Chamber, 2.9, 1.0);
        }

        static CaveModuleDef ChamberCavern()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(4.2, 0.8).P(6.4, 2.6).P(7.6, 4.6)
                .Mouth(7.0, 6.8, 62, CaveWidth.Medium)
                .P(7.4, 9.2).P(7.8, 11.8).P(6.4, 14.0)
                .Mouth(3.4, 15.4, 12, CaveWidth.Medium)
                .P(-0.6, 14.9).P(-2.8, 15.2).P(-5.8, 13.8).P(-7.4, 11.0)
                .Mouth(-7.6, 7.0, 292, CaveWidth.Medium)
                .P(-8.2, 4.6).P(-6.4, 2.2).P(-3.6, 0.8).P(-1.6, 0.6)
                .Pillar(-2.6, 7.2, 1.4)
                .Pillar(3.4, 9.6, 0.8)
                .Pillar(-0.6, 11.8, 1.0)
                .Ore(-4.5, 14.4, L).Ore(-5.4, 1.7, L).Ore(5.2, 1.6, L).Ore(7.6, 12.1, M).Ore(-7.4, 10.7, M).Ore(0.2, 15.1, M).Ore(-7.9, 4.2, S).Ore(7.4, 4.2, S).Ore(5.6, 14.5, S)
                .Build("chamber_cavern", CaveModuleKind.Chamber, 6.0, 1.2);
        }

        static CaveModuleDef JunctionT()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.6, 0.4).P(3.8, 2.0)
                .Mouth(3.0, 4.2, 66, CaveWidth.Medium)
                .P(1.6, 5.9).P(0.2, 6.4).P(-1.5, 5.9)
                .Mouth(-3.0, 4.2, 300, CaveWidth.Medium)
                .P(-3.9, 2.0).P(-2.6, 0.5)
                .Ore(-0.1, 6.3, L).Ore(-3.0, 1.0, M).Ore(3.0, 1.0, M)
                .Build("junction_t", CaveModuleKind.Junction, 3.2, 1.0);
        }

        static CaveModuleDef JunctionY()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.8, 0.4)
                .Mouth(2.6, 3.5, 36, CaveWidth.Medium)
                .P(0.9, 5.3).P(-0.4, 5.0)
                .Mouth(-2.3, 2.9, 318, CaveWidth.Medium)
                .P(-3.2, 1.0).P(-2.1, 0.3)
                .Ore(-0.6, 4.8, L).Ore(2.9, 0.7, S)
                .Build("junction_y", CaveModuleKind.Junction, 3.4, 1.0);
        }

        static CaveModuleDef JunctionSkew()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.6, 0.3).P(4.4, 1.6)
                .Mouth(4.6, 4.0, 58, CaveWidth.Medium)
                .P(3.9, 6.6).P(1.6, 7.4).P(-0.6, 7.0).P(-1.6, 6.9)
                .Mouth(-2.6, 5.4, 292, CaveWidth.Medium)
                .P(-3.4, 3.3).P(-2.6, 1.0).P(-1.8, 0.4)
                .Ore(1.3, 7.3, L).Ore(-3.0, 2.1, L).Ore(3.3, 0.8, M)
                .Build("junction_skew", CaveModuleKind.Junction, 3.6, 1.0);
        }

        static CaveModuleDef JunctionNarrowSide()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(3.0, 0.9).P(4.0, 2.8)
                .Mouth(3.3, 4.4, 64, CaveWidth.Medium)
                .P(1.6, 6.4).P(-0.4, 6.9).P(-1.8, 6.0)
                .Mouth(-2.8, 4.9, 312, CaveWidth.Narrow)
                .P(-3.4, 2.8).P(-2.2, 1.0)
                .Ore(0.3, 6.7, L).Ore(3.1, 1.2, M).Ore(-2.7, 1.7, M)
                .Build("junction_narrow_side", CaveModuleKind.Junction, 3.2, 0.8);
        }

        static CaveModuleDef JunctionPillar()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.6, 0.5).P(3.9, 2.6)
                .Mouth(3.3, 4.6, 40, CaveWidth.Medium)
                .P(2.0, 6.9).P(0.1, 7.1).P(-1.6, 6.6)
                .Mouth(-3.0, 4.6, 318, CaveWidth.Medium)
                .P(-3.6, 2.4).P(-2.2, 0.6)
                .Pillar(0.2, 3.3, 0.9)
                .Ore(0.5, 7.1, M).Ore(3.0, 1.1, M).Ore(-2.8, 1.4, S)
                .Build("junction_pillar", CaveModuleKind.Junction, 3.8, 0.8);
        }

        static CaveModuleDef JunctionCross()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.4, 0.3)
                .Mouth(4.4, 1.0, 124, CaveWidth.Medium)
                .P(4.9, 3.1)
                .Mouth(3.4, 4.6, 60, CaveWidth.Medium)
                .P(1.4, 6.4).P(-0.6, 6.3)
                .Mouth(-3.0, 4.4, 300, CaveWidth.Medium)
                .P(-3.6, 2.2).P(-2.4, 0.8)
                .Ore(0.1, 6.3, L).Ore(-2.9, 1.4, M).Ore(2.1, 0.2, S)
                .Build("junction_cross", CaveModuleKind.Junction, 3.6, 0.9);
        }

        static CaveModuleDef JunctionCrossWide()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.4, 0.3)
                .Mouth(4.4, 1.0, 124, CaveWidth.Medium)
                .P(4.9, 3.1)
                .Mouth(3.4, 4.6, 60, CaveWidth.Wide)
                .P(1.4, 6.4).P(-0.6, 6.3)
                .Mouth(-3.0, 4.4, 300, CaveWidth.Medium)
                .P(-3.6, 2.2).P(-2.4, 0.8)
                .Ore(0.1, 6.3, M).Ore(-2.9, 1.4, M).Ore(2.1, 0.2, S)
                .Build("junction_cross_wide", CaveModuleKind.Junction, 3.6, 0.9);
        }

        static CaveModuleDef DeadEndNarrow()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Narrow)
                .P(1.3, 1.6).P(1.1, 3.2).P(-0.2, 4.0).P(-1.3, 3.3).P(-1.5, 1.7).P(-1.0, 0.6)
                .Ore(-0.5, 3.8, M)
                .Build("deadend_narrow", CaveModuleKind.DeadEnd, 2.8, 0.5);
        }

        static CaveModuleDef DeadEndMedium()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.2, 0.7).P(2.6, 2.6).P(1.3, 4.1).P(-0.7, 4.4).P(-2.1, 3.0).P(-1.9, 1.1)
                .Ore(-0.4, 4.4, L).Ore(2.4, 1.8, S)
                .Build("deadend_medium", CaveModuleKind.DeadEnd, 3.0, 0.5);
        }

        static CaveModuleDef DeadEndMediumHook()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.1, 0.9).P(2.4, 2.8).P(1.5, 4.4).P(-0.3, 4.8).P(-2.0, 4.3).P(-3.1, 3.1).P(-3.0, 1.9).P(-1.9, 1.2)
                .Ore(-0.6, 4.7, L).Ore(2.2, 1.8, S)
                .Build("deadend_medium_hook", CaveModuleKind.DeadEnd, 3.0, 0.5);
        }

        static CaveModuleDef ChamberGallery()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.4, 2.5).P(2.9, 6.8).P(3.6, 11.2).P(3.1, 15.5)
                .Mouth(1.2, 20.2, 14, CaveWidth.Medium)
                .P(-1.8, 19.6).P(-2.6, 15.6).P(-2.1, 11.0).P(-3.0, 6.6).P(-2.2, 2.4).P(-1.6, 0.6)
                .Pillar(0.1, 9.0, 0.6)
                .Ore(3.5, 11.8, L).Ore(-2.8, 5.7, L).Ore(-2.6, 15.3, L).Ore(2.6, 3.8, M).Ore(3.0, 16.0, M).Ore(-2.1, 11.3, M).Ore(-1.9, 19.3, S).Ore(-2.1, 2.1, S).Ore(2.9, 7.1, S)
                .Build("chamber_gallery", CaveModuleKind.Chamber, 4.5, 1.0);
        }

        static CaveModuleDef ChamberKidney()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(3.4, 0.6).P(4.6, 3.2).P(4.2, 6.8).P(3.0, 10.4)
                .Mouth(1.4, 12.3, 330, CaveWidth.Medium)
                .P(-2.6, 11.2).P(-3.6, 9.0).P(-1.4, 7.8).P(-1.0, 5.6).P(-3.9, 4.4).P(-3.2, 1.8).P(-1.8, 0.4)
                .Ore(4.3, 5.7, L).Ore(-3.3, 4.6, L).Ore(-2.9, 10.6, M).Ore(3.6, 1.1, M).Ore(3.3, 9.6, S)
                .Build("chamber_kidney", CaveModuleKind.Chamber, 4.8, 1.0);
        }

        static CaveModuleDef ChamberHourglass()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(3.4, 1.6).P(3.2, 4.4).P(1.4, 6.8).P(3.9, 10.2).P(3.4, 13.6)
                .Mouth(0.8, 15.8, 25, CaveWidth.Medium)
                .P(-2.8, 15.6).P(-3.9, 12.6).P(-3.6, 10.2).P(-1.4, 6.8).P(-3.1, 4.6).P(-3.4, 2.0).P(-2.0, 0.6)
                .Ore(-3.8, 11.9, L).Ore(3.7, 12.2, L).Ore(3.2, 4.1, L).Ore(-3.3, 2.7, M).Ore(2.6, 8.4, S).Ore(-2.4, 5.5, S).Ore(-1.4, 15.9, S)
                .Build("chamber_hourglass", CaveModuleKind.Chamber, 4.0, 1.0);
        }

        static CaveModuleDef ChamberHook()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.6, 0.6).P(2.6, 7.6).P(8.6, 7.8).P(9.0, 10.6).P(3.0, 11.0).P(-1.8, 11.0).P(-2.2, 5.0).P(-1.6, 2.0)
                .Ore(8.7, 8.3, L).Ore(-1.8, 10.3, L).Ore(2.6, 4.9, M).Ore(3.7, 11.0, M).Ore(-2.2, 5.5, S)
                .Build("chamber_hook", CaveModuleKind.Chamber, 3.6, 1.0);
        }

        static CaveModuleDef ChamberLobes()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(3.2, 1.2).P(5.8, 3.4).P(8.4, 4.8)
                .Mouth(8.2, 8.6, 62, CaveWidth.Medium)
                .P(7.8, 11.6).P(4.4, 13.8).P(0.8, 14.2).P(-2.8, 13.2).P(-4.6, 12.4)
                .Mouth(-6.2, 8.6, 296, CaveWidth.Medium)
                .P(-7.8, 5.0).P(-6.0, 2.8).P(-3.2, 1.6)
                .Pillar(0.0, 6.0, 1.0)
                .Ore(1.1, 14.2, L).Ore(5.4, 3.1, L).Ore(-5.5, 2.6, L).Ore(-4.2, 12.6, M).Ore(6.4, 12.5, M).Ore(8.5, 5.5, M).Ore(-7.4, 6.0, S).Ore(2.7, 0.9, S).Ore(-2.5, 1.1, S)
                .Build("chamber_lobes", CaveModuleKind.Chamber, 5.0, 1.2);
        }

        static CaveModuleDef JunctionLong()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Medium)
                .P(2.2, 1.6)
                .Mouth(2.2, 5.0, 58, CaveWidth.Medium)
                .P(1.8, 7.2).P(0.6, 8.4)
                .Mouth(-1.0, 9.0, 336, CaveWidth.Medium)
                .P(-2.4, 6.6).P(-1.2, 4.4).P(-2.2, 2.6).P(-1.4, 0.8)
                .Ore(-1.6, 3.6, M).Ore(2.3, 1.9, S)
                .Build("junction_long", CaveModuleKind.Junction, 3.4, 0.9);
        }

        static CaveModuleDef DeadEndWide()
        {
            return new CaveOutline()
                .Mouth(0, 0, 180, CaveWidth.Wide)
                .P(2.4, 0.6).P(3.0, 2.5).P(1.6, 4.3).P(-0.8, 4.6).P(-2.6, 3.4).P(-2.9, 1.2).P(-2.0, 0.4)
                .Ore(-0.5, 4.6, M).Ore(2.9, 2.0, S)
                .Build("deadend_wide", CaveModuleKind.DeadEnd, 3.4, 0.5);
        }
    }
}
