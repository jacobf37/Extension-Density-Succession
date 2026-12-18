using Landis.Core;
using Landis.SpatialModeling;
using System;
using System.IO;

namespace Landis.Library.Establishment
{
    /// <summary>
    /// The establishment input layers for a landscape: species parameters, soil maps and per-site soil water state.
    /// A succession extension uses it like this:
    /// <list type="number">
    /// <item><c>Initialize(core, inputFile)</c> once.</item>
    /// <item><c>RunYear(site, weather, standingBiomass, litterBiomass)</c> once per site per simulated year.</item>
    /// <item><c>Calculate(species, site)</c> when deciding whether a species establishes.</item>
    /// </list>
    /// </summary>
    public class EstablishmentModel
    {
        private ICore core;
        private EstablishmentInputFile input;
        private ISiteVar<SoilProperties> soil;
        private ISiteVar<SoilWaterState> water;

        /// <summary>The parsed input file.</summary>
        public EstablishmentInputFile Parameters { get { return input; } }

        /// <summary>Soil properties per site.</summary>
        public ISiteVar<SoilProperties> Soil { get { return soil; } }

        /// <summary>Soil water state and annual dry days/CWD per site.</summary>
        public ISiteVar<SoilWaterState> Water { get { return water; } }

        //---------------------------------------------------------------------
        /// <summary>
        /// Reads the input file and soil maps. Soil water starts at field capacity.
        /// </summary>
        public void Initialize(ICore modelCore, string inputFilePath)
        {
            core = modelCore;
            core.UI.WriteLine("   Loading establishment parameters from \"{0}\" ...", inputFilePath);
            input = EstablishmentInputFile.Read(inputFilePath, core.Species);

            SoilWaterModel.WaterLossFactor1 = input.WaterLossFactor1;
            SoilWaterModel.WaterLossFactor2 = input.WaterLossFactor2;

            soil = core.Landscape.NewSiteVar<SoilProperties>();
            water = core.Landscape.NewSiteVar<SoilWaterState>();

            ReadMap(input.SoilDepthMap, "soil depth", 0.0, 10000.0, (ref SoilProperties s, double v) => s.Depth = v);
            ReadMap(input.SoilFieldCapacityMap, "field capacity", 0.0, 1.0, (ref SoilProperties s, double v) => s.FieldCapacity = v);
            ReadMap(input.SoilWiltingPointMap, "wilting point", 0.0, 1.0, (ref SoilProperties s, double v) => s.WiltingPoint = v);
            ReadMap(input.SoilDrainMap, "soil drainage", 0.0, 1.0, (ref SoilProperties s, double v) => s.Drain = v);
            ReadMap(input.StormFlowFractionMap, "storm flow fraction", 0.0, 1.0, (ref SoilProperties s, double v) => s.StormFlowFraction = v);
            ReadMap(input.BaseFlowFractionMap, "base flow fraction", 0.0, 1.0, (ref SoilProperties s, double v) => s.BaseFlowFraction = v);
            if (input.SlopeMap != null)
            {
                ReadMap(input.SlopeMap, "slope", 0.0, 90.0, (ref SoilProperties s, double v) => s.Slope = v);
                ReadMap(input.AspectMap, "aspect", 0.0, 360.0, (ref SoilProperties s, double v) => s.Aspect = v);
            }

            foreach (ActiveSite site in core.Landscape)
            {
                SoilProperties s = soil[site];
                if (s.Depth <= 0.0 || s.FieldCapacity <= s.WiltingPoint)
                    throw new ApplicationException(string.Format(
                        "Establishment soil maps: site row {0}, column {1} needs soil depth > 0 and field capacity > wilting point (depth={2}, FC={3}, WP={4}).",
                        site.Location.Row, site.Location.Column, s.Depth, s.FieldCapacity, s.WiltingPoint));

                water[site] = new SoilWaterState { SoilWater = s.Depth * s.FieldCapacity };
            }
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Runs the soil water model for one year at a site. Call it once per simulated year, in order.
        /// </summary>
        /// <param name="standingBiomass">Live plus standing dead biomass (g/m2). Pass 0 if unknown.</param>
        /// <param name="litterBiomass">Surface litter biomass (g/m2). Pass 0 if unknown.</param>
        public void RunYear(ActiveSite site, AnnualWeather weather, double standingBiomass, double litterBiomass)
        {
            SoilWaterModel.RunYear(water[site], soil[site], weather, standingBiomass, litterBiomass);
        }

        //---------------------------------------------------------------------
        /// <summary>
        /// Establishment probability for a species on a site, using the most recent year passed to <see cref="RunYear"/>.
        /// </summary>
        public EstablishmentResult Calculate(ISpecies species, ActiveSite site)
        {
            SoilWaterState state = water[site];
            AnnualWeather weather = state.LastWeather;
            if (weather == null)
                throw new InvalidOperationException("EstablishmentModel.Calculate was called before RunYear for this site.");

            var conditions = new SiteEstablishmentConditions
            {
                GrowingDegreeDays = weather.GrowingDegreeDays,
                BeginGrowingDay = weather.BeginGrowingDay,
                EndGrowingDay = weather.EndGrowingDay,
                JanuaryMeanTemp = weather.Months[0].MeanTemp,
                DryDays = state.AnnualDryDays,
                SoilDrain = soil[site].Drain,
                ClimaticWaterDeficit = state.AnnualClimaticWaterDeficit
            };

            EstablishmentResult result = EstablishmentCalculator.Calculate(input.Species[species.Index], conditions, input.ProbEstablishAdjust);

            if (result.TooFewGrowingDays)
                core.UI.WriteLine("WARNING: Establishment: BeginGrow={0}, EndGrow={1}, dryDays={2} at site row {3}, column {4}.",
                                  weather.BeginGrowingDay, weather.EndGrowingDay, state.AnnualDryDays, site.Location.Row, site.Location.Column);

            return result;
        }

        //---------------------------------------------------------------------
        private delegate void SoilSetter(ref SoilProperties soilProperties, double value);

        private void ReadMap(string path, string description, double min, double max, SoilSetter set)
        {
            core.UI.WriteLine("   Reading {0} map \"{1}\" ...", description, path);
            IInputRaster<EstablishmentPixel> map;
            try
            {
                map = core.OpenRaster<EstablishmentPixel>(path);
            }
            catch (FileNotFoundException)
            {
                throw new ApplicationException(string.Format("Establishment: {0} map not found: {1}", description, path));
            }

            using (map)
            {
                EstablishmentPixel pixel = map.BufferPixel;
                foreach (Site site in core.Landscape.AllSites)
                {
                    map.ReadBufferPixel();
                    if (!site.IsActive)
                        continue;

                    double value = pixel.MapCode.Value;
                    if (value < min || value > max)
                        throw new ApplicationException(string.Format(
                            "Establishment: {0} value {1} is not between {2} and {3} in {4}. Site row {5}, column {6}.",
                            description, value, min, max, path, site.Location.Row, site.Location.Column));

                    SoilProperties s = soil[site];
                    set(ref s, value);
                    soil[site] = s;
                }
            }
        }
    }

    /// <summary>A single-band raster pixel of doubles.</summary>
    internal class EstablishmentPixel : Pixel
    {
        public Band<double> MapCode = "The numeric value for each raster cell";

        public EstablishmentPixel()
        {
            SetBands(MapCode);
        }
    }
}
