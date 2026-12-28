# Frontend Sonar baseline review

Source: actual local SonarQube baseline on PR #7 Git tree e55aeea0683bf88c292e339894035b5bbf1dc894 (126 frontend issues, 16 hotspots); remediation built on the formatted PR #9 candidate. Findings are mapped against source, not marked closed on Sonar; rescan required.

## Resolved in candidate (to verify via rescan)

- Reported duplicate IDs: CreateTask.vue, UpdateTaskComponent.vue (per-instance Vue useId), CreateCategory.vue (name/color), ResetPassword.vue (new/confirm). Unique label targets also verified across simultaneous dialog instances. Color swatches use buttons with aria-pressed; task checkboxes have a unique label and screen-reader name.
- 71 Web commented-code findings: removed only verified disabled legacy UI markup in Dashboard, Stats, Tasks, ForgotPassword, Profile. Retained meaningful explanatory comments. Removed unused CSS comment, identical duplicate .stamp rule; combined matching checked selector, removed style/keyframes with no behavior.
- Cognitive complexity: separated request creation, retry, response decode; quick/extended date, duration, and filter predicates; split insight rule groups preserving first-three order; split license collector path, manifest, notices and output while retaining secure reads.
- TypeScript: Sets, includes, function-signature emit declarations, globalThis, explicit assignment/return, re-export, loop, async or normal promise handling, context comments for intentional JSDOM observer stubs.
- Password fields now have names; correct current-password/new-password autofill values retained.
- Native section for heatmap, explicit CSS preserves visual spacing; remains keyboard-focusable for horizontal scrolling. Existing mobile ArrowRight and tooltip test verifies functionality.

## Findings that should not be "fixed" at cost of behavior

- Web:S6840 (5) dynamic Vue :type flips between password and text only when reveal is toggled. current-password (login), new-password (registration and reset) are appropriate standardized tokens; name added; don't replace with autocomplete=off or remove reveal. Rescan and verify browser semantics, review false positive if scanner still flags.
- Web:S6845: scrollable heatmap intentionally tabindex=0 to allow keyboard users to navigate its horizontal content, including Chromium mobile emulation. Native section gives semantic region. Do not remove tabindex; review scanner warning if remaining.
- css:S4662: @custom-variant dark (&:where(.dark, .dark *)) is valid Tailwind CSS v4 directive, required for current class-based dark mode. Do not disable Tailwind or change theme behavior merely to satisfy a generic CSS parser.
- PlaceholderTask checkbox replaced with noninteractive skeleton, aria-hidden; phase14 agent delegates this fix.

## Security hotspots, per finding

- S2068 (e2e/support/fixtures.ts): disposable test actor fixture used a fixed password; now generated per account from crypto.randomUUID, never used for production. Tests still contain deliberately synthetic credentials to verify forms. No secret in source.
- S2068 (authValidation.ts): constant passwordLengthMessage is UI text describing allowed length, not a credential. Review as not exploitable; no source suppression.
- S5852 (vite.e2e.config.ts): regex was extracting header lines from checked-in nginx config with unbounded whitespace matching; replaced with per-line trim and anchored single-token parser (no overlapping whitespace quantifiers). E2E runs strict CSP against same config; no external input.
- S2245 (Landingpage.vue, 7): Math.random selects decorative demo effects, colors, positions, fake card text, animation intervals and dimensions; animation IDs are only transient Vue keys, not authentication identifiers, tokens, access control, or secrets. Review as non-security-sensitive (not blanket replace with cryptographic RNG).
- S4036 (scripts/install-git-hooks.mjs, 3): fixed by selecting a known absolute system Git path with no invocation through PATH. Linux: /usr/bin/git or /bin/git; macOS /usr/bin/git; Windows standard Program Files Git. No shell. Unsupported custom/portable installations skip and give an explicit manual Git command. Existing custom hook configuration checked and not overwritten, CI skips setup; four Node tests include fake project PATH with zero executions, system paths per OS, existing hooks unchanged, and only local config changes. Actual Windows/macOS execution not verified here; trusted system path selection tests use synthetic inputs. Rescan and review residual tool warning if any.
- Dockerfile S6471/S6470 x2: delegated to container phase for actual rootless/copy review with tests.

No Sonar status edits made. No production data accessed. Remaining candidate findings must be verified by actual rescan; issue counts above are baseline mapping only.

## UI verification locations

Line ranges refer to this remediation candidate; subsequent formatting or merge may move them.

| Component (under Project/Frontend/focusUp/src) | Lines | Trigger / expected effect |
| --- | --- | --- |
| components/ui/CreateTask.vue | 100–194 | Tasks → + → click title, duration, date, difficulty or category labels. Each label targets its own field, even if another dialog exists. |
| components/ui/UpdateTaskComponent.vue | 103–195 | Tasks → edit → click the form labels. Focus stays in the selected task dialog. |
| components/ui/CreateCategory.vue | 71–120 | Tasks → new category → Tab to color, press Space. The swatch selects and exposes its pressed state. |
| pages/Auth/ResetPassword.vue | 166–178 | Open a valid test reset link, click the confirmation label; it focuses the confirmation field rather than the first password. |
| components/ui/TasksComponent.vue | 57–99 | Desktop and mobile tasks list: focus/select a task; each control has an accessible name. |
| components/ui/PlaceholderTask.vue | 9–12 | Task data loading: the skeleton remains decorative and no interactive fake checkbox is exposed. |
| pages/Stats.vue | 744–752 | On a narrow viewport, access the heatmap by keyboard and scroll with ArrowRight; semantics and layout are preserved. |
| components/ui/Filter.vue | selectQuickFilter | Choose an advanced filter then a quick filter: previous extended constraints are cleared and the selected quick filter remains active. |

Validate the existing interactions with Vitest and the production-bundle Playwright suite. This is not a complete WCAG 2.2 AA audit.
