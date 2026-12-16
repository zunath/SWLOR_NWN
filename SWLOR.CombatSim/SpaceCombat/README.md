# Space combat mode

`dotnet run --project SWLOR.CombatSim -- space <scenario.json> [--runs 300] [--seed 1] [--out report.md] [--json results.json]`

Runs a ship-vs-ship fight (rules: `SWLOR.Game.Server/Readmes/SpaceRevampPlan.md` sections 5, 7, 8 and 9). Every number is a scenario input; only the shared ground formulas (`Combat.CalculateHitRate`, `CalculateDamageRange`, `CalculateCriticalRate`) are constants. Run `n` uses seed `seed + n`. The example under `Scenarios/Space/` uses placeholder numbers.

## Scenario keys

Unknown keys are rejected. Names and enum values are case-insensitive.

- Scenario: `name`, `description`, `durationSeconds` (120), `timeStepSeconds` (0.1), `sizeHitPenaltyPerStep` (whole percentage points), `sizeDamagePenaltyPerStep` (0-1), `criticalRateMinimum`, `criticalRateMaximum` (override the ground 5-50), `pvp` (both sides are players: the PvP damage ramp, `PvpCombatRules.DamageIncreaseSteps` by fight time, raises every ship hit, splash and damage-over-time tick ahead of the shield and hull, and Blind lasts half as long; ship repairs are not heals, so the PvP healing cut does not apply), `attackers`, `defenders`.
- Side: `name`, `passive` (fires no weapons or abilities; repairers still run), `ships`.
- Ship: `name`, `count`, `size` (Small, Medium, Large, Capital), `maxHull`, `maxShield`, `maxCapacitor`, `shieldRegenPerSecond`, `capacitorRegenPerSecond`, `attack`, `accuracy`, `defense`, `evasion`, `resistances` (`em`, `thermal`, `explosive`, -100..100), `damageBonusPercent` (`em`, `thermal`, `explosive`: the ship's outgoing damage percent), `damageDealtPercent`, `damageTakenPercent`, `criticalRatePercent`, `criticalDamagePercent`, `energyRepeatedHitDmg` and `energyRepeatedHitMaxDmg` (Sustained Fire: each weapon owns its stacks, shared as `SpaceRepeatedHits.GetShare`), `launcherSplashChance` and `launcherSplashDamage` (Proximity Warheads), `saturationExposedDefensePercent` (Saturation Fire), `pilot` (`agi`, `per`, `vit`, `wil`, `mgt`, `maxStm`, `stmRegenPerSecond`), `weapons`, `repairers`, `passives`, `abilities`.
- Weapon: `name`, `family` (Energy, Launcher), `damageType` (EM, Thermal, Explosive), `dmg`, `rank` (0-50), `cycleSeconds`, `capacitorPerCycle`, `attack`, `accuracy`, `size` (the ship's size when omitted), `shieldBypass`, `ignoreSizePenalty`, `shieldDamageMultiplier`.
- Repairer: `name`, `target` (Hull, Shield), `amountPerCycle`, `cycleSeconds`, `capacitorPerCycle`.
- Passive: `name`, `hull`, `shield`, `defense`, `evasion`, `resistances` (added to the ship's).
- Ability (a one-press burst): `name`, `weapon` (a fitted weapon whose shot it borrows), `bonusDmg`, `shots` (1; Double Shot fires 2), `cooldownSeconds`, `capacitorCost`, `stmCost`, `dots` (each `name`, `damage`, `damageSpread`, `periodSeconds`, `durationSeconds`: damage over time on each ship hit, refreshed in place), `blindSeconds` (Blind on a hit: half the target's landed shots miss), `areaLauncher` (counts toward Saturation Fire).

## Behaviour worth knowing

- Weapon and repairer cycles are anchored to the fight start (cycle n is due at n x period) and fire at the first living enemy. A cycle the capacitor cannot pay for is skipped, not delayed. A burst ability waits until its cost can be paid, then starts its cooldown.
- Ships alive at the start of a step all act in it, so ships that destroy each other in one step both fire. A time to kill is the time of the killing shot (a kill in the first step is 0 s).
- Per shot, in `Space.RollWeaponShot`'s order: hit (accuracy against evasion, minus the size penalty), critical (the ship's `criticalRatePercent` is the formula's modifier), Sustained Fire DMG, damage range and roll (whole points), critical damage percent, damage-dealt percent, then rolled x size damage penalty x (1 + damage bonus % / 100) x (1 - resistance % / 100), rounded half away from zero with a 1-damage minimum, then the target's damage-taken percent, then shield and hull. The stages call `SpaceCombatMath` where it has them.
