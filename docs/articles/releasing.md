# Building and releasing

## Building locally

```powershell
dotnet build AllenNeuralDynamics.sln
dotnet pack AllenNeuralDynamics.sln -c Release
```

Build output goes to `artifacts/` (`artifacts/bin/<project>/`, packages in `artifacts/package/<configuration>/`).
Local builds always have version `42.42.42-dev0`. Real version numbers only come from CI.

The Bonsai environment in `.bonsai/` uses `artifacts/package/release` as a package source,
so locally packed packages can be installed into it for testing.

## Package groups

Packages are released in groups. Each project declares its group in its `.csproj`:

```xml
<PackageGroup>core</PackageGroup>
```

| Group | Packages |
|---|---|
| `core` | AllenNeuralDynamics.Core, AllenNeuralDynamics.Core.Design |
| `video` | AllenNeuralDynamics.Video, AllenNeuralDynamics.Video.Design |
| `rendering` | AllenNeuralDynamics.Rendering |
| `manipulator` | AllenNeuralDynamics.AindManipulator, AllenNeuralDynamics.AindManipulator.Design |
| `aind-behavior-services` | AllenNeuralDynamics.AindBehaviorServices |
| `message-protocol` | AllenNeuralDynamics.AindBehaviorServices.MessageProtocol |
| `alicat-flowmeter` | AllenNeuralDynamics.AlicatFlowmeter |
| `harp-utils` | AllenNeuralDynamics.HarpUtils |
| `version-control` | AllenNeuralDynamics.VersionControl |

All packages in a group always have the same version.

## Releasing a group

1. Create a GitHub release with the tag `<group>/v<version>`, for example `core/v0.6.0`.
   Prereleases use `-alpha.N`, `-beta.N` or `-rc.N` and must be marked as a prerelease.
2. CI builds everything, then packs and publishes only that group's packages.

### Dependencies between groups

Packages reference each other inside the repository with `ProjectReference`. When a package is
packed, each reference becomes a NuGet dependency on the referenced package's released version.

So before a group is released, every group it depends on must:

- have been released at least once, and
- have no changes since its latest release tag.

CI checks both and fails the release otherwise, with a message saying which group to release first.
For example, `core` depends on `aind-behavior-services`: after changing both, release
`aind-behavior-services` first, then `core`.

### Development builds

Pushes and pull requests build every group with a development version: the next patch after the
group's latest tag, plus `-dev.<run number>` (`0.0.0-dev.<run number>` before a group's first release).
Pushes publish these to GitHub Packages.

### First release of each group

Groups have no tags yet. For a group whose code matches its latest NuGet release, a tag on the commit
it was built from (or on the current commit, if nothing changed since) is enough. Otherwise, release
the group with a new version, starting with groups that have no dependencies.

## Versions of generated packages

`AindBehaviorServices` and `AindBehaviorServices.MessageProtocol` are generated from schemas in
[Aind.Behavior.Services](https://github.com/AllenNeuralDynamics/Aind.Behavior.Services). The schema
release is set by `<SchemaVersion>` in each project, and the package release tag should use the same version.
