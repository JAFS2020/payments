# Test plan

| Level         | What it checks                                                | Where                             |
| ------------- | ------------------------------------------------------------- | --------------------------------- |
| Rules         | Money, limits, log and the till, with a bank that fails       | `TillTests`, `AuditTrailTests`    |
| Contract      | The same promises against the browser router and the real API | `PaymentContract`                 |
| Documents     | Stories have a proof, links work, OpenAPI matches the code    | `DocumentationTests`              |
| Browser       | Whole journeys on desktop and mobile, with the network cut    | `tests/browser/payments.spec.js`  |
| Accessibility | axe on each screen                                            | `tests/browser/payments.spec.js`  |
| Endurance     | Memory after 225 screen changes and 15 reloads mid-payment    | `tests/browser/endurance.spec.js` |

Everything runs on each push. Nothing is published if one check fails.

## Endurance results

Measured on 22 December 2026, in Chrome, after 15 rounds of warm-up:

| 60 more rounds over every screen | Before  | After   |
| -------------------------------- | ------- | ------- |
| Memory of JavaScript             | 4.8 MB  | 5.3 MB  |
| Memory of .NET                   | 46.1 MB | 46.1 MB |
| Page nodes                       | 401     | 401     |
| Listeners                        | 23      | 23      |

After 15 reloads at different moments of a payment there was one copy of the page saved, no payment waiting and no number repeated.

## Not covered

Safari and Firefox are not in the automatic tests. There is no load test of the API because it is not deployed.
