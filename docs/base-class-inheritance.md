# Base-class rotation inheritance

Wrath's providers and Accord's settings/hotbar setup already identify base classes
with their upgraded jobs. The newer runtime selectors must use that same family
identity (`Options.Job`) when choosing job logic, rather than requiring the job
stone's raw class/job ID.

| Class | Rotation/settings family |
| --- | --- |
| Gladiator | Paladin |
| Pugilist | Monk |
| Marauder | Warrior |
| Lancer | Dragoon |
| Archer | Bard |
| Conjurer | White Mage |
| Thaumaturge | Black Mage |
| Arcanist | Summoner |
| Rogue | Ninja |

Arcanist remains a damage class. It does not enter Scholar's healer automation.
Its existing Summoner automatic-raise permission also applies to learned
Resurrection, including the configured healer-only recipient restriction.

Conjurer now enters the shared White Mage selection path in both manual and
automatic modes. This replaces the separate manual-only Conjurer damage-support
patch. Party-based ST/AoE recovery, urgent saves, preparation ownership,
predictive cast safety, pending healing, targeting and action exclusions follow
the same code as White Mage. Damage-button healing still requires its existing
inclusion/support permissions; dedicated manual healing retains its intent.

Family identity also applies to shared caster alternatives and preparation,
protection intent routing, tank Pull selection and FATE stance restoration.
Automatic pickup respects enemies already held by Gladiators and Marauders as
well as job tanks. Positionals use the job family's action table while retaining
the actual class/job ID in the cached selection context.

Family selection grants no abilities. Native learned-action, quest, level, MP,
cooldown, targeting and execution checks remain authoritative. Raw class/job IDs
remain in diagnostics and context invalidation, so equipping a job stone still
invalidates an earlier class's decision. Class-specific quest handling remains
in the content selectors.

Validation compiles production Options, runtime feature gates, healer readiness,
basic-heal choice, tank action mapping and automatic-raise eligibility against
controlled game boundaries. Coverage includes all nine class/job pairs, disabled
features, managed healing preferences, PvP isolation, locked skills and explicit
action exclusions. Expanded production healer-routing, party snapshot and
positional suites cover Conjurer and the base melee classes. Full build and
regression checks remain required; native gameplay acceptance is separate.
