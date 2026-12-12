# Pull and moving tank gathering

Manual Pull uses a cached local pack snapshot, refreshed on press. It prefers the
basic AoE when a nearby pair needs tagging, independently of an older enemy target
farther away. A close selected enemy still permits the original single-enemy AoE
tag. A local pack already chasing the player does not prevent ranged tagging of
the next pack.

Without a valid selection, Pull can acquire an untagged enemy within native action
range and line of sight in the forward 120-degree cone. While moving, a selected
enemy already chasing the player no longer pins acquisition to the previous pack.
A selected untagged enemy remains the preferred ranged recipient. Automatic
acquisition excludes bosses and enemies held by another tank, including party,
alliance and base-class tanks. Deliberately selecting a protected enemy remains
the player's manual override; it does not authorize collateral against other
protected enemies nearby.

Action choice ignores transient GCD/cast locks but retains native learned-action,
resource, range and exclusion checks. The exact chosen action and recipient go to
native UseAction, which owns its normal queue window. Outside that window a press
can still be rejected by the game; it is not changed into ranged ST or Provoke.
An accepted native queue is recognized even if UseAction returns false. The
existing external queue path preserves its action and recipient on replay.
Provoke remains available when the normal ranged action is genuinely unavailable.

With Auto role mechanics enabled, the combined rotation
uses its ordinary AoE provider for a local pair while the tank is moving. A scoped
nearby evaluation recipient prevents old-target range checks from forcing ranged
ST. The job's existing rotation, resource and mitigation decisions still run.
Stationary and split controls retain their existing policies. Full automation
retains its stricter idle-pack and party/alliance collateral rules. Manual Pull
itself does not require the Auto role mechanics toggle.

The snapshot is cached per framework frame, player, actual class/job and territory.
Presses refresh it before submitting. Detailed logs record Pull action, execution
recipient, evaluation enemy, selection reason, accepted/queued state and queue
recipient. `Tank.Pull.Gathering` records the nearby evaluation context at most once
a second.

Production-linked tests cover all four tank kits, distant and missing selections,
already-tagged previous packs, forward acquisition, normal queue timing, native
queue acceptance, locked/excluded actions, toggle permissions and protected
targets. Separate production evaluation checks ensure the gathering recipient is
scoped and retained. These checks do not replace native dungeon validation.
