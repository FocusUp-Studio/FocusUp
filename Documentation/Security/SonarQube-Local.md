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

Der Scan führt Vitest mit LCOV, xUnit/Coverlet mit OpenCover und die isolierten Python-/Node-Utility-Tests mit zusätzlichen Cobertura-/LCOV-Reports aus, analysiert den .NET- und Vue-/TypeScript-Code gemeinsam und wartet auf das Quality Gate. Die Coverage-Plugin-Version gehört zum Frontend-Lockfile. Es werden nur generierte Artefakte und Testdateien von der **Coverage-Berechnung** ausgeschlossen; Produktivcode bleibt im Scan. Die Ausgabe nennt den dedizierten temporären Reportordner. Prüfe im lokalen Dashboard, dass alle Coverage-Reports eingelesen und alle relevanten Dateien analysiert wurden. Siehe [Utility-Coverage](SonarQube-Utility-Coverage.md) für Messumfang, Abhängigkeiten und Ergebnisse. Test- und Scannerergebnisse sind separate Belege.

## Quality Gate / Baseline

Der lokale Quality Gate `FocusUp Local Quality` (MQR-Modus) verlangt für den gesamten Code Security Rating A, Reliability Rating A, Maintainability Rating A und 100 % überprüfte Security Hotspots. Für New Code zusätzlich ≥85 % Sonar Coverage, ≤3 % Duplikation und 100 % überprüfte Hotspots. Die New-Code-Baseline ist explizit `NUMBER_OF_DAYS: 30` für den lokalen primären Branch `main` (bei abweichendem Namen vor der Konfiguration `SONAR_LOCAL_BRANCH` setzen), nicht gleichbedeutend mit einem Vergleich gegen einen beliebigen Git-Branch. Die erste Analyse kann fehlende New-Code-Werte haben; fehlende Bedingungen sind **kein** Nachweis eines bestandenen Gates. Der Scan deaktiviert die Small-Changes-Ausnahme. Sonar Way erzeugt bei diesem Server zusätzlich die Regel „keine neuen Issues“; die Konfiguration behält strengere bzw. zusätzliche bestehende Bedingungen bei. Bei nicht unterstützten API-Metriken oder nicht passender Version schlägt die Konfiguration offen fehl; bitte im Dashboard nachprüfen statt Kriterien zu entfernen. Die eigenständigen Frontend-/Backend-Zeilen- und Branch-Coverage-Gates bleiben verbindlich; Sonar fasst Zeilen und Conditions anders zusammen.

Security Hotspots werden nicht automatisch als sicher markiert. Die jeweilige Code-Stelle ist zu prüfen, eine Entscheidung muss konkrete Evidenz enthalten, nicht bloss «kein Exploit gefunden». Die kostenlose Community Edition bietet keinen vollwertigen Branch-/PR-Vergleich wie eine kommerzielle Instanz.

## Einschränkung des isolierten Evaluationslaufs

Der lokale echte Scan am Kandidaten-Quellbaum `e55aeea0683bf88c292e339894035b5bbf1dc894` nutzte SonarQube Community Build 25.12.0.117093, weil Build 26.12.0.136340 im isolierten Evaluationshost an einem fehlenden Linux-Proc-Eintrag (`/proc/self/coredump_filter`) des eingebetteten Elasticsearch scheiterte. Es wurde kein Host-Kernelwert verändert. 25.12 ist hier nur eine zeitlich begrenzte lokale Evaluationsversion; für neue Installationen keine Empfehlung. SonarScanner 12.2 warnte über den älteren Server. Keine externe SonarCloud-Analyse wurde ausgelöst. Aktuelle Regelabweichungen sind möglich.

## Transport-Findings und fehlende Hotspot-Metriken (SonarQube 26.12)

Die tatsächliche isolierte Analyse auf dem Git-Stand `f17da80e07791e1e5b44a74f218cf65b4d28d50b` (GitHub Actions [52212773648](https://github.com/FocusUp-Studio/FocusUp/actions/runs/52212773648)) wurde erfolgreich im Compute Engine verarbeitet; das Quality Gate war **ERROR**. Acht Security-Findings (LOW) wurden anhand der Code-Stellen geprüft:

- `Project/security/dast/test_policy.py:55`: Absichtlich ungültige URL im Negativtest für die Auswertung; der Test führt keine Netzwerkverbindung aus.
- Nur im separaten Evaluations-Branch: `Project/security/sonar/test_loopback_proxy.py:13,16,23,36` (fünf Findings) prüft synthetische private bzw. abgelehnte öffentliche IP-Adressen. Keine reale externe Verbindung.
- `Project/Backend/FocusUp/Dockerfile:22`: Entwicklungs-Target; Compose veröffentlicht den Backend-Port nur auf `127.0.0.1`. Das produktive Railway-Image benutzt ein separates Dockerfile.
- `Project/Backend/FocusUp/Program.cs:261`: HTTP-Listener des Backends hinter dem TLS-terminierenden Railway-Edge. Laut [Railway-Spezifikation](https://docs.railway.com/networking/public-networking/specs-and-limits) gilt öffentlich TLS 1.2+; [Railway Private Networking](https://docs.railway.com/networking/private-networking/how-it-works) nutzt WireGuard. Die tatsächliche FocusUp-Konfiguration ist damit noch nicht verifiziert. Vor Produktivfreigabe prüfen: kein öffentlicher Raw-TCP-Proxy, kein direkter Zugriff auf den internen Zielport, gültiges HTTPS-Zertifikat/DNS und erwarteter HTTP-Redirect. Nicht blind Forwarded Headers vertrauen oder HTTPS-Redirection erzwingen, solange der Proxy-Vertrauenspfad ungeprüft ist.

Es wurden keine Sonar-Issues unterdrückt oder automatisch als sicher markiert. Die sechs synthetischen Test-Findings sind fachlich nachvollziehbar, die zwei Transport-Findings bleiben bis zur Deployment-Prüfung offen. Die Hotspot-API meldete keine erkannten Hotspots; eine fehlende Review-Quote ist bei null Funden **N/A**, nicht automatisch 100 %. Neue-Code-Metriken sind in der ersten isolierten Analyse ohne Historie nicht nachgewiesen. Die Gate-Evaluation bleibt bei fehlender Evidenz offen/fail-closed.

Die modernisierte ASP.NET-Registrierung mit `AddAuthorizationBuilder().SetFallbackPolicy(...)` behält die identische Pflicht zur Anmeldung bei; siehe [Microsoft ASP0025](https://learn.microsoft.com/en-us/aspnet/core/diagnostics/asp0025?view=aspnetcore-10.0). Die regulären Auth-/Security-Regressionstests bleiben verbindlich.
