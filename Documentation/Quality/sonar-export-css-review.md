# Sonar CSS review: exported project description

Baseline: develop `1d0f568c80ab9256e0bb61448f93a173812ab2c0`; SonarQube 26.12 report of 28 December 2026 (workflow artifact 18016637535). Scope: `Documentation/Requirements/Projectdescription.html`, line 10. This is an exported HTML document, not the application frontend.

| Rule | Finding and correction |
| --- | --- |
| css:S9451 (HIGH), irregular whitespace | An embedded U+FEFF (UTF-8 bytes EF BB BF) immediately before the first CSS selector is not ordinary CSS whitespace. Remove only that character; it is not an encoding marker at the beginning of the file. |
| css:S4656 (MEDIUM), duplicated properties | The mention selector `a[data-mention-user-id]` declares `display:inline-block`, then three unrelated properties, followed by `display:-webkit-inline-box`. Move the first display declaration directly before the second. The fallback is still the first value; the legacy clamping declaration is still the last and wins on supporting browsers. No other property or selector changed. |

The official Sonar rule metadata specifies that S4656's `ignoreFallbacks` parameter defaults to true and permits adjacent duplicate declarations with different values. The previous declarations were not adjacent. This is a real, narrowly scoped compatibility-preserving correction rather than an exclusion, suppression or quality-profile change. The legacy display and box orientation are deliberate: the [CSS Overflow Module 4 draft](https://drafts.csswg.org/css-overflow-4/#legacy-compatibility) explains the relationship of legacy line clamping to `-webkit-box` / `-webkit-inline-box` and vertical orientation.

Official rule metadata consulted on 28 December 2026: [S4656](https://sonarcloud.io/api/rules/show?organization=sonarsource&key=css%3AS4656), [S9451](https://sonarcloud.io/api/rules/show?organization=sonarsource&key=css%3AS9451).

## Verification

- Byte comparison against the baseline: exactly three bytes removed and only the first display declaration moved; unchanged HTML outside the style block.
- PostCSS parser: both stylesheets parsed (210 top-level rules or at-rules). One duplicated property in a rule, the intended ordered display fallback; now adjacent. Both fallback values, clamping, orientation and every other declaration in the selector retain their values and relative order.
- lxml HTML DOM comparison: identical serialized body. Neither `.dummy-style` nor `[data-mention-user-id]` matches any element in this document, so activating the dummy selector by removing the embedded BOM or moving the fallback cannot affect any existing document element.
- `git diff --check` passed. Browser screenshot not produced because the installed Chromium launcher had no browser binary. The structural and CSS checks above are the observed evidence, not a claimed rendering test.

A fresh Sonar analysis of the integrated revision is required to confirm closure of both findings. No Sonar rule has been disabled.
