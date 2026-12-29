# MatFamily in MatCloud

`src/MatFamily.CloudModule` is the adapter that makes the product `MatFamily.Web` a module of MatCloud (contract `MatCloud.Modules`, MatDesign `docs/PRODUCT-MODULES.md`). It holds no
feature of its own: what the family can do is written in `MatFamily.Web` and works in both places. MatCloud contains no code of MatFamily.

| What | In MatCloud | On its own |
| --- | --- | --- |
| Pages | `/Family/…` | `/…` |
| API for apps | `/api/v1/family` | `/api/apps/v1` |
| What the pages fetch, changes | `/live/family` | `/api/app` |
| Calendar address | `/api/v1/family/calendar/<key>.ics` | `/calendar/feed/<key>.ics` |
| Worker of the notifications | `/Family/sw.js` | `/sw.js` |
| Export | `/Family/Data` | `/Account/Data` |
| Sign-in of an app | MatCloud's (`/api/v1/devices/link`, app id `family`) | `device/start`, `device/poll` |

- **People**: a MatCloud account is a person of MatFamily. Circles are shared by invitation between the accounts of the cloud; who is no member gets 404.
- **Data**: the schema `matfamily` with its own migrations, in the database of MatCloud. The photos count towards the storage of the account; without space an upload is refused (`IFamilyHost.StorageProblemAsync`).
- **An account goes**: its data goes with it (`PersonDataService`). Nothing is moved between a MatFamily of its own and MatCloud.
- **Apps**: MatFamilyMobile and MatFamilyDesktop know both places; a MatCloud from before the module answers the sign-in with an error at the field `app`.

## Version and packages

`MatFamilyModuleVersion` (`Directory.Build.props`) is the version of the three packages `MatFamily.Domain`, `MatFamily.Web` and `MatFamily.CloudModule`; a published version never changes.
`.github/workflows/module.yml` tests, packs and publishes them to GitHub Packages. MatCloud takes them with its own `MatFamilyModuleVersion`.

Restoring needs `MatCloud.Modules` from GitHub Packages: `NUGET_AUTH_TOKEN` with `read:packages` (`nuget.config`). The standalone image needs none of it.

**Open**: this repository is private, MatCloud is public. MatCloud's build can only take the packages when it is allowed to read them.

## Tests

`tests/MatFamily.CloudModule.Tests` run the module in a small stand-in of MatCloud (`MATFAMILY_TEST_DB`); MatCloud's `FamilyModuleTests` run the packages in the real one.
`MATFAMILY_E2E_CLOUD=1 node run.mjs <url>` (`tests/e2e`) checks a TEST MatCloud in the browser.
