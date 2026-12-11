# Agent instructions

## Versions of schema-generated packages

The `aind-behavior-services` and `message-protocol` groups generate their code from the schemas of the
[Aind.Behavior.Services](https://github.com/AllenNeuralDynamics/Aind.Behavior.Services) Python package.
Their version ALWAYS follows the version of the Python package the schema comes from:

- `AllenNeuralDynamics.AindBehaviorServices` has the same version as its `<SchemaVersion>`
  (the Aind.Behavior.Services tag that `data_types.json` is downloaded from).
- `AllenNeuralDynamics.AindBehaviorServices.MessageProtocol` has the same version as its `<SchemaVersion>`
  (the tag that `message_protocol.json` is downloaded from).

So:

- Never bump these groups on their own: to release a new version, update `<SchemaVersion>` to the new
  Python release and release the group with that same version (`aind-behavior-services/v<SchemaVersion>`).
- Prereleases keep the Python version and add a suffix (`v0.13.4-rc.1` for schema 0.13.4), unless the Python
  package itself is a prerelease, in which case use its version exactly.
- Check `<SchemaVersion>` in the `.csproj` before choosing a release tag for these groups.

The `manipulator` group is the exception: it downloads `aind_manipulator.json` from its own
`<SchemaVersion>` tag, but keeps its own version numbering (`manipulator/v0.5.0`). Updating its
`<SchemaVersion>` does not change its package version.
