using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace SWLOR.Game.Server.Domain.Foundation
{
    /// <summary>
    /// The retired item blueprints that saved data drops or converts, shared by the item migration and the saved-object reader.
    /// </summary>
    public static class ObsoleteItemResRefs
    {
        internal static readonly FrozenSet<string> RetiredResRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "id_adhgren3",
            "id_alacrity",
            "id_backstab1",
            "id_backstab2",
            "id_backstab3",
            "id_bulwark",
            "id_chi1",
            "id_chi2",
            "id_chi3",
            "id_cleave",
            "id_cmoon1",
            "id_cmoon2",
            "id_cmoon3",
            "id_combenh1",
            "id_combenh2",
            "id_combenh3",
            "id_concgren3",
            "id_crippshot1",
            "id_crippshot2",
            "id_crippshot3",
            "id_crosscut1",
            "id_crosscut2",
            "id_crosscut3",
            "id_dblshot1",
            "id_dblshot2",
            "id_dblshot3",
            "id_dirtyblow",
            "id_doublehand1",
            "id_doublehand2",
            "id_doublehand3",
            "id_doublehand4",
            "id_doublehand5",
            "id_dthrust1",
            "id_dthrust2",
            "id_dthrust3",
            "id_dualwield",
            "id_elecfist1",
            "id_elecfist2",
            "id_elecfist3",
            "id_exptoss1",
            "id_exptoss2",
            "id_exptoss3",
            "id_flashgren1",
            "id_flashgren2",
            "id_flashgren3",
            "id_hardslash1",
            "id_hardslash2",
            "id_hardslash3",
            "id_innstr1",
            "id_innstr2",
            "id_iongren3",
            "id_knockdown",
            "id_kolt1",
            "id_kolt2",
            "id_kolt3",
            "id_koltgren1",
            "id_koltgren2",
            "id_koltgren3",
            "id_legsweep1",
            "id_legsweep2",
            "id_legsweep3",
            "id_medkit5",
            "id_precaim1",
            "id_precaim2",
            "id_pstab1",
            "id_pstab2",
            "id_pstab3",
            "id_ptoss1",
            "id_ptoss2",
            "id_ptoss3",
            "id_pwrattack1",
            "id_pwrattack2",
            "id_quickdraw1",
            "id_quickdraw2",
            "id_quickdraw3",
            "id_resusc3",
            "id_shbash1",
            "id_shbash2",
            "id_shbash3",
            "id_shielding4",
            "id_shmaster",
            "id_shresist1",
            "id_shresist2",
            "id_skewer1",
            "id_skewer2",
            "id_skewer3",
            "id_slam1",
            "id_slam2",
            "id_slam3",
            "id_spinwhirl1",
            "id_spinwhirl2",
            "id_spinwhirl3",
            "id_stasisf1",
            "id_stasisf2",
            "id_stasisf3",
            "id_strcobra1",
            "id_strcobra2",
            "id_strcobra3",
            "id_supweapfoc",
            "id_tranqshot1",
            "id_tranqshot2",
            "id_tranqshot3",
            // The recipes that taught the legacy single-step saber upgrade kits have
            // no equivalent in the tiered Engineering upgrade kit line (those kits are
            // never unlock-gated), so there is nothing to convert them to.
            "recipe_saberupg1",
            "recipe_staffupg1",
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Held obsolete items that convert into their replacement instead of being
        /// destroyed outright. The legacy single-step saber/saberstaff upgrade kits
        /// were replaced by the tiered Engineering upgrade kit line, so a held kit is
        /// converted to the lowest tier of that line rather than lost.
        /// </summary>
        internal static readonly FrozenDictionary<string, string> Conversions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "saber_upg1", "saber_upg2" },
            { "saberstaff_upg1", "staff_upg2" },
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        public static bool IsObsoleteResRef(string resref)
        {
            return !string.IsNullOrWhiteSpace(resref) &&
                   RetiredResRefs.Contains(resref);
        }

        public static bool TryGetConversionResRef(string resref, out string replacementResRef)
        {
            replacementResRef = null;
            return !string.IsNullOrWhiteSpace(resref) &&
                   Conversions.TryGetValue(resref, out replacementResRef);
        }
    }
}
