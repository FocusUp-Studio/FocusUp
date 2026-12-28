# Code Quality: lokale Ausführung und CI

Diese Prüfungen setzen die Muss-Anforderungen aus Abschnitt 5 der
[Security & Quality Guidelines](security-quality-guidelines.md) um. Es werden
keine zusätzlichen kostenpflichtigen Dienste benötigt.

## Lokal prüfen

Voraussetzungen: Node.js 24, .NET 10 SDK, SQLite und PowerShell für die SQL-Tests.

```sh
cd Project/Frontend/focusUp
npm ci
cd ../..
make format-check-front
make lint-front
make type-check-front
make test-front
make format-check-back
make utest-back
```

Die SQLite-Tests können aus `Project` mit
`pwsh -File Database/run-tests.ps1` oder unter Windows mit `make test-db`
ausgeführt werden. Für die Browser-Tests:

```sh
cd Frontend/focusUp
npx --no-install playwright install chromium
npx --no-install playwright test
```

Die Browser-Tests starten ein isoliertes Test-Backend und eine temporäre
SQLite-Datenbank. Sie kontaktieren keine Produktionsumgebung.

## Formatierung bewusst ändern

```sh
# Aus Project
make format-front
make format-back
# Optionale, verändernde Lint-Korrekturen:
cd Frontend/focusUp
npm run lint:fix
```

`npm run lint`, `npm run format:check` und die Make-Check-Targets ändern
keinen Quellcode. Oxlint und ESLint lehnen auch Warnungen ab. Prettier prüft
Frontend-Quellcode, E2E-Tests, Tool-Skripte und Frontend-Konfigurationen; ausgenommen
sind generierte Dateien (inklusive Lockfile) und ausgelieferte externe Assets
unter `public/`. `npm ci` und die Security-Checks prüfen Abhängigkeiten separat.

`dotnet format whitespace` prüft alle C#-Anwendungs- und Testdateien im Backend
im Folder-Modus; die `bin/`- und `obj/`-Buildverzeichnisse sind ausgenommen.
Der Folder-Modus braucht keine zusätzliche MSBuild-Projektauflösung.
Die .NET-10-Standardanalyzer sind zentral in `Project/Backend/FocusUp/Directory.Build.props`
konfiguriert; `Project/Backend/Directory.Build.props` importiert dieselbe Policy für
xUnit und E2E-Host. Auch der eingeschränkte lokale Docker-Build-Kontext enthält sie. Compiler- und Analyzer-Warnungen
werden beim Build als Fehler behandelt. Es gibt keine pauschalen
Unterdrückungen bestehender Warnungen.

## Verpflichtender CI-Gate

| Job | Prüfungen |
| --- | --- |
| frontend | Prettier, ESLint/Oxlint, Vue-/E2E-TypeScript, Vitest (Unit und Integration), Build |
| backend | dotnet format (read-only), .NET-Analyzer, xUnit (Unit und Integration) |
| database | SQLite-Schema, Migrationen und Datenbanktests |
| e2e | Playwright gegen Test-Backend und Produktionsbundle |

Die deklarierte Pipeline für `develop` und `main` verwendet diese Jobs im
bestehenden `FocusUp Security and Quality Gate`. Fehler verhindern dessen
Erfolg; die Deployment-Pipeline auf `main` hängt weiterhin von einem
erfolgreichen CI-Workflow ab. Branch-Regeln müssen den tatsächlichen
Check-Namen erfordern.

Coverage-Messung und die zusätzlichen Grenzwerte aus Abschnitt 6.1 werden
in einer separaten Phase eingeführt. Performance-, SonarQube-, Accessibility-
und Mutationstests sind nicht Bestandteil dieser Formatierungsphase.

## Git-Hook-Installation

Der npm-Prepare-Schritt verwendet ausschliesslich feste Git-Systempfade und niemals
ein Git-Programm aus dem npm- oder Repository-PATH. Unterstützt werden typische
Linux-/macOS-Systeminstallationen und Git for Windows unter Program Files. Bei
abweichenden oder portablen Installationen wird die automatische Einrichtung
übersprungen. Aus der eigenen vertrauenswürdigen Git-Shell kann der Hook manuell
mit `git config --local core.hooksPath .githooks` konfiguriert werden; vorhandene
Hook-Konfiguration vorher prüfen. CI testet die Installationslogik ohne echten
Git-Konfigurationszugriff.
