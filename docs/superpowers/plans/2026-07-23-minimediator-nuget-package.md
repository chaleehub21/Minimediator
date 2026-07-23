# MiniMediator NuGet Package Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn the exact library design in `Minimediator.md` into a buildable, tested, NuGet-packable .NET 8 solution at the repo root, committed to `git@github.com:chaleehub21/Minimediator.git`.

**Architecture:** `src/MiniMediator` is the packable class library (net8.0, one dependency: `Microsoft.Extensions.DependencyInjection.Abstractions`); `tests/MiniMediator.Tests` is an xUnit project that project-references the library and exercises it through DI, never through internals. The library's five source files are copied verbatim from `Minimediator.md` — no task in this plan may change their contents, only csproj/test/repo scaffolding around them.

**Tech Stack:** .NET 8 SDK, C# 12, xUnit, Microsoft.Extensions.DependencyInjection (test project only), Microsoft.Extensions.DependencyInjection.Abstractions (library).

## Global Constraints

- Target framework `net8.0`, `LangVersion` 12, `Nullable` enabled, in every project.
- Library's only package dependency: `Microsoft.Extensions.DependencyInjection.Abstractions` (MIT).
- Namespace `MiniMediator` throughout the library — do not rename.
- The five library files (`Contracts.cs`, `Cqrs.cs`, `Mediator.cs`, `DependencyInjection.cs`, `README.md`) must match `Minimediator.md` verbatim. Do not alter the dispatch design (cached wrappers, `Reverse().Aggregate` behavior composition, transient/scoped mediator lifetime, thin `ICommand`/`IQuery` interfaces).
- After creating library files, run `dotnet build` and fix only compile errors — never change the design to make something compile.
- NuGet metadata: `PackageId=MiniMediator`, `Version=1.0.0`, `Authors=wasupol.s`, `PackageLicenseExpression=MIT`, `RepositoryUrl`/`PackageProjectUrl=https://github.com/chaleehub21/Minimediator`.
- No GitHub Actions / CI publishing pipeline — packing only, push is manual.
- Git remote `origin` is already set to `git@github.com:chaleehub21/Minimediator.git`; repo already has one commit (spec + design doc). Do not force-push or rewrite that history.

---

### Task 1: Scaffold the solution and project skeletons

**Files:**
- Create: `MiniMediator.sln`
- Create: `src/MiniMediator/MiniMediator.csproj`
- Create: `tests/MiniMediator.Tests/MiniMediator.Tests.csproj`
- Delete: `src/MiniMediator/Class1.cs` (template placeholder)
- Delete: `tests/MiniMediator.Tests/UnitTest1.cs` (template placeholder)

**Interfaces:**
- Produces: two projects added to the solution; `tests/MiniMediator.Tests` has a `ProjectReference` to `src/MiniMediator/MiniMediator.csproj`. Later tasks add source files into these two directories.

- [ ] **Step 1: Create the solution file and both project skeletons**

Run from the repo root (`/home/wasupol/Documents/ForFun/dotnet_project/MiniMediator`):

```bash
dotnet new sln -n MiniMediator
dotnet new classlib -n MiniMediator -o src/MiniMediator --framework net8.0
dotnet new xunit -n MiniMediator.Tests -o tests/MiniMediator.Tests --framework net8.0
rm src/MiniMediator/Class1.cs
rm tests/MiniMediator.Tests/UnitTest1.cs
```

- [ ] **Step 2: Add both projects to the solution and wire the test→library reference**

```bash
dotnet sln MiniMediator.sln add src/MiniMediator/MiniMediator.csproj tests/MiniMediator.Tests/MiniMediator.Tests.csproj
dotnet add tests/MiniMediator.Tests/MiniMediator.Tests.csproj reference src/MiniMediator/MiniMediator.csproj
```

- [ ] **Step 3: Verify the empty skeleton builds**

Run: `dotnet build`
Expected: `Build succeeded.` (no source files yet, so nothing to actually test — this only confirms the solution/project wiring is valid)

- [ ] **Step 4: Commit**

```bash
git add MiniMediator.sln src/MiniMediator/MiniMediator.csproj tests/MiniMediator.Tests/MiniMediator.Tests.csproj
git commit -m "Scaffold MiniMediator solution and project skeletons"
```

---

### Task 2: Set library csproj NuGet metadata and dependency

