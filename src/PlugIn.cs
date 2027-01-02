//  Authors:    Arjan de Bruijn
//              Brian R. Miranda

// John McNabb: (02.04.2019)
//
//  Summary of changes to allow the climate library to be used with PnET-Succession:
//   (1) Added ClimateRegionData class based on that of NECN to hold the climate library data. This is Initialized by a call
//       to InitialClimateLibrary() in Plugin.Initialize().
//   (2) Modified EcoregionPnET to add GetClimateRegionData() which grabs climate data from ClimateRegionData.  This uses an intermediate
//       MonthlyClimateRecord instance which is similar to ObservedClimate.
//   (3) Added ClimateRegionPnETVariables class which is a copy of the EcoregionPnETVariables class which uses MonthlyClimateRecord rather than
//       ObserverdClimate. I had hoped to use the same class, but the definition of IObservedClimate prevents MonthlyClimateRecord from implementing it.
//       IMPORTANT NOTE: The climate library precipation is in cm/month, so that it is converted to mm/month in MonthlyClimateRecord.
//   (4) Modified Plugin.AgeCohorts() and SiteCohorts.SiteCohorts() to call either EcoregionPnET.GetClimateRegoinData() or EcoregionPnET.GetData()
//       depending on whether the climate library is enabled.

//   Enabling the climate library with PnET:
//   (1) Indicate the climate library configuration file in the 'PnET-succession' configuration file using the 'ClimateConfigFile' parameter, e.g.
//        ClimateConfigFile	"./climate-generator-baseline.txt"
//
//   NOTE: Use of the climate library is OPTIONAL.  If the 'ClimateConfigFile' parameter is missing (or commented-out) of the 'PnET-succession'
//   configuration file, then PnET reverts to using climate data as specified by the 'ClimateFileName' column in the 'EcoregionParameters' file
//   given in the 'PnET-succession' configuration file.
//
//   NOTE: This uses a version (v4?) of the climate library that exposes AnnualClimate_Monthly.MonthlyOzone[] and .MonthlyCO2[].

using Landis.Core;
using Landis.Library.DensityCohorts.InitialCommunities;
using Landis.Library.Succession;
using Landis.SpatialModeling;
using Landis.Library.Climate;
using System;
using System.Collections.Generic;
using System.Linq;
using Landis.Library.DensityCohorts;
using Landis.Library.SnagCohorts;
using Landis.Library.Metadata;
using Landis.Utilities;
using Landis.Library.SnagCohorts.InitialCommunities;

namespace Landis.Extension.Succession.Density
{
    public class PlugIn  : Landis.Library.Succession.ExtensionBase 
    {
        //================================== Density variables ================================
        //public static ISiteVar<float> SiteRD;
        public static SpeciesDensity SpeciesDensity;
        //=====================================================================================

        //================================== Snag ================================
        //public static ISiteVar<float> SiteRD;
        //public static SnagSpecies SnagSpecies;
        public static ISnagSpeciesDataset SnagSpecies;
        //=====================================================================================

        public static DateTime Date;
        public static ICore ModelCore;
        private static ISiteVar<SiteCohorts> sitecohorts;
        private static ISiteVar<SiteSnagCohorts> sitesnagcohorts;
        internal static DateTime StartDate;
        private static Dictionary<ActiveSite, string> SiteOutputNames;
        private static SeedingAlgorithms seedingAlgorithm;
        //public static ushort IMAX;
        //public static float FTimeStep;
        private static ISiteVar<double> sitePET;
        public static biomassUtil biomass_util = new biomassUtil();
        public static bool UsingClimateLibrary;
        private ICommunity initialCommunity;
        private ISnagCommunity initialSnagCommunity;
        //public static int CohortBinSize;

        private static SortedDictionary<string, Parameter<string>> parameters = new SortedDictionary<string, Parameter<string>>(StringComparer.InvariantCultureIgnoreCase);
        MyClock m = null;

        public static bool TryGetParameter(string label, out Parameter<string> parameter)
        {
            parameter = null;
            if (label == null)
            {
                return false;
            }

            if (parameters.ContainsKey(label) == false) return false;

            else
            {
               parameter = parameters[label];
               return true;
            }
        }

        public static Parameter<string> GetParameter(string label)
        {
            if (parameters.ContainsKey(label) == false)
            {
                throw new System.Exception("No value provided for parameter " + label);
            }

            return parameters[label];

        }
        public static Parameter<string> GetParameter(string label, float min, float max)
        {
            if (parameters.ContainsKey(label) == false)
            {
                throw new System.Exception("No value provided for parameter " + label);
            }

            Parameter<string> p = parameters[label];

            foreach (KeyValuePair<string, string> value in p)
            {
                float f;
                if (float.TryParse(value.Value, out f) == false)
                {
                    throw new System.Exception("Unable to parse value " + value.Value + " for parameter " + label +" unexpected format.");
                }
                if (f > max || f < min)
                {
                    throw new System.Exception("Parameter value " + value.Value + " for parameter " + label + " is out of range. [" + min + "," + max + "]");
                }
            }
            return p;
            
        }
      
        /// <summary>
        /// Choose random integer between min and max (inclusive)
        /// </summary>
        /// <param name="min">Minimum integer</param>
        /// <param name="max">Maximum integer</param>
        /// <returns></returns>
        public static int DiscreteUniformRandom(int min, int max)
        {
            ModelCore.ContinuousUniformDistribution.Alpha = min;
            ModelCore.ContinuousUniformDistribution.Beta = max + 1;
            ModelCore.ContinuousUniformDistribution.NextDouble();

            //double testMin = ModelCore.ContinuousUniformDistribution.Minimum;
            //double testMax = ModelCore.ContinuousUniformDistribution.Maximum;
            
            double valueD = ModelCore.ContinuousUniformDistribution.NextDouble();
            int value = Math.Min((int)valueD,max);

            return value;
        }

        public static double ContinuousUniformRandom(double min = 0, double max = 1)
        {
            ModelCore.ContinuousUniformDistribution.Alpha = min;
            ModelCore.ContinuousUniformDistribution.Beta = max;
            ModelCore.ContinuousUniformDistribution.NextDouble();

            double value = ModelCore.ContinuousUniformDistribution.NextDouble();

            return value;
        }

        public void DeathEvent(object sender, Landis.Library.DensityCohorts.DeathEventArgs eventArgs)
        {
            ExtensionType disturbanceType = eventArgs.DisturbanceType;
            if (disturbanceType != null)
            {
                ActiveSite site = eventArgs.Site;

                 
                if (disturbanceType.IsMemberOf("disturbance:fire"))
                    Reproduction.CheckForPostFireRegen(new UniversalCohortView((Cohort)eventArgs.Cohort), site);
                else
                    Reproduction.CheckForResprouting(new UniversalCohortView((Cohort)eventArgs.Cohort), site);
            }
        }
       
