# CLAUDE.md

Guidance for working in this repository. Keep it in sync with the code.

## What MatFamily is

A self-hosted family organizer after FamilyWall (docs/CONCEPT.md: what was looked at, what MatFamily makes of it, the stages). A family is a **circle**; everything belongs to
exactly one circle, and whoever is no member gets 404. A **member is not an account**: a child, a grandmother or a dog is a member without one, an account may come later.
Calendar with series, lists (shopping by aisle, tasks), recipes and meal plan, board with photos. UI in **English and German**. Port **7140** (pgAdmin 7141, PostgreSQL 7142).
Accent **#b0506e**, icon: a house with a heart. The German word for circle is "Kreis", the page of its members is "Familie".

Stack: .NET 10, Razor Pages, EF Core + PostgreSQL, **MatUi** of MatDesign (a copy in `src/MatFamily/wwwroot/matui`, never edited here) and **MatPlatform** (a copy in
`src/MatFamily/MatPlatform`, never edited here). The rules of MatDesign (`../MatDesign/src/MatDesign.Core/RuleBook.cs`) apply.

Apps: `MatFamilyMobile` (iOS), `MatFamilyDesktop`; both use `/api/apps/v1` (docs/APP-API.md).

## Product and shell (MatDesign docs/PRODUCT-MODULES.md)

- `src/MatFamily.Domain`: pure rules without database and web: `Calendar/Repeat` (series), `Calendar/ICalendar`, `Shopping/Aisles`, `Shopping/Amounts` ("2 l Milch", adding up),
  `Photos/Pictures` (type and size of a picture, the data of the camera removed), `Texts`.
- `src/MatFamily.Web`: **the product**, a Razor class library: `Data/` (schema `matfamily`, own migrations), `Services/` (business layer), `Pages/`, `Api/`, `Controls/`, texts, css, js.
  It knows its host only through `Hosting/IFamilyHost`; the module for MatCloud hosts the same library. No reference to the shell or to MatPlatform.
- `src/MatFamily.CloudModule`: the adapter that makes it a module of MatCloud (docs/CLOUD-MODULE.md). A change of Domain, Web or the adapter raises `MatFamilyModuleVersion` once that version is published.
- `src/MatFamily`: **the standalone shell**: `Program`, accounts and sessions, sign-in, MatIdentity, device sign-in, administration, platform contract, layout, PWA.
- `tests/MatFamily.Tests/Product/ArchitectureTests.cs` holds these borders.
- Pages and endpoints call services only: **no `DbContext`, no SQL outside `Services` and `Data`**. They read the person through `CurrentPerson` and the circle through
  `FamilyContext` (`FamilyPageModel.Family`), never `HttpContext` below the pages.
- Services answer with `Outcome<T>` / `Problem` (missing, denied, a field with a text); pages and API translate that, they never throw for a wrong input.

## Build, run, test

- `dotnet build MatFamily.slnx`, `dotnet test`. Tests that need PostgreSQL read `MATFAMILY_TEST_DB` (an admin connection string, a database per test class) and are skipped without it.
- Container: `./scripts/redeploy.ps1` (`-Clean` = empty database), stack `docker-compose.local.yml`. Compose files have no `${}` placeholders.
- Browser: `tests/e2e` (`npm install`): `seed.mjs <url>` makes a sample family over the app API, `run.mjs <url>` checks a circle of its own, `shots.mjs <url> <folder> [widths] [schemes] [pages]`
  takes pictures, `sheet.mjs` puts them side by side. Playwright with its own headless shell, never an installed Edge or Chrome. Look at a new page at 390, 820 and 1280 px, light and dark.
- `scripts/test-token.mjs <url>` gets a token for the app API of a test server (`admin@example.com` / `Start12345`).
- Migrations: product `dotnet ef migrations add <Name> -p src/MatFamily.Web -s src/MatFamily.Web -o Data/Migrations --context MatFamilyDb`; accounts of the shell
  `dotnet ef migrations add <Name> -p src/MatFamily -s src/MatFamily -o Data/Migrations --context AppDbContext`. Both run at start-up, the shell's first.

