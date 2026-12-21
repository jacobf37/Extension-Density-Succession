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
            //InputParametersParser parser = new InputParametersParser();
            //parameters = Landis.Data.Load<IInputParameters>(dataFile, parser);
        }

        //---------------------------------------------------------------------

        //---------------------------------------------------------------------
        // Core v8: no extra cohort data for other extensions.
        public override void AddCohortData() { }

        public override void Initialize()
        {
            InputParameters parameters = new InputParameters();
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
            MetadataHandler.InitializeMetadata(parameters.Timestep, "spp-density-log.csv", makeTable);

            SiteVars.Initialize();
        }

        //---------------------------------------------------------------------

        public override void Run()
        {
            WriteMapForAllSpecies();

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
                string treepath = MakeSpeciesTreenumberMapName(species.Name);
                string basalpath = MakeSpeciesBasalMapName(species.Name);
                string biomasspath = MakeSpeciesBiomassMapName(species.Name);
                PlugIn.ModelCore.UI.WriteLine("   Writing {0} maps ...", species.Name);

                using (IOutputRaster<IntPixel> outputRaster = modelCore.CreateRaster<IntPixel>(treepath, modelCore.Landscape.Dimensions))
                {
                    IntPixel pixel = outputRaster.BufferPixel;
                    foreach (Site site in PlugIn.ModelCore.Landscape.AllSites)
                    {
                        if (site.IsActive)
                            pixel.MapCode.Value = ComputeSpeciesTreeNumber(SiteVars.Cohorts[site][species]);
                        else
                            pixel.MapCode.Value = 0;

                        outputRaster.WriteBufferPixel();
                    }
                }

                using (IOutputRaster<IntPixel> outputRaster = modelCore.CreateRaster<IntPixel>(basalpath, modelCore.Landscape.Dimensions))
                {
                    IntPixel pixel = outputRaster.BufferPixel;
                    foreach (Site site in PlugIn.ModelCore.Landscape.AllSites)
                    {
                        if (site.IsActive)
                            pixel.MapCode.Value = (int)(Math.Round(ComputeSpeciesBasal(SiteVars.Cohorts[site][species]), 2) * 100);
                        else
                            pixel.MapCode.Value = 0;

                        outputRaster.WriteBufferPixel();
                    }
                }

                using (IOutputRaster<IntPixel> outputRaster = modelCore.CreateRaster<IntPixel>(biomasspath, modelCore.Landscape.Dimensions))
                {
                    IntPixel pixel = outputRaster.BufferPixel;
                    foreach (Site site in PlugIn.ModelCore.Landscape.AllSites)
                    {
                        if (site.IsActive)
                            pixel.MapCode.Value = ComputeSpeciesBiomass(SiteVars.Cohorts[site][species]);
                        else
                            pixel.MapCode.Value = 0;

                        outputRaster.WriteBufferPixel();
                    }
                }
            }

        }

        //---------------------------------------------------------------------

        private void WriteMapForAllSpecies()
        {
            string treepath = MakeSpeciesTreenumberMapName("AllSpecies");
            string basalpath = MakeSpeciesBasalMapName("AllSpecies");
            string biomasspath = MakeSpeciesBiomassMapName("AllSpecies");
            PlugIn.ModelCore.UI.WriteLine("   Writing all species maps ...");
            using (IOutputRaster<IntPixel> outputRaster = modelCore.CreateRaster<IntPixel>(treepath, modelCore.Landscape.Dimensions))
            {
                IntPixel pixel = outputRaster.BufferPixel;
                foreach (Site site in PlugIn.ModelCore.Landscape.AllSites)
                {
                    if (site.IsActive)
                        pixel.MapCode.Value = ComputeTotalTreeNumber(SiteVars.Cohorts[site]);
                    else
                        pixel.MapCode.Value = 0;

                    outputRaster.WriteBufferPixel();
                }
            }

            using (IOutputRaster<IntPixel> outputRaster = modelCore.CreateRaster<IntPixel>(basalpath, modelCore.Landscape.Dimensions))
            {
                IntPixel pixel = outputRaster.BufferPixel;
                foreach (Site site in PlugIn.ModelCore.Landscape.AllSites)
                {
                    if (site.IsActive)
                        pixel.MapCode.Value = (int)(Math.Round(ComputeTotalBasal(SiteVars.Cohorts[site]), 2) * 100);
                    else
                        pixel.MapCode.Value = 0;

                    outputRaster.WriteBufferPixel();
                }
            }

            using (IOutputRaster<IntPixel> outputRaster = modelCore.CreateRaster<IntPixel>(biomasspath, modelCore.Landscape.Dimensions))
            {
                IntPixel pixel = outputRaster.BufferPixel;
                foreach (Site site in PlugIn.ModelCore.Landscape.AllSites)
                {
                    if (site.IsActive)
                        pixel.MapCode.Value = ComputeTotalBiomass(SiteVars.Cohorts[site]);
                    else
                        pixel.MapCode.Value = 0;

                    outputRaster.WriteBufferPixel();
                }
            }

            //  Site relative density (sum over cohorts of trees/ha x (DBH/25.4)^1.605 / MaxSDI),
            //  stored as RD x 100. Computed here from the current cohorts, so it includes this
            //  step's new cohorts; the stored SiteRD is not changed.
            string rdpath = MakeSpeciesRelativeDensityMapName("AllSpecies");
            using (IOutputRaster<IntPixel> outputRaster = modelCore.CreateRaster<IntPixel>(rdpath, modelCore.Landscape.Dimensions))
            {
                IntPixel pixel = outputRaster.BufferPixel;
                foreach (Site site in PlugIn.ModelCore.Landscape.AllSites)
                {
                    if (site.IsActive)
                        pixel.MapCode.Value = (int)Math.Round(ComputeSiteRD(SiteVars.Cohorts[site]) * 100);
                    else
                        pixel.MapCode.Value = 0;

                    outputRaster.WriteBufferPixel();
                }
            }
        }

        //---------------------------------------------------------------------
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
