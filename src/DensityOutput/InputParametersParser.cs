//  Authors:  Robert M. Scheller, James B. Domingo

using Landis.Utilities;

namespace Landis.Extension.Output.Density
{
    /// <summary>
    /// Reads the Density Output input file:
    /// <code>
    /// LandisData  "Density Output"
    /// Timestep    10
    /// PerHectare  yes      &lt;&lt; optional, yes or no (default)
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

            CheckNoDataAfter("the last parameter");
            return parameters;
        }
    }
}
