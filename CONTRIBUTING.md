# Contributing to SpanBlame

## Getting started

Requirements: .NET SDK 11.0.100 or later (`global.json` pins it).

```bash
dotnet build SpanBlame.slnx -c Release
dotnet test --solution SpanBlame.slnx -c Release
```

## Conventions

- Target frameworks: `net10.0` and `net11.0`.
- `TreatWarningsAsErrors` is on; the build must stay warning-free.
- Central package management: add versions to `Directory.Packages.props`, never to a `<PackageReference>`.
- Follow `.editorconfig` (file-scoped namespaces, `_camelCase` private fields, braces required).

## Branch & release policy

- Releases are cut from `release/<MAJOR>.<MINOR>.x` branches.
- Release tags are `v<MAJOR>.<MINOR>.<PATCH>` with an optional `-<prerelease>` suffix.
- Publishing is triggered only by pushing a tag; use `scripts/Release/Release.sh` (or `.ps1`), which bumps the version, tags, and pushes after confirmation.

## Pull request checklist

- [ ] Build is green: `dotnet build SpanBlame.slnx -c Release`
- [ ] Tests pass: `dotnet test --solution SpanBlame.slnx -c Release`
- [ ] New behavior is covered by a test
- [ ] No new warnings introduced
- [ ] `ROADMAP.md` updated if a milestone item was completed
