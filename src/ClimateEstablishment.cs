using Landis.Core;
using Landis.Library.Climate;
using Landis.Library.DensityCohorts;
using Landis.Library.Establishment;
using Landis.SpatialModeling;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Landis.Extension.Succession.Density
{
    /// <summary>
    /// Connects Landis.Library.Establishment to Density-Succession. Used when EstablishmentMethod is Climate.
    /// It turns the climate library's annual climate into library inputs and runs the soil water model each simulated year.
    /// </summary>
    public static class ClimateEstablishment
    {
        public const string TableMethod = "Table";
        public const string ClimateMethod = "Climate";

        public static EstablishmentModel Model { get; private set; }

        public static bool Enabled { get { return Model != null; } }

        // simulation year -> weather for each ecoregion (by ecoregion index)
        private static Dictionary<int, AnnualWeather[]> weatherByYear;

        //---------------------------------------------------------------------
        public static void Initialize(string inputFile)
        {
            if (!PlugIn.UsingClimateLibrary)
                throw new ApplicationException(string.Format("{0} {1} requires the climate library: provide {2}.",
                                                             Names.EstablishmentMethod, ClimateMethod, Names.ClimateConfigFile));

            weatherByYear = new Dictionary<int, AnnualWeather[]>();
            Model = new EstablishmentModel();
            Model.Initialize(PlugIn.ModelCore, inputFile);
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Runs the soil water model for each simulated year from lastYear - years + 1 to lastYear.
        /// </summary>
        public static void RunYears(ActiveSite site, int lastYear, int years, double standingBiomass)
        {
            IEcoregion ecoregion = PlugIn.ModelCore.Ecoregion[site];
            for (int year = Math.Max(0, lastYear - years + 1); year <= lastYear; year++)
                Model.RunYear(site, GetWeather(year, ecoregion), standingBiomass, 0.0);  // Density doesn't track litter
        }

        //---------------------------------------------------------------------
        public static double Probability(ISpecies species, ActiveSite site)
        {
            return Model.Calculate(species, site).Probability;
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Live biomass (g/m2) of the cohorts on a site, used for canopy interception.
        /// </summary>
        public static double StandingBiomass(SiteCohorts siteCohorts)
        {
            double total = 0.0;
            if (siteCohorts == null)
                return total;
            foreach (Cohort cohort in siteCohorts.AllCohorts)
                total += cohort.Biomass;
            return total;
        }

        //---------------------------------------------------------------------
        private static AnnualWeather GetWeather(int year, IEcoregion ecoregion)
        {
            AnnualWeather[] byEcoregion;
            if (!weatherByYear.TryGetValue(year, out byEcoregion))
            {
                byEcoregion = new AnnualWeather[PlugIn.ModelCore.Ecoregions.Count];
                weatherByYear[year] = byEcoregion;
            }

            if (byEcoregion[ecoregion.Index] == null)
                byEcoregion[ecoregion.Index] = Convert(LookupClimate(year, ecoregion));

            return byEcoregion[ecoregion.Index];
        }

        // Year 0 uses spin-up climate, like ClimateRegionData.SetSingleAnnualClimate. After the last year of
        // future climate data, the last year is reused.
        private static AnnualClimate_Monthly LookupClimate(int year, IEcoregion ecoregion)
        {
            var future = Climate.Future_MonthlyData;
            int firstYear = future.Keys.Min();
            int actualYear = firstYear + year;

            if (year == 0 && Climate.Spinup_MonthlyData != null && Climate.Spinup_MonthlyData.ContainsKey(actualYear))
                return Climate.Spinup_MonthlyData[actualYear][ecoregion.Index];

            if (!future.ContainsKey(actualYear))
                actualYear = Math.Min(Math.Max(actualYear, firstYear), future.Keys.Max());

            return future[actualYear][ecoregion.Index];
        }

        private static AnnualWeather Convert(AnnualClimate_Monthly climate)
        {
            if (climate == null)
                throw new ApplicationException("Climate establishment: no climate data for an active ecoregion.");

            var weather = new AnnualWeather
            {
                BeginGrowingDay = climate.BeginGrowing,
                EndGrowingDay = climate.EndGrowing,
                GrowingDegreeDays = climate.GrowingDegreeDays
            };

            for (int month = 0; month < 12; month++)
            {
                weather.Months[month] = new MonthlyWeather
                {
                    Precipitation = climate.MonthlyPrecip[month],   // cm
                    MeanTemp = climate.MonthlyTemp[month],
                    MaxTemp = climate.MonthlyMaxTemp[month],
                    MinTemp = climate.MonthlyMinTemp[month],
                    PET = climate.MonthlyPET[month]                 // cm
                };
            }
            return weather;
        }
    }
}
