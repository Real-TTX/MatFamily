// A token of the device sign-in from a TEST MatFamily, for the apps (Desktop / iOS) and their tests:
//   node scripts/test-token.mjs http://<test-matfamily>:<port> [client] [device name]
// Signs in with the test account admin@example.com / Start12345 (registers it when the MatFamily is fresh: the first account becomes the administrator), starts a
// device sign-in, allows it in the web like a person and prints the token (mfa_…). MATFAMILY_E2E_EMAIL / MATFAMILY_E2E_PASSWORD name another account.
import { Person } from '../tests/e2e/web.mjs';

const [base, client, deviceName] = process.argv.slice(2);
if (!base) {
  console.error('usage: node scripts/test-token.mjs <MatFamily> [client] [device name]');
  process.exit(2);
}

console.log(await (await new Person(base).signIn()).token(client, deviceName));
