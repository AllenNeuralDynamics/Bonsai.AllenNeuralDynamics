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
# Workflows that use the Spinnaker camera types cannot be exported on a machine without the Spinnaker SDK (such as the CI runner).
# Their images are committed to the repository: do not export those again, but keep the committed image.
$prerendered = @(git ls-files -- "workflows/*.svg" | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_) })
$stash = Join-Path ([IO.Path]::GetTempPath()) "prerendered-workflows"
New-Item -ItemType Directory -Force $stash | Out-Null
foreach ($name in $prerendered) { Move-Item ".\workflows\$name.bonsai" $stash -Force -ErrorAction SilentlyContinue }
try {
    .\bonsai\modules\Export-Image.ps1 $packages
} finally {
    foreach ($name in $prerendered) { Move-Item (Join-Path $stash "$name.bonsai") ".\workflows" -Force -ErrorAction SilentlyContinue }
}

# Build documentation
dotnet docfx @args