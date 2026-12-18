namespace Landis.Library.Establishment
{
    /// <summary>
    /// Species traits that control establishment.
    /// </summary>
    public struct SpeciesEstablishmentParameters
    {
        /// <summary>Minimum growing degree days (Botkin curve lower bound).</summary>
        public double GDDMin;

        /// <summary>Maximum growing degree days (Botkin curve upper bound).</summary>
        public double GDDMax;

        /// <summary>Minimum mean January temperature (deg C).</summary>
        public double MinJanTemp;

        /// <summary>Maximum tolerable fraction of the growing season that can be dry days.</summary>
        public double MaxDrought;

        /// <summary>Minimum soil drainage (0-1). Sites drained less than this cannot be established on.</summary>
        public double MinSoilDrain;

        /// <summary>CWD at which establishment begins to decline. 0 disables the CWD limit.</summary>
        public double CWDBegin;

        /// <summary>CWD at which establishment reaches zero. 0 disables the CWD limit.</summary>
        public double CWDMax;
    }

    /// <summary>
    /// Annual climate and site conditions for one site in one year.
    /// </summary>
    public struct SiteEstablishmentConditions
    {
        /// <summary>Annual growing degree days.</summary>
        public double GrowingDegreeDays;

        /// <summary>Julian day the growing season begins.</summary>
        public double BeginGrowingDay;

        /// <summary>Julian day the growing season ends.</summary>
        public double EndGrowingDay;

        /// <summary>Mean January temperature (deg C).</summary>
        public double JanuaryMeanTemp;

        /// <summary>Number of dry days in the growing season.</summary>
        public double DryDays;

        /// <summary>Soil drainage (0-1).</summary>
        public double SoilDrain;

        /// <summary>Annual climatic water deficit (PET - AET).</summary>
        public double ClimaticWaterDeficit;
    }

    /// <summary>
    /// The establishment probability and the multipliers it was computed from.
    /// </summary>
    public struct EstablishmentResult
    {
        /// <summary>Final establishment probability: the smallest multiplier times the adjustment factor.</summary>
        public double Probability;

        /// <summary>Dry-days (soil moisture) multiplier.</summary>
        public double DryDaysMultiplier;

        /// <summary>Botkin growing-degree-day multiplier.</summary>
        public double DegreeDayMultiplier;

        /// <summary>Minimum January temperature multiplier (0 or 1).</summary>
        public double MinJanTempMultiplier;

        /// <summary>Climatic water deficit multiplier.</summary>
        public double CWDMultiplier;

        /// <summary>Soil drainage multiplier (0 or 1).</summary>
        public double SoilDrainMultiplier;

        /// <summary>Soil water multiplier. This is always 1 for now (a placeholder for a future wet-site limit).</summary>
        public double SoilWaterMultiplier;

        /// <summary>True when the growing season was shorter than 2 days. Callers may want to log a warning.</summary>
        public bool TooFewGrowingDays;
    }
}
