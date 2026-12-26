using Landis.Core;
using Landis.Utilities;
using System.Collections.Generic;

namespace Landis.Extension.Output.Density
{
    /// <summary>
    /// What the size class maps need to know about one species.
    /// </summary>
    public class SizeClassSpecies
    {
        /// <summary>Sawtimber starts at 9 inches DBH for softwoods and 11 inches for hardwoods.</summary>
        public bool Softwood;
        /// <summary>FIA stocking (percent) of one tree per acre = B0 x DBH ^ B1, DBH in inches.</summary>
        public double B0, B1;
    }

    //-------------------------------------------------------------------------

    /// <summary>
    /// Reads the species file of the size class maps:
    /// <code>
    /// LandisData  "Size Class Species"
    /// &gt;&gt; Species   Group      B0       B1
    /// AbieBals     softwood   0.00869  1.48
    /// AcerRubr     hardwood   0.01105  1.53
    /// </code>
    /// Every species of the scenario needs a row. B0 = 0 leaves a species (for example a shrub) out.
    /// </summary>
    public class SizeClassSpeciesParser
        : TextParser<SizeClassSpecies[]>
    {
        private readonly ISpeciesDataset speciesDataset;

        public SizeClassSpeciesParser(ISpeciesDataset species)
        {
            speciesDataset = species;
        }

        public override string LandisDataValue
        {
            get { return "Size Class Species"; }
        }

        //---------------------------------------------------------------------

        protected override SizeClassSpecies[] Parse()
        {
            ReadLandisDataVar();

            SizeClassSpecies[] table = new SizeClassSpecies[speciesDataset.Count];
            InputVar<string> name = new InputVar<string>("Species");
            InputVar<string> group = new InputVar<string>("Group");
            InputVar<double> b0 = new InputVar<double>("B0");
            InputVar<double> b1 = new InputVar<double>("B1");

            while (!AtEndOfInput)
            {
                StringReader currentLine = new StringReader(CurrentLine);

                ReadValue(name, currentLine);
                ISpecies species = speciesDataset[name.Value.Actual];
                if (species == null)
                    throw new InputValueException(name.Value.String, "{0} is not a species name", name.Value.String);
                if (table[species.Index] != null)
                    throw new InputValueException(name.Value.String, "The species {0} appears more than once", name.Value.String);

                ReadValue(group, currentLine);
                string value = group.Value.Actual.ToLowerInvariant();
                if (value != "softwood" && value != "hardwood")
                    throw new InputValueException(group.Value.String, "Group must be softwood or hardwood, not \"{0}\"", group.Value.String);

                ReadValue(b0, currentLine);
                if (!(b0.Value.Actual >= 0) || double.IsInfinity(b0.Value.Actual))
                    throw new InputValueException(b0.Value.String, "B0 must be 0 or more");
                ReadValue(b1, currentLine);
                if (!(b1.Value.Actual >= 0) || double.IsInfinity(b1.Value.Actual))
                    throw new InputValueException(b1.Value.String, "B1 must be 0 or more");
                CheckNoDataAfter("the B1 column", currentLine);

                table[species.Index] = new SizeClassSpecies()
                {
                    Softwood = value == "softwood",
                    B0 = b0.Value.Actual,
                    B1 = b1.Value.Actual
                };
                GetNextLine();
            }

            List<string> missing = new List<string>();
            foreach (ISpecies species in speciesDataset)
                if (table[species.Index] == null)
                    missing.Add(species.Name);
            if (missing.Count > 0)
                throw new InputValueException(missing[0], "No row for these species: {0}", string.Join(", ", missing));

            return table;
        }
    }
}
