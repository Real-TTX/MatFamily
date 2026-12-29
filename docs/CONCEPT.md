# MatFamily: Konzept

Stand 29.12.2026. MatFamily ist der Familienplaner der Mat-Familie, selbst gehostet: Kalender, Listen, Essen, Pinnwand und mehr für einen privaten **Kreis**.
Vorbild ist FamilyWall. Angesehen am 29.12.2026: Startseite, Preisseite, deutscher App-Store-Eintrag (Version 2026.12.1), Hilfe-Center (rund 45 Artikel) und
drei Testberichte. Play Store und die Seite mit gesammelten Nutzerkritiken ließen sich nicht lesen; Aussagen über Kritik stammen aus Testberichten und Hilfe-Artikeln.

## 1. Was FamilyWall kann

| Bereich | Funktionen | Tarif |
| --- | --- | --- |
| Kreise | mehrere getrennte Kreise je Person, Umschalter oben, eigene Mitglieder und Inhalte je Kreis, Rolle Administrator | frei, Premium-Funktionen in bis zu 5 Kreisen |
| Mitglieder | Einladung per E-Mail, SMS oder Link; **Kinderkonto ohne E-Mail** mit Anmeldename und Passwort | frei |
| Kalender | Farbe je Person, Teilnehmer, Wiederholung, mehrere Erinnerungen, Ort, Notiz, Anhang, sichtbar für alle oder nur Beteiligte; Aufgaben, Mahlzeiten und Stundenpläne einblendbar; iCal-Adresse zum Abonnieren | frei; Google, Outlook und fremde iCal-Adressen Premium |
| Listen | Einkauf und Aufgaben, zuweisen, Frist, Erinnerung, Wiederholung, Warengruppen beim Tippen, offline abhaken | frei |
| Rezepte, Essensplan | Rezepte speichern, aus dem Web übernehmen; Wochenplan mit Mahlzeiten, Zutaten auf die Einkaufsliste | Rezepte frei, Plan Premium |
| Nachrichten, Galerie | kurze Nachrichten, private Alben, Favoriten; Sprache und Video | frei, Sprache und Video Premium |
| Kontakte | Verzeichnis mit Art (Babysitter, Großeltern …) und Notiz | frei |
| Stundenpläne | je Person, auch im Wechsel der Wochen, per Adresse übernehmen | Premium |
| Budget | Ausgaben, Grenze je Kategorie, Beginn des Zeitraums, Währung | Premium |
| Dokumente | private oder gemeinsame Ordner | Premium |
| Ortung | je Person nie, immer, eine Stunde oder nur an Orten; Meldung bei Ankunft und Abfahrt | Premium |
| Sonst | Widgets, Web, Wanddisplay, Anbindung an KI-Assistenten (MCP) | gemischt |

**Schwächen, die MatFamily vermeiden will:** Kalender-Abgleich mit Ausfällen, Fehler beim Ändern von Serienterminen, zu viele Mitteilungen, langes Einrichten
mit vielen Rückfragen, Systemmeldungen und Beiträge sehen gleich aus, Dokumente ohne Vorschau, viele Grundfunktionen nur gegen Geld, 100 MB Speicher.

## 2. Was MatFamily daraus macht

1. **Ein Kreis ist der Behälter.** Alles gehört zu genau einem Kreis. Wer nicht Mitglied ist, bekommt 404.
2. **Ein Mitglied ist keine Anmeldung.** Ein Kind, die Oma oder der Hund steht im Kreis, auch ohne Konto. Termine und Aufgaben zeigen auf das Mitglied; ein Konto
   kann später dazukommen, und nichts muss umgezogen werden.
3. **Alles läuft im Kalender zusammen**: Termine, Aufgaben mit Frist, Mahlzeiten, Geburtstage, später Stundenpläne und fremde Kalender. Jede Quelle lässt sich ausblenden.
4. **Serientermine sind sauber**: „nur dieser“, „dieser und folgende“, „alle“, mit Tests für jede Regel in `MatFamily.Domain`.
5. **Wenige Mitteilungen**: Erinnerungen und das, was einen selbst betrifft, sofort. Alles andere in einer Tagesübersicht.
6. **In einer Minute fertig**: Name des Kreises, Mitglieder, los. Kein Rundgang, keine Bezahlschranke.

## 3. Stufen

| Stufe | Inhalt |
| --- | --- |
| **1 (Web)** | Kreise, Mitglieder mit Farbe und Rolle, Einladung per Link, Start, Kalender mit Serien, Listen (Einkauf, Aufgaben), Rezepte und Essensplan, Pinnwand mit Fotos, Mitteilungen, iCal-Adresse zum Abonnieren, App-API |
| **2 (Web)** | Kinderkonto ohne E-Mail, Stundenpläne, fremde Kalender per iCal-Adresse, Rezept aus dem Web, Nachrichten, Kontakte, Dokumente, Budget |
| **3 (iOS)** | `MatFamilyMobile`: alles aus Stufe 1, Widgets, Kurzbefehle; danach Ortung mit Orten (braucht das Telefon) |
| **4 (Desktop)** | `MatFamilyDesktop`: Client desselben Servers |
| **5 (MatCloud)** | Modul für MatCloud (`MatFamily.CloudModule`, [CLOUD-MODULE.md](CLOUD-MODULE.md)); die Apps verbinden sich mit MatCloud oder einem eigenen MatFamily |

## 4. Aufbau

- `src/MatFamily.Domain`: reine Regeln ohne Datenbank und Web (Wiederholung, Warengruppen, Mengen).
- `src/MatFamily.Web`: das Produkt (Daten im Schema `matfamily`, Businesslayer, Seiten, APIs). Kennt seinen Gastgeber nur über `IFamilyHost`.
- `src/MatFamily`: die eigenständige Hülle (Konten, Anmeldung, Verwaltung, MatPlatform, PWA).
- Seiten rufen nur Services auf. Kein `DbContext` und kein SQL im Frontend.

## 5. Datenmodell (Stufe 1)

| Tabelle | Inhalt |
| --- | --- |
| `Person` | das Konto des Gastgebers mit Zeitzone, Sprache, Mitteilungen |
| `Circle` | Name, Farbe, Schlüssel der iCal-Adresse |
| `Member` | Kreis, Person (leer = ohne Konto), Name, Farbe, Rolle (`Admin`, `Adult`, `Child`, `Guest`), Geburtstag |
| `Invite` | Kreis, Schlüssel, Rolle, optional das Mitglied, das ein Konto bekommt, Ablauf |
| `CalendarEvent` | Titel, Beginn, Ende, ganztägig, Ort, Notiz, Regel, sichtbar für alle oder Beteiligte, Erinnerungen |
| `EventMember` | wer dabei ist |
| `EventChange` | ein einzelner Tag einer Serie: abgesagt oder verschoben |
| `FamilyList`, `ListItem` | Listen (Einkauf, Aufgaben, Sonstiges) und ihre Einträge mit Menge, Warengruppe, Mitglied, Frist, Regel |
| `Recipe`, `Meal` | Rezepte mit Zutaten, Mahlzeiten je Tag und Art |
| `Post`, `PostComment`, `PostLike`, `Photo` | Pinnwand; Fotos als Bytes in der Datenbank, ein Backup reicht |

**Rechte:** `Admin` verwaltet Kreis und Mitglieder. `Adult` und `Child` ändern Inhalte, `Child` löscht nur Eigenes. `Guest` liest und kommentiert.
