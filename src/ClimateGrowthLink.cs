using Landis.Core;
using Landis.Library.Climate;
using Landis.Library.DensityCohorts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Landis.Extension.Succession.Density
{
    /// <summary>
    /// Feeds monthly climate to the diameter growth climate multiplier (Library ClimateGrowth). Reads the
    /// climate library when ClimateConfigFile is given, otherwise each ecoregion's ClimateFileName table.
    /// Before each growth step it averages the window's years for every ecoregion, compares them with the
    /// reference period, and writes one row per ecoregion and species to Density_climate_growth_log.csv.
    /// </summary>
    public static class ClimateGrowthLink
    {
        public const string LogFile = "Density_climate_growth_log.csv";

        private static AnnualClimateSummary[] reference;   // by ecoregion index
        private static Dictionary<long, AnnualClimateSummary> cache = new Dictionary<long, AnnualClimateSummary>();

        //---------------------------------------------------------------------
        /// <summary>
        /// Computes each active ecoregion's reference climate. Call after the climate library and
        /// diameter growth are initialized.
        /// </summary>
        public static void Initialize()
        {
            if (!ClimateGrowth.Enabled)
                return;
            if (!DiameterGrowth.Enabled)
                throw new ApplicationException("The diameter growth climate multiplier needs dynamic diameter growth.");

            reference = new AnnualClimateSummary[PlugIn.ModelCore.Ecoregions.Count];
            foreach (IEcoregion ecoregion in PlugIn.ModelCore.Ecoregions)
            {
                if (!ecoregion.Active)
                    continue;
                var years = new List<AnnualClimateSummary>();
                for (int year = ClimateGrowth.ReferenceFirstYear; year <= ClimateGrowth.ReferenceLastYear; year++)
                    years.Add(Summary(ecoregion, year, true));
                reference[ecoregion.Index] = ClimateGrowth.Mean(years);
                AnnualClimateSummary r = reference[ecoregion.Index];
                PlugIn.ModelCore.UI.WriteLine("   Climate growth reference {0}-{1}, ecoregion {2}: TAVE {3:0.00} C, PPT {4:0} mm, CMD {5:0} mm.",
                                              ClimateGrowth.ReferenceFirstYear, ClimateGrowth.ReferenceLastYear,
                                              ecoregion.Name, r.Tave, r.Ppt, r.Cmd);
            }

            using (StreamWriter log = new StreamWriter(LogFile, false))
                log.WriteLine("Time,Ecoregion,FirstYear,LastYear,TAVE,PPT,CMD,TAVE_A,LNPPT_A,CMD_A,Species,Multiplier");
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Sets every active ecoregion's climate multipliers for the growth step that ends at currentTime.
        /// </summary>
        public static void Update(int currentTime, int timestep)
        {
            if (!ClimateGrowth.Enabled)
                return;

            int window = ClimateGrowth.WindowYears > 0 ? ClimateGrowth.WindowYears : timestep;
            int firstSimYear = currentTime - window + 1;
            var culture = CultureInfo.InvariantCulture;

            using (StreamWriter log = new StreamWriter(LogFile, true))
            {
                foreach (IEcoregion ecoregion in PlugIn.ModelCore.Ecoregions)
                {
                    if (!ecoregion.Active)
                        continue;
                    var years = new List<AnnualClimateSummary>();
                    int firstYear = int.MaxValue, lastYear = int.MinValue;
                    for (int simYear = firstSimYear; simYear <= currentTime; simYear++)
                    {
                        int year = CalendarYear(simYear);
                        firstYear = Math.Min(firstYear, year);
                        lastYear = Math.Max(lastYear, year);
                        years.Add(Summary(ecoregion, year, false));
                    }
                    AnnualClimateSummary w = ClimateGrowth.Mean(years);
                    AnnualClimateSummary r = reference[ecoregion.Index];
                    ClimateGrowth.SetClimate(ecoregion, w, r);

                    double lnPptA = (w.Ppt > 0 && r.Ppt > 0) ? Math.Log(w.Ppt / r.Ppt) : 0.0;
                    foreach (ISpecies species in PlugIn.ModelCore.Species)
                    {
                        if (!ClimateGrowth.HasCoefficients(species))
                            continue;
                        log.WriteLine(string.Format(culture, "{0},{1},{2},{3},{4:0.000},{5:0.0},{6:0.0},{7:0.000},{8:0.0000},{9:0.0},{10},{11:0.0000}",
                                                    currentTime, ecoregion.Name, firstYear, lastYear, w.Tave, w.Ppt, w.Cmd,
                                                    w.Tave - r.Tave, lnPptA, w.Cmd - r.Cmd, species.Name,
                                                    ClimateGrowth.Multiplier(species, ecoregion)));
                    }
                }
            }
        }

        //---------------------------------------------------------------------
        // Calendar year of a simulation year. Climate library: as ClimateEstablishment (first year of future
        // climate + simulation year). Climate files: StartYear + simulation year - 1, as AgeCohorts dates the step.
        private static int CalendarYear(int simYear)
        {
            if (PlugIn.UsingClimateLibrary)
                return Climate.Future_MonthlyData.Keys.Min() + simYear;
            return PlugIn.StartDate.Year + simYear - 1;
        }

        //---------------------------------------------------------------------
        // One calendar year's summary for an ecoregion. Reference years must exist in the climate data;
        // simulation years outside the climate library's future data reuse its nearest year.
        private static AnnualClimateSummary Summary(IEcoregion ecoregion, int year, bool isReference)
        {
            long key = ((long)year << 20) | (long)ecoregion.Index;
            AnnualClimateSummary summary;
            if (cache.TryGetValue(key, out summary))
                return summary;

            double[] tmax = new double[12], tmin = new double[12], precip = new double[12];
            if (PlugIn.UsingClimateLibrary)
            {
                AnnualClimate_Monthly climate = LookupClimateLibrary(year, ecoregion, isReference);
                for (int m = 0; m < 12; m++)
                {
                    tmax[m] = climate.MonthlyMaxTemp[m];
                    tmin[m] = climate.MonthlyMinTemp[m];
                    precip[m] = climate.MonthlyPrecip[m] * 10.0;    // cm -> mm
                }
            }
            else
            {
                if (!isReference)
                    year = ClampToTable(ecoregion, year);
                for (int m = 0; m < 12; m++)
                {
                    ObservedClimate climate;
                    try
                    {
                        climate = ObservedClimate.GetData(ecoregion, new DateTime(year, m + 1, 15));
                    }
                    catch (Exception)
                    {
                        throw new ApplicationException(string.Format(
                            "Diameter growth climate multiplier: no climate for ecoregion {0}, year {1}, month {2} in its ClimateFileName table{3}.",
                            ecoregion.Name, year, m + 1, isReference ? " (ClimateReferenceYears)" : ""));
                    }
                    tmax[m] = climate.Tmax;
                    tmin[m] = climate.Tmin;
                    precip[m] = climate.Prec;                       // mm (PnET-style climate table)
                }
            }

            summary = ClimateGrowth.Annual(tmax, tmin, precip, EcoregionData.GetPnETEcoregion(ecoregion).Latitude);
            cache[key] = summary;
            return summary;
        }

        //---------------------------------------------------------------------
        // Simulation years past either end of an ecoregion's climate table reuse its first or last
        // single year (rows like "1600-1996" cover years before the first single year).
        private static Dictionary<int, int[]> tableYears = new Dictionary<int, int[]>();

        private static int ClampToTable(IEcoregion ecoregion, int year)
        {
            int[] range;
            if (!tableYears.TryGetValue(ecoregion.Index, out range))
            {
                range = new[] { int.MaxValue, int.MinValue };
                foreach (ObservedClimate record in ObservedClimate.GetClimateData(ecoregion))
                {
                    string[] ends = record.Year.Split('-');
                    int last = int.Parse(ends[ends.Length - 1], CultureInfo.InvariantCulture);
                    int first = int.Parse(ends[0], CultureInfo.InvariantCulture);
                    range[0] = Math.Min(range[0], first);
                    range[1] = Math.Max(range[1], last);
                }
                tableYears[ecoregion.Index] = range;
            }
            return Math.Min(Math.Max(year, range[0]), range[1]);
        }

        //---------------------------------------------------------------------
        private static AnnualClimate_Monthly LookupClimateLibrary(int year, IEcoregion ecoregion, bool isReference)
        {
            var future = Climate.Future_MonthlyData;
            var spinup = Climate.Spinup_MonthlyData;
            if (future.ContainsKey(year))
                return future[year][ecoregion.Index];
            if (spinup != null && spinup.ContainsKey(year))
                return spinup[year][ecoregion.Index];
            if (isReference)
                throw new ApplicationException(string.Format(
                    "Diameter growth climate multiplier: reference year {0} is in neither the spin-up nor the future climate data.", year));
            int nearest = Math.Min(Math.Max(year, future.Keys.Min()), future.Keys.Max());
            return future[nearest][ecoregion.Index];
        }
    }
}
