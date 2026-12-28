# FocusUp: Container Security, SBOM und Lizenzen

## Prüfung bei Pull Requests

Der wiederverwendbare Workflow `.github/workflows/security-containers.yml` wird
von der normalen CI eingebunden. Er erfordert nur `contents: read`, startet
keinen externen Deployment- oder Registry-Vorgang und benötigt keine zusätzlichen
kostenpflichtigen Scanner. GitHub-gehostete Linux-Runner stehen für öffentliche
Repositories im Rahmen der GitHub-Actions-Bedingungen zur Verfügung; für
private Packages oder zusätzliche Ressourcen sind die aktuellen Kontingente der
Organisation massgebend.

Die Matrix baut drei **Produktions-Kandidaten** aus demselben Checkout:

| Kandidat | Dockerfile / Build-Kontext | Zweck |
| --- | --- | --- |
| backend-railway | `Project/Backend/FocusUp/Dockerfile.railway` / `Project` | dokumentierte Railway-Variante, mit SQL-Migrationen |
| backend-compose | `Project/Backend/FocusUp/Dockerfile` / `Project/Backend/FocusUp` | normales Produktions-Compose-Image, Migrationen kommen über Compose-Mount |
| frontend | `Project/Frontend/focusUp/Dockerfile` / `Project/Frontend/focusUp` | Nginx-Produktionsimage |

Trivy wird aus einer SHA-gepinnten Setup-Action in einer expliziten Version
installiert; die Vulnerability-Datenbank wird nicht eingefroren. Es wird nur das
lokal gebaute Image gescannt, nicht ein zufällig gleichnamiges Registry-Image.
Die Image-ID wird vor und nach der Prüfung verglichen. Die zur Laufzeit
verwendeten Basisimages sind auf stabile, unterstützte Release-Kanäle
ausgerichtet, aber noch nicht auf unveränderliche Basis-Image-Digests gepinnt.
Docker-Dependabot und erneute Scans helfen bei Patch-Updates; vollständige
Build-Reproduzierbarkeit ist eine separate Aufgabe. Das Frontend-Produktionsimage
aktualisiert beim Build ausserdem die Alpine-Pakete über die eingetragenen
Paketquellen (`apk upgrade --no-cache`). Der erste CI-Scan meldete neun HIGH-
Einträge für drei BusyBox-CVEs (jeweils busybox, busybox-binsh und ssl_client);
Trivy weist korrigierte Versionen bis 1.37.0-r35 aus. Der erneute Image-Scan
muss die Wirksamkeit der Aktualisierung bestätigen; die Gate-Regel bleibt
unverändert.

## Gate-Regeln

- Trivy-Vulnerabilities: keine **HIGH** oder **CRITICAL** Findings (auch wenn
  aktuell kein Fix existiert). Unterstützte Produktions-Basis-OS dürfen nicht
  EOL sein. Scanner- oder DB-Fehler und ungültige/leere Paket-Inventare
  blockieren.
- Image-Secrets: jede von Trivy erkannte Secret-Regelverletzung in Dateisystem
  oder Image-Konfiguration blockiert. Raw Secret-Findings werden nie als
  Artifact veröffentlicht; die öffentliche Zusammenfassung enthält nur die
  Anzahl. Image-ENV und Layer-Historie werden aus den JSON-Berichten entfernt.
- SBOM: nicht leere CycloneDX-Datei je Image. Ausserdem ein separater
  Manifest-/Lockfile-SBOM für npm (inkl. Entwicklertools) und NuGet. Letzterer
  basiert auf einem frischen temporären Lockfile und einer isolierten NuGet-
  Wiederherstellung; er ergänzt das Runtime-Inventar, ist aber kein Nachweis
  einer byte-identischen, unabhängigen Wiederherstellung.
- Trivy-Vulnerabilities auch für die beiden Quellinventare: alle HIGH/CRITICAL
  blockieren, inklusive Dev-Abhängigkeiten. Dies ist insbesondere für das
  statisch gebaute Vue-Bundle nötig, da npm-Pakete im Nginx-Image nicht mehr
  zuverlässig als solche erkennbar sind.
- Lizenz-Gate: Trivys **Forbidden**-Kategorie (CRITICAL) blockiert in
  Runtime- und Quellinventaren. **Restricted**, **Reciprocal** und unbekannte
  Lizenzen werden vollständig berichtet und müssen vor Weiterverteilung
  fachlich überprüft werden. OS-Pakete mit GPL werden nicht pauschal verboten.
  Scanner-Fehler oder ein leerer Lizenzbericht blockieren.

Es gibt keine pauschalen `continue-on-error`, `--ignore-unfixed` oder
unbegründeten CVE-Ausnahmen. Für eine wirtschaftlich notwendige Ausnahme muss
ein eigener, überprüfter Risikoentscheid mit Scope, Eigentümer, Begründung,
Ablaufdatum und Gegenmassnahmen dokumentiert werden; dieser Workflow enthält
keine aktive Ausnahme.

