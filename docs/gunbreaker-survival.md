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