**Files:**
- Modify: `src/MiniMediator/MiniMediator.csproj`

**Interfaces:**
- Consumes: nothing from other tasks.
- Produces: a csproj that resolves `Microsoft.Extensions.DependencyInjection.Abstractions` and carries all NuGet package metadata, so `dotnet pack`/`dotnet build` in Task 5 produce a correctly labeled `.nupkg`.

- [ ] **Step 1: Add the DI abstractions package reference**

```bash
dotnet add src/MiniMediator/MiniMediator.csproj package Microsoft.Extensions.DependencyInjection.Abstractions --version 8.0.0
```

- [ ] **Step 2: Replace the csproj contents with the full metadata**

Overwrite `src/MiniMediator/MiniMediator.csproj` with:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <LangVersion>12</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <PropertyGroup>
    <PackageId>MiniMediator</PackageId>
    <Version>1.0.0</Version>
    <Authors>wasupol.s</Authors>
    <Description>A small, from-scratch in-process mediator for .NET 8 (request/handler, notifications, pipeline behaviors) - an MIT-licensed MediatR-style replacement.</Description>
    <PackageLicenseExpression>MIT</PackageLicenseExpression>
    <RepositoryUrl>https://github.com/chaleehub21/Minimediator</RepositoryUrl>
    <PackageProjectUrl>https://github.com/chaleehub21/Minimediator</PackageProjectUrl>
    <PackageReadmeFile>README.md</PackageReadmeFile>
    <GeneratePackageOnBuild>true</GeneratePackageOnBuild>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" Version="8.0.0" />
  </ItemGroup>

  <ItemGroup>
    <None Include="README.md" Pack="true" PackagePath="\" />
  </ItemGroup>

</Project>
```

(If Step 1's `dotnet add package` resolved a newer patch version than `8.0.0`, keep whatever version it wrote instead of overwriting it back to `8.0.0` — either is fine as long as it targets the `8.0.x` line.)

- [ ] **Step 3: Verify it still restores**

Run: `dotnet restore src/MiniMediator/MiniMediator.csproj`
Expected: `Restore succeeded` / no errors (there's no `README.md` in `src/MiniMediator` yet — that's fine, `Pack` only runs on `dotnet pack`, not `restore`).

- [ ] **Step 4: Commit**

```bash
git add src/MiniMediator/MiniMediator.csproj
git commit -m "Add NuGet package metadata and DI abstractions dependency"
```

---

### Task 3: Create the five library source files verbatim

**Files:**
- Create: `src/MiniMediator/Contracts.cs`
- Create: `src/MiniMediator/Cqrs.cs`
- Create: `src/MiniMediator/Mediator.cs`
- Create: `src/MiniMediator/DependencyInjection.cs`
- Create: `src/MiniMediator/README.md`

**Interfaces:**
- Produces (for Task 4's test project to consume, via `using MiniMediator;`): `IRequest<TResponse>`, `IRequest`, `IRequestHandler<TRequest,TResponse>`, `IRequestHandler<TRequest>`, `INotification`, `INotificationHandler<TNotification>`, `RequestHandlerDelegate<TResponse>`, `IPipelineBehavior<TRequest,TResponse>`, `ISender` (`Send<TResponse>(IRequest<TResponse>, CancellationToken)`, `Send(object, CancellationToken)`), `IPublisher` (`Publish(object, CancellationToken)`, `Publish<TNotification>(TNotification, CancellationToken)`), `IMediator`, `Unit`; `IQuery<TResponse>`, `IQueryHandler<TQuery,TResponse>`, `ICommand<TResponse>`, `ICommand`, `ICommandHandler<TCommand,TResponse>`, `ICommandHandler<TCommand>`, extension methods `ISender.Query<TResponse>(IQuery<TResponse>, CancellationToken)`, `ISender.Command<TResponse>(ICommand<TResponse>, CancellationToken)`, `ISender.Command(ICommand, CancellationToken)`; `Mediator` class implementing `IMediator`; `MediatorConfiguration` and `MediatorServiceCollectionExtensions.AddMediator(IServiceCollection, Action<MediatorConfiguration>)`.

This task copies content exactly from `Minimediator.md` (repo root) — do not paraphrase, reformat, or "improve" anything.

- [ ] **Step 1: Create `src/MiniMediator/Contracts.cs`**

Copy the full code block under `## File: MiniMediator/Contracts.cs` in `Minimediator.md` (lines 26-100) into `src/MiniMediator/Contracts.cs`, exactly as written (starts with `namespace MiniMediator;`, ends with the `Unit` struct's closing brace).

