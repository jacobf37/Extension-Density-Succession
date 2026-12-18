using Landis.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Landis.Library.Establishment
{
    /// <summary>
    /// The contents of an establishment input file: global settings, soil map paths and the species parameter table.
    /// </summary>
    /// <remarks>
    /// File format ("&gt;&gt;" or "&lt;&lt;" starts a comment):
    /// <code>
    /// LandisData  "Establishment Parameters"
    ///
    /// ProbEstablishAdjust        1.0
    /// WaterLossFactor1           1.0      &lt;&lt; optional, default 1.0
    /// WaterLossFactor2           1.0      &lt;&lt; optional, default 1.0
    ///
    /// SoilDepthMap               soil_depth.img     &lt;&lt; cm
    /// SoilFieldCapacityMap       field_capacity.img &lt;&lt; fraction
    /// SoilWiltingPointMap        wilting_point.img  &lt;&lt; fraction
    /// SoilDrainMap               drain.img          &lt;&lt; 0-1
    /// StormFlowFractionMap       storm_flow.img     &lt;&lt; 0-1
    /// BaseFlowFractionMap        base_flow.img      &lt;&lt; 0-1
    /// SlopeMap                   slope.img          &lt;&lt; optional, degrees
    /// AspectMap                  aspect.img         &lt;&lt; optional, degrees
    ///
    /// SpeciesParameters
    /// &gt;&gt; Species   GDDMin  GDDMax  MinJanTemp  MaxDrought  MinSoilDrain  CWDBegin  CWDMax
    ///    abiebals  560     2386    -25         0.165       0             0         0
    /// </code>
    /// MinSoilDrain, CWDBegin and CWDMax may be left off the end of a row, and then default to 0.
    /// When CWDBegin or CWDMax is 0, the CWD limit is not used for that species.
    /// </remarks>
    public class EstablishmentInputFile
    {
        public const string LandisDataValue = "Establishment Parameters";

        public double ProbEstablishAdjust = 1.0;
        public double WaterLossFactor1 = 1.0;
        public double WaterLossFactor2 = 1.0;

        public string SoilDepthMap;
        public string SoilFieldCapacityMap;
        public string SoilWiltingPointMap;
        public string SoilDrainMap;
        public string StormFlowFractionMap;
        public string BaseFlowFractionMap;
        public string SlopeMap;
        public string AspectMap;

        /// <summary>Species parameters indexed by ISpecies.Index.</summary>
        public SpeciesEstablishmentParameters[] Species;

        private static readonly string[] speciesColumns = { "GDDMin", "GDDMax", "MinJanTemp", "MaxDrought", "MinSoilDrain", "CWDBegin", "CWDMax" };
        private const int requiredSpeciesColumns = 4;

        //---------------------------------------------------------------------
        public static EstablishmentInputFile Read(string path, ISpeciesDataset speciesDataset)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Establishment input file not found: " + path, path);

            var input = new EstablishmentInputFile();
            input.Species = new SpeciesEstablishmentParameters[speciesDataset.Count];
            var speciesSeen = new bool[speciesDataset.Count];
            string baseDir = Path.GetDirectoryName(Path.GetFullPath(path));

            bool sawLandisData = false;
            bool inSpeciesTable = false;
            string[] lines = File.ReadAllLines(path);

            for (int i = 0; i < lines.Length; i++)
            {
                int lineNumber = i + 1;
                List<string> tokens = Tokenize(lines[i]);
                if (tokens.Count == 0)
                    continue;

                string key = tokens[0];

                if (!sawLandisData)
                {
                    if (!Is(key, "LandisData") || tokens.Count < 2 || !string.Equals(tokens[1], LandisDataValue, StringComparison.OrdinalIgnoreCase))
                        throw Error(path, lineNumber, "Expected: LandisData \"" + LandisDataValue + "\"");
                    sawLandisData = true;
                    continue;
                }

                if (Is(key, "SpeciesParameters"))
                {
                    inSpeciesTable = true;
                    continue;
                }

                if (inSpeciesTable)
                {
                    ISpecies species = speciesDataset[key];
                    if (species == null)
                        throw Error(path, lineNumber, "Unknown species: " + key);
                    if (speciesSeen[species.Index])
                        throw Error(path, lineNumber, "Species listed more than once: " + key);
                    if (tokens.Count - 1 < requiredSpeciesColumns || tokens.Count - 1 > speciesColumns.Length)
                        throw Error(path, lineNumber, string.Format("Expected {0} to {1} values after the species name ({2})",
                                                                    requiredSpeciesColumns, speciesColumns.Length, string.Join(" ", speciesColumns)));

                    double[] v = new double[speciesColumns.Length];
                    for (int c = 1; c < tokens.Count; c++)
                        v[c - 1] = ParseDouble(tokens[c], speciesColumns[c - 1], path, lineNumber);

                    var p = new SpeciesEstablishmentParameters
                    {
                        GDDMin = v[0], GDDMax = v[1], MinJanTemp = v[2], MaxDrought = v[3],
                        MinSoilDrain = v[4], CWDBegin = v[5], CWDMax = v[6]
                    };
                    if (p.GDDMax <= p.GDDMin)
                        throw Error(path, lineNumber, "GDDMax must be greater than GDDMin for " + key);
                    if (p.MaxDrought < 0 || p.MaxDrought > 1)
                        throw Error(path, lineNumber, "MaxDrought must be between 0 and 1 for " + key);
                    if (p.CWDBegin > 0 && p.CWDMax > 0 && p.CWDMax <= p.CWDBegin)
                        throw Error(path, lineNumber, "CWDMax must be greater than CWDBegin for " + key);

                    input.Species[species.Index] = p;
                    speciesSeen[species.Index] = true;
                    continue;
                }

                if (tokens.Count != 2)
                    throw Error(path, lineNumber, "Expected a parameter name followed by one value");
                string value = tokens[1];

                if (Is(key, "ProbEstablishAdjust")) input.ProbEstablishAdjust = ParseDouble(value, key, path, lineNumber);
                else if (Is(key, "WaterLossFactor1")) input.WaterLossFactor1 = ParseDouble(value, key, path, lineNumber);
                else if (Is(key, "WaterLossFactor2")) input.WaterLossFactor2 = ParseDouble(value, key, path, lineNumber);
                else if (Is(key, "SoilDepthMap")) input.SoilDepthMap = Resolve(baseDir, value);
                else if (Is(key, "SoilFieldCapacityMap")) input.SoilFieldCapacityMap = Resolve(baseDir, value);
                else if (Is(key, "SoilWiltingPointMap")) input.SoilWiltingPointMap = Resolve(baseDir, value);
                else if (Is(key, "SoilDrainMap")) input.SoilDrainMap = Resolve(baseDir, value);
                else if (Is(key, "StormFlowFractionMap")) input.StormFlowFractionMap = Resolve(baseDir, value);
                else if (Is(key, "BaseFlowFractionMap")) input.BaseFlowFractionMap = Resolve(baseDir, value);
                else if (Is(key, "SlopeMap")) input.SlopeMap = Resolve(baseDir, value);
                else if (Is(key, "AspectMap")) input.AspectMap = Resolve(baseDir, value);
                else throw Error(path, lineNumber, "Unknown parameter: " + key);
            }

            if (!sawLandisData)
                throw Error(path, 0, "File is empty");

            Require(input.SoilDepthMap, "SoilDepthMap", path);
            Require(input.SoilFieldCapacityMap, "SoilFieldCapacityMap", path);
            Require(input.SoilWiltingPointMap, "SoilWiltingPointMap", path);
            Require(input.SoilDrainMap, "SoilDrainMap", path);
            Require(input.StormFlowFractionMap, "StormFlowFractionMap", path);
            Require(input.BaseFlowFractionMap, "BaseFlowFractionMap", path);
            if ((input.SlopeMap == null) != (input.AspectMap == null))
                throw Error(path, 0, "SlopeMap and AspectMap must be given together");

            foreach (ISpecies species in speciesDataset)
                if (!speciesSeen[species.Index])
                    throw Error(path, 0, "SpeciesParameters is missing species " + species.Name);

            return input;
        }

        //---------------------------------------------------------------------
        // Splits on whitespace, keeps "quoted strings" together, and drops ">>" or "<<" comments.
        private static List<string> Tokenize(string line)
        {
            foreach (string marker in new[] { ">>", "<<" })
            {
                int comment = line.IndexOf(marker, StringComparison.Ordinal);
                if (comment >= 0)
                    line = line.Substring(0, comment);
            }

            var tokens = new List<string>();
            int i = 0;
            while (i < line.Length)
            {
                if (char.IsWhiteSpace(line[i])) { i++; continue; }
                if (line[i] == '"')
                {
                    int end = line.IndexOf('"', i + 1);
                    if (end < 0) end = line.Length;
                    tokens.Add(line.Substring(i + 1, end - i - 1));
                    i = end + 1;
                }
                else
                {
                    int start = i;
                    while (i < line.Length && !char.IsWhiteSpace(line[i])) i++;
                    tokens.Add(line.Substring(start, i - start));
                }
            }
            return tokens;
        }

        private static bool Is(string token, string name)
        {
            return string.Equals(token, name, StringComparison.OrdinalIgnoreCase);
        }

        // Map paths are relative to the current directory (the scenario folder), as elsewhere in LANDIS-II.
        // If that file doesn't exist, try relative to the input file's folder.
        private static string Resolve(string baseDir, string value)
        {
            if (Path.IsPathRooted(value) || File.Exists(value))
                return value;
            string candidate = Path.Combine(baseDir, value);
            return File.Exists(candidate) ? candidate : value;
        }

        private static double ParseDouble(string text, string name, string path, int lineNumber)
        {
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                throw Error(path, lineNumber, string.Format("{0}: \"{1}\" is not a number", name, text));
            return value;
        }

        private static void Require(string value, string name, string path)
        {
            if (value == null)
                throw Error(path, 0, "Missing required parameter " + name);
        }

        private static Exception Error(string path, int lineNumber, string message)
        {
            string where = lineNumber > 0 ? string.Format("{0}, line {1}", path, lineNumber) : path;
            return new ApplicationException("Establishment input file " + where + ": " + message);
        }
    }
}
