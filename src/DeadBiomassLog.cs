using Landis.Library.DensityCohorts;
using Landis.Library.SnagCohorts;
using Landis.SpatialModeling;
using System;
using System.Globalization;
using System.IO;

namespace Landis.Extension.Succession.Density
{
    /// <summary>
    /// Writes the dead biomass pools of every active site to a CSV file at
    /// time 0 and after each succession timestep, with the live-tree leaf
    /// litterfall rate of the timestep just ended (0 at time 0, and when no
    /// leaf longevities are given).
    /// </summary>
    public static class DeadBiomassLog
    {
        public const string FileName = "Density_DeadBiomass_Log.csv";

        private const string Header = "Time,Row,Column,Ecoregion,Litter_gm2,FWD_gm2,CWD1_gm2,CWD2_gm2,CWD3_gm2,StandingSnag_gm2,LeafLitterfall_gm2yr";

        /// <summary>Starts a new log file, replacing an old one.</summary>
        public static void Initialize()
        {
            File.WriteAllText(FileName, Header + Environment.NewLine);
        }

        /// <summary>Appends a row for each active site.</summary>
        public static void Write(int time, ISiteVar<SiteSnagCohorts> snagCohorts)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            using (StreamWriter writer = new StreamWriter(FileName, true))
            {
                foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
                {
                    DeadBiomassPools pools = DeadBiomass.GetPools(site);
                    double snagB = snagCohorts[site] == null ? 0 : snagCohorts[site].TotalBiomass.Total;
                    writer.WriteLine(string.Join(",",
                        time.ToString(c),
                        site.Location.Row.ToString(c),
                        site.Location.Column.ToString(c),
                        Quote(PlugIn.ModelCore.Ecoregion[site].Name),
                        pools.Litter.ToString("0.###", c),
                        pools.FWD.ToString("0.###", c),
                        pools.CWD1.ToString("0.###", c),
                        pools.CWD2.ToString("0.###", c),
                        pools.CWD3.ToString("0.###", c),
                        snagB.ToString("0.###", c),
                        DeadBiomass.AnnualLitterfall(site).ToString("0.###", c)));
                }
            }
        }

        private static string Quote(string value)
        {
            if (value.IndexOfAny(new[] { ',', '"' }) < 0)
                return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
