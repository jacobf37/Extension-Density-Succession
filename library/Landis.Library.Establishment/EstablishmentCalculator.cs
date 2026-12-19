//  Original author: Robert Scheller (NECN Succession)

using System;

namespace Landis.Library.Establishment
{
    /// <summary>
    /// Computes the probability that a species establishes on a site, using
    /// Liebig's Law of the Minimum over several climate and soil multipliers.
    /// It keeps no state and has no LANDIS-II runtime dependencies.
    /// </summary>
    public static class EstablishmentCalculator
    {
        /// <summary>
        /// Calculates establishment probability and its component multipliers.
        /// </summary>
        /// <param name="species">Species establishment traits.</param>
        /// <param name="site">Annual site/climate conditions.</param>
        /// <param name="probEstablishAdjust">Global scalar applied to the final probability.</param>
        public static EstablishmentResult Calculate(SpeciesEstablishmentParameters species,
                                                    SiteEstablishmentConditions site,
                                                    double probEstablishAdjust)
        {
            var result = new EstablishmentResult
            {
                SoilWaterMultiplier = 1.0,
                SoilDrainMultiplier = 1.0
            };

            bool tooFewGrowingDays;
            result.DryDaysMultiplier = SoilMoistureMultiplier(site.BeginGrowingDay, site.EndGrowingDay,
                                                              site.DryDays, species.MaxDrought,
                                                              out tooFewGrowingDays);
            result.TooFewGrowingDays = tooFewGrowingDays;

            result.DegreeDayMultiplier = BotkinDegreeDayMultiplier(site.GrowingDegreeDays, species.GDDMin, species.GDDMax);
            result.MinJanTempMultiplier = MinJanuaryTempMultiplier(site.JanuaryMeanTemp, species.MinJanTemp);

            // Only apply the CWD limit when both CWD parameters are provided (0 is the default value).
            if (species.CWDBegin > 0 & species.CWDMax > 0)
                result.CWDMultiplier = CWDMultiplier(site.ClimaticWaterDeficit, species.CWDBegin, species.CWDMax);
            else
                result.CWDMultiplier = 1;

            // Limit establishment on poorly drained soils (for example, wetlands).
            if (site.SoilDrain < species.MinSoilDrain)
                result.SoilDrainMultiplier = 0.0;

            // Liebig's Law of the Minimum
            double minMultiplier = Math.Min(result.DegreeDayMultiplier, result.DryDaysMultiplier);
            minMultiplier = Math.Min(result.MinJanTempMultiplier, minMultiplier);
            minMultiplier = Math.Min(result.CWDMultiplier, minMultiplier);
            minMultiplier = Math.Min(result.SoilDrainMultiplier, minMultiplier);
            minMultiplier = Math.Min(minMultiplier, result.SoilWaterMultiplier);

            result.Probability = minMultiplier * probEstablishAdjust;
            return result;
        }

        //---------------------------------------------------------------------------
        /// <summary>
        /// Soil moisture (dry days) multiplier: sqrt((maxDrought - dryDays) / maxDrought),
        /// where maxDrought = maxDroughtFraction * growing season length. Returns 0 when dryDays exceeds maxDrought.
        /// </summary>
        public static double SoilMoistureMultiplier(double beginGrowingDay, double endGrowingDay, double dryDays,
                                                    double maxDroughtFraction, out bool tooFewGrowingDays)
        {
            double growDays = endGrowingDay - beginGrowingDay + 1.0;
            double maxDrought = maxDroughtFraction * growDays;
            tooFewGrowingDays = growDays < 2.0;

            if (maxDrought < dryDays)
                return 0.0;
            if (maxDrought <= 0.0)
                return 0.0;   // no drought tolerance and no dry days: avoid 0 / 0

            return Math.Sqrt((maxDrought - dryDays) / maxDrought);
        }

        //---------------------------------------------------------------------------
        /// <summary>
        /// Climatic water deficit multiplier. It is 1 below cwdBegin, falls linearly to 0 at cwdMax, and is 0 above cwdMax.
        /// </summary>
        public static double CWDMultiplier(double cwd, double cwdBegin, double cwdMax)
        {
            double cwdMultiplier = (cwd - cwdBegin) / (cwdMax - cwdBegin);
            if (cwd < cwdBegin) cwdMultiplier = 0;
            if (cwd > cwdMax) cwdMultiplier = 1;
            return 1 - cwdMultiplier;
        }

        //---------------------------------------------------------------------------
        /// <summary>
        /// Botkin parabolic degree-day multiplier (Botkin et al. 1972, J. Ecol. 60:849-87), floored at 0.
        /// </summary>
        public static double BotkinDegreeDayMultiplier(double growingDegreeDays, double gddMin, double gddMax)
        {
            double totalGDD = gddMax - gddMin;
            double degDayGF = (4.0 * (growingDegreeDays - gddMin) * (gddMax - growingDegreeDays)) / (totalGDD * totalGDD);

            if (degDayGF < 0) degDayGF = 0.0;
            return degDayGF;
        }

        //---------------------------------------------------------------------------
        /// <summary>
        /// Returns 0 if the mean January temperature is below the species minimum, otherwise 1.
        /// </summary>
        public static double MinJanuaryTempMultiplier(double januaryMeanTemp, double speciesMinimum)
        {
            return januaryMeanTemp < speciesMinimum ? 0.0 : 1.0;
        }
    }
}