        /*string PnETDefaultsFolder
        {
            get
            {
                return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), "Defaults");
            }
        }*/
        
        public PlugIn()
            : base(Names.ExtensionName)
        {
            //LocalOutput.PNEToutputsites = Names.PNEToutputsites;
        }

        public static Dictionary<string, Parameter<string>> LoadTable(string label, List<string> RowLabels, List<string> Columnheaders, bool transposed = false)
        {
            string filename = GetParameter(label).Value;
            if (System.IO.File.Exists(filename) == false) throw new System.Exception("File not found " + filename);
            ParameterTableParser parser = new ParameterTableParser(filename, label, RowLabels, Columnheaders, transposed);
            Dictionary<string, Parameter<string>> parameters = Landis.Data.Load<Dictionary<string, Parameter<string>>>(filename, parser);
            return parameters;
        }
       
        public override void LoadParameters(string InputParameterFile, ICore mCore)
        {
            ModelCore = mCore;
            EcoregionData.InitializeCore(mCore);
            parameters.Add(Names.ExtensionName, new Parameter<string>(Names.ExtensionName, InputParameterFile));

            //-------------PnET-Succession input files
            Dictionary<string, Parameter<string>> InputParameters = LoadTable(Names.ExtensionName, Names.AllNames, null, true);
            InputParameters.ToList().ForEach(x => parameters.Add(x.Key, x.Value));

            //-------------Read Species parameters input file
            List<string> SpeciesNames = PlugIn.ModelCore.Species.ToList().Select(x => x.Name).ToList();
            List<string> SpeciesPars = SpeciesDensity.ParameterNames;
            SpeciesPars.Add(Names.DensitySpeciesParameters);
            Dictionary<string, Parameter<string>> speciesparameters = LoadTable(Names.DensitySpeciesParameters, SpeciesNames, SpeciesPars);
            foreach (string key in speciesparameters.Keys)
            {
                if (parameters.ContainsKey(key)) throw new System.Exception("Parameter " + key + " was provided twice");
            }
            speciesparameters.ToList().ForEach(x => parameters.Add(x.Key, x.Value));

            //-------------Ecoregion parameters
            List<string> EcoregionNames = PlugIn.ModelCore.Ecoregions.ToList().Select(x => x.Name).ToList();
            List<string> EcoregionParameters = EcoregionData.ParameterNames;
            Dictionary<string, Parameter<string>> ecoregionparameters = LoadTable(Names.EcoregionParameters, EcoregionNames, EcoregionParameters);
            foreach (string key in ecoregionparameters.Keys)
            {
                if (parameters.ContainsKey(key)) throw new System.Exception("Parameter "+ key +" was provided twice");
            }

            ecoregionparameters.ToList().ForEach(x => parameters.Add(x.Key, x.Value));
                       
            //---------------DisturbanceReductionsParameterFile
            Parameter<string> DisturbanceReductionsParameterFile;
            if (TryGetParameter(Names.DisturbanceReductions, out DisturbanceReductionsParameterFile))
            {
                Allocation.Initialize(DisturbanceReductionsParameterFile.Value, parameters);
                Cohort.AgeOnlyDeathEvent += DisturbanceReductions.Events.CohortDied;
            }


            //----------------Read biomass estimation parameters
            
            string BiomassVariableFile = GetParameter(Names.BiomassVariables).Value;
            if (System.IO.File.Exists(BiomassVariableFile) == false) throw new System.Exception("File not found " + BiomassVariableFile);

            BiomassParamParser bioparser = new BiomassParamParser();
            Landis.Data.Load<BiomassParam>(BiomassVariableFile, bioparser);

            //----------------Read diameter growth tables

            string DiameterFile = GetParameter(Names.DiameterInputFile).Value;
            if (System.IO.File.Exists(DiameterFile) == false) throw new System.Exception("File not found " + DiameterFile);

            SiteOutputNames = new Dictionary<ActiveSite, string>();
            Parameter<string> OutputSitesFile;
            if (TryGetParameter(LocalOutput.PNEToutputsites, out OutputSitesFile))
            {
                Dictionary<string, Parameter<string>> outputfiles = LoadTable(LocalOutput.PNEToutputsites, null, AssignOutputFiles.ParameterNames.AllNames, true);
                AssignOutputFiles.MapCells(outputfiles, ref SiteOutputNames);
            }

            LoadSnagSpecies(GetParameter(Names.SnagInputFile).Value);
        }

        //---------------------------------------------------------------------
        // Core v8: no extra cohort data for other extensions.
        public override void AddCohortData() { }