- [ ] **Step 2: Create `src/MiniMediator/Cqrs.cs`**

Copy the full code block under `## File: MiniMediator/Cqrs.cs` in `Minimediator.md` (lines 111-161) into `src/MiniMediator/Cqrs.cs`, exactly as written.

- [ ] **Step 3: Create `src/MiniMediator/Mediator.cs`**

Copy the full code block under `## File: MiniMediator/Mediator.cs` in `Minimediator.md` (lines 167-303) into `src/MiniMediator/Mediator.cs`, exactly as written.

- [ ] **Step 4: Create `src/MiniMediator/DependencyInjection.cs`**

Copy the full code block under `## File: MiniMediator/DependencyInjection.cs` in `Minimediator.md` (lines 309-404) into `src/MiniMediator/DependencyInjection.cs`, exactly as written.

- [ ] **Step 5: Create `src/MiniMediator/README.md`**

Copy the markdown content between the ```` ```markdown ```` fence and its closing ```` ``` ```` under `## File: MiniMediator/README.md` in `Minimediator.md` (lines 413-669) into `src/MiniMediator/README.md`, exactly as written (starts with `# MiniMediator`, ends with the "Not included: streaming requests, ..." bullet).

- [ ] **Step 6: Build and fix only compile errors**

Run: `dotnet build src/MiniMediator/MiniMediator.csproj`
Expected: `Build succeeded.` If there are compile errors, fix only the minimal syntax/reference issue causing them — do not change dispatch logic, type shapes, or the CQRS layer described in `Minimediator.md`.

- [ ] **Step 7: Commit**

```bash
git add src/MiniMediator/Contracts.cs src/MiniMediator/Cqrs.cs src/MiniMediator/Mediator.cs src/MiniMediator/DependencyInjection.cs src/MiniMediator/README.md
git commit -m "Add MiniMediator library source (contracts, CQRS layer, mediator, DI registration)"
```

---

### Task 4: Write the CQRS smoke test

**Files:**
- Modify: `tests/MiniMediator.Tests/MiniMediator.Tests.csproj`
- Create: `tests/MiniMediator.Tests/MediatorSmokeTests.cs`

**Interfaces:**
- Consumes from Task 3: `IQuery<TResponse>`, `IQueryHandler<TQuery,TResponse>`, `ICommand<TResponse>`, `ICommandHandler<TCommand,TResponse>`, `ISender`, `ISender.Query`, `ISender.Command`, `MediatorServiceCollectionExtensions.AddMediator`, `MediatorConfiguration.RegisterServicesFromAssemblyContaining<TMarker>()`.
- Produces: nothing consumed by later tasks — this is the terminal verification task from `Minimediator.md`'s acceptance checklist item 4.

**Note on TDD:** the library's implementation is dictated verbatim by `Minimediator.md`, not derived from these tests — Task 3 already built it before this test exists. This test plays the role of `Minimediator.md`'s acceptance-checklist item 4 (an acceptance/smoke test), not a design-driving red/green test, so there is no "watch it fail because the feature doesn't exist yet" step. It must still fail if the wiring is wrong and pass once it's right.

- [ ] **Step 1: Add the concrete DI container package to the test project**

```bash
dotnet add tests/MiniMediator.Tests/MiniMediator.Tests.csproj package Microsoft.Extensions.DependencyInjection --version 8.0.0
```

- [ ] **Step 2: Write the smoke test**

Create `tests/MiniMediator.Tests/MediatorSmokeTests.cs`:

