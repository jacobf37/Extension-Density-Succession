//  Authors:  Robert M. Scheller, James B. Domingo

using Landis.Core;
using System.Collections.Generic;

namespace Landis.Extension.Output.Density
{
	/// <summary>
	/// The parameters for the plug-in.
	/// </summary>
	public interface IInputParameters
	{
		/// <summary>
		/// Timestep (years)
		/// </summary>
		int Timestep
		{
			get;set;
		}

		//---------------------------------------------------------------------

		/// <summary>
		/// Collection of species for which biomass maps are generated.
		/// </summary>
		/// <remarks>
		/// null if no species are selected.
		/// </remarks>
		IEnumerable<ISpecies> SelectedSpecies
		{
			get;set;
		}

		//---------------------------------------------------------------------

		/// <summary>
		/// Template for the filenames for species biomass maps.
		/// </summary>
		/// <remarks>
		/// null if no species are selected.
		/// </remarks>
		string SpeciesMapNames
		{
			get;set;
		}

		//---------------------------------------------------------------------

        bool MakeTable { get; }

		//---------------------------------------------------------------------

		/// <summary>
		/// Write map values per hectare instead of per cell.
		/// </summary>
        bool PerHectare { get; }

		/// <summary>
		/// Write Density_SizeClass_Log.csv: trees and basal area by diameter class.
		/// </summary>
        bool SizeClassLog { get; }

		/// <summary>
		/// File of cells (row, column) for Density_Site_Cohort_Log.csv, or null for no log.
		/// </summary>
        string SiteCohortLog { get; }

		/// <summary>
		/// Minimum diameters (cm) of the large-tree maps, or null for no such maps.
		/// </summary>
        double[] LargeTreeMaps { get; }

		/// <summary>
		/// Species file of the size class maps, or null for no such maps.
		/// </summary>
        string SizeClassMaps { get; }

		/// <summary>
		/// Old forest file of the old forest maps, or null for no such maps.
		/// </summary>
        string OldForestMaps { get; }
    }
}
