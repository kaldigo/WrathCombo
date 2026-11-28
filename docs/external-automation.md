# Accord-managed external requests

When Accord.ExternalAutomation.v1 is registered, validated legacy SetAutoRotationState requests are forwarded to Accord. Only Accord's selected engine may affect its saved automation intent; an inactive Wrath engine returns IGNORED and does not register an independent auto-rotation override. Readiness and state queries describe Wrath's eligibility under Accord. Neither this adapter nor callers can change Accord's selected engine.

Other valid leased job/combo/auto-rotation configuration writes are acknowledged without mutation, preserving Accord's saved permissions and avoiding caller retry storms. Registration, invalid-lease/blacklist checks and lease release remain intact. Without Accord the original paths remain in use, subject to existing ownership/recovery gates.

This covers BOCCHI's Wrath backend and AutoDuty's Wrath backend, including AutoDuty All-mode readiness probing. Public commands, manual actions, BossMod movement and settings transaction APIs are unchanged. The adapter performs no caller stack walks and no config writes. Its transport is identical to the RSR adapter.

See the paired client docs/external-automation.md for endpoint schema, duplicate-request policy, integration limitations and native acceptance steps. The client integration harness executes these production setters/guards, in addition to the normal paired compatibility suite.
