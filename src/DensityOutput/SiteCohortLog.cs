using Landis.Core;
using Landis.Library.DensityCohorts;
using Landis.SpatialModeling;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Landis.Extension.Output.Density
{
    /// <summary>
    /// Optional log of every cohort (age, diameter, trees per cell) in a list of cells.
    /// The list is a CSV file with a header line; its first two columns are the row and the
    /// column, counted from 1 at the upper left. Seedling cohorts have no diameter and are left out.
    /// </summary>
    public static class SiteCohortLog
    {
        public const string FileName = "Density_Site_Cohort_Log.csv";
        private static List<ActiveSite> sites;

        public static void Write(ICore core, string listFile)
        {
            bool started = sites != null;
            if (!started)
                sites = ReadSites(core, listFile);
            using (StreamWriter w = new StreamWriter(FileName, started))
            {
                if (!started)
                    w.WriteLine("Time,Row,Column,Species,Age,DBH_cm,Trees");
                foreach (ActiveSite site in sites)
                {
                    SiteCohorts siteCohorts = SiteVars.Cohorts[site] as SiteCohorts;
                    if (siteCohorts == null)
                        continue;
                    foreach (ISpecies species in siteCohorts.SpeciesWithCohorts)
                        foreach (Cohort cohort in siteCohorts.CohortList(species))
                            w.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5:0.####},{6}",
                                core.CurrentTime, site.Location.Row, site.Location.Column, species.Name,
                                cohort.Age, cohort.Diameter, cohort.Treenumber));
                }
            }
        }

        private static List<ActiveSite> ReadSites(ICore core, string listFile)
        {
            List<ActiveSite> list = new List<ActiveSite>();
            string[] lines = File.ReadAllLines(listFile);
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length == 0)
                    continue;
                string[] x = lines[i].Split(',');
                int row, column;
                if (x.Length < 2 || !int.TryParse(x[0], out row) || !int.TryParse(x[1], out column))
                    throw new InvalidDataException(string.Format("{0}, line {1}: expected a row and a column", listFile, i + 1));
                Site site = core.Landscape.GetSite(new Location(row, column));
                if (!site || !site.IsActive)
                    throw new InvalidDataException(string.Format("{0}, line {1}: row {2}, column {3} is not an active cell", listFile, i + 1, row, column));
                list.Add((ActiveSite)site);
            }
            return list;
        }
    }
}
