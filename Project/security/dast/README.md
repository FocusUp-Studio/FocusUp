# FocusUp DAST (OWASP ZAP)

Die wiederverwendbare GitHub-Action `security-dast.yml` läuft im bestehenden CI auf einem öffentlichen GitHub-Runner ohne kostenpflichtigen Dienst. Sie erwartet keine Secrets und verwendet nur `contents: read`. Sie ist auch manuell startbar. Der Scan ist passiv, nicht authentifiziert und auf feste Loopback-Ziele beschränkt.

## Aufbau und Sicherheitsgrenzen

1. Vue-Produktions-Build mit `VITE_API_URL=''`, tatsächliche Nginx-Konfiguration inklusive ihrer Sicherheitsheader; nur in einer temporären Kopie werden lokale API- und Upload-Proxy-Pfade ergänzt.
2. Der bestehende `FocusUp.E2EHost` startet im Testmodus mit einer neuen, leeren SQLite-Datenbank und dem lokalen FileMailbox-Ersatz für Resend; beide liegen in einem flüchtigen `tmpfs`. Keine Produktionskonten, Datenbankverbindungen, Mail-API-Schlüssel oder Railway-Secrets.
3. Der API-Container wird mit `--network none` und ohne veröffentlichte Ports gestartet; Nginx und ZAP verwenden **dieselbe Netzwerk-Namespace**. Zur Laufzeit existiert kein externes Netzwerkinterface. Auch versehentlich entdeckte Links können keine Produktionsseite oder Drittanbieter erreichen. Die Images und öffentlichen Paketabhängigkeiten werden lediglich vor dem Scan heruntergeladen.
4. Startbereitschaft: tatsächlicher statischer Webserver (HTTP 200), API direkt und via Webproxy (geschützte Route HTTP 401). ZAP Automation Framework besucht definierte öffentliche Seiten und geschützte API-Routen unangemeldet, erkundet die statische Oberfläche mit dem traditionellen Spider ohne Formularverarbeitung und wartet auf die passive Analyse. Kein aktives Scannen oder Fuzzing. ZAP läuft im Silent-Modus.
5. Container, temporäre Datenbank und Sandbox werden am Ende entfernt; nur HTML-/JSON-Ergebnisse und Laufprotokolle bleiben als Actions-Artefakt für sieben Tage erhalten. Keine Testdatenbank, Mailbox oder Request/Response-Vollprotokolle werden veröffentlicht.

## Gate

- Laufzeit-, Bereitschafts-, Scanner-, Report- und Scope-Fehler blockieren den Check.
- Der JSON-Bericht muss beide vorgesehenen lokalen Origins (`http://127.0.0.1`, `http://127.0.0.1:5167`) enthalten.
- Medium und High (ZAP-Riskcodes 2 und 3) blockieren. Low/Info werden als nachvollziehbare Findings gemeldet, nicht verborgen. Der Check akzeptiert keine pauschale Warnungsunterdrückung und keine automatisch genehmigten Ausnahmen. Die für dynamische Vue-/ECharts-Stile derzeit vorgesehene CSP-Direktive `style-src 'unsafe-inline'` kann das Medium-Finding [ZAP 10055-6](https://www.zaproxy.org/docs/alerts/10055-6/) auslösen; das ist nicht dasselbe wie ausführbare Inline-Skripte (`script-src 'unsafe-inline'`). Der Erstlauf blockiert auch dieses Finding; es wird erst anhand des tatsächlichen Reports geprüft. Fachlich begründete Ausnahmen müssten einzeln mit Begründung, Verantwortlichem und Ablaufdatum freigegeben werden.
- Die Dokumentation für die Produktion setzt weiterhin TLS/HTTPS, die dortigen Proxy-Grenzen, Authentifizierung und separate API-Autorisierungstests voraus. Ein grüner passiver Test ist **kein** Nachweis vollständiger OWASP ASVS 5.0 Level 2 Konformität. Der klassische Spider führt kein SPA-JavaScript aus; die angemeldeten Ansichten und API-Business-Logik werden durch separate Tests und vertiefte Prüfungen abgedeckt.

## Lokal ausführen

Erforderlich: Linux, Docker, Python 3, Node 24; ein sauberer, aktueller Git-Checkout (der Backend-Testimage-Build nutzt den committed Stand).

```bash
cd Project/Frontend/focusUp
npm ci
VITE_API_URL='' npm run build-only
cd ../../..
python3 -m unittest discover -s Project/security/dast -p 'test_*.py'
DAST_REPORT_DIR="$(mktemp -d)" bash Project/security/dast/run.sh
```

Das Verfahren darf nicht auf Live-Systeme umgebogen werden. Für weitergehende DAST-Prüfungen müssen separate autorisierte Testumgebungen und Testkonten genutzt werden.

## Versionen und Referenzen

ZAP 2.17.1, Nginx-Alpine und .NET SDK 10.0 sind mit den am 28.12.2026 aus den offiziellen Registry-Manifests ermittelten SHA256-Digests gepinnt; Updates werden bewusst überprüft. GitHub Actions sind auf verifizierte Release-Commit-SHAs gepinnt.

- [ZAP Automation Framework](https://www.zaproxy.org/docs/automate/automation-framework/)
- [ZAP passive Analyse](https://www.zaproxy.org/docs/desktop/addons/passive-scanner/)
- [ZAP Report-Format](https://www.zaproxy.org/docs/desktop/addons/report-generation/report-traditional-json/)
- [Docker Netzwerk ohne externe Schnittstelle](https://docs.docker.com/engine/network/drivers/none/)
- [ZAP Silent Mode](https://www.zaproxy.org/faq/what-calls-home-does-zap-make/)