        public override void Initialize()
        {
            PlugIn.ModelCore.UI.WriteLine("Initializing " + Names.ExtensionName + " version " + typeof(PlugIn).Assembly.GetName().Version);
            Cohort.DeathEvent += DeathEvent;

            sitecohorts = PlugIn.ModelCore.Landscape.NewSiteVar<Landis.Library.DensityCohorts.SiteCohorts>();
            sitesnagcohorts = PlugIn.ModelCore.Landscape.NewSiteVar<SiteSnagCohorts>();
            Landis.Utilities.Directory.EnsureExists("output");
            Landis.Library.DensityCohorts.Names.LoadParameters(parameters);
            Timestep = ((Parameter<int>)GetParameter(Names.Timestep)).Value;
            sitePET = ModelCore.Landscape.NewSiteVar<Double>();
            ObservedClimate.Initialize();

            SpeciesDensity = new SpeciesDensity();
            Landis.Library.DensityCohorts.SpeciesParameters.LoadParameters(SpeciesDensity);


            EcoregionData.Initialize();
            Library.DensityCohorts.SiteVars.Initialize();
            InitializeDeadBiomass();
            //  Mortality output: None, Summary (default; Density_Mortality_Summary.csv) or
            //  Cohort (one row per cohort, Density_Mortality_Log.csv)
            MortalityLogMode mortalityLogMode = MortalityLogMode.Summary;
            Parameter<string> mortalityLogParameter;
            if (TryGetParameter(Names.MortalityLog, out mortalityLogParameter))
                mortalityLogMode = MortalityLog.Parse(mortalityLogParameter.Value);
            Landis.Library.DensityCohorts.MetadataHandler.InitializeMetadata(Timestep, "Density_Mortality_Log.csv", mortalityLogMode == MortalityLogMode.Cohort);
            //  Diameter classes in the mortality summary: yes or no (default)
            bool mortalitySizeClasses = false;
            Parameter<string> mortalitySizeClassesParameter;
            if (TryGetParameter(Names.MortalitySizeClasses, out mortalitySizeClassesParameter))
            {
                string value = mortalitySizeClassesParameter.Value.Trim().ToLowerInvariant();
                if (value != "yes" && value != "no")
                    throw new InputValueException(mortalitySizeClassesParameter.Value,
                                                  "MortalitySizeClasses must be yes or no, not \"{0}\"",
                                                  mortalitySizeClassesParameter.Value);
                mortalitySizeClasses = value == "yes";
            }
            MortalityLog.Initialize(mortalityLogMode, mortalitySizeClasses);

            //  Establishment density cap: Off, or GSO3toGSO4 (default): establishment probability
            //  falls linearly from 1 at the ecoregion's GSO3 to 0 at GSO4 (seeding and serotiny;
            //  not planting or resprouting)
            EstablishmentDensityCap.Mode = EstablishmentDensityCapMode.GSO3toGSO4;
            Parameter<string> densityCapParameter;
            if (TryGetParameter(Names.EstablishmentDensityCap, out densityCapParameter))
                EstablishmentDensityCap.Mode = EstablishmentDensityCap.Parse(densityCapParameter.Value);
            PlugIn.ModelCore.UI.WriteLine("   Establishment density cap: {0}", EstablishmentDensityCap.Mode);

            //  Establishment order: groups separated by commas block the later groups on a site;
            //  mechanisms joined by colons may co-occur. Without the parameter, the standard order
            //  (planting, serotiny, resprout, seed, each blocking the rest) is kept.
            Reproduction.EstablishmentOrder = null;
            Parameter<string> establishmentSourceParameter;
            if (TryGetParameter(Names.EstablishmentSource, out establishmentSourceParameter))
            {
                EstablishmentOrder order;
                try
                {
                    order = EstablishmentOrder.Parse(establishmentSourceParameter.Value);
                }
                catch (FormatException e)
                {
                    throw new InputValueException(establishmentSourceParameter.Value, e.Message);
                }
                Reproduction.EstablishmentOrder = order;
                PlugIn.ModelCore.UI.WriteLine("   Establishment order: {0}", order);
                foreach (EstablishmentSource added in order.Added)
                    PlugIn.ModelCore.UI.WriteLine("   Warning: EstablishmentSource leaves out {0}; it keeps its default place: {1}",
                                                  EstablishmentOrder.Name(added), order);
            }
            PlugIn.ModelCore.UI.WriteLine("   Mortality log: {0}", mortalityLogMode);
            string DynamicEcoregionFile = ((Parameter<string>)GetParameter(Names.DynamicEcoregionFile)).Value;
            DynamicEcoregions.Initialize(DynamicEcoregionFile, false);
            DynamicEcoregions.ApplyThresholdsThrough(0);  // Year 0 growing space thresholds

            string DynamicInputFile = ((Parameter<string>)GetParameter(Names.DynamicInputFile)).Value;
            DynamicInputs.Initialize(DynamicInputFile, false);

            string DiameterInputFile = ((Parameter<string>)GetParameter(Names.DiameterInputFile)).Value;
            DiameterInputs.Initialize(DiameterInputFile, false);

            DynamicEcoregions.ChangeDynamicParameters(0);  // Year 0

            Landis.Library.DensityCohorts.Cohorts.Initialize(Timestep);
            Library.SnagCohorts.SnagCohorts.Initialize(Timestep);
            // This creates the cohorts - FIXME
            SiteCohorts.Initialize();
            SiteSnagCohorts.Initialize();

            // John McNabb: initialize climate library after EcoregionPnET has been initialized
            InitializeClimateLibrary();

            EstablishmentProbability.Initialize(Timestep);
            InitializeEstablishmentMethod();
            InitializePlantingClimateCheck();
            InitializeDiameterGrowth();
            ClimateGrowthLink.Initialize();   // climate multiplier on diameter growth, if the growth file has ClimateCoefficients
            Parameter<string> mortalityFile;
            if (TryGetParameter(Names.MortalityInputFile, out mortalityFile))
                FvsMortalityInputFile.Initialize(PlugIn.ModelCore, mortalityFile.Value);
            Parameter<string> seedlingFile;
            if (TryGetParameter(Names.SeedlingInputFile, out seedlingFile))
                SeedlingCohorts.Initialize(ModelCore, seedlingFile.Value, (int)(ModelCore.GenerateUniform() * int.MaxValue));
            InitializeSeedProduction();
            InitializeSeedRelease();
            DroughtMortalityLink.Initialize();   // drought multiplier on background mortality, if the mortality file turns it on

            // Initialize Reproduction routines:
            Reproduction.SufficientResources = SufficientResources;
            Reproduction.Establish = Establish;
            Reproduction.AddNewCohort = AddNewCohort;
            Reproduction.MaturePresent = MaturePresent;
            Reproduction.PlantingEstablish = PlantingEstablish;
            Reproduction.DensitySeeds = DensitySeeds;
            Reproduction.EstablishmentProbability = EstabProbability;
            Reproduction.SerotinyEstablish = SerotinyEstablish;


            StartDate = new DateTime(((Parameter<int>)GetParameter(Names.StartYear)).Value, 1, 15);

            PlugIn.ModelCore.UI.WriteLine("Spinning up biomass or reading from maps...");

            string InitialCommunitiesTXTFile = GetParameter(Names.InitialCommunities).Value;
            string InitialCommunitiesMapFile = GetParameter(Names.InitialCommunitiesMap).Value;
            string InitialSnagCommunitiesTXTFile = GetParameter(Names.SnagInitialCommunities).Value;
            string InitialSnagCommunitiesMapFile = GetParameter(Names.SnagInitialCommunitiesMap).Value;
            InitializeSites(InitialCommunitiesTXTFile, InitialCommunitiesMapFile, ModelCore);
            SeedlingCohorts.WriteLog(0, sitecohorts);
            InitializeSnagSites(InitialSnagCommunitiesTXTFile, InitialSnagCommunitiesMapFile, ModelCore);
            InitializeDeadBiomassSites();

            // Run year 0 of the soil water model so establishment has dry days and CWD before the first timestep
            if (ClimateEstablishment.Enabled)
            {
                foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
                    ClimateEstablishment.RunYears(site, 0, 1, ClimateEstablishment.StandingBiomass(sitecohorts[site]));
            }

            SeedingAlgorithms SeedAlgorithm = (SeedingAlgorithms)Enum.Parse(typeof(SeedingAlgorithms), parameters["SeedingAlgorithm"].Value);
            seedingAlgorithm = SeedAlgorithm;

            base.Initialize(ModelCore, SeedAlgorithm);


            ISiteVar<Landis.Library.DensityCohorts.ISiteCohorts> DensityCohorts = PlugIn.ModelCore.Landscape.NewSiteVar<Landis.Library.DensityCohorts.ISiteCohorts>();

            ISiteVar<Landis.Library.SnagCohorts.ISiteSnagCohorts> SnagCohorts = PlugIn.ModelCore.Landscape.NewSiteVar<Landis.Library.SnagCohorts.ISiteSnagCohorts>();
           

            foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
            {
                Cohort.SetSiteAccessFunctions(sitecohorts[site]);
                SnagCohort.SetSiteAccessFunctions(sitesnagcohorts[site]);
                float tempRD = SiteVars.SiteRD[site];
                DensityCohorts[site] = sitecohorts[site];
                SnagCohorts[site] = sitesnagcohorts[site];
                if (UsingClimateLibrary)
                { sitePET[site] = ClimateRegionData.AnnualPET(PlugIn.ModelCore.Ecoregion[site]); }
                Landis.Library.DensityCohorts.SiteVars.TotalSiteFineFuels(sitecohorts[site]);
                DeadBiomass.UpdateLitterfallRate(site, sitecohorts[site]);   // for the annual dead biomass step
            }
            ModelCore.RegisterSiteVar(DensityCohorts, "Succession.DensityCohorts");
            //  Extensions built on Universal cohorts (Biomass Harvest, Output Biomass, fire, ...) read
            //  the density cohorts through views served by this site variable.
            ModelCore.RegisterSiteVar(new Landis.Library.DensityCohorts.UniversalCohortsSiteVar(sitecohorts), "Succession.UniversalCohorts");
            ModelCore.RegisterSiteVar(SnagCohorts, "Succession.SnagCohorts");
            Library.DensityCohorts.SiteVars.InitializeSnags();
            if (UsingClimateLibrary)
            { ModelCore.RegisterSiteVar(sitePET, "Succession.PET"); }

            if (DeadBiomass.Enabled)
            {
                DeadBiomassLog.Initialize();
                DeadBiomassLog.Write(ModelCore.CurrentTime, sitesnagcohorts);
            }
        }

