# Generate the register reference of each Harp device from its device.yml with the Harp Toolkit.
# Each device gets its own folder of docfx reference pages and a toc.yml, listed in harp_devices_spec/toc.yml.
$specRoot = Join-Path $PSScriptRoot "harp_devices_spec"
Get-ChildItem $specRoot -Directory -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
$generatedUids = @()
$deviceTocEntries = @()
foreach ($deviceDir in Get-ChildItem .\harp_devices_src\harp.device.* -Directory) {
    $deviceFile = Join-Path $deviceDir.FullName "device.yml"
    # The interface project folder is named after the namespace of the generated .NET interface
    $interface = Get-ChildItem (Join-Path $deviceDir.FullName "software\bonsai\Interface") -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like "AllenNeuralDynamics.*" } | Select-Object -First 1
    if (!(Test-Path $deviceFile) -or !$interface) {
        Write-Warning "Skipping $($deviceDir.Name): no device.yml or Bonsai interface found"
        continue
    }
    $namespace = $interface.Name
    $output = Join-Path $specRoot $namespace
    Write-Output "Generating register reference for $namespace..."
    dotnet harp.toolkit generate documentation docfx $deviceFile --namespace $namespace --output $output
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Could not generate the register reference of $($deviceDir.Name); it will be missing from the documentation"
        if (Test-Path $output) { Remove-Item $output -Recurse -Force }
        continue
    }
    # The registers.md fragment is meant to be included in another page, not built on its own
    Remove-Item (Join-Path $output "registers.md") -ErrorAction SilentlyContinue
    $generatedUids += Get-ChildItem $output -Filter "*.yml" | Where-Object { $_.Name -ne "toc.yml" } |
        ForEach-Object { Select-String -Path $_.FullName -Pattern '^- uid: (.+)$' | ForEach-Object { $_.Matches[0].Groups[1].Value.Trim() } }
    $deviceTocEntries += "- name: $($namespace -replace '^AllenNeuralDynamics\.', '')`n  href: $namespace/"
}
Set-Content (Join-Path $specRoot "toc.yml") ($deviceTocEntries -join "`n")

# A type can only be documented once: exclude from the .NET API reference every type documented by a generated page
$filter = Get-Content .\filter.yml -Raw
if ($generatedUids.Count -gt 0) {
    $regex = '^(' + (($generatedUids | Sort-Object -Unique | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')$'
    $filter = $filter.TrimEnd() + "`n- exclude:`n    uidRegex: '" + $regex.Replace("'", "''") + "'`n    type: Type`n"
}
Set-Content .\filter.generated.yml $filter

# Find assemblies to build workflows
$packages = @()

# The build copies the 32-bit SpinnakerNET_v140.dll next to the package assemblies, but Bonsai.exe runs as 64-bit and
# would fail to load it ("unknown types" when exporting workflows that use Spinnaker). Remove the copies so the
# architecture-specific assembly registered in .bonsai\Bonsai.config is used instead.
Get-ChildItem (Join-Path $PSScriptRoot "..\artifacts\bin") -Recurse -Filter "SpinnakerNET_v140.dll" -ErrorAction SilentlyContinue | Remove-Item -Force

# find package assemblies (single target: release; multiple targets: release_<tfm>, use .NET Framework)
$artifactsBin = (Get-Item -Path "..\artifacts\bin").FullName
foreach ($projectFolder in Get-ChildItem -Path $artifactsBin -Directory) {
    $matchingFolders = Get-ChildItem -Path $projectFolder.FullName -Directory |
        Where-Object { $_.Name -eq "release" -or $_.Name -match "^release_net4\d+$" }
    if ($matchingFolders) {
        $packages += $matchingFolders.FullName
    }
}

# find device assemblies

$harp_solutions = Get-ChildItem .\harp_devices_src\harp.device.*\software\bonsai\Interface\**\bin\Release\net4* -Directory
foreach ($libPath in $harp_solutions) {
    $packages += $(Resolve-Path($libPath) -Relative)
}

Write-Host ("Found the following packages: " + $packages)
.\bonsai\modules\Export-Image.ps1 $packages

# Build documentation
dotnet docfx @args