Artifacts: `container-security-<kandidat>` mit Image-ID, vollständigen
bereinigten Vulnerability-/Lizenz-JSON-Berichten und CycloneDX-SBOM; dazu
`application-dependency-inventory` für npm und NuGet. Aufbewahrung: 7 Tage.
Die Lizenzberichte sind keine rechtsverbindliche Freigabe. Die Produktion
enthält zusätzlich `/THIRD-PARTY-NOTICES.txt` mit den vorhandenen Lizenz-
und Copyright-Texten installierter, als Produktionsabhängigkeiten deklarierter
npm-Pakete (inkl. Font Awesome und Figtree). Dies ist ein konservatives
Inventar, keine genaue Rekonstruktion jedes tatsächlich gebündelten Moduls.
Lizenzdateien werden innerhalb des jeweiligen Paketverzeichnisses über einmal
geöffnete und geprüfte Dateideskriptoren gelesen; symlinkbasierte Umleitungen
und nicht-reguläre Dateien werden nicht in den öffentlichen Bericht übernommen.
Der Release-Build läuft in Linux; für lokale Tests wird O_NOFOLLOW benötigt.
Einzelfallprüfung von Quellcode, Drittanbieter-Assets, Weitergabe- und
Hinweispflichten bleibt nötig.

## Lokale Vorprüfung

Mit Docker und dem in der CI angegebenen Trivy, Python 3, .NET 10 SDK sowie
Node 24:

```sh
# Im Repository-Hauptverzeichnis
python3 -m unittest discover -s Project/security/container -p 'test_*.py'
bash Project/security/container/test-scanners.sh
node --test Project/Frontend/focusUp/scripts/collect-license-notices.test.mjs

Project/security/container/build-image.sh backend-railway focusup-api:check
Project/security/container/scan-image.sh focusup-api:check /tmp/focusup-api-check
Project/security/container/build-image.sh frontend focusup-frontend:check
Project/security/container/scan-image.sh focusup-frontend:check /tmp/focusup-frontend-check
Project/security/container/scan-dependencies.sh /tmp/focusup-dependencies-check
```

Die Unit-/Mock-Tests simulieren keine erfolgreich geprüften realen Images.
Sie testen unter anderem Severity-Regeln, unvollständige Evidenz, Secret-
Redaktion, korrekte Docker-Build-Auswahl und das Signierverbot für PRs.

## Railway vor Produktionsfreigabe

**Die bestehenden GitHub-Workflows mit `railway redeploy` verbürgen derzeit
keinen identischen, von Trivy gescannten und Cosign-signierten Digest.** Der
tatsächliche Image-/Source-Modus der beiden Railway-Dienste ist vor der
Produktivfreigabe zu überprüfen. Keine Änderung an Laufzeit-Secrets, DNS,
Auto-Deployment, Package-Sichtbarkeit oder bestehenden Deployments erfolgt
durch diesen Security-PR.

- Die dokumentierte Backend-Railway-Variante nutzt jetzt einen .NET 10
  Multi-Stage-Build mit ASP.NET-Runtime statt einem SDK-Preview-Image.
  Nur `create.sql` und SQL-Migrationen werden in das Runtime-Image übernommen,
  keine produktiven SQLite-Dateien oder Backups.
- Beim Umstieg vom bisherigen Root-Image auf den Laufzeitbenutzer `app`
  muss die persistente Railway-Volume unter `/app/Data` für die .NET-App-UID
  (im offiziellen .NET-Linux-Image üblicherweise 1654) les- und schreibbar
  sein. Erst eine Sicherung mit Wiederherstellungsprobe erstellen, dann
  Ownership/Berechtigungen auf einer genehmigten Kopie prüfen und einen
  vollständigen Start-/Migrations-/Persistenztest ausführen. Kein Datenlösch-
  oder automatischer Ownership-Wechsel des Produktionsvolumes.
- `ASPNETCORE_ENVIRONMENT=Production` und die vollständige Laufzeitkonfiguration
  für CORS, JWT, Resend und SQLite erst nach Bestätigung der vorgesehenen
  Produktionskonfiguration verwenden.
- Der Produktions-Frontend-Build benötigt den expliziten öffentlichen
  Build-Arg `VITE_API_URL=https://focusup-api.up.railway.app`. Im Scanner
  ist dieser dokumentierte Wert Standard. Die GitHub-Variable
  `FOCUSUP_PUBLIC_API_URL` darf nur denselben freigegebenen Origin enthalten.
  Domainänderungen müssen zusammen mit dem Origin in `nginx.conf` (CSP)
  überprüft werden. Der Produktions-Dockerfile verweigert einen leeren oder
  abweichenden Wert; der normale Vite-Entwicklungsmodus mit lokalem API-Port
  bleibt unverändert. Wer das Produktionsimage lokal gegen eine lokale API
  testen will, benötigt eine ausdrücklich isolierte, separat konfigurierte
  CSP; nicht versehentlich gegen echte Railway-Daten testen.
