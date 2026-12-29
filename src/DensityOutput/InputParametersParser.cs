//  Authors:  Robert M. Scheller, James B. Domingo

using Landis.Utilities;
using System.Collections.Generic;

namespace Landis.Extension.Output.Density
{
    /// <summary>
    /// Reads the Density Output input file:
    /// <code>
    /// LandisData  "Density Output"
    /// Timestep    10
    /// PerHectare  yes      &lt;&lt; optional, yes or no (default)
    /// SizeClassLog  yes    &lt;&lt; optional, yes or no (default): Density_SizeClass_Log.csv
    /// SiteCohortLog  cells.csv    &lt;&lt; optional, a file of rows and columns: Density_Site_Cohort_Log.csv
    /// LargeTreeMaps  61 100       &lt;&lt; optional, minimum diameters (cm): maps of trees that size and up
    /// SizeClassMaps  species.txt  &lt;&lt; optional, a "Size Class Species" file: maps of FIA stand size class
    /// OldForestMaps  old_forest.txt  &lt;&lt; optional, an "Old Forest" file: maps of old forest class, score and metrics
    /// </code>
    /// </summary>
    public class InputParametersParser
        : TextParser<InputParameters>
    {
        public override string LandisDataValue
        {
            get
            {
                return PlugIn.ExtensionName;
            }
        }

        //---------------------------------------------------------------------

        protected override InputParameters Parse()
        {
            ReadLandisDataVar();

            InputParameters parameters = new InputParameters();

            InputVar<int> timestep = new InputVar<int>("Timestep");
            ReadVar(timestep);
            parameters.Timestep = timestep.Value;

            InputVar<string> perHectare = new InputVar<string>("PerHectare");
            if (ReadOptionalVar(perHectare))
            {
                string value = perHectare.Value.Actual.ToLowerInvariant();
                if (value != "yes" && value != "no")
                    throw new InputValueException(perHectare.Value.String,
                                                  "PerHectare must be yes or no, not \"{0}\"",
                                                  perHectare.Value.String);
                parameters.PerHectare = value == "yes";
            }

            InputVar<string> sizeClassLog = new InputVar<string>("SizeClassLog");
            if (ReadOptionalVar(sizeClassLog))
            {
                string value = sizeClassLog.Value.Actual.ToLowerInvariant();
                if (value != "yes" && value != "no")
                    throw new InputValueException(sizeClassLog.Value.String,
                                                  "SizeClassLog must be yes or no, not \"{0}\"",
                                                  sizeClassLog.Value.String);
                parameters.SizeClassLog = value == "yes";
            }

            InputVar<string> siteCohortLog = new InputVar<string>("SiteCohortLog");
            if (ReadOptionalVar(siteCohortLog))
            {
                if (!System.IO.File.Exists(siteCohortLog.Value.Actual))
                    throw new InputValueException(siteCohortLog.Value.String,
                                                  "SiteCohortLog: the file \"{0}\" does not exist",
                                                  siteCohortLog.Value.String);
                parameters.SiteCohortLog = siteCohortLog.Value.Actual;
            }

            const string largeTreeMaps = "LargeTreeMaps";
            if (!AtEndOfInput && CurrentName == largeTreeMaps)
            {
                StringReader currentLine = new StringReader(CurrentLine);
                ReadValue(new InputVar<string>(largeTreeMaps), currentLine);   // the name itself
                List<double> thresholds = new List<double>();
                InputVar<double> threshold = new InputVar<double>("LargeTreeMaps minimum diameter (cm)");
                TextReader.SkipWhitespace(currentLine);
                while (currentLine.Peek() != -1)
                {
                    ReadValue(threshold, currentLine);
                    double value = threshold.Value.Actual;
                    if (!(value > 0) || double.IsInfinity(value))
                        throw new InputValueException(threshold.Value.String,
                                                      "LargeTreeMaps: the diameter {0} is not above 0",
                                                      threshold.Value.String);
                    if (thresholds.Contains(value))
                        throw new InputValueException(threshold.Value.String,
                                                      "LargeTreeMaps: the diameter {0} appears more than once",
                                                      threshold.Value.String);
                    thresholds.Add(value);
                    TextReader.SkipWhitespace(currentLine);
                }
                if (thresholds.Count == 0)
                    throw NewParseException("LargeTreeMaps needs one or more minimum diameters (cm).");
                parameters.LargeTreeMaps = thresholds.ToArray();
                GetNextLine();
            }

            InputVar<string> sizeClassMaps = new InputVar<string>("SizeClassMaps");
            if (ReadOptionalVar(sizeClassMaps))
            {
                if (!System.IO.File.Exists(sizeClassMaps.Value.Actual))
                    throw new InputValueException(sizeClassMaps.Value.String,
                                                  "SizeClassMaps: the file \"{0}\" does not exist",
                                                  sizeClassMaps.Value.String);
                parameters.SizeClassMaps = sizeClassMaps.Value.Actual;
            }

            InputVar<string> oldForestMaps = new InputVar<string>("OldForestMaps");
            if (ReadOptionalVar(oldForestMaps))
                parameters.OldForestMaps = oldForestMaps.Value.Actual;

            CheckNoDataAfter("the last parameter");
            return parameters;
        }
    }
}
