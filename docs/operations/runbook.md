# Runbook

## Publish

Push to `main`. GitHub Actions checks everything and publishes only if it all passes. Open pages show "There is a new version".

## Go back to a previous version

1. Run `git revert <commit>` and push. The same checks publish the previous behavior.
2. Faster: in **Actions**, open the last good run and choose **Re-run all jobs**.

## Failures

| Symptom                              | Look at                                       | Do                                                     |
| ------------------------------------ | --------------------------------------------- | ------------------------------------------------------ |
| The site does not change             | **Actions**, last run                         | Fix the check that failed                              |
| Restore stops with `NU1901`-`NU1904` | The advisory in the message                   | Update that package. Do not silence the warning        |
| `The_published_contract` fails       | The difference in `docs/api/openapi.json`     | If the change is intended: `UPDATE_DOCS=1 dotnet test` |
| GitHub Pages is down                 | [GitHub Status](https://www.githubstatus.com) | Whoever opened the page before still can use it        |
| A visitor sees a broken state        | The browser console                           | **Start over** deletes the sample data of that browser |

## Every month

Merge the Dependabot updates that pass the checks. .NET 10 has support until November 2028.

## Cost

Zero. GitHub Pages and Actions are free for public repositories.
