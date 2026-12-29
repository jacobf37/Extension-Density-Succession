//  Authors:  Robert M. Scheller, James B. Domingo

using Landis.Core;
using Landis.Utilities;
using Landis.Library.Succession;
using Landis.Library.DensityCohorts;
using Landis.SpatialModeling;
using Landis.Library.Metadata;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Landis.Extension.Output.Density
{
    public class PlugIn
        : ExtensionMain
    {
        public static readonly ExtensionType ExtType = new ExtensionType("output");
        public static readonly string ExtensionName = "Density Output";

        public static IEnumerable<ISpecies> speciesToMap;
        public static string speciesTemplateToMap;
        public static string poolsToMap;
        public static string poolsTemplateToMap;
        private IEnumerable<ISpecies> selectedSpecies;
        private string speciesMapNameTemplate;
        private static ICore modelCore;
        private bool makeTable;
        private InputParameters parameters;
        private bool perHectare;
        private SizeClassMap sizeClassMap;
        private OldForest oldForest;
        public static MetadataTable<SummaryLog> summaryLog;

        //---------------------------------------------------------------------

        public PlugIn()
            : base(ExtensionName, ExtType)
        {
        }

        //---------------------------------------------------------------------

        public static ICore ModelCore
        {
            get
            {
                return modelCore;
            }
        }
        //---------------------------------------------------------------------

        public override void LoadParameters(string dataFile, ICore mCore)
        {
            modelCore = mCore;
            InputParametersParser parser = new InputParametersParser();
            parameters = Landis.Data.Load<InputParameters>(dataFile, parser);
            if (parameters.SizeClassMaps != null)
                sizeClassMap = new SizeClassMap(Landis.Data.Load<SizeClassSpecies[]>(parameters.SizeClassMaps, new SizeClassSpeciesParser(modelCore.Species)),
                                                modelCore.CellArea);
            if (parameters.OldForestMaps != null)
                oldForest = OldForestInputFile.Read(parameters.OldForestMaps, modelCore);
        }

        //---------------------------------------------------------------------

        //---------------------------------------------------------------------
        // Core v8: no extra cohort data for other extensions.
        public override void AddCohortData() { }

        public override void Initialize()
        {
            // Maps are written every succession timestep, whatever the file's Timestep is.
            if (parameters.Timestep != Landis.Library.DensityCohorts.Cohorts.SuccessionTimeStep)
                ModelCore.UI.WriteLine("   Warning: Density Output uses the succession timestep ({0}), not the Timestep in its input file ({1}).",
                                       Landis.Library.DensityCohorts.Cohorts.SuccessionTimeStep, parameters.Timestep);
            parameters.Timestep = Landis.Library.DensityCohorts.Cohorts.SuccessionTimeStep;
            parameters.MakeTable = true;
            parameters.SelectedSpecies = PlugIn.ModelCore.Species;
            parameters.SpeciesMapNames = "outputs/density/{species}-{timestep}.img";

            Timestep = parameters.Timestep;
            this.selectedSpecies = parameters.SelectedSpecies;
            speciesToMap = this.selectedSpecies;
            this.speciesMapNameTemplate = parameters.SpeciesMapNames;
            speciesTemplateToMap = this.speciesMapNameTemplate;
            this.makeTable = parameters.MakeTable;
            this.perHectare = parameters.PerHectare;
            MetadataHandler.InitializeMetadata(parameters.Timestep, "spp-density-log.csv", makeTable, perHectare, parameters.LargeTreeMaps, sizeClassMap != null, oldForest != null);

            SiteVars.Initialize();
        }

        //---------------------------------------------------------------------

        public override void Run()
        {
            WriteMapForAllSpecies();

            if (parameters.LargeTreeMaps != null)
                WriteLargeTreeMaps();

            if (sizeClassMap != null)
            {
                ModelCore.UI.WriteLine("   Writing size class map ...");
                WriteIntMap(SizeClassMap.MapName(ModelCore.CurrentTime),
                            site => sizeClassMap.Classify(SiteVars.Cohorts[site] as SiteCohorts));
            }

            if (oldForest != null)
                WriteOldForestMaps();

            if (parameters.SizeClassLog)
                SizeClassLog.Write(ModelCore);

            if (parameters.SiteCohortLog != null)
                SiteCohortLog.Write(ModelCore, parameters.SiteCohortLog);

            if (makeTable)
                WriteLogFile();

            if (selectedSpecies != null)
            {
                WriteSpeciesMaps();
                
            }
        }

        //---------------------------------------------------------------------

        private void WriteSpeciesMaps()
        {
            foreach (ISpecies species in selectedSpecies) {
                PlugIn.ModelCore.UI.WriteLine("   Writing {0} maps ...", species.Name);

                WriteTreeNumberMap(MakeSpeciesTreenumberMapName(species.Name),
                                   site => ComputeSpeciesTreeNumber(SiteVars.Cohorts[site][species]));
                WriteBasalAreaMap(MakeSpeciesBasalMapName(species.Name),
                                  site => ComputeSpeciesBasal(SiteVars.Cohorts[site][species]));
                WriteBiomassMap(MakeSpeciesBiomassMapName(species.Name),
                                site => ComputeSpeciesBiomass(SiteVars.Cohorts[site][species]));
            }
        }

        //---------------------------------------------------------------------

        private void WriteMapForAllSpecies()
        {
            PlugIn.ModelCore.UI.WriteLine("   Writing all species maps ...");

            WriteTreeNumberMap(MakeSpeciesTreenumberMapName("AllSpecies"),
                               site => ComputeTotalTreeNumber(SiteVars.Cohorts[site]));
            WriteBasalAreaMap(MakeSpeciesBasalMapName("AllSpecies"),
                              site => ComputeTotalBasal(SiteVars.Cohorts[site]));
            WriteBiomassMap(MakeSpeciesBiomassMapName("AllSpecies"),
                            site => ComputeTotalBiomass(SiteVars.Cohorts[site]));

            //  Site relative density (sum over cohorts of trees/ha x (DBH/25.4)^1.605 / MaxSDI),
            //  stored as RD x 100. Computed here from the current cohorts, so it includes this
            //  step's new cohorts; the stored SiteRD is not changed. It has no area unit, so
            //  PerHectare does not apply.
            WriteIntMap(MakeSpeciesRelativeDensityMapName("AllSpecies"),
                        site => (int)Math.Round(ComputeSiteRD(SiteVars.Cohorts[site]) * 100));
        }

        //---------------------------------------------------------------------

        //  Trees and basal area of all species in cohorts at or above each minimum diameter.
        //  Always decimal; per cell, or per hectare with PerHectare.
        private void WriteLargeTreeMaps()
        {
            PlugIn.ModelCore.UI.WriteLine("   Writing large-tree maps ...");
            double area = perHectare ? (double)ModelCore.CellArea : 1.0;
            foreach (double minimum in parameters.LargeTreeMaps)
            {
                WriteFloatMap(LargeTreeMapName("TreeNumber", minimum, ModelCore.CurrentTime),
                              site => ComputeLargeTrees(SiteVars.Cohorts[site], minimum, false) / area);
                WriteFloatMap(LargeTreeMapName("BasalArea", minimum, ModelCore.CurrentTime),
                              site => ComputeLargeTrees(SiteVars.Cohorts[site], minimum, true) / area);
            }
        }

        public static string LargeTreeMapName(string measure, double minimumDiameter, int timestep)
        {
            string mapName = "outputs/density/{species}-" + measure + "GE"
                             + minimumDiameter.ToString(System.Globalization.CultureInfo.InvariantCulture)
                             + "-{timestep}.img";
            return SpeciesMapNames.ReplaceTemplateVars(mapName, "AllSpecies", timestep);
        }

        //  Trees, or their basal area (m2), per cell.
        private static double ComputeLargeTrees(Landis.Library.DensityCohorts.ISiteCohorts cohorts, double minimumDiameter, bool basalArea)
        {
            double local_const = 3.1415926 / (4 * 10000.00);   // as in ComputeSpeciesBasal
            double total = 0;
            if (cohorts == null)
                return total;
            foreach (Landis.Library.DensityCohorts.ISpeciesCohorts speciesCohorts in cohorts)
                foreach (Landis.Library.DensityCohorts.ICohort cohort in speciesCohorts)
                    if (DiameterClasses.AtLeast(cohort.Diameter, minimumDiameter))
                        total += basalArea ? Math.Pow(cohort.Diameter, 2) * local_const * cohort.Treenumber
                                           : cohort.Treenumber;
            return total;
        }

        //---------------------------------------------------------------------

        //  Each cell is evaluated once; the maps are then written from the results.
        private void WriteOldForestMaps()
        {
            ModelCore.UI.WriteLine("   Writing old forest maps ...");
            float[][] values = new float[OldForestMap.All.Length][];
            for (int m = 0; m < values.Length; m++)
                values[m] = new float[ModelCore.Landscape.ActiveSiteCount];
            int i = 0;
            foreach (ActiveSite site in ModelCore.Landscape.ActiveSites)
            {
                OldForestStand stand = oldForest.Evaluate(site);
                for (int m = 0; m < values.Length; m++)
                    values[m][i] = (float)OldForestMap.All[m].Value(stand);
                i++;
            }
            for (int m = 0; m < values.Length; m++)
            {
                float[] map = values[m];
                string path = OldForestMap.MapName(OldForestMap.All[m].Name, ModelCore.CurrentTime);
                int k = 0;   // active sites come in the same order in AllSites
                if (OldForestMap.All[m].Integer)
                    WriteIntMap(path, site => (int)map[k++]);
                else
                    WriteFloatMap(path, site => map[k++]);
            }
        }

        //---------------------------------------------------------------------

        //  Trees per cell (integer), or trees/ha (decimal) with PerHectare.
        private void WriteTreeNumberMap(string path, Func<Site, int> treesPerCell)
        {
            if (perHectare)
                WriteFloatMap(path, site => treesPerCell(site) / (double)ModelCore.CellArea);
            else
                WriteIntMap(path, treesPerCell);
        }

        //  m2 per cell, or m2/ha with PerHectare. Always decimal.
        private void WriteBasalAreaMap(string path, Func<Site, double> squareMetersPerCell)
        {
            if (perHectare)
                WriteFloatMap(path, site => squareMetersPerCell(site) / ModelCore.CellArea);
            else
                WriteFloatMap(path, squareMetersPerCell);
        }

        //  Cohort biomass is already per area, in g/m2 (integer). With PerHectare it is
        //  written as Mg/ha (decimal): 1 g/m2 = 0.01 Mg/ha, whatever the cell size.
        private void WriteBiomassMap(string path, Func<Site, int> gramsPerSquareMeter)
        {
            if (perHectare)
                WriteFloatMap(path, site => gramsPerSquareMeter(site) / 100.0);
            else
                WriteIntMap(path, gramsPerSquareMeter);
        }

        //---------------------------------------------------------------------

        private static void WriteIntMap(string path, Func<Site, int> value)
        {
            using (IOutputRaster<IntPixel> outputRaster = modelCore.CreateRaster<IntPixel>(path, modelCore.Landscape.Dimensions))
            {
                IntPixel pixel = outputRaster.BufferPixel;
                foreach (Site site in PlugIn.ModelCore.Landscape.AllSites)
                {
                    pixel.MapCode.Value = site.IsActive ? value(site) : 0;
                    outputRaster.WriteBufferPixel();
                }
            }
        }

        //---------------------------------------------------------------------

        private static void WriteFloatMap(string path, Func<Site, double> value)
        {
            using (IOutputRaster<FloatPixel> outputRaster = modelCore.CreateRaster<FloatPixel>(path, modelCore.Landscape.Dimensions))
            {
                FloatPixel pixel = outputRaster.BufferPixel;
                foreach (Site site in PlugIn.ModelCore.Landscape.AllSites)
                {
                    pixel.MapCode.Value = site.IsActive ? (float)value(site) : 0f;
                    outputRaster.WriteBufferPixel();
                }
            }
        }

        //---------------------------------------------------------------------

        private string MakeSpeciesRelativeDensityMapName(string species)
        {
            string mapName = "outputs/density/{species}-RelativeDensity-{timestep}.img";
            return SpeciesMapNames.ReplaceTemplateVars(mapName,
                                                       species,
                                                       PlugIn.ModelCore.CurrentTime);
        }

        private static double ComputeSiteRD(Landis.Library.DensityCohorts.ISiteCohorts cohorts)
        {
            double rd = 0;
            if (cohorts == null)
                return rd;
            foreach (Landis.Library.DensityCohorts.ISpeciesCohorts speciesCohorts in cohorts)
                foreach (Landis.Library.DensityCohorts.ICohort cohort in speciesCohorts)
                    rd += Landis.Library.DensityCohorts.SiteVars.CohortRD(cohort);
            return rd;
        }


        private string MakeSpeciesTreenumberMapName(string species)
        {
            string mapName = "outputs/density/{species}-TreeNumber-{timestep}.img";
            return SpeciesMapNames.ReplaceTemplateVars(mapName,
                                                       species,
                                                       PlugIn.ModelCore.CurrentTime);
        }


        //---------------------------------------------------------------------

        private string MakeSpeciesBasalMapName(string species)
        {
            string mapName = "outputs/density/{species}-BasalArea-{timestep}.img";
            return SpeciesMapNames.ReplaceTemplateVars(mapName,
                                                       species,
                                                       PlugIn.ModelCore.CurrentTime);
        }


        //---------------------------------------------------------------------

        private string MakeSpeciesBiomassMapName(string species)
        {
            string mapName = "outputs/density/{species}-Biomass-{timestep}.img";
            return SpeciesMapNames.ReplaceTemplateVars(mapName,
                                                       species,
                                                       PlugIn.ModelCore.CurrentTime);
        }


        //---------------------------------------------------------------------


        private void WriteLogFile()
        {


            double[,,] allSppEcos = new double[ModelCore.Ecoregions.Count, ModelCore.Species.Count,2];

            int[] activeSiteCount = new int[ModelCore.Ecoregions.Count];

            //UI.WriteLine("Next, reset all values to zero.");

            foreach (IEcoregion ecoregion in ModelCore.Ecoregions)
            {
                foreach (ISpecies species in ModelCore.Species)
                {
                    allSppEcos[ecoregion.Index, species.Index, 0] = 0.0;
                    allSppEcos[ecoregion.Index, species.Index, 1] = 0.0;
                }

                activeSiteCount[ecoregion.Index] = 0;
            }

            //UI.WriteLine("Next, accumulate data.");


            foreach (ActiveSite site in ModelCore.Landscape)
            {
                IEcoregion ecoregion = ModelCore.Ecoregion[site];

                foreach (ISpecies species in ModelCore.Species)
                {
                    allSppEcos[ecoregion.Index, species.Index, 0] += ComputeSpeciesTreeNumber(SiteVars.Cohorts[site][species]);
                    allSppEcos[ecoregion.Index, species.Index, 1] += ComputeSpeciesBasal(SiteVars.Cohorts[site][species]);
                }

                activeSiteCount[ecoregion.Index]++;
            }

            foreach (IEcoregion ecoregion in ModelCore.Ecoregions)
            {
                if (activeSiteCount[ecoregion.Index] == 0)
                    continue;   // no active cells: averages would be NaN
                summaryLog.Clear();
                SummaryLog sl = new SummaryLog();
                sl.Time = modelCore.CurrentTime;
                sl.EcoName = ecoregion.Name;
                sl.NumActiveSites = activeSiteCount[ecoregion.Index];
                double[] treeNumber = new double[modelCore.Species.Count];
                double[] basalArea = new double[modelCore.Species.Count];
                foreach (ISpecies species in ModelCore.Species)
                {
                    treeNumber[species.Index] = allSppEcos[ecoregion.Index, species.Index, 0] / (double)activeSiteCount[ecoregion.Index];
                    basalArea[species.Index] = allSppEcos[ecoregion.Index, species.Index, 1] / (double)activeSiteCount[ecoregion.Index];
                }
                sl.TreeNumber_ = treeNumber;
                sl.BasalArea_ = basalArea;

                summaryLog.AddObject(sl);
                summaryLog.WriteToFile();
            }
        }
        //---------------------------------------------------------------------
        private static double ComputeSpeciesBasal(Landis.Library.DensityCohorts.ISpeciesCohorts cohorts)
        {
            double local_const = 3.1415926 / (4 * 10000.00);
            double total = 0;
            if (cohorts != null)
                total = cohorts.Sum(x => Math.Pow(x.Diameter, 2) * local_const * x.Treenumber);
            return total;
        }

        //---------------------------------------------------------------------

        private static int ComputeSpeciesTreeNumber(Landis.Library.DensityCohorts.ISpeciesCohorts cohorts)
        {
            int total = 0;
            if (cohorts != null)
                total = cohorts.Sum(x => x.Treenumber);
            return total;
        }

        //---------------------------------------------------------------------

        private static int ComputeSpeciesBiomass(Landis.Library.DensityCohorts.ISpeciesCohorts cohorts)
        {
            int total = 0;
            if (cohorts != null)
                //total = cohorts.Sum(x => x.Biomass);
                total = cohorts.TotalBiomass;
            return total;
        }

        //---------------------------------------------------------------------

        private static int ComputeTotalTreeNumber(Landis.Library.DensityCohorts.ISiteCohorts cohorts)
        {
            int total = 0;
            if (cohorts != null)
                foreach (Landis.Library.DensityCohorts.ISpeciesCohorts speciesCohorts in cohorts)
                {
                    total += ComputeSpeciesTreeNumber(speciesCohorts);
                }
            return total;
        }
        
        //---------------------------------------------------------------------

        private static double ComputeTotalBasal(Landis.Library.DensityCohorts.ISiteCohorts cohorts)
        {
            double total = 0;
            if (cohorts != null)
                foreach (Landis.Library.DensityCohorts.ISpeciesCohorts speciesCohorts in cohorts)
                {
                    total += ComputeSpeciesBasal(speciesCohorts);
                }
            return total;
        }

        //---------------------------------------------------------------------

        private static int ComputeTotalBiomass(Landis.Library.DensityCohorts.ISiteCohorts cohorts)
        {
            int total = 0;
            if (cohorts != null)
                foreach (Landis.Library.DensityCohorts.ISpeciesCohorts speciesCohorts in cohorts)
                {
                    total += ComputeSpeciesBiomass(speciesCohorts);
                }
            return total;
        }

    }
}
