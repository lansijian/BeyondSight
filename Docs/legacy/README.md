# Legacy documents (carried over)

These files come from the private development repository of the Q197 baseline. They are kept because they
explain things the code does not say by itself. They are **historical records, not current status**:
they describe the project on the date printed in them and are not updated here. For the current state read
`../DEVELOPMENT_STATUS.md`.

| File | What it is | Date |
|------|------------|------|
| `RULES_PROVENANCE.md` | Where the rules core came from and every patch applied to it (P1-P14), with the reason and the tests for each | 2026-11-28 |
| `PROJECT_LOGIC.md` | The game's rules as they map onto the GDD (core loop, waves, rifts, upgrades) | 2026-11-25 |
| `ART_CONVENTIONS.md` | Scale, axes and pivot conventions between Blender and Unity, as measured | 2026-11-22 |

Two things were changed when copying, and nothing else:

- Local absolute paths (a design document on the developer's disk, the place of an offline backup bundle)
  were replaced by a neutral description. No code, number or rule was touched.
- Nothing was removed for content. The files still point at `Evidence/...` folders, at
  `Docs/VERIFICATION_LOG.md`, `Docs/OPEN_DECISIONS.md` and at build folders. None of those are part of
  this repository: the evidence folders, the verification log and the decision log stayed in the private
  development repository. A path that does not resolve here is expected.
