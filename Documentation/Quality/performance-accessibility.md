# Performance and accessibility verification

Scope: FocusUp, development and pre-release verification. These checks are not production measurements, and automated accessibility checks do not establish WCAG conformance.

## Local API performance (k6)

Requirements: .NET 10 SDK, Python 3, curl, Bash and [k6](https://grafana.com/docs/k6/latest/). From the repository root:

```bash
Project/quality/performance/run-local.sh
# Faster wiring check; not the release performance gate:
FOCUSUP_K6_SMOKE=1 Project/quality/performance/run-local.sh
```

The wrapper refuses an occupied loopback port, builds the real backend and starts the existing disposable E2E host on 127.0.0.1:5167, creating an isolated SQLite database and file mailbox. It waits for its own process and API, then removes the process and its temporary data. The benchmark has no remote target argument; never run this load against production, real accounts, or a shared database.

The seed uses five synthetic users, one category per account, 20 tasks per user and ten completions per user (100 tasks and 50 completions total). It measures authenticated GET traffic, not seed operations or internet latency. Each iteration rotates two ordinary reads (tasks, categories, dashboard, account) and one statistics read (summary or productivity over 90 days), with 2 iterations/second for 180 seconds, 5 preallocated and 10 maximum virtual users. Completions are seeded contemporaneously rather than over 90 distinct dates. The nominal workload is six requests/second and at least 1,080 measured responses.

| Gate | Requirement |
| --- | --- |
| Ordinary API requests | p95 ≤ 300 ms |
| Statistics API requests | p95 ≤ 1,000 ms |
| Server error rate | strictly below 0.1% |
| Functional results | every tested HTTP status 200 and JSON shape as expected |
| Request failures/load | zero failed requests, zero dropped iterations, ≥ 1,080 measured requests |

The separate **Performance (local k6) / API p95 and 5xx (isolated)** workflow runs on develop/main pull requests and manual dispatch, with a verified k6 download and a short-lived summary artifact. It fails if any threshold fails; no production secrets or paid service required. CI logs are the evidence for that run and commit. The 10-second smoke mode is not used by CI.

Local wiring check: 63 measured requests, p95 ordinary 14.36 ms, statistics 29.96 ms, 0/63 5xx, 126/126 functional checks successful, no dropped iterations.

**Full benchmark evidence (2026-12-28, local candidate `63d8e69`, k6 v2.4.0):** all seven threshold groups passed, exit code 0. Linux x86-64 sandbox, nine reported logical CPUs, .NET 10 Release E2E host and isolated file SQLite, loopback without internet latency. This was a shared development machine (separate browser E2E work ran during the initial part), not a dedicated benchmark host or Railway production.

| Observed metric | Result |
| --- | ---: |
| Ordinary API p95 (722 samples) | 12.38 ms |
| Statistics API p95 (361 samples) | 21.65 ms |
| HTTP 5xx | 0 / 1,083 (0.00%) |
| Functional checks | 2,166 / 2,166 passed |
| Failed load requests / dropped iterations | 0 / 0 |
| Measured requests / completed iterations | 1,083 / 361 |
| Configured workload duration | 180 seconds |

These measurements apply to this workload and candidate only. Repeat against the integrated revision before release.

The small read workload does not establish maximum capacity, write concurrency, database performance at production size, availability, or browser Core Web Vitals. Increase dataset sizes and load in a separate staging benchmark after observing actual traffic and resources; keep the same thresholds, record cold/warm behaviour, host resources, build SHA, p95, 5xx, throughput, and test data. Keep results comparable and do not silently adjust thresholds to hide regressions.

## Automated accessibility (axe and Playwright)

The E2E suite uses synthetic accounts and Chromium, and evaluates axe rules tagged WCAG A/AA (2.0, 2.1 and 2.2 where implemented by axe). It checks the login, registration and forgot-password views, a narrow login viewport, dashboard, task list with a real synthetic task, statistics and profile. It also tests keyboard focus/activation of the password visibility control. No violation rules are disabled. Reports attach rule identifiers, selectors, and incomplete checks rather than a full HTML snapshot.

```bash
cd Project/Frontend/focusUp
npm ci
npx playwright install --with-deps chromium
FOCUSUP_E2E_PRODUCTION=1 npx playwright test e2e/accessibility.spec.ts
```

Run within the established E2E harness; never point the test browser at the public app. The ordinary frontend Playwright job automatically picks up this spec. Review the `axe-findings` (automatically failing on detected violations) and `axe-manual-review` attachments. Rules reported incomplete, untested application states, other browsers and real assistive technology still need human evaluation. See the [WCAG 2.2 Recommendation](https://www.w3.org/TR/WCAG22/) and [axe Playwright guide](https://playwright.dev/docs/accessibility-testing).

### Manual AA acceptance checklist

Before claiming WCAG 2.2 AA, complete and record each applicable success criterion for every user flow, including the following:

- Keyboard-only traversal (including modal opening/closing, Escape, focus restoration, menus, reward screens and notifications), no traps, clear focus indicator and unobscured focus.
- Text resizing to 200%, reflow at 320 CSS px, large text, mobile portrait/landscape, and a real touch device; check controls and targets according to WCAG 2.5.8.
- Screen reader on Chromium with NVDA and Safari with VoiceOver: labels, announcements, error states, required fields, dialog semantics, task controls and meaningful chart/table alternatives.
- Color contrast for normal, hover, focus, disabled and error states, dark theme, charts and status colors; no information conveyed by color alone.
- Reduced motion, animation pause, form instructions and accessible authentication; ensure password-manager and paste support.
- Empty, loading, populated, invalid and success/error states, reset flow, task completion and reward animations, privacy controls and account deletion in the test environment.
- Record criterion, route/state, device/assistive tech, test result, issue or justified not-applicable status, evidence and reviewer/date. Retest changed behaviour and fix blockers before release.

No automated rule coverage percentage or completed WCAG certification is inferred.

See [Staging and monitoring](staging-monitoring.md) for opt-in operating checks, non-production isolation and availability measurement.

### Visual and interaction review checklist

Source references below are relative to `Project/Frontend/focusUp/src/` at candidate `b843449`; later formatting/merges may shift line numbers. Check in both desktop and mobile where applicable, and include light/dark context. No new visible controls are invented or removed except the decorative loading placeholder checkbox.

| Source / lines | Page and trigger | Visible and interaction change to review |
| --- | --- | --- |
| `styles/variables.css:1–28`; `styles/base.css:24–30,194–201` | All pages; light/dark mode; Tab navigation; reduced-motion setting | Light palette has darker teal (#0F766E), blue (#0369A1), muted text (#475569), accent (#3F6212), error (#B91C1C) and streak (#9A3412); brand foreground chosen per theme. Keyboard focus ring appears when tabbing; smooth scrolling becomes instant for reduced-motion preference. Check buttons, links, badges, charts and disabled states against actual background. |
| `components/layout/NavAuth.vue:29–36,50–56,108–147` | Signed-in header, desktop and mobile; expand/collapse hamburger | Avatar text uses contrasting theme color; navigation list structure corrected with no intended layout difference; hamburger announces open/closed state. Verify desktop links remain aligned and mobile menu opens, navigates and closes. |
| `pages/Auth/Login.vue:158–165,215–225,232–241,247–251` | Login, desktop/mobile; show/hide password, submit invalid input, create account | Darker red streak preview; one eye toggle retains focus and changes icon; higher-contrast submit; announced error; account creation remains a link styled like the former button. Verify Tab/Space/Enter, link route and no visual layout regression. |
| `pages/Auth/Register.vue:183–190,261–271,295–315` | Registration; password and confirmation toggles, invalid submit | Both eye toggles retain focus and describe their actions; darker preview and higher-contrast submit; error announced. Verify each toggle affects only its own password input. |
| `pages/Auth/ForgotPassword.vue:106–118` | Forgot-password request, success/error | Contrasting button text and announcement of success/error; no new dialog. Verify success and failure states without sending real mail. |
| `pages/Tasks.vue:733–739,779–785`; `components/ui/TasksComponent.vue:53–68,108–118,160–164` | Tasks, desktop/mobile; filter category, then select/edit/delete synthetic task by Tab/Space/Enter | Filter has an accessible name; custom selection shows keyboard focus; edit and deletion controls reveal on keyboard focus as well as hover and expose action names. Verify expected visual and focus transition and no accidental mutation on selection. |
| `pages/Profile.vue:248–290` | Profile, logout/delete-account sections, hover | Darker red foreground and hover backgrounds for legibility; verify dialogs/confirmation still behave as before; use synthetic account only. |
| `components/ui/PlaceholderTask.vue`, preceding Sonar remediation | Task list initial loading/empty skeleton | A purely visual skeleton no longer exposes an interactive checkbox. The tested local equivalent changed the skeleton to a decorative shape; integrate the preceding Sonar fix before accepting this candidate. This candidate does not duplicate that patch. |

The automated production-like Chromium run for this candidate with the local equivalent placeholder change passed eight axe audits and one keyboard regression (9/9). Frontend TypeScript, Vue build and all 149 unit tests passed. The table identifies additional visual review; dark theme, all form errors, popups and all mobile pages are not proven by the nine automated cases.
