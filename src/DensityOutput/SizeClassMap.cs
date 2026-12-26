//  Stand size class of a site, after the Forest Inventory and Analysis (FIA) program.
//
//  FIA sums the stocking (percent of full stocking) of the live trees by size and names the stand
//  after the sizes that hold most of it (STDSZCD in FIADB; Arner et al. 2001, National algorithms
//  for determining stocking class, stand size class, and forest type):
//
//    all trees below 10                                       nonstocked
//    half or more in trees below 5 inches DBH                 sapling (FIA small diameter)
//    poles more than sawtimber                                pole (FIA medium diameter)
//    otherwise                                                sawtimber (FIA large diameter)
//
//  Sawtimber starts at 9 inches for softwoods and 11 inches for hardwoods. STDSZCD stops there. FIA's
//  field code (FLDSZCD) also splits off trees of 20 inches and more; here a sawtimber site is large
//  sawtimber when those trees hold at least as much stocking as its smaller sawtimber.
//
//  FIA lowers the stocking of shaded trees by their crown class (intermediate 0.5, overtopped 0.1).
//  Cohorts have no crown class, so for trees of 5 inches and up it is estimated from their DBH relative
//  to the stand's (CrownFactor). Smaller trees follow FIA's own rule for trees without a crown class.

using Landis.Core;
using Landis.Library.DensityCohorts;
using System;
using System.Collections.Generic;

namespace Landis.Extension.Output.Density
{
    public class SizeClassMap
    {
        //  Map codes. 0 is an inactive cell.
        public const int Sapling = 1;
        public const int Pole = 2;
        public const int Sawtimber = 3;
        public const int LargeSawtimber = 4;
        public const int Nonstocked = 5;

        private const double CmPerInch = 2.54;
        private const double AcresPerHectare = 2.4710538;
        private const double SeedlingDbh = 0.1;     // inches: FIA's value for every tree below 1 inch
        private const double PoleDbh = 5;           // inches
        private const double SoftwoodSawDbh = 9;
        private const double HardwoodSawDbh = 11;
        private const double LargeSawDbh = 20;
        private const double MinimumStocking = 10;
        private const double FutureStandStocking = 20;
        private const double MaximumStocking = 120;

        //  Crown factor of trees of 5 inches and up: 0.1 at or below LowRatio x the stand's DBH and 1 at
        //  or above HighRatio. Set with FIA plots of Maine, New Hampshire and Vermont.
        private const double LowRatio = 0.2;
        private const double HighRatio = 0.75;

        private struct Trees
        {
            public double Cm;           // DBH
            public double PerAcre;
            public int Species;
        }

        private readonly SizeClassSpecies[] species;
        private readonly double acresPerCell;
        private readonly List<Trees> trees = new List<Trees>();

        public SizeClassMap(SizeClassSpecies[] species, double hectaresPerCell)
        {
            this.species = species;
            acresPerCell = hectaresPerCell * AcresPerHectare;
        }

        //---------------------------------------------------------------------

        public static string MapName(int timestep)
        {
            return SpeciesMapNames.ReplaceTemplateVars("outputs/density/{species}-SizeClass-{timestep}.img", "AllSpecies", timestep);
        }

        //---------------------------------------------------------------------

        /// <summary>The size class of a site, from its current cohorts and seedlings.</summary>
        public int Classify(SiteCohorts site)
        {
            trees.Clear();
            if (site != null)
            {
                foreach (ISpecies sp in site.SpeciesWithCohorts)
                    foreach (Cohort cohort in site.CohortList(sp))
                        Add(sp.Index, cohort.Diameter, cohort.Treenumber);
                //  Seedlings that came in this step are not yet the seedlings FIA counts (SeedlingStage)
                if (site.Seedlings != null)
                    for (int s = 0; s < species.Length; s++)
                        Add(s, 0, (double)site.Seedlings[SeedlingStage.Established, s]
                                  + site.Seedlings[SeedlingStage.Planted, s]);
            }
            return Classify();
        }

        private void Add(int speciesIndex, double cm, double number)
        {
            if (number > 0 && species[speciesIndex].B0 > 0)
                trees.Add(new Trees() { Cm = cm, PerAcre = number / acresPerCell, Species = speciesIndex });
        }

        //---------------------------------------------------------------------

        private int Classify()
        {
            //  The stand's DBH: mean of the trees of 5 inches and up, weighted by basal area
            double sum2 = 0, sum3 = 0, largestSmallTree = 0;
            foreach (Trees t in trees)
                if (AtLeast(t, PoleDbh))
                {
                    double basal = t.Cm * t.Cm * t.PerAcre;
                    sum2 += basal;
                    sum3 += basal * t.Cm;
                }
                else
                    largestSmallTree = Math.Max(largestSmallTree, Inches(t));
            double standCm = sum2 > 0 ? sum3 / sum2 : 0;

            double poles = 0, saw = 0, largeSaw = 0;
            foreach (Trees t in trees)
            {
                if (!AtLeast(t, PoleDbh))
                    continue;
                double stocking = Stocking(t, Inches(t)) * CrownFactor(t.Cm / standCm);
                if (AtLeast(t, LargeSawDbh))
                    largeSaw += stocking;
                else if (AtLeast(t, species[t.Species].Softwood ? SoftwoodSawDbh : HardwoodSawDbh))
                    saw += stocking;
                else
                    poles += stocking;
            }
            double large = poles + saw + largeSaw;

            //  Trees below 5 inches: a share of their stocking, by DBH relative to 5 inches (or, with
            //  hardly any larger trees, to the largest of them). In a stand with little stocking above
            //  5 inches they count as the trees of 5 inches they can become.
            double reference = large >= MinimumStocking ? PoleDbh : largestSmallTree;
            double saplings = 0, seedlings = 0;
            foreach (Trees t in trees)
            {
                if (AtLeast(t, PoleDbh))
                    continue;
                double dbh = Inches(t);
                double stocking = Stocking(t, large < FutureStandStocking ? PoleDbh : dbh) * dbh / reference;
                if (AtLeast(t, 1))
                    saplings += stocking;
                else
                    seedlings += stocking;
            }

            //  At most 120 in all; larger trees first
            double scale = large > MaximumStocking ? MaximumStocking / large : 1;
            poles *= scale;
            saw *= scale;
            largeSaw *= scale;
            double room = Math.Max(MaximumStocking - large, 0);
            saplings = Math.Min(saplings, room);
            seedlings = Math.Min(seedlings, room - saplings);

            double small = saplings + seedlings;
            double sawtimber = saw + largeSaw;
            double total = small + poles + sawtimber;
            if (total < MinimumStocking)
                return Nonstocked;
            if (small >= 0.5 * total)
                return Sapling;
            if (poles > sawtimber)
                return Pole;
            return largeSaw >= saw ? LargeSawtimber : Sawtimber;
        }

        //---------------------------------------------------------------------

        private static bool AtLeast(Trees t, double inches)
        {
            return DiameterClasses.AtLeast(t.Cm, inches * CmPerInch);
        }

        private static double Inches(Trees t)
        {
            return AtLeast(t, 1) ? t.Cm / CmPerInch : SeedlingDbh;
        }

        private double Stocking(Trees t, double inches)
        {
            SizeClassSpecies s = species[t.Species];
            return s.B0 * Math.Pow(inches, s.B1) * t.PerAcre;
        }

        private static double CrownFactor(double relativeDbh)
        {
            double share = (relativeDbh - LowRatio) / (HighRatio - LowRatio);
            return 0.1 + 0.9 * Math.Min(Math.Max(share, 0), 1);
        }
    }
}