        /// <summary>
        /// Reads the optional dead biomass parameters.  Without them, the
        /// litter, FWD and CWD pools stay at zero and snags carry no biomass.
        /// </summary>
        private void InitializeDeadBiomass()
        {
            Parameter<string> deadBiomassFile;
            if (!TryGetParameter(Names.DeadBiomassParameters, out deadBiomassFile))
                return;

            ModelCore.UI.WriteLine("   Loading dead biomass parameters from file \"{0}\" ...", deadBiomassFile.Value);
            DeadBiomassParser parser = new DeadBiomassParser(SnagSpecies, ModelCore.Species,
                                                             Landis.Library.DensityCohorts.SpeciesParameters.biomass_util.BiomassNum);
            DeadBiomass.Initialize(Load<DeadBiomassParameters>(deadBiomassFile.Value, parser));
        }

        /// <summary>
        /// Sets each site's starting litter, FWD and CWD pools from the
        /// optional initial dead biomass communities file and map.  Without
        /// them, the pools start at zero.
        /// </summary>
        private void InitializeDeadBiomassSites()
        {
            Parameter<string> communitiesFile, mapFile;
            bool haveFile = TryGetParameter(Names.DeadBiomassInitialCommunities, out communitiesFile);
            bool haveMap = TryGetParameter(Names.DeadBiomassInitialCommunitiesMap, out mapFile);
            if (!haveFile && !haveMap)
                return;
            if (haveFile != haveMap)
                throw new ApplicationException(string.Format("{0} and {1} must be given together",
                                                             Names.DeadBiomassInitialCommunities, Names.DeadBiomassInitialCommunitiesMap));
            if (!DeadBiomass.Enabled)
                throw new ApplicationException(string.Format("{0} needs {1}", Names.DeadBiomassInitialCommunities, Names.DeadBiomassParameters));

            ModelCore.UI.WriteLine("   Loading initial dead biomass from file \"{0}\" ...", communitiesFile.Value);
            DeadBiomassCommunities communities = Load<DeadBiomassCommunities>(communitiesFile.Value, new DeadBiomassCommunitiesParser());

            ModelCore.UI.WriteLine("   Reading initial dead biomass map \"{0}\" ...", mapFile.Value);
            IInputRaster<UIntPixel> map = ModelCore.OpenRaster<UIntPixel>(mapFile.Value);
            using (map)
            {
                UIntPixel pixel = map.BufferPixel;
                foreach (Site site in ModelCore.Landscape.AllSites)
                {
                    map.ReadBufferPixel();
                    uint mapCode = pixel.MapCode.Value;
                    if (!site.IsActive)
                        continue;

                    DeadBiomassPools pools;
                    if (!communities.TryFind(mapCode, out pools))
                        throw new ApplicationException(string.Format("Unknown map code for initial dead biomass: {0}", mapCode));
                    DeadBiomass.SetPools((ActiveSite)site, pools);
                }
            }
        }

        /// <summary>
        /// Reads the optional DiameterGrowthInputFile, which turns on dynamic diameter growth.
        /// Slope and aspect come from the establishment library's SlopeMap and AspectMap when
        /// EstablishmentMethod is Climate and those maps are given. Must be called after
        /// InitializeEstablishmentMethod().
        /// </summary>
        private void InitializeDiameterGrowth()
        {
            Parameter<string> growthFile;
            if (!TryGetParameter(Names.DiameterGrowthInputFile, out growthFile))
                return;

            Func<ActiveSite, double[]> slopeAspect = null;
            if (ClimateEstablishment.Enabled && ClimateEstablishment.Model.Parameters.SlopeMap != null)
            {
                var soil = ClimateEstablishment.Model.Soil;
                slopeAspect = site => new[] { soil[site].Slope, soil[site].Aspect };
            }

            PlugIn.ModelCore.UI.WriteLine("   Diameter growth: dynamic (ln DDS) model.");
            DiameterGrowthInputFile.Initialize(PlugIn.ModelCore, growthFile.Value, slopeAspect);
        }

        /// <summary>
        /// Reads EstablishmentMethod: Table (default) uses the dynamic ecoregion table,
        /// and Climate uses Landis.Library.Establishment. Must be called after InitializeClimateLibrary().
        /// </summary>
        private void InitializeEstablishmentMethod()
        {
            Parameter<string> methodParameter;
            string method = TryGetParameter(Names.EstablishmentMethod, out methodParameter) ? methodParameter.Value : ClimateEstablishment.TableMethod;

            if (string.Equals(method, ClimateEstablishment.ClimateMethod, StringComparison.OrdinalIgnoreCase))
            {
                PlugIn.ModelCore.UI.WriteLine("   Establishment method: Climate (climate and soil-based establishment probability).");
                ClimateEstablishment.Initialize(GetParameter(Names.EstablishmentInputFile).Value);
            }
            else if (string.Equals(method, ClimateEstablishment.TableMethod, StringComparison.OrdinalIgnoreCase))
            {
                PlugIn.ModelCore.UI.WriteLine("   Establishment method: Table (dynamic ecoregion establishment probabilities).");
            }
            else
            {
                throw new System.Exception(string.Format("{0} must be {1} or {2}, not \"{3}\".",
                    Names.EstablishmentMethod, ClimateEstablishment.TableMethod, ClimateEstablishment.ClimateMethod, method));
            }
        }

