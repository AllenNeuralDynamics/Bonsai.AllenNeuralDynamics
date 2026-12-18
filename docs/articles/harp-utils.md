Harp Utilities
==========

`AllenNeuralDynamics.HarpUtils` collects helpers for working with Harp devices and the Harp protocol. It complements the
general Bonsai interface for Harp devices, documented at [harp-tech.org](https://harp-tech.org/articles/intro.html).

# Operators

- [`ValidatedDevice`](xref:AllenNeuralDynamics.HarpUtils.ValidatedDevice): creates a Harp device that checks the `WhoAmI` and
  firmware version of the connected hardware against the values you expect.
- [`ModifyMessage`](xref:AllenNeuralDynamics.HarpUtils.ModifyMessage): injects a timestamp into a Harp message, or replaces its
  type or register address.
- [`CreateHarpMetadata`](xref:AllenNeuralDynamics.HarpUtils.CreateHarpMetadata) and
  [`ParseDeviceMetadata`](xref:AllenNeuralDynamics.HarpUtils.ParseDeviceMetadata): create and parse the metadata of a device
  (`HarpDeviceMetadata`, from a `device.yml` string).
- [`ValidateClkOutputChannels`](xref:AllenNeuralDynamics.HarpUtils.ValidateClkOutputChannels): compares the channels expected
  to be connected to a clock synchronizer against the real ones and outputs a diagnosis.
- [`CreateOdorMix`](xref:AllenNeuralDynamics.HarpUtils.CreateOdorMix): creates the Harp messages that set the target flow of
  each olfactometer channel from a percentage of odor per channel and a total flow.

# Reusable workflows

The package also ships reusable workflow elements, such as `GetHarpDeviceMetadata`, `LogHarpDevice` and
`LogHarpDeviceWithMetadata`, and pre-configured device wrappers (`HarpBehaviorDevice`, `HarpTreadmill`, `HarpSniffDetector`,
`HarpLicketySplitDevice`, `HarpEnvironmentSensor`, `HarpWhiteRabbit`, `HarpAnalogInputDevice`, `HarpOlfactometerDevice`).

## Saving data with device metadata

:::workflow
![SaveHarpDataWithMetadata](~/workflows/SaveHarpDataWithMetadata.bonsai)
:::

## Generating device metadata

:::workflow
![GenerateHarpDeviceMetadatataExample](~/workflows/GenerateHarpDeviceMetadatataExample.bonsai)
:::
