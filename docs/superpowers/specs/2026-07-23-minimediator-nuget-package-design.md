# MiniMediator — NuGet packaging design

Date: 2026-07-23

## Context

`Minimediator.md` (repo root) is a complete, exact specification for the library's source
code — five files with exact contents, plus an acceptance checklist. That document is
authoritative for the library's design (dispatch mechanism, DI scanning, CQRS naming layer)
and must not be altered. This design covers only what `Minimediator.md` does not: how to
turn that source into a publishable NuGet package.

Repo: `git@github.com:chaleehub21/Minimediator.git`.

## Repo / solution layout

```
MiniMediator/
├── MiniMediator.sln
├── LICENSE                      (MIT)
├── .gitignore                   (standard VisualStudio/.NET ignore)
├── Minimediator.md              (source spec, kept as-is)
├── docs/superpowers/specs/...   (this file)
├── src/
│   └── MiniMediator/
│       ├── MiniMediator.csproj
│       ├── Contracts.cs
│       ├── Cqrs.cs
│       ├── Mediator.cs
│       ├── DependencyInjection.cs
│       └── README.md            (packed into the .nupkg; shown on NuGet.org)
└── tests/
    └── MiniMediator.Tests/
        ├── MiniMediator.Tests.csproj
        └── MediatorSmokeTests.cs
```

Rationale: `src`/`tests` split is standard for a library meant for NuGet distribution — it
keeps the test project's dependencies (xUnit, test SDK) out of the packed library, and
keeps the solution navigable as it's the conventional .NET OSS layout.

## Library project (`src/MiniMediator/MiniMediator.csproj`)

- `TargetFramework=net8.0`, `LangVersion=12`, `Nullable=enable`, `ImplicitUsings=enable`.
- Single package reference: `Microsoft.Extensions.DependencyInjection.Abstractions`.
- NuGet metadata:
  - `PackageId`: `MiniMediator`
  - `Version`: `1.0.0`
  - `Authors`: `wasupol.s`
  - `PackageLicenseExpression`: `MIT`
  - `RepositoryUrl` / `PackageProjectUrl`: `https://github.com/chaleehub21/Minimediator`
  - `PackageReadmeFile`: `README.md` (the file bundled next to the source, per
    `Minimediator.md`'s spec), included via `<None Include="README.md" Pack="true" PackagePath="\" />`
  - `Description`: short summary — "A small, from-scratch in-process mediator for .NET 8
    (request/handler, notifications, pipeline behaviors) — MIT-licensed MediatR-style
    replacement."
  - `GeneratePackageOnBuild=true` so `dotnet build`/`dotnet pack` both produce the `.nupkg`.

## Test project (`tests/MiniMediator.Tests`)

- xUnit, `TargetFramework=net8.0`, project reference to `src/MiniMediator`.
- Implements acceptance-checklist item 4 from `Minimediator.md`: one `IQuery<T>` +
  `IQueryHandler`, one `ICommand<T>` + `ICommandHandler`, registered via
  `AddMediator(cfg => cfg.RegisterServicesFromAssemblyContaining<...>())`, resolved as
  `ISender`, dispatched via both plain `Send` and the `.Query`/`.Command` extension sugar,
  asserting the expected responses.
- Not packed or referenced by the library — dev-only dependency.

## Git

- `git init` at repo root, `git remote add origin git@github.com:chaleehub21/Minimediator.git`.
- Add MIT `LICENSE` file and a standard .NET `.gitignore` (bin/, obj/, etc.).
- Initial commit includes: `Minimediator.md`, this spec, the solution, both projects, and
  the packed-README.

## Build / verification flow

1. `dotnet new sln` at root; `dotnet new classlib -n MiniMediator -o src/MiniMediator`;
   `dotnet new xunit -n MiniMediator.Tests -o tests/MiniMediator.Tests`; wire up
   `dotnet sln add` and the test→library project reference.
2. Replace the generated placeholder source with the five files from `Minimediator.md`,
   verbatim.
3. Set csproj metadata as above.
4. Write the smoke test.
5. `dotnet build` — fix only compile errors; do not change the design in `Minimediator.md`.
6. `dotnet test`.
7. `dotnet pack -c Release` to produce the `.nupkg` in `src/MiniMediator/bin/Release`.
8. Publishing to NuGet.org itself (`dotnet nuget push`) is left to the user, run manually
   with their own API key — no CI/CD workflow is being added.

## Out of scope

- No GitHub Actions / CI publishing pipeline (explicitly declined).
- No changes to the dispatch design, CQRS layer, or DI scanning logic specified in
  `Minimediator.md`.
- No additional source files beyond the five specified plus the test project.