        //  PlantingClimateCheck yes: a species is planted only where its establishment probability is above 0
        private bool plantingClimateCheck;
        //  sites this timestep where each species (by index) passed and failed the check
        private int[] plantingPassed;
        private int[] plantingFailed;

        /// <summary>
        /// Reads PlantingClimateCheck: no (default) plants a species wherever a harvest schedules it;
        /// yes plants it only where it could establish from seed (see PlantingEstablish).
        /// Must be called after InitializeEstablishmentMethod().
        /// </summary>
        private void InitializePlantingClimateCheck()
        {
            Parameter<string> p;
            if (!TryGetParameter(Names.PlantingClimateCheck, out p))
                return;
            string value = p.Value.Trim().ToLowerInvariant();
            if (value != "yes" && value != "no")
                throw new InputValueException(p.Value, "{0} must be yes or no, not \"{1}\"", Names.PlantingClimateCheck, p.Value);
            plantingClimateCheck = value == "yes";
            if (!plantingClimateCheck)
                return;
            plantingPassed = new int[ModelCore.Species.Count];
            plantingFailed = new int[ModelCore.Species.Count];
            ModelCore.UI.WriteLine("   Planting climate check: on (a species is planted only where its {0} is above 0).",
                                   ClimateEstablishment.Enabled ? "climate establishment probability" : "establishment probability in the dynamic input table");
        }

        /// <summary>Writes how many sites passed and failed the planting climate check this timestep.</summary>
        private void ReportPlantingClimateCheck()
        {
            if (!plantingClimateCheck)
                return;
            foreach (ISpecies species in ModelCore.Species)
            {
                int passed = plantingPassed[species.Index];
                int failed = plantingFailed[species.Index];
                if (passed + failed > 0)
                    ModelCore.UI.WriteLine("   Planting climate check, year {0}: {1} planted on {2} sites, failed on {3}.",
                                           ModelCore.CurrentTime, species.Name, passed, failed);
            }
            Array.Clear(plantingPassed, 0, plantingPassed.Length);
            Array.Clear(plantingFailed, 0, plantingFailed.Length);
        }

        //  SeedProduction TreeSize: seeds scale with the size of each mature tree
        private bool seedsByTreeSize;

        /// <summary>
        /// Reads SeedProduction: Trees (default) gives every mature tree TotalSeed seeds per year;
        /// TreeSize gives a mature tree TotalSeed x (DBH / 25.4 cm)^1.605, so TotalSeed is the seed
        /// of a 10-inch tree. Only for DensitySeeding.
        /// </summary>
        private void InitializeSeedProduction()
        {
            Parameter<string> p;
            if (!TryGetParameter(Names.SeedProduction, out p) || string.Equals(p.Value, "Trees", StringComparison.OrdinalIgnoreCase))
                return;
            if (!string.Equals(p.Value, "TreeSize", StringComparison.OrdinalIgnoreCase))
                throw new System.Exception(string.Format("{0} must be Trees or TreeSize, not \"{1}\".", Names.SeedProduction, p.Value));
            if (!string.Equals(parameters["SeedingAlgorithm"].Value, "DensitySeeding", StringComparison.OrdinalIgnoreCase))
                throw new System.Exception(string.Format("{0} TreeSize needs SeedingAlgorithm DensitySeeding.", Names.SeedProduction));
            foreach (ISpecies species in ModelCore.Species)
                if (species.PostFireRegeneration == PostFireRegeneration.Serotiny)
                    throw new System.Exception(string.Format("{0} TreeSize does not support serotinous species ({1}): serotiny counts trees, not their size.", Names.SeedProduction, species.Name));
            seedsByTreeSize = true;
            ModelCore.UI.WriteLine("   Seed production: by tree size (TotalSeed is seeds per year for a mature tree of 25.4 cm DBH).");
        }

        /// <summary>
        /// Reads SeedRelease: Center (default) starts every seed at the center of its cell; Cell
        /// spreads the trees evenly over the cell. Only for DensitySeeding.
        /// </summary>
        private void InitializeSeedRelease()
        {
            Parameter<string> p;
            bool overCell = false;
            if (TryGetParameter(Names.SeedRelease, out p))
            {
                overCell = string.Equals(p.Value, "Cell", StringComparison.OrdinalIgnoreCase);
                if (!overCell && !string.Equals(p.Value, "Center", StringComparison.OrdinalIgnoreCase))
                    throw new System.Exception(string.Format("{0} must be Center or Cell, not \"{1}\".", Names.SeedRelease, p.Value));
                if (overCell && !string.Equals(parameters["SeedingAlgorithm"].Value, "DensitySeeding", StringComparison.OrdinalIgnoreCase))
                    throw new System.Exception(string.Format("{0} Cell needs SeedingAlgorithm DensitySeeding.", Names.SeedRelease));
            }
            Landis.Library.Succession.DensitySeeding.DensitySeedMap.ReleaseOverCell = overCell;
            if (overCell)
                ModelCore.UI.WriteLine("   Seed release: over the whole cell.");
        }

        /// <summary>This must be called after EcoregionPnET.Initialize() has been called</summary>
        private void InitializeClimateLibrary()
        {
            // John McNabb: initialize ClimateRegionData after initializing EcoregionPnet

            Parameter<string> climateLibraryFileName;
            UsingClimateLibrary = TryGetParameter(Names.ClimateConfigFile, out climateLibraryFileName);
            if (UsingClimateLibrary)
            {
                PlugIn.ModelCore.UI.WriteLine($"Using climate library: {climateLibraryFileName.Value}.");
                //Climate.Initialize(climateLibraryFileName.Value, false, ModelCore, 0);
                Climate.Initialize(climateLibraryFileName.Value, false, ModelCore);
                ClimateRegionData.Initialize();
                
            }
            else
            {
                PlugIn.ModelCore.UI.WriteLine($"Using climate files in ecoregion parameters: {PlugIn.parameters["EcoregionParameters"].Value}.");
            }
        }

