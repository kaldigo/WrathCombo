# Positional feed correctness — 10 December 2026

Inspected the actual public Avarice ZIPs from the official Puni feed, without
installing or executing their assemblies. Stable 2.2.0.13 lacks the Wrath hint
consumer. Testing 2.2.0.15 contains it and expects our existing seven-field
`WrathCombo.GetUpcomingPositionalHint` snapshot and `OnUpcomingPositionalHint`
event. Its RSR event name and rear/flank byte values also match our RSR source;
that consumer carries no target ID or expiry for RSR hints. GitHub's 2.2.0.14 project version is not a published package version.

## Producer corrections

The shared completed rotation evaluation now supplies the selected positional
GCD and its resolved enemy, including the GCD planned behind an oGCD. Independent
per-job lookahead reporters no longer publish the live hint. Supported jobs are
Monk, Dragoon, Ninja, Samurai, Reaper and Viper; action mappings include upgrades.
The hint describes one upcoming GCD. Positional oGCDs are outside this contract.

Passive updates of both hotbar icons cannot fight over the output: the default
manual preview uses ST; an automatic route or manual press selects the active
route. Hints are cleared for non-positional results, Wait/rejected actions,
excluded attacks, True North, PvP, death and invalid/changed targets. Only a new
resolved selection renews the 500ms validity. Facing/satisfaction can update
without renewing or retargeting a prediction. No rotation priorities change.

## Hint lifetime and diagnostics

Only matching PvE damage inputs can update a hint. A confirmed local spell or
weaponskill consumes or supersedes it. Identical previews have a deadline of
one GCD (floor 2.5 seconds) plus 500 ms. An unplanned weave can retain a fresh
hint within its existing 500 ms lifetime. Facing updates and polling do not
renew either deadline. A 500 ms guard absorbs stale previews after confirmation.

Detailed logging records `Positional.Hint` on changes, with reason, action,
target, direction, angle, satisfaction and input context. The Avarice fork
suppresses combo fallback while Wrath IPC is enabled and responds. An explicitly
enabled RSR source still runs after Wrath. Unmodified Avarice behaves as below.

## Consumer limitations — remain outside this producer fix

The decompiled 2.2.0.15 consumer tries Wrath, then RSR, then its own combo rules.
An available Wrath provider returning null is treated as absence of a hint,
not an authoritative instruction to draw nothing. Therefore Avarice can still
show its own guess when the selected GCD has no positional. The same consumer
also gives Wrath precedence without consulting Accord's selected automation
engine. Correcting our output cannot resolve either consumer policy.

A consumer change should distinguish provider unavailable from authoritative
no-positional, select the intended source, retain recipient binding and clear
on expiry. Do not publish fake rear/flank data to work around fallback. Accord
must not modify a loaded Avarice configuration file or let it change engines.

## Validation

The focused harness compiles the production IPC service, selection tracker and
pinned public wire type. It covers all 21 mapped positional GCD IDs across six
jobs, upgraded actions, stale polling, live facing, recipient/job/player changes,
ST/AoE arbitration, oGCD planning and negative cases. Native acceptance remains
separate: this does not prove every visible Avarice overlay correct.
