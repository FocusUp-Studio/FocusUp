# FocusUp – Security & Quality Guidelines

## 1. Ziel und Geltungsbereich

Diese Richtlinien definieren die Anforderungen an Sicherheit, Codequalität, Tests, Performance, Verfügbarkeit und Deployment von FocusUp. Sie gelten für das Vue-/TypeScript-Frontend, das ASP.NET-Core-Backend, SQLite, GitHub Actions, Docker Hub und Railway.

Die Grenzwerte sind vorgeschlagene Zielwerte, keine gemessenen Ist-Werte oder Nachweise einer Zertifizierung.

| Priorität | Bedeutung |
| --- | --- |
| MUSS | Verbindliche Anforderung |
| SOLL | Angestrebte Anforderung; Abweichungen begründen |
| KANN | Optionale Verbesserung |

## 2. Standards

| Standard | Ziel | Priorität |
| --- | --- | --- |
| OWASP ASVS 5.0 | Level 2 als Sicherheitsziel | SOLL |
| OWASP Top 10 | Relevante Webrisiken behandeln | MUSS |
| OWASP API Security Top 10 | Relevante API-Risiken behandeln | MUSS |
| CWE | Schwachstellen klassifizieren | SOLL |
| Semantic Versioning | MAJOR.MINOR.PATCH | MUSS |
| Schweizer Datenschutzgesetz (DSG) | Anwendbare Datenschutzpflichten erfüllen | MUSS |
| WCAG 2.2 | Level AA | SOLL |

## 3. Repository- und Supply-Chain-Sicherheit

| Massnahme | Tool | Priorität |
| --- | --- | --- |
| Dependency Scanning | Dependabot | MUSS |
| Automatische Dependency-Updates | Dependabot | MUSS |
| Secret Scanning | GitHub / Gitleaks | MUSS |
| Push Protection | GitHub, sofern verfügbar | MUSS |
| Static Application Security Testing (SAST) | CodeQL oder gleichwertiger Scanner | MUSS |
| Container Security Scanning | Trivy | MUSS |
| Dependency Review | GitHub | SOLL |
| Dynamic Application Security Testing (DAST) | OWASP ZAP | SOLL |
| Software Bill of Materials (SBOM) | Syft / Trivy | SOLL |
| Container Image Signing | Cosign | SOLL |
| Licence Compliance | Trivy / ORT | SOLL |

Bei fehlender Verfügbarkeit nativer GitHub-Funktionen sind geeignete Alternativen einzusetzen. Ein CI-Secret-Scan ersetzt allerdings keine serverseitige Push Protection vollständig.

## 4. Application Security

Alle folgenden Anforderungen sind MUSS-Anforderungen, soweit technisch anwendbar.

| Bereich | Anforderung |
| --- | --- |
| SQL Injection | Ausschliesslich parametrisierte SQL-Abfragen für Eingabewerte; dynamische Bezeichner mittels Allowlist absichern |
| XSS | Kontextgerechtes Output-Encoding; unsichere HTML-Ausgabe vermeiden; CSP konfigurieren |
| CSRF | Schutz bei Cookie-basierter Authentifizierung |
| CORS | Ausschliesslich explizit erlaubte Origins |
| Passwort-Hashing | Argon2id oder ASP.NET Identity PasswordHasher mit angemessenen Parametern |
| JWT | Signatur, Issuer, Audience und Ablaufzeit validieren |
| Rate Limiting | Insbesondere Login, Registrierung und Passwort-Reset |
| Input Validation | Serverseitige Validierung sämtlicher Eingaben |
| Authorization | Ownership-Prüfung aller benutzerbezogenen Ressourcen; standardmässig Zugriff verweigern |
| Security Headers | CSP, HSTS, X-Content-Type-Options und geeigneter Framing-Schutz |
| Error Handling | Keine Stacktraces oder internen Details in Production-Responses |
| Logging | Keine Passwörter, Tokens oder unnötigen personenbezogenen Daten protokollieren |
| Account Enumeration | Neutrale Fehlermeldungen bei sensiblen Authentifizierungsabläufen |
| Password Reset | Kurzlebige, einmalig verwendbare Tokens |
| Transport Security | HTTPS für öffentliche Verbindungen |
| Datenschutz | Datenminimierung, angemessene Aufbewahrung und sichere Kontolöschung |
| Datenintegrität | Transaktionen und Schutz vor doppelter XP-/Badge-Vergabe |