        /// <summary>
        /// Serotiny (a delegate to Reproduction, used in place of Establish): a fire on the site
        /// releases the canopy seed bank of the species' mature trees there, those the fire killed
        /// and those that survived. Seed = mature trees x TotalSeed (seeds per tree per year) x
        /// the succession timestep; each seed establishes with the site's establishment probability
        /// (with the density cap), so the expected seedlings are seed x p, rounded stochastically.
        /// The count is kept for AddNewCohort("serotiny"), which Reproduction calls when this is true.
        /// No dispersal: only the burned site's own trees count.
        /// </summary>
        public bool SerotinyEstablish(ISpecies species, ActiveSite site)
        {
            pendingSerotinySeedlings = 0;
            long matureTrees = sitecohorts[site].KilledMatureStems(species);
            var allCohorts = sitecohorts[site].AllCohorts;
            for (int i = 0; i < allCohorts.Count; i++)
                if (allCohorts[i].Species == species && allCohorts[i].Age >= species.Maturity)
                    matureTrees += allCohorts[i].Treenumber;
            double seed = matureTrees * (double)SpeciesDensity[species].TotalSeed * Timestep;
            double expected = seed * SiteEstabProbability(species, site);
            if (!(expected > 0.0))
                return false;
            if (expected >= int.MaxValue)
                expected = int.MaxValue;
            double whole = Math.Floor(expected);
            int seedlings = (int)whole;
            if (ModelCore.GenerateUniform() < expected - whole)
                seedlings++;
            pendingSerotinySeedlings = seedlings;
            return seedlings > 0;
        }

        private int pendingSerotinySeedlings;

        //---------------------------------------------------------------------

        public void AddNewCohort(ISpecies species, ActiveSite site, string reproductionType, double propBiomass = 1.0)
        {

            //  Serotinous species never establish from dispersed seed
            if (reproductionType == "seed" && species.PostFireRegeneration == PostFireRegeneration.Serotiny)
                return;

            int establishNumber = (int)propBiomass;
            // Density seeding passes the number of established seedlings in
            // propBiomass. The other seeding algorithms only say whether the
            // species established (propBiomass = 1), so keep TotalSeed for them.
            if (reproductionType == "seed" && seedingAlgorithm != SeedingAlgorithms.DensitySeeding)
            {
                establishNumber = (int)Math.Round(SpeciesDensity[species].TotalSeed);
            }
            //  Resprouting: one new tree per sprout-age stem the disturbances killed. Serotiny: the
            //  seedlings SerotinyEstablish drew from the burned site's canopy seed bank. Reproduction
            //  has already rolled VegReprodProb once for a resprouting species on this site; serotiny
            //  applies the establishment probability per seed, in SerotinyEstablish only.
            else if (reproductionType == "resprout")
            {
                establishNumber = sitecohorts[site].KilledSproutStems(species);
                if (establishNumber <= 0)
                    return;
            }
            else if (reproductionType == "serotiny")
            {
                establishNumber = pendingSerotinySeedlings;   // from SerotinyEstablish, just before
                pendingSerotinySeedlings = 0;
                if (establishNumber <= 0)
                    return;
            }

            if (SeedlingCohorts.Enabled)
                sitecohorts[site].AddSeedlings(species, establishNumber,
                    reproductionType == "plant" ? SeedlingStage.Planted :
                    reproductionType == "resprout" ? SeedlingStage.Established : SeedlingStage.New);
            else
            {
            Cohort cohort = new Cohort(species, (ushort)Date.Year, (SiteOutputNames.ContainsKey(site)) ? SiteOutputNames[site] : null, establishNumber);

            sitecohorts[site].AddNewCohort(cohort);
            }

            if (reproductionType == "plant")
            {
                if (!sitecohorts[site].SpeciesEstablishedByPlant.Contains(species))
                    sitecohorts[site].SpeciesEstablishedByPlant.Add(species);
            }
            else if(reproductionType == "serotiny")
            {
                if (!sitecohorts[site].SpeciesEstablishedBySerotiny.Contains(species))
                    sitecohorts[site].SpeciesEstablishedBySerotiny.Add(species);
            }
            else if(reproductionType == "resprout")
            {
                if (!sitecohorts[site].SpeciesEstablishedByResprout.Contains(species))
                    sitecohorts[site].SpeciesEstablishedByResprout.Add(species);
            }
            else if(reproductionType == "seed")
            {
                if (!sitecohorts[site].SpeciesEstablishedBySeed.Contains(species))
                    sitecohorts[site].SpeciesEstablishedBySeed.Add(species);
            }


        }
        public bool MaturePresent(ISpecies species, ActiveSite site)
        {
            bool IsMaturePresent = sitecohorts[site].IsMaturePresent(species);
            return IsMaturePresent;
        }
        protected override void InitializeSite(ActiveSite site)//,ICommunity initialCommunity)
        {
            if (m == null)
            {
                m = new MyClock(PlugIn.ModelCore.Landscape.ActiveSiteCount);
            }

            m.Next();
            m.WriteUpdate();

             // Create new sitecohorts
            sitecohorts[site] = new SiteCohorts(StartDate,site,initialCommunity, UsingClimateLibrary, SiteOutputNames.ContainsKey(site)? SiteOutputNames[site] :null);
           
           
        }

        protected void InitializeSnagSite(ActiveSite site)//,ICommunity initialCommunity)
        {
            if (m == null)
            {
                m = new MyClock(PlugIn.ModelCore.Landscape.ActiveSiteCount);
            }

            m.Next();
            m.WriteUpdate();

            // Create new sitecohorts
            sitesnagcohorts[site] = new SiteSnagCohorts(site, initialSnagCommunity);


        }

        public override void InitializeSites(string initialCommunitiesText, string initialCommunitiesMap, ICore modelCore)
        {

            ModelCore.UI.WriteLine("   Loading initial communities from file \"{0}\" ...", initialCommunitiesText);
            Landis.Library.DensityCohorts.InitialCommunities.DatasetParser parser = new Landis.Library.DensityCohorts.InitialCommunities.DatasetParser(Timestep, ModelCore.Species);
            //Landis.Library.InitialCommunities.DatasetParser parser = new Landis.Library.InitialCommunities.DatasetParser(Timestep, ModelCore.Species);
            Landis.Library.DensityCohorts.InitialCommunities.IDataset communities = Landis.Data.Load<Landis.Library.DensityCohorts.InitialCommunities.IDataset>(initialCommunitiesText, parser);

            ModelCore.UI.WriteLine("   Reading initial communities map \"{0}\" ...", initialCommunitiesMap);
            IInputRaster<UIntPixel> map;
            map = ModelCore.OpenRaster<UIntPixel>(initialCommunitiesMap);
            using (map)
            {
                UIntPixel pixel = map.BufferPixel;
                foreach (Site site in ModelCore.Landscape.AllSites)
                {
                    map.ReadBufferPixel();
                    uint mapCode = pixel.MapCode.Value;
                    if (!site.IsActive)
                        continue;

                    //if (!modelCore.Ecoregion[site].Active)
                    //    continue;

                    //modelCore.Log.WriteLine("ecoregion = {0}.", modelCore.Ecoregion[site]);

                    ActiveSite activeSite = (ActiveSite)site;
                    initialCommunity = communities.Find(mapCode);
                    if (initialCommunity == null)
                    {
                        throw new ApplicationException(string.Format("Unknown map code for initial community: {0}", mapCode));
                    }

                    InitializeSite(activeSite);
                }
            }
        }

