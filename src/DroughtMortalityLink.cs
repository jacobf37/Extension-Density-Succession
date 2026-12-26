using Landis.Core;
using Landis.Library.DensityCohorts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Landis.Extension.Succession.Density
{
    /// <summary>
    /// Feeds each ecoregion's yearly climatic moisture deficit to the drought multiplier on background
    /// mortality (Library DroughtMortality). Uses the same climate source and deficit as ClimateGrowthLink.
    /// Writes one row per ecoregion and species for each step to Density_drought_mortality_log.csv.
    /// </summary>
    public static class DroughtMortalityLink
    {
        public const string LogFile = "Density_drought_mortality_log.csv";

        private static double[] referenceMean;   // by ecoregion index, mm
        private static double[] referenceSd;

        //---------------------------------------------------------------------
        /// <summary>
        /// Computes each active ecoregion's reference deficit. Call after the climate library and the
        /// mortality input file are initialized.
        /// </summary>
        public static void Initialize()
        {
            if (!DroughtMortality.Enabled)
                return;
            referenceMean = new double[PlugIn.ModelCore.Ecoregions.Count];
            referenceSd = new double[PlugIn.ModelCore.Ecoregions.Count];
            foreach (IEcoregion ecoregion in PlugIn.ModelCore.Ecoregions)
            {
                if (!ecoregion.Active)
                    continue;
                var deficits = new List<double>();
                for (int year = DroughtMortality.ReferenceFirstYear; year <= DroughtMortality.ReferenceLastYear; year++)
                    deficits.Add(ClimateGrowthLink.Summary(ecoregion, year, true).Cmd);
                double mean = deficits.Average();
                double sd = Math.Sqrt(deficits.Sum(d => (d - mean) * (d - mean)) / (deficits.Count - 1));
                if (!(sd > 0))
                    throw new ApplicationException(string.Format(
                        "Drought mortality: the moisture deficit of ecoregion {0} does not vary over DroughtReferenceYears {1}-{2}.",
                        ecoregion.Name, DroughtMortality.ReferenceFirstYear, DroughtMortality.ReferenceLastYear));
                referenceMean[ecoregion.Index] = mean;
                referenceSd[ecoregion.Index] = sd;
            }
            using (StreamWriter log = new StreamWriter(LogFile, false))
                log.WriteLine("Time,Ecoregion,ReferenceCMD,ReferenceSD,MeanDeficitSD,YearsAboveMax,Species,MeanMultiplier");
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Sets every active ecoregion's multipliers for the step that ends at currentTime.
        /// </summary>
        public static void Update(int currentTime, int timestep)
        {
            if (!DroughtMortality.Enabled)
                return;
            var culture = CultureInfo.InvariantCulture;
            using (StreamWriter log = new StreamWriter(LogFile, true))
            {
                foreach (IEcoregion ecoregion in PlugIn.ModelCore.Ecoregions)
                {
                    if (!ecoregion.Active)
                        continue;
                    int i = ecoregion.Index;
                    var z = new List<double>();
                    for (int simYear = currentTime - timestep + 1; simYear <= currentTime; simYear++)
                    {
                        double sum = 0;
                        for (int lag = 1; lag <= DroughtMortality.LagYears; lag++)
                            sum += ClimateGrowthLink.Summary(ecoregion, CalendarYear(simYear - lag), false).Cmd;
                        z.Add((sum / DroughtMortality.LagYears - referenceMean[i]) / referenceSd[i]);
                    }
                    DroughtMortality.SetClimate(ecoregion, z);

                    foreach (ISpecies species in PlugIn.ModelCore.Species)
                        if (DroughtMortality.HasCoefficients(species))
                            log.WriteLine(string.Format(culture, "{0},{1},{2:0.0},{3:0.0},{4:0.000},{5},{6},{7:0.0000}",
                                                        currentTime, ecoregion.Name, referenceMean[i], referenceSd[i], z.Average(),
                                                        z.Count(d => d > DroughtMortality.DeficitMax), species.Name,
                                                        DroughtMortality.MeanMultiplier(species, ecoregion)));
                }
            }
        }

        //---------------------------------------------------------------------
        // Years before the simulation starts are the calendar years before its first year.
        private static int CalendarYear(int simYear)
        {
            return simYear >= 1 ? ClimateGrowthLink.CalendarYear(simYear)
                                : ClimateGrowthLink.CalendarYear(1) + simYear - 1;
        }
    }
}
