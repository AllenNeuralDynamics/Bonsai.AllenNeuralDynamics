# Build device tables
$files = Get-ChildItem .\harp_devices_src\harp.device.*\device.yml

foreach ($file in $files)
{
    Write-Output "Generating schema tables for $file..."
    $readmePath = (Get-Item $file).Directory.FullName + "\README.md"
    $readmePath = ("." + (Resolve-Path -Relative $readmePath))
    $readmePath = $readmePath.Replace("\", "/")
    dotnet run --project .\harp_devices_src\harp.schemaprocessor $file .\harp_devices_spec $readmePath
}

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
.\bonsai\modules\Export-Image.ps1 $packages

# Build documentation
dotnet docfx @args