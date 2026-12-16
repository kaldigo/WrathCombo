# Frontline and Crystalline Conflict review

Reviewed the 21 PvP selectors, their stored integer settings, preset gates and shared execution paths. This is a source audit. Live map collision, actual facing at dispatch and server timing still need a match test.

| Jobs | Movement and settings findings |
| --- | --- |
| DNC | En Avant was disabled in managed selection. Evaluate facing, landing, pressure, reserved charges and unspent enhancements. Use the last unreserved charge to build a chain or burst. Curing Waltz uses the persisted DNCWaltzThreshold key. |
| RDM | Displacement was disabled too. Evaluate the backward landing and retain the stationary option and reserve. Corps-a-corps uses the targeted approach policy. |
| PLD, WAR, DRK, GNB | Intervene, Onslaught, Plunge and Rough Divide already have targeted approach checks. Primal Rend uses the shared engage check. Apply movement risk to automatic decisions only. |
| MNK, DRG, SAM, VPR, NIN | Thunderclap, High Jump, Soten and Slither use targeted checks. Raiju uses the engage check. Give an unset Life of the Dragon duration the slider minimum of two seconds. |
| WHM, SMN | Seraph Strike and Crimson Cyclone use targeted checks. Leave follow-ups and manual actions available. |
| RPR | Arcane Crest reads RPRPvPArcaneCircleOption. Immortal Sacrifice has a separate stack setting where zero is valid. |
| BRD | Use one charge for an unset Harmonic Arrow minimum. Preserve configured charge settings. |
| SCH, AST, SGE, MCH, BLM, PCT | No equivalent blanket movement veto or missing positive slider minimum found in the inspected paths. No new movement added. |

Managed Curing Waltz and Arcane Crest fall back to 55% HP or 75% under pressure when the stored value is zero. Positive values remain authoritative. No config migration. The directional check samples ground and nearby players and cannot predict temporary map hazards.

## In-game checks

- Compare an open lane with a wall, a drop and a crowded landing. Verify a manual movement action remains usable. Check PvP.Dash and PvP.Submission.
- Check enhanced Dancer attacks before another dash or Honing Dance. Verify the reserve and a non-default healing threshold.
- Reproduce a rejected action. A changed target, action or game status should be eligible immediately. Manual input clears the retry delay.
- Finish a match while in combat. Confirm automatic submissions stop at results and resume in a new match.