```csharp
using Microsoft.Extensions.DependencyInjection;
using MiniMediator;
using Xunit;

namespace MiniMediator.Tests;

public sealed record GetGreetingQuery(string Name) : IQuery<string>;

public sealed class GetGreetingQueryHandler : IQueryHandler<GetGreetingQuery, string>
{
    public Task<string> Handle(GetGreetingQuery query, CancellationToken cancellationToken)
        => Task.FromResult($"Hello, {query.Name}!");
}

public sealed record CreateItemCommand(string Name) : ICommand<int>;

public sealed class CreateItemCommandHandler : ICommandHandler<CreateItemCommand, int>
{
    public Task<int> Handle(CreateItemCommand command, CancellationToken cancellationToken)
        => Task.FromResult(42);
}

public class MediatorSmokeTests
{
    private static ISender BuildSender()
    {
        var services = new ServiceCollection();
        services.AddMediator(cfg =>
            cfg.RegisterServicesFromAssemblyContaining<MediatorSmokeTests>());
        return services.BuildServiceProvider().GetRequiredService<ISender>();
    }

    [Fact]
    public async Task Send_dispatches_query_to_its_handler()
    {
        var sender = BuildSender();

        var result = await sender.Send(new GetGreetingQuery("Ada"));

        Assert.Equal("Hello, Ada!", result);
    }

    [Fact]
    public async Task Query_extension_dispatches_to_the_same_handler_as_Send()
    {
        var sender = BuildSender();

        var result = await sender.Query(new GetGreetingQuery("Ada"));

        Assert.Equal("Hello, Ada!", result);
    }

    [Fact]
    public async Task Send_dispatches_command_to_its_handler()
    {
        var sender = BuildSender();

        var result = await sender.Send(new CreateItemCommand("Widget"));

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task Command_extension_dispatches_to_the_same_handler_as_Send()
    {
        var sender = BuildSender();

        var result = await sender.Command(new CreateItemCommand("Widget"));

        Assert.Equal(42, result);
    }
}
```

- [ ] **Step 3: Run the tests**

Run: `dotnet test tests/MiniMediator.Tests/MiniMediator.Tests.csproj`
Expected: `Passed! - Failed: 0, Passed: 4, Skipped: 0`

- [ ] **Step 4: Commit**

```bash
git add tests/MiniMediator.Tests/MiniMediator.Tests.csproj tests/MiniMediator.Tests/MediatorSmokeTests.cs
git commit -m "Add CQRS smoke test covering Send and Query/Command dispatch"
```

---

### Task 5: Build, test, and pack the whole solution

**Files:**
- Modify: `.gitignore` (add the pack output directory)

**Interfaces:**
- Consumes: the full solution from Tasks 1-4.
- Produces: `artifacts/MiniMediator.1.0.0.nupkg`, ready for a manual `dotnet nuget push` later.

- [ ] **Step 1: Build the whole solution in Release**

Run: `dotnet build MiniMediator.sln -c Release`
Expected: `Build succeeded.`

- [ ] **Step 2: Run all tests in Release**

Run: `dotnet test MiniMediator.sln -c Release`
Expected: `Passed! - Failed: 0, Passed: 4, Skipped: 0`

- [ ] **Step 3: Pack the library**

```bash
dotnet pack src/MiniMediator/MiniMediator.csproj -c Release -o artifacts
```

Expected: `Successfully created package '.../artifacts/MiniMediator.1.0.0.nupkg'.`

- [ ] **Step 4: Verify the package contents include the README and the assembly**

```bash
unzip -l artifacts/MiniMediator.1.0.0.nupkg
```

Expected: listing includes `lib/net8.0/MiniMediator.dll` and `README.md`.

- [ ] **Step 5: Ignore pack output and commit**

Add this line to `.gitignore`:

```
artifacts/
```

```bash
git add .gitignore
git commit -m "Ignore local NuGet pack output"
```

---

### Task 6: Add MIT license and finalize repo

**Files:**
- Create: `LICENSE`

**Interfaces:**
- Consumes: nothing.
- Produces: nothing consumed by other tasks — this closes out the repo so it's in a publishable state matching the `PackageLicenseExpression=MIT` metadata from Task 2.

- [ ] **Step 1: Create the MIT license file**

Create `LICENSE`:

```
MIT License

Copyright (c) 2026 wasupol.s

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

- [ ] **Step 2: Commit**

```bash
git add LICENSE
git commit -m "Add MIT license"
```

- [ ] **Step 3: Confirm the full solution is clean and complete**

Run: `git status` — expected: `nothing to commit, working tree clean`.
Run: `dotnet build MiniMediator.sln` — expected: `Build succeeded.`

At this point the package is ready to push manually with:
```bash
dotnet nuget push artifacts/MiniMediator.1.0.0.nupkg --api-key <YOUR_NUGET_API_KEY> --source https://api.nuget.org/v3/index.json
```
(not run as part of this plan — publishing is left to the user).
