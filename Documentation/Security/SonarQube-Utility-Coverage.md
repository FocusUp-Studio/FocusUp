# Messung der Security- und Build-Utilities in SonarQube

## Tatsächliche Ausgangsmessung

Der [isolierte SonarQube-Lauf 52214819210](https://github.com/FocusUp-Studio/FocusUp/actions/runs/52214819210) bestätigte die Git-Revision `c9c5989f9140c23c68808bb4f3298bab3335e4c1` in SonarQube Community Build 26.12. Die folgenden Zahlen stammen aus den tatsächlichen `metrics.json`- und `coverage-by-file.json`-Artefakten (243 Dateieinträge), nicht aus einer Schätzung.

| Bereich | Bedeckte Zeilen / Gesamt | Bedeckte Branches / Gesamt | Kombinierte Coverage |
|---|---:|---:|---:|
| Frontend-Anwendung | 2'229 / 2'418 (92,18 %) | 1'429 / 1'681 (85,01 %) | 89,24 % |
| Backend-Anwendung | 3'402 / 3'620 (93,98 %) | 964 / 1'081 (89,18 %) | 92,87 % |
| Security-, Build-, Deployment- und Performance-Utilities, inkl. Python-Tests als Source gemeldet | 0 / 1'786 | nicht gemeldet | 0 % |
| Vite-/Playwright-Konfiguration | 0 / 14 | nicht gemeldet | 0 % |
| Gesamt | 5'631 / 7'838 (71,8 %) | 2'393 / 2'762 (86,6 %) | 75,7 % |

1'786 von 2'207 nicht bedeckten Zeilen (80,9 %) entfielen auf Utilities. Davon hat Sonar 577 Zeilen Python-Testcode als Source eingeordnet; sie sind fachlich kein Produktivcode. Die Python- und Node-Utility-Tests wurden bereits ausgeführt, ihre Coverage-Berichte bisher aber nicht importiert. Der .NET-Scanner unterstützt keine benutzerdefinierten Werte für `sonar.sources` und `sonar.tests`; ohne nachgewiesene Testdateiklassifizierung werden keine Python-Dateien aus der Sonar-Analyse entfernt. Testausführung wird im neuen Utility-Report bewusst nicht als Produktivcode-Coverage gezählt.

Auch die bisherige Scanner-Exclusion `**/coverage/**` erfasste versehentlich das programmierte Quality-Gate in `Project/security/coverage`. Stattdessen werden ausschliesslich die beiden tatsächlichen Ausgabeordner `Project/Frontend/focusUp/coverage/**` und `Project/coverage/**` ausgeschlossen. Das Coverage-Gate und seine Regressionstests bleiben analysierbar.

## Neue reproduzierbare Messung

- `Project/security/sonar/collect-utility-coverage.sh` führt die vorhandenen isolierten Python-Unittests und Node-CLI-Tests aus. Es werden keine externen Deployments, Scans, Registries oder Dienste durch die Tests verändert.
- Coverage.py 7.18.0 wird über ein privates, kurzlebiges Python-venv installiert; das offizielle plattformunabhängige PyPI-Wheel ist mit SHA-256 und Version fixiert. Python ≥3.11 ist erforderlich. Die Python-Source-Liste wird aus Git ermittelt; auch nie importierte Produktivdateien werden mit ihren gemessenen Nullwerten dargestellt.
- Node 24.24.0 verwendet den eingebauten V8-Coverage-Collector mit LCOV, ohne zusätzliche npm-Abhängigkeiten.
- Beide Berichte werden nach dem Lauf gegen die exakte Git-Dateiliste validiert. Fehlende, doppelte, ausserhalb des Checkouts liegende oder unerwartete Dateien führen zu einem Fehler. Testdateien werden nicht zu den produktiven Coverage-Zählern addiert.
- Der Scanner importiert Python-Cobertura über `sonar.python.coverage.reportPaths` sowie zwei getrennte LCOV-Berichte (Vue/TS und Node-CLI) über `sonar.javascript.lcov.reportPaths`. Die bestehenden xUnit/OpenCover- und Vitest-Reports, Qualitätsgrenzen und Branch-Gates bleiben unverändert. Vor dem Utility-Lauf werden Analyse-, Admin- und Railway-Token entfernt.
- Die offiziellen [Python-Coverage-Parameter](https://docs.sonarsource.com/sonarqube-community-build/analyzing-source-code/test-coverage/test-coverage-parameters) und die [Node.js-Test-Coverage](https://nodejs.org/download/docs/latest-v24.x/api/test.html#collecting-code-coverage) beschreiben die verwendeten Formate.

Lokal ohne Sonar-Server und ohne Analyse-Token reproduzierbar:

```bash
# Aus dem Repo-Root, Node 24.24.0 und Python >=3.11, mit Internetzugang für das fixierte Wheel.
work="$(mktemp -d)"
bash Project/security/sonar/collect-utility-coverage.sh "$work/reports"
# Private Messwerte: "$work/reports/python.xml" und "$work/reports/node.lcov"
```

### Gemessene lokale Ausführung am kombinierten Kandidaten

| Instrumentierter Bereich | Tests | Zeilen | Branches |
|---|---:|---:|---:|
| 11 Git-getrackte Python-Utilities | 93/93 | 1'041 / 1'372 (75,87 %) | 344 / 484 (71,07 %) |
| 2 Git-getrackte Node-CLI-Utilities | 9/9 | 210 / 216 (97,22 %) | 73 / 83 (87,95 %) |

Auf dem separaten Develop-Kandidaten auf Basis `4d1f56c` (ohne die beiden nur für die isolierte Sonar-Evaluation vorhandenen Python-Skripte) liefen 65/65 Python- und 9/9 Node-CLI-Tests. Die neun Python-Utilities erreichten 729/942 Zeilen (77,39 %) und 244/330 Branches (73,94 %); die Node-Ergebnisse blieben 210/216 und 73/83. Die reguläre CI führt die neuen Regressionstests in bestehenden Jobs ohne zusätzliche Runner aus.

Zusätzliche Tests: vier lokale Sonar-Gate-Konfigurationsfälle (Grenzwerte, Idempotenz, falsches Ziel), zwei Sanitization-/Report-Export-Fälle im Evaluationsbranch, vier reale CLI-Eintrittspunkte des Coverage-Gates mit isolierten Git-/LCOV-Fixtures und drei Node-CLI-Fehlerfälle (Lizenzinventar, Hook-Konfiguration). Kein Fixture-Report wird als Anwendungscoverage importiert.

Die lokalen Coverage.py-/V8-Zähler unterscheiden sich von Sonars ausführbaren Zeilen und Conditions. Die obigen lokalen Ergebnisse sind **kein neuer SonarQube-Wert**. Eine erneute echte Analyse muss bestätigen, dass die beiden zusätzlichen Berichte vollständig importiert wurden. Insbesondere sind die k6-Lasttestquelle und Vite-/Playwright-Konfiguration noch nicht durch diese Instrumentierung erfasst und bleiben im Analyseumfang. Das Gesamtresultat und die New-Code-Baseline werden nicht vorgetäuscht.

## Sonar-Nachmessung und Korrektur des Testdatei-Messumfangs

Der erfolgreiche Compute-Engine-Lauf für die exakte Revision `adac5a72c2a32c5299a132757323d013b610397f` (Artefakt `18018886668`) hat die Utility-Reports tatsächlich importiert. Die ursprüngliche, **unveränderte Messung vor der neuen Test-Klassifizierung** lautet:

| Messwert | Bedeckt | Gesamt | Coverage |
|---|---:|---:|---:|
| Zeilen | 6'882 | 8'605 | 80,0 % |
| Branches / Conditions | 2'810 | 3'329 | 84,4 % |
| Sonar kombiniert | 9'692 | 11'934 | 81,2 % |

Der .NET-Scanner mit `scanAll` meldete zwölf Python-Testdateien weiterhin als Source-Dateien mit insgesamt 918 unbedeckten Zeilen und ohne gemeldete Conditions. Das sind ausgeführte Tests, keine Produktivfunktionen. Drei Node-CLI-Testdateien waren getrackt, hatten aber keine eigenen Coverage-Zähler im Sonar-Dateibericht. Es wäre falsch, Testausführung als Produktivcode-Coverage einzurechnen.

Seit dieser Korrektur prüft der Collector die vollständige Git-getrackte Python-/Node-Dateiliste und die tatsächlich verwendeten Source- und Testlisten. Nur exakt übereinstimmende `test_*.py`- und `*.test.mjs`-Dateien aus diesen Utility-Verzeichnissen werden als **einzelne wörtliche Pfade** in `test-coverage-exclusions.txt` geschrieben und ausschliesslich an `sonar.coverage.exclusions` angehängt (siehe [offizielle Sonar-Dokumentation zur Coverage-Ausnahme](https://docs.sonarsource.com/sonarqube-community-build/project-administration/adjusting-analysis/setting-analysis-scope/exclude-from-coverage-duplication)). Die Dateien bleiben in der normalen Sonar-Analyse, einschliesslich Security-, Reliability- und Maintainability-Findings. `sonar.exclusions`, die native Coverage-Policy, produktive Dateilisten, Messzähler und Mindestwerte bleiben unverändert.

Der Collector verweigert fehlende oder überlappende Test-/Produktivdateilisten sowie nicht wörtliche Pfade; jede getrackte produktive Utility-Datei muss weiterhin in den Coverage-Berichten enthalten sein. Die Korrektur betrifft folgende Pfade im Develop-Kandidaten:

- `.github/scripts/test_check_codeql_sarif.py`
- `Project/Frontend/focusUp/scripts/collect-license-notices.test.mjs`
- `Project/Frontend/focusUp/scripts/install-git-hooks.test.mjs`
- `Project/Frontend/focusUp/scripts/utility-edges.test.mjs`
- `Project/security/container/test_check_report.py`
- `Project/security/coverage/test_coverage_gate.py`
- `Project/security/coverage/test_gate_execution.py`
- `Project/security/dast/test_policy.py`
- `Project/security/deployment/test_railway.py`
- `Project/security/deployment/test_smoke.py`
- `Project/security/sonar/test_configure_local_gate.py`
- `Project/security/sonar/test_utility_coverage_scope.py`
- `Project/security/version/test_check_version.py`

Im isolierten Validierungsbranch kommen ausschliesslich `Project/security/sonar/test_ci_evaluation.py`, `Project/security/sonar/test_ci_evaluation_export.py` und `Project/security/sonar/test_loopback_proxy.py` hinzu. Die Tests bleiben ausführbar und statisch analysierbar. Ein erneuter echter Sonar-Scan muss die neue Metrik bestätigen und zeigen, dass die Testdateien weiterhin im Analyseinventar vorhanden sind. Ein Unterschied gegenüber 81,2 % ist teilweise eine **Korrektur der Bezugsgrösse**, keine zusätzliche Produktivcode-Ausführung.
