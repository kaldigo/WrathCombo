# Queue substitutions and prepared actions

## Ninja reproduction

In the level 43 capture on 1.0.4.115, the 41 first signs split into 16 direct sends, 20 queues that started with a sign and five queues originally showing a weaponskill. Only the five substitutions lacked a matching MudraAccepted event. The queue kept its original input ID. The old submit condition therefore missed the new sign, and anti-Rabbit correctly refused subsequent ordinary weaponskills.

The replay hook now reads the sign actually sent and matches the original input's fresh preview. Matching accepted plans survive repeated button previews. Only the effect confirms the intent. If tracking is missing, either rotation button can use the live signs to continue a learned combination or release the existing result. A lost plan cannot uniquely identify a three-sign finisher from the first sign. Recovery favours a legal two-sign result in that case. Manual standalone signs and Ten Chi Jin keep their own paths.

Two other sequences selected Raiton but had zero hostile candidates. No extra enemy is pulled. A new valid target is required before the game's Mudra window expires.

## Other jobs

Reviewed the PvE selectors, native queue hook, SelectionRuntime, PreparationSequence, PveIntentRouting and PvP request handling. This is a code audit. The supplied capture only exercises Ninja.

| Path | Original finding |
| --- | --- |
| WHM, SCH, AST, SGE | Shared preparation records bind the intended spell and patient. Swiftcast raises also check the patient before sending. A changed queue can lose a new preparation record. Sage Eukrasia and multi-step healing actions warrant a replay with changed input. |
| DRG, MCH, BLU | Life Surge, Reassemble and Bristle track a specific follow-up. A substituted preparation can lose that pairing. No equivalent anti-Rabbit lock. |
| BLM, SMN, RDM, PCT | PreparedCast tracks an intended spell for Swiftcast or Triplecast. An unrecorded preparation can be consumed by a different spell. RDM resurrection also relies on recipient checks. |
| PLD, WAR, DRK, GNB, MNK, SAM, RPR, VPR, BRD, DNC, BST | No second Ninja-style submitted-sign tracker found. Ordinary combo, gauge and status checks can re-evaluate the next step. Shared combined-button area preference can miss a change when the actual send differs. |
| PvP | Separate request and recipient replay checks. A mismatch can invalidate a request. No PvE Mudra state is used. |

## Shared queue fix

Wrath keeps one unsent reservation separate from actions already sent. A retry that sends nothing leaves it intact. An unchanged preparation keeps the original patient. A substitution can use a fresh plan for that input and action within 500 ms of the preview. Wrath validates the recipient again and checks for an incoming raise. When the preparation becomes an ordinary attack, its replacement can use a validated enemy instead of the old self-target. Unmatched sends discard the reservation. Reservations expire after three seconds or on a context reset.

Only the native send promotes a queued preparation to a pending request. The matching effect confirms the follow-up. Combined-button mode follows the actual send and requires a matching action result for substitutions. Split inputs do not change combined mode. PvP keeps its separate request checks.

## Verification

- tests/RotationReview exercises each affected preparation family with substitutions in both directions, failed retries, recipient changes, context changes, stale previews, unrelated effects and completion.
- tests/TankPull exercises combined routing across the tank, melee and ranged cases above. Beastmaster has no combined AoE root and must not inherit the previous job's choice.
- tests/test_queued_recipient.py checks delivery with a live native queue. tests/test_ninja.py covers the original sign substitutions and recovery.

For live verification, compare Decision.QueueSent to Native.Send and the corresponding effect. Try a queued Swiftcast while changing party targets, Reassemble before Drill, and switching between a pack and a single enemy during the queue window. The automated cases simulate those state transitions. Only Ninja has a captured in-game reproduction.
