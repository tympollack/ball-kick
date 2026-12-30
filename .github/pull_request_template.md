## Tracker Reference

- **`external_ref_id`:** `TASK-BK-` <!-- Required: replace this placeholder with the exact ID from Tracker. -->
- **Claim lease respected?** (4h micro-chore / 24h standard task — see [CONTRIBUTING.md](../CONTRIBUTING.md))
  - [ ] Yes

## Summary

<!-- Short plain-language summary of what changed and why. -->

## Change Type

- [ ] Feature (`feat`)
- [ ] Fix (`fix`)
- [ ] Docs (`docs`)
- [ ] CI / Chore (`ci` / `chore`)
- [ ] Test (`test`)

## Verification Checklist

- [ ] `node scripts/check_boundaries.mjs` passes (zero `UnityEngine` imports in `src/SimCore/`)
- [ ] `node scripts/seed_mock.mjs` passes offline with `BALLKICK_MOCK_MODE=true`
- [ ] `node --test scripts/tests/*.test.mjs` passes
- [ ] `dotnet test --configuration Release` passes (if `SimCore` `.csproj` files were modified)

## Data, Security & Boundary Attestations

- [ ] **Zero fake data outside mock mode:** No hardcoded stats, players, or dummy leaderboards outside `BALLKICK_MOCK_MODE=true`.
- [ ] **Zero secrets:** No `.env`, API keys, keystores, or service tokens committed.
- [ ] **Zero raw binaries:** No unapproved `.fbx`, `.blend`, `.psd`, `.wav`, `.mp4`, `.unitypackage`, or build artifacts committed.
- [ ] **DCO sign-off:** Every commit includes `Signed-off-by:` (`git commit -s`).
- [ ] **Founder-only paths untouched:** Did not edit `.github/workflows/**`, `unity/Assets/Plugins/**`, `unity/Assets/Scenes/**`, `unity/ProjectSettings/**`, auth handlers, or migrations without founder approval.