## Conventions

- **Texts**: every text in `Resources/Texts/*.json`, `{ "en", "de" }`; views `@L["Key"]`, code `Text.T("Key", args)`, scripts keys `Js.*`. `TextCatalogTests` fails for a missing key.
  Few words: a page says what to do, not how it works.
- **Links** only through `asp-page` / `Url.Page` (a host may prefix the pages); scripts use `MatFamilyHost.page()` / `.api()`. Every page of the product names `Layout = "_MatFamilyLayout"`.
- **Partials** take a record of `Pages/FamilyViews.cs` as their model, never a tuple (the pages then fail at run time only).
- **Fields** through `<mf-field>` (kinds date, time, select, picker, radios, check …): no native `<select>` or `type=date|time`. Dependent fields `show-if`. Buttons of a form `<mf-buttons>`.
- **Lists**: a list page and a separate page to edit, no inline editing. An empty list offers its first entry (`_FamilyEmpty`).
- **Icons** `Ui.Icon(name)`; colours of members and lists through `Palette.Class(color)` (attributes and classes, no inline styles).
- **CSP** without inline script and style.
- **Live**: a change goes through `LiveService`; `js/family.js` sends forms marked `data-mf-live` in the background and takes the parts marked `data-mf-region` (with an id) from the
  answer. A stream ends after ten minutes (`LiveStream.Longest`) and is opened again, so a removed device meets its 401. Everything works without the script too. The parts are not replaced while somebody types or has a dialog open.
- **Series**: an event stays one row; `EventChange` holds a single day that was moved or cancelled. "This and following" splits the series. Rules live in `Repeat`, with a test for each.
- **Roles**: `Admin` runs the circle, `Adult` and `Child` change content, `Child` deletes only their own, `Guest` reads and comments. The services check it (`FamilyContext.CanEdit`, `CanDelete`, `IsAdmin`).
- **Private events** are visible to those who take part and whoever made them, also in the feed and the API.
- **Photos** are bytes in the database (one backup is enough), made smaller by the browser, without the data of the camera and without what hangs on behind the picture; only members of the circle can open them.
  A cache asks every time (`no-cache` with an `ETag`; 304 only after the rights were checked).
  A deleted photo goes for good at once, with its bytes; those of a deleted circle rest for 30 days but count for nobody's storage.
- **Notifications**: `NotificationService` (reminders, what concerns the person, a daily overview), `PushService` (Web Push, only to the known push services).
  A subscription outlives the session: signing out and the first page of somebody else end it (`js/shell.js`; a form that signs out has `data-mf-signout`).
  The address of a browser is a secret: it is in no log. Nobody hears anything while the host has switched MatFamily off.
- **Registration** is closed after the first account; whoever holds an invitation that works may register (`/Join/{token}`, the token is the secret, works once, 7 days).
- **GDPR**: `PersonDataService` and `AccountDataService` export and erase; a new table with data of a person goes into both.
- **App API**: a new field goes into `AppRecords`, a new feature gets its name in `features` of `me`; docs/APP-API.md follows.
- **Database**: PascalCase singular tables, `Id` BIGINT, `CreateDate/CreateUserId/UpdateDate/UpdateUserId`, `UpdateState` for soft delete, a uuid `Token` where a key is a secret.
  Days and times of events are `DateOnly`/`TimeOnly` in the zone of the family's people, moments are UTC.
- **PWA**: `wwwroot/sw.js` keeps the static files and `offline.html` only. Raise `VERSION` there when one of the shell files changes.
- **Code**: Microsoft C# conventions, file-scoped namespaces, English identifiers and comments.
- **Git**: commit under the user's name only, never a Claude/Anthropic co-author trailer or a "generated with" line. Branches `main` (release) and `dev` (nightly).
