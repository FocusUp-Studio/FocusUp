# Lokale SonarQube Community-Analyse (kostenlos)

Die Analyse erfolgt auf einem lokalen Rechner, nicht in SonarQube Cloud. Der aktuelle unterstützte [Community Build](https://www.sonarsource.com/products/sonarqube/downloads/) und die [Systemvoraussetzungen](https://docs.sonarsource.com/sonarqube-community-build/server-installation/server-host-requirements) sind vor der Installation zu prüfen. Für Linux gelten zusätzlich die [Elasticsearch-Host-Voraussetzungen](https://docs.sonarsource.com/sonarqube-community-build/server-installation/pre-installation/linux). Ein vollständiges JDK 21 oder 25 ist erforderlich. Ein lokaler Evaluationsserver mit H2 ist keine produktive SonarQube-Installation.

1. Starte den Server ausschliesslich auf Loopback, z.B. Docker-Port-Mapping `127.0.0.1:9000:9000`, installiere die offizielle Version und ändere das Initialpasswort. Erstelle ein privates Projekt `focusup-local`, keine externe Integration. Telemetrie kann deaktiviert werden. Ein Produktivserver braucht separate gesicherte Infrastruktur und Datenbank.
2. Installiere den offiziellen [SonarScanner for .NET](https://docs.sonarsource.com/sonarqube-community-build/analyzing-source-code/scanners/dotnet/installing) (`dotnet tool install --global dotnet-sonarscanner`), .NET SDK und Node entsprechend dem Repository. Erstelle einen projektspezifischen Analyse-Token (keine Administratorrechte). Optional konfiguriere den lokalen Qualitätsstandard über einen separaten lokalen Admin-Token, widerrufe diesen nach der Konfiguration.
3. Setze die folgenden Variablen im eigenen Terminal. Die Token werden nicht in die Repository-Dateien eingegeben oder committed; nutze eine lokale Passwortverwaltung. Linux/Bash:

```bash
export SONAR_HOST_URL=http://127.0.0.1:9000
export SONAR_PROJECT_KEY=focusup-local
read -rs -p 'Local admin token: ' SONAR_ADMIN_TOKEN; echo
export SONAR_ADMIN_TOKEN
python3 Project/security/sonar/configure-local-gate.py
unset SONAR_ADMIN_TOKEN
read -rs -p 'Project analysis token: ' SONAR_TOKEN; echo
export SONAR_TOKEN
bash Project/security/sonar/scan-local.sh
unset SONAR_TOKEN
```

Der Scan führt Vitest mit LCOV und xUnit/Coverlet mit OpenCover aus, analysiert den .NET- und Vue-/TypeScript-Code gemeinsam und wartet auf das Quality Gate. Die Coverage-Plugin-Version gehört zum Frontend-Lockfile. Es werden nur generierte Artefakte und Testdateien von der **Coverage-Berechnung** ausgeschlossen; Produktivcode bleibt im Scan. Die Ausgabe nennt den dedizierten temporären Reportordner. Prüfe im lokalen Dashboard, dass beide Coverage-Formate eingelesen und alle relevanten Dateien analysiert wurden. Test- und Scannerergebnisse sind separate Belege.

## Quality Gate / Baseline

Der lokale Quality Gate `FocusUp Local Quality` (MQR-Modus) verlangt für den gesamten Code Security Rating A, Reliability Rating A, Maintainability Rating A und 100 % überprüfte Security Hotspots. Für New Code zusätzlich ≥85 % Sonar Coverage, ≤3 % Duplikation und 100 % überprüfte Hotspots. Die New-Code-Baseline ist explizit `NUMBER_OF_DAYS: 30` für den lokalen primären Branch `main` (bei abweichendem Namen vor der Konfiguration `SONAR_LOCAL_BRANCH` setzen), nicht gleichbedeutend mit einem Vergleich gegen einen beliebigen Git-Branch. Die erste Analyse kann fehlende New-Code-Werte haben; fehlende Bedingungen sind **kein** Nachweis eines bestandenen Gates. Der Scan deaktiviert die Small-Changes-Ausnahme. Sonar Way erzeugt bei diesem Server zusätzlich die Regel „keine neuen Issues“; die Konfiguration behält strengere bzw. zusätzliche bestehende Bedingungen bei. Bei nicht unterstützten API-Metriken oder nicht passender Version schlägt die Konfiguration offen fehl; bitte im Dashboard nachprüfen statt Kriterien zu entfernen. Die eigenständigen Frontend-/Backend-Zeilen- und Branch-Coverage-Gates bleiben verbindlich; Sonar fasst Zeilen und Conditions anders zusammen.

Security Hotspots werden nicht automatisch als sicher markiert. Die jeweilige Code-Stelle ist zu prüfen, eine Entscheidung muss konkrete Evidenz enthalten, nicht bloss «kein Exploit gefunden». Die kostenlose Community Edition bietet keinen vollwertigen Branch-/PR-Vergleich wie eine kommerzielle Instanz.

## Einschränkung des isolierten Evaluationslaufs

Der lokale echte Scan am Kandidaten-Quellbaum `e55aeea0683bf88c292e339894035b5bbf1dc894` nutzte SonarQube Community Build 25.12.0.117093, weil Build 26.12.0.136340 im isolierten Evaluationshost an einem fehlenden Linux-Proc-Eintrag (`/proc/self/coredump_filter`) des eingebetteten Elasticsearch scheiterte. Es wurde kein Host-Kernelwert verändert. 25.12 ist hier nur eine zeitlich begrenzte lokale Evaluationsversion; für neue Installationen keine Empfehlung. SonarScanner 12.2 warnte über den älteren Server. Keine externe SonarCloud-Analyse wurde ausgelöst. Aktuelle Regelabweichungen sind möglich.

## Isolierte GitHub-Actions-Evaluation (Integrations-Draft)

`SonarQube local evaluation` startet die kostenlose offizielle Community Build 26.12.0.136340 auf einem kurzlebigen GitHub-hosted Ubuntu-24.04-Runner. Das linux/amd64-Image wird auf den am 28.12.2026 direkt im Docker-Registry-Manifest verifizierten Digest `sha256:35e22784550520d6af0e9fce51e81dc1845656c016ec683dda20aaec6137a01c` fixiert. Der Server läuft als nicht privilegierter Container-Benutzer, mit temporärer H2-Datenbank auf internem Docker-Netz ohne veröffentlichte Container-Ports; ein begrenzter TCP-Relay auf dem Runner prüft das private Ziel im isolierten Docker-Bridge-Netz und bindet ausschliesslich `127.0.0.1:19000`; Telemetrie und Marketplace-Updatecenter sind deaktiviert. Die offiziellen Elasticsearch-Linux-Voraussetzungen werden ausschliesslich im kurzlebigen CI-Runner eingerichtet. Es wird kein eigener SonarCloud- oder Produktionsserver benötigt, und kein Source-Code wird an einen solchen Dienst übermittelt. Die offiziellen Scanner/SDKs und Registry-Abhängigkeiten werden beim Lauf bezogen.

Der Workflow startet nur für den **gleichrepository-internen** PR-Quellbranch `validation/roadmap-integration` nach `develop` (keine Forks). Der manuelle Aufruf ist ebenfalls auf diesen Branch eingeschränkt, soweit GitHub `workflow_dispatch` für den Workflow anbietet. Der Integrationsbranch dient der Überprüfung und wird nicht gemergt. Normale Feature-PRs starten diesen teureren Lauf nicht automatisch. Weitere automatisierte Runs werden bei einem neueren Commit abgebrochen, damit keine doppelte Runnerzeit verbraucht wird.

Die CI erstellt zufällige Wegwerf-Administrator- und projektgebundene Analyse-Tokens, nur im Speicher dieses Runners, ohne GitHub-Secrets oder Produktionszugang. Der Checkout speichert keine GitHub-Anmeldeinformationen. Die Bewertung nutzt den bestehenden lokalen Sonar-Scanner mit tatsächlichen Vitest-LCOV- und Coverlet-OpenCover-Reports aus den fixierten Projektabhängigkeiten sowie der vorhandenen Backend-Coverage-Konfiguration. Scanner erkennt bewusst den lokalen Community-Hauptbranch statt kommerzieller PR-Analyse; die geprüfte Git-SHA steht im Report. Der Server verarbeitet die Analyse, danach werden nur ausgewählte Metriken, Gate-Status, Regeln, Pfade, Zeilen, Severity und Hotspot-Status als JSON-Artefakt `focusup-local-sonar-evaluation` gespeichert (7 Tage). Keine Roh-Logs, Quelltextauszüge, dynamischen Finding-Meldungen, Benutzer-/Autorinformationen, Tokens oder Datenbank-Dateien werden hochgeladen. Temporäre Serverdaten und Scanner-Artefakte werden am Ende verworfen. Die Artefakte beschreiben den tatsächlichen Stand des ausgewerteten Commits.

Der erste Lauf einer neuen H2-Instanz besitzt keine vorherige Sonar-Analyse. **Nicht ausgewertete New-Code-Bedingungen sind kein bestandenes Gate.** Fehlt eine der acht festgelegten Bedingungen, ist sie nicht bewertet, schwächer konfiguriert oder fehlgeschlagen, bleibt der lokale Evaluationsjob rot. Die separaten repositoryinternen Coverage-Gates für geänderte Zeilen und Branches bleiben verbindlich. Für einen echten Sonar-New-Code-Vergleich braucht es zusätzlich einen bestätigten, persistenten lokalen Baseline-Datensatz oder eine bewusst gestartete Vergleichsanalyse; die Einmal-Evaluation behauptet diesen nicht. Security Hotspots werden nicht automatisch als sicher markiert. Dieser Workflow ist eine kostenlose, explizite Integrationsprüfung und nicht als Release-Freigabe oder als Ersatz für branchfähige kommerzielle Sonar-Editionen zu verstehen.