        public void InitializeSnagSites(string initialSnagCommunitiesText, string initialCommunitiesMap, ICore modelCore)
        {

            ModelCore.UI.WriteLine("   Loading initial communities from file \"{0}\" ...", initialSnagCommunitiesText);
            Landis.Library.SnagCohorts.InitialCommunities.DatasetParser snagParser = new Landis.Library.SnagCohorts.InitialCommunities.DatasetParser(Timestep, SnagSpecies, DeadBiomass.InitialSnagBiomass);
            Landis.Library.SnagCohorts.InitialCommunities.IDataset snagCommunities = Landis.Data.Load<Landis.Library.SnagCohorts.InitialCommunities.IDataset>(initialSnagCommunitiesText, snagParser);

            ModelCore.UI.WriteLine("   Reading initial communities map \"{0}\" ...", initialCommunitiesMap);
            IInputRaster<UIntPixel> map;
            map = ModelCore.OpenRaster<UIntPixel>(initialCommunitiesMap);
            using (map)
            {
                UIntPixel pixel = map.BufferPixel;
                foreach (Site site in ModelCore.Landscape.AllSites)
                {
                    map.ReadBufferPixel();
                    uint mapCode = pixel.MapCode.Value;
                    if (!site.IsActive)
                        continue;

                    //if (!modelCore.Ecoregion[site].Active)
                    //    continue;

                    //modelCore.Log.WriteLine("ecoregion = {0}.", modelCore.Ecoregion[site]);

                    ActiveSite activeSite = (ActiveSite)site;
                    initialSnagCommunity = snagCommunities.Find(mapCode);
                    if (initialSnagCommunity == null)
                    {
                        throw new ApplicationException(string.Format("Unknown map code for initial snag community: {0}", mapCode));
                    }

                    InitializeSnagSite(activeSite);
                }
            }
        }

        protected override void AgeCohorts(ActiveSite site,
                                            ushort years,
                                            int? successionTimestep
                                            )
        {
            DateTime date = new DateTime(PlugIn.StartDate.Year + PlugIn.ModelCore.CurrentTime - Timestep, 1, 15);

            DateTime EndDate = date.AddYears(years);

            //IEcoregionPnET ecoregion_pnet = EcoregionPnET.GetPnETEcoregion(PlugIn.ModelCore.Ecoregion[site]);

            //List<IEcoregionClimateVariables> climate_vars = UsingClimateLibrary ? EcoregionPnET.GetClimateRegionData(ecoregion_pnet, date, EndDate, Climate.Phase.Future_Climate) : EcoregionPnET.GetData(ecoregion_pnet, date, EndDate);

            //  DynamicEcoregions.ChangeDynamicParameters is called once per timestep in Run(),
            //  not here: AgeCohorts runs for every site.

            if (DeadBiomass.Enabled)
            {
                //  Dead pools, litterfall and snags run every year in Run()
                //  (DeadBiomass.AnnualStep); here only growth, then the
                //  litterfall rate of the cohorts after it.
                sitecohorts[site].Grow(site, successionTimestep.HasValue);
                DeadBiomass.UpdateLitterfallRate(site, sitecohorts[site]);
            }
            else
            {
                sitecohorts[site].Grow(site, successionTimestep.HasValue);
                sitesnagcohorts[site].Grow(site, successionTimestep.HasValue);
            }

            if (ClimateEstablishment.Enabled)
                ClimateEstablishment.RunYears(site, PlugIn.ModelCore.CurrentTime, years, ClimateEstablishment.StandingBiomass(sitecohorts[site]));

            Date = EndDate;
             
        }

        // Shade is calculated internally during the growth calculations
        public override byte ComputeShade(ActiveSite site)
        {
            return 0;
        }
        
        public override void Run()
        {
            bool isSuccessionTimestep = (ModelCore.CurrentTime % Timestep == 0);

            if (UsingClimateLibrary)
            {
                ClimateRegionData.SetAllEcoregionsFutureAnnualClimate(ModelCore.CurrentTime);
                foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
                {
                    sitePET[site] = ClimateRegionData.AnnualPET(PlugIn.ModelCore.Ecoregion[site]);
                }
            }
                //FIXME --- JSF --- Better way to check dynamic parameters?
            //  Growing space thresholds and establishment probabilities for this year, once for
            //  the whole landscape: the latest year in each dynamic file at or before now, with
            //  rows a year leaves out kept from earlier years
            if (isSuccessionTimestep)
                DynamicEcoregions.ApplyThresholdsThrough(ModelCore.CurrentTime);
            DynamicEcoregions.ChangeDynamicParameters(ModelCore.CurrentTime);

            MortalityLog.Flush();   // disturbance deaths since the last succession step

            //  A year of dead biomass dynamics on every site (after this year's
            //  disturbances, before this year's growth and mortality, whose dead
            //  biomass enters the pools undecayed).
            if (DeadBiomass.Enabled)
            {
                annualStepWatch.Start();
                foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
                    DeadBiomass.AnnualStep(site, sitesnagcohorts[site], ModelCore.GenerateUniform);
                annualStepWatch.Stop();
                if (ModelCore.CurrentTime == ModelCore.EndTime)
                    ModelCore.UI.WriteLine("   Dead biomass annual steps: {0:0.000} s in all, {1:0.00} microseconds per site-year.",
                                           annualStepWatch.Elapsed.TotalSeconds,
                                           annualStepWatch.Elapsed.TotalMilliseconds * 1000.0 / Math.Max(1.0, (double)ModelCore.Landscape.ActiveSiteCount * ModelCore.CurrentTime));
            }

            if (isSuccessionTimestep)
            {
                ClimateGrowthLink.Update(ModelCore.CurrentTime, Timestep);   // climate multiplier for this step's growth
                DroughtMortalityLink.Update(ModelCore.CurrentTime, Timestep);   // drought multiplier for this step's background mortality
            }
            base.Run();
            MortalityLog.Flush();

            if (isSuccessionTimestep)
            {
                SeedlingCohorts.WriteLog(ModelCore.CurrentTime, sitecohorts);
                ReportPlantingClimateCheck();
            }

            //  Reproduction, which runs only in a succession step, has used the stems killed by
            //  disturbances since the last one. In other years they must be kept.
            if (isSuccessionTimestep)
                foreach (ActiveSite site in PlugIn.ModelCore.Landscape)
                    if (sitecohorts[site] != null)
                        sitecohorts[site].ClearDisturbanceKills();

            if (DeadBiomass.Enabled)
                DeadBiomassLog.Write(ModelCore.CurrentTime, sitesnagcohorts);
        }


