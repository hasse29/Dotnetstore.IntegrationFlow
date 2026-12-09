# Contributing

Thank you for helping. For anything larger than a small fix, open an issue first so that we can agree on the approach.

## Build and test

You need the .NET 11 SDK and the .NET 10 runtime, and Docker with Linux containers for the container tests.

```sh
dotnet build
dotnet test
dotnet test --filter-not-trait "Category=Docker" --ignore-exit-code 8   # without Docker
```

## Rules

- Warnings are errors.
- Every behavior change has a test. Tests that need Docker carry `[Trait("Category", "Docker")]`.
- Never synchronize with a fixed delay. Use signals, readiness probes, or polling with a timeout.
- Asynchronous operations take a `CancellationToken` and release what they create.
- Project references follow the table in the [implementation plan](docs/architecture/implementation-plan.md); architecture tests enforce it.
- Significant decisions get a record in [docs/architecture/decisions](docs/architecture/decisions/).
- Update the documentation with the code.

## Public API

The public API of each package is listed in `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt`, and the build fails when they do not match the code. Add new members to `PublicAPI.Unshipped.txt` (your IDE offers a code fix). Changing or removing a shipped member is a breaking change and needs discussion.

## Pull requests

Work on a branch and keep a pull request to one subject. CI must pass.

## Releasing (maintainers)

1. Move the entries in each `PublicAPI.Unshipped.txt` to `PublicAPI.Shipped.txt`, and update `CHANGELOG.md`.
2. Merge, then publish a GitHub release with a tag such as `v0.1.0`. The tag sets the version.
3. The release workflow builds, tests and packs. A second job, in the `nuget` environment, pushes the packages to NuGet.

Publishing relies on this setup, which is in place for this repository and is needed again for a fork or a renamed workflow:

- On nuget.org, add a [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) policy for this repository, the workflow `release.yml` and the environment `nuget`.
- In the repository, create the environment `nuget`, preferably with a required reviewer, and the variable `NUGET_USER` with your nuget.org profile name.
