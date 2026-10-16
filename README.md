# AllenNeuralDynamics

A repository for [Bonsai](bonsai-rx.org) packages developed and maintained by the [Allen Institute for Neural Dynamics](https://alleninstitute.org/division/neural-dynamics/).

[![Static Badge](https://img.shields.io/badge/Documentation-blue?color=4A8BD1&link=https%3A%2F%2Fallenneuraldynamics.github.io%2FBonsai.AllenNeuralDynamics%2F)](https://allenneuraldynamics.github.io/Bonsai.AllenNeuralDynamics/)

## Regenerate the Aind.Behavior.Services packages

`AllenNeuralDynamics.AindBehaviorServices`, `AllenNeuralDynamics.AindBehaviorServices.MessageProtocol` and `AllenNeuralDynamics.AindManipulator` contain C# types generated from the Pydantic models in [Aind.Behavior.Services](https://github.com/AllenNeuralDynamics/Aind.Behavior.Services) with [bonsai-sgen](https://bonsai-rx.org/sgen/articles/pydantic-usage.html). Each namespace is written to its own `*.Generated.cs` file. Requires [uv](https://docs.astral.sh/uv/) and the .NET SDK:

```
uv run scripts/regenerate.py [project ...]
```

With no projects, all three are regenerated. The module-to-project mapping is declared in `scripts/regenerate.py`, and the Aind.Behavior.Services revision is pinned in `scripts/regenerate.py.lock`. To move to the latest upstream revision:

```
uv lock --script scripts/regenerate.py --upgrade-package aind-behavior-services
```

The `bonsai-sgen` version must match the minor release of `bonsai.sgen` in `.config/dotnet-tools.json`.

## Build the docs

Tested using docfx 2.59.4.0.

```
docfx .\docs\docfx.json --serve
```