## 5. Code Quality

| Massnahme | Tool | Priorität |
| --- | --- | --- |
| Frontend Linting | ESLint / Oxlint | MUSS |
| Backend Static Analysis | .NET Analyzers | MUSS |
| Code Formatting | Prettier / dotnet format | MUSS |
| Type Checking | vue-tsc | MUSS |
| Unit Testing | Vitest / xUnit | MUSS |
| Integration Testing | xUnit | MUSS |
| Database Testing | SQLite | MUSS |
| E2E Testing | Playwright | MUSS |
| Code Coverage | Coverlet / Vitest Coverage | MUSS |
| Code Quality Analysis | SonarQube | SOLL |
| Performance Testing | k6 | SOLL |
| Accessibility Testing | axe-core | SOLL |
| Mutation Testing | Stryker | KANN |

## 6. Messbare Quality-Gates

### 6.1 Test Coverage

| Bereich | Line Coverage (Minimum) | Branch Coverage (Minimum) |
| --- | ---: | ---: |
| Frontend | 75 % | 65 % |
| Backend | 80 % | 75 % |
| Kritische Business-Logik | 95 % | 90 % |
| Neuer oder geänderter Code | 85 % | 80 % |

Kritische Business-Logik umfasst insbesondere Authentifizierung, Autorisierung, XP-Berechnung, Level-Berechnung, Streaks, Badge-Vergabe und Task-Completion. Coverage ergänzt fachliche Tests, ersetzt sie aber nicht. Ausschlüsse (z. B. generierter Code) sind zu dokumentieren.

### 6.2 Allgemeine Grenzwerte

| Metrik | Zielwert |
| --- | ---: |
| Fehlgeschlagene Tests | 0 |
| Linting Errors | 0 |
| TypeScript Errors | 0 |
| Build Errors | 0 |
| Aktive bestätigte Secret Leaks | 0 |
| Kritische Vulnerabilities | 0 |
| Hohe Vulnerabilities | 0* |
| Neue bestätigte Security Bugs | 0 |
| Code-Duplikation bei neuem Code | ≤ 3 % |
| Cognitive Complexity pro Methode | ≤ 15 |
| SonarQube Security Rating | A |
| SonarQube Reliability Rating | A |
| SonarQube Maintainability Rating | A |
| Security Hotspots Reviewed | 100 % |

\* Ausnahmen nur mit dokumentierter Risikobewertung, Verantwortlichkeit und Behebungsfrist. Kompromittierte Secrets müssen unverzüglich widerrufen bzw. rotiert werden. SonarQube-Metriken werden verbindlich geprüft, sobald das Tool integriert ist.

## 7. Performance und Reliability

| Metrik | Zielwert |
| --- | ---: |
| API Response Time (p95) | ≤ 300 ms |
| Komplexe Statistikabfragen (p95) | ≤ 1'000 ms |
| HTTP 5xx Error Rate | < 0.1 % |
| Verfügbarkeit | ≥ 99.9 % |
| Largest Contentful Paint (LCP) | ≤ 2.5 s |
| Interaction to Next Paint (INP) | ≤ 200 ms |
| Cumulative Layout Shift (CLS) | ≤ 0.1 |
| Lighthouse Performance | ≥ 90 |
| Lighthouse Accessibility | ≥ 95 |
| Lighthouse Best Practices | ≥ 95 |
| Accessibility | WCAG 2.2 AA |

Die Performance-Ziele sind unter dokumentierten Last-, Datenmengen- und Netzwerkbedingungen zu messen. Core Web Vitals sind möglichst anhand realer Nutzungsdaten am 75. Perzentil zu bewerten. Lighthouse allein weist keine WCAG-Konformität nach. Die Verfügbarkeit ist ein angestrebtes SLO und keine zugesicherte SLA; insbesondere können SQLite-Volume-Deployments kurze Unterbrechungen verursachen.

## 8. Branch Protection

