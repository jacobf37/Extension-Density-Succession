# Density-Succession v3.0 – Extension User Guide

**LANDIS-II Extension**

Jacob S. Fraser, US Forest Service, Northern Research Station
Hong S. He, School of Natural Resources, University of Missouri
Wen J. Wang, School of Natural Resources, University of Missouri

Last revised: December 24, 2026

---

## Table of contents

1. [Introduction](#1-introduction)
   - [1.1 Major releases](#11-major-releases)
   - [1.2 What changed in v3.0](#12-what-changed-in-v30)
   - [1.3 Upgrading from v2.0](#13-upgrading-from-v20)
   - [1.4 References](#14-references)
   - [1.5 Acknowledgments](#15-acknowledgments)
2. [Density Succession](#2-density-succession)
   - [2.1 Succession](#21-succession)
   - [2.2 Relative density and growing space occupied](#22-relative-density-and-growing-space-occupied)
   - [2.3 Order of operations in a succession timestep](#23-order-of-operations-in-a-succession-timestep)
   - [2.4 Age increment](#24-age-increment)
   - [2.5 Diameter increment](#25-diameter-increment)
   - [2.6 Design: scaling basal area growth](#26-design-scaling-basal-area-growth)
   - [2.7 Mortality and self-thinning](#27-mortality-and-self-thinning)
   - [2.8 Design: establishment probability](#28-design-establishment-probability)
   - [2.9 Design: the seeding algorithm](#29-design-the-seeding-algorithm)
   - [2.10 Vegetative reproduction and serotiny](#210-vegetative-reproduction-and-serotiny)
   - [2.11 Snags and dead biomass](#211-snags-and-dead-biomass)
   - [2.12 Aboveground biomass](#212-aboveground-biomass)
3. [Input file: Density-Succession](#3-input-file-density-succession)
4. [Input file: Density Species Parameters](#4-input-file-density-species-parameters)
5. [Input file: Ecoregion Parameters](#5-input-file-ecoregion-parameters)
6. [Input file: Dynamic Ecoregion (growing space thresholds)](#6-input-file-dynamic-ecoregion-growing-space-thresholds)
7. [Input file: Dynamic Input (establishment probabilities)](#7-input-file-dynamic-input-establishment-probabilities)
8. [Input file: Ecoregion Diameter Table](#8-input-file-ecoregion-diameter-table)
9. [Input file: Diameter Growth Parameters](#9-input-file-diameter-growth-parameters)
10. [Input file: Mortality Parameters](#10-input-file-mortality-parameters)
11. [Input file: Establishment Parameters](#11-input-file-establishment-parameters)
12. [Input file: Biomass Coefficients](#12-input-file-biomass-coefficients)
13. [Input file: Initial Communities](#13-input-file-initial-communities)
14. [Input files: Snags and dead biomass](#14-input-files-snags-and-dead-biomass)
15. [Input file: Climate](#15-input-file-climate)
16. [Map inputs](#16-map-inputs)
17. [Outputs](#17-outputs)
18. [References](#18-references)

---

## 1 Introduction

This document describes the Density Succession extension for the LANDIS-II model. For
information about the model and its core concepts including succession, see the LANDIS-II
Conceptual Model Description.

The Density Succession extension is based on the forest succession and dispersal module
developed for LANDIS PRO (Wang et al. 2013, 2014). The LANDIS PRO succession module uses a
data structure that tracks stem densities for each individual age cohort across all species
on each active cell. In addition to the stem density of each age cohort, Density Succession
tracks the diameter at breast height (DBH) of each cohort. In earlier versions the DBH of a
cohort was always derived from an age-size relationship (Loewenstein et al. 2000). From v3.0
it can also be grown each timestep with an FVS-style diameter increment model (Section 2.5).
With the number of trees and the DBH of each cohort, common stand metrics including density,
basal area, dominance, and importance can be determined in both relative and absolute terms.
This design makes it possible to estimate available growing space, which is used to regulate
seedling establishment and self-thinning, two key stand dynamic processes previously omitted
in forest landscape models.

### 1.1 Major releases

| Version | Date | Summary |
|---|---|---|
| v1.0 | April 2020 | First release for LANDIS-II v7 (beta). User guide distributed as a PDF with the v1.0 GitHub release. |
| v2.0 | 2022–2025 | Parameter tables in the PnET-Succession style (`DensitySpeciesParameters`, `EcoregionParameters`), four growing space thresholds by ecoregion and year, age-diameter tables by ecoregion and species, snag cohorts, the DensitySeeding algorithm and the Seed Dispersal library. No separate user guide was published. |
| **v3.0** | December 2026 | Dynamic diameter growth, FVS-style mortality, climate-based establishment, establishment density cap, a rewritten DensitySeeding algorithm, fire-driven serotiny, dead biomass pools, mortality output, and a set of corrections that change results (Section 1.2). This guide is written in Markdown from this release on. |

### 1.2 What changed in v3.0

v3.0 is a major version because several corrections change simulation results even when an
input set from v2.0 is used without edits. Re-check any calibration done with v2.0.

#### 1.2.1 Corrections that change results

| Area | Before v3.0 | From v3.0 |
|---|---|---|
| Site relative density (RD) | `10000 / MaxSDI` used integer division, which dropped the fractional part. Site RD was understated by up to 16% (for example 5 instead of 5.96 for MaxSDI 1677). Every GSO test, self-thinning and the diameter growth RD term saw a less dense site. | Computed in floating point in one place (`SiteVars.CohortRD`), used by all site RD, self-thinning and cohort RD calculations. Expect more self-thinning and slightly slower diameter growth. |
| Natural (background) mortality | `Timestep / 10` used integer division, so timesteps of 1 to 9 years had **no** background mortality, and timesteps of 10 to 19 years had the same rate. | Uses `Timestep / 10.0`. |
| Map codes with no live trees | An initial community without cohorts stopped the run. | The cell starts as bare ground. |
| Fractional dead trees | The fractional part of expected deaths killed one more tree with probability 0.1, whatever the fraction. | The fractional tree dies with probability equal to the fraction (natural mortality, self-thinning, FVS mortality). |
| Site QMD used by self-thinning | Squared diameters were summed per cohort without multiplying by the number of trees. | Quadratic mean diameter is weighted by trees. |
| Self-thinning ranking | The mortality efficiency curve (PEFF) was given D/QMD (about 0 to 3) instead of a percentile (0 to 100), so it was nearly constant (about 0.83) and only shade tolerance ranked cohorts. | PEFF takes each cohort's percentile in the site's basal area distribution, as FVS does. Small trees low in the basal area distribution die first, modified by shade tolerance. |
| Self-thinning amount | Self-thinning tested an RD value computed before natural mortality and then removed trees one at a time. | Site RD is recomputed after natural mortality, and self-thinning removes exactly the excess over GSO4 in one proportional pass (Section 2.7.2). |
| Random numbers in mortality | New unseeded `Random` objects on every call, so runs could not be repeated. | All mortality draws use the model's random number generator (the scenario's `RandomNumberSeed`). |
| Initial diameters | A cohort without a measured DBH could take another ecoregion's table diameter because the shared initial community was modified during site initialization. | Each site's cohorts get their own diameter from their own ecoregion. |
| Initial community map codes | Map codes above 65535 were truncated to 16 bits when communities were cached, so two codes could share a community. | Full 32-bit map codes are used. |
| `Cohort.Diameter` | Read a static "current site" ecoregion, so output and harvest extensions could get another ecoregion's table diameter. | Each cohort keeps its own ecoregion and stored diameter. |
| Biomass and age-only cohort lookups | `siteCohorts[species]` through the biomass and age-only cohort interfaces always returned null. | Returns the species' cohorts. Extensions that use those interfaces (for example output and harvest extensions) now see Density cohorts. |
| Adding young cohorts | When a species had more than one cohort younger than a timestep, trees were counted twice. Merged cohorts kept the old diameter. | Cohorts merge once; the merged cohort keeps the quadratic mean diameter of both. |
| Age-only species disturbances | `RemoveMarkedCohorts` for age-only species-level disturbances was empty, so those disturbances removed nothing. | Cohorts are marked, removed and reported, as for density disturbances. |
| Climate establishment with `MaxDrought` = 0 | Gave 0/0 (NaN) when there were no dry days. | Returns 0. |
| Seed dispersal map orientation | DensitySeeding wrote seeds to `[row][column]` and checked rows against the map width, so seed landed at the transposed location. | Indexed `[column][row]` throughout. |
| Seed dispersal timing | Dispersal ran inside the parallel reproduction loop, so the landscape could be read while sites were changing and several threads could run it. | Dispersal runs once per timestep, before reproduction starts, under a lock. |
| New cohort size under DensitySeeding | New cohorts got `TotalSeed` trees whatever the dispersal result. | New cohorts get the number of seedlings drawn by dispersal and establishment (Section 2.9). |
| Shade rule under DensitySeeding | DensitySeeding did not check shade tolerance against the site's density class, so intolerant species established under closed canopies. | $P_{est}$ is 0 where shade tolerance is below the site's class, as for the other algorithms (Section 2.8.3). |
| Dynamic ecoregion and dynamic input years | A year was applied only when a succession timestep fell exactly on it, so off-timestep years were skipped silently. A later year replaced the whole table: missing species/ecoregion pairs got probability 0, and missing ecoregions got GSO thresholds of 0 (every site above GSO4, so all trees self-thinned). | Years apply at the first timestep on or after them, in order. Rows left out of a later year keep their earlier values. A missing year 0, or an active ecoregion missing from year 0 GSO thresholds, stops the run with an error (Sections 6.2 and 7.2). |
| Density Output basal area maps | Integers holding m² per cell × 100, cut off rather than rounded. | Decimal m² per cell, with no multiplier. Remove any division by 100 from scripts that read these maps. |
| Resprouting and serotiny cohort size | One tree per cell. | One tree per stem killed by disturbance (resprouting), or seedlings drawn from the burned site's canopy seed bank (serotiny). See Section 2.10. |

#### 1.2.2 New features

| Feature | Input | Section |
|---|---|---|
| Dynamic diameter growth: an FVS-style ln(DDS) equation with crown terms dropped, an optional density taper, and site maps for elevation, site index, slope and aspect | `DiameterGrowthInputFile` | 2.5, 2.6, 9 |
| Measured starting DBH for initial cohorts: `age (trees, dbh)` | Initial communities file | 13 |
| FVS-style mortality (port of the FVS Western Sierra MORTS/VARMRT routines) replacing natural mortality and self-thinning | `MortalityInputFile` | 2.7.3, 10 |
| Seedling cohorts: trees below 1 inch as a number per species, recruited to sapling cohorts by a probability | `SeedlingInputFile` | 10.4 |
| Growth of trees below `MinDia` that depends on stand basal area | `SmallTreeCoefficients` in the diameter growth file | 2.5, 9.4 |
| Climate multiplier on diameter growth | `ClimateCoefficients` in the diameter growth file | 2.6, 9.3 |
| Climate- and soil-based establishment probability (Landis.Library.Establishment) | `EstablishmentMethod`, `EstablishmentInputFile` | 2.8, 11 |
| Establishment density cap: establishment probability falls linearly from 1 at GSO3 to 0 at GSO4 | `EstablishmentDensityCap` | 2.8.4 |
| Decimal `TotalSeed` (seeds per mature tree per year) with stochastic rounding | Species parameters | 2.9 |
| DensitySeeding rewritten as a convolution of seed production with the dispersal kernel, and Poisson draws for establishment | `SeedingAlgorithm DensitySeeding` | 2.9 |
| Serotiny only from fire-released canopy seed on burned sites | Species file (`Post.fire_regen` = serotiny) | 2.10 |
| User-defined order of planting, serotiny, resprouting and seeding, with mechanisms allowed to act together | `EstablishmentSource` | 2.10 |
| Climate check on planting: a species is planted only where its establishment probability is above 0 | `PlantingClimateCheck` | 2.8.6 |
| Consumption of litter, woody debris and snags by fire, by severity class | `FireReductions` in the dead biomass file | 2.11, 14.5 |
| Drought-dependent background mortality | `DroughtMortality` in the mortality file | 10.3 |
| Tree density and basal area by diameter class | `SizeClassLog` in the Density Output file | 17 |
| Maps of trees at or above chosen diameters | `LargeTreeMaps` in the Density Output file | 17.1 |
| Maps of old forest class, score and metrics | `OldForestMaps` in the Density Output file | 17.1 |
| Dead biomass pools (litter, fine woody debris, three coarse woody debris classes), litterfall and an optional initial dead biomass map | `DeadBiomassParameters`, `DeadBiomassInitialCommunities`, `DeadBiomassInitialCommunitiesMap` | 2.11, 14 |
| Trees killed by fire, wind and other natural disturbances become snags and dead biomass (harvest and land use do not) | none | 2.11 |
| Mortality output by timestep, ecoregion, species and cause, or by cohort | `MortalityLog` | 17 |
| Diameter classes in the mortality summary | `MortalitySizeClasses` | 17.2 |
| Site relative density map | Density Output | 17 |
| Density Output maps per hectare instead of per cell | `PerHectare` in the Density Output file | 17 |

#### 1.2.3 Performance

- DensitySeeding computes seed rain as one convolution per species and draws establishment
  from a Poisson distribution, instead of a binomial draw per source cell and target cell.
  Species are processed in parallel.
- Self-thinning and FVS-style density mortality allocate deaths in one proportional pass
  instead of killing one tree per random draw.
- Species parameter lookups are cached by species index, and cohort enumerations return views
  of the site's cohort list instead of copies. A 200-year test landscape ran in about half
  the time with identical output.
- Basal area in larger trees and basal area percentiles are computed from one sort per site.
- Dynamic establishment probabilities are updated once per timestep instead of once per site.

### 1.3 Upgrading from v2.0

v3.0 runs on LANDIS-II core v8 and Climate Library v6. Every parameter added to the
Density-Succession file is optional, but three inputs from v2.0 need attention:

- The Density Output input file, which earlier versions never read, must now exist and hold the
  lines in Section 17.1.
- Core v8 no longer carries shade and fire tolerance in the species file. `ShadeTolerance` is a
  required column of `DensitySpeciesParameters`, and `FireTolerance` an optional one (Section 4).
- Climate files for `ClimateConfigFile` must be in the Climate Library v6 format.

Three defaults differ from v2.0 behavior:

1. **`EstablishmentDensityCap` defaults to `GSO3toGSO4`.** Set it to `Off` to keep v2.0
   establishment rules.
2. **`MortalityLog` defaults to `Summary`**, which writes `Density_Mortality_Summary.csv`.
3. **`TotalSeed` is read as a decimal.** Under `DensitySeeding` it is seeds per mature tree
   per year (Section 2.9). Under the other seeding algorithms it is still rounded to the number
   of trees in a new cohort.

The extension assembly is renamed `Landis.Extension.Succession.Density-v3.dll` (both
Density-Succession and Density Output are in it). Install with the v3.0 installer, or re-register
the extension with the updated `Density-Succession.txt` and `Density-Output.txt` so the
extensions database points at the new assembly.

Results will differ from v2.0 even with the cap off, because of the corrections in
Section 1.2.1. The RD correction alone raises site RD by 6% to 16% for typical MaxSDI values.

### 1.4 References

See [Section 18](#18-references) for the full list. Key sources for this extension:

Gingrich, S.F. 1967. Measuring and evaluating stocking and stand density in upland hardwood
forests in the central states. For. Sci. 13(1): 38–53.

Loewenstein, E.F., Johnson, P.S., and Garrett, H.E. 2000. Age and diameter structure of a
managed uneven-aged oak forest. Can. J. For. Res. 30: 1060–1070. doi:10.1139/cjfr-30-7-1060.

Wang, W.J., He, H.S., Fraser, J.S., Thompson, F.R., Shifley, S.R., and Spetich, M.A. 2014.
LANDIS PRO: a landscape model that predicts forest composition and structure changes at
regional scales. Ecography 37(3): 225–229. doi:10.1111/j.1600-0587.2013.00495.x.

Wang, W.J., He, H.S., Spetich, M.A., Shifley, S.R., Thompson III, F.R., Larsen, D.R., Fraser,
J.S., and Yang, J. 2013. A large-scale forest landscape model incorporating multi-scale
processes and utilizing forest inventory data. Ecosphere 4(9): 1–22. doi:10.1890/ES13-00040.1.

### 1.5 Acknowledgments

The FVS diameter growth and mortality methods ported to v3.0 follow the public source of the
Forest Vegetation Simulator (USDA Forest Service). The climate-based establishment calculation
follows NECN Succession (R. Scheller).

---

## 2 Density Succession

### 2.1 Succession

Succession is a non-spatial, site-level process. In LANDIS PRO, it is assumed that detailed,
individual tree information and within-stand processes can be simplified, allowing large scale
questions such as spatial pattern, species distribution, and disturbances to be adequately
addressed. Succession at each site is a competitive process driven by species life history
attributes. These are longevity, age of sexual maturity, shade tolerance class, fire tolerance
class, minimum age of vegetative reproduction (sprouting), sprouting probability, and effective
and maximum seeding distance. In contrast to most gap models, which track individual trees
(Botkin et al. 1972, Shugart 1984, 1998, Pastor and Post 1985, Botkin 1993, Urban et al.
1993), LANDIS tracks species age cohorts. Succession dynamics are simplified and simulated as
birth, growth, and death processes acting on species age cohorts. This approach is similar to
a polygon-based landscape model, LANDSIM (Roberts 1996).

Two key decisions were made in the design of the LANDIS PRO succession and dispersal module:
keeping the age structure and adding the number of trees to each age cohort. Previous versions
of LANDIS and its variants (FINLAND, LANDIS-II, LANDCLIM) track presence and absence of
species age cohorts on each cell. Such information is essential in simulating succession
dynamics, especially age increment and age-related mortality. To stay compatible with those
versions, LANDIS PRO keeps the age cohort information and adds the number of individual trees
in each age cohort on each cell.

With the number of trees and the DBH of each cohort, stand metrics including density, basal
area, dominance, and importance can be determined in both relative and absolute terms. This
design makes it possible to use the stand density index (SDI) to estimate growing space and
to regulate seedling establishment and self-thinning. It improves the realism of succession
dynamics while avoiding excessive memory overhead, by adding one variable (number of trees)
and, from v3.0, a stored diameter to each cohort.

For a given cell, tree death and seedling establishment are controlled by growing space,
because trees of the same and different species compete for finite growing space (Gingrich
1967, Long and Daniel 1990, Shaw 2005). Growing space refers to the area available for
nutrients, water, and light for tree growth (Oliver and Larson 1996). On an open cell, stand
dynamics are characterized by extensive seedling establishment of many species and rapid
growth. As growing space fills, only seedlings of shade tolerant species can establish. Once
crown closure is reached, self-thinning begins, and small, less shade tolerant trees, as well
as old trees near longevity, are outcompeted and die. Canopy gaps are then created,
especially with the death of old canopy trees. These gaps are refilled by lateral growth of
adjacent trees or by new seedlings (Peet and Christensen 1987, Oliver and Larson 1996).
Growing space is therefore the primary factor affecting species composition and stand
structure.

### 2.2 Relative density and growing space occupied

#### 2.2.1 Stand density index

Growing space is estimated with Reineke's stand density index (SDI), from mean diameter and
density (Reineke 1933, Long 1985). It is also a measure of the degree of competition in the
stand (Torres-Rojo and Velázquez-Martínez 2000). For an even-aged stand,

$$SDI = TPA \left(\frac{D_q}{10}\right)^{1.605} \qquad \text{(Equation 1)}$$

where $D_q$ is quadratic mean diameter (inches) and $TPA$ is trees per acre. For uneven-aged
stands, SDI is the sum over individual trees (Equation 2) or diameter classes (Equation 3)
(Stage 1968):

$$SDI = \sum_i \left(\frac{DBH_i}{10}\right)^{1.605} \qquad \text{(Equation 2)}$$

$$SDI = \sum_j TPA_j \left(\frac{DBH_j}{10}\right)^{1.605} \qquad \text{(Equation 3)}$$

Reineke's SDI has been used in mixed stands in a variety of cases (Long and Daniel 1990, Shaw
2000), and has been extended to mixed stands (Westoby 1984, Torres-Rojo and
Velázquez-Martínez 2000). The maximum SDI (MaxSDI), the maximum number of 25.4 cm (10 inch)
trees per hectare, has been estimated for many species (Reineke 1933, Shaw 2005).

#### 2.2.2 Standard trees and relative density

Density Succession converts every cohort into a number of 25.4 cm "standard trees" with
Reineke's exponent, and divides by the species' MaxSDI. The result is the share of the cell's
growing space the cohort occupies. Because MaxSDI differs by species, this puts mixed stands
on a common scale.

The relative density (RD) of cohort $j$ of species $i$ on a cell of area $A$ (m²) is

$$RD_j = \frac{N_j \cdot 10000 / A}{MaxSDI_i} \left(\frac{DBH_j}{25.4}\right)^{1.605} \qquad \text{(Equation 4)}$$

where $N_j$ is the number of trees in the cohort, $DBH_j$ is its diameter (cm), and $MaxSDI_i$
is in trees per hectare at 25.4 cm. Site RD is the sum over all cohorts of species whose
`SpType` is not 3:

$$RD_{site} = \sum_j RD_j \qquad \text{(Equation 5)}$$

Site RD is the quantity earlier guides called growing space occupied (GSO). An RD of 1 means
the cell holds the maximum stocking its species mix allows; values above 1 are possible.

> **v3.0 note.** Before v3.0, `10000 / MaxSDI` in Equation 4 was integer division, so RD was
> understated by up to 16%. See Section 1.2.1.

#### 2.2.3 Growing space thresholds

Four thresholds, GSO1 < GSO2 < GSO3 < GSO4, set by ecoregion and year in the dynamic
ecoregion file (Section 6), divide stand development into five classes:

| Class | Site RD | Stand state | Seedlings that can establish (shade rule) | Mortality |
|---|---|---|---|---|
| 1 | RD < GSO1 | Open | All species (shade tolerance ≥ 1) | Background mortality of the youngest cohorts |
| 2 | GSO1 ≤ RD < GSO2 | Partially occupied | Shade tolerance ≥ 2 | Background mortality of the youngest cohorts |
| 3 | GSO2 ≤ RD ≤ GSO3 | Crown closure | Shade tolerance ≥ 3 | Background mortality of the youngest cohorts |
| 4 | GSO3 < RD ≤ GSO4 | Fully occupied | Shade tolerance ≥ 4 | Background mortality of all cohorts |
| 5 | RD > GSO4 | Self-thinning | Shade tolerance 5 only | Background mortality of all cohorts, then self-thinning to GSO4 |

The "youngest cohorts" are cohorts no older than one succession timestep. The shade rule is
applied by every seeding algorithm (`NoDispersal`, `UniversalDispersal`, `WardSeedDispersal`
and, from v3.0, `DensitySeeding`) and to resprouting and serotiny. It is not applied to planting
(Sections 2.8 and 2.9).

With FVS-style mortality turned on (Section 2.7.3), GSO3 and GSO4 are the lower and upper
density limits of the density-related mortality, and the "Mortality" column above does not
apply.

#### 2.2.4 Site-level stocking

Earlier versions estimated site-level stocking with Gingrich (1967),
$ST = C_1 N + C_2 D + C_3 D^2$, using the `StockingX`, `StockingY` and `StockingZ` parameters.
Those parameters are not read in v2.0 or v3.0; site RD (Equation 5) is the stocking measure.

### 2.3 Order of operations in a succession timestep

On each succession timestep, for every active site:

1. Snags age and fall when dead biomass is off. When it is on, snags and the dead pools have
   already been updated year by year (see below).
2. Site RD is computed from the cohorts at the start of the step.
3. **Diameter growth.** With `DiameterGrowthInputFile`, every cohort's DBH is grown with
   start-of-step sizes and competition (Sections 2.5 and 2.6), then site RD is recomputed.
   Without it, cohorts keep the age-diameter table.
4. **Mortality.** With `MortalityInputFile`, FVS-style mortality runs. Otherwise natural
   mortality runs, and self-thinning runs when RD is above GSO4 (Section 2.7).
5. **Age increment.** Cohorts age by one timestep. Cohorts at or above species longevity, or
   with no trees, are removed.
6. With the establishment density cap on, site RD is recomputed so that establishment sees
   the stand after mortality.
7. The site's annual litterfall is recalculated from the live cohorts. With climate
   establishment, the soil water model runs for each year of the step.

Then reproduction runs for the landscape (by default planting, then serotiny, then resprouting,
then seeding; Sections 2.9 and 2.10), and new cohorts are added at age 1.

With `DeadBiomassParameters`, the dead pools and snags are updated **every year**, not only on
succession timesteps, so that an annual fire extension reads current fuels. The annual update
runs after that year's disturbances and before growth and mortality.

### 2.4 Age increment

As in earlier versions of LANDIS, age increment depends on the timestep. Trees in each cohort
age by one timestep each iteration. For example, with a 2-year timestep, 20-year-old trees in
the 10th cohort become 22 years old after one iteration and move into the 11th cohort.

### 2.5 Diameter increment

Density Succession has two ways to set cohort diameter.

**Age-diameter table (default).** A cohort's DBH is looked up from the ecoregion diameter table
(Section 8) by ecoregion, species and age. When an age is not in the table, the diameter of
the nearest lower tabulated age is used. Tables can be calibrated against observed age-size
relationships (for example, from FIA data) for each species and ecoregion, so basal area,
growing space, biomass and carbon are calculated accurately.

> The Gompertz default growth curves for softwood and hardwood groups described in the v1.0
> guide (selected with `SpType` and `MaxDIA`) are not part of v2.0 or v3.0. Every species needs
> an age-diameter table.

**Dynamic diameter growth (v3.0).** With `DiameterGrowthInputFile`, a cohort's DBH is state: it
is stored on the cohort and grown each timestep from its own size, its competitive position,
and site attributes, so two cohorts of the same age can have different diameters. The model is
an FVS-style large-tree equation for $\ln(DDS)$, the natural log of the change in squared
inside-bark DBH over the growth period, with the crown ratio terms dropped because density
cohorts have no crown state:

$$
\begin{aligned}
\ln(DDS) = {} & b_0 + b_1 \ln D + b_2 D^2 + b_3 \frac{BAL}{\ln(D+1)} + b_4 BAL + b_5 \ln BA + b_6 BA \\
& + b_7 RD + b_8 \frac{D}{D_{max}} + b_9 \ln SI \\
& + b_{10} EL + b_{11} EL^2 + b_{12} SL + b_{13} SL^2 + b_{14} SL \sin(ASP) + b_{15} SL \cos(ASP)
\end{aligned} \qquad \text{(Equation 6)}
$$

| Symbol | Meaning | Units in the equation |
|---|---|---|
| $D$ | Cohort DBH (outside bark) | inches |
| $BAL$ | Basal area of cohorts with a strictly larger DBH on the site | ft²/acre |
| $BA$ | Site basal area | ft²/acre (floored at 1 inside the log) |
| $RD$ | Site relative density (Equation 5) | unitless |
| $D_{max}$ | Largest cohort DBH on the site | same as $D$ |
| $SI$ | Site index from the site index map | the units the coefficients were fitted in (FVS: feet) |
| $EL$ | Elevation | hundreds of feet (map is read in meters) |
| $SL$ | Slope as rise over run, $\tan(\text{slope})$ | proportion (map is read in degrees) |
| $ASP$ | Aspect | radians (map is read in degrees from north) |

$\ln(DDS)$ is floored at −9.21, as in FVS. Cohorts of species with `SpType` 3, empty cohorts,
and cohorts with no diameter do not count toward $BA$, $BAL$ or $D_{max}$.

Species without coefficients, and cohorts smaller than the species' `MinDia`, keep growing
along the age-diameter table, but as an increment added to their own diameter:

$$D_{t+\Delta} = D_t + \max\left(0,\ T(a+\Delta) - T(a)\right) \qquad \text{(Equation 7)}$$

where $T(a)$ is the table diameter at age $a$ and $\Delta$ is the timestep. This keeps the
diameter of a cohort that started at a measured DBH independent of its age. With
`SmallTreeCoefficients` (Section 9.4), the increment of cohorts below `MinDia` is also
multiplied by a function of stand basal area,

$$f_{small} = \left(\frac{\max(BA, BA_{min}) + o}{BA_{ref} + o}\right)^{c} \qquad \text{(Equation 7a)}$$

where $BA$ is site basal area at the start of the step (m²/ha), $BA_{min}$ is
`SmallTreeMinimumBA`, $o$ is `SmallTreeBAOffset`, and $BA_{ref}$ and $c \le 0$ are the species'
`ReferenceBA` and `Exponent`. Small trees then grow faster in open stands and more slowly in
dense ones than the table alone gives.

The species' `MaxDia` (Section 4) caps DBH under dynamic growth. A cohort already above
`MaxDia` keeps its diameter. Diameter never decreases.

Section 2.6 describes how $DDS$ is turned into a diameter for the timestep. Section 9 gives the
input file.

### 2.6 Design: scaling basal area growth

$DDS$ is the change in squared inside-bark diameter, so it is proportional to a tree's
inside-bark basal area increment:

$$\Delta BA_{tree} = \frac{\pi}{4 \cdot 144} DDS = 0.005454 \cdot DDS \ \ \text{ft}^2 \qquad \text{(Equation 8)}$$

Every adjustment to growth in Density Succession is therefore a multiplier on basal area
increment, applied to $DDS$ before it is converted back to a diameter. This keeps growth
additive in basal area (the quantity stand density is built from) and keeps the conversion to
diameter exact.

**Step 1: predict.** Equation 6 gives $\ln(DDS)$ for the period the coefficients were fitted
over (`GrowthPeriod`, usually 10 years for FVS and FIA remeasurement intervals). All
predictors use the site's state at the start of the timestep, as FVS computes all predictors
from start-of-cycle values.

**Step 2: scale.** The basal area increment for the timestep is

$$DDS_{\Delta} = e^{\ln(DDS)} \times M_s \times \frac{\Delta}{P} \times f(RD) \times M_{clim} \qquad \text{(Equation 9)}$$

- $M_s$ is the species `Multiplier`, for calibration (as the FVS `BAIMULT` keyword).
- $\Delta / P$ is the succession timestep over `GrowthPeriod`. Basal area increment is scaled
  linearly with time, as FVS scales its fitted period to the cycle length. A 5-year timestep
  with 10-year coefficients gets half the period's basal area increment, and a 20-year
  timestep twice. Because the predictors are held at start-of-step values, long timesteps
  ignore the slowdown that growth itself causes within the step (rising BA, BAL and RD).
  Timesteps close to `GrowthPeriod` are the most faithful.
- $f(RD)$ is the optional **density taper**. It stands in for the crown ratio terms FVS carries
  and Equation 6 does not: in FVS, crowns recede as stands close and growth slows; here the
  slowdown is tied to site RD instead. With $RD_s$ = `DensityTaperStartRD`,
  $f_{min}$ = `DensityTaperMinimum`, and the ecoregion's GSO4:

$$
f(RD) =
\begin{cases}
1 & RD \le RD_s \\
1 - \dfrac{RD - RD_s}{GSO4 - RD_s}\,(1 - f_{min}) & RD_s < RD < GSO4 \\
f_{min} & RD \ge GSO4
\end{cases} \qquad \text{(Equation 10)}
$$

  The taper is off unless `DensityTaperStartRD` is given. Use it when the fitted equation has
  no density term (or a weak one) and cohorts in closed stands grow too fast. If the equation
  already has an $RD$ or $BA$ term, the taper double-counts density unless the coefficients
  were refitted with it.
- $M_{clim}$ is the optional **climate multiplier**, 1 unless the file has a
  `ClimateCoefficients` table (Section 9.3). For species $s$ and ecoregion $e$,

$$
M_{clim} = \exp\left[c_{1}(CMD_w - CMD_{ref}) + c_{2}\ln\frac{PPT_w}{PPT_{ref}} + c_{3}(TAVE_w - TAVE_{ref})\right] \qquad \text{(Equation 10a)}
$$

  limited to the range `ClimateMultiplierMin` to `ClimateMultiplierMax`. $PPT$ is annual
  precipitation (mm), $TAVE$ mean annual temperature (°C), and $CMD$ the climatic moisture
  deficit (mm), the sum over months of $\max(0, PET - P)$ with Hargreaves PET (Hargreaves and
  Samani 1985). The subscript $w$ is the mean over the years of the growth step (or over
  `ClimateWindowYears`), and $ref$ the mean over `ClimateReferenceYears`. The coefficients act on
  departures from the reference climate because the site terms of Equation 6 already carry the
  average effect of climate at a site.

**Step 3: convert to diameter.** The outside-bark DBH is converted to inside bark with the
bark ratio $k = b_{B0} + b_{B1}/D$ (clamped to 0.5–1), the increment is added in squared
diameter, and the result is converted back:

$$D_{t+\Delta} = \frac{\sqrt{(k D_t)^2 + DDS_{\Delta}}}{k} \qquad \text{(Equation 11)}$$

**Step 4: bound.** The new DBH is at least the old DBH and at most `MaxDia`.

**Why basal area and not diameter.** For a fixed basal area increment, the diameter increment
shrinks as trees grow ($\Delta D \approx DDS/2D$). Scaling $DDS$ instead of $\Delta D$ means a
multiplier (calibration, timestep, density taper) has the same relative effect on stand basal
area for small and large cohorts, which is what the RD-based thresholds respond to. It also
matches how FVS calibrates and multiplies growth, so FVS and FIA coefficients and multipliers
can be used directly.

**Fitting notes.** The Sierra Nevada coefficients distributed with v3.0
(`diameter_growth_parameters.txt`) were fitted to FIA remeasurements (about 10-year
intervals) by ordinary least squares on $\ln(DDS)$. Back-transforming a log-scale prediction
underestimates the mean, so each intercept includes a mean-unbiasing shift: cohort-mean growth
matches observed mean growth, including trees with zero or negative measured increment. The
RD predictor was computed from the same MaxSDI values as the species parameter file, so the
coefficients and the model's RD agree. If you change MaxSDI, refit or re-check the RD
coefficient.

### 2.7 Mortality and self-thinning

There are two mortality models. Without `MortalityInputFile`, the Density Succession model
runs (natural mortality and self-thinning). With it, the FVS-style model replaces both.
Disturbance mortality from other extensions is separate and applies with either model.

#### 2.7.1 Natural (background) mortality

Each cohort's mortality rate for the timestep is a logistic function of site basal area and
cohort DBH:

$$m = \min\left(1,\ \frac{\Delta / 10}{1 + \exp(3.25309 - 0.00072647\,BA + 0.01668809\,D)}\right) \qquad \text{(Equation 12)}$$

where $BA$ is site basal area (ft²/acre) and $D$ is cohort DBH (inches). Expected deaths are
$N \cdot m$; whole trees die, and the fractional tree dies with probability equal to the
fraction. Site basal area is reduced by the dead trees as cohorts are processed.

Below GSO3 (classes 1 to 3), only cohorts no older than one timestep are subject to natural
mortality. Above GSO3, cohorts of all ages are.

Cohorts also die when they reach species longevity (Section 2.3, step 5).

#### 2.7.2 Self-thinning

Self-thinning is the natural process caused by the dynamics between limited growing space and
shade tolerance (Shaw 2005, Zeide 2005). It is typically described by the decrease in tree
density as average tree size increases (Yoda 1963, Reineke 1933, Weller 1987, Monserud et al.
2005). When site RD is still above GSO4 after natural mortality, Density Succession removes
trees until RD returns to GSO4:

$$RD_{remove} = RD_{site} - GSO4 \qquad \text{(Equation 13)}$$

Each cohort's mortality efficiency combines its size rank and its species' shade tolerance:

$$e_j = \min\left(1,\ \max\left(0.01,\ PEFF(p_j) \cdot (1 - s_{k})\right)\right), \quad PEFF(p) = 0.84525 - 0.01074\,p + 2\times10^{-7} p^3 \qquad \text{(Equation 14)}$$

where $p_j$ (0–100) is the cohort's percentile in the site's basal area distribution (the
share of basal area in trees no larger than it) and $s_k$ is 0, 0.1, 0.3, 0.5, 0.7 or 0.9 for
shade tolerance 0 to 5. Small, shade-intolerant cohorts have the highest efficiency.

Trees are removed in one proportional pass: each cohort loses the fraction
$f_j = 1 - (1 - e_j)^{q}$ of its trees, where $q$ is solved by bisection so that the RD removed
equals $RD_{remove}$. Fractional trees die stochastically. If the excess exceeds the site's
total RD, every tree dies.

> **v1.0 note.** The v1.0 guide described thinning down to GSO3 (its Equation 18). Since v2.0,
> self-thinning removes the excess over GSO4.

#### 2.7.3 FVS-style mortality (v3.0)

`MortalityInputFile` turns on a port of the FVS Western Sierra variant's MORTS and VARMRT
routines (Stage's density-related mortality with Keyser's lower and upper SDI limits). It
uses Density Succession's own density terms: the lower limit is the ecoregion's GSO3, the upper
limit its GSO4, both as fractions of the site's maximum SDI, which comes from the species'
MaxSDI values in the same way site RD does.

Each succession step, after diameter growth:

- **Below the GSO3 line** (at the end-of-step QMD), each cohort loses trees at its species'
  background annual rate, $r = 1 / (1 + \exp(B_0 + B_1 D))$ with $D$ in inches, compounded over
  the timestep: $1 - (1 - r)^{\Delta}$.
- **Above it**, trees per acre move along a line in $\ln(TPA)$–$\ln(QMD)$ space from the GSO3
  line toward the GSO4 line, and never above GSO4, as FVS does. The trees to kill are spread
  over cohorts by FVS's mortality efficiency, PEFF of the cohort's basal area percentile times
  the species' `VarAdj` times 0.1, solved in one proportional pass. Background mortality is not
  added on top.

FVS keeps the line's slope and intercept across cycles; Density Succession recomputes them each
step from the site's current trees and start and end QMD. Every species must be listed in the
mortality file.

### 2.8 Design: establishment probability

The establishment probability $P_{est}$ is the chance that one arriving seed (or, for the
non-density seeding algorithms, the species as a whole) establishes on a site in a timestep. It
represents environmental conditions such as light, water, temperature and soil. It is built
from up to three parts:

$$P_{est} = P_{env}(species, site, t) \times C(RD) \qquad \text{(Equation 15)}$$

plus, for every seeding algorithm, the shade-class rule of Section 2.2.3.

#### 2.8.1 Environmental probability, Table method (default)

`EstablishmentMethod Table` (or no `EstablishmentMethod`) reads $P_{env}$ from the dynamic input
file (Section 7) by year, ecoregion and species. Values can change over time to represent
climate change (Mladenoff and He 1999). They can be estimated empirically or from a gap model
(He et al. 1999b). At each succession timestep the model applies every year in the file that
is at or before the current year and has not been applied yet, in order. A year that falls
between timesteps takes effect at the next timestep. Each year overwrites only the rows it
lists; a species and ecoregion pair left out of a later year keeps its earlier value.

#### 2.8.2 Environmental probability, Climate method (v3.0)

`EstablishmentMethod Climate` computes $P_{env}$ each year for each species and site with
Landis.Library.Establishment, following NECN Succession. It needs the climate library
(`ClimateConfigFile`) and an establishment input file (Section 11).

A monthly bucket soil water model runs for every site and year. It tracks snowpack, canopy
interception, bare-soil evaporation, actual evapotranspiration, storm flow and base flow,
from soil depth, field capacity, wilting point and drainage maps, and gives two annual values:
dry days in the growing season and the climatic water deficit (CWD = PET − AET). Standing live
biomass is used for canopy interception. The probability is the minimum of five multipliers
(Liebig's law of the minimum), times a global adjustment:

$$P_{env} = A \times \min\left(m_{GDD},\ m_{dry},\ m_{Jan},\ m_{CWD},\ m_{drain}\right) \qquad \text{(Equation 16)}$$

| Multiplier | Formula | Parameters |
|---|---|---|
| Degree days $m_{GDD}$ | $\max\left(0,\ \dfrac{4 (G - G_{min})(G_{max} - G)}{(G_{max} - G_{min})^2}\right)$ (Botkin et al. 1972) | `GDDMin`, `GDDMax` |
| Dry days $m_{dry}$ | $\sqrt{(X - d)/X}$ with $X$ = `MaxDrought` × growing season length; 0 when $d > X$ or $X = 0$ | `MaxDrought` |
| January temperature $m_{Jan}$ | 0 if mean January temperature < `MinJanTemp`, else 1 | `MinJanTemp` |
| Water deficit $m_{CWD}$ | 1 below `CWDBegin`, falling linearly to 0 at `CWDMax`; off when either is 0 | `CWDBegin`, `CWDMax` |
| Soil drainage $m_{drain}$ | 0 if the site's drainage < `MinSoilDrain`, else 1 | `MinSoilDrain` |

$A$ is `ProbEstablishAdjust`. The probability uses the most recent simulated year of the
timestep. Year 0 runs the soil water model once with spin-up climate before the first step.

#### 2.8.3 Shade-class rule

For every seeding algorithm, and for serotiny and resprouting, a species can establish only
if its shade tolerance is at least the site's density class (Section 2.2.3). Seeding of a
species with shade tolerance 5 is possible in any class; a species with shade tolerance 1
establishes only on open sites (RD < GSO1).

Before v3.0, `DensitySeeding` skipped this rule, so intolerant species could regenerate under
a closed canopy as long as seed arrived. From v3.0 DensitySeeding sets $P_{est}$ to 0 for a
species whose shade tolerance is below the site's class, using the same check
(`Reproduction.SufficientResources`) as the other algorithms. Runs that used DensitySeeding
will show less regeneration of intolerant species on dense sites.

#### 2.8.4 Establishment density cap (v3.0)

`EstablishmentDensityCap GSO3toGSO4` (the default) scales the probability by

$$
C(RD) =
\begin{cases}
1 & RD \le GSO3 \\
\dfrac{GSO4 - RD}{GSO4 - GSO3} & GSO3 < RD < GSO4 \\
0 & RD \ge GSO4
\end{cases} \qquad \text{(Equation 17)}
$$

as FVS limits regeneration near the upper density line, so new seedlings do not push RD past
the self-thinning threshold every step. The cap uses site RD after the step's mortality,
self-thinning and aging. It applies to seeding under every algorithm and to serotiny. It does
not apply to planting or resprouting. `EstablishmentDensityCap Off` gives $C = 1$ and
reproduces v2.0 establishment.

#### 2.8.5 How the probability is used

| Pathway | How $P_{est}$ is used | Trees in the new cohort |
|---|---|---|
| `DensitySeeding` | Shade rule, then per seed: seedlings ~ Poisson(seed rain × $P_{est}$) (Section 2.9). At time 0, $P_{env}$ = 1. | The seedlings drawn |
| `WardSeedDispersal`, `UniversalDispersal`, `NoDispersal` | Once per species and site: a seed source within range (Ward), shade rule, then one uniform draw < $P_{est}$ | `TotalSeed`, rounded |
| Serotiny | Per seed released by fire (Section 2.10) | The seedlings drawn |
| Resprouting | Not used; `VegReprodProb` is used instead | Stems killed |
| Planting | Not used by default. With `PlantingClimateCheck yes`, planting fails where $P_{env}$ = 0 (Section 2.8.6) | The planting density given by the harvest extension |

Serotinous species have $P_{est}$ = 0 for dispersed seed under every algorithm.

#### 2.8.6 Climate check on planting (v3.0)

By default a species is planted wherever a harvest prescription schedules it, whatever the
climate. With `PlantingClimateCheck yes`, it is planted only on sites where its establishment
probability, before the density cap, is above 0:

- Under `EstablishmentMethod Climate`, planting fails where the species is outside its growing
  degree day, January temperature, drought, CWD or soil drainage limits (Section 11). As for seeding,
  the test uses the last simulated year of the timestep, not an average, so one very cold or dry
  year can make a planting fail.
- Under `EstablishmentMethod Table`, planting fails where the probability in `DynamicInputFile`
  is 0.

This is a yes or no test, the same rule as in NECN Succession and Biomass Succession. Where it
passes, the full planting density is planted: a low probability does not reduce it. Species in one
prescription are tested separately. A site where every planted species fails counts as not
planted, so by default serotiny, resprouting and seeding can act there. The check does not affect the
growth or survival of trees after they are planted.

The LANDIS-II log gives the number of sites where each species was planted and where it failed, for
each timestep.

### 2.9 Design: the seeding algorithm

`SeedingAlgorithm DensitySeeding` simulates the number of seeds produced on every cell, their
dispersal across the landscape, and the number of seedlings that establish. It is a revision of
the LANDIS PRO seed dispersal model (Wang et al. 2013), itself modified from He and Mladenoff
(1999a). In v3.0 it was rewritten as a convolution followed by Poisson draws, which is both
faster and statistically equivalent to the per-cell binomial draws it replaces.

#### 2.9.1 Seed production

For each species and cell with at least one mature cohort (age ≥ species maturity), the
expected seed production in a timestep of $\Delta$ years is

$$S = N_{mature} \times TotalSeed \times \Delta \times U, \qquad U \sim \text{Uniform}(0.95, 1.05) \qquad \text{(Equation 18)}$$

where $N_{mature}$ is the number of trees in mature cohorts and `TotalSeed` is seeds per mature
tree per year. $S$ is rounded stochastically (the fractional seed is kept with probability
equal to the fraction), so small rates such as 0.05 seeds per tree per year still give the
right mean. Two legacy variants are kept: for a species with a negative maximum seed distance,
seed production scales with tree size, $S = \sum_j N_j (D_j/25.4)^{1.605} \times TotalSeed \times \Delta$
over all cohorts; for a species with negative `SpType`, $S = TotalSeed \times \Delta$ per cell.

With the optional line `SeedProduction TreeSize`, seed production of a mature tree scales with
its diameter, $S = \sum_j N_j (D_j/25.4)^{1.605} \times TotalSeed \times \Delta \times U$ over
cohorts of age ≥ species maturity, with $D_j$ in cm. `TotalSeed` is then the seeds per year of a
mature tree of 25.4 cm (10 inches) DBH and has to be calibrated for that meaning. The default,
`SeedProduction Trees`, is Equation 18. `TreeSize` needs `DensitySeeding` and stops with an error
if any species is serotinous.

Because `TotalSeed` multiplies straight through to seedlings, it is best read as
*potential* seedlings per mature tree per year: the expected seedlings on a cell at the source
are about $N_{mature} \times TotalSeed \times \Delta \times K_0 \times P_{est}$, where $K_0$ is
the share of seed the kernel keeps on the source cell.

#### 2.9.2 Dispersal kernel

Seed dispersal distance $r$ from a parent tree follows a radially symmetric kernel whose
cumulative distribution is

$$F(r) = P(R \le r) = 1 - e^{-z} \sum_{k=0}^{n-1} \frac{z^k}{k!}, \qquad z = \alpha\, r^{1/n} \qquad \text{(Equation 19)}$$

that is, $z$ follows a gamma (Erlang) distribution with shape $n$. Two species parameters from
the LANDIS-II species file set its shape and scale:

- **Maximum seed distance** (`SeedDispersal_Maximum`, $MaxD$) sets
  $\alpha = a_n / MaxD^{1/n}$, with $a_n$ chosen so that about 99.9% of seed falls within $MaxD$
  ($a_2$ = 9.2334, $a_3$ = 11.2289, $a_4$ = 13.0622, …, $a_{10}$ = 22.6574).
- **Effective seed distance** (`SeedDispersal_Effective`, $EffD$) sets the shape: $n$ is the
  smallest value from 2 to 10 for which more than 94% of seed falls within $EffD$. A larger $n$
  gives a fatter tail.

The probability that a seed from a cell lands in a cell offset by $(i, j)$ is the integral of
the two-dimensional kernel density over that target cell's square, computed by numerical
integration (double-exponential quadrature) for the whole window of
$(2k+1) \times (2k+1)$ cells, $k = \max(1, \text{round}(MaxD / \text{CellLength}))$. Tiny
negative values from integration are set to 0. Seed that would land outside the window is
lost. At initialization, the log reports each species' window size and kernel sum; a sum near 1
means the window keeps nearly all seed.

This replaces the v1.0 description (its Equations 12 to 15), in which seed probability fell as
$e^{-b\,x/MaxD}$ by rings of cells.

#### 2.9.3 Seed rain

The expected number of seeds arriving on cell $c$ is the seed production map convolved with the
species' kernel:

$$\lambda_c = \sum_{s} S_s \, K(c - s) \qquad \text{(Equation 20)}$$

Seeds that would land outside the map, or on inactive cells, are lost. Species are computed in
parallel.

#### 2.9.4 Establishment draw

Each seed independently lands on a cell and, if it lands, establishes with probability
$P_{est}$ (Equation 15). The number of seeds from many sources reaching a cell is a sum of many
binomial draws with small probabilities, which is Poisson with mean $\lambda_c$. Thinning a
Poisson count by $P_{est}$ gives another Poisson count, so the number of seedlings is drawn
directly:

$$N_{seedlings,c} \sim \text{Poisson}(\lambda_c \times P_{est,c}) \qquad \text{(Equation 21)}$$

$P_{est}$ is computed only where seed arrives, and is 0 where the species' shade tolerance is
below the site's density class (Section 2.8.3). Each species draws from its own random number
stream seeded from the model's generator, so results are reproducible regardless of thread
scheduling. When the draw is at least 1, a new cohort of that many trees is added at age 1
(merging with any existing cohort younger than one timestep).

#### 2.9.5 Timing

Seed production, dispersal and establishment draws run once per succession timestep, before
reproduction is applied to sites, while no site is being changed. Seed production uses the
cohorts after the timestep's growth, mortality and aging; $P_{est}$ uses site RD after them
(with the density cap on).

#### 2.9.6 Other seeding algorithms

`WardSeedDispersal`, `UniversalDispersal` and `NoDispersal` are the standard LANDIS-II
algorithms. They decide only whether a species establishes on a site (a seed source within
range for Ward, the shade rule of Section 2.8.3, and one draw against $P_{est}$). The new cohort
then gets `TotalSeed` trees, rounded to a whole number, per cell. `DemographicSeeding` is
available in the succession library but is not calibrated for density cohorts.

### 2.10 Vegetative reproduction and serotiny

**Resprouting.** When a disturbance (fire, wind, harvest, insects or another typed disturbance)
kills trees of a species with `Post.fire_regen` = resprout, the stems killed in cohorts whose
age is between the species' minimum and maximum sprouting age are counted for that site.
During reproduction, the species resprouts if the shade rule allows it and a uniform draw is
below `Vegetative_reprod_prob`. The new cohort gets one tree per killed sprout-age stem
(v3.0). Natural mortality and self-thinning do not trigger resprouting. Counts are cleared after
each succession step.

$$N_{resprout} = N_{killed,\ sprout\ age} \quad \text{if } U < VP \qquad \text{(Equation 22)}$$

**Serotiny (v3.0).** For a species with `Post.fire_regen` = serotiny, a fire on a site releases
the canopy seed bank of the species' mature trees there, both those the fire killed and those
that survived. The seed released is

$$S_{fire} = N_{mature} \times TotalSeed \times \Delta \qquad \text{(Equation 23)}$$

and each seed establishes with the site's establishment probability (with the density cap), so
the seedlings are $S_{fire} \times P_{est}$, rounded stochastically. There is no dispersal from
neighboring sites, and no separate site-level draw. Serotinous species do not establish from
dispersed seed under any seeding algorithm. Planting is unaffected.

**Order.** By default, reproduction on a site follows the LANDIS-II order: if planting occurs,
nothing else does; if serotiny occurs, resprouting and seeding do not; if resprouting occurs,
seeding does not. The optional parameter `EstablishmentSource` (v3.0) sets another order:

```text
EstablishmentSource    planting,resprout:seed
```

Mechanisms (`planting`, `serotiny`, `resprout`, `seed`) are separated by commas and are tried
from left to right. Once any mechanism of one group establishes a cohort, later groups are skipped on
that site. Mechanisms joined by a colon form one group and can all establish in the same
timestep. A mechanism left out of the list keeps its default position, and the log gives a
warning. In the example, a planted site gets no other regeneration, and on other sites
resprouts and seedlings can establish together; `serotiny` was left out, so it is tried after
planting and blocks the last group.

### 2.11 Snags and dead biomass

Trees killed by natural mortality, self-thinning, FVS-style mortality, and by fire, wind and
other natural disturbances become snag cohorts (by snag species, age and diameter class) and
add to the dead biomass pools. Trees removed by harvest (`disturbance:harvest`) and land use
(`disturbance:land use`) do not make snags. Trees smaller than `MinimumSnagDBH`, non-woody
species, and species with `SnagType` < 1 go straight to the dead pools.

**Dead pools.** With `DeadBiomassParameters`, each site carries litter, fine woody debris (FWD),
and three coarse woody debris (CWD) pools in g/m², split by the diameter limits in
`CWDMinimumDiameters`. Dead tree biomass is split into foliage, stem wood, bark, and branches and
tops with the component ratio equations (Jenkins et al. 2003). Each pool $X$ decays every year at
its own rate $k$,

$$X_{t+1} = X_t e^{-k} + L \frac{1 - e^{-k}}{k} \qquad \text{(Equation 23a)}$$

where $L$ is annual litterfall, which applies to the litter pool only when `LeafLongevity` is
given. Litterfall is the foliage biomass of live cohorts divided by leaf longevity. It is
recalculated after each succession step and held constant between steps. Without
`DeadBiomassParameters`, the pools stay at zero, snags carry no biomass, and snags are updated
once per succession timestep.

**Snag fall.** The probability that a snag falls is set in the snag library, not in an input
file. It depends on the snag's age, its diameter class, and the **position** of its snag species
in the snag species file:

| Position | Curve | Source |
|---|---|---|
| 1 | Pine | Polynomial fall probability per timestep by diameter class, built into the library. Age is capped at 40 years in the equation. |
| 2 | Fir | As above |
| 3 | Cedar | As above |
| 4 | Hardwood | Linear fall rate of the FVS Fire and Fuels Extension, Western Sierra variant: $1 - r \cdot age$ still stand, with $r = 1.545 \max(0.01,\ 0.064311 - 0.001679\,DBH_{in})$. All snags are down by 50 years. |

Per-timestep probabilities $p$ are converted to annual ones, $1 - (1-p)^{1/\Delta}$, for the annual
update. The number of snags that fall is rounded stochastically. Stem wood of fallen snags
moves to the CWD pool of its diameter class, and branches and tops to FWD.

**Consumption by fire (v3.0).** With a `FireReductions` table (Section 14.5) and a fire extension
that provides fire severity (`Fire.Severity`), each burned site loses the listed fractions of
its litter, FWD, CWD and standing snag wood, and of the foliage of trees the fire kills. This is
done once per burned site and year, before the killed trees are added to the pools. Snags that
lose wood remain standing. The mass consumed is passed to other extensions as
`Succession.FlamingConsumption` (litter, FWD and killed foliage) and
`Succession.SmolderConsumption` (CWD and snags). Severities without a row consume nothing.

### 2.12 Aboveground biomass

Aboveground biomass of a cohort is computed from its DBH with the equations of Jenkins et al.
(2004):

$$B = N \times \exp(V_0 + V_1 \ln DBH) \qquad \text{(Equation 24)}$$

with $V_0$ and $V_1$ from the row of the biomass coefficients file (Section 12) given by the
species' `BiomassClass`. Trees smaller than `minimum_DBH_for_calculating_biomass` have no
biomass. Biomass is reported to other extensions through the biomass cohort interface.

---

## 3 Input file: Density-Succession

The main input file is a two-column table of parameter names and values. Parameter names are
case-insensitive. Text after `<<` or `>>` is a comment.

### 3.1 Example file

```text
LandisData  "Density-Succession"

Density-Succession          Value

Timestep                    10
StartYear                   2022
SeedingAlgorithm            DensitySeeding

InitialCommunities          initial_communities.txt
InitialCommunitiesMap       initial_communities.tif

DensitySpeciesParameters    density_speciesparameters.txt
EcoregionParameters         EcoregionParameters_density.txt
DynamicEcoregionFile        DynamicEcoregionInput.txt
DynamicInputFile            establishment_probability.txt
DiameterInputFile           Ecoregion_diameter_table.txt
BiomassVariableFile         BioMassCoef.txt

SnagInputFile               Snag_parameters.txt
SnagInitialCommunities      Snag_initial_community.txt
SnagInitialCommunitiesMap   initial_communities.tif

>> Optional (v3.0)
DiameterGrowthInputFile     diameter_growth_parameters.txt
MortalityInputFile          mortality_parameters.txt
EstablishmentMethod         Climate
EstablishmentInputFile      establishment_parameters.txt
ClimateConfigFile           climate-generator.txt
EstablishmentDensityCap     GSO3toGSO4
EstablishmentSource         planting,serotiny,resprout,seed
PlantingClimateCheck        yes
MortalityLog                Summary
DeadBiomassParameters       dead_biomass_parameters.txt
DeadBiomassInitialCommunities     dead_biomass_communities.txt
DeadBiomassInitialCommunitiesMap  dead_biomass_communities.tif
```

### 3.2 Parameters

| Parameter | Required | Value | Description |
|---|---|---|---|
| `LandisData` | yes | `"Density-Succession"` | |
| `Timestep` | yes | integer > 0, years | Succession timestep. Cohort ages are binned to multiples of it. 1 to 10 is recommended; with dynamic diameter growth, a value near `GrowthPeriod` is best (Section 2.6). |
| `StartYear` | yes | integer | Calendar year of time 0, used for climate dates. |
| `SeedingAlgorithm` | yes | `DensitySeeding`, `WardSeedDispersal`, `UniversalDispersal`, `NoDispersal` | Section 2.9. |
| `InitialCommunities` | yes | file | Section 13. |
| `InitialCommunitiesMap` | yes | raster | Map codes of initial communities. |
| `DensitySpeciesParameters` | yes | file | Section 4. |
| `EcoregionParameters` | yes | file | Section 5. |
| `DynamicEcoregionFile` | yes | file | Growing space thresholds GSO1–GSO4 by year and ecoregion. Section 6. |
| `DynamicInputFile` | yes | file | Establishment probabilities by year, ecoregion and species (Table method). Required under the Climate method too, but its probabilities are then ignored. Section 7. |
| `DiameterInputFile` | yes | file | Age-diameter table. Section 8. Needed with dynamic growth too, for initial cohorts without a DBH, small cohorts and species without coefficients. |
| `BiomassVariableFile` | yes | file | Section 12. |
| `SnagInputFile` | yes | file | Snag species. Section 14. |
| `SnagInitialCommunities` | yes | file | Section 14. |
| `SnagInitialCommunitiesMap` | yes | raster | Map codes of initial snag communities (may be the initial communities map). |
| `DiameterGrowthInputFile` | no | file | **v3.0.** Turns on dynamic diameter growth. Section 9. |
| `MortalityInputFile` | no | file | **v3.0.** Turns on FVS-style mortality, which replaces natural mortality and self-thinning. Section 10. |
| `SeedProduction` | no | `Trees` or `TreeSize` | **v3.0.** Default `Trees`. `TreeSize` makes seed production under `DensitySeeding` scale with tree diameter. Section 2.9.1. |
| `SeedlingInputFile` | no | file | **v3.0.** Turns on seedling cohorts. Needs `DiameterGrowthInputFile`. Section 10.4. |
| `EstablishmentMethod` | no | `Table` (default) or `Climate` | **v3.0.** Section 2.8. `Climate` needs `EstablishmentInputFile` and `ClimateConfigFile`. |
| `EstablishmentInputFile` | with `Climate` | file | **v3.0.** Section 11. |
| `ClimateConfigFile` | no | file | LANDIS-II climate library configuration. Needed by `EstablishmentMethod Climate`. Without it, the climate files named in the ecoregion parameters are used. |
| `EstablishmentDensityCap` | no | `GSO3toGSO4` (default) or `Off` | **v3.0.** Section 2.8.4. |
| `EstablishmentSource` | no | list | **v3.0.** Order of `planting`, `serotiny`, `resprout` and `seed`. Commas separate groups that block later ones; colons join mechanisms that can act together. Default `planting,serotiny,resprout,seed`. Section 2.10. |
| `PlantingClimateCheck` | no | `yes` or `no` (default) | **v3.0.** `yes` plants a species only where its establishment probability is above 0. Section 2.8.6. |
| `MortalityLog` | no | `Summary` (default), `Cohort` or `None` | **v3.0.** Section 17. |
| `MortalitySizeClasses` | no | `yes` or `no` (default) | **v3.0.** Splits the mortality summary by diameter class. Section 17.2. |
| `DeadBiomassParameters` | no | file | **v3.0.** Turns on litter, FWD and CWD pools. Section 14. |
| `DeadBiomassInitialCommunities` | no | file | **v3.0.** Starting dead pools by map code. Give with the map and `DeadBiomassParameters`. |
| `DeadBiomassInitialCommunitiesMap` | no | raster | **v3.0.** |
| `DisturbanceReductions` | no | file | Fractions of dead wood and litter removed by `fire`, `wind`, `bda` and `harvest` (PnET-Succession format). |

The names `PNEToutputsites`, `PnETGenericParameters` and `MapCoordinates`, inherited from
PnET-Succession, are accepted but have no effect. Parameters from the v1.0 file (`LandtypeParameters`, `Environment_change`, `LandtypeGrowthRate`,
`RandomSeedForLandisPro`, `OutPutOptionFile`, `OutPutDirectory`, `HarvestTimestep`,
`FireTimestep`, `StockingX/Y/Z`) are not used. The random number seed is the scenario's
`RandomNumberSeed`; outputs come from the Density Output extension (Section 17).

---

## 4 Input file: Density Species Parameters

### 4.1 Example file

```text
LandisData  DensitySpeciesParameters

DensitySpeciesParameters  SpType  BiomassClass  MaxDia  MaxSDI  TotalSeed  CarbonCoef  SnagType  ShadeTolerance  FireTolerance
AbieConc    1   15   110   1976   10     0.5   2   4   3
AbieMagn    1   15   143   2470   10     0.5   2   4   4
CaloDecu    1   12   139   1423   10     0.5   3   3   5
PinuJeff    1   17   126    902   0.25   0.5   1   2   5
PinuLamb    1   17   150   1386   10     0.5   1   3   5
PopuTrem    0    1    45   1388   10     0.5   4   1   2
QuerKell    0   11    93   1003   2.5    0.5   4   3   2
```

Every species in the LANDIS-II species file needs a row.

### 4.2 Parameters

| Column | Type | Description |
|---|---|---|
| (name) | text | Species name, as in the species file. |
| `SpType` | integer | Species type. 0 = hardwood, 1 = conifer. 3 = not counted in site RD, diameter growth competition or FVS mortality (for example shrubs). A negative value marks a legacy LANDIS PRO special type: seed production is fixed per cell, and natural mortality adds trees to the cohort rather than removing them. |
| `BiomassClass` | integer ≥ 1 | Row of the biomass coefficients file (Section 12) used for this species. Called SpType2 in v1.0. |
| `MaxDia` | real, cm | Maximum DBH. Caps diameter under dynamic growth (Section 2.5). Use a large value (for example 9999) for no cap. Not used with the age-diameter table. |
| `MaxSDI` | integer | Maximum stand density index in metric units: trees per hectare at 25.4 cm DBH (Section 2.2.2). |
| `TotalSeed` | real ≥ 0 | **Decimal from v3.0.** Under `DensitySeeding` and for serotiny: seeds per mature tree per year (Sections 2.9.1, 2.10). Under the other seeding algorithms: trees per cell in a new seedling cohort (rounded). |
| `CarbonCoef` | real | Fraction of aboveground biomass that is carbon. |
| `SnagType` | integer | Snag species index (row of the snag species file, from 1) that dead trees of this species become. Less than 1: no snags. The position also selects the fall curve (Section 2.11). |
| `ShadeTolerance` | integer, 1–5 | **Required.** 1 = intolerant, 5 = very tolerant. Used by the shade-class rule (Section 2.8.3) and self-thinning (Equation 14). |
| `FireTolerance` | integer | Optional. Stored with the species for other extensions; succession does not use it. |

---

## 5 Input file: Ecoregion Parameters

### 5.1 Example file

```text
LandisData  EcoregionParameters

EcoregionParameters  ClimateFileName  Latitude
eco13aa   Climate.txt   38
eco13ab   Climate.txt   38
eco5a     Climate.txt   38
```

### 5.2 Parameters

| Column | Description |
|---|---|
| (name) | Ecoregion name, as in the LANDIS-II ecoregions file. Every ecoregion needs a row. |
| `ClimateFileName` | Monthly climate file for the ecoregion (Section 15). Used when `ClimateConfigFile` is not given. |
| `Latitude` | Latitude (degrees) of the ecoregion. |

---

## 6 Input file: Dynamic Ecoregion (growing space thresholds)

### 6.1 Example file

```text
LandisData  "Dynamic Ecoregion Input Data"

>> Year  Ecoregion  GSO1   GSO2   GSO3   GSO4
   0     empty      0.0    0.0    0.0    0.0
   0     eco13aa    0.35   0.55   0.65   1.0
   0     eco13ab    0.35   0.55   0.65   1.0
   50    eco13aa    0.35   0.55   0.70   1.05
   50    eco13ab    0.35   0.55   0.70   1.05
```

### 6.2 Parameters

| Column | Description |
|---|---|
| `Year` | Simulation year the thresholds take effect. Year 0 is required, and every active ecoregion must be listed in it (the model stops with an error otherwise). At each succession timestep, every listed year at or before the current year that has not been applied yet is applied in order, so a year that is not a multiple of `Timestep` takes effect at the next timestep (the log notes this). A later year changes only the ecoregions it lists; an ecoregion left out keeps its earlier thresholds. |
| `Ecoregion` | Ecoregion name. |
| `GSO1`, `GSO2`, `GSO3`, `GSO4` | Site RD thresholds for the five density classes (Section 2.2.3), in increasing order. GSO3 and GSO4 also bound the establishment density cap (Section 2.8.4), the diameter growth density taper (Section 2.6) and FVS-style density mortality (Section 2.7.3). GSO4 is the self-thinning threshold. |

This file replaces the v1.0 landtype parameters (minimum years for shade tolerance 5
establishment, three GSO lines and a maximum GSO, and a separate ecoregion map schedule).

---

## 7 Input file: Dynamic Input (establishment probabilities)

Used by `EstablishmentMethod Table`.

### 7.1 Example file

```text
LandisData  "Dynamic Input Data"

>> Year  Landtype  Species   ProbEst
   0     eco13aa   AbieConc  0.50
   0     eco13aa   AbieMagn  0.50
   0     eco13aa   PinuJeff  0.35
   0     eco13ab   AbieConc  0.20
   50    eco13aa   AbieConc  0.40
```

### 7.2 Parameters

| Column | Description |
|---|---|
| `Year` | Year the probabilities take effect. Year 0 is required (the model stops with an error otherwise). A species and ecoregion pair missing from year 0 has probability 0, and the log gives one warning with the count of missing pairs. At each succession timestep, every listed year at or before the current year that has not been applied yet is applied in order, so a year that is not a multiple of `Timestep` takes effect at the next timestep (the log notes this). A later year changes only the pairs it lists; a pair left out keeps its earlier value. |
| `Landtype` | Ecoregion name. |
| `Species` | Species name. |
| `ProbEst` | Environmental establishment probability $P_{env}$, 0 to 1 (Section 2.8.1). |

---

## 8 Input file: Ecoregion Diameter Table

### 8.1 Example file

```text
LandisData  EcoregionDiameterTable

>> Ecoregion  Species   Age  Diameter
   eco13aa    AbieConc  1    2.54
   eco13aa    AbieConc  10   8.40
   eco13aa    AbieConc  20   15.10
   eco13aa    AbieConc  30   21.30
   eco13aa    PinuJeff  1    2.54
   eco13aa    PinuJeff  10   7.90
```

### 8.2 Parameters

| Column | Description |
|---|---|
| `Ecoregion` | Ecoregion name. |
| `Species` | Species name. |
| `Age` | Cohort age (years). Ages need not be consecutive; a missing age uses the nearest lower tabulated age. Include every timestep multiple to longevity for accurate lookups. |
| `Diameter` | DBH at that age (cm). |

This table replaces the v1.0 `LandtypeGrowthRate` file (one line of diameters per species and
landtype). With dynamic growth, it still sets the starting DBH of cohorts without a measured
DBH, and the increment of small cohorts and species without coefficients (Equation 7).

---

## 9 Input file: Diameter Growth Parameters

Turns on dynamic diameter growth (Sections 2.5 and 2.6). New in v3.0.

### 9.1 Example file

This example is the Sierra Nevada file distributed with v3.0 (first species shown). The
coefficients were fitted to FIA remeasurements; see the comments in the file.

```text
LandisData  "Diameter Growth Parameters"

>> ln(DDS) = Intercept + LnDbh*ln(D) + DbhSq*D^2 + BalLnDbh*BAL/ln(D+1) + Bal*BAL
>>         + LnBA*ln(BA) + BA*BA + RD*RD + RelDbh*(D/Dmax) + LnSI*ln(SI)
>>         + Elev*EL + ElevSq*EL^2 + Slope*SL + SlopeSq*SL^2
>>         + SlopeSinAsp*SL*sin(ASP) + SlopeCosAsp*SL*cos(ASP)

GrowthPeriod    10                         >> years
ElevationMap    elevation_m_landis.tif     >> meters
SiteIndexMap    site_index_ft_landis.tif   >> feet, base age 50 (FIA SICOND_FVS)
SlopeMap        slope_deg_landis.tif       >> degrees
AspectMap       aspect_deg_landis.tif      >> degrees from north
>> DensityTaperStartRD  0.55               >> optional
>> DensityTaperMinimum  0.3                >> optional

SpeciesCoefficients
>> Species Intercept LnDbh   DbhSq         BalLnDbh     Bal LnBA      BA RD        RelDbh LnSI     Elev       ElevSq Slope     SlopeSq SlopeSinAsp SlopeCosAsp BarkB0 BarkB1  MinDia Multiplier
AbieConc  -0.714683  1.33432 -0.000577564  -0.00462801  0   -0.128665 0  0         0      0.459699 0          0      0         0       0           -0.414571   0.8911 -0.1593 2.54   1
AbieMagn  -1.0344    1.02146 -0.000372328  -0.00532287  0   0         0  0         0      0.412361 0.00736346 0      0         0       0           -0.443534   0.8911 -0.1593 2.54   1
CaloDecu  -2.26457   1.06482 -0.000233155  -0.00476187  0   0         0  -0.608252 0      0.702037 0.0091512  0      -0.308099 0       0           0           0.8374 -0.0549 2.54   1
PinuJeff  -1.69904   0.85282 -0.000422282  -0.0121258   0   0         0  -0.431621 0      0.96626  0          0      -0.831504 0       -0.293081   -0.296369   0.8967 -0.4448 2.54   1
```

### 9.2 Parameters

| Parameter | Required | Description |
|---|---|---|
| `LandisData` | yes | `"Diameter Growth Parameters"` |
| `GrowthPeriod` | yes | Years over which the coefficients predict DDS (FVS and FIA: usually 10). DDS is scaled by `Timestep / GrowthPeriod`. |
| `ElevationMap` | yes | Elevation (m), −500 to 9000. Converted to hundreds of feet. |
| `SiteIndexMap` | yes | Site index, > 0 on every active cell, in the units and base age the `LnSI` coefficient was fitted with. |
| `SlopeMap`, `AspectMap` | no | Slope (degrees, 0–90) and aspect (degrees from north, 0–360). Give both or neither. When `EstablishmentMethod` is `Climate` and the establishment file has slope and aspect maps, those are used instead. Without any, the slope and aspect terms are 0 and the log gives a warning. Slope is capped at 89° in the calculation. |
| `DensityTaperStartRD` | no | Site RD where the DDS multiplier starts to fall below 1. Off when absent (Equation 10). |
| `DensityTaperMinimum` | no | DDS multiplier at and above GSO4, 0 to 1. Default 0.3. |
| `SpeciesCoefficients` | yes | Starts the table. One row per species, 20 values after the name. Species not listed keep the age-diameter table. |

Coefficient columns (Equation 6 and Section 2.6):

| Column | Term |
|---|---|
| `Intercept` | $b_0$ |
| `LnDbh` | $\ln D$ |
| `DbhSq` | $D^2$ |
| `BalLnDbh` | $BAL / \ln(D+1)$ |
| `Bal` | $BAL$ |
| `LnBA` | $\ln BA$ |
| `BA` | $BA$ |
| `RD` | site RD |
| `RelDbh` | $D / D_{max}$ |
| `LnSI` | $\ln SI$ |
| `Elev`, `ElevSq` | $EL$, $EL^2$ |
| `Slope`, `SlopeSq` | $SL$, $SL^2$ |
| `SlopeSinAsp`, `SlopeCosAsp` | $SL \sin(ASP)$, $SL \cos(ASP)$ |
| `BarkB0`, `BarkB1` | Bark ratio $k = B0 + B1/D$ ($D$ in inches). `BarkB0` > 0. |
| `MinDia` | DBH (cm) below which a cohort follows the age-diameter table increment. ≥ 0. |
| `Multiplier` | DDS multiplier, ≥ 0 (1 = no change). |

Map paths are resolved from the scenario folder first, then from the folder of this file.
`SpeciesCoefficients`, `ClimateCoefficients` and `SmallTreeCoefficients` may be given in any order,
and single-value settings may come before or between the tables.

### 9.3 Climate multiplier (v3.0, optional)

```text
ClimateReferenceYears  1991 2020
ClimateWindowYears     0        >> optional; 0 (default) = the years of the growth step
ClimateMultiplierMin   0.2      >> optional
ClimateMultiplierMax   3.0      >> optional
ClimateCoefficients
>> Species   CMD   LnPPT   TAVE
   AbieConc  0     0.303   0
   PinuJeff  0     0.573   0
```

| Parameter | Default | Description |
|---|---|---|
| `ClimateReferenceYears` | required with the table | First and last calendar year of the reference climate. The climate data must cover them. |
| `ClimateWindowYears` | 0 | Years averaged for the current climate. 0 uses the years of the growth step. |
| `ClimateMultiplierMin`, `ClimateMultiplierMax` | 0.2, 3.0 | Limits of the multiplier. |
| `ClimateCoefficients` | off | One row per species: coefficients of $CMD$ (per mm), $\ln(PPT)$ and $TAVE$ (per °C) in Equation 10a. Species not listed have a multiplier of 1. |

The coefficients must have been fitted to departures from the same kind of reference climate. The
multiplier of each step, ecoregion and species is written to `Density_climate_growth_log.csv`.

### 9.4 Growth of small trees and stand basal area (v3.0, optional)

```text
SmallTreeBAOffset      5
SmallTreeMinimumBA     2.5
SmallTreeCoefficients
>> Species   Exponent  ReferenceBA
   AbieConc  -0.867    37.2
   AbieMagn  -0.867    44.7
```

| Parameter | Default | Description |
|---|---|---|
| `SmallTreeBAOffset` | 5 | $o$ in Equation 7a, m²/ha. |
| `SmallTreeMinimumBA` | 0 | $BA_{min}$, m²/ha. Growth does not rise further below it. |
| `SmallTreeCoefficients` | off | One row per species: `Exponent` ($c$, 0 or negative) and `ReferenceBA` (m²/ha, 0 or more), the basal area at which the multiplier is 1. Species not listed follow the table unchanged. |

This table has no effect when seedling cohorts are on (Section 10.4) and `MinDia` is 2.54 cm,
because no cohort is then below `MinDia`.

---

## 10 Input file: Mortality Parameters

Turns on FVS-style mortality (Section 2.7.3). New in v3.0.

### 10.1 Example file

The values below are illustrative. Take $B_0$, $B_1$ and `VarAdj` from the FVS variant for your
region (its MORTS and VARMRT routines), or fit them.

```text
LandisData  "Mortality Parameters"

>> Background annual rate = 1 / (1 + exp(B0 + B1 * DBH_in))
>> VarAdj: species weight in density-related mortality (FVS VARADJ)
>> Species   B0     B1      VarAdj
   AbieConc  5.17   0.0081  0.50
   AbieMagn  5.17   0.0081  0.45
   CaloDecu  5.17   0.0081  0.40
   PinuJeff  5.59   0.0081  0.70
   PinuLamb  5.59   0.0081  0.65
   PopuTrem  4.80   0.0081  0.90
   QuerKell  5.00   0.0081  0.60
```

### 10.2 Parameters

| Column | Description |
|---|---|
| `Species` | Species name. **Every species must be listed.** |
| `B0`, `B1` | Background annual mortality $1/(1 + \exp(B_0 + B_1 D))$, $D$ in inches. |
| `VarAdj` | ≥ 0. Weight of the species in density-related mortality: higher values lose more trees above GSO3. |

### 10.3 Optional settings

These are off unless given.

| Setting | Description |
|---|---|
| `SeedlingRate` | Fifth column of the species table, for all species or none. Annual mortality (0 to 1) of trees below 1 inch DBH. With it, those trees neither cause nor share density mortality. |
| `BackgroundInDenseStands` | `yes` or `no` (default). With `yes`, cohorts above the GSO3 line lose at least their background mortality. |
| `DensityMortalityUpperLimit` | 1 or more (default 1). Upper line of density mortality as a multiple of GSO4, for mortality only. Other uses of GSO4 do not change. |
| `DroughtMortality` | `yes` or `no` (default). With `yes`, background mortality changes with moisture deficit, as described below. |
| `SmallTreeScale` | Above 0, inches. How fast the extra small-tree mortality fades with DBH. |
| `SmallTreeDensityExponent` | 0 or more. Power of site RD in the small-tree hazard. |
| `SmallTreeCoefficients` | Starts an optional table of `Species Rate`: extra mortality of small trees, as described below. Species not listed have none. Needs the two settings above and `BackgroundInDenseStands yes`. |

With `SmallTreeCoefficients`, trees of 1 inch DBH and larger have an extra annual hazard on top of the background rate:

`Rate * min(RD, 1.5)^SmallTreeDensityExponent * exp(-(DBH - 1) / SmallTreeScale)`

DBH (inches) and site RD (trees of 1 inch and larger) are those at the start of the step, before growth. The drought multiplier
does not act on this term. A cohort still loses the larger of its density share and its background plus small-tree mortality.
Put these lines after the species rows and before `DroughtCoefficients`. Fit `B0`, `B1` and `Rate` together: adding `Rate` to
existing background rates counts small-tree deaths twice.

```
SmallTreeScale            1.8
SmallTreeDensityExponent  1.5
SmallTreeCoefficients
AbieConc  0.0377
```

With `DroughtMortality yes`, each year's background hazard is multiplied by
$\exp(Effect \cdot (z - Baseline))$. $z$ is the ecoregion's climatic moisture deficit (monthly
Hargreaves PET minus precipitation, summed where positive), averaged over the `DroughtLagYears`
years before that year, in standard deviations from its mean over `DroughtReferenceYears`. $z$ is
held between `DroughtDeficitMin` and `DroughtDeficitMax`; set these to the range in the data the
effect was fitted to. The climate data must cover the reference years.

```text
DroughtMortality       yes
DroughtReferenceYears  1991 2020
DroughtLagYears        3
DroughtDeficitMin      -1.20
DroughtDeficitMax      1.41
DroughtCoefficients              >> last in the file; species not listed are not affected
>> Species  Effect  Baseline
AbieConc    0.457   0.178
```

The multipliers of each step are written to `Density_drought_mortality_log.csv`.

### 10.4 Seedling cohorts (v3.0, optional)

`SeedlingInputFile` turns on seedling cohorts. Trees below 1 inch (2.54 cm) DBH are then held as a
number of trees per species and cell. They have no DBH, age, biomass, basal area or relative
density. Each step some are recruited as a new cohort of saplings, and the rest survive as seedlings
or die. Without the parameter nothing changes.

There are three stages. **New** seedlings came from seed or serotiny in the last step.
**Established** seedlings are the ones a forest inventory counts; resprouts and the initial
communities' trees below 2.54 cm start here. **Planted** seedlings have their own survival and
recruitment for one step. In each step, from the basal area (BA, m²/ha) at its start:

- recruitment share of established seedlings over `PeriodYears` =
  Recruitment × ((max(BA, MinimumBA) + BAOffset) / (ReferenceBA + BAOffset))^Exponent;
- `Survival` of the established seedlings that are not recruited stay;
- new seedlings: a share `NewRecruitment` of the established rate is recruited, then `NewSurvival`
  of the rest become established;
- planted seedlings: `PlantedSurvival` live, and `PlantedRecruitment` of those are recruited in the
  open, less with more basal area. The rest become established.

Recruits start at `RecruitDBH`, grow for `RecruitGrowthFraction` of the step with the diameter growth
equation, and join the site after the step's mortality. At year 0 a site also gets the number of new
seedlings that would keep its established ones steady.

Fire kills each species' seedlings as it would a cohort of `SeedlingFireDBH`. Harvest removes
`SeedlingHarvestLoss` × the share of the basal area it cut. Wind and insects leave seedlings alone.
Seedlings are not in the tree number, basal area and biomass outputs, and small-tree growth
coefficients and `SeedlingRate` no longer matter because no cohort is below 1 inch.

| Parameter | Default | Meaning |
|---|---|---|
| `PeriodYears` | required | Years the shares below cover |
| `RecruitDBH` | 2.54 | cm; at least 2.54 |
| `RecruitGrowthFraction` | 0.5 | 0 to 1 |
| `BAOffset`, `MinimumBA`, `ReferenceBA` | 5, 2.5, 20 | m²/ha |
| `NewRecruitment` | 0 | 0 to 1 |
| `SeedlingFireDBH` | 0.25 | cm |
| `SeedlingHarvestLoss` | 1 | 0 to 1 |
| `SpeciesParameters` | required | Last in the file, one row per species: Species, Recruitment, Exponent (0 or negative), Survival, NewSurvival, PlantedSurvival, PlantedRecruitment, RecruitAge (age given to a new sapling cohort) |

`Density_Seedling_Log.csv` lists, by ecoregion and species, the seedlings in each stage and those
recruited, dead and killed by disturbances since the last row (trees, not per hectare).

---

## 11 Input file: Establishment Parameters

Used by `EstablishmentMethod Climate` (Section 2.8.2). New in v3.0.

### 11.1 Example file

The species values are illustrative. Calibrate them for your species.

```text
LandisData  "Establishment Parameters"

ProbEstablishAdjust     1.0     >> multiplies the final establishment probability
WaterLossFactor1        1.0     >> optional, scales canopy interception (default 1.0)
WaterLossFactor2        1.0     >> optional, scales bare-soil evaporation (default 1.0)

SoilDepthMap            soil_depth.img          >> cm
SoilFieldCapacityMap    field_capacity.img      >> volumetric fraction (0-1)
SoilWiltingPointMap     wilting_point.img       >> volumetric fraction (0-1), < field capacity
SoilDrainMap            soil_drain.img          >> 0 (poorly drained) - 1 (well drained)
StormFlowFractionMap    storm_flow.img          >> 0-1
BaseFlowFractionMap     base_flow.img           >> 0-1
SlopeMap                slope_deg_landis.tif    >> optional, degrees (give with AspectMap)
AspectMap               aspect_deg_landis.tif   >> optional, degrees from north

SpeciesParameters
>> Species   GDDMin  GDDMax  MinJanTemp  MaxDrought  MinSoilDrain  CWDBegin  CWDMax
   AbieConc  600     3200    -12         0.25        0             0         0
   PinuJeff  500     3600    -15         0.40        0             25        60
   QuerKell  900     4500    -8          0.45        0             30        70
```

### 11.2 Parameters

| Parameter | Description |
|---|---|
| `ProbEstablishAdjust` | $A$ in Equation 16. |
| `WaterLossFactor1`, `WaterLossFactor2` | Optional scaling of canopy interception and bare-soil evaporation (as NECN). Default 1. |
| `SoilDepthMap` … `BaseFlowFractionMap` | Soil maps for the soil water model. Relative paths are resolved from the scenario folder, then from this file's folder. |
| `SlopeMap`, `AspectMap` | Optional. Also used by dynamic diameter growth when given. |
| `GDDMin`, `GDDMax` | Growing degree day limits of the species. |
| `MinJanTemp` | Minimum mean January temperature (°C). |
| `MaxDrought` | Fraction of the growing season that may be dry days. |
| `MinSoilDrain` | Optional. Minimum soil drainage (0–1). Default 0. |
| `CWDBegin`, `CWDMax` | Optional. Climatic water deficit (cm) where the multiplier starts to fall and reaches 0. The limit is off when either is 0. |

---

## 12 Input file: Biomass Coefficients

### 12.1 Example file

```text
LandisData  BiomassCoefficients

Number_of_species_class               19
minimum_DBH_for_calculating_biomass   2.54

>> V0       V1        Type of species
   -2.2094  2.3867    >> 01-Aspen
   -2.2094  2.3867    >> 02-alder
   -2.2094  2.3867    >> 03-cottonwood
   -2.2094  2.3867    >> 04-willow
   -1.9123  2.3651    >> 05-Soft maple
   -1.9123  2.3651    >> 06-birch
   -2.4800  2.4835    >> 07-Mixed hardwood
   -2.0127  2.4342    >> 08-Hard maple
   -2.0127  2.4342    >> 09-hickory
   -2.0127  2.4342    >> 10-beech
   -2.0127  2.4342    >> 11-oak
   -2.0336  2.2592    >> 12-Cedar
   -2.0336  2.2592    >> 13-larch
   -2.2304  2.4435    >> 14-Douglas-fir
   -2.5384  2.4814    >> 15-True fir
   -2.5384  2.4814    >> 16-hemlock
   -2.5356  2.4349    >> 17-Pine
   -2.0773  2.3323    >> 18-Spruce
   -1.0000  1.0000    >> 19-Grass
```

### 12.2 Parameters

| Parameter | Description |
|---|---|
| `Number_of_species_class` | Number of coefficient rows. Not every row needs to be used. |
| `minimum_DBH_for_calculating_biomass` | Minimum DBH (cm) of trees that have biomass. |
| `V0`, `V1` | Coefficients of Equation 24 (Jenkins et al. 2004). Row number = species `BiomassClass`. |

---

## 13 Input file: Initial Communities

### 13.1 Example file

```text
LandisData  "Initial Communities"

MapCode 0

MapCode 29
PseuMenz  20 (48)  40 (48)  50 (96)  60 (96)  70 (48)  90 (48)  100 (48)

MapCode 56
PinuCont  10 (1200)  20 (48)  50 (48)  60 (48)  80 (48)
PopuTrem  70 (48)

>> v3.0: a DBH (cm) after the tree count sets the cohort's starting diameter
MapCode 70030
AbieConc  10 (600)  80 (32, 41.5)  80 (16, 55.0)  150 (8, 88.9)
PinuLamb  120 (12, 71.1)
```

### 13.2 Format

Each community starts with `MapCode` and a code matching the initial communities map. Each
following line is a species name and its cohorts:

- `age (trees)`: the number of trees per cell; diameter comes from the age-diameter table.
- `age (trees, dbh)` (**v3.0**): DBH in cm. The cohort starts at that DBH. The same age may be
  listed more than once with different DBHs, giving several diameter classes of one age. Used
  with dynamic diameter growth; with the age-diameter table, the table diameter is used.

Ages are rounded up to a multiple of the timestep. An age may not exceed species longevity.
Map codes are unsigned 32-bit integers (codes above 65535 work correctly from v3.0).

The v1.0 format (rows of tree counts by cohort index, with a vegetative propagation flag) is not
read.

---

## 14 Input files: Snags and dead biomass

### 14.1 Snag species

```text
LandisData  SnagSpecies

>> Name        Longevity  Diameter_Coefficient  Age_Coefficient  DecayClass_Coefficient
   SnagPine      100        0.1                   0.2              0.3
   SnagFir       100        0.1                   0.2              0.3
   SnagCedar     100        0.1                   0.2              0.3
   SnagHardwood  50         0.1                   0.2              0.3
```

A tree species' `SnagType` is the row number of its snag species. The row number also selects the
built-in fall curve: 1 pine, 2 fir, 3 cedar, 4 hardwood (Section 2.11), so list the snag species
in that order. `Longevity` (years) is used only to check the ages of initial snags. The three
coefficients must be present but are not used.

### 14.2 Snag initial communities

```text
LandisData  "Snag Communities"

MapCode 0

MapCode 29
SnagPine  10 (35.0)  20 (50.8 12)
```

Each snag cohort is `age (diameter)` or `age (diameter density)`, with diameter in cm and density
in snags per cell. Ages are rounded up to a multiple of the timestep.

### 14.3 Dead biomass parameters (v3.0)

```text
LandisData  "Dead Biomass Parameters"

MinimumSnagDBH       2.54                  >> cm; smaller dead trees go to the dead pools
CWDMinimumDiameters  7.62  30.48  60.96    >> cm; lower limits of CWD1, CWD2, CWD3
LitterDecayRate      0.30                  >> per year
FWDDecayRate         0.10
CWDDecayRate         0.05

ComponentRatios
>> BiomassClass  LeafB0   LeafB1  StemWoodB0  StemWoodB1  StemBarkB0  StemBarkB1
>> Hardwood row from Jenkins et al. (2003); the conifer rows are illustrative, take yours from the same source.
   11            -4.0813  5.8816  -0.3065     -5.4240     -2.0129     -1.6805
   15            -2.9584  4.4766  -0.3737     -1.8055     -1.5525     -2.8000
   17            -2.9584  4.4766  -0.3737     -1.8055     -1.5525     -2.8000

SnagSpeciesBiomass
>> SnagSpecies  BiomassClass
   SnagPine      17
   SnagFir       15
   SnagCedar     12
   SnagHardwood  11

LeafLongevity                              >> optional; every tree species then needs a row
>> Species   Years
   AbieConc  6
   PinuJeff  3
   QuerKell  1
```

`ComponentRatios` split dead tree biomass into foliage, stem wood and stem bark by biomass class
(Jenkins et al. 2003 component ratio form, $\exp(B_0 + B_1 / DBH)$). A class missing from the
table is non-woody. Every snag species needs a `SnagSpeciesBiomass` row. Parameters must appear in
the order shown, with the optional `LeafLongevity` (at least 1 year for every species) and
`FireReductions` (Section 14.5) tables last.

### 14.4 Dead biomass initial communities (v3.0)

```text
LandisData  "Dead Biomass Communities"

MapCode  1
Litter   150      >> g m-2
FWD      60
CWD1     300

MapCode  2
Litter   220
FWD      90
CWD1     450
CWD2     800
```

Pools not listed start at 0.

### 14.5 Fire reductions (v3.0, optional)

`FireReductions` is the last table of the dead biomass parameters file (Section 14.3).

```text
FireReductions
>> Severity  Litter  FWD   CWD   Snag  KilledFoliage
   1         0.60    0.60  0.34  0.15  0.03
   5         0.90    0.94  0.50  0.22  0.11
   10        1.00    0.94  0.50  0.22  0.73
```

| Column | Description |
|---|---|
| `Severity` | Severity class of the fire extension (`Fire.Severity`), 1 to 255. List every class the extension can produce; a class without a row consumes nothing. |
| `Litter`, `FWD`, `CWD` | Fraction of each pool consumed, 0 to 1. `CWD` applies to all three CWD pools. |
| `Snag` | Fraction of the wood of snags standing when the fire arrives. |
| `KilledFoliage` | Fraction of the foliage of trees killed by the fire. The rest goes to litter. |

---

## 15 Input file: Climate

When `ClimateConfigFile` is not given, each ecoregion's `ClimateFileName` (Section 5) is a
monthly climate table:

```text
Year       Month  TMax  TMin  PAR    Prec   CO2
1600-1996  1      2.1   -6.1  351.0  12.14  313.065
1600-1996  2      4.1   -5.0  422.9  27.27  313.065
1997       1      2.6   -5.8  351.0  10.02  363.700
```

`Year` is a year or a range of years; `TMax` and `TMin` are °C, `PAR` is µmol m⁻² s⁻¹, `Prec`
is cm per month, and `CO2` is ppm. With `EstablishmentMethod Climate`, the LANDIS-II climate
library configuration (`ClimateConfigFile`) is required instead; see the climate library user
guide.

---

## 16 Map inputs

| Map | Parameter | Values |
|---|---|---|
| Initial communities | `InitialCommunitiesMap` | Integer map codes (32-bit) |
| Initial snag communities | `SnagInitialCommunitiesMap` | Integer map codes |
| Initial dead biomass | `DeadBiomassInitialCommunitiesMap` | Integer map codes |
| Elevation | `ElevationMap` (diameter growth) | m |
| Site index | `SiteIndexMap` (diameter growth) | > 0, fitted units |
| Slope, aspect | `SlopeMap`, `AspectMap` (diameter growth or establishment) | degrees |
| Soils | establishment input file | see Section 11 |

All maps must have the dimensions of the ecoregions map. Values on inactive cells are ignored.

---

## 17 Outputs

### 17.1 Density Output extension

Add the Density Output extension to the scenario:

```text
>> Output Extensions   Initialization File
"Density Output"       output_Density.txt
```

```text
LandisData  "Density Output"

Timestep    10
PerHectare  yes      << optional: yes or no (default)
```

| Parameter | Required | Description |
|---|---|---|
| `Timestep` | yes | Years. Maps are always written at the succession timestep; a different value here gives a warning. |
| `PerHectare` | no | `yes` writes the maps per hectare. `no` (default) writes tree number and basal area as totals for the cell. |

Each output timestep it writes, in `outputs/density/`:

| File | Content | Default | `PerHectare yes` |
|---|---|---|---|
| `{species}-TreeNumber-{timestep}.img` | Trees, by species | trees per cell (integer) | trees/ha (decimal) |
| `{species}-BasalArea-{timestep}.img` | Basal area, by species | m² per cell (decimal) | m²/ha (decimal) |
| `{species}-Biomass-{timestep}.img` | Aboveground biomass, by species | g/m² (integer) | Mg/ha (decimal) |
| `AllSpecies-TreeNumber-{timestep}.img`, `AllSpecies-BasalArea-…`, `AllSpecies-Biomass-…` | Totals for all species | as above | as above |
| `AllSpecies-RelativeDensity-{timestep}.img` | **v3.0.** Site RD × 100, from the current cohorts | no unit (integer) | unchanged |

and `spp-density-log.csv`, with mean trees and basal area (m²) per cell by species for each
ecoregion and timestep. `PerHectare` does not change this table. Ecoregions with no active cells are left out (v3.0; they were written with NaN).

`SizeClassLog  yes` (optional last line of the input file, default no) also writes `Density_SizeClass_Log.csv`: trees/ha and
basal area (m²/ha) by ecoregion, species and diameter class, in FIA's classes (1, 2, 5, 12 and 20 inches). Seedlings are the class
below 2.54 cm.

`SiteCohortLog  cells.csv` (optional last line of the input file, after `SizeClassLog`) also writes `Density_Site_Cohort_Log.csv`:
the age, diameter (cm) and trees per cell of every cohort in the listed cells. The list has a header line, and its first two
columns are the row and column, counted from 1 at the upper left. Seedling cohorts have no diameter and are left out.

`LargeTreeMaps  61 76.2 100` (optional, off by default; last line of the input file, after `SiteCohortLog`) also writes maps of the
trees at or above each minimum diameter (cm), all species together. Give one or more diameters, above 0 and all different; there are
no default values. For each diameter and output timestep, in `outputs/density/`:

| File | Content | Default | `PerHectare yes` |
|---|---|---|---|
| `AllSpecies-TreeNumberGE{diameter}-{timestep}.img` | Trees at or above the diameter | trees per cell (decimal) | trees/ha (decimal) |
| `AllSpecies-BasalAreaGE{diameter}-{timestep}.img` | Their basal area | m² per cell (decimal) | m²/ha (decimal) |

For example, `AllSpecies-BasalAreaGE76.2-10.img`. A cohort counts as a whole, by its diameter. As in `SizeClassLog`, a diameter
within 0.001 cm below a limit counts as reaching it.

`SizeClassMaps  size_class_species.txt` (optional, off by default; last line of the input file, after `LargeTreeMaps`) also writes
`AllSpecies-SizeClass-{timestep}.img`, the stand size class of each cell in the terms of the Forest Inventory and Analysis (FIA)
program:

| Code | Class | Rule (first that applies) | FIA `STDSZCD` |
|---|---|---|---|
| 0 | Inactive cell | | |
| 5 | Nonstocked | Stocking of all live trees below 10 | 5 |
| 1 | Sapling | Half or more of the stocking in trees below 5 in (12.7 cm) DBH | 3 (small diameter) |
| 2 | Pole | More stocking in poles than in sawtimber | 2 (medium diameter) |
| 4 | Large sawtimber | At least as much stocking in trees of 20 in (50.8 cm) and up as in smaller sawtimber | 1 (large diameter) |
| 3 | Sawtimber | All others | 1 (large diameter) |

Poles are softwoods of 5.0–8.9 in and hardwoods of 5.0–10.9 in; sawtimber is larger. `STDSZCD` has no class for large sawtimber. The
20 in limit is that of FIA's field code (`FLDSZCD` 4 and 5), but the field code goes by crown cover and this map by stocking.

The maps use the current cohorts, so in a harvest timestep they show the stand after harvest. `PerHectare` does not change them.

The species file gives every species its group and FIA stocking coefficients. Stocking (percent) of one tree per acre is
B0 × DBH ^ B1, with DBH in inches (Arner et al. 2001, Table 2). B0 = 0 leaves a species out, for example a shrub.

```text
LandisData  "Size Class Species"

>> Species   Group      B0       B1
AbieBals     softwood   0.00869  1.48
AcerRubr     hardwood   0.01105  1.53
```

FIA lowers the stocking of shaded trees by crown class, which cohorts do not have:

- **Trees of 5 in and up:** the factor is 0.1 at or below 20% of the stand's DBH, 1 at or above 75% of it, and linear in between. The
  stand's DBH is the mean of these trees weighted by basal area. The two limits are not FIA's: they were chosen with FIA plots of
  Maine, New Hampshire and Vermont.
- **Smaller trees:** FIA's own rule for trees without a crown class. The factor is DBH / 5 in, or DBH / the largest such tree where
  larger trees have a stocking below 10. Where larger trees have a stocking below 20, the small trees count as trees of 5 in before
  the factor. Trees below 1 in count as 0.1 in.
- **Upper limit:** stocking stops at 120, larger trees first.

FIA applies these rules by subplot; the maps apply them to the whole cell. With the tree lists of FIA plots (2010 on, conditions of at least half a plot), the nonstocked, small, medium
and large classes agree with the recorded `STDSZCD` for 92% of 14,284 conditions with live trees in Maine, New Hampshire and Vermont and 93% of
6,666 in New York, which was not used to choose the limits.

With seedling cohorts on, established and planted seedlings count. Seedlings that came in during the timestep do not, so a clearcut
cell is usually nonstocked in the timestep of the harvest.


`OldForestMaps  old_forest.txt` (optional, off by default; last line of the input file, after `SizeClassMaps`) also writes maps of an
old forest class and score for each cell. Density Harvest reads the same file (`OldForestFile`) to rank and select stands, with the
same calculation. In a harvest timestep the maps show the stand after harvest and growth.

| File in `outputs/density/` | Content |
|---|---|
| `AllSpecies-OldForestClass-{timestep}.img` | 0 no trees or no old forest type, 1 below the minimums, 2 meets them |
| `AllSpecies-OldForestType-…` | Line of the `OldForestTypes` table, 0 for none |
| `AllSpecies-OldForestScore-…` | Weighted mean of the five parts, 0 to 1 |
| `AllSpecies-OldForest{part}Score-…` | Each part, 0 to 1: `LargeTrees`, `DiameterDiversity`, `LargeSnags`, `LargeDownWood`, `CanopyLayers` |
| `AllSpecies-OldForestAge-…` | Age compared with the minimum, years |
| `AllSpecies-OldForestLargeTrees-…` | Trees/ha at or above the type's minimum diameter |
| `AllSpecies-OldForestDiameterDiversity-…` | Shannon index over the diameter classes |
| `AllSpecies-OldForestLargeSnags-…` | Snags over 60 cm, per hectare |
| `AllSpecies-OldForestLargeDownWood-…` | Down wood in the largest class (CWD3), Mg/ha |
| `AllSpecies-OldForestCanopyLayers-…` | Height layers whose tree cover reaches `MinimumLayerCover` |
| `AllSpecies-OldForestCanopyCover-…` | Tree canopy cover, percent, with crowns overlapping at random |

`PerHectare` does not change them. `deploy/examples/old_forest_sierra.txt` is a complete old forest file. Its parameters, before the tables:

| Parameter | Required | Description |
|---|---|---|
| `StandAge` | no | Age compared with the minimum: `Oldest` cohort (default), `Mean` by basal area, or `None` for no age minimum |
| `SiteIndexMap`, `LowSiteBelow` | no, but both or neither | Cells with a site index below the limit use the low-site minimums. A value of 0 is unknown and counts as productive, as does every cell without a map |
| `DiameterClasses` | yes | Lower limits, cm, for the diversity index. Smaller trees are left out |
| `DiversityOf` | no | `BasalArea` (default) or `Trees` |
| `HeightLayers` | yes | Lower limits, m. A tree belongs to the layer that holds its top; shorter trees are left out |
| `MinimumLayerCover` | yes | Percent cover for a layer to count |

- **`OldForestTypes`:** name, share, then trees/ha, DBH (cm) and age for productive sites and again for low sites, then species. A stand gets
  the first type whose species hold more than the share of its basal area. It meets the minimums if both the number of large trees and the
  age do. The number needed is rounded to whole trees per stand, as cohorts hold whole trees.
- **`ScoreParts`:** each of the five parts with its weight and the value that scores 1. A part is its value divided by that, at most 1.
  `LargeTrees` is relative to the type's minimum, and is 0 without a type. Weight 0 leaves a part out. `LargeDownWood` needs
  `DeadBiomassParameters` in the succession file.
- **`CrownParameters`:** for every species, FVS height and crown width coefficients in inches and feet. Height is 4.5 + P2 exp(−P3 DBH^P4), a
  straight line below `HeightSpline`. Crown width is B1 + B2 DBH (`Linear`) or B1 DBH^B2 (`Power`), and D1 + D2 DBH below `CrownSpline`.

### 17.2 Mortality output (v3.0)

`MortalityLog` in the Density-Succession file controls mortality output:

- **`Summary`** (default): `Density_Mortality_Summary.csv`, one row per timestep, ecoregion,
  species and cause (values below are illustrative):

  ```text
  Time,EcoName,Species,MortalityCause,DeadTrees,DeadTreesPerHa,DeadBasalAreaM2PerHa
  10,eco5a,AbieConc,Natural,1532,4.21,0.0193
  10,eco5a,AbieConc,Competition,880,2.42,0.0071
  10,eco5a,PinuJeff,disturbance:fire,412,1.13,0.0846
  ```

  Per-hectare values are per hectare of the ecoregion's active area. Causes are `Natural`
  (natural mortality), `Competition` (self-thinning), `FvsMortality`, or the disturbance type
  name (for example `disturbance:fire`, `disturbance:harvest`).
  `MortalitySizeClasses  yes` in the Density-Succession file (optional, off by default) splits these rows by the diameter of the
  trees when they died. A column `MinDBH_cm` after `MortalityCause` gives the lower limit of the class: 0, 2.54, 5.08, 12.7,
  30.48 or 50.8 cm, as in `SizeClassLog`. Summed over the classes, the rows equal those written without it. It has no effect
  with `Cohort` or `None`.
- **`Cohort`**: `Density_Mortality_Log.csv`, one row per cohort, timestep and cause. Large.
- **`None`**: no mortality output.

Logs are written after each succession step and at the end of the run, so disturbance deaths
between succession steps are included.

### 17.3 Dead biomass log (v3.0)

With `DeadBiomassParameters`, `Density_DeadBiomass_Log.csv` has one row per site and timestep:
`Time, Row, Column, Ecoregion, Litter_gm2, FWD_gm2, CWD1_gm2, CWD2_gm2, CWD3_gm2,
StandingSnag_gm2, LeafLitterfall_gm2yr`.

### 17.4 Other logs (v3.0)

| File | Written when | Content |
|---|---|---|
| `Density_climate_growth_log.csv` | `ClimateCoefficients` is given | Climate, reference climate and growth multiplier by step, ecoregion and species |
| `Density_drought_mortality_log.csv` | `DroughtMortality yes` | Deficit and mortality multiplier by step, ecoregion and species |
| `Density_Seedling_Log.csv` | `SeedlingInputFile` is given | Seedlings by stage, recruited, died and killed by disturbance (Section 10.4) |

LANDIS-II output maps carry no coordinate reference system or cell size. Copy both from the
ecoregions map before using the maps in a GIS.

### 17.5 Site variables for other extensions

Density Succession registers `Succession.DensityCohorts`, `Succession.UniversalCohorts`,
`Succession.SnagCohorts`, `Succession.SiteRd`, `Succession.FineFuels`,
`Succession.PET` (mm per year), `Succession.FlamingConsumption`, `Succession.SmolderConsumption`,
and the dead pools
(`Succession.Litter_Pool`, `Succession.FWD_Pool`, `Succession.CWD1_Pool`,
`Succession.CWD2_Pool`, `Succession.CWD3_Pool`).

---

## 18 References

Agee, J.K., and Huff, M.H. 1987. Fuel succession in a western hemlock/Douglas-fir forest.
Canadian Journal of Forest Research 17: 697–704.

Arner, S.L., Woudenberg, S., Waters, S., Vissage, J., MacLean, C., Thompson, M., and Hansen, M. 2001. National algorithms for
determining stocking class, stand size class, and forest type for Forest Inventory and Analysis plots. USDA Forest Service.

Botkin, D. 1993. Forest dynamics: an ecological model. Oxford University Press, New York.

Botkin, D., Janak, J., and Wallis, J. 1972. Some ecological consequences of a computer model of
forest growth. The Journal of Ecology 60: 849–872.

Gingrich, S.F. 1967. Measuring and evaluating stocking and stand density in upland hardwood
forests in the Central States. Forest Science 13: 38–53.

Gompertz, B. 1825. On the nature of the function expressive of the law of human mortality, and
on a new mode of determining the value of life contingencies. Philosophical Transactions of
the Royal Society of London 115: 513–583.

He, H., and Mladenoff, D. 1999a. The effects of seed dispersal on the simulation of long-term
forest landscape change. Ecosystems 2: 308–319.

He, H.S., Mladenoff, D.J., and Crow, T.R. 1999b. Linking an ecosystem model and a landscape
model to study forest species response to climate warming. Ecological Modelling 114: 213–233.

Hargreaves, G.H., and Samani, Z.A. 1985. Reference crop evapotranspiration from temperature.
Applied Engineering in Agriculture 1: 96–99.

Jenkins, J.C., Chojnacky, D.C., Heath, L.S., and Birdsey, R.A. 2003. National-scale biomass
estimators for United States tree species. Forest Science 49: 12–35.

Jenkins, J.C., Chojnacky, D.C., Heath, L.S., and Birdsey, R.A. 2004. Comprehensive database of
diameter-based biomass regressions for North American tree species. Gen. Tech. Rep. NE-319.
USDA Forest Service, Northeastern Research Station.

Johnson, P.S., Shifley, S.R., Rogers, R., Dey, D.C., and Kabrick, J.M. 2019. The ecology and
silviculture of oaks. CABI, Wallingford. doi:10.1079/9781780647081.0000.

Keyser, C.E. (comp.). 2008 (revised). Western Sierra Nevada (WS) variant overview: Forest
Vegetation Simulator. USDA Forest Service, Forest Management Service Center, Fort Collins, CO.

Kim, H. 2009. Developing a stand density module in LANDIS to improve simulation realism of
stand dynamics. University of Missouri-Columbia.

Loewenstein, E.F., Johnson, P.S., and Garrett, H.E. 2000. Age and diameter structure of a
managed uneven-aged oak forest. Canadian Journal of Forest Research 30: 1060–1070.

Long, J. 1985. A practical approach to density management. The Forestry Chronicle 61: 23–27.

Long, J., and Daniel, T. 1990. Assessment of growing stock in uneven-aged stands. Western
Journal of Applied Forestry 5: 93–96.

Mladenoff, D.J., and He, H.S. 1999. Design, behavior and application of LANDIS, an
object-oriented model of forest landscape disturbance and succession. In Spatial modeling of
forest landscape change: approaches and applications. Edited by D.J. Mladenoff and W.L.
Baker. Cambridge University Press, Cambridge, UK.

Monserud, R.A., Ledermann, T., and Sterba, H. 2005. Are self-thinning constraints needed in a
tree-specific mortality model? Forest Science 50: 848–858.

Oliver, C.D., and Larson, B.C. 1996. Forest stand dynamics. John Wiley and Sons, New York.

Pastor, J., and Post, W.M. 1985. Development of a linked forest productivity-soil process
model. Oak Ridge, TN.

Peet, R., and Christensen, N. 1987. Competition and tree death. BioScience 37: 586–595.

Reineke, L.H. 1933. Perfecting a stand-density index for even-aged forests. Journal of
Agricultural Research 46: 627–638.

Roberts, D.W. 1996. Modelling forest dynamics with vital attributes and fuzzy systems theory.
Ecological Modelling 90: 161–173.

Scheller, R.M., Domingo, J.B., Sturtevant, B.R., Williams, J.S., Rudy, A., Gustafson, E.J., and
Mladenoff, D.J. 2007. Design, development, and application of LANDIS-II, a spatial landscape
simulation model with flexible temporal and spatial resolution. Ecological Modelling 201:
409–419.

Shaw, J. 2000. Application of stand density index to irregularly structured stands. Western
Journal of Applied Forestry 15: 40–42.

Shaw, J. 2005. Reineke's stand density index: where are we and where do we go from here? In
Proceedings: Society of American Foresters 2005 National Convention. Ft. Worth, TX.

Shugart, H.H. 1984. A theory of forest dynamics. Springer-Verlag, New York.

Shugart, H.H. 1998. Terrestrial ecosystems in changing environments. Cambridge University
Press, Cambridge.

Stage, A. 1968. A tree-by-tree measure of site utilization for grand fir related to stand
density index. USDA Forest Service, Intermountain Research Station, Ogden, UT.

Stage, A.R. 1973. Prognosis model for stand development. Res. Pap. INT-137. USDA Forest
Service, Intermountain Forest and Range Experiment Station, Ogden, UT.

Torres-Rojo, J.M., and Velázquez-Martínez, A. 2000. Relative stand density index for mixed
even-aged stands. Agrociencia 34: 497–507.

Urban, D., Harmon, M., and Halpern, C. 1993. Potential response of Pacific Northwestern forests
to climatic change, effects of stand age and initial composition. Climatic Change 23: 247–266.

Wang, W.J., He, H.S., Fraser, J.S., Thompson, F.R., Shifley, S.R., and Spetich, M.A. 2014.
LANDIS PRO: a landscape model that predicts forest composition and structure changes at
regional scales. Ecography 37(3): 225–229.

Wang, W.J., He, H.S., Spetich, M.A., Shifley, S.R., Thompson III, F.R., Larsen, D.R., Fraser,
J.S., and Yang, J. 2013. A large-scale forest landscape model incorporating multi-scale
processes and utilizing forest inventory data. Ecosphere 4(9): 1–22.

Weller, D. 1987. A reevaluation of the −3/2 power rule of plant self-thinning. Ecological
Monographs 57: 23–43.

Westoby, M. 1984. The self-thinning rule. In Advances in Ecological Research. Edited by A.
Macfayden and E. Ford. Academic Press, London. pp. 167–225.

Yoda, K. 1963. Self-thinning in overcrowded pure stands under cultivated and natural conditions
(Intraspecific competition among higher plants XI). J. Biol., Osaka City Univ. 14: 107–129.

Zeide, B. 2005. How to measure stand density. Trees 19: 1–14.

The v1.0 guide's reference list also included fire, fuels and woody debris sources (for
example Brown and See 1981, Harmon et al. 1986, He et al. 2004) that are not cited in this
guide. See the v1.0 guide for them.
