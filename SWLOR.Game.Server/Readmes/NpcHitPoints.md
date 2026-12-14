# NPC Hit Points

Required reading before adding creatures, restatting them, or changing NPC HP code.

- A stat skin's `NPCHP` is the creature's final maximum HP.
- NWN adds Vitality, Toughness, and Epic Toughness on top of a UTC's `HitPoints`. Never write `NPCHP` to UTC `HitPoints` or pass it to `ObjectPlugin.SetMaxHitPoints`.
- In the UTC, set `CurrentHitPoints` and `MaxHitPoints` to `NPCHP`, and `HitPoints` to `NPCHP` minus those bonuses.
- Apply runtime HP budgets only through `Stat.SetNPCMaxHitPoints`, after Vitality is final.
- Gear HP on an NPC is rebuilt, never kept as a total: `Stat.RefreshNPCMaxHitPoints` sets the maximum to the skin's `NPCHP` (or, without one, the maximum recorded in the `NPC_BASE_MAX_HP` local before gear was first counted) plus the `HPBonus` on worn gear. It runs at spawn (`LoadNPCStats`) and after every HP gear change, including one a DM makes while possessing the creature. Never write gear HP into `NPCHP`: copies and DM-saved creatures keep the skin, and a script-written `NPCHP` above 1000 does not fit `iprp_npchp`.
- Only a droid's spawn writes `NPCHP` by script. On any other NPC, a script-written `NPCHP` (subtype -1) is a gear total the old code left on a saved creature; `LoadNPCStats` replaces it with the skin blueprint's budget, the creature blueprint's base HP, or (when a DM changed its levels or skin) its native maximum minus the worn gear HP the old code had added.
- After adding or restatting creatures, run `powershell -ExecutionPolicy Bypass -File tools/NormalizeNpcHitPoints.ps1` (`-CheckOnly` to audit). `NPCEnemyBalanceAuditTests` guards the result.
- The engine reads current plus temporary HP as a 16-bit value: totals above 32,767 wrap negative and the creature reads as dead. Keep HP budgets and temporary-HP grants under that limit.
- Native `GetCurrentHitPoints` includes temporary HP. Compare base HP with `ObjectPlugin.GetCurrentHitPoints` before calling `SetCurrentHitPoints`, or shielded creatures heal for free.
