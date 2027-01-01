# MatFamily: API for apps

`/api/apps/v1`, used by MatFamily for iPhone (`MatFamilyMobile`) and on a computer (`MatFamilyDesktop`). Source: `src/MatFamily.Web/Api/AppsApi.cs`, the records in
`src/MatFamily.Web/Services/Apps/AppRecords.cs`, the sign-in in `src/MatFamily/Api/DeviceSignInApi.cs`. The endpoints call the same services as the pages.

In MatCloud the same calls are at `/api/v1/family`, with the token of MatCloud and its sign-in instead of `device/…` (docs/CLOUD-MODULE.md).

## Rules

- `Authorization: Bearer mfa_…` on every call but the sign-in. The cookie of the browser is never accepted here, the token never opens a page.
- JSON in camelCase, every property is written (also `null`). Moments are UTC (`2026-12-29T09:47:10Z`), days `2026-12-29`, times `17:00` in the zone of the person.
- In a body names are read without regard to case, unknown fields are ignored, ids may be numbers or strings. A `PUT` replaces the whole record: send all fields.
- Errors: `{ "error", "message", "field"? }`, the message in the language of the person.

| Status | Meaning |
| --- | --- |
| 400 | the body is no JSON object |
| 401 | the token does not work (any more): sign in again |
| 403 | the role in the circle may not do this |
| 404 | does not exist, or not for this person; also a path or a method this server does not know (an app that is newer than the server) |
| 422 | a value does not fit, `field` names it |
| 429 | too many calls (600 a minute per token, 30 a minute per address for the sign-in), `error` is `rate_limited` |

## Sign-in of a device

Nobody types a password into an app: the app shows a code, the person allows it in the browser.

1. `POST device/start` `{ "client": "matfamily-ios" | "matfamily-desktop", "deviceName": "iPhone" }` → `deviceCode`, `userCode`, the address to open, the interval.
2. The app opens the address (`/Account/Apps/Link?code=…`), the person compares the code and allows it.
3. `POST device/poll` `{ "deviceCode" }` → 428 `authorization_pending`, 400 `access_denied` or `expired_token`, or `{ "token", "accountName" }`.

`POST device/logout` ends the token of the device that calls it.

`node scripts/test-token.mjs http://localhost:7140` does it for a test server.

## Calls

| Call | Body or query | Answer |
| --- | --- | --- |
| `GET me` | | `{ person, circles[], current, colors[], aisles[], features[] }` |
| `GET live` | | Server-Sent Events: `changed` after a change of somebody else, a comment every 25 s. It ends after ten minutes: connect again and look for what has changed; a 401 then means that the device was removed |
| `GET photos/{id}` | | the picture as it was sent (without the data of the camera), with an `ETag`; asked again with `If-None-Match`: 304, or 404 once the person may no longer see it |
| `POST circles` | `name`, `color` | the new circle |
| `GET invites/{token}` | | who invites to which circle; 404 when it does not work |
| `POST invites/{token}/join` | | the circle |

Everything else belongs to a circle, `circles/{circle}/…`:

| Call | Body or query | Answer |
| --- | --- | --- |
| `GET` (empty) | | the circle with its members |
| `PUT` (empty) | `name`, `color` | the circle |
| `DELETE` (empty) | | 204, administrators only |
| `POST select` | | 204, the circle the person sees first |
| `GET home` | | today: `now`, `soon`, `tasks`, `lists`, `meals`, `posts` |
| `POST members`, `PUT`/`DELETE members/{id}` | `name`, `color`, `role`, `birthday` | the member |
| `GET`/`POST invites`, `DELETE invites/{id}` | `role`, `memberId` | the invitation with its `url`, works once, 7 days |
| `POST feed`, `DELETE feed` | `renew` | `{ url }` of the calendar feed (.ics) |
| `GET events` | `from`, `to`, `member` | occurrences, birthdays included (`eventId` null), each with its `reminder` in minutes |
| `GET events/{id}` | | the event |
| `POST events` | `title`, `start`, `startTime`, `end`, `endTime`, `location`, `notes`, `rule`, `isPrivate`, `reminder` (minutes), `members[]` | the event |
| `PUT events/{id}` | as above and `date`, `scope` (`one`, `following`, `all`) | the event |
| `DELETE events/{id}` | `date`, `scope` | 204 |
| `GET lists`, `GET lists/{id}` | | the lists; `{ list, items[] }` |
| `POST lists`, `PUT`/`DELETE lists/{id}` | `name`, `kind` (`shopping`, `tasks`, `other`), `color` | the list |
| `POST lists/{id}/items` | `text` (one entry per line, "2 l Milch") | the list with its items; `added`: the ids of the entries that are new or were raised |
| `POST lists/{id}/clear` | | removes what is checked, answers the list with its items |
| `GET tasks` | `to`, `mine` | what is due until then |
| `PUT`/`DELETE items/{id}` | `text`, `quantity`, `aisle`, `notes`, `assignee`, `due`, `dueTime`, `rule` | the entry |
| `POST items/{id}/check` | `done` | the entry; a repeating task moves on to its next day |
| `GET recipes`, `GET recipes/{id}` | `q`; `servings` | the recipes; one with `ingredients` as typed, `lines` for that many servings, `steps`, `source` |
| `POST recipes`, `PUT recipes/{id}` | JSON or a form: `name`, `ingredients`, `steps`, `servings`, `minutes`, `source`, `favorite`, `photo` (file), `removePhoto` | the recipe |
| `POST recipes/{id}/favorite`, `DELETE recipes/{id}` | `on` | the recipe |
| `GET meals` | `from`, `to` (7 days without them) | the meals |
| `POST meals`, `PUT`/`DELETE meals/{id}` | `date`, `kind` (`breakfast`, `lunch`, `dinner`, `snack`), `text`, `recipeId` | the meal |
| `GET meals/needs` | `from`, `to` | the ingredients of these days, added up, as lines |
| `POST shop` | `listId`, `lines[]` | puts lines onto a shopping list, answers it with its items |
| `GET posts`, `GET posts/{id}` | `before`, `limit` | `{ posts[], more }`; the post |
| `POST posts` | a form: `text`, `photos` (files), or JSON with `text` | the post |
| `POST posts/{id}/like`, `DELETE posts/{id}` | `on` | the post; 204 |
| `POST posts/{id}/comments`, `DELETE comments/{id}` | `text` | the post; 204 |

`rule` is a part of RFC 5545: `FREQ=WEEKLY;BYDAY=TU,TH`, with `INTERVAL` and `UNTIL`; `ruleText` says it in words.

## Adding a call

A new feature gets its name in `features` of `me`, so that an app can tell an older server from a newer one. The app keeps working without it.
