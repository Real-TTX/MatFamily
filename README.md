<div align="center">

<img src="docs/logo/matfamily.svg" width="96" alt="MatFamily" />

# MatFamily

**Der Familienplaner zum Selbsthosten: Kalender, Listen, Essensplan und Pinnwand an einem Ort.**

Ein App-Container und PostgreSQL. Port **7140**.

</div>

![Heute: Termine, Aufgaben, Essen und Listen auf einen Blick](docs/images/home-1280-light.png)

## Varianten

| | Repo |
|---|---|
| Web (Server, PWA) | **MatFamily** (dieses Repo) |
| iOS, später Android | [MatFamilyMobile](https://github.com/Real-TTX/MatFamilyMobile) |
| Desktop | [MatFamilyDesktop](https://github.com/Real-TTX/MatFamilyDesktop) |

## Was es kann

- **Kreise:** jede Familie ist ein eigener, getrennter Kreis; eine Person kann in mehreren sein. Jedes Mitglied hat eine Farbe und eine Rolle (Administrator,
  Erwachsener, Kind, Gast). Kinder, Oma oder der Hund gehören auch **ohne Konto** dazu. Eingeladen wird mit einem Link, der einmal und 7 Tage lang gilt.
- **Kalender:** Monat, Woche und Liste, nach Mitglied gefiltert. Termine mit Ort, Notiz, Erinnerung und Wiederholung; bei Serien „nur dieser“, „dieser und
  folgende“ oder „alle“. Private Termine sehen nur die Beteiligten. Geburtstage und fällige Aufgaben stehen mit drin.
- **Kalender-Abo:** eine geheime `.ics`-Adresse für Apple, Google oder Outlook, jederzeit neu erzeugbar.
- **Listen:** der Einkauf sortiert sich nach Abteilungen, „2 l Milch“ wird Menge und Ware, Gleiches wird zusammengezählt. Aufgaben haben Person, Frist und Wiederholung.
- **Rezepte und Essensplan:** Zutaten auf die Zahl der Personen umrechnen, die Woche planen, die Zutaten auf die Einkaufsliste setzen.
- **Pinnwand:** Nachrichten und Fotos mit Kommentaren und Herz. Aufnahmeort und Kameradaten werden aus Fotos entfernt.
- **Live:** was jemand anderes ändert, erscheint sofort im offenen Fenster.
- **Wenige Mitteilungen** (Web Push, auch als installierte App): Erinnerungen, was einen selbst betrifft, und eine Tagesübersicht.
- Deutsch und Englisch, hell und dunkel, Handy, Tablet und PC. Daten als JSON herunterladen, Konto endgültig löschen.

| Kalender | Essensplan |
|---|---|
| ![Kalender im Monat](docs/images/month-1280-light.png) | ![Essensplan der Woche](docs/images/meals-1280-light.png) |

| Einkauf | Rezept | Pinnwand | Heute, dunkel |
|---|---|---|---|
| ![Einkaufsliste](docs/images/shopping-390-light.png) | ![Rezept](docs/images/recipe-390-light.png) | ![Pinnwand](docs/images/board-390-light.png) | ![Heute, dunkel](docs/images/home-390-dark.png) |

Was noch kommt und warum es so gebaut ist, steht in [docs/CONCEPT.md](docs/CONCEPT.md).

## Starten

```bash
docker compose up -d                                       # Release (Branch main, Image :latest)
docker compose -f docker-compose.dev.yml up -d             # Development (Branch dev, Image :nightly) mit pgAdmin auf 7141
docker compose -f docker-compose.local.yml up -d --build   # aus dem Quellcode, mit pgAdmin (7141) und Postgres auf 7142
```

Dann **http://localhost:7140** öffnen und registrieren: Das erste Konto ist der Administrator. Danach ist die Registrierung geschlossen. Neue Leute kommen über eine
Einladung ihrer Familie dazu, der Administrator legt sie an (*Administration → Benutzer*), oder er öffnet die Registrierung (*Administration → System*).

Für den Betrieb im Internet das Datenbank-Passwort in der Compose-Datei **und** per `ConnectionStrings__Default` ändern und einen TLS-Proxy davor setzen. Ein Backup
des Volumes `db-data` enthält alles, auch die Fotos; `web-data` hält die Schlüssel der Sitzungen.

### Einstellungen (Umgebung)

Keine davon ist nötig.

| Variable | Bedeutung |
|---|---|
| `ConnectionStrings__Default` | Verbindung zu PostgreSQL |
| `DataDirectory` | Ordner für die Schlüssel der Sitzungen und die Verbindungen (Standard `/data`) |
| `MATFAMILY_ADMIN_PASSWORD` | legt beim ersten Start den Administrator `admin@matfamily.local` mit diesem Passwort an (mindestens 10 Zeichen) |
| `MAT_PUBLIC_URL` | öffentliche Adresse, für Einladungen und das Kalender-Abo |
| `MAT_API_KEY` | Schlüssel für die Plattform-API `/api/*` (Header `X-Api-Key`) |
| `MAT_FRAME_ANCESTORS` | Adressen, die MatFamily in einem Rahmen zeigen dürfen |
| `MATIDENTITY_AUTHORITY`, `MATIDENTITY_CLIENT_ID`, `MATIDENTITY_CLIENT_SECRET`, `MATIDENTITY_INTERNAL_URL` | Anmeldung über MatIdentity |

MatFamily verschickt keine E-Mails: Eine Einladung ist ein Link, den man selbst teilt.

## Plattform

MatFamily erfüllt den Plattform-Vertrag der Mat-Apps in Version 2 ([MatDesign `docs/PLATFORM.md`](https://github.com/Real-TTX/MatDesign/blob/main/docs/PLATFORM.md)):
`GET /api`, `/api/health`, `/api/state`, `/api/configure`, `/api/connections`, `POST /api/actions/cleanUp`. Es läuft ohne jede andere App.

Mit `MATIDENTITY_AUTHORITY` führt die Anmeldung zu MatIdentity (OpenID Connect mit PKCE). Adressen für den Client dort: Redirect `/signin-oidc`, nach der Abmeldung
`/signout-callback-oidc`, Back-Channel-Logout `/signout-backchannel`. Die lokale Anmeldung bleibt unter `/Account/Login?local=1`.

## Apps

Die Apps für iPhone und Desktop sprechen mit `/api/apps/v1` ([docs/APP-API.md](docs/APP-API.md)). Man meldet sich im Browser an und erlaubt dort den Code, den die App
zeigt; niemand tippt ein Passwort in eine App. *Einstellungen → Verbundene Apps* zeigt jedes Gerät, **Trennen** beendet es sofort.

## Entwicklung

- .NET 10, Razor Pages, EF Core mit PostgreSQL, MatUi. Aufbau und Regeln: [CLAUDE.md](CLAUDE.md).
- `dotnet build MatFamily.slnx`, `dotnet test`. Die Tests mit Datenbank brauchen `MATFAMILY_TEST_DB="Host=localhost;Port=5432;Username=postgres;Password=…"`; jede
  Testklasse legt dort eine eigene Datenbank an und löscht sie wieder. Ohne die Variable werden sie übersprungen.
- Browser: `cd tests/e2e && npm install && node seed.mjs http://localhost:7140 && node run.mjs http://localhost:7140`.

| Branch | Version | Image |
|---|---|---|
| `main` | `0.1.<build>-<datum>` | `ghcr.io/real-ttx/matfamily:latest` |
| `dev` | `nightly-<build>-<datum>` | `ghcr.io/real-ttx/matfamily:nightly` |
