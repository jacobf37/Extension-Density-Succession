//  Adapted from NECN Succession SoilWater.Run (CENTURY h2olos.f lineage:
//  Parton, Pulliam, Lucash, Henne, Flake). Carbon and nitrogen pools are removed,
//  and canopy and litter cover are supplied by the host extension.

using System;

namespace Landis.Library.Establishment
{
    /// <summary>
    /// Soil properties for one site (read from the soil input maps).
    /// </summary>
    public struct SoilProperties
    {
        /// <summary>Soil depth (cm).</summary>
        public double Depth;
        /// <summary>Field capacity (volumetric fraction).</summary>
        public double FieldCapacity;
        /// <summary>Wilting point (volumetric fraction).</summary>
        public double WiltingPoint;
        /// <summary>Soil drainage (0-1). Used by the establishment calculation.</summary>
        public double Drain;
        /// <summary>Fraction of water above field capacity lost as storm flow each month.</summary>
        public double StormFlowFraction;
        /// <summary>Fraction of remaining soil water lost as base flow each month.</summary>
        public double BaseFlowFraction;
        /// <summary>Slope (degrees). 0 if not provided.</summary>
        public double Slope;
        /// <summary>Aspect (degrees from north). 0 if not provided.</summary>
        public double Aspect;
    }

    /// <summary>
    /// One month of climate. Precipitation and PET are in cm, the climate library's units.
    /// </summary>
    public struct MonthlyWeather
    {
        public double Precipitation;
        public double MeanTemp;
        public double MaxTemp;
        public double MinTemp;
        public double PET;
    }

    /// <summary>
    /// One year of climate for a climate region.
    /// </summary>
    public class AnnualWeather
    {
        /// <summary>Twelve months, January first.</summary>
        public MonthlyWeather[] Months = new MonthlyWeather[12];
        /// <summary>Julian day the growing season begins.</summary>
        public int BeginGrowingDay;
        /// <summary>Julian day the growing season ends.</summary>
        public int EndGrowingDay;
        /// <summary>Annual growing degree days.</summary>
        public double GrowingDegreeDays;
    }

    /// <summary>
    /// Soil water state that carries over between months, plus annual totals.
    /// </summary>
    public class SoilWaterState
    {
        /// <summary>End-of-month soil water (cm).</summary>
        public double SoilWater;
        /// <summary>Snowpack water equivalent (cm).</summary>
        public double LiquidSnowpack;
        /// <summary>Dry days in the growing season this year.</summary>
        public int AnnualDryDays;
        /// <summary>Climatic water deficit (PET - AET) summed over the year.</summary>
        public double AnnualClimaticWaterDeficit;
        /// <summary>Annual actual evapotranspiration (cm).</summary>
        public double AnnualAET;
        /// <summary>The weather of the last simulated year. Null until the first year is run.</summary>
        public AnnualWeather LastWeather;
    }

    /// <summary>
    /// A monthly bucket soil water model. It tracks snowpack, interception, bare-soil evaporation,
    /// AET, storm flow and base flow, and gives the two values establishment needs:
    /// growing-season dry days and the annual climatic water deficit.
    /// </summary>
    public static class SoilWaterModel
    {
        public static readonly int[] FirstDayOfMonth = { 0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334 };
        public static readonly int[] DaysInMonth = { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };

        /// <summary>Scales canopy interception (NECN WaterLossFactor1). Default 1.</summary>
        public static double WaterLossFactor1 = 1.0;

        /// <summary>Scales bare-soil evaporation (NECN WaterLossFactor2). Default 1.</summary>
        public static double WaterLossFactor2 = 1.0;

