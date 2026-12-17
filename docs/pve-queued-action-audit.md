# Queue substitutions and prepared actions

## Ninja reproduction

In the level 43 capture on 1.0.4.115, the 41 first signs split into 16 direct sends, 20 queues that started with a sign and five queues originally showing a weaponskill. Only the five substitutions lacked a matching MudraAccepted event. The queue kept its original input ID. The old submit condition therefore missed the new sign, and anti-Rabbit correctly refused subsequent ordinary weaponskills.

The replay hook now reads the sign actually sent and matches the original input's fresh preview. Matching accepted plans survive repeated button previews. Only the effect confirms the intent. If tracking is missing, either rotation button can use the live signs to continue a learned combination or release the existing result. A lost plan cannot uniquely identify a three-sign finisher from the first sign. Recovery favours a legal two-sign result in that case. Manual standalone signs and Ten Chi Jin keep their own paths.

Two other sequences selected Raiton but had zero hostile candidates. No extra enemy is pulled. A new valid target is required before the game's Mudra window expires.

## Other jobs

Reviewed the PvE selectors, native queue hook, SelectionRuntime, PreparationSequence, PveIntentRouting and PvP request handling. This is a code audit. The supplied capture only exercises Ninja.

| Path | Finding |
| --- | --- |
| WHM, SCH, AST, SGE | Shared preparation records bind the intended spell and patient. Swiftcast raises also check the patient before sending. A changed queue can lose a new preparation record. Sage Eukrasia and multi-step healing actions warrant a replay with changed input. |
| DRG, MCH, BLU | Life Surge, Reassemble and Bristle track a specific follow-up. A substituted preparation can lose that pairing. No equivalent anti-Rabbit lock. |
| BLM, SMN, RDM, PCT | PreparedCast tracks an intended spell for Swiftcast or Triplecast. An unrecorded preparation can be consumed by a different spell. RDM resurrection also relies on recipient checks. |
| PLD, WAR, DRK, GNB, MNK, SAM, RPR, VPR, BRD, DNC, BST | No second Ninja-style submitted-sign tracker found. Ordinary combo, gauge and status checks can re-evaluate the next step. Shared combined-button area preference can miss a change when the actual send differs. |
| PvP | Separate request and recipient replay checks. A mismatch can invalidate a request. No PvE Mudra state is used. |

## Shared risk and next test

PreparationSequence.QueueSent binds a source only to a pending decision with the same action. If a queued weaponskill becomes a preparation, no matching plan may exist. A displaced queued decision with source zero may also remain eligible for a later matching effect before expiry. Test both directions with a different recipient, a rejected repeat and an intervening manual cast. Do not copy the newest hotbar target into a pending raise. This release limits runtime changes to Ninja.

Regression coverage lives in tests/test_ninja.py, including the five substitutions, base/combo IDs, alternating controls, expiry, lost previews, level sync, missing target retries and all 32 ordinary helper combinations.
