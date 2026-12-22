# Contributing

1. Create a branch: `feat/short-name` or `fix/short-name`.
2. Write the test first. If you change what a person can do, update the [user stories](docs/product/user-stories.md).
3. Run `dotnet format`, `dotnet test` and `npx prettier --write .`
4. Name the commit with [Conventional Commits](https://www.conventionalcommits.org): `feat: return part of a payment`.
5. Open a pull request. One change in each.

## Done means

- The rule lives in the core, not in the screen.
- There is a test that fails without the change.
- It works on a phone, with a keyboard and without internet.
- The message to the person says what happened and what to do.