        private System.Diagnostics.Stopwatch annualStepWatch = new System.Diagnostics.Stopwatch();

        public override void CleanUp()
        {
            MortalityLog.Flush();   // deaths from disturbances after the last succession step
            base.CleanUp();
        }

        
        // Resources (growing space) is calculated internally during the growth calculations
        public bool SufficientResources(ISpecies species, ActiveSite site)
        {
            bool sr = sitecohorts[site].Shade(site, species);
            return sr;
        }

        public bool Establish(ISpecies species, ActiveSite site)
        {
            //  Serotinous species regenerate only from fire-released seed (SerotinyEstablish)
            if (species.PostFireRegeneration == PostFireRegeneration.Serotiny)
                return false;
            ISpeciesDensity spc = PlugIn.SpeciesDensity[species];
            double establishProbability = ClimateEstablishment.Enabled
                ? ClimateEstablishment.Probability(species, site)
                : DynamicEcoregions.EstablishProbability[species, PlugIn.ModelCore.Ecoregion[site]];
            //bool Establish = sitecohorts[site].EstablishmentProbability.HasEstablished(spc);
            establishProbability *= EstablishmentDensityCap.Factor(sitecohorts[site]);
            return ModelCore.GenerateUniform() < establishProbability;
        }

        
        //---------------------------------------------------------------------

        /// <summary>
        /// Determines if a species scheduled for planting can establish on a site.
        /// This is a Delegate method to base succession, called once per planted species and site.
        /// With PlantingClimateCheck yes, planting fails where the establishment probability is 0:
        /// outside the species' limits in the last simulated year (Climate), or 0 in the dynamic
        /// input table (Table). A probability above 0 does not reduce the number planted. The
        /// density cap does not apply.
        /// </summary>
        public bool PlantingEstablish(ISpecies species, ActiveSite site)
        {
            if (!plantingClimateCheck)
                return true;
            double probability = ClimateEstablishment.Enabled
                ? ClimateEstablishment.Probability(species, site)
                : DynamicEcoregions.EstablishProbability[species, PlugIn.ModelCore.Ecoregion[site]];
            bool passed = probability > 0.0;
            System.Threading.Interlocked.Increment(ref (passed ? plantingPassed : plantingFailed)[species.Index]);
            return passed;
        }
        //---------------------------------------------------------------------
        /// <summary>
        /// Number of seeds a species produces on a site in one succession timestep,
        /// for the DensitySeeding algorithm (a delegate passed to the succession library).
        /// TotalSeed is seeds per mature tree per year and may be a decimal (e.g. 0.05).
        /// The expected count is jittered by 0.95-1.05 and rounded stochastically, so
        /// small rates still give the right mean.
        /// </summary>
        public int DensitySeeds(ISpecies species, ActiveSite site)
        {
            ISpeciesDensity spDensity = SpeciesDensity[species];
            double seedsPerTreeTimestep = (double)spDensity.TotalSeed * Timestep;
            if (seedsPerTreeTimestep <= 0.0)
                return 0;

            double expectedSeeds = 0.0;
            if (spDensity.SpType < 0)
            {
                expectedSeeds = seedsPerTreeTimestep; //site.cs Ln 1971
            }
            else if (spDensity.MaxSeedDist < 0)
            {
                //  Seeds scale with tree size (wenjuan, mar 30 2011; site.cs Ln 1991)
                var speciesCohorts = sitecohorts[site][species];
                if (speciesCohorts != null)
                {
                    foreach (Cohort cohort in speciesCohorts)
                        expectedSeeds += Math.Pow(cohort.Diameter / 25.4, 1.605) * cohort.Treenumber * seedsPerTreeTimestep;
                }
            }
            else
            {
                //  Seeds from mature trees (modified from site.cs Ln 2024)
                var allCohorts = sitecohorts[site].AllCohorts;
                double matureTrees = 0;
                for (int i = 0; i < allCohorts.Count; i++)
                {
                    if (allCohorts[i].Species == species && allCohorts[i].Age >= species.Maturity)
                        matureTrees += seedsByTreeSize
                            ? allCohorts[i].Treenumber * Math.Pow(allCohorts[i].Diameter / 25.4, 1.605)
                            : allCohorts[i].Treenumber;
                }
                expectedSeeds = matureTrees * seedsPerTreeTimestep;
            }

            expectedSeeds *= 0.95 + ModelCore.GenerateUniform() * 0.1;  //from site.cs Ln 2045
            if (!(expectedSeeds > 0.0))
                return 0;
            if (expectedSeeds >= int.MaxValue)
                return int.MaxValue;

            double whole = Math.Floor(expectedSeeds);
            int seeds = (int)whole;
            if (ModelCore.GenerateUniform() < expectedSeeds - whole)
                seeds++;
            return seeds;
        }
        //---------------------------------------------------------------------

        /// <summary>
        /// Establishment probability for seed arriving by dispersal (DensitySeeding and the
        /// demographic algorithm): 0 for serotinous species, which establish only from seed
        /// released by fire on burned sites.
        /// </summary>
        public double EstabProbability(ISpecies species, ActiveSite site)
        {
            if (species.PostFireRegeneration == PostFireRegeneration.Serotiny)
                return 0.0;
            return SiteEstabProbability(species, site);
        }

        /// <summary>Establishment probability at a site, with the density cap.</summary>
        private double SiteEstabProbability(ISpecies species, ActiveSite site)
        {
            double probability;
            if (PlugIn.ModelCore.CurrentTime <= 0)
                probability = 1.0;
            else if (ClimateEstablishment.Enabled)
                probability = ClimateEstablishment.Probability(species, site);
            else
                probability = DynamicEcoregions.EstablishProbability[species, sitecohorts[site].Ecoregion];
            return probability * EstablishmentDensityCap.Factor(sitecohorts[site]);
        }

        public T Load<T>(string path,
                        ITextParser<T> parser)
        {
            return Landis.Data.Load<T>(path, parser);
        }

        private void LoadSnagSpecies(string path)
        {
            ModelCore.UI.WriteLine("Loading snag data from file \"{0}\" ...", path);
            Library.SnagCohorts.DatasetParser parser = new Library.SnagCohorts.DatasetParser();
            SnagSpecies = Load<ISnagSpeciesDataset>(path, parser);

            //Register SnagSpecies as Sitevar
        }
    }
}