        //---------------------------------------------------------------------
        /// <summary>
        /// Runs all twelve months of one year. It resets the annual totals first, and stores the weather for establishment to use.
        /// </summary>
        /// <param name="standingBiomass">Live plus standing dead biomass (g/m2), used for canopy interception.</param>
        /// <param name="litterBiomass">Surface litter biomass (g/m2), used for interception and bare-soil evaporation.</param>
        public static void RunYear(SoilWaterState state, SoilProperties soil, AnnualWeather weather,
                                   double standingBiomass, double litterBiomass)
        {
            state.AnnualDryDays = 0;
            state.AnnualClimaticWaterDeficit = 0.0;
            state.AnnualAET = 0.0;

            for (int month = 0; month < 12; month++)
                RunMonth(state, soil, weather.Months[month], month, weather.BeginGrowingDay, weather.EndGrowingDay,
                         standingBiomass, litterBiomass);

            state.LastWeather = weather;
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Runs one month. It updates soil water and snowpack, and adds to the annual dry days, CWD and AET.
        /// </summary>
        public static void RunMonth(SoilWaterState state, SoilProperties soil, MonthlyWeather weather, int month,
                                    int beginGrowing, int endGrowing, double standingBiomass, double litterBiomass)
        {
            double precipitation = weather.Precipitation;
            double PET = weather.PET;
            if (double.IsNaN(PET) || PET < 0)
                throw new ApplicationException(string.Format("Establishment soil water: PET is missing or negative ({0}) in month {1}.", PET, month + 1));

            double soilWater = state.SoilWater;
            double liquidSnowpack = state.LiquidSnowpack;
            double AET = 0.0;

            double waterFull = soil.Depth * soil.FieldCapacity;   // cm
            double waterEmpty = soil.Depth * soil.WiltingPoint;   // cm

            if (waterFull == waterEmpty || soil.WiltingPoint > soil.FieldCapacity)
                throw new ApplicationException(string.Format("Establishment soil water: field capacity ({0}) must be greater than wilting point ({1}).",
                                                             soil.FieldCapacity, soil.WiltingPoint));

            // Adjust PET for slope and aspect (Bugmann 1994; Schumacher 2004)
            double slAsp = CalculateSlopeAspectEffect(soil.Slope, soil.Aspect);
            if (slAsp > 0)
                PET = PET * (1 + slAsp * 0.125);
            else
                PET = PET * (1 + slAsp * 0.063);

            // Snow accumulates when tmin <= 0
            if (weather.MinTemp <= 0.0)
            {
                liquidSnowpack += precipitation;
                precipitation = 0.0;
            }
            else
            {
                soilWater += precipitation;
            }

            double remainingPET = PET;

            // Snowmelt
            if (liquidSnowpack > 0.0 && weather.MaxTemp > 0.0)
            {
                double snowMeltFraction = Math.Min(Math.Max((weather.MaxTemp * 0.05) + 0.024, 0.0), 1.0);
                double addToSoil = Math.Min(liquidSnowpack * snowMeltFraction, liquidSnowpack);
                liquidSnowpack = Math.Max(liquidSnowpack - addToSoil, 0.0);
                soilWater += addToSoil;
            }

            // Sublimation from the snowpack (0.87 relates heat of fusion of ice vs. liquid water)
            if (liquidSnowpack > 0.0)
            {
                double evaporatedSnow = Math.Min(PET * 0.87, liquidSnowpack);
                liquidSnowpack -= evaporatedSnow;
                remainingPET = Math.Max(remainingPET - evaporatedSnow / 0.87, 0.0);
                AET += evaporatedSnow / 0.87;
            }

            // Canopy interception and bare soil evaporation when there is no snow cover
            if (liquidSnowpack <= 0.0)
            {
                double standing = Math.Min(Math.Max(standingBiomass, 0.0), 800.0);
                double litter = Math.Min(Math.Max(litterBiomass, 0.0), 400.0);

                double canopyIntercept = ((0.0003 * litter) + (0.0006 * standing)) * WaterLossFactor1;
                double bareSoilEvap = 0.5 * Math.Exp((-0.002 * litter) - (0.004 * standing)) * WaterLossFactor2;

                double soilEvaporation = Math.Min((bareSoilEvap + canopyIntercept) * precipitation, 0.4 * remainingPET);
                soilEvaporation = Math.Min(soilEvaporation, soilWater);

                soilWater = Math.Max(soilWater - soilEvaporation, 0.0);
                AET += soilEvaporation;
                remainingPET = Math.Max(remainingPET - soilEvaporation, 0.0);
            }

            double waterMax = soilWater;

            // Storm flow from water above field capacity
            if (soilWater > waterFull)
            {
                double stormFlow = (soilWater - waterFull) * soil.StormFlowFraction;
                soilWater = Math.Max(soilWater - stormFlow, 0.0);
            }

            // Actual evapotranspiration (Bergstrom 1992)
            double tempAET;
            if (soilWater - waterEmpty >= remainingPET)
                tempAET = remainingPET;
            else
                tempAET = Math.Min(remainingPET * ((soilWater - waterEmpty) / (waterFull - waterEmpty)), soilWater - waterEmpty);
            tempAET = Math.Max(tempAET, 0.0);

            soilWater = Math.Max(soilWater - tempAET, 0.0);
            AET = Math.Max(AET + tempAET, 0.0);

            // Base flow, then anything still above field capacity drains
            double baseFlow = Math.Max(soilWater * soil.BaseFlowFraction, 0.0);
            soilWater = Math.Max(soilWater - baseFlow, 0.0);
            double surplus = Math.Max(soilWater - waterFull, 0.0);
            soilWater = Math.Max(soilWater - surplus, 0.0);

            state.SoilWater = soilWater;
            state.LiquidSnowpack = liquidSnowpack;
            state.AnnualAET += AET;
            state.AnnualClimaticWaterDeficit += (PET - AET);
            state.AnnualDryDays += CalculateDryDays(month, beginGrowing, endGrowing, waterEmpty, soilWater, waterMax);
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Number of growing-season days in the month when soil water is below the wilting point.
        /// Assumes soil water changes linearly between waterMin and waterMax during the month.
        /// </summary>
        public static int CalculateDryDays(int month, int beginGrowing, int endGrowing, double waterEmpty, double waterMin, double waterMax)
        {
            int beginJulianDay = FirstDayOfMonth[month];
            int endJulianDay = beginJulianDay + DaysInMonth[month];

            int daysWithinGrowingSeason = Math.Max(0, Math.Min(endJulianDay, endGrowing) - Math.Max(beginJulianDay, beginGrowing));

            double fractionOfDaysBelowWaterEmpty;
            if (waterMin < waterMax)
                fractionOfDaysBelowWaterEmpty = Math.Min(1.0, (Math.Max(waterEmpty, waterMin) - waterMin) / (waterMax - waterMin));
            else
                fractionOfDaysBelowWaterEmpty = waterMin < waterEmpty ? 1.0 : 0.0;

            return (int)Math.Round(daysWithinGrowingSeason * fractionOfDaysBelowWaterEmpty, 0);
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Slope/aspect PET modifier. Returns 0 on slopes of 10 degrees or less.
        /// </summary>
        public static double CalculateSlopeAspectEffect(double slope, double aspect)
        {
            if (slope > 30)
            {
                if (aspect >= 0 & aspect <= 90) return -2 + (aspect / 90);
                if (aspect > 90 & aspect <= 180) return -1 + ((aspect - 90) / 30);
                if (aspect > 180 & aspect <= 270) return 2 - ((aspect - 180) / 90);
                if (aspect > 270 & aspect <= 360) return 1 - ((aspect - 270) / 30);
                return 0;
            }
            if (slope > 10)
            {
                if (aspect >= 0 & aspect <= 180) return -1 + (aspect / 90);
                return 1 - ((aspect - 180) / 90);
            }
            return 0;
        }
    }
}
