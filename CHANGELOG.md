# Changelog

Developed by saelac with assistance from ChatGPT.

## 1.19.3

- Load full relationship data only for the selected run, except during legacy
  migration. Stream JSON writes and keep lookup indexes intact across saves.
  Protect newer save formats and prefer a valid primary over duplicate backups.
- Cache NPC identities, skip ambiguous custom names, and check only new NPCs
  against the roster during reconciliation. Retry initial application if the
  game is not ready at the end of loading.
- Score native and forced rumors only after the recipient receives the actual
  rumor. Canceled checks and reaction memories do not earn points.
- Share completed conversation snapshots between pair assessments. Require
  clear model decisions so missing or malformed answers cannot count as
  romantic rejections. Classify proposals using the exact exchange.
- Cancel stale reviews and pending proposals when eligibility drops. Keep
  unrelated model work from delaying a qualifying proposal until after a save.
- Correct Enemy lore, keep marriage knowledge associated with the right NPC
  when editing in reverse order, and report actual score changes after caps.
- Respect external relationship overrides after initialization. Suspension
  cancels queued reviews and proposals. Score-only changes no longer rewrite
  both NPCs' native relationship entries.

## 1.19.2

- Fix false missing-file errors and duplicate/recovery warnings for backups
  left behind when a run was renamed to include the player's name.
- Prefer an existing run over a leftover backup even if the backup has a
  newer timestamp. Genuine duplicate warnings now name the selected file.
- Recover backup-only runs without reading a nonexistent primary. Schedule
  repair for the next game save while keeping the last good backup intact.

## 1.19.1

- Recover orphaned per-run backups and validate legacy data before accepting
  it over a backup; disable persistence if neither legacy copy is readable.
- Limit sentiment assessment to a deep snapshot of the completed conversation;
  retain that snapshot for queued promotion reviews.
- Keep nonterminal promotion thresholds reachable at the score cap and repair
  legacy unreachable thresholds. Use overflow-safe score/retry arithmetic.
- Honor the configured Acquaintance baseline in every enrollment path and
  clamp initial and post-divorce scores to the configured bounds.
- Correct the native full-prompt wording for managed Enemies without changing
  unrelated authored Stranger relationships.
- Stop queued queries when disabled and give asynchronous requests explicit
  ownership so stale callbacks cannot clear newer queue locks after a reload.
- Validate multi-step proposal context before further queries; prevent
  overlapping proposal presentations and check only active participant pairs.
- Guard NPC-to-player proposal hooks and dialog continuation against save and
  conversation replacement; fix the proposer's pronoun in proposal generation.
- Include character context and the exact rejected proposal exchange in the
  permanent romantic-viability review.
- Suppress public relationship lore while a pair is externally controlled;
  invalidate pending assessments when editor control changes, including while
  the dynamic system is disabled.
- Cache NPC, pair, default-policy, and public-knowledge lookups; reconcile
  defaults on roster changes, scan daily decay once per day, and avoid repeated
  native relationship restoration while disabled.
- Process completed-day decay before recording today's contact and freeze the
  decay clock immediately on re-enable.
- Back off failed word-cloud generation (5–300 seconds) without starving other
  entries. Use a private RNG for lore ordering, not the gameplay RNG.
- Preserve NPC-wide exclusions for future custom NPCs in new policy snapshots.
- Normalize duplicate/null save entries and canonical pair ordering while
  preserving directional titles and rejection counts; repair legacy empty
  initialization records.
- Preserve the good backup after recovery, retain unreadable primary inputs,
  protect unrecoverable files from overwrite, prefer the newest duplicate run
  file, and fail closed if relationship storage cannot be read.
- Add a local regression runner covering core rules, persistence, API
  compatibility, and game patch targets. No additional runtime dependencies.

## 1.19.0

- Moved cross-faction rumor targeting and its BepInEx setting into the
  standalone Custom Rumors plugin.
- Dynamic NPC Relationships continues to award `RumorExchangeGain` for
  successful rumor deliveries, but no longer patches rumor generation or owns
  rumor-system configuration.

## 1.18.0

- Added the `Rumors.AllowCrossFactionRumors` BepInEx setting. It defaults off
  and conditionally bypasses Silverpine's faction filter for newly generated
  rumor recipients independently of the relationship-progression switches.
- Added a live button backed by that same CFG value to Runtime NPC Editor's
  existing Dynamic tab. No separate settings page is created.
- Confirmed that Acacia has no separate name-specific rumor filter; she follows
  the same configurable faction rule as other NPCs.

## 1.17.1

- Rebuilt against Modding Tools Menu 1.9.1 and its new
  `Saelac.Silverpine.ModdingTools` BepInEx identity.
- Declared Modding Tools 1.9.1 as the minimum supported framework version so
  BepInEx reports an outdated dependency instead of silently skipping or
  misloading the plugin.
- No relationship save schema, configuration key, or gameplay behavior was
  changed.

## 1.17.0

- Added save-scoped, opt-in NPC relationship progression from Enemy through
  Married.
- Added neutral, positive, and negative conversation assessment with guarded
  promotion queries.
- Added in-dialog NPC marriage proposals, marriage/divorce world knowledge,
  romantic rejection ceilings, and polygamous spouse titles.
- Added stable custom-NPC identity handling and per-run persistence tied to
  normal game saves.
- Added optional Runtime NPC Editor controls and public NPC-to-player proposal
  integration hooks.

Public releases are built in optimized Release configuration without debug
symbols.
