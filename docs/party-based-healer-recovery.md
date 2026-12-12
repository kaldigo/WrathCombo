# Party-based healer recovery

Automatic recovery and healing included in damage controls choose single-target or
area healing from nearby party needs for White Mage, Scholar, Astrologian and Sage.
The damage control's ST/AoE identity no longer dictates the healing choice. Dedicated
manual healing controls retain their selected intent.

Conjurer uses the White Mage path with its actually learned actions; see
[base-class inheritance](base-class-inheritance.md). There is no separate
manual-only Conjurer recovery selector.

The party snapshot counts eligible, living allies within the job's group-heal
radius, including hitboxes and pending healing. It excludes out-of-party NPCs,
unhealable actors and unreachable party members, while retaining actual Duty Support
party members. Two injured nearby allies in a light party, or three in a full party,
prefer area recovery; injured means below 90% after pending healing. Existing
action thresholds, resources, cooldowns, recipient validation and preparation
ownership still decide which action can actually be used. These counts choose a
recovery path, rather than independently ordering a heal.

Urgent single-target saves run before routine group recovery. Healing inclusion,
Auto support, GCD-healing permission and explicit action exclusions continue to
apply. Both native split rotation roots and Accord controls use this routing.
Simple modes reuse their job toolkit through the shared validated recipient and
preparation paths. Their automatic recovery does not initiate unrelated card draw
or fairy sacrifice, and protection actions retain their own permission.

Auto support may select White Mage Asylum for recovery or a qualifying forecast
without enabling the legacy Asylum presets. It still requires the action to be
learned and available, ground targeting permission, stationary positioning,
appropriate weave timing, and a valid safe ground placement. Per-input action
exclusions remain authoritative. Managed settings are not rewritten on upgrade.

The nearby-party snapshot is cached once per framework frame, player and job.
Detailed diagnostics sample `Decision.Healing.PartyNeeds` at most once a second,
recording radius, eligible count, injured count, average pending-adjusted health
and chosen recovery shape.

Validation includes production party snapshot and Asylum permission checks,
production shared/Sage dispatch checks across all four healers, native/manual
input classification, urgent-save ordering, GCD permissions, pending healing,
range and invalid-recipient cases. The normal build runs the PartyHealing suite
alongside existing rotation, tank, Red Mage, positional and Accord compatibility
checks. In-game healing quality still needs observation after deployment.
