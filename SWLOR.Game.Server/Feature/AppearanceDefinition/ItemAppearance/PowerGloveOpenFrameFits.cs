using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;

/// <summary>Measured native hand clearance for the open-frame Power Glove appearances.</summary>
internal static class PowerGloveOpenFrameFits
{
    // Columns follow appearance IDs 107 through 121. Each row uses the actual hand resource.
    private static readonly FrozenDictionary<string, ImmutableArray<float>> HandScales = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["pfd0_handl001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfd0_handl002"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfd0_handl109"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfd0_handl201"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfd0_handl209"] = new[] { 1.00f, 1.08f, 1.06f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.10f, 1.00f, 1.06f, 1.00f, 1.1f, 1f, 1.00f },
        ["pfd0_handr001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfd0_handr002"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfd0_handr109"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.06f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfd0_handr201"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfd0_handr209"] = new[] { 1.00f, 1.04f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.1f, 1f, 1.00f },
        ["pfe0_handl001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfe0_handl002"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfe0_handl044"] = new[] { 1.00f, 1.04f, 1.00f, 1.00f, 1.14f, 1.00f, 1.00f, 1.06f, 1.24f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfe0_handl109"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfe0_handl208"] = new[] { 1.24f, 1.24f, 1.34f, 1.00f, 1.40f, 1.00f, 1.00f, 1.36f, 1.30f, 1.00f, 1.00f, 1.00f, 1.3f, 1.26f, 1.00f },
        ["pfe0_handr001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfe0_handr002"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfe0_handr044"] = new[] { 1.00f, 1.10f, 1.08f, 1.00f, 1.10f, 1.00f, 1.00f, 1.06f, 1.08f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfe0_handr109"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfe0_handr208"] = new[] { 1.00f, 1.50f, 1.26f, 1.00f, 1.18f, 1.00f, 1.00f, 1.22f, 1.32f, 1.00f, 1.00f, 1.00f, 1.3f, 1.26f, 1.00f },
        ["pfh0_handl001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handl002"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handl045"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.10f, 1.00f, 1.00f, 1.06f, 1.20f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handl109"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handl201"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handl204"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handr001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handr002"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handr045"] = new[] { 1.00f, 1.00f, 1.10f, 1.00f, 1.10f, 1.00f, 1.00f, 1.04f, 1.08f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handr109"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handr201"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfh0_handr204"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pfo0_handl001"] = new[] { 1.00f, 1.10f, 1.04f, 1.00f, 1.00f, 1.00f, 1.00f, 1.12f, 1.16f, 1.00f, 1.08f, 1.00f, 1.04f, 1f, 1.00f },
        ["pfo0_handl002"] = new[] { 1.00f, 1.24f, 1.10f, 1.00f, 1.22f, 1.00f, 1.00f, 1.20f, 1.16f, 1.00f, 1.30f, 1.00f, 1.26f, 1.08f, 1.00f },
        ["pfo0_handl109"] = new[] { 1.00f, 1.18f, 1.36f, 1.00f, 1.38f, 1.00f, 1.00f, 1.30f, 1.50f, 1.00f, 1.36f, 1.00f, 1.4f, 1.22f, 1.00f },
        ["pfo0_handl201"] = new[] { 1.06f, 1.00f, 1.00f, 1.32f, 1.00f, 1.20f, 1.36f, 1.00f, 1.00f, 1.36f, 1.00f, 1.08f, 1.4f, 1.24f, 1.44f },
        ["pfo0_handr001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.04f, 1.00f, 1.10f, 1.00f, 1.04f, 1f, 1.00f },
        ["pfo0_handr002"] = new[] { 1.38f, 1.08f, 1.00f, 1.00f, 1.08f, 1.00f, 1.00f, 1.06f, 1.20f, 1.00f, 1.08f, 1.00f, 1.26f, 1.08f, 1.00f },
        ["pfo0_handr109"] = new[] { 1.00f, 1.16f, 1.38f, 1.00f, 1.38f, 1.00f, 1.00f, 1.32f, 1.50f, 1.00f, 1.38f, 1.00f, 1.4f, 1.22f, 1.00f },
        ["pfo0_handr201"] = new[] { 1.00f, 1.00f, 1.00f, 1.32f, 1.00f, 1.20f, 1.36f, 1.00f, 1.00f, 1.36f, 1.00f, 1.08f, 1.4f, 1.24f, 1.44f },
        ["pfz0_handl001"] = new[] { 1.16f, 1.44f, 1.42f, 1.00f, 1.44f, 1.00f, 1.00f, 1.36f, 1.48f, 1.00f, 1.22f, 1.00f, 1.4f, 1.24f, 1.00f },
        ["pfz0_handl002"] = new[] { 1.14f, 1.36f, 1.34f, 1.00f, 1.60f, 1.00f, 1.00f, 1.56f, 1.66f, 1.00f, 1.56f, 1.00f, 1.36f, 1.4f, 1.00f },
        ["pfz0_handl201"] = new[] { 1.34f, 1.58f, 1.58f, 1.00f, 1.64f, 1.00f, 1.00f, 1.58f, 1.84f, 1.00f, 1.18f, 1.00f, 1.56f, 1.4f, 1.00f },
        ["pfz0_handr001"] = new[] { 1.00f, 1.38f, 1.30f, 1.00f, 1.38f, 1.00f, 1.00f, 1.30f, 1.42f, 1.00f, 1.00f, 1.00f, 1.4f, 1.24f, 1.00f },
        ["pfz0_handr002"] = new[] { 1.00f, 1.38f, 1.30f, 1.00f, 1.58f, 1.00f, 1.00f, 1.50f, 1.66f, 1.00f, 1.42f, 1.00f, 1.36f, 1.4f, 1.00f },
        ["pfz0_handr201"] = new[] { 1.00f, 1.60f, 1.46f, 1.00f, 1.62f, 1.00f, 1.00f, 1.48f, 1.62f, 1.00f, 1.08f, 1.00f, 1.56f, 1.4f, 1.00f },
        ["pmd0_handl001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.08f, 1.00f, 1f, 1f, 1.00f },
        ["pmd0_handl002"] = new[] { 1.14f, 1.46f, 1.44f, 1.00f, 1.44f, 1.00f, 1.00f, 1.38f, 1.50f, 1.00f, 1.30f, 1.00f, 1.5f, 1.3f, 1.00f },
        ["pmd0_handl109"] = new[] { 1.16f, 1.44f, 1.42f, 1.00f, 1.44f, 1.00f, 1.00f, 1.36f, 1.52f, 1.00f, 1.36f, 1.00f, 1.5f, 1.24f, 1.00f },
        ["pmd0_handl201"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.04f, 1.00f, 1f, 1f, 1.00f },
        ["pmd0_handl209"] = new[] { 1.00f, 1.12f, 1.08f, 1.00f, 1.00f, 1.00f, 1.00f, 1.06f, 1.10f, 1.00f, 1.14f, 1.00f, 1.08f, 1f, 1.00f },
        ["pmd0_handr001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.04f, 1.04f, 1.00f, 1.12f, 1.00f, 1f, 1f, 1.00f },
        ["pmd0_handr002"] = new[] { 1.08f, 1.48f, 1.40f, 1.00f, 1.42f, 1.00f, 1.00f, 1.34f, 1.44f, 1.00f, 1.34f, 1.00f, 1.5f, 1.3f, 1.00f },
        ["pmd0_handr109"] = new[] { 1.00f, 1.42f, 1.40f, 1.00f, 1.42f, 1.00f, 1.00f, 1.34f, 1.46f, 1.00f, 1.08f, 1.00f, 1.5f, 1.24f, 1.00f },
        ["pmd0_handr201"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.06f, 1.00f, 1f, 1f, 1.00f },
        ["pmd0_handr209"] = new[] { 1.00f, 1.12f, 1.00f, 1.00f, 1.08f, 1.00f, 1.00f, 1.00f, 1.06f, 1.00f, 1.00f, 1.00f, 1.08f, 1f, 1.00f },
        ["pme0_handl001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pme0_handl002"] = new[] { 1.00f, 1.08f, 1.06f, 1.00f, 1.06f, 1.00f, 1.00f, 1.00f, 1.10f, 1.00f, 1.00f, 1.00f, 1.04f, 1f, 1.00f },
        ["pme0_handl044"] = new[] { 1.00f, 1.52f, 1.28f, 1.00f, 1.50f, 1.00f, 1.00f, 1.34f, 1.40f, 1.00f, 1.00f, 1.00f, 1.38f, 1.28f, 1.00f },
        ["pme0_handl109"] = new[] { 1.00f, 1.00f, 1.04f, 1.00f, 1.04f, 1.00f, 1.00f, 1.00f, 1.08f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pme0_handl208"] = new[] { 1.20f, 1.08f, 1.08f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.16f, 1.00f, 1.00f, 1.00f, 1.04f, 1f, 1.00f },
        ["pme0_handr001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pme0_handr002"] = new[] { 1.00f, 1.04f, 1.04f, 1.00f, 1.04f, 1.00f, 1.00f, 1.00f, 1.06f, 1.00f, 1.00f, 1.00f, 1.04f, 1f, 1.00f },
        ["pme0_handr044"] = new[] { 1.26f, 1.38f, 1.44f, 1.00f, 1.50f, 1.00f, 1.00f, 1.44f, 1.60f, 1.00f, 1.04f, 1.00f, 1.38f, 1.28f, 1.00f },
        ["pme0_handr109"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.04f, 1.00f, 1.00f, 1.00f, 1.06f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pme0_handr208"] = new[] { 1.00f, 1.04f, 1.04f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.06f, 1.00f, 1.00f, 1.00f, 1.04f, 1f, 1.00f },
        ["pmh0_handl001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pmh0_handl002"] = new[] { 1.00f, 1.34f, 1.34f, 1.00f, 1.34f, 1.00f, 1.00f, 1.28f, 1.40f, 1.00f, 1.12f, 1.00f, 1.4f, 1.2f, 1.00f },
        ["pmh0_handl045"] = new[] { 1.18f, 1.42f, 1.60f, 1.00f, 1.70f, 1.00f, 1.00f, 1.58f, 1.72f, 1.00f, 1.14f, 1.00f, 1.64f, 1.5f, 1.00f },
        ["pmh0_handl109"] = new[] { 1.00f, 1.26f, 1.32f, 1.00f, 1.34f, 1.00f, 1.00f, 1.28f, 1.42f, 1.00f, 1.14f, 1.00f, 1.32f, 1.16f, 1.00f },
        ["pmh0_handl201"] = new[] { 1.00f, 1.24f, 1.14f, 1.00f, 1.26f, 1.00f, 1.00f, 1.20f, 1.40f, 1.00f, 1.26f, 1.00f, 1.1f, 1.1f, 1.00f },
        ["pmh0_handl204"] = new[] { 1.00f, 1.12f, 1.06f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.16f, 1.00f, 1.10f, 1.00f, 1.04f, 1f, 1.00f },
        ["pmh0_handr001"] = new[] { 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1f, 1f, 1.00f },
        ["pmh0_handr002"] = new[] { 1.00f, 1.30f, 1.32f, 1.00f, 1.32f, 1.00f, 1.00f, 1.26f, 1.34f, 1.00f, 1.16f, 1.00f, 1.4f, 1.2f, 1.00f },
        ["pmh0_handr045"] = new[] { 1.06f, 1.44f, 1.64f, 1.00f, 1.68f, 1.00f, 1.00f, 1.60f, 1.72f, 1.00f, 1.20f, 1.00f, 1.64f, 1.5f, 1.00f },
        ["pmh0_handr109"] = new[] { 1.00f, 1.26f, 1.30f, 1.00f, 1.32f, 1.00f, 1.00f, 1.26f, 1.36f, 1.00f, 1.00f, 1.00f, 1.32f, 1.16f, 1.00f },
        ["pmh0_handr201"] = new[] { 1.16f, 1.22f, 1.14f, 1.00f, 1.24f, 1.00f, 1.00f, 1.22f, 1.40f, 1.00f, 1.22f, 1.00f, 1.1f, 1.1f, 1.00f },
        ["pmh0_handr204"] = new[] { 1.00f, 1.10f, 1.08f, 1.00f, 1.00f, 1.00f, 1.00f, 1.04f, 1.14f, 1.00f, 1.14f, 1.00f, 1.04f, 1f, 1.00f },
        ["pmo0_handl001"] = new[] { 1.24f, 1.18f, 1.28f, 1.00f, 1.26f, 1.00f, 1.00f, 1.28f, 1.30f, 1.00f, 1.42f, 1.00f, 1.2f, 1.22f, 1.00f },
        ["pmo0_handl002"] = new[] { 1.44f, 1.84f, 1.82f, 1.00f, 1.84f, 1.00f, 1.00f, 1.76f, 1.90f, 1.00f, 1.64f, 1.00f, 1.92f, 1.64f, 1.00f },
        ["pmo0_handl109"] = new[] { 1.48f, 1.84f, 1.82f, 1.00f, 1.84f, 1.00f, 1.00f, 1.74f, 1.92f, 1.00f, 1.60f, 1.00f, 1.9f, 1.6f, 1.00f },
        ["pmo0_handl201"] = new[] { 1.18f, 1.00f, 1.30f, 1.16f, 1.38f, 1.20f, 1.36f, 1.30f, 1.08f, 1.36f, 1.32f, 1.00f, 1.4f, 1.24f, 1.48f },
        ["pmo0_handr001"] = new[] { 1.08f, 1.18f, 1.24f, 1.00f, 1.18f, 1.00f, 1.00f, 1.30f, 1.38f, 1.00f, 1.38f, 1.00f, 1.2f, 1.22f, 1.00f },
        ["pmo0_handr002"] = new[] { 1.38f, 1.86f, 1.80f, 1.00f, 1.82f, 1.00f, 1.00f, 1.72f, 1.88f, 1.00f, 1.68f, 1.00f, 1.92f, 1.64f, 1.00f },
        ["pmo0_handr109"] = new[] { 1.16f, 1.82f, 1.78f, 1.00f, 1.82f, 1.00f, 1.00f, 1.72f, 1.86f, 1.00f, 1.28f, 1.00f, 1.9f, 1.6f, 1.00f },
        ["pmo0_handr201"] = new[] { 1.00f, 1.00f, 1.00f, 1.16f, 1.00f, 1.20f, 1.36f, 1.00f, 1.10f, 1.36f, 1.00f, 1.00f, 1.4f, 1.24f, 1.48f },
        ["pmz0_handl001"] = new[] { 1.16f, 1.44f, 1.42f, 1.00f, 1.44f, 1.00f, 1.00f, 1.36f, 1.48f, 1.00f, 1.22f, 1.00f, 1.4f, 1.24f, 1.00f },
        ["pmz0_handl002"] = new[] { 1.14f, 1.36f, 1.34f, 1.00f, 1.60f, 1.00f, 1.00f, 1.56f, 1.66f, 1.00f, 1.56f, 1.00f, 1.36f, 1.4f, 1.00f },
        ["pmz0_handl201"] = new[] { 1.34f, 1.58f, 1.58f, 1.00f, 1.64f, 1.00f, 1.00f, 1.58f, 1.84f, 1.00f, 1.18f, 1.00f, 1.56f, 1.4f, 1.00f },
        ["pmz0_handr001"] = new[] { 1.00f, 1.38f, 1.30f, 1.00f, 1.38f, 1.00f, 1.00f, 1.30f, 1.42f, 1.00f, 1.00f, 1.00f, 1.4f, 1.24f, 1.00f },
        ["pmz0_handr002"] = new[] { 1.00f, 1.38f, 1.30f, 1.00f, 1.58f, 1.00f, 1.00f, 1.50f, 1.66f, 1.00f, 1.42f, 1.00f, 1.36f, 1.4f, 1.00f },
        ["pmz0_handr201"] = new[] { 1.00f, 1.60f, 1.46f, 1.00f, 1.62f, 1.00f, 1.00f, 1.48f, 1.62f, 1.00f, 1.08f, 1.00f, 1.56f, 1.4f, 1.00f },
    }.ToFrozenDictionary(pair => pair.Key, pair => pair.Value.ToImmutableArray(), StringComparer.OrdinalIgnoreCase);

    // Legacy clearance fits retain their measured fallback; translated grips keep their authored size when unmeasured.
    private static readonly ImmutableArray<float> FallbackScales =
        ImmutableArray.Create(1.48f, 1.86f, 1.82f, 1.00f, 1.84f, 1.00f, 1.00f, 1.76f, 1.92f, 1.00f, 1.68f, 1.00f, 1.00f, 1.00f, 1.00f);

    internal static bool HasMeasuredScale(string handModel) =>
        !string.IsNullOrWhiteSpace(handModel) && HandScales.ContainsKey(handModel);

    internal static bool TryGetScale(string handModel, int appearanceId, out float scale)
    {
        scale = 1f;
        if (appearanceId is < 107 or > 121)
            return false;

        var index = appearanceId - 107;
        scale = !string.IsNullOrWhiteSpace(handModel) && HandScales.TryGetValue(handModel, out var factors)
            ? factors[index]
            : FallbackScales[index];
        return true;
    }
}
