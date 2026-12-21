//  Author: Robert Scheller, Melissa Lucash

using Landis.Core;
using Landis.Library.Climate;
using System;
using System.Collections.Generic;
using System.Linq;
using Landis.Library.DensityCohorts;

namespace Landis.Extension.Succession.Density
{
    /// <summary>
    /// Climate library (v6, LANDIS-II v8) data for Density Succession. The library holds one
    /// AnnualClimate per ecoregion and simulation year (1-based): Climate.FutureEcoregionYearClimate
    /// for the simulation and Climate.SpinupEcoregionYearClimate for spin-up. AnnualWeather is the
    /// current year's climate for each ecoregion.
    /// </summary>
    public class ClimateRegionData
    {
        public static Library.Parameters.Ecoregions.AuxParm<AnnualClimate> AnnualWeather;

        //  Calendar year -> climate, by ecoregion index (spin-up and future input years).
        private static Dictionary<int, AnnualClimate>[] byCalendarYear;

        //---------------------------------------------------------------------
        public static void Initialize()
        {
            AnnualWeather = new Library.Parameters.Ecoregions.AuxParm<AnnualClimate>(PlugIn.ModelCore.Ecoregions);

            //  Latitude is an ecoregion parameter (EcoregionParameters file)
            Dictionary<string, double> latitudes = new Dictionary<string, double>();
            foreach (IEcoregion ecoregion in PlugIn.ModelCore.Ecoregions)
                latitudes[ecoregion.Name] = ecoregion.Active ? EcoregionData.GetPnETEcoregion(ecoregion).Latitude : 0.0;
            Climate.GenerateEcoregionClimateData(latitudes);

            byCalendarYear = new Dictionary<int, AnnualClimate>[PlugIn.ModelCore.Ecoregions.Count];
            foreach (IEcoregion ecoregion in PlugIn.ModelCore.Ecoregions.Where(x => x.Active))
            {
                var years = new Dictionary<int, AnnualClimate>();
                AddYears(years, Climate.SpinupEcoregionYearClimate[ecoregion.Index]);
                AddYears(years, Climate.FutureEcoregionYearClimate[ecoregion.Index]);   // future wins
                byCalendarYear[ecoregion.Index] = years;

                AnnualWeather[ecoregion] = FutureYear(ecoregion, 1);  // placeholder to get things started
            }
        }

        private static void AddYears(Dictionary<int, AnnualClimate> years, List<AnnualClimate> list)
        {
            if (list == null)
                return;
            foreach (AnnualClimate climate in list)
                if (climate != null)
                    years[climate.CalendarYear] = climate;
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Sets AnnualWeather to each active ecoregion's future climate for a simulation year.
        /// </summary>
        public static void SetAllEcoregionsFutureAnnualClimate(int simYear)
        {
            foreach (IEcoregion ecoregion in PlugIn.ModelCore.Ecoregions.Where(x => x.Active))
                AnnualWeather[ecoregion] = FutureYear(ecoregion, simYear);
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Annual potential evapotranspiration (mm) of an ecoregion's current AnnualWeather.
        /// Climate library v6 has no annual AET, so the "Succession.PET" site variable, which
        /// carried AnnualAET under v7, now carries the sum of the library's monthly PET (cm x 10).
        /// </summary>
        public static double AnnualPET(IEcoregion ecoregion)
        {
            AnnualClimate weather = AnnualWeather[ecoregion];
            return weather == null ? 0.0 : weather.MonthlyPET.Sum() * 10.0;
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// An ecoregion's future climate for a simulation year (1-based). Years before 1 use
        /// year 1, and years past the end of the data use the last year.
        /// </summary>
        public static AnnualClimate FutureYear(IEcoregion ecoregion, int simYear)
        {
            List<AnnualClimate> years = Climate.FutureEcoregionYearClimate[ecoregion.Index];
            if (years == null || years.Count < 2)
                throw new ApplicationException(string.Format("Climate library: no future climate for ecoregion {0}.", ecoregion.Name));
            int year = Math.Min(Math.Max(simYear, 1), years.Count - 1);
            return years[year];
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// The calendar year of a simulation year's future climate.
        /// </summary>
        public static int FutureCalendarYear(int simYear)
        {
            IEcoregion ecoregion = PlugIn.ModelCore.Ecoregions.First(x => x.Active);
            return FutureYear(ecoregion, simYear).CalendarYear;
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// An ecoregion's climate for a calendar year from the spin-up or future input data, or
        /// null if neither has that year.
        /// </summary>
        public static AnnualClimate CalendarYear(IEcoregion ecoregion, int calendarYear)
        {
            AnnualClimate climate;
            Dictionary<int, AnnualClimate> years = byCalendarYear[ecoregion.Index];
            return years != null && years.TryGetValue(calendarYear, out climate) ? climate : null;
        }

        /// <summary>The first and last calendar years of an ecoregion's climate data.</summary>
        public static void CalendarYearRange(IEcoregion ecoregion, out int first, out int last)
        {
            Dictionary<int, AnnualClimate> years = byCalendarYear[ecoregion.Index];
            first = years.Keys.Min();
            last = years.Keys.Max();
        }
    }
}
