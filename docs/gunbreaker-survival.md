# Gunbreaker survival policy

This testing change applies to managed Gunbreaker PvE ST/AoE providers and the
automatic runner. Other tanks and unmanaged Wrath retain their existing policy.
Native/direct manual Corundum and Superbolide remain available.

## Permissions and priorities

- Auto mitigation controls defensive actions, including last-resort Superbolide.
- The existing short-defense preference controls automatic Stone/Corundum.
- Auto support and tank self-recovery permission control recovery and HP potions.
  Variant Cure also retains its preset permission. Route exclusions are honored.
- Routine healthy two-enemy packs no longer spend Corundum by themselves. An
  attributed imminent buster, low health under attack, significant observed ongoing
  loss, or a lethal forecast can justify use. Other mitigation remains available.
- In an entered unrestricted duty without level sync, hold Stone/Corundum for a
  predicted lethal hit on a living party member. The actual entered-duty snapshot
  is used, not the current Duty Finder checkbox. Self survival overrides this
  reserve. With no living ally, ordinary self-use is available again.
- For a lethal self forecast, evaluate sufficient Corundum, other mitigation,
  legal direct recovery and usable HP potions before Superbolide. Combinations
  must fit their landing times plus successive ability locks before impact.
  An unmeasured direct heal is attempted only with time left for the fallback.
  A merely ready or insufficient potion/HoT does not delay the invulnerability.
  Great Nebula's maximum-HP increase is included. Known magical casts may use
  Heart of Light; an interrupt can remove a single lethal cast when Auto role
  mechanics permits it and observed ongoing damage remains survivable. Reprisal
  is credited only when relevant enemies are in its range. Multiple GCD recovery
  actions retain GCD spacing; potions use a conservative 1.1-second item window.
- Superbolide is available in all PvE content, not only unrestricted duties. A
  confirmed use (including manual use) prevents another automatic use in the
  same continuous combat. Temporary maximum-HP changes do not clear that guard.

## Forecast evidence and limits

BossMod supplies timing, not numerical damage. Native targeted casts, known
raidwides, party stack markers, and bounded observations of HP loss work without
BossMod. Repeated damage is learned per enemy/action/recipient and expires after
two minutes; context changes reset observations. Known GNB reductions and Rampart
are normalized when learning and applied again for prediction. Other mitigation
and mechanic-specific damage formulas are not fully modeled.

For a recognized stack on a party member, use its action-sheet radius to include
nearby party participants. When the same recipient has an observed shared hit,
scale the estimate by observed hit participants versus current sharing count.
With no known radius, retain only the marked recipient and do not guess sharing.
Mechanics with unusual split rules can differ from this estimate.

An unseen one-shot cannot be reliably predicted. Neither a stack marker nor a
tankbuster marker alone is treated as numerical proof of lethality. HP loss is a
short-term estimate, and observed healing amounts are not a complete simulation
of future recovery. This is a best-effort survival policy, not a guarantee that
every lethal mechanic or possible alternative can be identified.

HP potion identification follows RSR's existing medicine category/filter and
ItemAction data schema. NQ/HQ amounts are evaluated separately against inventory,
native item status and self maximum HP. Consumable metadata is cached; cached
availability is rechecked before selection/execution. No live configuration is
rewritten by development tools.

## Diagnostics and verification

`Tank.Gunbreaker.Survival` records the self and party risk estimates, reserve state,
permissions, candidate alternatives and landing times, chosen action/recipient,
and confirmed-use guard. Decisions are sampled once per second and on action or
recipient changes. `Tank.Gunbreaker.Potion` records actual item submissions.

The production selector and forecast replay covers reserve/self exceptions,
recipient retention, permissions, insufficient/late alternatives, multiple-action
saves, unknown casts, observed damage, mitigation, sustained pressure, and stack
sharing. The shared tank suite continues to validate other tank behavior. Native
acceptance remains separate and is the reason this release is testing only.

## Confirmed HP and cast attribution follow-up

The survival snapshot now uses a bounded confirmed-effect HP journal. Damage
(including blocked/parried hits) and healing update it immediately, identified by
server sequence, recipient and effect index. Native HP catch-up reconciles matching
effect prefixes, and available EffectResult acknowledgements confirm recipient HP.
Already-applied effects and duplicate packets are not added twice. Unknown native
changes and expired evidence fall back to native HP rather than inventing another
loss. This journal is independent of the optional opcode table.

Native SetHP effects are separate from damage. A scripted HP-to-one effect updates
effective HP and resets the observed-loss trend. It does not imply another 99.99%
hit is coming, so that drop alone cannot justify Superbolide. Independently predicted
real follow-up damage remains eligible, and self-recovery can see the low HP without
waiting for its delayed presentation.

Visible cast warnings are observed even outside a usable action window. A
different-ID result or nearby untargetable combat/helper NPC may be associated
only with one unambiguous recently completed warning. Auto-attacks, interrupted
casts, distant/unknown helpers and competing warnings are rejected. Prediction
requires that component to appear in the two latest independent completions of
that warning. Alternating outcomes are not summed into an imaginary guaranteed
attack. Associations are bound to the warning actor, action and observed recipient;
they expire and reset on encounter/level changes. Great Nebula's temporary max-HP
change rebases HP evidence without discarding validated cast associations.

Once learned, a warning can predict the recipient's damage before HP falls,
including a boss cast whose damage comes from a different helper/action ID. It
does not provide foreknowledge of a mechanic that has never been observed, and
ambiguous mappings intentionally remain unavailable. The reserve still requires
a lethal estimate, not merely a visible cast.

`Tank.Gunbreaker.HealthEffect`, `.ScriptedHealth` and `.Attribution` record effective
versus native HP, the server effect identity, association candidates, rejection or
confirmation reason, and usable learned components. Full damage values/flags and
cast targets are included in detailed captures so attribution can be reviewed.
