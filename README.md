# Cauce Payments

A cash register that keeps selling without internet. **[Open it](https://jafs2020.github.io/payments/)** and pull the red lever.

There is no server and nothing to install. The C# rules run in your browser, and the page also opens offline.

| Try this                             | What it proves                                                  |
| ------------------------------------ | --------------------------------------------------------------- |
| Pull the lever, charge, plug it back | Payments wait encrypted on the device and arrive in order, once |
| Turn the bank off                    | It retries with longer pauses and loses nothing                 |
| Press "Send the last one again"      | A double tap never charges twice                                |
| Return money as a cashier            | The rule is in the API (403), not only in the button            |
| Change the past in the log           | Each entry seals the one before                                 |
| Take a note and close the day        | The difference shows up and stays written                       |

Open the developer tools: each action is a real HTTP request with its status code.

## How it is built

```
Core   Domain, use cases and the till. Pure C#, no framework.
  ├── Web   Blazor WebAssembly. Answers /api through a service worker.
  └── Api   ASP.NET Core. The same use cases on a real server.
```

The same contract tests run against both, so the simulation cannot drift from the real API. Everything is explained in [the documentation](docs/README.md).

**Real:** the rules, the API, the cryptography, the offline mode and the tests.
**Simulated:** the bank, the internet lever, the role key and the sales. The API is not deployed.

## Run it

You need .NET 10 and Node 24.

```
dotnet test
dotnet run --project src/Cauce.Payments.Api
dotnet publish src/Cauce.Payments.Web -c Release -o dist/publish
```

For the browser tests, copy `dist/publish/wwwroot` to `dist/site/payments`, then run `npm ci` and `npm run test:e2e`.
