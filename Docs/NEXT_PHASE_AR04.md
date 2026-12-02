# Next phase — AR04: requirements (not started)

Recorded on 2026-12-02, after the user had worn Rokid AR Studio, played version 8 and been satisfied with the
overall experience. This document holds **requirements only**: nothing here was designed, coded, measured or
balanced in the M01 consolidation. The game's play, interface, rules, numbers and the interaction accepted on
the device are unchanged by this document.

Status words are those of `AGENTS.md`. Nothing in this document is STARTED.

## How AR04 is to begin

1. Review what exists before anything is made: `GameState.cs` (rules), `GameCommand.cs` (commands),
   `Battlefield` (the gates, the lanes, the permitted pairs), `BattleController.Spatial.cs` (what the room
   interface may ask of the battle) and the AR interface (`Runtime/Ar`, `Runtime/Spatial`). A mechanism that
   exists is not built twice.
2. Every rule change goes with a measurement by the balance simulator (`Tools\sim`) and keeps the PC game's
   standard battle hash `aa7b506143cf` unless a rules change is intended — then the hash changes on purpose
   and is recorded.
3. The device's field of view is not measured. Anything drawn over the battlefield is laid out by angles
   against 44° across and 25.8° up and down first, and rendered through that field of view
   (`SpatialScreenshotTests`) before it is tried on the device.

## P0 — Health and battle information on the AR battlefield

The user's feedback: AR has no health bars on the battlefield's units.

To design:

- Enemy health bars.
- The Boss's health bar on the field (the HUD already shows *决战 · 断界将 n %* with a bar since AR03-H4).
- A guard's damaged state.
- The core's life feedback on the field (the HUD already shows the core's life with a bar).
- Different display when a unit is near or selected.
- Readability in the AR field of view (about 44° across, 26–28° up and down).
- No crowd of bars covering the battlefield: what is shown when, how many at once, at what distance.

What exists to start from: the PC HUD draws enemy and guard bars (`Runtime/Battle/HudDraw.cs`), not on a
spatial launch; `ArSnapshot` carries `Slots[].Hp01`, `BossHp01`, `CoreHp`, `EnemiesAlive`.

## P0 — The six rift gates as the core strategic mechanism

The six rift gates (裂隙传送阵) are to become the core of the strategy, not decoration or a plain redirect.

What the rules do today (read in `GameState.cs` on 2026-12-02, so that nothing is built twice):

- One link is open at a time, **from an outer gate to an inner gate** that the wave's chart allows
  (`IsLinkAllowed`; `RulesConfig.riftChartMode`: the fixed table, or a chart rolled per wave from the seed —
  `Permutation`, `Cycle`, `CrossLane`, `AnyLane`).
- A link can be opened only during a wave; it costs `riftCost` energy, stays open `riftDurationS`, and the
  next one waits `riftCooldownS`; the upgrade 长联 makes it last longer; `SealRift` closes it early.
- Commands: `SelectRiftEntry`, `SelectRiftExit`, `ActivateRift`. Enemies that pass the entry are carried to the
  exit (`Redirects` in the result).
- So "carry a lane's enemies over to another lane" **exists**. A transfer towards the core's side, a transfer
  backwards, two links at once, a choice of who is carried — none of these was found; the review confirms it.

To research (design options and their rule changes, then a decision by the user):

- Carry one lane's enemies to a place **in front of** another lane.
- Move enemies that are already close to the core **back behind** the lines.
- Make the enemies' path longer.
- Funnel enemies into a zone of heavy fire.
- Separate dangerous enemies from common ones.
- Produce a real trade-off against the player's own layout.
- Create decision pressure through cost, cooldown and a window of opportunity.
- Deepen the play through the player's judgement of risk, expectation and the game's answer.

First deliverable: a review table (what exists / what is missing) and two or three candidate mechanisms with
their measurements; then the user's choice. No rule is changed before that.

## P1 — Taking over a guard (kept from the roadmap; not started)

The player aims a guard's weapon and fires it, beside the guards that fire on their own. The rules have no
command for it today (`CommandType` has none).

## P1 — Balance and attack presentation (not started)

The core's range, the attack effects, the combinations of guards, the enemies' animation, the experience of
the Boss fight.

## Not in AR04

Plane detection and persistent anchors, the store release and its signing key, the dedicated tests of frame
rate, heat and stereo rendering, hand tracking and two-hand gestures (they are not in the game).