| Regel | develop | main |
| --- | --- | --- |
| Require Pull Request | MUSS | MUSS |
| Required Approvals | 1 | 1–2 |
| Require Status Checks | MUSS | MUSS |
| Require Conversation Resolution | MUSS | MUSS |
| Dismiss Stale Approvals | MUSS | MUSS |
| Require Approval of Most Recent Push | MUSS | MUSS |
| Block Force Pushes | MUSS | MUSS |
| Block Branch Deletion | MUSS | MUSS |
| Require Code Owners Review | KANN | MUSS |
| Require Linear History | KANN | MUSS |
| Restrict Direct Pushes / Bypass | MUSS | MUSS |

Erforderliche Status Checks müssen den tatsächlichen Job-Namen entsprechen. Die Anzahl der Reviews ist an die Teamgrösse anzupassen. Bei verpflichtendem linearem Verlauf sind passende Merge-Methoden zu verwenden.

## 9. Docker und Railway Security

| Massnahme | Ziel | Priorität |
| --- | --- | --- |
| Non-Root Container | Container ohne Root-Rechte ausführen | MUSS |
| Multi-Stage Builds | Kleine Production-Images | MUSS |
| Minimal Base Images | Angriffsfläche reduzieren | MUSS |
| Immutable Image Tags | Deployment über Commit-SHA oder Digest statt ausschliesslich latest | MUSS |
| Image Scanning | Vor Veröffentlichung und Deployment | MUSS |
| Secrets Management | GitHub Secrets / Railway Variables | MUSS |
| Least Privilege | Minimale Token- und Service-Berechtigungen | MUSS |
| Healthchecks | /health für Betriebsbereitschaft | MUSS |
| Persistentes SQLite-Volume | Benutzerdaten über Deployments erhalten | MUSS |
| SQLite Replicas | 1 Backend-Replik pro Datenbank-Volume | MUSS |
| Datenbankmigrationen | Versioniert, kontrolliert und beim Start mit verfügbarem Volume | MUSS |
| Datenbank-Backups | Mindestens täglich, konsistente SQLite-Sicherungen | MUSS |
| Backup Retention | Mindestens 30 Tage unter Beachtung der Datenschutzpflichten | MUSS |
| Recovery Point Objective (RPO) | ≤ 24 Stunden | SOLL |
| Recovery Time Objective (RTO) | ≤ 1 Stunde | SOLL |
| Rollback | Vorherige Image-Version wiederherstellen können | MUSS |
| Production Smoke Tests | Nach jedem Deployment | MUSS |
| Staging Environment | Getrennt von Production | SOLL |

Backups sind regelmässig durch Wiederherstellungstests zu überprüfen. Ein Image-Rollback macht Datenbankmigrationen nicht automatisch rückgängig. Migrationen müssen daher mit der Rollback-Strategie abgestimmt werden.

Die bisherige latest-basierte Deployment-Pipeline muss für unveränderliche Deployment-Versionen angepasst werden. Ein SHA-Tag allein garantiert keine Unveränderlichkeit; ein Digest oder erzwungene Tag-Immutability bietet stärkere Sicherheit.

## 10. CI/CD-Pipeline

```mermaid
flowchart TD
    A[Pull Request / Push] --> B[Security Checks]
    A --> C[Code Quality]
    A --> D[Unit / Integration / DB / E2E Tests]
    B --> E{CI Quality Gate}
    C --> E
    D --> E
    E -->|Fehler| X[Merge oder Deployment blockieren]
    E -->|Erfolg auf main| F[Docker Images bauen]
    F --> G[Image Scan / SBOM / Signing]
    G --> H{Release Quality Gate}
    H -->|Fehler| X
    H -->|Erfolg| I[Docker Hub Publish]
    I --> J[Railway Deployment]
    J --> K[Healthchecks und Production Smoke Tests]
    K -->|Fehler| L[Incident und kontrollierter Rollback]
    K -->|Erfolg| M[Monitoring]
```

### Deployment-Regeln

