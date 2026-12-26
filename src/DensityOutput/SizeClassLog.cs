using Landis.Core;
using Landis.Library.DensityCohorts;
using Landis.SpatialModeling;
using System;
using System.Globalization;
using System.IO;

namespace Landis.Extension.Output.Density
{
    /// <summary>
    /// Optional log of trees/ha and basal area (m2/ha) by ecoregion, species and diameter class.
    /// The classes are FIA's: 1, 2, 5, 12 and 20 inches (DiameterClasses, in the cohort library). With seedling cohorts on, their
    /// seedlings are the class below 2.54 cm, with no basal area.
    /// </summary>
    public static class SizeClassLog
    {
        public const string FileName = "Density_SizeClass_Log.csv";
        private static bool started = false;

        public static void Write(ICore core)
        {
            double[,,] trees = new double[core.Ecoregions.Count, core.Species.Count, DiameterClasses.Count];
            double[,,] basal = new double[core.Ecoregions.Count, core.Species.Count, DiameterClasses.Count];
            int[] sites = new int[core.Ecoregions.Count];
            foreach (ActiveSite site in core.Landscape)
            {
                int e = core.Ecoregion[site].Index;
                sites[e]++;
                SiteCohorts siteCohorts = SiteVars.Cohorts[site] as SiteCohorts;
                if (siteCohorts == null)
                    continue;
                foreach (ISpecies species in siteCohorts.SpeciesWithCohorts)
                    foreach (Cohort cohort in siteCohorts.CohortList(species))
                    {
                        double d = cohort.Diameter;
                        int k = DiameterClasses.IndexOf(d);
                        trees[e, species.Index, k] += cohort.Treenumber;
                        basal[e, species.Index, k] += cohort.Treenumber * Math.PI * d * d / 40000.0;
                    }
                if (siteCohorts.Seedlings != null)
                    foreach (ISpecies species in core.Species)
                        trees[e, species.Index, 0] += siteCohorts.Seedlings.Total(species.Index);
            }
            using (StreamWriter w = new StreamWriter(FileName, started))
            {
                if (!started)
                    w.WriteLine("Time,EcoName,NumActiveSites,Species,MinDBH_cm,TreesPerHa,BasalAreaPerHa");
                started = true;
                foreach (IEcoregion ecoregion in core.Ecoregions)
                    foreach (ISpecies species in core.Species)
                        for (int k = 0; k < DiameterClasses.Count; k++)
                        {
                            double n = trees[ecoregion.Index, species.Index, k];
                            if (n == 0)
                                continue;
                            double hectares = sites[ecoregion.Index] * (double)core.CellArea;
                            w.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5:0.####},{6:0.#####}",
                                core.CurrentTime, ecoregion.Name, sites[ecoregion.Index], species.Name, DiameterClasses.Lower(k),
                                n / hectares, basal[ecoregion.Index, species.Index, k] / hectares));
                        }
            }
        }
    }
}