- Nginx-Port 80 wird aus Kompatibilitätsgründen beibehalten. Der Wechsel zu
  einem vollständig unprivilegierten Nginx-Image/Port erfordert einen
  überprüften Compose- und Railway-Portwechsel.

## Optionale Signierung mit Cosign

Der Workflow `.github/workflows/security-signing.yml` ist ausschliesslich ein
manuell freigegebener **GHCR-Kandidaten-Workflow**. Ohne Freigabe führt er keine
Registry- oder Signieraktion aus. Er läuft nicht auf Fork-/Feature-PRs,
markiert keine Version als `latest`, ändert keine Package-Sichtbarkeit
und startet kein Railway-Deployment. Er ist kein Ersatz für die vollständige
CI-/Security-Freigabe.

Erst nach Entscheidung, tatsächlich eine Registry-Kandidatenverteilung zu
nutzen:

1. In GitHub ein Environment `container-release` mit Freigabepersonen und
   **nur geschütztem main** als zulässigem Deployment-Branch einrichten.
   Alle regulären CI-/Security-Checks müssen auf exakt dem Main-Commit grün
   sein. Vor Freigabe die bestehenden GHCR-Package-Namen
   `focusup-api-candidate` und `focusup-frontend-candidate`, private
   Sichtbarkeit, Zugriffsrechte, Aufbewahrungs- und Kostenregeln kontrollieren.
2. `FOCUSUP_PUBLIC_API_URL` auf den geprüften Produktions-Origin setzen.
   Erst dann eine bewusste Freigabe über die Repo-Variable
   `FOCUSUP_ENABLE_SIGNED_IMAGES=true` erteilen. Der Workflow benötigt keinen
   persönlichen PAT und kein eigenes dauerhaftes Signaturschlüsselpaar.
3. Auf dem geschützten Branch `main` manuell ausführen. Beide Images werden
   lokal gebaut und müssen sämtliche Image-Gates bestehen, bevor irgendein
   Registry-Push stattfindet. Die App-Dependency-Inventare müssen ebenfalls
   erfolgreich sein. Der GitHub-Packages-API-Check prüft existierende
   Packages auf private Sichtbarkeit und erneut nach dem Push; neue
   Packages starten laut GitHub standardmässig privat. Unverifizierbare
   oder nicht private Packages verhindern die Signierfreigabe.
4. Pro Kandidat wird ein eindeutiger Build-Tag mit Commit, Run-ID und
   Attempt gesetzt; die Signatur bindet den **Registry-Manifest-Digest**
   und nicht den veränderbaren Tag. Die Manifest-Config muss exakt der
   zuvor gescannten lokalen Image-ID entsprechen. Cosign signiert keyless
   mit GitHub OIDC, attestiert den CycloneDX-SBOM und eine selbstberichtete
   Provenance im SLSA-v1-Format. Die Provenance bindet Quell-Commit,
   Workflow-Run, Image-ID und Berichtshashes. Sie ist keine Behauptung
   einer bestimmten SLSA-Sicherheitsstufe. Cosign verifiziert danach
   Signatur und Attestations gegen dieselbe explizite Workflow-Identität.
5. Die geprüfte Referenz `ghcr.io/focusup-studio/...@sha256:...` steht in
   `signed-image-reference.txt`. Ohne beide verifizierten Kandidaten und
   Freigabe findet keine Umstellung der Produktivdienste statt. Erst wenn
   Railway genau diese Digests konsumiert und ihre Signaturen vor
   Deployment überprüft werden, kann der Produktionsbetrieb selbst als
   signierte, digestgebundene Lieferung bewertet werden. Kein
   nachträgliches Umetikettieren eines ungescannten Builds.

Beispiel für eine eigenständige Verifikation (nach Registry-Anmeldung mit
Leserechten und einem tatsächlich vorhandenen signierten Digest):

```sh
cosign verify \
  --certificate-identity 'https://github.com/FocusUp-Studio/FocusUp/.github/workflows/security-signing.yml@refs/heads/main' \
  --certificate-oidc-issuer 'https://token.actions.githubusercontent.com' \
  'ghcr.io/focusup-studio/focusup-api-candidate@sha256:<verifizierter-digest>'
```

Offizielle Dokumentation:
- [Trivy Container Image Scanner](https://trivy.dev/docs/latest/guide/target/container_image/)
- [Trivy License Scanner](https://trivy.dev/docs/latest/guide/scanner/license/)
- [Trivy .NET coverage](https://trivy.dev/docs/latest/guide/coverage/language/dotnet/)
- [Trivy Node.js coverage](https://trivy.dev/docs/latest/guide/coverage/language/nodejs/)
- [Sigstore CI Quickstart](https://docs.sigstore.dev/quickstart/quickstart-ci/)
- [GitHub Container Registry and package visibility](https://docs.github.com/en/packages/working-with-a-github-packages-registry/working-with-the-container-registry)