- Pull Requests und Pushes auf `develop`: CI ausführen, kein Production-Deployment.
- Pull Requests auf `main`: CI ausführen, kein Production-Deployment.
- Pushes auf `main`: CI ausführen; nur bei Erfolg und expliziter Produktionsfreigabe Images veröffentlichen und deployen. Ohne Produktionsfreigabe bleibt bei erfolgreichen Tests die CI grün und überspringt die Release-Jobs ausdrücklich.
- Manuelle Staging-Kandidaten: separater Freigabeschalter und geschütztes Environment mit unabhängiger Review; dieselben Scan-/Signaturprüfungen, keine Railway-Produktionscredentials oder Deployment-Aktionen. Produktionsfreigabe bleibt bis zum erfolgreichen Staging-Test deaktiviert.
- Manuelle Production-Deployments: ausschliesslich autorisierte Ausführung auf `main` mit denselben Quality-Gates.
- Railway Image Auto Updates deaktivieren, wenn GitHub Actions den Deployment-Zeitpunkt steuert.
- Beide Images müssen gebaut und geprüft sein, bevor das Production-Deployment beginnt.
- Production-Tests müssen die tatsächlich deployte Version und Betriebsbereitschaft überprüfen; ein erfolgreicher CLI-Aufruf allein reicht nicht aus.
- Bei fehlgeschlagenen verpflichtenden Checks keine Veröffentlichung bzw. kein Deployment zulassen.
- SOLL-Checks wie SBOM und Signing werden nach ihrer Einführung entsprechend der Release-Policy berücksichtigt.

## 11. Monitoring

| Tool | Einsatzbereich | Priorität |
| --- | --- | --- |
| Railway Metrics | CPU, RAM, Ressourcen | MUSS |
| UptimeRobot | Verfügbarkeitsüberwachung | SOLL |
| Sentry | Frontend- und Backend-Fehler | SOLL |
| OpenTelemetry | Tracing und Metriken | SOLL |
| Grafana | Zentrale Monitoring-Dashboards | KANN |
| k6 | Last- und Performance-Tests | SOLL |

Monitoring-Daten dürfen keine Secrets oder unnötigen personenbezogenen Informationen enthalten. Externe Monitoring-Dienste sind datenschutzrechtlich zu prüfen.

## 12. Empfohlene Repository-Dokumentation

```text
.github/
├── workflows/
│   ├── develop.yml
│   ├── main.yml
│   ├── security.yml
│   └── codeql.yml
├── dependabot.yml
├── CODEOWNERS
└── pull_request_template.md

docs/
├── security/
│   ├── security-requirements.md
│   ├── threat-model.md
│   └── vulnerability-management.md
├── quality/
│   ├── quality-gates.md
│   └── test-concept.md
└── deployment/
    ├── deployment-concept.md
    ├── rollback-strategy.md
    └── backup-strategy.md

SECURITY.md
CONTRIBUTING.md
CHANGELOG.md
.editorconfig
```

## 13. Implementierungsreihenfolge

- [ ] Branch Protection und verpflichtende Status Checks
- [ ] Dependabot, Secret Scanning, Push Protection und Gitleaks
- [ ] Linting, Formatting und Type Checking
- [ ] Unit-, Integration-, Datenbank- und E2E-Tests
- [ ] Coverage-Gates für Frontend, Backend und kritische Logik
- [ ] CodeQL oder gleichwertige SAST-Lösung
- [ ] Trivy-Scans vor Veröffentlichung der Images
- [ ] Sichere Docker-Images und unveränderliche Deployment-Versionen
- [ ] Railway Healthchecks und Production Smoke Tests
- [ ] Automatische SQLite-Backups und Wiederherstellungstests
- [ ] Application-Security-Anforderungen gegen ASVS prüfen
- [ ] SonarQube und Dependency Review
- [ ] OWASP ZAP, SBOM und Image Signing
- [ ] Staging, Monitoring, Performance- und Accessibility-Tests

## 14. Überprüfung und Ausnahmen

Die Richtlinien sind vor Releases und bei wesentlichen Architekturänderungen zu überprüfen. Abweichungen von verbindlichen Anforderungen müssen dokumentiert, risikobewertet, genehmigt und zeitlich begrenzt werden. Der tatsächliche Implementierungsstand ist separat zu erfassen; diese Datei stellt keinen Nachweis bereits implementierter Massnahmen dar.
