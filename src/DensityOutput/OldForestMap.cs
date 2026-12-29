using Landis.Library.DensityCohorts;
using System;

namespace Landis.Extension.Output.Density
{
    /// <summary>One of the old forest maps: outputs/density/AllSpecies-OldForest{Name}-{timestep}.img</summary>
    public class OldForestMap
    {
        public readonly string Name;
        public readonly string Unit;
        public readonly bool Integer;
        public readonly Func<OldForestStand, double> Value;

        private OldForestMap(string name, string unit, bool integer, Func<OldForestStand, double> value)
        {
            Name = name;
            Unit = unit;
            Integer = integer;
            Value = value;
        }

        private static OldForestMap Part(OldForestPart part)
        {
            return new OldForestMap(part + "Score", "0 to 1", false, stand => stand.Parts[(int)part]);
        }

        public static readonly OldForestMap[] All =
        {
            new OldForestMap("Class", "0 no old forest type, 1 below the minimums, 2 meets them", true, stand => (int)stand.Class),
            new OldForestMap("Type", "line of the OldForestTypes table, 0 for none", true, stand => stand.TypeNumber),
            new OldForestMap("Score", "0 to 1", false, stand => stand.Score),
            Part(OldForestPart.LargeTrees),
            Part(OldForestPart.DiameterDiversity),
            Part(OldForestPart.LargeSnags),
            Part(OldForestPart.LargeDownWood),
            Part(OldForestPart.CanopyLayers),
            new OldForestMap("Age", "years", false, stand => stand.Age),
            new OldForestMap("LargeTrees", "trees/ha", false, stand => stand.LargeTrees),
            new OldForestMap("DiameterDiversity", "Shannon index", false, stand => stand.DiameterDiversity),
            new OldForestMap("LargeSnags", "snags/ha", false, stand => stand.LargeSnags),
            new OldForestMap("LargeDownWood", "Mg/ha", false, stand => stand.LargeDownWood),
            new OldForestMap("CanopyLayers", "layers", true, stand => stand.CanopyLayers),
            new OldForestMap("CanopyCover", "percent", false, stand => stand.CanopyCover),
        };

        public static string MapName(string name, int timestep)
        {
            return SpeciesMapNames.ReplaceTemplateVars("outputs/density/{species}-OldForest" + name + "-{timestep}.img",
                                                       "AllSpecies", timestep);
        }
    }
}
